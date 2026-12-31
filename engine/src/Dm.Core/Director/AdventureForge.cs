using System.Text;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Story;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;
using Dm.Core.World;

namespace Dm.Core.Director;

/// <summary>What the player asked for when starting a campaign.</summary>
public sealed class ForgeRequest
{
    public string CampaignSeed { get; set; } = "";
    /// <summary>Optional free-text premise or wish from the player ("pirates and a haunted lighthouse").</summary>
    public string PlayerPremise { get; set; } = "";
    /// <summary>"en" or "es".</summary>
    public string Language { get; set; } = "en";
    public int LevelMin { get; set; } = 1;
    public int LevelMax { get; set; } = 3;
    /// <summary>One line per party member the player already made ("Juno, halfling rogue, a debt-runner who left the guild").</summary>
    public List<string> PartyLines { get; set; } = new();
    /// <summary>Id of a row of <c>forms.json</c> to use instead of drawing one; empty: the dice.</summary>
    public string Form { get; set; } = "";
    public int MaxRepairs { get; set; } = 2;
    /// <summary>
    /// Experiment, off: also build the adventure on the mechanisms of two library stories. Blind readers recognised the
    /// originals every time (docs/research/story-library.md).
    /// </summary>
    public bool BuildOnStories { get; set; }
    /// <summary>
    /// Repair a draft by pointer edits (<see cref="BiblePatch"/>) instead of asking for the whole bible again.
    /// Off: every repair rewrites the complete bible.
    /// </summary>
    public bool PatchRepairs { get; set; } = true;
}

public sealed class ForgeResult
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    public OracleHand Hand { get; set; } = new();
    /// <summary>The named, validated bible.</summary>
    public AdventureBible? Bible { get; set; }
    public BibleReport? Report { get; set; }
    public NameRegistry Names { get; set; } = new();
    public int Repairs { get; set; }
    public bool FromFallback { get; set; }
    public TimeSpan Elapsed { get; set; }
    /// <summary>Time of the first draft, and of all repairs together.</summary>
    public TimeSpan DraftTime { get; set; }
    public TimeSpan RepairTime { get; set; }
    /// <summary>Repairs made as pointer edits (the rest, if any, were rewrites).</summary>
    public int PatchRepairs { get; set; }
    public List<string> Log { get; set; } = new();
}

/// <summary>Data the forge needs, loaded once per process.</summary>
public sealed class ForgePacks
{
    public required OracleTables Tables { get; init; }
    public required NamePack Names { get; init; }
    public StoryLibrary Stories { get; init; } = new();
    public required WorldCatalog Catalog { get; init; }
    /// <summary>Stat block id → challenge rating, from the rulepack.</summary>
    public required IReadOnlyDictionary<string, double> StatBlockCr { get; init; }
    public IReadOnlyCollection<string>? ItemIds { get; init; }
    public required string CharterText { get; init; }
    public required string ExampleBibleJson { get; init; }
    public string ExampleHandText { get; init; } = "";
    /// <summary>
    /// Show the example as a skeleton (<see cref="ForgeExample.Abstract"/>): structure and depth without a word of
    /// its story, so nothing of it can be echoed. Off: the example bible is shown in full.
    /// </summary>
    public bool AbstractExample { get; init; } = true;
}

/// <summary>
/// Creates a campaign's adventure bible: the engine draws the oracle hand, the model writes a bible that uses it
/// (with name tokens, no names), the engine validates and sends problems back for repair, then mints every name.
/// </summary>
public sealed class AdventureForge
{
    private readonly IChatModel _model;
    private readonly ForgePacks _packs;

    public AdventureForge(IChatModel model, ForgePacks packs)
    {
        _model = model;
        _packs = packs;
    }

    /// <summary>The Claude CLI rejects a "$schema" declaration; the schema body is what matters.</summary>
    internal static string StripMeta(string schema)
    {
        var node = System.Text.Json.Nodes.JsonNode.Parse(schema)!.AsObject();
        node.Remove("$schema");
        node.Remove("$id");
        return node.ToJsonString();
    }

    /// <summary>Mints the names once on the side, and fixes in the draft the Spanish form of those with English words in them.</summary>
    private async Task NameInSpanishAsync(AdventureBible draft, ForgeRequest request, NameRegistry registry, CancellationToken ct)
    {
        var trial = BibleNaming.Apply(draft, new NameGenerator(_packs.Names), Rng.FromSeed(request.CampaignSeed, "names"), Json.Clone(registry));
        var minted = trial.Minted.Where(m => m.Key.StartsWith("fac:", StringComparison.Ordinal) || m.Key.StartsWith("loc:", StringComparison.Ordinal)).ToList();
        var spanish = await CardTranslator.NamesToSpanishAsync(_model, minted.Select(m => m.Value).ToList(), ct).ConfigureAwait(false);
        for (int i = 0; i < minted.Count; i++)
        {
            string name = spanish[i];
            if (name == minted[i].Value || name.Length > 60 || name.Contains('{') || !registry.Reserve(name)) continue;
            if (draft.Factions.FirstOrDefault(f => f.Id == minted[i].Key) is { } f) f.Name = name;
            else if (draft.Locations.FirstOrDefault(l => l.Id == minted[i].Key) is { } l) l.Name = name;
        }
    }

