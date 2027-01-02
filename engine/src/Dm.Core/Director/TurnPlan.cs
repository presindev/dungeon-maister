using System.Text.Json.Nodes;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>One speech act found in the player's input. Only <c>attempt</c> and accepted <c>offer</c>s may change state.</summary>
public sealed class PlanAct
{
    /// <summary>attempt | say | ask_dm | ask_npc | offer | hypothetical | meta</summary>
    public string Kind { get; set; } = "attempt";
    public string ActorId { get; set; } = "";
    public string Goal { get; set; } = "";
    public string Approach { get; set; } = "";
    public List<string> TargetIds { get; set; } = new();
}

public sealed class PlanInterpretation
{
    public string Summary { get; set; } = "";
    public List<PlanAct> Acts { get; set; } = new();
    /// <summary>Moral colour of what the protagonist did, from <see cref="ActTags"/>; companions judge it.</summary>
    public List<string> ActTags { get; set; } = new();
}

/// <summary>What happens on one side of a roll. Written, validated and stored before the dice are thrown.</summary>
public sealed class OutcomeBranch
{
    /// <summary>
    /// One binding sentence fixed before the roll: exactly what this outcome means. With lazy outcomes the narration
    /// is written from it after the roll and may not go beyond it; if that fails, this sentence is what is told.
    /// </summary>
    public string Consequence { get; set; } = "";
    /// <summary>The telling of this outcome: written before the roll (eager plans) or after it from <see cref="Consequence"/>.</summary>
    public string Narration { get; set; } = "";
    public List<SpokenLine> Speech { get; set; } = new();
    public List<DmEffect> Effects { get; set; } = new();
    public List<Proposal> Proposals { get; set; } = new();
    /// <summary>What stands differently for good on this outcome.</summary>
    public List<PlanChange> Changed { get; set; } = new();
}

/// <summary>Something of a place that is no longer as it was, and stays so: a gate pulled down, a bridge burnt.</summary>
public sealed class PlanChange
{
    /// <summary>A location id; empty means where the protagonist is.</summary>
    public string Place { get; set; } = "";
    public string Thing { get; set; } = "";
    public string Now { get; set; } = "";
}

public sealed class CheckPlan
{
    public string ActorId { get; set; } = "";
    /// <summary>str | dex | con | int | wis | cha</summary>
    public string Ability { get; set; } = "";
    /// <summary>A rulepack skill id, or empty for a plain ability check.</summary>
    public string Skill { get; set; } = "";
    public int Dc { get; set; } = 15;
    /// <summary>none | advantage | disadvantage</summary>
    public string Advantage { get; set; } = "none";
    /// <summary>Why this DC and this advantage state: the scene facts, attitude or precedent relied on.</summary>
    public string Basis { get; set; } = "";
    public List<string> RuleIds { get; set; } = new();
    /// <summary>What success gets and what failure risks, as the DM says it aloud before the roll.</summary>
    public string Stakes { get; set; } = "";
    /// <summary>low | high. High pauses for the player's go-ahead.</summary>
    public string Risk { get; set; } = "low";
    public OutcomeBranch OnSuccess { get; set; } = new();
    public OutcomeBranch OnFailure { get; set; } = new();
    /// <summary>Optional: beat the DC by 5 or more.</summary>
    public OutcomeBranch? OnGreatSuccess { get; set; }
    /// <summary>Optional: miss the DC by 5 or more.</summary>
    public OutcomeBranch? OnBadFailure { get; set; }
}

