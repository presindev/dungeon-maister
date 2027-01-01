using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;
using Dm.Core.Story;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.World;
using Dm.Core.World.Spatial;
using RulesAttitude = Dm.Core.Rules.Attitude;
using WorldPathfinder = Dm.Core.World.Spatial.Pathfinder;

namespace Dm.Core.Director;

/// <summary>
/// One engine effect proposed by the DM model: a flat record whose <see cref="Type"/> selects which fields matter.
/// The vocabulary is closed (<see cref="Types"/>); every effect is validated against the live state before any
/// effect of the plan is applied, and executed only by engine code.
/// </summary>
public sealed class DmEffect
{
    public static readonly string[] Types =
    {
        "damage", "heal", "temp_hp", "condition", "remove_condition", "buff", "forced_move",
        "give_item", "take_item", "transfer_coins", "spawn_creature", "move_creature", "set_object_state", "add_object",
        "set_attitude", "start_encounter", "end_encounter", "companion_join", "companion_leave", "grant_inspiration", "grant_xp",
        "walk_to", "travel_to", "rest", "advance_time", "set_weather", "end_adventure", "cast_spell", "use_feature",
    };

    public string Type { get; set; } = "";
    public List<string> TargetIds { get; set; } = new();
    public string? SourceId { get; set; }
    public string? Dice { get; set; }
    public string? DamageType { get; set; }
    public string? SaveAbility { get; set; }
    public bool? HalfOnSave { get; set; }
    public string? Condition { get; set; }
    public int? DurationRounds { get; set; }
    public int? DurationMinutes { get; set; }
    public int? Feet { get; set; }
    public string? Direction { get; set; }
    public string? Stat { get; set; }
    public int? Value { get; set; }
    public string? ItemId { get; set; }
    public string? ItemName { get; set; }
    public string? OneLine { get; set; }
    public int? Qty { get; set; }
    public string? FromId { get; set; }
    public string? ToId { get; set; }
    public long? CoinsCp { get; set; }
    public string? NewId { get; set; }
    public string? StatBlock { get; set; }
    /// <summary>spawn_creature: what the newcomer visibly fights with when it is not the usual gear of the stat block.</summary>
    public string? ArmedWith { get; set; }
    public string? Name { get; set; }
    public string? Role { get; set; }
    public string? Culture { get; set; }
    public string? Where { get; set; }
    public string? Attitude { get; set; }
    public string? ObjectId { get; set; }
    public string? ObjectKind { get; set; }
    public string? State { get; set; }
    public string? Description { get; set; }
    public List<string> HostileIds { get; set; } = new();
    public List<string> SurprisedIds { get; set; } = new();
    public string? Tactics { get; set; }
    public string? Outcome { get; set; }
    public string? CompanionId { get; set; }
    public int? Xp { get; set; }
    public string? LocationId { get; set; }
    public string? ExitId { get; set; }
    public string? RestKind { get; set; }
    public string? SpellId { get; set; }
    public bool? Ritual { get; set; }
    public string? FeatureId { get; set; }
    public int? Minutes { get; set; }
    public string? EndingId { get; set; }
    public string? Reason { get; set; }
    public List<string> FactIds { get; set; } = new();
}

/// <summary>What the validator knows about the plan around one effect list.</summary>
public sealed class EffectScope
{
    /// <summary>Placeholders (<c>new:x</c>) declared by spawn_creature effects or introduce_entity proposals in the same plan path.</summary>
    public HashSet<string> NewIds { get; } = new();
    /// <summary>The stat block each spawn_creature placeholder of the plan will be built from (for the encounter budget).</summary>
    public Dictionary<string, string> NewStatBlocks { get; } = new();
    /// <summary>The effects sit in a branch of a rolled check (bolder swings are allowed there).</summary>
    public bool InBranch { get; set; }
    /// <summary>The acting party member, used as the default source.</summary>
    public string ActorId { get; set; } = "";
    /// <summary>Those the player strikes at of their own will: the limit on what the table throws at a small party does not protect them from it.</summary>
    public HashSet<string> ChosenFoes { get; } = new();
    /// <summary>People an earlier effect of the same list has brought here, with the place they come from.</summary>
    public Dictionary<string, string> Arrived { get; } = new();
    /// <summary>Path for messages: "effects" or "check.on_failure.effects".</summary>
    public string Path { get; set; } = "effects";
}

