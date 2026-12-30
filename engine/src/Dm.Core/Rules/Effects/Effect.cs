using Dm.Core.Common;
using Dm.Core.Rules.Data;

namespace Dm.Core.Rules.Effects;

/// <summary>The closed vocabulary of things a spell, feature, item, monster ability or DM ruling can do.</summary>
public enum EffectType
{
    /// <summary>Deal <see cref="Effect.Dice"/> damage of <see cref="Effect.DamageType"/>; optional attack roll or save.</summary>
    Damage,
    /// <summary>Restore hit points.</summary>
    Heal,
    /// <summary>Grant temporary hit points (they do not stack; the higher value is kept).</summary>
    TempHp,
    /// <summary>Apply <see cref="Effect.Condition"/> for <see cref="Effect.Duration"/>.</summary>
    Condition,
    /// <summary>Remove <see cref="Effect.Condition"/> (all instances).</summary>
    RemoveCondition,
    /// <summary>Apply timed <see cref="Effect.Modifiers"/>.</summary>
    Modify,
    /// <summary>Forced movement of <see cref="Effect.Feet"/> feet "away" from or "toward" the source.</summary>
    Move,
    /// <summary>Teleport the affected creature to the chosen point, up to <see cref="Effect.Feet"/> feet.</summary>
    Teleport,
    /// <summary>The affected creature sheds light (<see cref="Effect.Bright"/>/<see cref="Effect.Dim"/> feet).</summary>
    Light,
    /// <summary>Create a persistent controllable effect (<see cref="Effect.Summon"/>), e.g. Spiritual Weapon.</summary>
    Summon,
    /// <summary>Restore <see cref="Effect.Amount"/> uses of <see cref="Effect.Resource"/> (null amount = all).</summary>
    RestoreResource,
    /// <summary>Return a dead creature to life with <see cref="Effect.Amount"/> hit points (default 1).</summary>
    Revive,
}

public enum DurationUnit
{
    Instant, Rounds, Minutes, Hours, Permanent,
    /// <summary>Until the start of the source's Nth next turn.</summary>
    SourceTurnStart,
    /// <summary>Until the end of the source's Nth next turn.</summary>
    SourceTurnEnd,
    /// <summary>Until the start of the affected creature's Nth next turn.</summary>
    TargetTurnStart,
    /// <summary>Until the end of the affected creature's Nth next turn.</summary>
    TargetTurnEnd,
}

/// <summary>How long a timed effect lasts. One minute is 10 rounds.</summary>
public sealed class DurationSpec
{
    public DurationUnit Unit { get; set; } = DurationUnit.Instant;
    public int Amount { get; set; } = 1;

    public DurationSpec() { }
    public DurationSpec(DurationUnit unit, int amount = 1) { Unit = unit; Amount = amount; }
    public static DurationSpec Rounds(int n) => new(DurationUnit.Rounds, n);
    public static DurationSpec Minutes(int n) => new(DurationUnit.Minutes, n);
    public static DurationSpec Hours(int n) => new(DurationUnit.Hours, n);
    public override string ToString() => Unit is DurationUnit.Instant or DurationUnit.Permanent ? Unit.ToString() : $"{Amount} {Unit}";
}

public enum AttackKind { MeleeWeapon, RangedWeapon, MeleeSpell, RangedSpell }

/// <summary>An attack roll gating an effect or describing a monster attack.</summary>
public sealed class AttackSpec
{
    public AttackKind Kind { get; set; }
    /// <summary>Total attack bonus; null = derive from the source (spell attack bonus or weapon ability + proficiency).</summary>
    public int? Bonus { get; set; }
    public int ReachFt { get; set; } = 5;
    /// <summary>Normal range in feet for ranged attacks (0 = melee only).</summary>
    public int RangeFt { get; set; }
    public int LongRangeFt { get; set; }
}

public enum SaveSuccess { None, Half }