/// <summary>
/// The DM model's whole answer for one turn. Narration comes first so it can be streamed. The engine validates
/// everything (both branches of a check included) before any of it becomes real; the model never sees the roll.
/// </summary>
public sealed class TurnPlan
{
    /// <summary>
    /// Narration the lead-in call already told the player this turn (not written by the ruling call). It stands:
    /// the plan's own <see cref="Narration"/> continues from it.
    /// </summary>
    public string LeadIn { get; set; } = "";
    public string Narration { get; set; } = "";
    public List<SpokenLine> Speech { get; set; } = new();
    public PlanInterpretation Interpretation { get; set; } = new();
    /// <summary>none | auto_success | impossible | check | ask_player</summary>
    public string Resolution { get; set; } = "none";
    public string Question { get; set; } = "";
    public CheckPlan? Check { get; set; }
    /// <summary>Combat only: what the improvised action costs — action | bonus | free.</summary>
    public string Cost { get; set; } = "";
    public List<DmEffect> Effects { get; set; } = new();
    public List<Proposal> Proposals { get; set; } = new();
    public int TimeMinutes { get; set; }
    public List<string> CitedIds { get; set; } = new();
    public string DmNotes { get; set; } = "";
    /// <summary>A set-up this answer opened (a few plain words), or empty. Becomes an <c>open_thread</c> of type <c>loose_end</c>.</summary>
    public string LooseEnd { get; set; } = "";
    /// <summary>Trouble in motion here after this answer; empty when there is none, null when the answer does not say.</summary>
    public string? UnderWay { get; set; }
    /// <summary>What stands differently for good after this answer.</summary>
    public List<PlanChange> Changed { get; set; } = new();
    /// <summary>Loose ends this answer paid off or laid to rest. Each becomes a <c>close_thread</c>.</summary>
    public List<string> Settled { get; set; } = new();
    /// <summary>What the DM writes into a character's file itself: something that person has just learned, decided or now owes.</summary>
    public List<FileNote> Learned { get; set; } = new();
    /// <summary>Clocks whose portent this answer says it has shown; taken out of <see cref="Settled"/> and marked when the plan is applied.</summary>
    public List<string> PortentsShown { get; set; } = new();

    public IEnumerable<(string Name, OutcomeBranch Branch)> Branches()
    {
        if (Check is null) yield break;
        yield return ("on_success", Check.OnSuccess);
        yield return ("on_failure", Check.OnFailure);
        if (Check.OnGreatSuccess is { } g) yield return ("on_great_success", g);
        if (Check.OnBadFailure is { } b) yield return ("on_bad_failure", b);
    }
}

public static class PlanVocabulary
{
    public static readonly string[] ActKinds = { "attempt", "say", "ask_dm", "ask_npc", "offer", "hypothetical", "meta" };
    public static readonly string[] Resolutions = { "none", "auto_success", "impossible", "check", "ask_player" };
    public static readonly string[] Abilities = { "str", "dex", "con", "int", "wis", "cha" };
    public static readonly string[] AdvantageStates = { "none", "advantage", "disadvantage" };
    public static readonly string[] Risks = { "low", "high" };
    public static readonly string[] Costs = { "", "action", "bonus", "free" };
}

/// <summary>Builds the JSON Schema for <see cref="TurnPlan"/> (the subset the providers and <c>JsonSchemaValidator</c> enforce).</summary>
public static class TurnPlanSchema
{
    private static readonly Lazy<string> Full = new(() => Build(combat: false, lazy: false).ToJsonString());
    private static readonly Lazy<string> Combat = new(() => Build(combat: true, lazy: false).ToJsonString());
    private static readonly Lazy<string> LazyFull = new(() => Build(combat: false, lazy: true).ToJsonString());

    /// <summary>The schema text. Stable across calls so the provider's prompt cache keeps working.</summary>
    public static string Json(bool combat = false) => combat ? Combat.Value : Full.Value;

    /// <summary>
    /// The ruling schema with lazy outcomes: each branch carries one binding <c>consequence</c> sentence, its effects
    /// and proposals; the outcome narration is written after the roll.
    /// </summary>
    public static string JsonLazy() => LazyFull.Value;

    /// <summary>The lean talk schema: <c>route</c> first (talk | ruling), then narration and speech.</summary>
    public static readonly string Lean = Obj(new JsonObject
    {
        ["route"] = Str("talk = you answer this turn completely here. ruling = it needs the full Dungeon Master (see the task).", new[] { "talk", "ruling" }),
        ["narration"] = Str("What the protagonist perceives. With ruling: only the lead-in."),
        ["speech"] = Speech(),
        ["loose_end"] = Str(LooseEndHelp),
        ["settled"] = Arr(Str(), SettledHelp),
        ["dm_notes"] = Str("Optional: one or two private lines for next turn."),
    }, "route", "narration", "speech", "loose_end").ToJsonString();

