using System.Text.Json;
using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Director;
using Dm.Core.Llm;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;
using Dm.Core.World;

namespace Dm.Cli;

public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        string cmd = args.Length > 0 && !args.Any(a => a is "--help" or "-h") ? args[0] : "help";   // asking for help never runs anything
        string root = FindRoot();
        switch (cmd)
        {
            case "forge": return await Forge(root, args.Skip(1).ToArray());
            case "new": return await Game.New(args.Skip(1).ToArray());
            case "play": return await Game.Play(args.Skip(1).ToArray());
            case "script": return await Game.Script(args.Skip(1).ToArray());
            case "list": return Game.List(args.Skip(1).ToArray());
            case "simulate": return await Sim.Simulate(args.Skip(1).ToArray());
            case "replay": return await Replay.Run(args.Skip(1).ToArray());
            case "audit": return await Sim.Audit(args.Skip(1).ToArray());
            default:
                Console.WriteLine("""
                    dm new    [--bible FILE --seed S | --forge [--premise TEXT]] --hero "free text" [--name N] [--species S] [--class C]
                              [--background B] [--lang en|es] [--id CAMPAIGN] [--level 1-5] [--db FILE] [--no-opening]
                    dm play   <campaign> [--branch B] [--db FILE]        interactive session (free text; /help for commands)
                    dm script <campaign> <file> [--out FILE.md] [--db FILE]   run a file of inputs and print the transcript
                    dm list   [--db FILE]                                saved campaigns
                    dm simulate <campaign> --persona P [--scenario S] [--turns N] [--reload-at T] [--out FILE.md] [--stats FILE.json] [--db FILE]
                              a model plays a persona against the real DM (personas: evals/sim/personas.json)
                    dm audit  <campaign> [--judge] [--out FILE.md] [--db FILE]   coherence audit of a played campaign
                    dm replay <campaign> --export DIR [--turns 4,6] | --dir DIR [--db FILE]   ask again for logged rulings, to weigh a change of wording
                    dm forge  [--seed S] [--premise TEXT] [--form ID] [--lang en|es] [--out FILE] [--replay DRAFT.json]   generate an adventure bible only
                    Saves live in var/adventures.sqlite unless --db is given. The DM model is configured in dm/models.json.
                    """);
                return 0;
        }
    }

    public static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "worldpack", "catalog.json"))) dir = dir.Parent;
        return dir?.FullName ?? Directory.GetCurrentDirectory();
    }

    internal static string Arg(string[] args, string name, string fallback)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
    }

    public static ForgePacks LoadForgePacks(string root)
    {
        var catalog = WorldCatalog.Load(Path.Combine(root, "worldpack", "catalog.json"));
        var tables = OracleTables.LoadFromDirectory(Path.Combine(root, "worldpack", "oracle"), catalog.LocationKinds.Keys.ToList());
        var names = NamePack.LoadFromDirectory(Path.Combine(root, "worldpack", "names"));
        var cr = new Dictionary<string, double>();
        using (var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "rulepack", "srd-5.2.1", "monsters.json")),
                   new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }))
            foreach (var m in doc.RootElement.EnumerateArray())
                cr[m.GetProperty("id").GetString()!] = ParseCr(m.TryGetProperty("cr", out var c) ? c : default);
        return new ForgePacks
        {
            Tables = tables, Names = names, Catalog = catalog, StatBlockCr = cr, Stories = StoryLibrary.Load(Path.Combine(root, "worldpack", "stories", "library.json")),
            CharterText = File.ReadAllText(Path.Combine(root, "dm", "charter", "forge.md")),
            ExampleBibleJson = Regex.Replace(File.ReadAllText(Path.Combine(root, "dm", "examples", "sample-bible.json")), @"^\s*//.*$", "", RegexOptions.Multiline),
        };
    }

    private static double ParseCr(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Number) return e.GetDouble();
        if (e.ValueKind == JsonValueKind.String)
        {
            var s = e.GetString()!;
            if (s.Contains('/')) { var p = s.Split('/'); return double.Parse(p[0]) / double.Parse(p[1]); }
            return double.TryParse(s, out var v) ? v : 0;
        }
        return 0;
    }

    private static async Task<int> Forge(string root, string[] args)
    {
        var packs = LoadForgePacks(root);
        // DM_MODELS points at another routing file, as everywhere else. --replay FILE validates and names a draft
        // that was already written (for instance one kept by DM_LLM_TRACE) without calling a model.
        string routing = Environment.GetEnvironmentVariable("DM_MODELS") is { Length: > 0 } m ? m : Path.Combine(root, "dm", "models.json");
        IChatModel router = ModelRouter.CreateDefault(ModelRoutingConfig.Load(routing));
        if (Arg(args, "--replay", "") is { Length: > 0 } replay)
        {
            var scripted = new ScriptedModel { ValidateSchema = false };
            string draft = File.ReadAllText(replay);
            for (int i = 0; i < 3; i++) scripted.Enqueue(draft);
            router = scripted;
        }
        var forge = new AdventureForge(router, packs);
        var req = new ForgeRequest
        {
            CampaignSeed = Arg(args, "--seed", Guid.NewGuid().ToString("N")[..8]),
            PlayerPremise = Arg(args, "--premise", ""), Form = Arg(args, "--form", ""),
            Language = Arg(args, "--lang", "en"),
            PartyLines = { Arg(args, "--party", "A level 1 human fighter, a former caravan guard looking for honest work") },
        };
        // --history FILE: hands of earlier forges (read, and written when this forge succeeds), so openings do not repeat.
        string historyPath = Arg(args, "--history", "");
        var history = OracleHistoryStore.Load(historyPath);
        if (args.Contains("--full-repairs")) req.PatchRepairs = false;
        if (args.Contains("--build-on-stories")) req.BuildOnStories = true;
        // --hand: only show what the dice draw for this seed; no model is called.
        if (args.Contains("--hand"))
        {
            var drawn = packs.Tables.Draw(Rng.FromSeed(req.CampaignSeed, RngStreams.Oracle), history);
            drawn.LocationSet.DrawLooks(packs.Catalog, Rng.FromSeed(req.CampaignSeed + ":looks", RngStreams.Oracle));
            drawn.DrawSeason(Rng.FromSeed(req.CampaignSeed + ":season", RngStreams.Oracle), req.PlayerPremise);
            drawn.Form = packs.Tables.DrawForm(Rng.FromSeed(req.CampaignSeed + ":form", RngStreams.Oracle), history, req.Form);
            Console.WriteLine(drawn.RenderForPrompt());
            return 0;
        }
        var result = await forge.ForgeAsync(req, history, null, s => Console.Error.WriteLine("· " + s));
        if (result.Ok) OracleHistoryStore.Record(historyPath, history, result.Hand);
        Console.Error.WriteLine($"ok={result.Ok} repairs={result.Repairs} (as edits: {result.PatchRepairs}) fallback={result.FromFallback} elapsed={result.Elapsed.TotalSeconds:0}s draft={result.DraftTime.TotalSeconds:0}s repair={result.RepairTime.TotalSeconds:0}s");
        if (result.Error is not null) Console.Error.WriteLine("error: " + result.Error);
        Console.Error.WriteLine("--- hand ---\n" + result.Hand.RenderForPrompt());
        if (result.Bible is not null)
        {
            string outFile = Arg(args, "--out", Path.Combine(root, "var", "forge", req.CampaignSeed + ".json"));
            Directory.CreateDirectory(Path.GetDirectoryName(outFile)!);
            File.WriteAllText(outFile, Json.Serialize(result.Bible, indented: true));
            Console.WriteLine(outFile);
        }
        return result.Ok ? 0 : 1;
    }
}
