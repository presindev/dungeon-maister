using System;
using System.Linq;
using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Llm;

namespace DmGame.Game;

/// <summary>
/// <c>DM_MODEL=scripted</c>: an offline stand-in for the Dungeon Master built on the engine's
/// <see cref="ScriptedModel"/>. It answers every DM call with one of a handful of canned plans chosen by keywords
/// in the player's text (talk, a low-risk check, a high-stakes check, an ambush that starts a fight), so every UI
/// flow can be exercised without a subscription call. The plans go through the same validation as real ones.
/// </summary>
public sealed class ScriptedDm
{
    public ScriptedModel Model { get; } = new("scripted", "stand-in");
    /// <summary>The current view (for the protagonist's id and who is present). Set by the app once a session exists.</summary>
    public Func<SceneView?> View { get; set; } = () => null;
    private int _beat;

    public ScriptedDm(double delaySeconds = 1.2)
    {
        Model.Delay = TimeSpan.FromSeconds(delaySeconds);
        Model.Handler = Answer;
    }

    const string Marker = "=== PLAYER INPUT";

    private ModelResponse Answer(ModelRequest request)
    {
        string schema = request.JsonSchema ?? "";
        if (request.Role is "bible" or "summary" or "critic" || !schema.Contains("\"narration\""))
            return ModelResponse.Failure("scripted", "stand-in", ModelErrorKind.Unavailable, "the scripted stand-in does not answer this role");
        bool full = schema.Contains("\"interpretation\"");
        string input = "";
        int at = request.User.LastIndexOf(Marker, StringComparison.Ordinal);
        if (at >= 0)
        {
            int nl = request.User.IndexOf('\n', at);
            input = nl >= 0 ? request.User[(nl + 1)..] : "";
            int next = input.IndexOf("\n===", StringComparison.Ordinal);
            if (next >= 0) input = input[..next];
        }
        var plan = full ? Plan(input.Trim().ToLowerInvariant(), schema.Contains("\"cost\"")) : Beat();
        if (Godot.OS.GetEnvironment("DM_SCRIPT_TRACE") == "1") Godot.GD.Print($"[scripted] role {request.Role} full {full} input '{input.Trim()}' -> {plan.ToJsonString()[..System.Math.Min(260, plan.ToJsonString().Length)]}");
        return new ModelResponse { Text = plan.ToJsonString(), Provider = "scripted", Model = "stand-in" };
    }

    static readonly string[] Beats =
    {
        "Frost creaks in the mooring ropes. Somewhere down the towpath an ox complains, and the smell of frying dough drifts between the barges.",
        "The light shifts on the grey ice. Nobody here is in a hurry except the cold.",
        "A door bangs somewhere behind you, and the quiet afterwards has the particular quality of people listening.",
    };

    private JsonObject Beat()
    {
        var o = new JsonObject { ["narration"] = Beats[_beat++ % Beats.Length], ["speech"] = new JsonArray(), ["effects"] = new JsonArray(), ["proposals"] = new JsonArray() };
        if (Npc() is { } npc && _beat % 2 == 1)
            ((JsonArray)o["speech"]!).Add(new JsonObject { ["speaker_id"] = npc.Id, ["text"] = "You're the new guard, then. Mind the ice by the third barge; it only looks solid." });
        return o;
    }

    private CreatureView? Npc(string? preferId = null)
    {
        var v = View();
        if (v is null) return null;
        var candidates = v.Creatures.Where(c => c.HpBand != "dead" && c.Attitude != "hostile" && c.CreatureType is "" or "humanoid").ToList();
        return candidates.FirstOrDefault(c => c.Id == (preferId ?? v.ConversationWith)) ?? candidates.FirstOrDefault();
    }

    static JsonObject Base(string narration, string resolution, string? actor, string actKind = "attempt")
    {
        var acts = new JsonArray();
        if (actor is not null)
            acts.Add(new JsonObject { ["kind"] = actKind, ["actor_id"] = actor, ["goal"] = "what the player described", ["approach"] = "as described", ["target_ids"] = new JsonArray() });
        return new JsonObject
        {
            ["narration"] = narration, ["speech"] = new JsonArray(),
            ["interpretation"] = new JsonObject { ["summary"] = "scripted stand-in turn", ["acts"] = acts },
            ["resolution"] = resolution, ["effects"] = new JsonArray(), ["proposals"] = new JsonArray(), ["time_minutes"] = 1, ["cited_ids"] = new JsonArray(), ["dm_notes"] = "",
        };
    }