    internal const string LooseEndHelp = "Always present. Empty (\"\") unless what you just told shows something unexplained that the player will expect to hear of again " +
        "(someone's unfinished business, an odd object, a sound or event with no cause given, an offer left hanging): then name it in a few plain words. Scenery and colour that ask no question are not loose ends.";
    internal const string UnderWayHelp = "Always present. Empty (\"\") unless, when this answer ends, something is in motion here that will get worse or come to a head within minutes if nobody acts " +
        "(water rising, fire, a beast loose, a thing giving way, a weapon raised): then one or two plain sentences, only what anyone here can see: how it stands, and what it comes to next. Not a quarrel, a wish or a deadline later in the day.";
    internal const string SettledHelp = "Ids of loose ends [thr:…] listed in the director's note that this answer pays off or lays to rest in the fiction, and the [clk:…] of a portent from that note that this answer has shown or somebody has told.";

    /// <summary>The lead-in schema: narration only.</summary>
    public static readonly string LeadIn = Obj(new JsonObject { ["narration"] = Str("The lead-in: 1-2 sentences.") }, "narration").ToJsonString();

    /// <summary>The outcome-narration schema for the named branches (<c>on_success</c>, <c>on_failure</c>, …).</summary>
    public static string Outcome(IEnumerable<string> branchNames)
    {
        var props = new JsonObject();
        var names = branchNames.ToArray();
        foreach (string n in names)
            props[n] = Obj(new JsonObject { ["narration"] = Str("1-3 sentences telling this outcome."), ["speech"] = Speech() }, "narration", "speech");
        return Obj(props, names).ToJsonString();
    }

    private static JsonObject Str(string? description = null, string[]? oneOf = null)
    {
        var o = new JsonObject { ["type"] = "string" };
        if (description is not null) o["description"] = description;
        if (oneOf is not null) o["enum"] = new JsonArray(oneOf.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());
        return o;
    }
    private static JsonObject Int(string? description = null)
    {
        var o = new JsonObject { ["type"] = "integer" };
        if (description is not null) o["description"] = description;
        return o;
    }
    private static JsonObject Bool(string? description = null)
    {
        var o = new JsonObject { ["type"] = "boolean" };
        if (description is not null) o["description"] = description;
        return o;
    }
    private static JsonObject Arr(JsonNode items, string? description = null)
    {
        var o = new JsonObject { ["type"] = "array", ["items"] = items };
        if (description is not null) o["description"] = description;
        return o;
    }
    private static JsonObject Obj(JsonObject properties, params string[] required)
    {
        var o = new JsonObject { ["type"] = "object", ["properties"] = properties, ["additionalProperties"] = false };
        if (required.Length > 0) o["required"] = new JsonArray(required.Select(v => (JsonNode)JsonValue.Create(v)!).ToArray());
        return o;
    }

    private static JsonObject Speech() => Arr(Obj(new JsonObject
    {
        ["speaker_id"] = Str("Id of an NPC or companion present in the scene."),
        ["text"] = Str("Only the spoken words, from what this character knows."),
    }, "speaker_id", "text"));

