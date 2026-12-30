namespace Dm.Core.Rules;

/// <summary>
/// Event type constants emitted by the rules module, with the <c>Data</c> fields each carries.
/// Positions are objects <c>{"x":int,"y":int}</c>; ids are creature ids. <c>ActorId</c>/<c>TargetId</c> are set
/// where a row says "actor"/"target". Every event has a neutral English <c>Text</c>.
/// </summary>
public static class RuleEvents
{
    /// <summary>An ability check. actor. Data: kind="check", label, ability, skill?, roll{natural,other?,mode}, modifiers[{label,value}], bonus_dice[{label,dice,total}], total, dc?, success, auto_fail?, advantage[string], disadvantage[string], rerolled?</summary>
    public const string CheckRolled = "check.rolled";
    /// <summary>A saving throw. actor (the saver). Data: as check.rolled with kind="save", plus source_id? and key? (what forced it).</summary>
    public const string SaveRolled = "save.rolled";
    /// <summary>An attack roll. actor = attacker, target. Data: name, kind ("melee"|"ranged"), weapon_id?, action_id?, spell_id?, roll{...}, modifiers[], bonus_dice[], total, ac, hit, crit, natural, cover ("none"|"half"|"three_quarters"), advantage[], disadvantage[], from{x,y}, to{x,y}, opportunity?, off_hand?</summary>
    public const string AttackRolled = "attack.rolled";
    /// <summary>Damage dealt. actor = source?, target. Data: amount (total after adjustments), parts[{type,rolled,final,note?}], temp_hp_absorbed, hp_before, hp_after, max_hp, temp_hp_after, crit, key?, bloodied, downed, died</summary>
    public const string DamageApplied = "damage.applied";
    /// <summary>Hit points restored. actor = source?, target. Data: amount, hp_before, hp_after, max_hp, key?, from_zero</summary>
    public const string HealApplied = "heal.applied";
    /// <summary>Temporary hit points set. target. Data: amount, temp_hp_after, key?</summary>
    public const string TempHpGained = "temp_hp.gained";
    /// <summary>A condition began. actor = source?, target. Data: condition, key, rounds?, effect_id</summary>
    public const string ConditionApplied = "condition.applied";
    /// <summary>A condition ended. target. Data: condition, key, reason ("expired"|"saved"|"damage"|"concentration"|"removed"|"stood_up"|"healed"|"escaped"|…), effect_id</summary>
    public const string ConditionRemoved = "condition.removed";
    /// <summary>A timed modifier/light/summon began. actor = source?, target. Data: key, label, rounds?, effect_id, bright?, dim?</summary>
    public const string EffectApplied = "effect.applied";
    /// <summary>A timed modifier/light/summon ended. target. Data: key, label, reason, effect_id</summary>
    public const string EffectRemoved = "effect.removed";
    /// <summary>A target was unaffected. actor = source?, target. Data: key?, reason ("immune"|"wrong_type"|"too_large"|…), condition?</summary>
    public const string EffectResisted = "effect.resisted";
    /// <summary>A creature dropped to 0 HP and is dying or knocked out. target. Data: knocked_out (bool)</summary>
    public const string CreatureDowned = "creature.downed";
    /// <summary>A creature died. actor = killer?, target. Data: reason ("damage"|"massive_damage"|"death_saves"|"exhaustion")</summary>
    public const string CreatureDied = "creature.died";
    /// <summary>A dying creature became Stable. actor = helper?, target.</summary>
    public const string CreatureStabilized = "creature.stabilized";
    /// <summary>A dead creature returned to life. actor = source?, target. Data: hp</summary>
    public const string CreatureRevived = "creature.revived";
    /// <summary>A death saving throw. actor. Data: natural, total, success, successes, failures, outcome ("continue"|"stable"|"dead"|"revived")</summary>
    public const string DeathSaveRolled = "death_save.rolled";
    /// <summary>Concentration began. actor. Data: key</summary>
    public const string ConcentrationStarted = "concentration.started";
    /// <summary>Concentration ended. actor. Data: key, reason ("damage"|"incapacitated"|"replaced"|"dead"|"ended")</summary>
    public const string ConcentrationEnded = "concentration.ended";
    /// <summary>A creature changed cell. actor. Data: from{x,y}, to{x,y}, path[{x,y}], feet (movement spent), mode ("walk"|"forced"|"teleport")</summary>
    public const string Moved = "move";
    /// <summary>A creature stood up from Prone. actor. Data: feet (movement spent)</summary>
    public const string StoodUp = "stand_up";
    /// <summary>Initiative rolled. actor. Data: roll{...}, total, surprised, advantage[], disadvantage[]</summary>
    public const string InitiativeRolled = "initiative.rolled";
    /// <summary>Combat began. Data: encounter_id, order[{id,initiative,side}]</summary>
    public const string CombatStarted = "combat.started";
    /// <summary>A new round began. Data: round</summary>
    public const string RoundStarted = "combat.round_started";
    /// <summary>A creature's turn began. actor. Data: round, speed, can_act</summary>
    public const string TurnStarted = "combat.turn_started";
    /// <summary>A creature's turn ended. actor. Data: round</summary>
    public const string TurnEnded = "combat.turn_ended";
    /// <summary>Combat ended. Data: outcome ("victory"|"defeat"|"stalemate"|"ended"), winning_side?, rounds, xp_total, xp_each, recipients[string]</summary>
    public const string CombatEnded = "combat.ended";
    /// <summary>A standard action was taken. actor, target?. Data: action ("dash"|"disengage"|"dodge"|"help"|"hide"|"search"|"study"|"influence"|"ready"|"escape"|"stabilize"|"utilize"|"attack"), cost ("action"|"bonus"|"free"), detail?</summary>
    public const string ActionUsed = "action.used";
    /// <summary>A spell was cast. actor. Data: spell, name, slot_level, targets[string], point{x,y}?, components, material?, material_cost_gp?, concentration, free_cast (bool), cells[{x,y}]? (area)</summary>
    public const string SpellCast = "spell.cast";
    /// <summary>A feature or monster ability was used. actor, target?. Data: feature, action?, name, cost, resource?, resource_left?, cells[{x,y}]?</summary>
    public const string FeatureUsed = "feature.used";
    /// <summary>A creature took a beast's shape or its own again. actor. Data: form (stat block id), name, state ("taken"|"left"), reason?</summary>
    public const string ShapeChanged = "shape.changed";
    /// <summary>An item was used. actor, target?. Data: item, name, consumed, left</summary>
    public const string ItemUsed = "item.used";
    /// <summary>A resource changed. actor. Data: resource, current, max, delta</summary>
    public const string ResourceChanged = "resource.changed";
    /// <summary>A reaction decision is waiting for the player. actor = the decider. Data: options[string] ("shield"|"uncanny_dodge"), attacker, attack_total, name</summary>
    public const string ReactionOffered = "reaction.offered";
    /// <summary>A reaction was taken. actor. Data: reaction ("shield"|"uncanny_dodge"|"opportunity_attack"|"readied_attack"|"parry"), auto (bool)</summary>
    public const string ReactionTaken = "reaction.taken";
    /// <summary>A weapon mastery property took effect. actor, target. Data: mastery, weapon_id, detail?</summary>
    public const string MasteryApplied = "mastery.applied";
    /// <summary>Sneak Attack (or another once-per-turn rider) was applied. actor, target. Data: feature, dice?, detail?</summary>
    public const string RiderApplied = "rider.applied";
    /// <summary>A hide attempt resolved or a hidden creature was revealed. actor. Data: hidden (bool), stealth_total?, reason?</summary>
    public const string HiddenChanged = "hidden.changed";
    /// <summary>A recharge roll at the start of a monster's turn. actor. Data: ability, roll, recharged</summary>
    public const string RechargeRolled = "recharge.rolled";
    /// <summary>A summon (Spiritual Weapon) appeared, moved or ended. actor = owner. Data: summon, name, pos{x,y}?, state ("created"|"moved"|"strikes"|"ended")</summary>
    public const string SummonChanged = "summon.changed";
    /// <summary>A creature left the fight. actor. Data: how ("fled"|"surrendered")</summary>
    public const string CreatureLeftCombat = "creature.left_combat";
    /// <summary>A DM-adjudicated improvised action resolved. actor. Data: label, cost, check_success?, targets[string], cells[{x,y}]?</summary>
    public const string ImprovisedResolved = "improvised.resolved";
    /// <summary>An Influence attempt resolved. actor, target. Data: stance ("willing"|"unwilling"|"hesitant"), attitude, skill?, dc?, success</summary>
    public const string InfluenceResolved = "influence.resolved";
    /// <summary>A rest finished. Data: kind ("short"|"long"), creatures[string], minutes</summary>
    public const string RestFinished = "rest.finished";
    /// <summary>Hit dice spent during a short rest. actor. Data: dice[int], healed, hit_dice_left</summary>
    public const string HitDiceSpent = "rest.hit_dice_spent";
    /// <summary>XP awarded. actor = recipient. Data: amount, total, level_available (level the XP total qualifies for)</summary>
    public const string XpAwarded = "xp.awarded";
    /// <summary>A character gained a level. actor. Data: level, hp_gained, max_hp, features[string]</summary>
    public const string LevelUp = "level.up";
    /// <summary>Heroic Inspiration gained or spent. actor. Data: has (bool), reason</summary>
    public const string InspirationChanged = "inspiration.changed";
    /// <summary>Exhaustion level changed. actor. Data: level, delta</summary>
    public const string ExhaustionChanged = "exhaustion.changed";
    /// <summary>A fall was resolved (the damage itself is a damage.applied). target. Data: feet, dice</summary>
    public const string Fell = "fall";
    /// <summary>Equipment changed slots. actor. Data: slot, item?, previous?</summary>
    public const string EquipmentChanged = "equipment.changed";
}
