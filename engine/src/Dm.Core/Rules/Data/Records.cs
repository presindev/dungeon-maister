using System.Text.Json.Serialization;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Data;

/// <summary>Where a record comes from in the pinned rules document.</summary>
public sealed class SourceRef
{
    public string Doc { get; set; } = "SRD 5.2.1";
    public int Page { get; set; }
    public string Section { get; set; } = "";
}

/// <summary>Base of every rulepack record: a stable snake_case id, a display name and a source citation.</summary>
public abstract class Record
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public SourceRef Source { get; set; } = new();
    public override string ToString() => Id;
}

public enum Ability { Str, Dex, Con, Int, Wis, Cha }

public enum Size { Tiny, Small, Medium, Large, Huge, Gargantuan }

/// <summary>The six ability scores.</summary>
public sealed class AbilityScores
{
    public int Str { get; set; } = 10;
    public int Dex { get; set; } = 10;
    public int Con { get; set; } = 10;
    public int Int { get; set; } = 10;
    public int Wis { get; set; } = 10;
    public int Cha { get; set; } = 10;

    public AbilityScores() { }
    public AbilityScores(int str, int dex, int con, int @int, int wis, int cha)
    { Str = str; Dex = dex; Con = con; Int = @int; Wis = wis; Cha = cha; }

    public int Get(Ability a) => a switch
    {
        Ability.Str => Str, Ability.Dex => Dex, Ability.Con => Con,
        Ability.Int => Int, Ability.Wis => Wis, _ => Cha,
    };

    public void Set(Ability a, int value)
    {
        switch (a)
        {
            case Ability.Str: Str = value; break;
            case Ability.Dex: Dex = value; break;
            case Ability.Con: Con = value; break;
            case Ability.Int: Int = value; break;
            case Ability.Wis: Wis = value; break;
            default: Cha = value; break;
        }
    }

    /// <summary>Ability modifier: floor((score − 10) / 2). SRD 5.2.1 p.5.</summary>
    public int Mod(Ability a) => ModOf(Get(a));
    public static int ModOf(int score) => (int)Math.Floor((score - 10) / 2.0);
    public AbilityScores Clone() => new(Str, Dex, Con, Int, Wis, Cha);
}

public sealed class SkillDef : Record
{
    public Ability Ability { get; set; }
    public string Description { get; set; } = "";
}

/// <summary>Declarative mechanics of a condition. Everything the engine does for a condition is read from here.</summary>
public sealed class ConditionRules
{
    /// <summary>Other conditions the bearer also counts as having (Paralyzed → Incapacitated).</summary>
    public List<string> Implies { get; set; } = new();
    /// <summary>Cannot take actions, bonus actions or reactions; concentration ends.</summary>
    public bool NoActions { get; set; }
    public bool SpeedZero { get; set; }
    /// <summary>Cannot see: fails sight checks, attacks at disadvantage, attacked at advantage.</summary>
    public bool CannotSee { get; set; }
    /// <summary>Cannot be seen without special senses: attacks at advantage, attacked at disadvantage, advantage on initiative.</summary>
    public bool Unseen { get; set; }
    public bool AttackDisadvantage { get; set; }
    public bool AttackedAdvantage { get; set; }
    /// <summary>Prone: attackers within 5 ft have advantage, others disadvantage.</summary>
    public bool AttackedAdvantageWithin5ElseDisadvantage { get; set; }
    public bool CheckDisadvantage { get; set; }
    /// <summary>The attack/check penalties only apply while the condition's source is in line of sight (Frightened).</summary>
    public bool OnlyWhileSourceVisible { get; set; }
    /// <summary>Cannot willingly move closer to the source (Frightened).</summary>
    public bool CannotApproachSource { get; set; }
    /// <summary>Cannot attack or target the source with harmful effects (Charmed).</summary>
    public bool CannotHarmSource { get; set; }
    /// <summary>Disadvantage on attacks against anyone but the source (Grappled).</summary>
    public bool AttackDisadvantageExceptSource { get; set; }
    public List<Ability> AutoFailSaves { get; set; } = new();
    public List<Ability> SaveDisadvantage { get; set; } = new();
    /// <summary>Hits from attackers within 5 ft are critical hits.</summary>
    public bool CritWhenHitWithin5 { get; set; }
    public bool InitiativeDisadvantage { get; set; }
    public bool InitiativeAdvantage { get; set; }
    public List<string> Resistances { get; set; } = new();
    public List<string> Immunities { get; set; } = new();
    /// <summary>Standing up (ending it) costs half speed; movement is crawling (Prone).</summary>
    public bool Crawl { get; set; }
    /// <summary>Cannot hear (flavour for the DM; fails hearing checks).</summary>
    public bool CannotHear { get; set; }
    public bool CannotSpeak { get; set; }
}