    static JsonObject Branch(string narration, params JsonObject[] effects) => new()
    {
        ["narration"] = narration, ["speech"] = new JsonArray(), ["effects"] = new JsonArray(effects.Select(e => (JsonNode)e).ToArray()), ["proposals"] = new JsonArray(),
    };

    static JsonArray Ids(params string[] ids) => new(ids.Select(i => (JsonNode)i!).ToArray());

    static bool Has(string text, params string[] words) => words.Any(text.Contains);

    private JsonObject Plan(string text, bool combat)
    {
        string hero = View()?.PlayerId ?? "";
        JsonObject plan;
        if (combat)
        {
            plan = Base("You try it, fast, before anyone can think better of it; the moment passes without anything giving way.", "none", hero);
            plan["cost"] = "action";
            return plan;
        }
        if (Has(text, "ambush", "rats", "something moves", "kick the", "fight"))
        {
            plan = Base("Something grey and fast comes out from under the nearest sledge, teeth first, and it is the size of a terrier.", "none", hero);
            var fx = (JsonArray)plan["effects"]!;
            fx.Add(new JsonObject { ["type"] = "spawn_creature", ["new_id"] = "new:rat_a", ["stat_block"] = "giant_rat", ["where"] = "near:" + hero, ["attitude"] = "hostile" });
            // one rat: two with pack tactics can drop a level-1 hero before the first turn, which makes a poor rehearsal
            fx.Add(new JsonObject { ["type"] = "start_encounter", ["hostile_ids"] = Ids("new:rat_a"), ["tactics"] = "aggressive" });
            return plan;
        }
        if (Has(text, "persuade", "convince", "lie", "bribe", "bluff", "talk my way", "insist"))
        {
            plan = Base("You square your shoulders and put it to them plainly, in the voice of someone who expects to be believed.", "check", hero);
            var ok = Branch("A long look, then a grunt that is nearly a laugh. The pencil comes down and the question is struck through.",
                new JsonObject { ["type"] = "grant_inspiration", ["target_ids"] = Ids(hero), ["reason"] = "a bold piece of cheek that worked" });
            var bad = Branch("The pencil does not move. You have been written down, and underlined, and everyone on the towpath watched it happen.");
            plan["check"] = new JsonObject
            {
                ["actor_id"] = hero, ["ability"] = "cha", ["skill"] = "persuasion", ["dc"] = 15, ["advantage"] = "none", ["basis"] = "a hard sell to a careful official",
                ["rule_ids"] = new JsonArray(), ["stakes"] = "Win them over and the awkward question goes away. Fail and it goes in the book, with your name beside it.",
                ["risk"] = "high", ["on_success"] = ok, ["on_failure"] = bad,
            };
            return plan;
        }
        if (Has(text, "climb", "shove", "push", "force", "heave", "lift", "jump", "break"))
        {
            plan = Base("You set your shoulder to it and heave, boots scraping for purchase on the frozen planks.", "check", hero);
            var ok = Branch("Ice cracks like a dropped plate and the thing lurches free. A few of the bargefolk actually clap.");
            var bad = Branch("Your boots go out from under you and the planks come up to meet your shoulder.",
                new JsonObject { ["type"] = "damage", ["target_ids"] = Ids(hero), ["dice"] = "1d4", ["damage_type"] = "bludgeoning" });
            plan["check"] = new JsonObject
            {
                ["actor_id"] = hero, ["ability"] = "str", ["skill"] = "athletics", ["dc"] = 10, ["advantage"] = "none", ["basis"] = "frozen fast but not heavy",
                ["rule_ids"] = new JsonArray(), ["stakes"] = "Free it cleanly, or slip and pay for it with a bruise.", ["risk"] = "low", ["on_success"] = ok, ["on_failure"] = bad,
            };
            return plan;
        }
        bool question = text.EndsWith('?') || Has(text, "what ", "who ", "where ", "why ", "how ");
        var npc = Npc();
        plan = Base(question
            ? "Breath smokes in the cold while the question hangs there. Out on the ice somebody is breaking a path with a pole, one slow knock at a time."
            : "The towpath takes that in. A goose objects from somewhere under a tarpaulin, and the frozen washing ticks on its line.",
            "none", hero, question ? "ask_npc" : "say");
        if (npc is not null)
            ((JsonArray)plan["speech"]!).Add(new JsonObject
            {
                ["speaker_id"] = npc.Id,
                ["text"] = question ? "Fourteen sledges loaded and not one of them moving. Ask the captain why; I only count what I am shown." : "Hm. Stand where I can see you and we will get along.",
            });
        return plan;
    }
}