    private static JsonObject Effect() => Obj(new JsonObject
    {
        ["type"] = Str("Engine effect type.", DmEffect.Types),
        ["target_ids"] = Arr(Str(), "Creatures affected (damage, heal, condition, forced_move, buff, set_attitude, grant_inspiration, grant_xp, move_creature, cast_spell, use_feature)."),
        ["source_id"] = Str("Creature causing it, if any."),
        ["dice"] = Str("Dice such as 1d6 or 2d10 (damage, heal, temp_hp)."),
        ["damage_type"] = Str(),
        ["save_ability"] = Str("If the target may save: str|dex|con|int|wis|cha."),
        ["half_on_save"] = Bool(),
        ["condition"] = Str("Rulepack condition id."),
        ["duration_rounds"] = Int(),
        ["duration_minutes"] = Int(),
        ["feet"] = Int(),
        ["direction"] = Str("away | toward (forced_move, relative to source_id)."),
        ["stat"] = Str("buff: ac | attack | save | check | speed"),
        ["value"] = Int("buff: bonus or penalty."),
        ["item_id"] = Str("A rulepack item id, or an item: id from the story."),
        ["item_name"] = Str("For a new narrative item: plain descriptive name."),
        ["one_line"] = Str("One line describing a new item, creature or object."),
        ["qty"] = Int(),
        ["from_id"] = Str("Who or what gives (creature id, object id or location id)."),
        ["to_id"] = Str("Who receives."),
        ["coins_cp"] = Int("Amount in copper pieces (1 gp = 100, 1 sp = 10)."),
        ["new_id"] = Str("Placeholder such as new:watcher for a spawned creature; use {new:watcher} in prose for its name."),
        ["stat_block"] = Str("Stat block id from the allowed list."),
        ["armed_with"] = Str("spawn_creature: the one weapon they visibly hold, when it is not the stat block's own: 'fleshing hook', 'boat pole'. It is what they then fight with."),
        ["name"] = Str("Leave empty to let the engine mint a name; or a plain descriptor such as 'the hay-watcher'."),
        ["role"] = Str(),
        ["culture"] = Str(),
        ["where"] = Str("Placement: near:<entity or object id> | zone:<zone id> | exit:<exit id> | out_of_sight | leave (walk_to: where the party walks)"),
        ["attitude"] = Str("hostile | indifferent | friendly"),
        ["object_id"] = Str(),
        ["object_kind"] = Str("Catalog object kind (add_object)."),
        ["state"] = Str("open | closed | locked | unlocked | lit | unlit | broken | hidden | revealed; for spawn_creature, only if they are wounded: hurt | badly_hurt; for set_weather: clear | overcast | rain | storm | fog | snow"),
        ["description"] = Str("New visible description of the object."),
        ["hostile_ids"] = Arr(Str()),
        ["surprised_ids"] = Arr(Str()),
        ["tactics"] = Str("aggressive | defensive | capture | flee_when_bloodied | protect:<id>"),
        ["outcome"] = Str("end_encounter: surrender | flee | parley"),
        ["companion_id"] = Str(),
        ["xp"] = Int(),
        ["location_id"] = Str(),
        ["exit_id"] = Str(),
        ["rest_kind"] = Str("short | long"),
        ["spell_id"] = Str("cast_spell: rulepack spell id."),
        ["ritual"] = Bool("cast_spell: as a ritual (ten minutes, no slot)."),
        ["feature_id"] = Str("use_feature: the feature's id."),
        ["minutes"] = Int(),
        ["ending_id"] = Str(),
        ["reason"] = Str(),
        ["fact_ids"] = Arr(Str()),
    }, "type");