public sealed class ConditionDef : Record
{
    public string Description { get; set; } = "";
    public ConditionRules Rules { get; set; } = new();
}

/// <summary>Common base for everything that can sit in an inventory.</summary>
public abstract class ItemDef : Record
{
    public double Weight { get; set; }
    public double CostGp { get; set; }
    public string Description { get; set; } = "";
    [JsonIgnore] public abstract string ItemClass { get; }
}

public sealed class RangeSpec
{
    public int Normal { get; set; }
    public int Long { get; set; }
}

public sealed class WeaponDef : ItemDef
{
    /// <summary>"simple" or "martial".</summary>
    public string Category { get; set; } = "simple";
    /// <summary>True for Ranged weapons (bows, crossbows, darts, slings); false for Melee weapons.</summary>
    public bool Ranged { get; set; }
    public string Damage { get; set; } = "1d4";
    public string DamageType { get; set; } = "bludgeoning";
    /// <summary>finesse, light, heavy, reach, thrown, two_handed, versatile, ammunition, loading.</summary>
    public List<string> Properties { get; set; } = new();
    /// <summary>Damage when a Versatile weapon is wielded in two hands.</summary>
    public string? VersatileDamage { get; set; }
    /// <summary>Range of a ranged or thrown weapon in feet.</summary>
    public RangeSpec? Range { get; set; }
    /// <summary>Item id of the ammunition it fires (arrow, bolt, sling_bullet…).</summary>
    public string? Ammunition { get; set; }
    /// <summary>cleave, graze, nick, push, sap, slow, topple, vex.</summary>
    public string? Mastery { get; set; }
    [JsonIgnore] public override string ItemClass => "weapon";
    public bool Has(string property) => Properties.Contains(property);
}

public sealed class ArmorDef : ItemDef
{
    /// <summary>"light", "medium", "heavy" or "shield".</summary>
    public string Category { get; set; } = "light";
    /// <summary>Base AC of body armor (0 for shields).</summary>
    public int BaseAc { get; set; }
    /// <summary>Maximum Dex modifier added: null = unlimited (light), 2 (medium), 0 (heavy).</summary>
    public int? DexCap { get; set; }
    /// <summary>AC bonus of a shield (+2).</summary>
    public int AcBonus { get; set; }
    /// <summary>Strength score required to avoid the 10 ft speed reduction (0 = none).</summary>
    public int StrengthRequired { get; set; }
    public bool StealthDisadvantage { get; set; }
    [JsonIgnore] public override string ItemClass => "armor";
}

public sealed class ItemQty
{
    public string Item { get; set; } = "";
    public int Qty { get; set; } = 1;
}

/// <summary>What happens when a creature uses an item (Utilize / bonus action for potions).</summary>
public sealed class ItemUse
{
    /// <summary>"action" (Utilize), "bonus" (potions, SRD 5.2.1) or "free".</summary>
    public string Cost { get; set; } = "action";
    /// <summary>"self" or "creature" (self or a creature within 5 ft).</summary>
    public string Target { get; set; } = "self";
    public bool Consumed { get; set; } = true;
    public List<Effect> Effects { get; set; } = new();
    /// <summary>Optional check the user makes first (Healer's Kit has none; a DC 10 Medicine check to stabilise would be listed here).</summary>
    public string? Handler { get; set; }
}

