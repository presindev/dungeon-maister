using System.Text.Json.Serialization;
using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

public enum CreatureKind { Pc, Companion, Npc, Monster }

/// <summary>SRD 5.2.1 attitudes (Rules Glossary): affect Influence checks and default combat sides.</summary>
public enum Attitude { Indifferent, Friendly, Hostile }

/// <summary>A pool of uses: spell slots ("spell_slot_1"…), hit dice ("hit_dice"), class resources ("second_wind"…).</summary>
public sealed class ResourcePool
{
    public int Current { get; set; }
    public int Max { get; set; }
    /// <summary>"short_rest", "long_rest", "recharge" (monster Recharge X–6), "day" or "none".</summary>
    public string Recharge { get; set; } = "long_rest";
    /// <summary>Uses regained on a short rest when Recharge is long_rest.</summary>
    public int ShortRestRegain { get; set; }
    /// <summary>For "recharge" pools: minimum d6 roll that refills it.</summary>
    public int RechargeMin { get; set; }
}

public sealed class ItemStack
{
    public string ItemId { get; set; } = "";
    public int Qty { get; set; } = 1;
}

public sealed class EquippedItems
{
    public string? MainHand { get; set; }
    public string? OffHand { get; set; }
    public string? Armor { get; set; }
    public string? Shield { get; set; }
}

public sealed class DeathSaves
{
    public int Successes { get; set; }
    public int Failures { get; set; }
}

public sealed class ConcentrationState
{
    /// <summary>Spell or feature id being concentrated on.</summary>
    public string Key { get; set; } = "";
    /// <summary>Group id shared by every active effect this concentration sustains.</summary>
    public string GroupId { get; set; } = "";
}

/// <summary>A persistent controllable effect (Spiritual Weapon) owned by a creature.</summary>
public sealed class SummonState
{
    public SummonSpec Spec { get; set; } = new();
    public GridPos Pos { get; set; }
    public int SlotLevel { get; set; }
    public int BaseLevel { get; set; }
}

/// <summary>
/// Something lasting on a creature: a condition, a set of modifiers, a light, or a summon. Durations are counted
/// in rounds and tick deterministically at the start or end of the anchor creature's turn (10 rounds = 1 minute
/// out of combat).
/// </summary>
public sealed class ActiveEffect
{
    public string Id { get; set; } = "";
    /// <summary>What created it: spell id, feature id, item id, "dodge", "help", "hidden", "dm"…</summary>
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public string? SourceId { get; set; }
    public string? Condition { get; set; }
    public List<Modifier> Modifiers { get; set; } = new();
    public int Bright { get; set; }
    public int Dim { get; set; }
    public SummonState? Summon { get; set; }
    /// <summary>Rounds left; null = until removed.</summary>
    public int? RoundsLeft { get; set; }
    /// <summary>Whose turn ticks the duration (null = the bearer).</summary>
    public string? AnchorId { get; set; }
    public TurnPhase AnchorPhase { get; set; } = TurnPhase.Start;
    /// <summary>Concentration group; the effect ends when that concentration ends.</summary>
    public string? ConcentrationGroup { get; set; }
    public SaveEndsSpec? SaveEnds { get; set; }
    public Ability SaveAbility { get; set; }
    public int SaveDc { get; set; }
    public bool EndsOnDamage { get; set; }
    /// <summary>Grapple escape DC (Athletics or Acrobatics check).</summary>
    public int? EscapeDc { get; set; }
    /// <summary>Held by something other than a grappler (vines): the escape check is Athletics, and the caster's distance does not matter.</summary>
    public bool Rooted { get; set; }
    /// <summary>Damage dice and type the bearer takes at the start of each of its turns (Searing Smite, Ensnaring Strike).</summary>
    public string? TurnDamage { get; set; }
    public string? TurnDamageType { get; set; }
    /// <summary>Temporary Hit Points the bearer gains at the start of each of its turns (Heroism).</summary>
    public int TurnTempHp { get; set; }
    /// <summary>The marked creature has fallen: the spell can be moved to a new one without a slot (Hunter's Mark).</summary>
    public bool Movable { get; set; }
    /// <summary>Stealth total while hidden: the DC to find the creature.</summary>
    public int? StealthTotal { get; set; }
    /// <summary>Ends at the end of the current turn regardless of whose it is (Steady Aim).</summary>
    public bool UntilEndOfTurn { get; set; }
}

