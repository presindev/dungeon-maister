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
    public string Narration { get; set; } = "";
    public List<SpokenLine> Speech { get; set; } = new();
    public List<DmEffect> Effects { get; set; } = new();
    public List<Proposal> Proposals { get; set; } = new();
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
    private static readonly Lazy<string> Full = new(() => Build(combat: false).ToJsonString());
    private static readonly Lazy<string> Combat = new(() => Build(combat: true).ToJsonString());

    /// <summary>The schema text. Stable across calls so the provider's prompt cache keeps working.</summary>
    public static string Json(bool combat = false) => combat ? Combat.Value : Full.Value;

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
        ["target_ids"] = Arr(Str(), "Creatures affected (damage, heal, condition, forced_move, buff, set_attitude, grant_inspiration, grant_xp, move_creature)."),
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
        ["name"] = Str("Leave empty to let the engine mint a name; or a plain descriptor such as 'the hay-watcher'."),
        ["role"] = Str(),
        ["culture"] = Str(),
        ["where"] = Str("Placement: near:<entity or object id> | zone:<zone id> | exit:<exit id> | out_of_sight | leave"),
        ["attitude"] = Str("hostile | indifferent | friendly"),
        ["object_id"] = Str(),
        ["object_kind"] = Str("Catalog object kind (add_object)."),
        ["state"] = Str("open | closed | locked | unlocked | lit | unlit | broken | hidden | revealed"),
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
        ["subject"] = Str(), ["predicate"] = Str(), ["object"] = Str("An entity id."), ["value"] = Str("A literal value."),
        ["fact_kind"] = Str(null, new[] { "truth", "belief", "rumor", "intent", "claim" }),
        ["holder"] = Str(), ["visibility"] = Str(null, new[] { "dm_only", "party", "known_by" }),
        ["knowers"] = Arr(Str()), ["quote"] = Str("Verbatim span of your own narration or speech."), ["basis"] = Arr(Str()), ["supersedes"] = Str(),
        ["secret_id"] = Str(), ["clue_id"] = Str(), ["fact_id"] = Str(),
        ["by"] = Str(), ["to"] = Str(), ["terms"] = Str(), ["due_world_minutes"] = Int(), ["due_condition"] = Str(),
        ["promise_id"] = Str(), ["outcome"] = Str("kept | broken | released"),
        ["thread_id"] = Str(), ["title"] = Str(), ["thread_type"] = Str("quest | thread | threat | mystery | debt"), ["stakes"] = Str(),
        ["objectives"] = Arr(Str()), ["objective_done"] = Int(), ["resolved"] = Bool(), ["reason"] = Str(), ["linked"] = Arr(Str()),
        ["clock_id"] = Str(), ["delta"] = Int(), ["why"] = Str(), ["npc_id"] = Str(),
        ["axis"] = Str(null, new[] { "trust", "affection", "respect", "fear" }),
        ["alias"] = Str(), ["flag"] = Str(),
    }, "kind");

    private static JsonObject Branch(string description)
    {
        var o = Obj(new JsonObject
        {
            ["narration"] = Str("What happens on this outcome. 1-3 sentences."),
            ["speech"] = Speech(),
            ["effects"] = Arr(Effect()),
            ["proposals"] = Arr(ProposalSchema()),
        }, "narration", "speech", "effects", "proposals");
        o["description"] = description;
        return o;
    }

    private static JsonObject Build(bool combat)
    {
        var check = Obj(new JsonObject
        {
            ["actor_id"] = Str("The party member who rolls."),
            ["ability"] = Str(null, PlanVocabulary.Abilities),
            ["skill"] = Str("Rulepack skill id, or empty."),
            ["dc"] = Int("On the ladder: 5, 10, 15, 20, 25, 30."),
            ["advantage"] = Str(null, PlanVocabulary.AdvantageStates),
            ["basis"] = Str("Why this DC and advantage: scene facts, attitude, precedent."),
            ["rule_ids"] = Arr(Str()),
            ["stakes"] = Str("Said aloud before the roll: what success gets, what failure risks."),
            ["risk"] = Str("high = failure could mean combat, serious harm, a lost ally or item, or a closed path.", PlanVocabulary.Risks),
            ["on_success"] = Branch("Applied when the roll meets the DC."),
            ["on_failure"] = Branch("Applied when the roll misses. Must change the situation."),
            ["on_great_success"] = Branch("Optional: beat the DC by 5 or more."),
            ["on_bad_failure"] = Branch("Optional: miss the DC by 5 or more."),
        }, "actor_id", "ability", "skill", "dc", "advantage", "basis", "stakes", "risk", "on_success", "on_failure");

        var props = new JsonObject
        {
            ["narration"] = Str("Shown to the player at once. What happens up to the point of uncertainty. Typically 2-5 sentences."),
            ["speech"] = Speech(),
            ["interpretation"] = Obj(new JsonObject
            {
                ["summary"] = Str("One sentence: what the player is doing or asking."),
                ["acts"] = Arr(Obj(new JsonObject
                {
                    ["kind"] = Str(null, PlanVocabulary.ActKinds),
                    ["actor_id"] = Str(), ["goal"] = Str(), ["approach"] = Str(), ["target_ids"] = Arr(Str()),
                }, "kind", "actor_id", "goal", "approach", "target_ids")),
                ["act_tags"] = Arr(Str(null, ActTags.All), "Moral colour of what the protagonist actually did, if any."),
            }, "summary", "acts"),
            ["resolution"] = Str(null, PlanVocabulary.Resolutions),
            ["question"] = Str("Only with ask_player: one short question."),
            ["check"] = check,
        };
        if (combat) props["cost"] = Str("What the action costs this turn.", new[] { "action", "bonus", "free" });
        props["effects"] = Arr(Effect(), "Engine effects applied now, without a roll.");
        props["proposals"] = Arr(ProposalSchema(), "Story changes applied now.");
        props["time_minutes"] = Int("In-world minutes this takes (0 for talk and quick acts).");
        props["cited_ids"] = Arr(Str(), "Ids of facts, entities and rule cards you relied on.");
        props["dm_notes"] = Str("Private plan for next turn. Never shown to the player.");
        var required = new List<string> { "narration", "speech", "interpretation", "resolution", "effects", "proposals", "time_minutes", "cited_ids", "dm_notes" };
        if (combat) required.Add("cost");
        return Obj(props, required.ToArray());
    }
}