    public async Task<ForgeResult> ForgeAsync(ForgeRequest request, OracleHistory history, NameRegistry? registry = null,
        Action<string>? progress = null, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        var result = new ForgeResult { Names = registry ?? new NameRegistry() };
        void Say(string s) { result.Log.Add(s); progress?.Invoke(s); }

        var hand = _packs.Tables.Draw(Rng.FromSeed(request.CampaignSeed, RngStreams.Oracle), history);
        hand.LocationSet.DrawLooks(_packs.Catalog, Rng.FromSeed(request.CampaignSeed + ":looks", RngStreams.Oracle));
        hand.DrawSeason(Rng.FromSeed(request.CampaignSeed + ":season", RngStreams.Oracle), request.PlayerPremise);
        hand.Form = _packs.Tables.DrawForm(Rng.FromSeed(request.CampaignSeed + ":form", RngStreams.Oracle), history, request.Form);
        // Its own stream position: drawn last, so the rest of the hand is the same with and without the library.
        if (request.BuildOnStories && _packs.Stories.Draw(Rng.FromSeed(request.CampaignSeed + ":story", RngStreams.Oracle), history) is var (conflict, secret))
            (hand.Story, hand.SecretStory) = (conflict, secret);
        result.Hand = hand;
        Say("The dice chose the bones of this adventure.");

        var statBlocks = _packs.StatBlockCr.Where(kv => kv.Value <= request.LevelMax + 2).OrderBy(kv => kv.Value).ThenBy(kv => kv.Key).ToList();
        var options = new BibleValidationOptions
        {
            Stage = BibleStage.Draft, Hand = hand, BanList = _packs.Names.BanList, Catalog = _packs.Catalog,
            StatBlockCr = _packs.StatBlockCr, KnownItemIds = _packs.ItemIds, RequireOpeningZone = true,
        };
        var knownKinds = _packs.Catalog.LocationKinds.Keys.ToList();
        var knownStat = _packs.StatBlockCr.Keys.ToList();

        var stable = new StringBuilder();
        stable.AppendLine("# What the world builder can make").AppendLine(_packs.Catalog.DescribeForPrompt()).AppendLine();
        stable.AppendLine("# Stat blocks you may use (id: challenge rating)");
        stable.AppendLine(string.Join(", ", statBlocks.Select(kv => $"{kv.Key}: {kv.Value:0.###}"))).AppendLine();
        if (_packs.AbstractExample)
        {
            stable.AppendLine("# Shape of a bible (structure, counts and depth only: every <…> stands for words of your own, and the ids are placeholders — invent your own ids, zones and flags)");
            stable.AppendLine(ForgeExample.Abstract(_packs.ExampleBibleJson));
        }
        else
        {
            stable.AppendLine("# Example (format and depth only; share nothing with it)");
            if (_packs.ExampleHandText.Length > 0) stable.AppendLine("Example hand:").AppendLine(_packs.ExampleHandText);
            stable.AppendLine("Example bible:").AppendLine(_packs.ExampleBibleJson);
        }

        var user = new StringBuilder();
        user.AppendLine("# The oracle hand for THIS adventure").AppendLine(hand.RenderForPrompt()).AppendLine();
        user.AppendLine($"# Campaign\nLanguage: {request.Language}\nParty level range: {request.LevelMin}-{request.LevelMax}");
        if (request.PartyLines.Count > 0) user.AppendLine("Party:\n- " + string.Join("\n- ", request.PartyLines));
        if (!string.IsNullOrWhiteSpace(request.PlayerPremise))
            user.AppendLine("The player asked for (honour it, but still use every element of the hand): " + request.PlayerPremise.Trim());
        user.AppendLine().AppendLine("Write the adventure bible now.");

        var modelRequest = new ModelRequest
        {
            Role = "bible",
            System = _packs.CharterText,
            StablePrefix = new[] { stable.ToString() },
            User = user.ToString(),
            JsonSchema = StripMeta(BibleSchema.Json),
            MaxOutputTokens = 16000,
            Timeout = TimeSpan.FromMinutes(12),
        };

        Say("The Dungeon Master is writing the adventure…");
        BibleReport? lastReport = null;
        AdventureBible? lastDraft = null;
        List<string> Check(AdventureBible draft)
        {
            lastDraft = draft;
            lastReport = BibleValidator.Validate(draft, knownStat, knownKinds, options);
            return lastReport.Errors.Select(p => $"[{p.Code}] {p.Path}: {p.Message}").ToList();
        }
        var structured = await _model.CompleteStructuredAsync<AdventureBible>(modelRequest, draft =>
        {
            var errors = Check(draft);
            Say(errors.Count == 0 ? "The draft holds together." : $"The draft has {errors.Count} problems; asking for repairs.");
            return errors;
        }, request.PatchRepairs ? 0 : request.MaxRepairs, ct).ConfigureAwait(false);
        result.DraftTime = DateTime.UtcNow - started;
        result.Repairs = structured.Repairs;
        result.FromFallback = structured.History.Any(h => h.Response.FromFallback);
        result.Report = lastReport;
        var bible = structured.Ok ? structured.Value : null;
        string? error = structured.Error;

        // Repairs as edits: the engine keeps the draft; the model sends only what changes.
        if (bible is null && request.PatchRepairs && lastDraft is not null && structured.History.Count > 0 && structured.History[^1].Response.Ok)
        {
            var problems = structured.History[^1].Problems.ToList();
            var node = System.Text.Json.JsonSerializer.SerializeToNode(lastDraft, Json.Options)!;
            for (int round = 1; round <= request.MaxRepairs && bible is null; round++)
            {
                var patchRequest = modelRequest with
                {
                    Role = "bible_repair",
                    User = user + "\n---\nYou wrote the draft below and the game engine found problems in it.\n# Your draft\n" + node.ToJsonString() +
                           "\n\n# Problems\n" + string.Join("\n", problems.Take(40).Select(p => "- " + p)) +
                           "\n\nDo not write the bible again. Return `edits`: the smallest set of JSON Pointer edits to the draft that fixes every problem " +
                           "(replace, add or remove; array positions count from 0; `/list/-` appends). Edits are applied in order, so an index refers to the draft as earlier edits left it. " +
                           "Keep everything that is not part of a problem exactly as it is, and keep using every element of the hand.",
                    JsonSchema = BiblePatch.Schema, MaxOutputTokens = 6000, Timeout = TimeSpan.FromMinutes(6),
                };
                var response = await _model.CompleteAsync(patchRequest, ct).ConfigureAwait(false);
                result.Repairs++;
                result.PatchRepairs++;
                result.FromFallback |= response.FromFallback;
                if (!response.Ok) { error = $"{response.ErrorKind}: {response.Error}"; break; }
                problems = new List<string>();
                try
                {
                    System.Text.Json.JsonElement root;
                    if (response.Structured is { } st) root = st;
                    else if (!JsonExtractor.TryExtractObject(response.Text, out root)) throw new System.Text.Json.JsonException("no JSON object in the answer");
                    var answer = System.Text.Json.JsonSerializer.Deserialize<BiblePatchAnswer>(root.GetRawText(), Json.Options) ?? new BiblePatchAnswer();
                    if (answer.Edits.Count == 0) problems.Add("No edits were returned.");
                    problems.AddRange(BiblePatch.Apply(node, answer.Edits));
                    var patched = System.Text.Json.JsonSerializer.Deserialize<AdventureBible>(node.ToJsonString(), Json.Options)
                                  ?? throw new System.Text.Json.JsonException("the patched draft is empty");
                    problems.AddRange(Check(patched));
                    result.Report = lastReport;
                    Say(problems.Count == 0 ? $"Repaired with {answer.Edits.Count} edits." : $"After {answer.Edits.Count} edits {problems.Count} problems remain.");
                    if (problems.Count == 0) bible = patched;
                }
                catch (System.Text.Json.JsonException e)
                {
                    problems.Add("The edits left the draft unreadable: " + e.Message);
                    // Start again from the last draft that could be read.
                    node = System.Text.Json.JsonSerializer.SerializeToNode(lastDraft, Json.Options)!;
                }
                error = string.Join("; ", problems);
            }
        }
        result.RepairTime = DateTime.UtcNow - started - result.DraftTime;

        if (bible is null)
        {
            result.Error = error ?? "The model did not produce a valid adventure.";
            result.Elapsed = DateTime.UtcNow - started;
            return result;
        }

        Say("Naming the people and places.");
        if (request.Language == "es") await NameInSpanishAsync(bible, request, result.Names, ct).ConfigureAwait(false);
        var naming = BibleNaming.Apply(bible, new NameGenerator(_packs.Names), Rng.FromSeed(request.CampaignSeed, "names"), result.Names);
        if (naming.UnresolvedTokens.Count > 0)
            Say("Unresolved name tokens: " + string.Join(", ", naming.UnresolvedTokens.Distinct()));
        options.Stage = BibleStage.Named;
        var named = BibleValidator.Validate(naming.Bible, knownStat, knownKinds, options);
        result.Report = named;
        result.Bible = naming.Bible;
        naming.Bible.Season = hand.Season;
        naming.Bible.Form = hand.Form;
        result.Ok = named.Ok;
        if (!named.Ok) result.Error = string.Join("; ", named.Errors.Select(p => $"[{p.Code}] {p.Path}: {p.Message}"));
        result.Elapsed = DateTime.UtcNow - started;
        Say(result.Ok ? "The adventure is ready." : "The named adventure failed validation.");
        return result;
    }
}