/// <summary>A saving throw gating an effect.</summary>
public sealed class SaveSpec
{
    public Ability Ability { get; set; }
    /// <summary>Fixed DC; null = the source's save DC (spell save DC, feature DC…).</summary>
    public int? Dc { get; set; }
    /// <summary>What a successful save does to damage: none or half. Non-damage effects are always negated.</summary>
    public SaveSuccess OnSuccess { get; set; } = SaveSuccess.None;
    /// <summary>Half and three-quarters cover give no bonus to this save (Sacred Flame).</summary>
    public bool IgnoreCover { get; set; }
    /// <summary>The target may use the better of this ability and <see cref="Ability"/> (grapple/shove: Str or Dex).</summary>
    public Ability? Or { get; set; }
    /// <summary>The target saves with Advantage while there is fighting (Charm Person).</summary>
    public bool AdvantageInFight { get; set; }
}

public enum TurnPhase { Start, End }

/// <summary>A repeated save made by the affected creature at the start or end of each of its turns.</summary>
public sealed class SaveEndsSpec
{
    public TurnPhase When { get; set; } = TurnPhase.End;
    /// <summary>Null = the same ability as the original save.</summary>
    public Ability? Ability { get; set; }
    /// <summary>Null = the same DC as the original save.</summary>
    public int? Dc { get; set; }
    /// <summary>If set, a FAILED repeat save replaces this effect with the given one (Sleep: Incapacitated → Unconscious). The original effect ends either way.</summary>
    public Effect? Escalate { get; set; }
    /// <summary>The save is also repeated, with Advantage, each time the creature takes damage (Hideous Laughter).</summary>
    public bool OnDamage { get; set; }
}

public sealed class ScalingSpec
{
    /// <summary>Dice added per spell slot level above the spell's level, e.g. "1d6".</summary>
    public string? DicePerSlotLevel { get; set; }
    /// <summary>Flat amount added per slot level above the spell's level.</summary>
    public int? AmountPerSlotLevel { get; set; }
    /// <summary>Cantrip scaling: the dice count is multiplied by 2/3/4 at character levels 5/11/17.</summary>
    public bool Cantrip { get; set; }
}

public enum AreaShape { Sphere, Cone, Line, Cube, Emanation }

/// <summary>An area of effect resolved on the grid (see <see cref="Areas"/>).</summary>
public sealed class AreaSpec
{
    public AreaShape Shape { get; set; }
    /// <summary>Radius (sphere, emanation), length (cone, line) or side (cube) in feet.</summary>
    public int SizeFt { get; set; }
    /// <summary>Width of a line in feet.</summary>
    public int WidthFt { get; set; } = 5;
    /// <summary>"point" (a chosen point within range) or "self" (originates from the source's space).</summary>
    public string Origin { get; set; } = "point";
}

/// <summary>A persistent, controllable effect such as Spiritual Weapon: it occupies a position and can repeat an attack.</summary>
public sealed class SummonSpec
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>How far it can be moved when its attack is repeated.</summary>
    public int MoveFt { get; set; } = 20;
    /// <summary>"bonus" or "action": the cost of repeating the attack on later turns.</summary>
    public string Cost { get; set; } = "bonus";
    /// <summary>Strikes everybody within this many feet of where it stands instead of one creature (Moonbeam, Call Lightning).</summary>
    public int AreaFt { get; set; }
    /// <summary>With an area: the caster's friends are spared (Conjure Animals).</summary>
    public bool Spares { get; set; }
    /// <summary>The (attack-gated) effect it delivers to a creature within 5 feet of it.</summary>
    public Effect? Attack { get; set; }
}