public sealed class LightSpec
{
    public int Bright { get; set; }
    public int Dim { get; set; }
    public int Minutes { get; set; }
}

public sealed class GearDef : ItemDef
{
    /// <summary>"gear", "potion", "tool", "ammunition", "focus", "pack", "light", "kit", "container", "clothing", "treasure".</summary>
    public string Kind { get; set; } = "gear";
    public ItemUse? Use { get; set; }
    /// <summary>Light shed while lit/held (torch: 20/20 for 60 minutes).</summary>
    public LightSpec? Light { get; set; }
    /// <summary>For tools: the ability normally used with it.</summary>
    public Ability? ToolAbility { get; set; }
    /// <summary>For packs: the items inside.</summary>
    public List<ItemQty> Contents { get; set; } = new();
    [JsonIgnore] public override string ItemClass => Kind;
}

public sealed class SkillChoice
{
    public int Count { get; set; }
    /// <summary>Skill ids to choose from; empty = any skill.</summary>
    public List<string> From { get; set; } = new();
}

/// <summary>Static grants of a feature, applied once when the feature is gained.</summary>
public sealed class GrantSpec
{
    public List<string> Skills { get; set; } = new();
    public SkillChoice? SkillChoice { get; set; }
    public List<string> Tools { get; set; } = new();
    public List<Ability> Saves { get; set; } = new();
    public List<string> WeaponTraining { get; set; } = new();
    public List<string> ArmorTraining { get; set; } = new();
    public List<string> Cantrips { get; set; } = new();
    /// <summary>Spells that are always prepared (do not count against the prepared limit).</summary>
    public List<string> Spells { get; set; } = new();
    /// <summary>Spells castable without a slot from a resource pool: spell id → pool id (Favored Enemy: Hunter's Mark).</summary>
    public Dictionary<string, string> FreeSpells { get; set; } = new();
    public List<string> Languages { get; set; } = new();
    /// <summary>Number of skills in which the creature gains Expertise (chosen among its proficiencies).</summary>
    public int ExpertiseCount { get; set; }
    /// <summary>Actions that may be taken as a Bonus Action: "dash", "disengage", "hide" (Cunning Action, Nimble Escape).</summary>
    public List<string> BonusActionOptions { get; set; } = new();
    /// <summary>Attacks per Attack action (Extra Attack: 2).</summary>
    public int? AttacksPerAction { get; set; }
    /// <summary>Category of feat the bearer picks: "origin" (Human Versatile) or "fighting_style".</summary>
    public string? FeatChoice { get; set; }
    public bool HeroicInspirationOnLongRest { get; set; }
}

public sealed class ResourceSpec
{
    public string Id { get; set; } = "";
    /// <summary>Maximum uses by character level (index 0 = level 1; the last entry extends upward).</summary>
    public List<int> MaxByLevel { get; set; } = new();
    /// <summary>Alternative: uses from the bearer's numbers, at least one: "proficiency", "cha_mod"… (see <see cref="Stats.Named"/>).</summary>
    public string? MaxFrom { get; set; }
    /// <summary>"short_rest" or "long_rest": when all uses return.</summary>
    public string Recharge { get; set; } = "long_rest";
    /// <summary>Uses regained on a short rest when Recharge is long_rest (Second Wind, Channel Divinity: 1).</summary>
    public int ShortRestRegain { get; set; }
}

/// <summary>An activatable use of a feature (Second Wind, Turn Undead…).</summary>
public sealed class FeatureAction
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>"action", "magic" (the Magic action), "bonus", "reaction" or "free".</summary>
    public string Cost { get; set; } = "action";
    public string? Resource { get; set; }
    public int ResourceCost { get; set; } = 1;
    /// <summary>"self", "creature", "ally", "enemy", "creatures" (every eligible creature in range, optionally chosen).</summary>
    public string Target { get; set; } = "self";
    public int RangeFt { get; set; }
    /// <summary>Ability whose modifier and save DC (8 + PB + mod) the effects use; null = the spellcasting ability.</summary>
    public Ability? Ability { get; set; }
    public List<Effect> Effects { get; set; } = new();
    /// <summary>Code handler key for special cases; null = purely declarative.</summary>
    public string? Handler { get; set; }
}

