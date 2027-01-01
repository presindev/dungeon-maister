using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Director;
using Dm.Core.Llm;
using Dm.Core.Tests.Story;

namespace Dm.Core.Tests.Director;

/// <summary>A campaign on a temporary database with a scripted model: no network, no saves under var/.</summary>
internal sealed class Harness : IDisposable
{
    public GamePacks Packs { get; } = GamePacks.Load(TestPaths.RepoRoot);
    public string DbPath { get; } = Path.Combine(Path.GetTempPath(), $"dm-session-{Guid.NewGuid():N}.sqlite");
    public CampaignStore Store { get; }
    public ScriptedModel Model { get; } = new();
    public GameSession Session { get; private set; } = null!;
    public NewCampaign Created { get; private set; } = null!;
    public SessionOptions Options { get; } = new() { BackgroundSummaries = false, CharacterFiles = false, Keeper = false, OneVoice = false, CombatFlavour = false, MinorNpcFastPath = false, Cast = false, Notebook = false, LeanTalk = false, LazyOutcomes = false, DmAfterRest = false, UtcNow = () => "2026-01-01T00:00:00Z" };

    public Harness() => Store = new CampaignStore(DbPath);

    public const string OpeningNarration = "Rain drums on the planks of the moorings and the lamps hiss. A woman with a ledger looks up from the gangway as you step ashore.";

    public static async Task<Harness> StartAsync(string heroClass = "fighter", string language = "en", Action<Harness>? configure = null, bool narrateOpening = true, string? biblePath = null)
    {
        var h = new Harness();
        configure?.Invoke(h);
        if (narrateOpening) h.Model.Enqueue(Plan(OpeningNarration));
        h.Created = await CampaignFactory.CreateAsync(h.Packs, h.Store, h.Model, new NewCampaignRequest
        {
            Seed = GamePacks.DemoSeed, Language = language, NarrateOpening = narrateOpening, BiblePath = biblePath,
            Hero = new HeroSpec { Name = "Mara Voss", Species = "human", Class = heroClass, Background = "soldier" },
        }, null, h.Options);
        h.Session = h.Created.Session;
        return h;
    }

    public GameSession Reopen() => GameSession.Open(Packs, Store, Model, Session.CampaignId, Session.BranchId, Options);

    public async Task<List<TurnUpdate>> Text(string text, string? addressee = null, string? requestId = null)
    {
        var list = new List<TurnUpdate>();
        await foreach (var u in Session.SubmitTextAsync(text, addressee, default, requestId)) list.Add(u);
        return list;
    }

    public async Task<List<TurnUpdate>> Stakes(bool proceed)
    {
        var list = new List<TurnUpdate>();
        await foreach (var u in Session.AnswerStakesAsync(proceed)) list.Add(u);
        return list;
    }

    public async Task<List<TurnUpdate>> Beats()
    {
        var list = new List<TurnUpdate>();
        await foreach (var u in Session.PendingDmBeatsAsync()) list.Add(u);
        return list;
    }

    /// <summary>Walks the leader to some reachable cell at least <paramref name="steps"/> cells away; returns the outcome.</summary>
    public CommandOutcome Walk(int steps)
    {
        var from = Session.State.Leader.Pos;
        for (int r = steps; r <= steps + 6; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    var o = Session.MoveTo(new GridPos(from.X + dx, from.Y + dy));
                    if (o.Ok && Session.State.Leader.Pos != from) return o;
                }
        throw new InvalidOperationException("No reachable cell near the leader.");
    }

    public static TurnResult Result(List<TurnUpdate> updates) => updates.Last(u => u.Kind is TurnUpdateKind.Completed or TurnUpdateKind.Failed).Result!;

    // ---- plan builders -------------------------------------------------------------------------

    public static JsonObject PlanObject(string narration, string resolution = "none", string actKind = "attempt", string? actor = null)
    {
        var acts = new JsonArray();
        if (actor is not null)
            acts.Add(new JsonObject { ["kind"] = actKind, ["actor_id"] = actor, ["goal"] = "test", ["approach"] = "test", ["target_ids"] = new JsonArray() });
        return new JsonObject
        {
            ["narration"] = narration, ["speech"] = new JsonArray(),
            ["interpretation"] = new JsonObject { ["summary"] = "test turn", ["acts"] = acts },
            ["resolution"] = resolution, ["effects"] = new JsonArray(), ["proposals"] = new JsonArray(), ["time_minutes"] = 0, ["cited_ids"] = new JsonArray(), ["dm_notes"] = "", ["loose_end"] = "", ["under_way"] = "",
        };
    }

    public static string Plan(string narration) => PlanObject(narration).ToJsonString();

    public static JsonObject Branch(string narration, params JsonObject[] effects) => new()
    {
        ["narration"] = narration, ["speech"] = new JsonArray(), ["effects"] = new JsonArray(effects.Select(e => (JsonNode)e).ToArray()), ["proposals"] = new JsonArray(),
    };

    public static JsonObject Check(string actor, string ability, string skill, int dc, string risk, JsonObject onSuccess, JsonObject onFailure, string stakes = "Succeed and it works; fail and there is a price to pay.") => new()
    {
        ["actor_id"] = actor, ["ability"] = ability, ["skill"] = skill, ["dc"] = dc, ["advantage"] = "none", ["basis"] = "a fair test of the approach",
        ["rule_ids"] = new JsonArray(), ["stakes"] = stakes, ["risk"] = risk, ["on_success"] = onSuccess, ["on_failure"] = onFailure,
    };

    public static JsonObject Effect(string type, params (string Key, JsonNode? Value)[] fields)
    {
        var o = new JsonObject { ["type"] = type };
        foreach (var (k, v) in fields) o[k] = v;
        return o;
    }

    public static JsonArray Ids(params string[] ids) => new(ids.Select(i => (JsonNode)i!).ToArray());

    public void Dispose()
    {
        Session?.Dispose();
        Store.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(DbPath); } catch (IOException) { }
    }
}