/// <summary>AI hints a DM or scenario can set on a creature.</summary>
public sealed class Tactics
{
    /// <summary>"aggressive", "defensive", "protect:&lt;creature id&gt;", "capture", "flee_when_bloodied" or "" (default).</summary>
    public string Mode { get; set; } = "";
    /// <summary>Flee when HP falls to this percentage of maximum or lower (0 = never).</summary>
    public int FleeBelowHpPct { get; set; }
}

/// <summary>
/// ONE serialisable model for player characters, companions, NPCs and monsters. Plain data: all derived numbers
/// (AC, modifiers, save DCs) are computed by <see cref="Stats"/> from this plus the <see cref="Rulepack"/>.
/// </summary>
public sealed class Creature
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public CreatureKind Kind { get; set; } = CreatureKind.Monster;
    /// <summary>True when a human chooses this creature's commands (reaction prompts are offered instead of auto-resolved).</summary>
    public bool PlayerControlled { get; set; }
    /// <summary>Monster template id it was spawned from, if any.</summary>
    public string? TemplateId { get; set; }
    public string? SpeciesId { get; set; }
    public string? LineageId { get; set; }
    public string? ClassId { get; set; }
    public string? SubclassId { get; set; }
    public string? BackgroundId { get; set; }
    public int Level { get; set; } = 1;
    public int Xp { get; set; }
    /// <summary>Challenge rating string for monsters ("1/4").</summary>
    public string? Cr { get; set; }
    /// <summary>XP awarded for defeating it.</summary>
    public int XpValue { get; set; }
    public Size Size { get; set; } = Size.Medium;
    public string CreatureType { get; set; } = "humanoid";
    public List<string> Tags { get; set; } = new();

    public AbilityScores Abilities { get; set; } = new();
    public int ProficiencyBonus { get; set; } = 2;
    public List<Ability> SaveProficiencies { get; set; } = new();
    public List<string> SkillProficiencies { get; set; } = new();
    public List<string> Expertise { get; set; } = new();
    public List<string> ToolProficiencies { get; set; } = new();
    public List<string> WeaponTraining { get; set; } = new();
    public List<string> ArmorTraining { get; set; } = new();
    /// <summary>Weapon ids whose mastery property the creature can use.</summary>
    public List<string> WeaponMasteries { get; set; } = new();
    public List<string> Languages { get; set; } = new();
    /// <summary>Printed total bonuses that override the computed ones (monster stat blocks).</summary>
    public Dictionary<string, int> SkillBonusOverrides { get; set; } = new();
    public Dictionary<string, int> SaveBonusOverrides { get; set; } = new();
    public int? InitiativeBonusOverride { get; set; }
    /// <summary>Fixed AC from a stat block; null = compute from equipment.</summary>
    public int? FixedAc { get; set; }
    public int? PassivePerceptionOverride { get; set; }

    public int Hp { get; set; }
    public int MaxHp { get; set; }
    public int TempHp { get; set; }
    /// <summary>Base walking speed in feet before modifiers.</summary>
    public int Speed { get; set; } = 30;
    public Dictionary<string, int> Speeds { get; set; } = new();
    /// <summary>Special senses in feet ("darkvision", "blindsight"…).</summary>
    public Dictionary<string, int> Senses { get; set; } = new();
    public List<string> Resistances { get; set; } = new();
    public List<string> Immunities { get; set; } = new();
    public List<string> Vulnerabilities { get; set; } = new();
    public List<string> ConditionImmunities { get; set; } = new();

    /// <summary>Conditions, timed modifiers, lights and summons currently on the creature.</summary>
    public List<ActiveEffect> Effects { get; set; } = new();
    /// <summary>Exhaustion level 0–6 (SRD 5.2.1: −2 per level to D20 Tests, −5 ft Speed per level, death at 6).</summary>
    public int Exhaustion { get; set; }
    public Dictionary<string, ResourcePool> Resources { get; set; } = new();
    public int HitDie { get; set; } = 8;

    public List<ItemStack> Inventory { get; set; } = new();
    public EquippedItems Equipped { get; set; } = new();
    /// <summary>Money in copper pieces (1 gp = 100 cp).</summary>
    public long CoinsCp { get; set; }

    /// <summary>Feature ids (class features, species traits, feats, monster traits).</summary>
    public List<string> Features { get; set; } = new();
    /// <summary>Choices made for features ("fighting_style": "defense", "magic_initiate.spell_list": "cleric").</summary>
    public Dictionary<string, string> FeatureChoices { get; set; } = new();
    public List<string> Cantrips { get; set; } = new();
    public List<string> PreparedSpells { get; set; } = new();
    /// <summary>Always-prepared spells (domain, species, feats); not counted against the prepared limit.</summary>
    public List<string> AlwaysPrepared { get; set; } = new();
    public List<string> Spellbook { get; set; } = new();
    public Ability? SpellcastingAbility { get; set; }
    /// <summary>Printed spell save DC / attack bonus for monsters (null = compute).</summary>
    public int? SpellSaveDcOverride { get; set; }
    public int? SpellAttackOverride { get; set; }
    /// <summary>Spells castable without a slot: spell id → resource pool id ("" = at will).</summary>
    public Dictionary<string, string> FreeSpells { get; set; } = new();

    public List<MonsterAction> Actions { get; set; } = new();
    public List<MonsterAction> BonusActions { get; set; } = new();
    public List<MonsterAction> Reactions { get; set; } = new();

    /// <summary>The beast whose body the creature wears (Wild Shape), with what it gave up for it; null in its own shape.</summary>
    public ShapedForm? Form { get; set; }

    public DeathSaves DeathSaves { get; set; } = new();
    /// <summary>At 0 HP but not making death saves.</summary>
    public bool Stable { get; set; }
    public bool Dead { get; set; }
    public long? DiedAtWorldMinutes { get; set; }
    public ConcentrationState? Concentration { get; set; }
    public bool HeroicInspiration { get; set; }
    public long LastLongRestEndMinutes { get; set; } = -100000;

    public GridPos Pos { get; set; }
    public string LocationId { get; set; } = "";
    public Attitude Attitude { get; set; } = Attitude.Indifferent;
    public string? FactionId { get; set; }
    public Tactics Tactics { get; set; } = new();
    /// <summary>Free dictionary for the renderer (model, palette, portrait…). Never read by mechanics.</summary>
    public Dictionary<string, string> Appearance { get; set; } = new();
    public int NextEffectSeq { get; set; }

    // ----- small conveniences (no rules knowledge beyond the data itself) -----

    [JsonIgnore] public bool IsAlive => !Dead;
    [JsonIgnore] public bool IsDown => Dead || Hp <= 0 || KnockedOut;
    /// <summary>Beaten senseless on purpose (1 HP, Unconscious): out of the fight, though not dying.</summary>
    [JsonIgnore] public bool KnockedOut => Effects.Any(e => e.Key == "knocked_out");
    /// <summary>Bloodied: at half hit points or fewer (SRD 5.2.1 p.16).</summary>
    [JsonIgnore] public bool Bloodied => !Dead && Hp <= MaxHp / 2;

    public bool HasFeature(string id) => Features.Contains(id);
    public int Mod(Ability a) => Abilities.Mod(a);

    public int ItemCount(string itemId) => Inventory.Where(s => s.ItemId == itemId).Sum(s => s.Qty);

    public void AddItem(string itemId, int qty = 1)
    {
        if (qty <= 0) return;
        var stack = Inventory.Find(s => s.ItemId == itemId);
        if (stack is null) Inventory.Add(new ItemStack { ItemId = itemId, Qty = qty });
        else stack.Qty += qty;
    }

    public bool RemoveItem(string itemId, int qty = 1)
    {
        var stack = Inventory.Find(s => s.ItemId == itemId);
        if (stack is null || stack.Qty < qty) return false;
        stack.Qty -= qty;
        if (stack.Qty == 0) Inventory.Remove(stack);
        return true;
    }

    public int ResourceLeft(string id) => Resources.TryGetValue(id, out var r) ? r.Current : 0;

    public bool SpendResource(string id, int amount = 1)
    {
        if (!Resources.TryGetValue(id, out var r) || r.Current < amount) return false;
        r.Current -= amount;
        return true;
    }

    public static string SlotKey(int level) => $"spell_slot_{level}";
    public int SlotsLeft(int level) => ResourceLeft(SlotKey(level));

    public string NewEffectId() => $"{Id}#{++NextEffectSeq}";

    public bool IsType(string type) =>
        string.Equals(CreatureType, type, StringComparison.OrdinalIgnoreCase)
        || Tags.Contains(type, StringComparer.OrdinalIgnoreCase)
        || string.Equals(SpeciesId, type, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => $"{Name} ({Id})";
}