/// <summary>
/// A class feature, species trait, feat or monster trait. Behaviour is declarative where possible
/// (<see cref="Modifiers"/>, <see cref="Grants"/>, <see cref="Resource"/>, <see cref="Actions"/>); genuinely special
/// behaviour is implemented in code keyed by <see cref="Record.Id"/> (see COVERAGE.md).
/// </summary>
public sealed class FeatureDef : Record
{
    /// <summary>"class_feature", "species_trait", "feat", "monster_trait".</summary>
    public string Kind { get; set; } = "class_feature";
    /// <summary>For feats: "origin", "general", "fighting_style".</summary>
    public string? Category { get; set; }
    public string Description { get; set; } = "";
    /// <summary>Always-on modifiers.</summary>
    public List<Modifier> Modifiers { get; set; } = new();
    public GrantSpec? Grants { get; set; }
    public ResourceSpec? Resource { get; set; }
    public List<FeatureAction> Actions { get; set; } = new();
    /// <summary>Level-scaled numbers by name, index 0 = level 1 (e.g. "dice": [1,1,2,2,3] for Sneak Attack).</summary>
    public Dictionary<string, List<int>> Scale { get; set; } = new();
    /// <summary>Named options when the feature requires a choice (Divine Order: protector/thaumaturge); each option is a feature id gained.</summary>
    public List<string> Options { get; set; } = new();
    /// <summary>As an option: only for those who already have this feature (Thirsting Blade: Pact of the Blade).</summary>
    public string? Requires { get; set; }

    public int ScaleAt(string key, int level, int fallback = 0)
    {
        if (!Scale.TryGetValue(key, out var list) || list.Count == 0) return fallback;
        return list[Math.Clamp(level - 1, 0, list.Count - 1)];
    }
}

public sealed class LineageDef
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<Modifier> Modifiers { get; set; } = new();
    public int? Speed { get; set; }
    /// <summary>Feature ids that come with this lineage (a giant's boon, a dragon's breath).</summary>
    public List<string> Traits { get; set; } = new();
    public List<string> Cantrips { get; set; } = new();
    /// <summary>Spells gained at character levels ("3": "detect_magic"), always prepared with one free casting per long rest.</summary>
    public Dictionary<string, string> SpellsByLevel { get; set; } = new();
}

public sealed class SpeciesDef : Record
{
    public string CreatureType { get; set; } = "humanoid";
    /// <summary>Allowed sizes; the first is the default.</summary>
    public List<Size> Sizes { get; set; } = new() { Size.Medium };
    public int Speed { get; set; } = 30;
    public string Description { get; set; } = "";
    /// <summary>Feature ids of the species traits.</summary>
    public List<string> Traits { get; set; } = new();
    public List<LineageDef> Lineages { get; set; } = new();
}

public sealed class EquipmentPackage
{
    public string Id { get; set; } = "a";
    public List<ItemQty> Items { get; set; } = new();
    public double Gp { get; set; }
}

public sealed class BackgroundDef : Record
{
    public string Description { get; set; } = "";
    /// <summary>The three abilities the background can raise (+2/+1 or +1/+1/+1).</summary>
    public List<Ability> AbilityScores { get; set; } = new();
    /// <summary>Origin feat id.</summary>
    public string Feat { get; set; } = "";
    /// <summary>Fixed choices the background makes for its feat (Magic Initiate (Cleric): {"spell_list":"cleric"}).</summary>
    public Dictionary<string, string> FeatChoices { get; set; } = new();
    public List<string> SkillProficiencies { get; set; } = new();
    public string? ToolProficiency { get; set; }
    public List<EquipmentPackage> EquipmentPackages { get; set; } = new();
}

