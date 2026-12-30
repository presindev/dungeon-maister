using System.Diagnostics;
using System.Text.Json;
using Dm.Core.Campaign;
using Dm.Core.Director;
using Dm.Core.Llm;

namespace Dm.Cli;

/// <summary>
/// Asks the DM for rulings on prompts that a played campaign has logged, without touching the campaign: the way to weigh a
/// change of wording on the same turns. `--export` writes the logged prompts as files; edit them or not, then run the folder.
/// </summary>
public static class Replay
{
    /// <summary>`--talk`: the quick call that answers plain talk, in place of rulings.</summary>
    public static async Task<int> Run(string[] args)
    {
        var pos = Game.Positional(args.Where(a => a != "--talk").ToArray());
        string? export = Game.Opt(args, "--export"), dir = Game.Opt(args, "--dir");
        if (pos.Count < 1 || (export ?? dir) is null)
        {
            Console.Error.WriteLine("usage: dm replay <campaign> --export DIR [--turns 4,6] [--talk] [--db FILE]  |  dm replay <campaign> --dir DIR [--db FILE]   (live: one ruling call per *.txt)");
            return 2;
        }
        bool talk = args.Contains("--talk");
        var (packs, store, model) = Game.OpenAll(args);
        using var _ = store;
        if (export is not null)
        {
            Directory.CreateDirectory(export);
            var wanted = Game.Opt(args, "--turns")?.Split(',').Select(int.Parse).ToHashSet();
            foreach (var t in store.ReadTurns(pos[0], "main", 100000).Where(t => t.Task == (talk ? "talk" : "dm_turn") && t.ContextText is not null && (wanted is null || wanted.Contains((int)t.Turn))))
                File.WriteAllText(Path.Combine(export, $"{t.Turn:000}.txt"), t.ContextText);
            return 0;
        }
        var session = GameSession.Open(packs, store, model, pos[0], "main");
        Console.WriteLine("prompt | s | out | thinking | resolution | check");
        foreach (string file in Directory.GetFiles(dir!, "*.txt").Order(StringComparer.Ordinal))
        {
            var clock = Stopwatch.StartNew();
            var r = await model.CompleteAsync(session.RulingRequest(File.ReadAllText(file), talk));
            double s = clock.Elapsed.TotalSeconds;
            File.WriteAllText(Path.ChangeExtension(file, ".json"), r.Structured is { } j ? JsonSerializer.Serialize(j, new JsonSerializerOptions { WriteIndented = true }) : r.Text);
            string what = "", check = "";
            if (r.Structured is { } root)
            {
                what = root.TryGetProperty(talk ? "route" : "resolution", out var res) ? res.ToString() : "?";
                if (root.TryGetProperty("check", out var c) && c.ValueKind == JsonValueKind.Object)
                    check = string.Join(" ", new[] { "skill", "dc", "advantage", "risk" }.Select(k => c.TryGetProperty(k, out var v) ? v.ToString() : "-"));
            }
            Console.WriteLine($"{Path.GetFileNameWithoutExtension(file)} | {s:0.0} | {r.Usage?.OutputTokens} | {r.Usage?.ThinkingTokens} | {what} | {check}{(r.Ok ? "" : " | " + r.Error)}");
        }
        return 0;
    }
}
