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
    public int MaxRepairs { get; set; } = 2;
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
    public List<string> Log { get; set; } = new();
}

/// <summary>Data the forge needs, loaded once per process.</summary>
public sealed class ForgePacks
{
    public required OracleTables Tables { get; init; }
    public required NamePack Names { get; init; }
    public required WorldCatalog Catalog { get; init; }
    /// <summary>Stat block id → challenge rating, from the rulepack.</summary>
    public required IReadOnlyDictionary<string, double> StatBlockCr { get; init; }
    public IReadOnlyCollection<string>? ItemIds { get; init; }
    public required string CharterText { get; init; }
    public required string ExampleBibleJson { get; init; }
    public string ExampleHandText { get; init; } = "";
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

    public async Task<ForgeResult> ForgeAsync(ForgeRequest request, OracleHistory history, NameRegistry? registry = null,
        Action<string>? progress = null, CancellationToken ct = default)
    {
        var started = DateTime.UtcNow;
        var result = new ForgeResult { Names = registry ?? new NameRegistry() };
        void Say(string s) { result.Log.Add(s); progress?.Invoke(s); }

        var hand = _packs.Tables.Draw(Rng.FromSeed(request.CampaignSeed, RngStreams.Oracle), history);
        result.Hand = hand;
        Say("The dice chose the bones of this adventure.");

        var statBlocks = _packs.StatBlockCr.Where(kv => kv.Value <= request.LevelMax + 2).OrderBy(kv => kv.Value).ThenBy(kv => kv.Key).ToList();
        var options = new BibleValidationOptions
        {
            Stage = BibleStage.Draft, Hand = hand, BanList = _packs.Names.BanList, Catalog = _packs.Catalog,
            StatBlockCr = _packs.StatBlockCr, KnownItemIds = _packs.ItemIds,
        };
        var knownKinds = _packs.Catalog.LocationKinds.Keys.ToList();
        var knownStat = _packs.StatBlockCr.Keys.ToList();

        var stable = new StringBuilder();
        stable.AppendLine("# What the world builder can make").AppendLine(_packs.Catalog.DescribeForPrompt()).AppendLine();
        stable.AppendLine("# Stat blocks you may use (id: challenge rating)");
        stable.AppendLine(string.Join(", ", statBlocks.Select(kv => $"{kv.Key}: {kv.Value:0.###}"))).AppendLine();
        stable.AppendLine("# Example (format and depth only; share nothing with it)");
        if (_packs.ExampleHandText.Length > 0) stable.AppendLine("Example hand:").AppendLine(_packs.ExampleHandText);
        stable.AppendLine("Example bible:").AppendLine(_packs.ExampleBibleJson);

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
        var structured = await _model.CompleteStructuredAsync<AdventureBible>(modelRequest, draft =>
        {
            lastReport = BibleValidator.Validate(draft, knownStat, knownKinds, options);
            var errors = lastReport.Errors.Select(p => $"[{p.Code}] {p.Path}: {p.Message}").ToList();
            Say(errors.Count == 0 ? "The draft holds together." : $"The draft has {errors.Count} problems; asking for repairs.");
            return errors;
        }, request.MaxRepairs, ct).ConfigureAwait(false);

        result.Repairs = structured.Repairs;
        result.FromFallback = structured.History.Any(h => h.Response.FromFallback);
        result.Report = lastReport;
        if (!structured.Ok || structured.Value is null)
        {
            result.Error = structured.Error ?? "The model did not produce a valid adventure.";
            result.Elapsed = DateTime.UtcNow - started;
            return result;
        }

        Say("Naming the people and places.");
        var naming = BibleNaming.Apply(structured.Value, new NameGenerator(_packs.Names), Rng.FromSeed(request.CampaignSeed, "names"), result.Names);
        if (naming.UnresolvedTokens.Count > 0)
            Say("Unresolved name tokens: " + string.Join(", ", naming.UnresolvedTokens.Distinct()));
        options.Stage = BibleStage.Named;
        var named = BibleValidator.Validate(naming.Bible, knownStat, knownKinds, options);
        result.Report = named;
        result.Bible = naming.Bible;
        result.Ok = named.Ok;
        if (!named.Ok) result.Error = string.Join("; ", named.Errors.Select(p => $"[{p.Code}] {p.Path}: {p.Message}"));
        result.Elapsed = DateTime.UtcNow - started;
        Say(result.Ok ? "The adventure is ready." : "The named adventure failed validation.");
        return result;
    }
}