public sealed class SpellcastingProgression
{
    public Ability Ability { get; set; }
    /// <summary>Cantrips known by class level (index 0 = level 1).</summary>
    public List<int> CantripsKnown { get; set; } = new();
    /// <summary>Prepared spells of level 1+ by class level.</summary>
    public List<int> Prepared { get; set; } = new();
    /// <summary>Spell slots by class level: Slots[level-1][spellLevel-1].</summary>
    public List<List<int>> Slots { get; set; } = new();
    /// <summary>Pact Magic: all slots are of one level and return on a Short Rest (Warlock).</summary>
    public bool Pact { get; set; }
    /// <summary>True for Wizards: prepared spells come from a spellbook.</summary>
    public bool Spellbook { get; set; }
    /// <summary>Spells in the starting spellbook / added per level.</summary>
    public int SpellbookStart { get; set; }
    public int SpellbookPerLevel { get; set; }
}

public sealed class ClassLevel
{
    public int Level { get; set; }
    public List<string> Features { get; set; } = new();
}

public sealed class SubclassDef : Record
{
    public string Description { get; set; } = "";
    /// <summary>Feature ids gained by class level ("3": [...]).</summary>
    public Dictionary<string, List<string>> Features { get; set; } = new();
    /// <summary>Always-prepared spells by class level ("3": [...]).</summary>
    public Dictionary<string, List<string>> AlwaysPrepared { get; set; } = new();
}

/// <summary>Choices the builder makes when the caller leaves them unspecified ("a halfling rogue").</summary>
public sealed class ClassDefaults
{
    /// <summary>Standard array assignment suggested for the class.</summary>
    public AbilityScores? Abilities { get; set; }
    public string Background { get; set; } = "";
    public List<string> Skills { get; set; } = new();
    public List<string> Expertise { get; set; } = new();
    public string EquipmentPackage { get; set; } = "a";
    public List<string> Cantrips { get; set; } = new();
    public List<string> Spellbook { get; set; } = new();
    public List<string> PreparedSpells { get; set; } = new();
    public List<string> WeaponMasteries { get; set; } = new();
    /// <summary>Default option per choice feature id ("fighting_style": "defense", "divine_order": "protector").</summary>
    public Dictionary<string, string> FeatureChoices { get; set; } = new();
    /// <summary>Ability raised by the default level-4 Ability Score Improvement (+2, or +1/+1 with the second entry).</summary>
    public List<Ability> AsiOrder { get; set; } = new();
    /// <summary>Spells added to the prepared list as levels are gained, in priority order.</summary>
    public List<string> SpellPriority { get; set; } = new();
}

public sealed class ClassDef : Record
{
    public string Description { get; set; } = "";
    public int HitDie { get; set; } = 8;
    public List<Ability> PrimaryAbilities { get; set; } = new();
    public List<Ability> SaveProficiencies { get; set; } = new();
    public SkillChoice SkillChoices { get; set; } = new();
    /// <summary>"simple", "martial", "martial_finesse_or_light".</summary>
    public List<string> WeaponTraining { get; set; } = new();
    /// <summary>"light", "medium", "heavy", "shield".</summary>
    public List<string> ArmorTraining { get; set; } = new();
    public List<string> ToolProficiencies { get; set; } = new();
    public List<EquipmentPackage> EquipmentPackages { get; set; } = new();
    /// <summary>Number of weapon kinds whose mastery the class can use, by level (empty = none).</summary>
    public List<int> WeaponMasteryCount { get; set; } = new();
    public SpellcastingProgression? Spellcasting { get; set; }
    public List<ClassLevel> Levels { get; set; } = new();
    public int SubclassLevel { get; set; } = 3;
    public List<SubclassDef> Subclasses { get; set; } = new();
    public ClassDefaults Defaults { get; set; } = new();