    private static JsonObject ProposalSchema() => Obj(new JsonObject
    {
        ["kind"] = Str("Story proposal kind.", ProposalKinds.All),
        ["entity_id"] = Str(), ["name"] = Str(), ["short_name"] = Str(), ["entity_kind"] = Str("npc | location | item | faction"),
        ["one_line"] = Str(), ["role"] = Str(), ["culture"] = Str(),
        ["presence"] = Str("introduce_entity of a person: here if they stand in this scene; elsewhere or dead if they are only spoken of.", new[] { "here", "elsewhere", "dead" }),
        ["subject"] = Str(), ["predicate"] = Str(), ["object"] = Str("An entity id."), ["value"] = Str("A literal value."),
        ["fact_kind"] = Str(null, new[] { "truth", "belief", "rumor", "intent", "claim" }),
        ["holder"] = Str(), ["visibility"] = Str(null, new[] { "dm_only", "party", "known_by" }),
        ["knowers"] = Arr(Str()), ["quote"] = Str("Verbatim span of your own narration or speech; for a promise by the protagonist, of the player's input."), ["basis"] = Arr(Str()), ["supersedes"] = Str(),
        ["secret_id"] = Str(), ["clue_id"] = Str(), ["fact_id"] = Str(),
        ["by"] = Str(), ["to"] = Str(), ["terms"] = Str(), ["due_world_minutes"] = Int(), ["due_condition"] = Str(),
        ["promise_id"] = Str(), ["outcome"] = Str("kept | broken | released"),
        ["thread_id"] = Str(), ["title"] = Str(), ["thread_type"] = Str("quest | thread | threat | mystery | debt | loose_end"), ["stakes"] = Str(),
        ["objectives"] = Arr(Str()), ["objective_done"] = Int(), ["resolved"] = Bool(), ["reason"] = Str(), ["linked"] = Arr(Str()),
        ["clock_id"] = Str(), ["delta"] = Int(), ["why"] = Str(), ["npc_id"] = Str(),
        ["axis"] = Str(null, new[] { "trust", "affection", "respect", "fear" }),
        ["alias"] = Str(), ["flag"] = Str(),
    }, "kind");

    private static JsonObject Changed() => Arr(Obj(new JsonObject
    {
        ["place"] = Str("Location id [loc:…] it belongs to; empty = here."),
        ["thing"] = Str("The thing, in two or three plain words, named as before if it is already listed as changed."),
        ["now"] = Str("How it stands from now on, one short sentence, only what anybody there can see."),
    }, "thing", "now"), "Only when something of a place is broken, burnt, opened for good, taken down, put out or put right again, here or in another place. Not people, moods, things carried, or what will have passed in an hour.");

    private static JsonObject LazyBranch(string description)
    {
        var o = Obj(new JsonObject
        {
            ["consequence"] = Str("One binding sentence: exactly what this outcome means in the fiction (who does what, what is gained or lost). The telling is written from it after the roll and may not go beyond it."),
            ["effects"] = Arr(Effect()),
            ["proposals"] = Arr(ProposalSchema()),
            ["changed"] = Changed(),
        }, "consequence");
        o["description"] = description;
        return o;
    }

    private static JsonObject Branch(string description)
    {
        var o = Obj(new JsonObject
        {
            ["narration"] = Str("What happens on this outcome. 1-3 sentences."),
            ["speech"] = Speech(),
            ["effects"] = Arr(Effect()),
            ["proposals"] = Arr(ProposalSchema()),
            ["changed"] = Changed(),
        }, "narration", "speech", "effects", "proposals");
        o["description"] = description;
        return o;
    }