/// <summary>Which stat a <see cref="Modifier"/> changes.</summary>
public enum ModStat
{
    /// <summary>Bonus to Armor Class.</summary>
    Ac,
    /// <summary>Replaces the unarmored base AC with Value + Dex modifier (Mage Armor: 13).</summary>
    AcBase,
    /// <summary>The Armor Class is at least Value (Barkskin: 17).</summary>
    AcMin,
    /// <summary>The bearer's attack rolls: Value, Dice and/or Adv.</summary>
    Attack,
    /// <summary>Attack rolls made AGAINST the bearer: Value, Dice and/or Adv (advantage = attackers have advantage).</summary>
    Attacked,
    /// <summary>The bearer's damage rolls: Value and/or Dice.</summary>
    Damage,
    /// <summary>Saving throws (filter with Abilities / Condition).</summary>
    Save,
    /// <summary>Ability checks (filter with Abilities / Skills).</summary>
    Check,
    Initiative,
    /// <summary>Speed in feet (negative to slow; -1000 pins it at 0).</summary>
    Speed,
    Resistance, Immunity, Vulnerability,
    ConditionImmunity,
    MaxHp,
    /// <summary>Extra maximum HP per character level (Dwarven Toughness).</summary>
    HpPerLevel,
    /// <summary>Lowest d20 roll that is a critical hit with weapons/unarmed strikes (Improved Critical: 19).</summary>
    CritRange,
    /// <summary>Darkvision range in feet (highest wins).</summary>
    Darkvision,
    PassivePerception,
    /// <summary>A die held back until it can turn a failed D20 Test into a success (Bardic Inspiration); see <see cref="Inspiration"/>.</summary>
    Inspiration,
    /// <summary>The bearer's spell save DC (Innate Sorcery: +1).</summary>
    SpellDc,
}

/// <summary>
/// One declarative stat change. Used passively by features/traits and for a duration by the "modify" effect.
/// Filters narrow when it applies; unset filters match everything.
/// </summary>
public sealed class Modifier
{
    public ModStat Stat { get; set; }
    public int? Value { get; set; }
    /// <summary>Named value added to <see cref="Value"/>: "proficiency", "level", "str_mod".."cha_mod", "wis_mod_min1" (of the bearer).</summary>
    public string? ValueFrom { get; set; }
    /// <summary>Bonus die rolled and added, e.g. "1d4" (Bless).</summary>
    public string? Dice { get; set; }
    /// <summary><see cref="Dice"/> is subtracted instead of added (Bane).</summary>
    public bool Penalty { get; set; }
    /// <summary>Advantage or disadvantage granted on the roll.</summary>
    public AdvantageState? Adv { get; set; }
    /// <summary>Limit to these abilities (saves/checks/attacks using them).</summary>
    public List<Ability>? Abilities { get; set; }
    /// <summary>Limit to these skill ids. The placeholder "$skill" is replaced by the skill chosen in the command (Guidance).</summary>
    public List<string>? Skills { get; set; }
    /// <summary>Damage type for resistance/immunity/vulnerability ("all" = every type).</summary>
    public string? DamageType { get; set; }
    /// <summary>Condition id: for condition_immunity, or "saves to avoid or end this condition" for save modifiers.</summary>
    public string? Condition { get; set; }
    /// <summary>
    /// Situational tags that must all hold, comma separated: "melee", "ranged", "weapon", "spell", "unarmed",
    /// "armored" (wearing armor), "unarmored", "unshielded", "sight" (checks relying on sight), "hearing".
    /// </summary>
    public string? When { get; set; }
    /// <summary>The modifier is consumed after applying to this many rolls (Guiding Bolt, Help, Vex: 1).</summary>
    public int? Uses { get; set; }
    /// <summary>Only for rolls against/by this creature id (Attack: the target; Attacked: the attacker). "$target" in data = the creature the effect was aimed at.</summary>
    public string? OtherId { get; set; }
    /// <summary>Only for rolls against/by creatures of these types (Protection from Evil and Good).</summary>
    public List<string>? OtherTypes { get; set; }
    public string? Label { get; set; }

    public Modifier Clone() => Json.Clone(this);
}

/// <summary>
/// One declarative effect. A flat record with a <see cref="Type"/> discriminator: only the fields relevant to the
/// type are read. Spells, features, items, monster abilities and DM rulings all compile to lists of these and are
/// executed by <see cref="EffectExecutor"/>.
/// </summary>
public sealed class Effect
{
    public EffectType Type { get; set; }
    public string? Label { get; set; }
    /// <summary>"target" (default) or "self" (the source creature, e.g. a rider that buffs the attacker).</summary>
    public string? ApplyTo { get; set; }
    /// <summary>The effect only happens on a hit; <see cref="OnHit"/> riders share the same roll.</summary>
    public AttackSpec? Attack { get; set; }
    /// <summary>The target saves; <see cref="OnFail"/> riders share the same save.</summary>
    public SaveSpec? Save { get; set; }

