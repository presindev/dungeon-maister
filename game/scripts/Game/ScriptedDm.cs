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
        string text = input.Trim().ToLowerInvariant();
        bool attempt = Has(text, FightWords) || Has(text, StoryWords) || Has(text, SocialWords) || Has(text, BodyWords) || Has(text, FailWords);
        JsonObject plan;
        if (request.Role == "dm_outcome") plan = Outcome(request.User, schema);
        else if (schema.Contains("\"route\""))
        {
            // lean talk call: answers plain talk whole, or writes the lead-in and hands the turn to the ruling call
            if (attempt) plan = new JsonObject { ["route"] = "ruling", ["narration"] = LeadIn(text), ["speech"] = new JsonArray() };
            else { var talk = Plan(text, false, false, false); plan = new JsonObject { ["route"] = "talk", ["narration"] = talk["narration"]!.DeepClone(), ["speech"] = talk["speech"]!.DeepClone() }; }
        }
        else if (!schema.Contains("\"speech\"")) plan = new JsonObject { ["narration"] = LeadIn(text) };   // lead-in call
        else if (!full) plan = Beat();
        else if (at < 0) plan = BeatPlan();
        else plan = Plan(text, schema.Contains("\"cost\""), schema.Contains("\"consequence\""), request.User.Contains("=== LEAD-IN"));
        FillRequired(plan, schema);
        if (Godot.OS.GetEnvironment("DM_SCRIPT_TRACE") == "1") Godot.GD.Print($"[scripted] role {request.Role} input '{input.Trim()}' -> {plan.ToJsonString()[..System.Math.Min(260, plan.ToJsonString().Length)]}");
        return new ModelResponse { Text = plan.ToJsonString(), Provider = "scripted", Model = "stand-in" };
    }

    /// <summary>
    /// The engine's schemas grow (a new required field such as <c>loose_end</c>): whatever this stand-in did not
    /// write is given its empty value, at the top level and inside the objects it did write, so a schema change
    /// never turns every scripted turn into a failure.
    /// </summary>
    static void FillRequired(JsonObject plan, string schema)
    {
        if (schema.Length == 0) return;
        try { if (JsonNode.Parse(schema) is JsonObject root) Fill(plan, root); } catch (System.Text.Json.JsonException) { }
    }

    static void Fill(JsonObject value, JsonObject schema)
    {
        if (schema["properties"] is not JsonObject props) return;
        if (schema["required"] is JsonArray required)
            foreach (var r in required)
            {
                string key = r?.GetValue<string>() ?? "";
                if (key.Length == 0 || value.ContainsKey(key) || props[key] is not JsonObject ps) continue;
                value[key] = Empty(ps);
            }
        foreach (var (key, child) in value.ToList())
            if (child is JsonObject co && props[key] is JsonObject cs) Fill(co, cs);
    }

    static JsonNode? Empty(JsonObject schema)
    {
        string type = schema["type"] switch { JsonValue v when v.TryGetValue<string>(out var t) => t, JsonArray a when a.Count > 0 => a[0]?.GetValue<string>() ?? "string", _ => "string" };
        if (schema["enum"] is JsonArray e && e.Count > 0) return e[0]?.DeepClone();
        switch (type)
        {
            case "array": return new JsonArray();
            case "object": { var o = new JsonObject(); Fill(o, schema); return o; }
            case "boolean": return false;
            case "integer": case "number": return 0;
            case "null": return null;
            default: return "";
        }
    }

    static readonly string[] FightWords = { "ambush", "rats", "something moves", "kick the", "fight" };
    /// <summary>Story levers for rehearsing flows: a milestone (XP), a companion joining, a deadly fall, a trip indoors, a change in the weather ("I watch the sky turn to storm").</summary>
    static readonly string[] StoryWords = { "milestone", "join me", "thin ice", "into the hold", "sky turn" };
    static readonly string[] SocialWords = { "persuade", "convince", "lie", "bribe", "bluff", "talk my way", "insist" };
    static readonly string[] BodyWords = { "climb", "shove", "push", "force", "heave", "lift", "jump", "break" };
    /// <summary>"garble": the stand-in answers with an invalid plan every time, so the turn fails (exercises the withdraw-everything path).</summary>
    static readonly string[] FailWords = { "garble" };

    static string LeadIn(string text) =>
        Has(text, FightWords) ? "You turn towards the sound, weight already on your front foot."
        : Has(text, StoryWords) ? "You make up your mind and do it before you can think better of it."
        : Has(text, SocialWords) ? "You square your shoulders and put it to them plainly, in the voice of someone who expects to be believed."
        : Has(text, FailWords) ? "You open your mouth, and for a moment the towpath waits."
        : "You set your shoulder to it and heave, boots scraping for purchase on the frozen planks.";

    /// <summary>The telling of an outcome after (or before) the roll: each branch is told with its binding consequence.</summary>
    static JsonObject Outcome(string user, string schema)
    {
        var told = new System.Collections.Generic.List<(string Name, string Text)>();
        foreach (var raw in user.Split('\n'))
        {
            int c = raw.IndexOf("Binding consequence:", StringComparison.Ordinal);
            if (c < 0) continue;
            string name = "";
            int t1 = raw.IndexOf('`'), t2 = t1 >= 0 ? raw.IndexOf('`', t1 + 1) : -1;
            if (t2 > t1) name = raw[(t1 + 1)..t2];
            told.Add((name, raw[(c + "Binding consequence:".Length)..].Trim()));
        }
        JsonObject One(string text) => new() { ["narration"] = text, ["speech"] = new JsonArray() };
        if (!schema.Contains("\"on_success\"") && !schema.Contains("\"on_failure\"")) return One(told.Count > 0 ? told[0].Text : "It is done.");
        var o = new JsonObject();
        foreach (var (name, text) in told) if (name.Length > 0) o[name] = One(text);
        return o;
    }

    /// <summary>A DM-initiated beat on the full schema (opening, arrival, after a rest, after a defeat): no player act.</summary>
    private JsonObject BeatPlan()
    {
        var plan = Base(Beats[_beat++ % Beats.Length], "none", null);
        if (Npc() is { } npc && _beat % 2 == 1)
            ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = npc.Id, ["text"] = "You're the new guard, then. Mind the ice by the third barge; it only looks solid." });
        return plan;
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
        ["consequence"] = narration, ["narration"] = narration, ["speech"] = new JsonArray(), ["effects"] = new JsonArray(effects.Select(e => (JsonNode)e).ToArray()), ["proposals"] = new JsonArray(),
    };

    static JsonArray Ids(params string[] ids) => new(ids.Select(i => (JsonNode)i!).ToArray());

    static bool Has(string text, params string[] words) => words.Any(text.Contains);

    private JsonObject Plan(string text, bool combat, bool lazy = false, bool leadInTold = false)
    {
        var plan0 = PlanCore(text, combat);
        if (plan0["check"] is JsonObject check)
        {
            foreach (string name in new[] { "on_success", "on_failure" })
                if (check[name] is JsonObject br) { if (lazy) { br.Remove("narration"); br.Remove("speech"); } else br.Remove("consequence"); }
            if (leadInTold) plan0["narration"] = "";   // the lead-in call already told it
        }
        if (lazy) plan0.Remove("cited_ids");
        if (Has(text, FailWords)) plan0["resolution"] = "check";   // a check without a check block: rejected, repaired the same way, the turn fails
        return plan0;
    }

    private JsonObject PlanCore(string text, bool combat)
    {
        string hero = View()?.PlayerId ?? "";
        JsonObject plan;
        if (combat)
        {
            plan = Base("You try it, fast, before anyone can think better of it; the moment passes without anything giving way.", "none", hero);
            plan["cost"] = "action";
            return plan;
        }
        if (Has(text, FightWords))
        {
            plan = Base("Something grey and fast comes out from under the nearest sledge, teeth first, and it is the size of a terrier.", "none", hero);
            var fx = (JsonArray)plan["effects"]!;
            // One rat: two with pack tactics can drop a level-1 hero before the first turn, which makes a poor rehearsal.
            // DM_SCRIPT_FOES="skeleton,wolf" rehearses against others (stat block ids).
            string foes = Godot.OS.GetEnvironment("DM_SCRIPT_FOES");
            var ids = new JsonArray();
            foreach (string foe in (foes == "" ? "giant_rat" : foes).Split(',', System.StringSplitOptions.RemoveEmptyEntries))
            {
                string id = "new:foe_" + (char)('a' + ids.Count);
                fx.Add(new JsonObject { ["type"] = "spawn_creature", ["new_id"] = id, ["stat_block"] = foe, ["where"] = "near:" + hero, ["attitude"] = "hostile" });
                ids.Add(id);
            }
            fx.Add(new JsonObject { ["type"] = "start_encounter", ["hostile_ids"] = ids, ["tactics"] = "aggressive" });
            return plan;
        }
        if (Has(text, "milestone"))
        {
            plan = Base("The bargefolk have watched you long enough to decide you will do. Somebody presses a hot pasty into your hand, which here is a kind of oath.", "auto_success", hero);
            ((JsonArray)plan["effects"]!).Add(new JsonObject { ["type"] = "grant_xp", ["target_ids"] = Ids(hero), ["xp"] = 100, ["reason"] = "earned the caravan's trust" });
            return plan;
        }
        if (Has(text, "join me"))
        {
            plan = Base("The drover looks at the ice, then at you, then spits for luck and picks up her goad.", "auto_success", hero);
            ((JsonArray)plan["effects"]!).Add(new JsonObject { ["type"] = "companion_join", ["companion_id"] = View()?.Creatures.FirstOrDefault(c => c.Appearance.ContainsKey("class"))?.Id ?? "npc:drover" });
            return plan;
        }
        if (Has(text, "thin ice"))
        {
            plan = Base("The ice says one word, flatly, and the canal opens under your boots. The cold is absolute.", "auto_success", hero);
            ((JsonArray)plan["effects"]!).Add(new JsonObject { ["type"] = "damage", ["target_ids"] = Ids(hero), ["dice"] = "2d10", ["damage_type"] = "cold" });
            return plan;
        }
        if (Has(text, "sky turn"))
        {
            plan = Base("The light goes the colour of slate, and the first cold breath of it comes over the ground.", "none", hero);
            ((JsonArray)plan["effects"]!).Add(new JsonObject { ["type"] = "set_weather", ["state"] = Dm.Core.Campaign.GameSession.Weathers.FirstOrDefault(w => text.Contains(w, System.StringComparison.OrdinalIgnoreCase)) ?? "rain" });
            return plan;
        }
        if (Has(text, "into the hold"))
        {
            plan = Base("You duck under the tarpaulin and go down the ladder into the dark belly of the great barge.", "auto_success", hero);
            ((JsonArray)plan["effects"]!).Add(new JsonObject { ["type"] = "travel_to", ["location_id"] = "loc:barge_hold" });
            return plan;
        }
        if (Has(text, SocialWords))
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
        if (Has(text, BodyWords))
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
        // "everyone": a second voice answers too (two bubbles in one turn)
        if (Has(text, "everyone", "all of you", "both of you") && View() is { } v && npc is not null &&
            v.Creatures.FirstOrDefault(c => c.Id != npc.Id && c.HpBand != "dead" && c.Attitude != "hostile" && c.CreatureType is "" or "humanoid") is { } second)
            ((JsonArray)plan["speech"]!).Add(new JsonObject { ["speaker_id"] = second.Id, ["text"] = "And I say the ice will hold another week, whatever the book says. Ask me again when you have walked it." });
        return plan;
    }
}