    private static JsonObject Build(bool combat, bool lazy)
    {
        Func<string, JsonObject> branch = lazy ? LazyBranch : Branch;
        var checkProps = new JsonObject
        {
            ["actor_id"] = Str("The party member who rolls."),
            ["ability"] = Str(null, PlanVocabulary.Abilities),
            ["skill"] = Str("Rulepack skill id, or empty."),
            ["dc"] = Int("On the ladder: 5, 10, 15, 20, 25, 30."),
            ["advantage"] = Str(null, PlanVocabulary.AdvantageStates),
        };
        if (lazy)
        {
            // Written first and shown to the player as soon as it has streamed, while the consequences are still being written.
            checkProps["risk"] = Str("high = failure could mean combat, serious harm, a lost ally or item, or a closed path.", PlanVocabulary.Risks);
            checkProps["stakes"] = Str("Said aloud before the roll: what success gets, what failure risks.");
            checkProps["basis"] = Str("Why this DC and advantage, in one short clause: scene fact, attitude, precedent.");
            checkProps["rule_ids"] = Arr(Str());
        }
        else
        {
            checkProps["basis"] = Str("Why this DC and advantage, in one short clause: scene fact, attitude, precedent.");
            checkProps["rule_ids"] = Arr(Str());
            checkProps["stakes"] = Str("Said aloud before the roll: what success gets, what failure risks.");
            checkProps["risk"] = Str("high = failure could mean combat, serious harm, a lost ally or item, or a closed path.", PlanVocabulary.Risks);
        }
        checkProps["on_success"] = branch("Applied when the roll meets the DC.");
        checkProps["on_failure"] = branch("Applied when the roll misses. Must change the situation.");
        checkProps["on_great_success"] = branch("Optional: beat the DC by 5 or more.");
        checkProps["on_bad_failure"] = branch("Optional: miss the DC by 5 or more.");
        var check = Obj(checkProps, "actor_id", "ability", "skill", "dc", "advantage", "stakes", "risk", "on_success", "on_failure");

        var narration = Str(lazy
                ? "Shown to the player at once: what happens, up to the point of uncertainty if there is a check. If a lead-in was already told, only what follows it (empty for a check)."
                : "Shown to the player at once. What happens up to the point of uncertainty. Typically 2-5 sentences.");
        var interpretation = Obj(new JsonObject
        {
            ["summary"] = Str("One sentence: what the player is doing or asking."),
            ["acts"] = Arr(Obj(new JsonObject
            {
                ["kind"] = Str(null, PlanVocabulary.ActKinds),
                ["actor_id"] = Str(), ["goal"] = Str(), ["approach"] = Str(), ["target_ids"] = Arr(Str()),
            }, "kind")),
            ["act_tags"] = Arr(Str(null, ActTags.All), "Moral colour of what the protagonist actually did, if any."),
        }, "summary", "acts");
        var props = new JsonObject();
        if (lazy)
        {
            // Decision first: the resolution, and for a check its skill, difficulty and stakes, lead the answer.
            props["resolution"] = Str(null, PlanVocabulary.Resolutions);
            props["check"] = check;
            props["narration"] = narration;
            props["speech"] = Speech();
            props["question"] = Str("Only with ask_player: one short question.");
            props["interpretation"] = interpretation;
        }
        else
        {
            props["narration"] = narration;
            props["speech"] = Speech();
            props["interpretation"] = interpretation;
            props["resolution"] = Str(null, PlanVocabulary.Resolutions);
            props["question"] = Str("Only with ask_player: one short question.");
            props["check"] = check;
        }
        if (combat) props["cost"] = Str("What the action costs this turn.", new[] { "action", "bonus", "free" });
        props["effects"] = Arr(Effect(), "Engine effects applied now, without a roll.");
        props["proposals"] = Arr(ProposalSchema(), "Story changes applied now.");
        props["time_minutes"] = Int("In-world minutes this takes (0 for talk and quick acts).");
        if (!lazy) props["cited_ids"] = Arr(Str(), "Ids of facts, entities and rule cards you relied on.");
        props["loose_end"] = Str(TurnPlanSchema.LooseEndHelp);
        if (!combat) props["under_way"] = Str(TurnPlanSchema.UnderWayHelp);
        props["changed"] = Changed();
        props["settled"] = Arr(Str(), TurnPlanSchema.SettledHelp);
        if (!combat) props["learned"] = Arr(Obj(new JsonObject { ["who"] = Str("Id of a named character who is here."), ["text"] = Str("One plain sentence with names: what they now know, decided, ruled or owe.") }, "who", "text"),
            "Optional, usually empty. Your own entry in a character's file, for something in this answer that they will have to remember later and that is easy to lose: what they learned, what they decided, what they now owe or are owed. At most two.");
        props["dm_notes"] = Str("Private plan for next turn, two or three lines. Never shown to the player.");
        // Only what the engine cannot default is required: an absent list is an empty list, absent minutes are 0.
        var required = lazy
            ? new List<string> { "narration", "speech", "interpretation", "resolution" }
            : new List<string> { "narration", "speech", "interpretation", "resolution", "effects", "proposals", "time_minutes", "cited_ids", "dm_notes" };
        if (combat) required.Add("cost");
        else required.AddRange(new[] { "loose_end", "under_way" });
        return Obj(props, required.ToArray());
    }
}

/// <summary>An entry the DM writes into a character's file.</summary>
public sealed class FileNote
{
    public string Who { get; set; } = "";
    public string Text { get; set; } = "";
}