    public IEnumerable<string> FeaturesAt(int level) =>
        Levels.Where(l => l.Level == level).SelectMany(l => l.Features);
}

public sealed class SpellTargeting
{
    /// <summary>"self", "creature" (one or more chosen creatures), "area" (see Area), "point", "none" (utility; the DM narrates).</summary>
    public string Kind { get; set; } = "creature";
    /// <summary>Number of creatures (or rays/darts) chosen.</summary>
    public int Count { get; set; } = 1;
    /// <summary>Extra targets per slot level above the spell's level.</summary>
    public int CountPerSlotLevel { get; set; }
    /// <summary>A cantrip that makes one more attack at levels 5, 11 and 17 (Eldritch Blast).</summary>
    public bool CountPerTier { get; set; }
    /// <summary>The same creature may be chosen more than once (Magic Missile, Scorching Ray).</summary>
    public bool AllowRepeat { get; set; }
    /// <summary>"any", "ally" (willing creatures incl. self), "enemy", "other" (not self), "dead".</summary>
    public string Filter { get; set; } = "any";
    public List<string>? CreatureTypes { get; set; }
    public AreaSpec? Area { get; set; }
    /// <summary>Area spells: the caster chooses which creatures in the area are affected (Sleep).</summary>
    public bool ChooseCreatures { get; set; }
    /// <summary>Area spells originating from self: whether the caster is affected too.</summary>
    public bool IncludeSelf { get; set; }
}

public sealed class SpellDef : Record
{
    /// <summary>0 = cantrip.</summary>
    public int Level { get; set; }
    public string School { get; set; } = "";
    /// <summary>Class ids whose spell list includes it.</summary>
    public List<string> Classes { get; set; } = new();
    /// <summary>"action", "bonus", "reaction", or "minute" (a casting time of 1 minute or longer: cannot be cast in combat).</summary>
    public string CastingTime { get; set; } = "action";
    /// <summary>For reaction spells: "hit_by_attack" (Shield).</summary>
    public string? ReactionTrigger { get; set; }
    /// <summary>A Bonus Action spell cast immediately after a hit, on the creature that was hit: "weapon" (any weapon) or "melee" (Melee weapon or Unarmed Strike).</summary>
    public string? AfterHit { get; set; }
    public bool Ritual { get; set; }
    /// <summary>Component letters, e.g. "V,S,M".</summary>
    public string Components { get; set; } = "V,S";
    public string? Material { get; set; }
    /// <summary>Gold cost of the Material component. If the material text says the spell consumes it, the cost is paid from the caster's coins.</summary>
    public double MaterialCostGp { get; set; }
    /// <summary>Range in feet; 0 = Self, 5 with Touch = true for touch spells.</summary>
    public int RangeFt { get; set; }
    public bool Touch { get; set; }
    public DurationSpec Duration { get; set; } = new();
    public bool Concentration { get; set; }
    public string Description { get; set; } = "";
    public string? HigherLevels { get; set; }
    public SpellTargeting Targeting { get; set; } = new();
    public List<Effect> Effects { get; set; } = new();
    /// <summary>Code handler key for special cases (null = purely declarative).</summary>
    public string? Handler { get; set; }
    /// <summary>AI role hint: "damage", "heal", "buff", "control", "defense", "utility".</summary>
    public string Role { get; set; } = "utility";

    [JsonIgnore] public bool Verbal => Components.Contains('V');
}

public sealed class DamagePart
{
    public string Dice { get; set; } = "";
    public string Type { get; set; } = "";
}

public sealed class MultiattackStep
{
    /// <summary>Action id of this monster.</summary>
    public string Action { get; set; } = "";
    public int Count { get; set; } = 1;
    /// <summary>Alternative action ids that may replace this step (e.g. a ranged attack instead of melee).</summary>
    public List<string> Or { get; set; } = new();
}