    /// <summary>Dice expression for damage/heal/temp HP, e.g. "8d6" or "1d4+1".</summary>
    public string? Dice { get; set; }
    /// <summary>Flat amount (damage, healing, temp HP, resource uses, revive HP).</summary>
    public int? Amount { get; set; }
    /// <summary>Named amount added: "level" (source's level), "proficiency", "ability_mod" (same as AddAbilityMod).</summary>
    public string? AmountFrom { get; set; }
    public string? DamageType { get; set; }
    /// <summary>The caster chooses among these: the first that the target neither resists nor ignores, a weakness before all.</summary>
    public List<string>? DamageTypes { get; set; }
    /// <summary>Every die that shows its highest number is rolled again and added, up to the caster's ability modifier in extra dice (Sorcerous Burst).</summary>
    public bool Bursts { get; set; }
    /// <summary>When two of the damage dice match, the attack leaps to another enemy within this many feet, at most once per slot level (Chromatic Orb).</summary>
    public int? LeapFt { get; set; }
    /// <summary>Hit or miss, the attack then bursts over everybody within 5 feet of the target, the target included (Ice Knife).</summary>
    public List<Effect>? Burst { get; set; }
    /// <summary>The source regains half the damage dealt (Vampiric Touch).</summary>
    public bool Drain { get; set; }
    /// <summary>Add the source's spellcasting (or supplied) ability modifier.</summary>
    public bool AddAbilityMod { get; set; }
    public ScalingSpec? Scaling { get; set; }

    public string? Condition { get; set; }
    public DurationSpec? Duration { get; set; }
    public SaveEndsSpec? SaveEnds { get; set; }
    /// <summary>The timed effect ends as soon as the affected creature takes damage (Sleep, Turn Undead).</summary>
    public bool EndsOnDamage { get; set; }
    /// <summary>Only affects creatures whose type or tags include one of these (e.g. ["undead"], ["humanoid"]).</summary>
    public List<string>? CreatureTypes { get; set; }
    /// <summary>Never affects creatures whose type or tags include one of these (Ghoul claw: ["undead", "elf"]).</summary>
    public List<string>? ExceptCreatureTypes { get; set; }
    /// <summary>For the Grappled condition: the DC of the Athletics/Acrobatics check to escape.</summary>
    public int? EscapeDc { get; set; }
    /// <summary>The bearer can use an action for a Strength (Athletics) check against the effect's save DC to end it (Ensnaring Strike). Unlike a grapple it holds wherever the caster stands.</summary>
    public bool EscapeBySaveDc { get; set; }
    /// <summary>Damage the affected creature takes at the start of each of its turns while a condition or modify effect lasts, e.g. "1d6" + "fire"; grows with <see cref="Scaling"/>.</summary>
    public string? TurnDamage { get; set; }
    public string? TurnDamageType { get; set; }
    /// <summary>While a modify effect lasts, the creature gains the caster's ability modifier in Temporary Hit Points at the start of each of its turns (Heroism).</summary>
    public bool TurnTempHp { get; set; }
    /// <summary>Creatures the effect does not apply to are passed over without an event (Divine Smite's extra die against Undead).</summary>
    public bool Quiet { get; set; }
    /// <summary>Only affects creatures of this size or smaller.</summary>
    public Size? MaxSize { get; set; }

    public List<Modifier>? Modifiers { get; set; }

    public int? Feet { get; set; }
    /// <summary>"away" (push) or "toward" (pull), relative to the source or area origin.</summary>
    public string? Direction { get; set; }

    public int? Bright { get; set; }
    public int? Dim { get; set; }

    public string? Resource { get; set; }
    public SummonSpec? Summon { get; set; }

    /// <summary>Riders applied to the target when this effect's attack hits.</summary>
    public List<Effect>? OnHit { get; set; }
    /// <summary>Riders applied to the target when it fails this effect's save.</summary>
    public List<Effect>? OnFail { get; set; }

    public Effect Clone() => Json.Clone(this);
}