/// <summary>Validates and applies <see cref="DmEffect"/>s against a <see cref="GameSession"/>.</summary>
public static class EffectOps
{
    /// <summary>"The Crews of Hononea", "the boatmen": a group under one name takes a plural verb.</summary>
    private static readonly System.Text.RegularExpressions.Regex ManyOf = new(@"^the\s+((?!of\b)[\w'-]+\s+)*?([\w-]*[^\Wsui]s|[\w-]*men|people|folk)(\s+of\b.*)?$",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static bool IsMany(string name) => ManyOf.IsMatch(name);

    private static readonly string[] ObjectStates = { "open", "closed", "locked", "unlocked", "lit", "unlit", "broken", "hidden", "revealed" };
    private static readonly string[] TacticModes = { "aggressive", "defensive", "capture", "flee_when_bloodied" };
    private static readonly string[] BuffStats = { "ac", "attack", "save", "check", "speed" };
    public const int MaxSpawnsPerPlan = 4;
    /// <summary>Rulepack items the DM may let the party simply find in a scene without naming a holder (gp).</summary>
    public const double FreeItemCostGp = 10;

    // ------------------------------------------------------------------ validation

    /// <summary>Returns precise problems for the model to repair; empty when every effect can be applied as written.</summary>
    public static List<string> Validate(GameSession g, IReadOnlyList<DmEffect> effects, EffectScope scope)
    {
        var problems = new List<string>();
        var state = g.State;
        var rules = g.Packs.Rules;
        bool inCombat = state.InCombat;
        int spawns = 0;
        var (_, deadly, _, _) = g.Packs.Policy.ImprovisedDamage(g.PartyLevel);
        int maxDamage = DiceExpr.TryParse(deadly, out var dd) ? dd.Max : 20;

        for (int i = 0; i < effects.Count; i++)
        {
            var e = effects[i];
            string at = $"{scope.Path}[{i}] ({e.Type})";
            void P(string code, string message) => problems.Add($"[{code}] {at}: {message}");

            bool IsNew(string? id) => id is not null && scope.NewIds.Contains(id);

            // A creature that exists and is in the current location. Party members always pass.
            Creature? Present(string? id, string field, bool mustBeSeen)
            {
                if (string.IsNullOrWhiteSpace(id)) { P("EFFECT_FIELD_MISSING", $"{field} is required."); return null; }
                if (IsNew(id)) return null;
                if (!state.Creatures.TryGetValue(id!, out var c))
                {
                    P("CREATURE_UNKNOWN", $"{field} '{id}' is not a creature. Use an id from 'Who is here', or spawn it with spawn_creature first.");
                    return null;
                }
                if (c.LocationId != state.CurrentLocationId && !scope.Arrived.ContainsKey(id!)) { P("CREATURE_ABSENT", $"{c.Name} [{id}] is not in this location and cannot be affected."); return null; }
                if (mustBeSeen && !scope.Arrived.ContainsKey(id!) && !scope.ChosenFoes.Contains(id!) && !g.PartySees(c)) { P("CREATURE_NOT_VISIBLE", $"{c.Name} [{id}] is not in the party's sight; the party cannot see this happen."); return null; }
                return c;
            }

            List<Creature> Targets(bool mustBeSeen = true)
            {
                var list = new List<Creature>();
                if (e.TargetIds.Count == 0) P("EFFECT_FIELD_MISSING", "target_ids is required.");
                foreach (var id in e.TargetIds)
                    if (Present(id, "target", mustBeSeen) is { } c) list.Add(c);
                return list;
            }

            void CheckSave()
            {
                if (!string.IsNullOrEmpty(e.SaveAbility) && ParseAbility(e.SaveAbility) is null)
                    P("ABILITY_UNKNOWN", $"save_ability '{e.SaveAbility}' is not one of str, dex, con, int, wis, cha.");
            }

            switch (e.Type)
            {
                case "damage":
                case "heal":
                case "temp_hp":
                {
                    var targets = Targets();
                    if (!DiceExpr.TryParse(e.Dice, out var dice)) { P("DICE_INVALID", $"dice '{e.Dice}' is not a dice expression such as 1d6 or 2d10."); break; }
                    int cap = e.Type == "temp_hp" ? 10 : maxDamage;
                    if (dice.Max > cap)
                        P("EFFECT_OUT_OF_BOUNDS", $"{e.Dice} can reach {dice.Max}; the most allowed for a level {g.PartyLevel} party is {cap} ({(e.Type == "temp_hp" ? "1d10" : deadly)}). Use smaller dice.");
                    if (e.Type == "damage")
                    {
                        if (string.IsNullOrEmpty(e.DamageType) || (rules.Tables.DamageTypes.Count > 0 && !rules.Tables.DamageTypes.Contains(e.DamageType!)))
                            P("DAMAGE_TYPE_UNKNOWN", $"damage_type '{e.DamageType}' is not valid. Use one of: {string.Join(", ", rules.Tables.DamageTypes)}.");
                        CheckSave();
                    }
                    else if (targets.Any(t => t.Dead)) P("TARGET_DEAD", "A dead creature cannot be healed.");
                    break;
                }
                case "condition":
                {
                    Targets();
                    if (string.IsNullOrEmpty(e.Condition) || !rules.Conditions.ContainsKey(e.Condition!))
                    { P("CONDITION_UNKNOWN", $"condition '{e.Condition}' is not valid. Use one of: {string.Join(", ", rules.Conditions.Keys.OrderBy(k => k))}."); break; }
                    if (e.Condition is "petrified" or "exhaustion") P("EFFECT_OUT_OF_BOUNDS", $"'{e.Condition}' cannot be improvised.");
                    bool timed = e.DurationRounds is > 0 || e.DurationMinutes is > 0;
                    if (!timed && e.Condition != "prone") P("EFFECT_FIELD_MISSING", "duration_rounds or duration_minutes is required (only prone may omit it).");
                    if (e.DurationRounds is > 100 || e.DurationMinutes is > 60) P("EFFECT_OUT_OF_BOUNDS", "A condition lasts at most 100 rounds or 60 minutes.");
                    if (e.Condition is "unconscious" or "paralyzed" or "stunned" && string.IsNullOrEmpty(e.SaveAbility) && !scope.InBranch)
                        P("EFFECT_OUT_OF_BOUNDS", $"'{e.Condition}' needs a save_ability or must be the result of a check.");
                    CheckSave();
                    break;
                }
                case "remove_condition":
                    Targets();
                    if (string.IsNullOrEmpty(e.Condition) || !rules.Conditions.ContainsKey(e.Condition!)) P("CONDITION_UNKNOWN", $"condition '{e.Condition}' is not valid.");
                    break;
                case "buff":
                {
                    Targets();
                    if (Array.IndexOf(BuffStats, e.Stat ?? "") < 0) { P("EFFECT_FIELD_MISSING", $"stat must be one of: {string.Join(", ", BuffStats)}."); break; }
                    int v = e.Value ?? 0;
                    if (v == 0) P("EFFECT_FIELD_MISSING", "value is required and not zero.");
                    if (e.Stat == "speed" ? Math.Abs(v) > 30 : Math.Abs(v) > 5) P("EFFECT_OUT_OF_BOUNDS", e.Stat == "speed" ? "speed changes by at most 30 feet." : "a bonus or penalty is at most 5.");
                    if (!(e.DurationRounds is > 0 || e.DurationMinutes is > 0)) P("EFFECT_FIELD_MISSING", "duration_rounds or duration_minutes is required.");
                    if (e.DurationRounds is > 100 || e.DurationMinutes is > 60) P("EFFECT_OUT_OF_BOUNDS", "A buff lasts at most 100 rounds or 60 minutes.");
                    break;
                }
                case "forced_move":
                    Targets();
                    if (e.Feet is not (>= 5 and <= 30)) P("EFFECT_OUT_OF_BOUNDS", "feet must be between 5 and 30.");
                    if (e.Direction is not ("away" or "toward")) P("EFFECT_FIELD_MISSING", "direction must be 'away' or 'toward' (relative to source_id).");
                    if (e.SourceId is not null) Present(e.SourceId, "source_id", false);
                    break;
                case "give_item":
                case "take_item":
                    ValidateItemMove(g, e, scope, P, Present);
                    break;
                case "transfer_coins":
                {
                    long cp = e.CoinsCp ?? 0;
                    if (cp <= 0) { P("EFFECT_FIELD_MISSING", "coins_cp must be positive."); break; }
                    if (string.IsNullOrEmpty(e.FromId) && string.IsNullOrEmpty(e.ToId)) { P("EFFECT_FIELD_MISSING", "from_id or to_id is required."); break; }
                    if (!string.IsNullOrEmpty(e.FromId))
                    {
                        var from = Present(e.FromId, "from_id", false);
                        if (from is not null && from.CoinsCp < cp)
                            P("COINS_NOT_HELD", $"{from.Name} has {GameSession.FormatCoins(from.CoinsCp)}, not {GameSession.FormatCoins(cp)}. An offer is not a payment: transfer only what is held.");
                    }
                    else if (cp > 100L * 50 * g.PartyLevel) P("EFFECT_OUT_OF_BOUNDS", $"Coins from nowhere are limited to {50 * g.PartyLevel} gp at this level; name who pays with from_id.");
                    if (!string.IsNullOrEmpty(e.ToId)) Present(e.ToId, "to_id", false);
                    break;
                }
                case "spawn_creature":
                {
                    spawns++;
                    if (spawns > MaxSpawnsPerPlan) P("EFFECT_OUT_OF_BOUNDS", $"At most {MaxSpawnsPerPlan} creatures may arrive in one turn.");
                    if (string.IsNullOrEmpty(e.NewId) || !e.NewId!.StartsWith("new:", StringComparison.Ordinal)) P("EFFECT_FIELD_MISSING", "new_id is required, such as new:watcher.");
                    if (string.IsNullOrEmpty(e.StatBlock) || !rules.Monsters.ContainsKey(e.StatBlock!))
                    { P("STAT_BLOCK_UNKNOWN", $"stat_block '{e.StatBlock}' does not exist. Allowed here: {string.Join(", ", AllowedStatBlocks(g))}."); break; }
                    if (!AllowedStatBlocks(g).Contains(e.StatBlock!))
                        P("STAT_BLOCK_OUT_OF_BOUNDS", $"stat_block '{e.StatBlock}' is outside this adventure's content bounds. Allowed: {string.Join(", ", AllowedStatBlocks(g))}.");
                    if (!string.IsNullOrEmpty(e.Attitude) && ParseAttitude(e.Attitude) is null) P("ATTITUDE_UNKNOWN", "attitude must be hostile, indifferent or friendly.");
                    if (e.ArmedWith is { Length: > 40 }) P("EFFECT_FIELD_INVALID", "armed_with is the plain name of one weapon, such as 'fleshing hook'.");
                    if (!string.IsNullOrEmpty(e.State) && !GameSession.Wounds.Contains(e.State)) P("EFFECT_FIELD_INVALID", "state of somebody who appears is hurt or badly_hurt; leave it out for the healthy.");
                    if (e.FromId is not null && e.FromId.StartsWith("folk:", StringComparison.Ordinal) && g.FolkMeant(e.FromId, null) is null)
                        P("FOLK_UNKNOWN", $"from_id '{e.FromId}' is nobody who is here now. Use an id listed under 'Nameless people really here', or leave from_id out for somebody who arrives.");
                    if (!string.IsNullOrEmpty(e.Where) && WhereProblem(g, e.Where!, scope) is { } wp) P("WHERE_INVALID", wp);
                    if (!string.IsNullOrWhiteSpace(e.Name) && Story.Text.ProperNouns.Find("x " + e.Name).Count > 0 && !g.State.Story.Names.IsUsed(e.Name!))
                        P("NAME_NOT_MINTED", $"'{e.Name}' is an invented proper name. Leave name empty (the engine mints one) or use a plain descriptor such as 'the hay-watcher'.");
                    break;
                }
                case "move_creature":
                {
                    // Someone who exists but is elsewhere may arrive here (anything but "leave"); everyone else must be present.
                    var moved = new List<Creature>();
                    if (e.TargetIds.Count == 0) P("EFFECT_FIELD_MISSING", "target_ids is required.");
                    foreach (var id in e.TargetIds)
                    {
                        if (e.Where != "leave" && id is not null && !IsNew(id) && state.Creatures.TryGetValue(id, out var away) && away.LocationId != state.CurrentLocationId)
                        {
                            if (away.Dead) P("CREATURE_DEAD", $"{away.Name} [{id}] is dead and cannot arrive.");
                            else if (g.IsPartyMember(id)) P("EFFECT_OUT_OF_BOUNDS", "Party members travel with the party.");
                            else moved.Add(away);
                        }
                        else if (Present(id, "target", false) is { } here) moved.Add(here);
                    }
                    if (string.IsNullOrEmpty(e.Where)) { P("EFFECT_FIELD_MISSING", "where is required: near:<id> | zone:<id> | exit:<id> | out_of_sight | leave."); break; }
                    if (WhereProblem(g, e.Where!, scope) is { } wp) P("WHERE_INVALID", wp);
                    else if (e.Where != "leave")
                        foreach (var m in moved.Where(m => m.LocationId != state.CurrentLocationId)) scope.Arrived.TryAdd(m.Id, m.LocationId);
                    if (e.Where == "leave" && moved.Any(m => g.IsPartyMember(m.Id))) P("EFFECT_OUT_OF_BOUNDS", "Party members do not leave by move_creature; use companion_leave or travel_to.");
                    if (moved.Any(m => m.Id == state.PlayerId)) P("AGENCY", "The protagonist moves only when the player says so.");
                    if (inCombat && e.Where == "leave" && moved.Any(m => state.Encounter?.Find(m.Id) is not null)) P("EFFECT_OUT_OF_BOUNDS", "In combat a creature leaves by fleeing on its turn or by end_encounter.");
                    break;
                }
                case "set_object_state":
                {
                    var o = string.IsNullOrEmpty(e.ObjectId) ? null : state.Map.FindObject(e.ObjectId!);
                    var exit = o is null && !string.IsNullOrEmpty(e.ObjectId) ? state.Map.Exits.FirstOrDefault(x => x.Id == e.ObjectId) : null;
                    if (o is null && exit is null) { P("OBJECT_UNKNOWN", $"object_id '{e.ObjectId}' is not an object or exit of this map. Use an id from the scene card."); break; }
                    if (Array.IndexOf(ObjectStates, e.State ?? "") < 0 && string.IsNullOrEmpty(e.Description))
                    { P("EFFECT_FIELD_MISSING", $"state must be one of: {string.Join(", ", ObjectStates)} (or give a description)."); break; }
                    if (exit is not null && e.State is not ("locked" or "unlocked" or "hidden" or "revealed" or null or ""))
                        P("EFFECT_OUT_OF_BOUNDS", "An exit can only be locked, unlocked, hidden or revealed.");
                    if (o is not null && e.State is "lit" or "unlit" && o is { LightRadius: <= 0 }) P("EFFECT_OUT_OF_BOUNDS", $"{o.Name} is not a light source.");
                    if (e.Description is { Length: > 300 }) P("EFFECT_OUT_OF_BOUNDS", "description is at most 300 characters.");
                    break;
                }
                case "add_object":
                    if (g.Packs.Catalog.FindObjectKind(e.ObjectKind) is null)
                        P("OBJECT_KIND_UNKNOWN", $"object_kind '{e.ObjectKind}' is not in the catalog. Only catalog kinds can be added (for example: {string.Join(", ", g.Packs.Catalog.ObjectKinds.Keys.Take(12))}…).");
                    if (!string.IsNullOrEmpty(e.Where) && (e.Where is "leave" or "out_of_sight" || WhereProblem(g, e.Where!, scope) is not null))
                        P("WHERE_INVALID", "where must be near:<id> or zone:<id> for an object.");
                    break;
                case "set_attitude":
                {
                    var targets = Targets(mustBeSeen: false);
                    var wanted = ParseAttitude(e.Attitude);
                    if (wanted is null) { P("ATTITUDE_UNKNOWN", "attitude must be hostile, indifferent or friendly."); break; }
                    foreach (var t in targets)
                    {
                        if (g.IsPartyMember(t.Id)) { P("EFFECT_OUT_OF_BOUNDS", "A party member's attitude is not set this way; companions use the relationship model."); continue; }
                        int steps = Math.Abs(Rank(wanted.Value) - Rank(t.Attitude));
                        if (steps > 1 && !scope.InBranch)
                            P("ATTITUDE_STEP", $"{t.Name} is {t.Attitude.ToString().ToLowerInvariant()}; talk alone moves attitude one step per scene. A two-step swing must be the outcome of a check with stated stakes.");
                    }
                    break;
                }
                case "start_encounter":
                {
                    if (e.HostileIds.Count == 0) { P("EFFECT_FIELD_MISSING", "hostile_ids is required."); break; }
                    foreach (var id in e.HostileIds)
                    {
                        var c = Present(id, "hostile", false);
                        if (c is null) continue;
                        if (g.IsPartyMember(c.Id)) P("EFFECT_OUT_OF_BOUNDS", $"{c.Name} is in the party and cannot be listed as hostile.");
                        if (c.Dead) P("TARGET_DEAD", $"{c.Name} is dead.");
                    }
                    foreach (var id in e.SurprisedIds)
                        if (!IsNew(id) && !e.HostileIds.Contains(id) && !g.IsPartyMember(id)) P("EFFECT_FIELD_INVALID", $"surprised id '{id}' must be a party member or one of hostile_ids.");
                    if (EncounterBudgetProblem(g, e.HostileIds, effects, scope) is { } over) P("ENCOUNTER_OVER_BUDGET", over);
                    if (!string.IsNullOrEmpty(e.Tactics) && Array.IndexOf(TacticModes, e.Tactics) < 0 && !e.Tactics!.StartsWith("protect:", StringComparison.Ordinal))
                        P("EFFECT_FIELD_INVALID", $"tactics must be one of: {string.Join(", ", TacticModes)}, protect:<id>.");
                    break;
                }
                case "end_encounter":
                    if (!inCombat) P("NOT_IN_COMBAT", "There is no fight to end.");
                    if (e.Outcome is not ("surrender" or "flee" or "parley")) P("EFFECT_FIELD_INVALID", "outcome must be surrender, flee or parley.");
                    break;
                case "companion_join":
                {
                    var c = Present(e.CompanionId, "companion_id", false);
                    if (c is null) break;
                    if (g.IsPartyMember(c.Id)) { P("EFFECT_REDUNDANT", $"{c.Name} is already in the party."); break; }
                    if (state.Story.Relationships.Companion(c.Id) is null) P("NOT_A_COMPANION", $"{c.Name} is not a companion candidate of this adventure. Candidates: {string.Join(", ", state.Story.Relationships.Companions.Select(x => x.NpcId))}.");
                    if (state.PartyIds.Count >= 4) P("EFFECT_OUT_OF_BOUNDS", "The party is full (four at most).");
                    if (c.Dead) P("TARGET_DEAD", $"{c.Name} is dead.");
                    break;
                }
                case "companion_leave":
                    if (string.IsNullOrEmpty(e.CompanionId) || !g.IsPartyMember(e.CompanionId!) || e.CompanionId == state.PlayerId)
                        P("NOT_A_COMPANION", $"companion_id '{e.CompanionId}' is not a companion travelling with the party.");
                    if (string.IsNullOrWhiteSpace(e.Reason)) P("EFFECT_FIELD_MISSING", "reason is required when a companion leaves.");
                    break;
                case "grant_inspiration":
                    foreach (var id in e.TargetIds.DefaultIfEmpty(state.PlayerId))
                        if (!g.IsPartyMember(id)) P("EFFECT_OUT_OF_BOUNDS", $"'{id}' is not a party member.");
                    break;
                case "grant_xp":
                {
                    int cap = 100 * g.PartyLevel;
                    if (e.Xp is not > 0) P("EFFECT_FIELD_MISSING", "xp must be positive.");
                    else if (e.Xp > cap) P("EFFECT_OUT_OF_BOUNDS", $"xp per turn is at most {cap} for a level {g.PartyLevel} party (combat XP is awarded by the engine).");
                    if (string.IsNullOrWhiteSpace(e.Reason)) P("EFFECT_FIELD_MISSING", "reason is required for grant_xp.");
                    break;
                }
                case "walk_to":
                    if (inCombat) { P("IN_COMBAT", "In a fight movement belongs to each creature's own turn."); break; }
                    if (string.IsNullOrEmpty(e.Where) || e.Where is "leave" or "out_of_sight") { P("EFFECT_FIELD_MISSING", "where is required: near:<id> | zone:<id> | exit:<id>."); break; }
                    if (WhereProblem(g, e.Where!, scope) is { } walk) P("WHERE_INVALID", walk);
                    break;
                case "travel_to":
                {
                    if (inCombat) { P("IN_COMBAT", "The party cannot travel during a fight."); break; }
                    var exit = ResolveExit(g, e);
                    if (exit is null) P("EXIT_UNKNOWN", $"No way from here leads to '{e.LocationId ?? e.ExitId}'. Exits here: {string.Join(", ", state.Map.Exits.Select(x => $"{x.Id} → {x.ToLocationId}"))}.");
                    else if (exit.ToLocationId is null || state.Story.Bible.Location(exit.ToLocationId) is null) P("LOCATION_UNKNOWN", $"Exit {exit.Id} leads nowhere playable.");
                    // target_ids: people present who go along with the party (led, dragged, escorting).
                    foreach (var id in e.TargetIds)
                        if (!g.IsPartyMember(id) && Present(id, "target", false) is { Dead: true } corpse) P("CREATURE_DEAD", $"{corpse.Name} [{id}] is dead; carry the body as an item of the story instead.");
                    break;
                }
                case "rest":
                    if (inCombat) P("IN_COMBAT", "The party cannot rest during a fight.");
                    if (e.RestKind is not ("short" or "long")) P("EFFECT_FIELD_INVALID", "rest_kind must be short or long.");
                    break;
                case "cast_spell":
                case "use_feature":
                    ValidatePower(g, e, scope, P, Present);
                    break;
                case "advance_time":
                    if (inCombat) P("IN_COMBAT", "Time is counted in rounds during a fight.");
                    if (e.Minutes is not (>= 1 and <= 720)) P("EFFECT_OUT_OF_BOUNDS", "minutes must be between 1 and 720.");
                    break;
                case "set_weather":
                    if (inCombat) P("IN_COMBAT", "The weather does not turn in the middle of a fight.");
                    if (!GameSession.Weathers.Contains(e.State ?? "")) P("WEATHER_UNKNOWN", $"state must be one of: {string.Join(", ", GameSession.Weathers)}.");
                    if (e.State == "snow" && !(state.Meta.Season is "" or "winter") && !state.Story.Bible.Locations.Any(l => l.Spec?.Weather == "snow"))
                        P("WEATHER_SEASON", $"It is {state.Meta.Season}: no snow. Use rain, storm, fog, overcast or clear.");
                    if (e.DurationMinutes is < 10 or > 2880) P("EFFECT_OUT_OF_BOUNDS", "duration_minutes must be between 10 and 2880.");
                    break;
                case "end_adventure":
                {
                    var ending = state.Story.Bible.Endings.FirstOrDefault(x => x.Id == e.EndingId);
                    if (!string.IsNullOrEmpty(e.EndingId) && ending is null)
                    { P("ENDING_UNKNOWN", $"ending_id '{e.EndingId}' is not an ending of this adventure. To end another way leave ending_id empty and give reason and fact_ids."); break; }
                    if (ending is not null)
                    {
                        if (!state.Story.SatisfiedEndings().Any(x => x.Id == ending.Id))
                            P("ENDING_NOT_SATISFIED", $"Ending {ending.Id} requires: {ending.Predicate}. That does not hold yet.");
                    }
                    else
                    {
                        if (string.IsNullOrWhiteSpace(e.Reason)) P("EFFECT_FIELD_MISSING", "A new ending needs a reason.");
                        var real = e.FactIds.Where(f => state.Story.Facts.Get(f) is not null).ToList();
                        if (real.Count == 0) P("ENDING_NO_FACTS", "A new ending must cite fact_ids: committed facts that justify it.");
                    }
                    if (inCombat) P("IN_COMBAT", "The adventure cannot end in the middle of a fight.");
                    break;
                }
                default:
                    P("EFFECT_TYPE_UNKNOWN", $"'{e.Type}' is not an effect type. Use one of: {string.Join(", ", DmEffect.Types)}.");
                    break;
            }
        }
        return problems;
    }

    /// <summary>A hero's spell or feature outside a fight: known, paid for, and aimed at something it can work on.</summary>
    private static void ValidatePower(GameSession g, DmEffect e, EffectScope scope, Action<string, string> P, Func<string?, string, bool, Creature?> present)
    {
        var rules = g.Packs.Rules;
        if (g.State.InCombat) { P("IN_COMBAT", "In a fight spells and features are used on each creature's own turn, not by effects."); return; }
        string casterId = string.IsNullOrEmpty(e.SourceId) ? scope.ActorId : e.SourceId!;
        if (!g.IsPartyMember(casterId)) { P("CASTER_NOT_PARTY", $"source_id '{casterId}' is not in the party. Magic of other people is told with ordinary effects."); return; }
        var caster = g.State.Creatures[casterId];
        if (e.Type == "use_feature")
        {
            var power = g.PowersOf(casterId, alsoForOthers: true).Where(p => p.Kind == "feature").ToList();
            if (power.Find(p => p.Id == e.FeatureId) is not { } chosen)
                P("FEATURE_UNKNOWN", $"{caster.Name} has no feature '{e.FeatureId}' to use outside a fight. {(power.Count > 0 ? "Usable: " + string.Join(", ", power.Select(p => p.Id)) + "." : "")}");
            else if (chosen.Problem is not null) P("FEATURE_SPENT", chosen.Problem);
            else
            {
                foreach (var id in e.TargetIds) if (present(id, "target", true) is { Dead: true } gone) P("TARGET_DEAD", $"{gone.Name} is dead.");
                if (chosen.Id == Inspiration.Key)
                {
                    if (e.TargetIds.Count != 1 || e.TargetIds[0] == casterId) P("TARGET_INVALID", $"{chosen.Name} goes to exactly one other person here: name them in target_ids (one use_feature effect for each person).");
                    else if (g.State.Creatures.TryGetValue(e.TargetIds[0], out var friend) && Inspiration.Held(friend) is not null) P("TARGET_INVALID", $"{friend.Name} is already inspired.");
                }
            }
            return;
        }
        if (string.IsNullOrEmpty(e.SpellId) || !rules.Spells.TryGetValue(e.SpellId!, out var spell))
        { P("SPELL_UNKNOWN", $"spell_id '{e.SpellId}' is not a spell of these rules. {caster.Name} can cast: {string.Join(", ", Stats.CastableSpells(caster).Distinct())}."); return; }
        if (e.TargetIds.Any(id => scope.NewIds.Contains(id))) { P("CREATURE_UNKNOWN", "A spell cannot be cast on somebody who only appears in this same answer."); return; }
        foreach (var id in e.TargetIds) if (present(id, "target", true) is null) return;
        bool forced = spell.Targeting.Filter == "enemy" || spell.Targeting.Kind is "area" or "point" || spell.Effects.Any(x => x.Save is not null);
        if (forced && e.TargetIds.Count > 0)
        {
            P("SPELL_ON_SOMEONE", spell.Effects.Any(x => x.Type == EffectType.Damage)
                ? $"{spell.Name} hurts people: that is an attack. Start the encounter, and the spell is cast on {caster.Name}'s turn. (With no target_ids it is cast at a thing: a rope, a door, a web.)"
                : $"What {spell.Name} does to someone unwilling is uncertain: leave target_ids empty here and call a check with the caster's spellcasting ability; give its on_success the condition or change it brings.");
            return;
        }
        var problems = Spellcasting.Validate(g.Ctx, g.CastRequestFor(caster, spell.Id, e.TargetIds, e.Ritual == true, Narrative(spell, e)), out _);
        if (problems.Count > 0) P("SPELL_ILLEGAL", string.Join(" ", problems));
    }

    /// <summary>Cast at the world rather than on somebody: paid and seen, with what follows left to the plan's other effects.</summary>
    private static bool Narrative(SpellDef spell, DmEffect e) =>
        e.TargetIds.Count == 0 && spell.Targeting.Kind != "none" && !(spell.Targeting.Kind == "self" && spell.Effects.All(x => x.Type != EffectType.Teleport));

    private static void ValidateItemMove(GameSession g, DmEffect e, EffectScope scope, Action<string, string> P, Func<string?, string, bool, Creature?> present)
    {
        var state = g.State;
        var rules = g.Packs.Rules;
        int qty = e.Qty ?? 1;
        if (qty is < 1 or > 99) P("EFFECT_OUT_OF_BOUNDS", "qty must be between 1 and 99.");
        bool take = e.Type == "take_item";
        if (take && string.IsNullOrEmpty(e.FromId)) { P("EFFECT_FIELD_MISSING", "take_item needs from_id (who loses the item)."); return; }
        if (!take && string.IsNullOrEmpty(e.ToId)) { P("EFFECT_FIELD_MISSING", "give_item needs to_id (who receives the item)."); return; }

        // A story object may be left lying in the scene: the place is then its holder on record.
        bool toPlace = e.ToId is { Length: > 0 } && (e.ToId == state.CurrentLocationId || e.ToId == "scene");
        Creature? to = string.IsNullOrEmpty(e.ToId) || toPlace ? null : present(e.ToId, "to_id", false);
        if (toPlace && !string.IsNullOrEmpty(e.ItemId) && !Ids.Is(e.ItemId, Ids.Item))
        { P("HOLDER_UNKNOWN", "Only a story object (an item: id, or a new item_name) can be left in the scene; rulepack gear goes to a creature or is taken with take_item."); return; }
        string? fromId = string.IsNullOrEmpty(e.FromId) ? null : e.FromId;
        Creature? from = null;
        MapObject? fromObject = null;
        bool fromPlace = false;
        if (fromId is not null)
        {
            if (state.Creatures.ContainsKey(fromId)) from = present(fromId, "from_id", false);
            else if ((fromObject = state.Map.FindObject(fromId)) is not null) { }
            else if (fromId == state.CurrentLocationId || fromId == "scene") fromPlace = true;
            // Whoever comes running from a place may bring what was lying there.
            else if (e.ItemId is { } brought && Ids.Is(brought, Ids.Item) && e.ToId is { } bearer && scope.Arrived.GetValueOrDefault(bearer) == fromId
                && state.Story.Facts.LiveValue(brought, Predicates.HeldBy) == fromId) return;
            else { P("HOLDER_UNKNOWN", $"from_id '{fromId}' is not a creature here, an object of this map, or this location."); return; }
        }

        if (string.IsNullOrEmpty(e.ItemId))
        {
            // A new narrative item: registered in the story, not in the rules inventory.
            if (take) { P("EFFECT_FIELD_MISSING", "take_item needs item_id."); return; }
            if (string.IsNullOrWhiteSpace(e.ItemName) || string.IsNullOrWhiteSpace(e.OneLine))
            { P("EFFECT_FIELD_MISSING", "give_item needs item_id, or item_name and one_line for a new story item."); return; }
            // "Loreva's lamp" is a plain name: the proper noun in it is someone the story already knows.
            if (Story.Text.ProperNouns.Find("x " + e.ItemName).Any(c => !CanonValidator.NameResolves(c, state.Story.Register, Array.Empty<string>())) && state.Story.Register.Resolve(e.ItemName!).Count == 0)
                P("NAME_NOT_MINTED", $"item_name '{e.ItemName}' reads as an invented proper noun. Use a plain descriptive name in lower case ('a brass wrist-tag').");
            if (state.Story.Register.Resolve(e.ItemName!).Any(id => Ids.Is(id, Ids.Item)))
                P("ITEM_DUPLICATE", $"'{e.ItemName}' already exists as {state.Story.Register.Resolve(e.ItemName!)[0]}; use its item_id.");
            else if (CarriedGearNamed(g, e.ItemName!) is { } gear)
                P("ITEM_DUPLICATE", $"'{e.ItemName}' is not a new story object: it is the {gear.Item} that {gear.Holder.Name} [{gear.Holder.Id}] carries. Move it with item_id '{gear.ItemId}' and from_id '{gear.Holder.Id}'.");
            else if (SameStoryItem(state.Story, e.ItemName!) is { } twin)
            {
                string holder = state.Story.Facts.LiveValue(twin.Id, Predicates.HeldBy) ?? "";
                P("ITEM_DUPLICATE", $"'{e.ItemName}' reads as the story object already on record: {twin.Name} [{twin.Id}], held by {(holder.Length > 0 ? $"{state.Story.Register.NameOf(holder)} [{holder}]" : "nobody on record")}. " +
                    "A thing on record cannot be found a second time: move it with its item_id from its holder, or give the new thing a name that tells it apart.");
            }
            else if (UnfoundTwin(g, e.ItemName!) is { } real)
                P("ITEM_DUPLICATE", $"'{e.ItemName}' is what this adventure calls {real.Item.Name} [{real.Item.Id}]. Do not make a new item: move that one with item_id '{real.Item.Id}' and from_id '{(real.Holder == state.CurrentLocationId ? "scene" : real.Holder)}'.");
            return;
        }

        string itemId = e.ItemId!;
        if (Ids.Is(itemId, Ids.Item))
        {
            if (!state.Story.Register.Contains(itemId)) { P("ITEM_UNKNOWN", $"'{itemId}' is not a story item."); return; }
            string holder = state.Story.Facts.LiveValue(itemId, Predicates.HeldBy) ?? "";
            string claimed = from?.Id ?? (fromPlace ? state.CurrentLocationId : fromObject is not null ? state.CurrentLocationId : "");
            if (fromId is null) { P("EFFECT_FIELD_MISSING", $"from_id is required: {state.Story.Register.NameOf(itemId)} is held by {(holder.Length > 0 ? holder : "nobody on record")}."); return; }
            if (holder != claimed)
                P("ITEM_NOT_HELD", $"{state.Story.Register.NameOf(itemId)} [{itemId}] is held by {(holder.Length > 0 ? $"{state.Story.Register.NameOf(holder)} [{holder}]" : "nobody on record")}, not by {fromId}. It cannot change hands from someone who does not have it.");
            return;
        }
        if (!rules.Items.TryGetValue(itemId, out var item))
        {
            P("ITEM_UNKNOWN", $"item_id '{itemId}' is not a rulepack item or a story item. For a story object use item_name and one_line instead.");
            return;
        }
        if (from is not null)
        {
            if (from.ItemCount(itemId) < qty) P("ITEM_NOT_HELD", $"{from.Name} carries {from.ItemCount(itemId)} × {item.Name}, not {qty}. Nothing can be taken or given that is not held.");
        }
        else if (fromObject is not null)
        {
            if (fromObject.Contents.GetValueOrDefault(itemId) < qty) P("ITEM_NOT_HELD", $"{fromObject.Name} does not contain {qty} × {item.Name}.");
        }
        else if (item.CostGp * qty > FreeItemCostGp)
            P("ITEM_NO_SOURCE", $"{item.Name} is worth {item.CostGp} gp: say who or what it comes from with from_id (a creature that carries it or a container that holds it). Only mundane items up to {FreeItemCostGp} gp may simply be found.");
        _ = to;
    }

    /// <summary>Party members who can take part in a fight now (alive and conscious).</summary>
    public static int FightingCharacters(GameSession g) =>
        Math.Max(1, g.State.PartyIds.Count(id => g.State.Creatures.TryGetValue(id, out var c) && !c.IsDown));

    /// <summary>
    /// The policy's encounter budget (SRD 5.2.1 p.202) applied to a fight the DM wants to start: the XP of the
    /// hostile creatures against the party's budget, and the cap on being outnumbered for a small low-level party.
    /// A fight the player starts is not exempt: the DM chooses who turns hostile, and may let others hold back.
    /// Returns the problem text, or null when the fight fits (or the pack has no budget).
    /// </summary>
    public static string? EncounterBudgetProblem(GameSession g, IReadOnlyList<string> hostileIds, IReadOnlyList<DmEffect> effects, EffectScope scope)
    {
        int characters = FightingCharacters(g);
        if (g.Packs.Policy.Encounters.BudgetFor(g.Packs.Rules.Tables.EncounterXpBudgets, g.PartyLevel, characters) is not { } budget) return null;
        var rules = g.Packs.Rules;
        int xp = 0, count = 0;
        var parts = new List<string>();
        foreach (var id in hostileIds.Distinct())
        {
            int worth;
            string label;
            if (g.State.Creatures.TryGetValue(id, out var c))
            {
                if (c.Dead || g.IsPartyMember(c.Id) || scope.ChosenFoes.Contains(c.Id)) continue;
                worth = c.XpValue; label = c.Name;
            }
            else
            {
                string? block = effects.FirstOrDefault(x => x.Type == "spawn_creature" && x.NewId == id)?.StatBlock ?? scope.NewStatBlocks.GetValueOrDefault(id);
                if (block is null || !rules.Monsters.TryGetValue(block, out var m)) continue;
                worth = m.Xp; label = block;
            }
            xp += worth; count++;
            parts.Add($"{label} {worth}");
        }
        string who = characters == 1 ? $"one level {g.PartyLevel} character" : $"{characters} level {g.PartyLevel} characters";
        if (xp > budget.Xp)
            return $"these hostiles are worth {xp} XP ({string.Join(", ", parts)}); the most this table starts against {who} is {budget.Xp} XP ({budget.Difficulty} difficulty, SRD encounter budget). "
                 + "Bring fewer or weaker foes, let some hold back, watch or flee, or make the danger something to avoid, bargain with or come back to with help.";
        if (budget.MaxHostiles > 0 && count > budget.MaxHostiles)
            return $"{count} hostiles against {who} is more than two to one; at most {budget.MaxHostiles} may fight at once at this level. The others can hold back, arrive later or run.";
        return null;
    }

    /// <summary>Minutes that the spells of a plan take by themselves (rituals, long castings); the plan's own time already counts them.</summary>
    internal static int CastingMinutes(Rulepack rules, IEnumerable<DmEffect> effects) => effects.Where(e => e.Type == "cast_spell").Sum(e =>
        e.Ritual == true ? 10 : !rules.Spells.TryGetValue(e.SpellId ?? "", out var s) ? 0 : s.CastingTime == "ten_minutes" ? 10 : s.CastingTime == "minute" ? 1 : 0);

    public static IReadOnlyList<string> AllowedStatBlocks(GameSession g)
    {
        var bounds = g.State.Story.Bible.ContentBounds;
        var rules = g.Packs.Rules;
        if (bounds.StatBlocks.Count > 0) return bounds.StatBlocks.Where(rules.Monsters.ContainsKey).ToList();
        return rules.Monsters.Values.Where(m => MonsterDef.CrValue(m.Cr) <= bounds.LevelMax + 2).Select(m => m.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    internal static Ability? ParseAbility(string? text) => (text ?? "").Trim().ToLowerInvariant() switch
    {
        "str" or "strength" => Ability.Str, "dex" or "dexterity" => Ability.Dex, "con" or "constitution" => Ability.Con,
        "int" or "intelligence" => Ability.Int, "wis" or "wisdom" => Ability.Wis, "cha" or "charisma" => Ability.Cha, _ => null,
    };

    internal static RulesAttitude? ParseAttitude(string? text) => (text ?? "").Trim().ToLowerInvariant() switch
    {
        "hostile" => RulesAttitude.Hostile, "indifferent" => RulesAttitude.Indifferent, "friendly" => RulesAttitude.Friendly, _ => null,
    };

    private static int Rank(RulesAttitude a) => a switch { RulesAttitude.Hostile => 0, RulesAttitude.Indifferent => 1, _ => 2 };

    private static string? WhereProblem(GameSession g, string where, EffectScope scope)
    {
        if (where is "out_of_sight" or "leave") return null;
        int colon = where.IndexOf(':');
        if (colon <= 0) return $"where '{where}' must be near:<id>, zone:<id>, exit:<id>, out_of_sight or leave.";
        string kind = where[..colon], id = where[(colon + 1)..];
        var map = g.State.Map;
        switch (kind)
        {
            case "near":
                if (scope.NewIds.Contains(id) || scope.Arrived.ContainsKey(id)) return null;
                if (g.State.Creatures.TryGetValue(id, out var c) && c.LocationId == g.State.CurrentLocationId) return null;
                if (map.FindObject(id) is not null) return null;
                return $"near:{id} — '{id}' is not a creature or object in this location.";
            case "zone":
                return map.Zones.Any(z => z.Id == id) ? null : $"zone:{id} — no such zone here. Zones: {string.Join(", ", map.Zones.Select(z => z.Id))}.";
            case "exit":
                return map.Exits.Any(x => x.Id == id) ? null : $"exit:{id} — no such exit here. Exits: {string.Join(", ", map.Exits.Select(x => x.Id))}.";
            default:
                return $"where '{where}' must be near:<id>, zone:<id>, exit:<id>, out_of_sight or leave.";
        }
    }

    internal static MapExit? ResolveExit(GameSession g, DmEffect e)
    {
        var map = g.State.Map;
        if (!string.IsNullOrEmpty(e.ExitId)) return map.Exits.FirstOrDefault(x => x.Id == e.ExitId);
        return map.Exits.FirstOrDefault(x => x.ToLocationId == e.LocationId);
    }

    // ------------------------------------------------------------------ application

    /// <summary>
    /// Applies validated effects in order. <paramref name="newIds"/> maps <c>new:x</c> placeholders to real ids
    /// (filled by the story writer for introduced entities and here for spawned creatures).
    /// </summary>
    public static void Apply(GameSession g, IReadOnlyList<DmEffect> effects, Dictionary<string, string> newIds, string actorId, string label)
    {
        var state = g.State;
        var ctx = g.Ctx;
        var rules = g.Packs.Rules;
        string Real(string? id) => id is not null && newIds.TryGetValue(id, out var r) ? r : id ?? "";
        Creature? Find(string? id) => state.Creatures.TryGetValue(Real(id), out var c) ? c : null;
        List<Creature> Targets(DmEffect e) => e.TargetIds.Select(Find).Where(c => c is not null && c.LocationId == state.CurrentLocationId).Select(c => c!).ToList();
        var (_, _, dcNuisance, _) = g.Packs.Policy.ImprovisedDamage(g.PartyLevel);

        // The name a lasting effect shows under on a sheet: short, never a whole sentence.
        string shortLabel = label.Length <= 40 ? label : g.Lang == "es" ? "acción improvisada" : "improvised action";
        foreach (var e in effects)
        {
            var source = Find(e.SourceId) ?? Find(actorId);
            var ectx = new EffectContext { SourceId = source?.Id, Key = "dm", Label = e.Reason is { Length: > 0 and <= 40 } why ? why : shortLabel, SaveDc = dcNuisance, OriginPos = source?.Pos };
            SaveSpec? save = ParseAbility(e.SaveAbility) is { } ab ? new SaveSpec { Ability = ab, OnSuccess = e.HalfOnSave == true ? SaveSuccess.Half : SaveSuccess.None } : null;
            DurationSpec? duration = e.DurationRounds is > 0 ? DurationSpec.Rounds(e.DurationRounds.Value) : e.DurationMinutes is > 0 ? DurationSpec.Minutes(e.DurationMinutes.Value) : null;
            // Magic that needs a touch brings the party over to whoever it is for: the picture shows what the words tell.
            void StepWithin(int feet)
            {
                if (state.InCombat || source is null || !g.IsPartyMember(source.Id)) return;
                if (Targets(e).FirstOrDefault(t => !g.IsPartyMember(t.Id)) is { } far && far.Pos.DistanceFeet(state.Leader.Pos) > Math.Max(5, feet)) g.WalkWithin(far.Pos);
            }
            switch (e.Type)
            {
                case "damage":
                    EffectExecutor.Apply(ctx, ectx, new[] { new Effect { Type = EffectType.Damage, Dice = e.Dice, DamageType = e.DamageType, Save = save } }, Targets(e));
                    // Whoever hurts somebody by the story's own hand has shown what they are: nobody needs to ask before hitting back.
                    if (Find(e.SourceId) is { } hand && !g.IsPartyMember(hand.Id) && Targets(e).Any(t => t.Id != hand.Id) && !g.State.Story.DrewBlood.Contains(hand.Id))
                        g.State.Story.DrewBlood.Add(hand.Id);
                    break;
                case "heal":
                    EffectExecutor.Apply(ctx, ectx, new[] { new Effect { Type = EffectType.Heal, Dice = e.Dice } }, Targets(e));
                    break;
                case "temp_hp":
                    EffectExecutor.Apply(ctx, ectx, new[] { new Effect { Type = EffectType.TempHp, Dice = e.Dice } }, Targets(e));
                    break;
                case "condition":
                    EffectExecutor.Apply(ctx, ectx, new[] { new Effect { Type = EffectType.Condition, Condition = e.Condition, Duration = duration, Save = save } }, Targets(e));
                    break;
                case "remove_condition":
                    EffectExecutor.Apply(ctx, ectx, new[] { new Effect { Type = EffectType.RemoveCondition, Condition = e.Condition } }, Targets(e));
                    break;
                case "buff":
                {
                    var stat = e.Stat switch { "ac" => ModStat.Ac, "attack" => ModStat.Attack, "save" => ModStat.Save, "check" => ModStat.Check, _ => ModStat.Speed };
                    EffectExecutor.Apply(ctx, ectx, new[] { new Effect { Type = EffectType.Modify, Duration = duration, Modifiers = new() { new Modifier { Stat = stat, Value = e.Value, Label = label } } } }, Targets(e));
                    break;
                }
                case "cast_spell":
                    // Validated before the roll; should the slot be gone by now, the refusal is only logged by the missing event.
                    if (source is not null && rules.Spells.TryGetValue(e.SpellId ?? "", out var sp))
                    {
                        StepWithin(sp.RangeFt);
                        g.CastCore(source, sp.Id, e.TargetIds.Select(Real).ToList(), e.Ritual == true, Narrative(sp, e));
                    }
                    break;
                case "use_feature":
                    if (source is not null) StepWithin(e.FeatureId?.StartsWith("lay_on_hands", StringComparison.Ordinal) == true ? 5 : 30);
                    if (source is not null) g.UseFeatureCore(source, e.FeatureId ?? "", e.TargetIds.Count > 0 ? Real(e.TargetIds[0]) : null);
                    break;
                case "forced_move":
                    foreach (var t in Targets(e))
                        EffectExecutor.ForcedMove(ctx, t, source?.Pos ?? t.Pos, e.Feet ?? 5, e.Direction == "toward");
                    g.TouchVisibility();
                    break;
                case "give_item":
                case "take_item":
                    ApplyItemMove(g, e, Real);
                    break;
                case "transfer_coins":
                {
                    long cp = e.CoinsCp ?? 0;
                    var from = Find(e.FromId);
                    var to = Find(e.ToId);
                    if (from is not null) from.CoinsCp = Math.Max(0, from.CoinsCp - cp);
                    if (to is not null) to.CoinsCp += cp;
                    g.Emit(new GameEvent(SessionEvents.CoinsTransferred, $"{from?.Name ?? "Someone"} pays {GameSession.FormatCoins(cp)}{(to is null ? "" : $" to {to.Name}")}.", from?.Id, to?.Id)
                        .With("cp", cp).With("from", from?.Id).With("to", to?.Id));
                    break;
                }
                case "spawn_creature":
                {
                    string statBlock = e.StatBlock!;
                    var figure = g.Packs.Rules.Monsters.TryGetValue(statBlock, out var block) && block.Type.Equals("humanoid", StringComparison.OrdinalIgnoreCase)
                        ? g.FolkMeant(e.FromId, e.Where, e.Role, e.OneLine, e.Name, e.NewId) : null;
                    var pos = figure?.Pos ?? ResolveWhere(g, e.Where, Real) ?? DefaultArrival(g);
                    string? id = e.NewId is not null && newIds.TryGetValue(e.NewId, out var real) ? real : null;
                    // Somebody known only by name so far turns up: the same person, not a second one.
                    if (id is null && !string.IsNullOrWhiteSpace(e.Name)
                        && state.Story.Register.Resolve(e.Name) is { Count: 1 } known && Ids.Is(known[0], Ids.Npc) && !state.Creatures.ContainsKey(known[0])
                        && state.Story.Facts.LiveValue(known[0], Predicates.Status) != "dead")
                        id = known[0];
                    var c = g.SpawnFromStatBlock(statBlock, state.CurrentLocationId, pos, string.IsNullOrWhiteSpace(e.Name) ? null : e.Name, e.Role, ParseAttitude(e.Attitude),
                        announce: true, id: id, oneLine: e.OneLine ?? (figure is null ? null : $"{figure.Look}, one of the {figure.Who}"));
                    GameSession.ArriveWounded(c, e.State);
                    GameSession.ArmWith(g.Packs.Rules, c, string.IsNullOrWhiteSpace(e.ArmedWith) ? GameSession.WeaponTold(g.Packs.Rules, c, e.OneLine ?? "") : e.ArmedWith);
                    if (figure is not null) g.BecomeSomebody(figure, c);
                    if (e.NewId is not null) newIds[e.NewId] = c.Id;
                    g.TouchVisibility();
                    break;
                }
                case "move_creature":
                    if (e.Where != "leave")
                        foreach (var away in e.TargetIds.Select(Find).Where(c => c is not null && !c.Dead && c.LocationId != state.CurrentLocationId && !g.IsPartyMember(c.Id)).Select(c => c!).ToList())
                        {
                            // Arriving from elsewhere: now here, placed by the same rule as any move.
                            away.LocationId = state.CurrentLocationId;
                            if (state.Story.Register.Contains(away.Id))
                            {
                                Dm.Core.Story.Memory.CanonWriter.SetState(state.Story, away.Id, Dm.Core.Story.Memory.Predicates.LocatedAt, state.CurrentLocationId, null, g.NewEventId());
                                state.Story.EnterScene(away.Id, g.NewEventId());
                            }
                            g.Emit(new GameEvent(SessionEvents.CreatureSighted, $"{away.Name} arrives.", away.Id).With("pos", away.Pos).With("reason", e.Reason ?? "arrived"));
                        }
                    foreach (var t in Targets(e))
                    {
                        if (e.Where == "leave")
                        {
                            t.LocationId = "";
                            state.Story.LeaveScene(t.Id);
                            g.Emit(new GameEvent(SessionEvents.CreatureLeft, $"{t.Name} {(IsMany(t.Name) ? "leave" : "leaves")}.", t.Id).With("reason", e.Reason ?? "left"));
                            // An answer given before the fight began may still send somebody off once it has. Left in the order of battle, rats
                            // that were gone kept a hero in combat for thirteen rounds with nobody to strike.
                            if (ctx.Encounter is { Over: false } fight && fight.Find(t.Id) is { Fled: false } gone)
                            {
                                gone.Fled = true;
                                g.Emit(new GameEvent(RuleEvents.CreatureLeftCombat, $"{t.Name} {(IsMany(t.Name) ? "flee" : "flees")}.", t.Id).With("how", "fled"));
                                CombatEngine.CheckEnd(ctx);
                            }
                            continue;
                        }
                        var dest = ResolveWhere(g, e.Where, Real, t.Id);
                        if (dest is not { } p) continue;
                        var from = t.Pos;
                        if (from == p) continue;
                        g.Emit(Walked(g, t, from, p));
                    }
                    g.TouchVisibility();
                    break;
                case "set_object_state":
                    ApplyObjectState(g, e);
                    break;
                case "add_object":
                {
                    var anchor = ResolveWhere(g, e.Where, Real, null, allowBlocked: true) ?? state.Leader.Pos;
                    var pos = FreeObjectCell(g, anchor);
                    var o = g.Packs.Catalog.CreateObject(e.ObjectKind!, $"dm_{state.NextObject++}", pos);
                    if (o is null) break;
                    if (!string.IsNullOrWhiteSpace(e.Description)) o.Description = e.Description!.Trim();
                    if (!string.IsNullOrWhiteSpace(e.Name) && Story.Text.ProperNouns.Find("x " + e.Name).Count == 0) o.Name = e.Name!.Trim();
                    state.Map.Objects.Add(o);
                    g.InvalidateGrid();
                    g.TouchVisibility();
                    g.Emit(new GameEvent(SessionEvents.ObjectAdded, $"{o.Name} is here now.", null, o.Id).With("object_id", o.Id).With("kind", o.Kind).With("pos", o.Pos));
                    break;
                }
                case "set_attitude":
                    foreach (var t in Targets(e))
                        if (!g.IsPartyMember(t.Id)) g.SetAttitude(t, ParseAttitude(e.Attitude) ?? t.Attitude, e.Reason ?? label);
                    break;
                case "start_encounter":
                    g.StartEncounter(e.HostileIds.Select(Real).ToList(), e.SurprisedIds.Select(Real).ToList(), e.Tactics);
                    break;
                case "end_encounter":
                    if (ctx.Encounter is { Over: false } enc)
                    {
                        foreach (var cb in enc.Combatants.Where(cb => cb.Side == Sides.Enemies))
                        {
                            if (e.Outcome == "flee") cb.Fled = true;
                            else if (e.Outcome == "surrender") cb.Surrendered = true;
                        }
                        CombatEngine.EndEncounter(ctx, e.Outcome ?? "parley");
                    }
                    break;
                case "companion_join":
                    g.CompanionJoin(Real(e.CompanionId));
                    break;
                case "companion_leave":
                    g.CompanionLeave(Real(e.CompanionId), e.Reason ?? "");
                    break;
                case "grant_inspiration":
                    foreach (var id in e.TargetIds.DefaultIfEmpty(state.PlayerId))
                    {
                        if (Find(id) is not { } c || c.HeroicInspiration) continue;
                        c.HeroicInspiration = true;
                        ctx.Emit(new GameEvent(RuleEvents.InspirationChanged, $"{c.Name} gains Heroic Inspiration.", c.Id).With("has", true).With("reason", e.Reason ?? "dm"));
                    }
                    break;
                case "grant_xp":
                {
                    var who = e.TargetIds.Count > 0 ? e.TargetIds.Select(Find).Where(c => c is not null && g.IsPartyMember(c.Id)).Select(c => c!).ToList() : state.Party.Where(p => !p.Dead).ToList();
                    foreach (var c in who) Progression.AwardXp(ctx, c, e.Xp ?? 0);
                    break;
                }
                case "walk_to":
                    if (ResolveWhere(g, e.Where, Real, state.PlayerId) is { } goal) g.WalkWithin(goal);
                    break;
                case "travel_to":
                {
                    var exit = ResolveExit(g, e);
                    var along = e.TargetIds.Select(Find).Where(c => c is not null && !c.Dead && c.LocationId == state.CurrentLocationId && !g.IsPartyMember(c.Id)).Select(c => c!).ToList();
                    if (exit?.ToLocationId is { } dest)
                    {
                        // Somebody the adventure means to be able to travel along, and who does so of their own will, has joined.
                        foreach (var c in along.Where(c => state.Story.Relationships.Companion(c.Id) is not null && c.Attitude != Rules.Attitude.Hostile && Stats.CanAct(g.Packs.Rules, c)
                            && !Stats.ConditionIds(g.Packs.Rules, c).Any(x => x is "restrained" or "grappled" or "charmed")).ToList())
                            if (g.CompanionJoin(c.Id) is null) along.Remove(c);
                        g.TravelTo(dest, exit.Id, e.Minutes is > 0 ? e.Minutes.Value : GameSession.DefaultTravelMinutes);
                        foreach (var c in along) g.BringAlong(c);
                    }
                    ctx = g.Ctx;
                    break;
                }
                case "rest":
                    g.RestCore(e.RestKind == "long" ? Campaign.RestKind.Long : Campaign.RestKind.Short);
                    break;
                case "advance_time":
                    g.AdvanceTime(e.Minutes ?? 0, e.Reason ?? label);
                    break;
                case "set_weather":
                    g.SetWeather(e.State!, e.DurationMinutes ?? 360);
                    break;
                case "end_adventure":
                {
                    var ending = state.Story.Bible.Endings.FirstOrDefault(x => x.Id == e.EndingId);
                    state.Ended = new EndingInfo
                    {
                        EndingId = ending?.Id ?? "end:improvised", Label = ending?.Label ?? e.Reason ?? "", Reason = e.Reason ?? ending?.Label ?? "", WorldMinutes = ctx.WorldMinutes,
                    };
                    g.Emit(new GameEvent(SessionEvents.AdventureEnded, $"The adventure ends: {state.Ended.Label}.").With("ending_id", state.Ended.EndingId).With("label", state.Ended.Label));
                    break;
                }
            }
        }
        if (g.Ctx.Encounter is { Over: false }) CombatEngine.CheckEnd(g.Ctx);
    }

    /// <summary>
    /// Rulepack gear carried by someone in this place whose name the new "story object" uses ("Brannoc's greatsword"
    /// while a greatsword is in someone's hands here): the same thing recorded twice under two kinds of id.
    /// </summary>
    internal static (Creature Holder, string ItemId, string Item)? CarriedGearNamed(GameSession g, string name)
    {
        string folded = " " + Story.Text.TextNorm.Fold(name) + " ";
        foreach (var c in g.State.Creatures.Values.Where(c => !c.Dead && (g.IsPartyMember(c.Id) || c.LocationId == g.State.CurrentLocationId)))
            foreach (var stack in c.Inventory)
                if (g.Packs.Rules.Items.TryGetValue(stack.ItemId, out var item) && item.Name.Length >= 4 && folded.Contains(" " + Story.Text.TextNorm.Fold(item.Name) + " ", StringComparison.Ordinal))
                    return (c, stack.ItemId, item.Name);
        return null;
    }

    /// <summary>
    /// A story item already on record whose name shares every distinctive word of the shorter name with
    /// <paramref name="name"/> ("the hay-sale slip" / "a creased hay sale slip"): the same thing found twice.
    /// </summary>
    /// <summary>Story objects the party does not know of whose holder on record is this place or someone present.</summary>
    internal static IEnumerable<(Entity Item, string Holder)> UnfoundHere(GameSession g)
    {
        var story = g.State.Story;
        foreach (var e in story.Register.OfKind(EntityKinds.Item).Where(e => !e.KnownToParty))
        {
            string holder = story.Facts.LiveValue(e.Id, Predicates.HeldBy) ?? "";
            if (holder == g.State.CurrentLocationId || (holder.Length > 0 && story.Scene.Present.Contains(holder))) yield return (e, holder);
        }
    }

    /// <summary>
    /// The unfound object of this scene that a "new" item is really about: every distinctive word of its name comes from
    /// a clue anchored on that object, and there are at least two of them.
    /// </summary>
    private static (Entity Item, string Holder)? UnfoundTwin(GameSession g, string name)
    {
        var words = Story.Context.ContextAssembler.RecallStems(name);
        if (words.Count < 2) return null;
        foreach (var (item, holder) in UnfoundHere(g))
            foreach (var clue in g.State.Story.Bible.Clues.Where(c => c.Anchors.Contains(item.Id)))
                if (words.IsSubsetOf(Story.Context.ContextAssembler.RecallStems(clue.Form))) return (item, holder);
        return null;
    }

    internal static Entity? SameStoryItem(StoryState story, string name)
    {
        var words = Story.Context.ContextAssembler.RecallStems(name);
        if (words.Count == 0) return null;
        foreach (var e in story.Register.OfKind(EntityKinds.Item))
        {
            var theirs = Story.Context.ContextAssembler.RecallStems(e.Name);
            if (theirs.Count == 0) continue;
            int shared = words.Count(theirs.Contains);
            if (shared == Math.Min(words.Count, theirs.Count) && shared >= (Math.Min(words.Count, theirs.Count) == 1 && Math.Max(words.Count, theirs.Count) > 2 ? 2 : 1)) return e;
        }
        return null;
    }

    private static void ApplyItemMove(GameSession g, DmEffect e, Func<string?, string> real)
    {
        var state = g.State;
        var story = state.Story;
        int qty = Math.Max(1, e.Qty ?? 1);
        string fromId = string.IsNullOrEmpty(e.FromId) ? "" : real(e.FromId);
        string toId = string.IsNullOrEmpty(e.ToId) ? "" : e.ToId == "scene" ? state.CurrentLocationId : real(e.ToId);
        if (fromId == "scene") fromId = state.CurrentLocationId;
        state.Creatures.TryGetValue(fromId, out var from);
        state.Creatures.TryGetValue(toId, out var to);
        string ev = g.NewEventId();
        string itemId = e.ItemId ?? "";
        string name;
        if (itemId.Length == 0)
        {
            // New story item, registered as an entity; its holder is a fact.
            string slug = Story.Text.TextNorm.Slug(e.ItemName!).Replace('-', '_');
            if (slug.Length == 0) slug = "item";
            itemId = Ids.Make(Ids.Item, slug);
            for (int n = 2; story.Register.Contains(itemId); n++) itemId = Ids.Make(Ids.Item, $"{slug}_{n}");
            story.Register.Add(new Entity { Id = itemId, Kind = EntityKinds.Item, Name = e.ItemName!.Trim(), OneLine = e.OneLine!.Trim(), IntroducedEvent = ev, KnownToParty = true });
            CanonWriter.SetState(story, itemId, Predicates.HeldBy, toId, null, ev);
            name = e.ItemName!.Trim();
        }
        else if (Ids.Is(itemId, Ids.Item))
        {
            string holder = toId.Length > 0 ? toId : state.CurrentLocationId;
            CanonWriter.SetState(story, itemId, Predicates.HeldBy, holder, null, ev);
            var entity = story.Register.Get(itemId);
            if (entity is not null && (g.IsPartyMember(holder) || g.IsPartyMember(fromId))) entity.KnownToParty = true;
            name = story.Register.NameOf(itemId);
        }
        else
        {
            if (from is not null)
            {
                GameSession.Unequip(from, itemId, qty);
                from.RemoveItem(itemId, qty);
            }
            else if (state.Map.FindObject(fromId) is { } box && box.Contents.TryGetValue(itemId, out int have))
            {
                if (have <= qty) box.Contents.Remove(itemId); else box.Contents[itemId] = have - qty;
            }
            to?.AddItem(itemId, qty);
            name = g.ItemName(itemId);
        }
        string text = to is not null ? $"{to.Name} receives {name}." : toId == state.CurrentLocationId && from is null ? $"{name} lies here." : $"{from?.Name ?? "Someone"} loses {name}.";
        g.Emit(new GameEvent(SessionEvents.ItemTransferred, text, from?.Id, to?.Id)
            .With("item_id", itemId).With("name", name).With("qty", qty).With("from", fromId.Length > 0 ? fromId : null).With("to", toId.Length > 0 ? toId : null));
    }

    private static void ApplyObjectState(GameSession g, DmEffect e)
    {
        var map = g.State.Map;
        var o = map.FindObject(e.ObjectId!);
        var changed = new Dictionary<string, string>();
        if (o is null)
        {
            var exit = map.Exits.FirstOrDefault(x => x.Id == e.ObjectId);
            if (exit is null) return;
            switch (e.State)
            {
                case "locked": exit.Locked = true; break;
                case "unlocked": exit.Locked = false; break;
                case "hidden": exit.Hidden = true; break;
                case "revealed": exit.Hidden = false; break;
            }
            foreach (var marker in map.Objects.Where(x => x.State.TryGetValue("exit", out var id) && id == exit.Id))
            {
                marker.SetFlag("hidden", exit.Hidden);
                marker.SetFlag("locked", exit.Locked);
            }
            g.InvalidateGrid();
            g.TouchVisibility();
            g.Emit(new GameEvent(SessionEvents.ObjectChanged, $"{exit.Label}: {e.State}.", null, exit.Id).With("object_id", exit.Id).With("exit", true)
                .With("state", new Dictionary<string, string> { ["locked"] = exit.Locked ? "true" : "false", ["hidden"] = exit.Hidden ? "true" : "false" }));
            return;
        }
        void Set(string key, bool value) { o.SetFlag(key, value); changed[key] = value ? "true" : "false"; }
        switch (e.State)
        {
            case "open": Set("open", true); Set("locked", false); break;
            case "closed": Set("open", false); break;
            case "locked": Set("locked", true); Set("open", false); break;
            case "unlocked": Set("locked", false); break;
            case "lit": Set("lit", true); break;
            case "unlit": Set("lit", false); break;
            case "broken": Set("broken", true); break;
            case "hidden": Set("hidden", true); break;
            case "revealed": Set("hidden", false); Set("spotted", true); break;
        }
        if (!string.IsNullOrWhiteSpace(e.Description)) o.Description = e.Description!.Trim();
        // A door that is an exit marker keeps the exit in step.
        if (o.State.TryGetValue("exit", out var exitId) && map.Exits.FirstOrDefault(x => x.Id == exitId) is { } linked)
        {
            linked.Locked = o.Flag("locked");
            linked.Hidden = o.Flag("hidden");
        }
        g.InvalidateGrid();
        g.TouchVisibility();
        g.Emit(new GameEvent(SessionEvents.ObjectChanged, $"{o.Name}: {e.State ?? "changed"}.", null, o.Id)
            .With("object_id", o.Id).With("state", changed).With("description", string.IsNullOrWhiteSpace(e.Description) ? null : o.Description));
    }

    /// <summary>
    /// Somebody the DM moves goes there on foot, round the walls and through the doors (left open behind them). Out of the
    /// party's sight only the last stretch is walked for the eye; with no way at all they are simply there.
    /// </summary>
    private static GameEvent Walked(GameSession g, Creature who, GridPos from, GridPos to)
    {
        var route = WorldPathfinder.FindPath(g.Grid, from, to, new PathOptions { ThroughClosedDoors = true, AllowDeepWater = false });
        var cells = route.Cells.ToList();
        var start = from;
        if (route.Found)
        {
            const int LastStretch = 14;
            if (cells.Count > LastStretch && !g.VisibleCells().Contains(from)) { start = cells[^(LastStretch + 1)]; cells = cells.TakeLast(LastStretch).ToList(); }
            foreach (var door in route.Cells.Where(g.Grid.HasClosedDoor).Select(c => g.State.Map.ObjectsAt(c).FirstOrDefault(MapGrid.IsDoor)).Where(d => d is not null && !d.Flag("locked")).ToList())
                g.SetObjectFlag(door!, "open", true, who.Id);
        }
        who.Pos = to;
        return new GameEvent(RuleEvents.Moved, $"{who.Name} moves.", who.Id).With("from", start).With("to", to).With("path", route.Found ? cells : new List<GridPos> { to })
            .With("feet", from.DistanceFeet(to)).With("mode", route.Found ? "walk" : "teleport");
    }

    private static GridPos FreeObjectCell(GameSession g, GridPos anchor)
    {
        var map = g.State.Map;
        for (int r = 0; r <= 6; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    var p = new GridPos(anchor.X + dx, anchor.Y + dy);
                    if (!map.IsWalkable(p) || map.ObjectsAt(p).Any()) continue;
                    if (g.State.Creatures.Values.Any(c => c.LocationId == map.Id && c.Pos == p)) continue;
                    if (map.Exits.Any(x => x.Cells.Contains(p))) continue;
                    return p;
                }
        return anchor;
    }

    /// <summary>A free walkable cell for "where". Null when it cannot be resolved (the caller falls back to a default).</summary>
    internal static GridPos? ResolveWhere(GameSession g, string? where, Func<string?, string> real, string? movingId = null, bool allowBlocked = false)
    {
        if (string.IsNullOrEmpty(where)) return null;
        var state = g.State;
        var map = state.Map;
        GridPos? Free(GridPos anchor, int radius = 8)
        {
            if (allowBlocked) return anchor;
            // On this side of the wall before anything nearer beyond it: whoever comes up to somebody can be seen and spoken to.
            // Then on the floor beside a bed rather than in the next one.
            foreach (bool same in new[] { true, false })
            foreach (bool clear in new[] { true, false })
            for (int r = 0; r <= (clear ? Math.Min(radius, 2) : radius); r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var p = new GridPos(anchor.X + dx, anchor.Y + dy);
                        if (!map.IsWalkable(p) || map.TileOrVoid(p).Kind == TileKind.DeepWater || (clear && g.OnFurniture(p))) continue;
                        if (same && !Dm.Core.World.Spatial.Sight.HasLineOfEffect(g.Grid, anchor, p)) continue;
                        if (state.Creatures.Values.Any(c => c.LocationId == map.Id && !c.Dead && c.Pos == p && c.Id != movingId)) continue;
                        return p;
                    }
            return null;
        }
        if (where == "out_of_sight")
        {
            var visible = g.VisibleCells();
            var leader = state.Leader.Pos;
            GridPos? best = null;
            int bestDist = int.MaxValue;
            foreach (var x in map.Exits)
                foreach (var cell in x.Cells)
                    if (!visible.Contains(cell) && cell.DistanceTo(leader) < bestDist && Free(cell, 3) is { } p) { best = p; bestDist = cell.DistanceTo(leader); }
            if (best is not null) return best;
            for (int r = 6; r < Math.Max(map.Width, map.Height); r++)
                for (int dy = -r; dy <= r; dy++)
                    for (int dx = -r; dx <= r; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                        var p = new GridPos(leader.X + dx, leader.Y + dy);
                        if (map.IsWalkable(p) && !visible.Contains(p) && Free(p, 0) is not null) return p;
                    }
            return DefaultArrival(g);
        }
        int colon = where.IndexOf(':');
        if (colon <= 0) return null;
        string kind = where[..colon], id = real(where[(colon + 1)..]);
        switch (kind)
        {
            case "near":
                if (state.Creatures.TryGetValue(id, out var c) && c.LocationId == state.CurrentLocationId) return Free(c.Pos);
                if (map.FindObject(id) is { } o) return Free(o.Pos);
                return null;
            case "zone":
                return map.Zones.FirstOrDefault(z => z.Id == id) is { } zone ? Free(zone.Center, 10) : null;
            case "exit":
                return map.Exits.FirstOrDefault(x => x.Id == id) is { Cells.Count: > 0 } exit ? Free(exit.Cells[0], 6) : null;
        }
        return null;
    }

    /// <summary>Where someone arrives when the DM did not say: at the nearest exit the party is not standing on, else a few steps away.</summary>
    /// <summary>Where somebody appears when nobody said where: at a way in the party can see, else in sight a few steps off, else at the nearest way in.</summary>
    private static GridPos DefaultArrival(GameSession g)
    {
        var state = g.State;
        var map = state.Map;
        var leader = state.Leader.Pos;
        var visible = g.VisibleCells();
        var cells = map.Exits.SelectMany(x => x.Cells).Where(c => c.DistanceTo(leader) >= 3).OrderBy(c => c.DistanceTo(leader)).ToList();
        foreach (bool seen in new[] { true, false })
            foreach (var anchor in cells.Where(c => !seen || visible.Contains(c)).Append(leader))
                for (int r = anchor == leader ? 3 : 0; r <= 8; r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                            var p = new GridPos(anchor.X + dx, anchor.Y + dy);
                            if (seen && !visible.Contains(p)) continue;
                            if (map.IsWalkable(p) && !state.Creatures.Values.Any(c => c.LocationId == map.Id && !c.Dead && c.Pos == p)) return p;
                        }
        return leader;
    }
}