public enum MonsterActionKind
{
    /// <summary>One attack roll: Attack + Damage (+ OnHit riders).</summary>
    Attack,
    /// <summary>Several attacks: Sequence.</summary>
    Multiattack,
    /// <summary>Non-attack ability: Effects (with their own saves) on a target or Area.</summary>
    Special,
    /// <summary>Takes one of the listed standard actions (Options: dash/disengage/hide/dodge).</summary>
    Options,
    /// <summary>Casts the spell with id Spell.</summary>
    Spell,
}

public sealed class MonsterAction
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public MonsterActionKind Kind { get; set; } = MonsterActionKind.Attack;
    public AttackSpec? Attack { get; set; }
    public List<DamagePart> Damage { get; set; } = new();
    /// <summary>Extra damage when the attack roll had Advantage (Goblin Warrior).</summary>
    public DamagePart? BonusDamageIfAdvantage { get; set; }
    /// <summary>Riders applied to the target on a hit (conditions with or without saves, forced movement…).</summary>
    public List<Effect> OnHit { get; set; } = new();
    /// <summary>Effects of a Special ability.</summary>
    public List<Effect> Effects { get; set; } = new();
    /// <summary>Area of a Special ability; null = single target.</summary>
    public AreaSpec? Area { get; set; }
    /// <summary>Range in feet of a Special ability (0 = self/area from self).</summary>
    public int RangeFt { get; set; }
    /// <summary>Recharge X–6: the minimum d6 roll at the start of its turn that recharges it (5 = "Recharge 5–6").</summary>
    public int? Recharge { get; set; }
    public int? UsesPerDay { get; set; }
    public List<MultiattackStep> Sequence { get; set; } = new();
    public List<string> Options { get; set; } = new();
    public string? Spell { get; set; }
    /// <summary>Slot level the spell is cast at when Kind = spell (default: the spell's level).</summary>
    public int? SpellLevel { get; set; }
    /// <summary>Code handler key for special cases.</summary>
    public string? Handler { get; set; }
    /// <summary>The ability is a healing/support one (AI hint).</summary>
    public string Role { get; set; } = "damage";
}

public sealed class MonsterSpellcasting
{
    public Ability Ability { get; set; } = Ability.Wis;
    public int SaveDc { get; set; }
    public int AttackBonus { get; set; }
    public List<string> AtWill { get; set; } = new();
    /// <summary>Spell id → uses per day.</summary>
    public Dictionary<string, int> PerDay { get; set; } = new();
    /// <summary>Names of stat-block spells not present in this rulepack (kept for honesty; not castable).</summary>
    public List<string> Omitted { get; set; } = new();
}

public sealed class MonsterDef : Record
{
    public Size Size { get; set; } = Size.Medium;
    /// <summary>Creature type in lower case: "humanoid", "undead", "beast"…</summary>
    public string Type { get; set; } = "humanoid";
    public List<string> Tags { get; set; } = new();
    public string Alignment { get; set; } = "";
    public int Ac { get; set; } = 10;
    /// <summary>Average hit points from the stat block.</summary>
    public int Hp { get; set; } = 1;
    public string HpDice { get; set; } = "1d8";
    /// <summary>Walking speed in feet.</summary>
    public int Speed { get; set; } = 30;
    /// <summary>Other speeds: "fly", "climb", "swim", "burrow".</summary>
    public Dictionary<string, int> Speeds { get; set; } = new();
    public AbilityScores Abilities { get; set; } = new();
    /// <summary>Total saving throw bonuses as printed, keyed "str".."cha" (omit to use the ability modifier).</summary>
    public Dictionary<string, int> Saves { get; set; } = new();
    /// <summary>Total skill bonuses as printed, keyed by skill id.</summary>
    public Dictionary<string, int> Skills { get; set; } = new();
    public List<string> Resistances { get; set; } = new();
    public List<string> Immunities { get; set; } = new();
    public List<string> Vulnerabilities { get; set; } = new();
    public List<string> ConditionImmunities { get; set; } = new();
    /// <summary>Special senses in feet: "darkvision", "blindsight", "tremorsense", "truesight".</summary>
    public Dictionary<string, int> Senses { get; set; } = new();
    public int PassivePerception { get; set; } = 10;
    public List<string> Languages { get; set; } = new();
    /// <summary>Challenge rating as printed: "0", "1/8", "1/4", "1/2", "1", "2"…</summary>
    public string Cr { get; set; } = "0";
    public int Xp { get; set; }
    public int Pb { get; set; } = 2;
    /// <summary>Initiative bonus as printed.</summary>
    public int Initiative { get; set; }
    /// <summary>Item ids from the Gear line (only ids present in the rulepack).</summary>
    public List<string> Gear { get; set; } = new();
    /// <summary>Traits: inline feature definitions (kind "monster_trait"). Shared traits reuse the same id.</summary>
    public List<FeatureDef> Traits { get; set; } = new();
    public List<MonsterAction> Actions { get; set; } = new();
    public List<MonsterAction> BonusActions { get; set; } = new();
    public List<MonsterAction> Reactions { get; set; } = new();
    public MonsterSpellcasting? Spellcasting { get; set; }
    public string Description { get; set; } = "";

    public static double CrValue(string cr) => cr switch
    {
        "1/8" => 0.125, "1/4" => 0.25, "1/2" => 0.5,
        _ => double.TryParse(cr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0,
    };
}

public sealed class DcEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Dc { get; set; }
}

public sealed class EncounterBudget
{
    public int Level { get; set; }
    public int Low { get; set; }
    public int Moderate { get; set; }
    public int High { get; set; }
}

public sealed class TravelPace
{
    public string Id { get; set; } = "";
    public int FeetPerMinute { get; set; }
    public double MilesPerHour { get; set; }
    public int MilesPerDay { get; set; }
    public string Effect { get; set; } = "";
}

/// <summary>Lookup tables of the rulepack (tables.json).</summary>
public sealed class RuleTables
{
    public SourceRef Source { get; set; } = new();
    /// <summary>XP needed to BE each level (index 0 = level 1 = 0 XP).</summary>
    public List<int> XpThresholds { get; set; } = new();
    /// <summary>Proficiency bonus by level (index 0 = level 1).</summary>
    public List<int> ProficiencyByLevel { get; set; } = new();
    /// <summary>XP by challenge rating string.</summary>
    public Dictionary<string, int> CrXp { get; set; } = new();
    public List<DcEntry> DcLadder { get; set; } = new();
    /// <summary>XP budget per character by level and difficulty.</summary>
    public List<EncounterBudget> EncounterXpBudgets { get; set; } = new();
    public List<TravelPace> TravelPaces { get; set; } = new();
    /// <summary>The standard array of ability scores.</summary>
    public List<int> StandardArray { get; set; } = new() { 15, 14, 13, 12, 10, 8 };
    public List<string> DamageTypes { get; set; } = new();
    public List<string> CreatureTypes { get; set; } = new();
}

/// <summary>One erratum applied on top of the pinned source text.</summary>
public sealed class RulesPatch
{
    public string Id { get; set; } = "";
    /// <summary>What it changes: a rule name, or "spells/&lt;id&gt;" for data patches.</summary>
    public string Target { get; set; } = "";
    public string Summary { get; set; } = "";
    /// <summary>Where the correction comes from.</summary>
    public string Origin { get; set; } = "";
    /// <summary>"engine" (behaviour in code) or "data" (the loader rewrites fields of a record).</summary>
    public string AppliesTo { get; set; } = "engine";
    /// <summary>Data patches: field → new value.</summary>
    public Dictionary<string, string>? Set { get; set; }
    /// <summary>"applied" or "proposed".</summary>
    public string Status { get; set; } = "applied";
    public string AppliedIn { get; set; } = "";
}

/// <summary>rules_patches.json: versioned errata list.</summary>
public sealed class RulesPatchFile
{
    public string Id { get; set; } = "";
    public int Version { get; set; }
    public string Base { get; set; } = "";
    public string Note { get; set; } = "";
    public List<RulesPatch> Patches { get; set; } = new();
}
