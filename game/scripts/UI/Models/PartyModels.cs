using System.Collections.Generic;

namespace DmGame.UI.Models;

// View models for the party bar, character sheet, inventory and level-up screen. Plain data only: an adapter
// fills these from GameSession / Dm.Core.Rules (Creature, Stats, Rulepack); widgets never see engine types.
// Ids are the engine's ids (creature id, spell id, item id, skill id…); icons are ids of DmGame.UI.Icons.
// Fields named RulesText, Description or MasteryText are BBCode from rules data (the adapter may colour damage
// with UiKit.Col); every other string is shown as plain text. Citation is display text ("SRD 5.2.1 p. 47").

/// <summary>A condition or active effect on a character. <paramref name="Id"/> doubles as the icon id (SRD condition names).</summary>
public sealed record SheetConditionVm(string Id, string Name, string Description = "", string Duration = "", string Citation = "");

// ── Party bar ──────────────────────────────────────────────────────────────────────────────────────────────

/// <summary>Life state of a party member as the bar shows it.</summary>
public enum MemberState { Ok, Downed, Stable, Dead }

/// <param name="ClassLine">Tiny line under the name, e.g. "Fighter 3".</param>
/// <param name="ConcentratingOn">Spell name while concentrating, else null.</param>
/// <param name="CanLevelUp">Shows the pulsing level-up badge.</param>
public sealed record PartyMemberVm(
    string Id, string Name, string PortraitKey, string ClassLine,
    int Hp, int MaxHp, int TempHp = 0,
    IReadOnlyList<SheetConditionVm>? Conditions = null,
    string? ConcentratingOn = null, bool Inspiration = false, bool CanLevelUp = false,
    bool Selected = false, bool ActiveTurn = false,
    MemberState State = MemberState.Ok, int DeathSuccesses = 0, int DeathFailures = 0);

public sealed record PartyBarVm(IReadOnlyList<PartyMemberVm> Members);

// ── Character sheet ────────────────────────────────────────────────────────────────────────────────────────

/// <param name="Id">"str", "dex", "con", "int", "wis", "cha".</param>
public sealed record AbilityVm(string Id, int Score, int Modifier, bool SaveProficient, int SaveBonus);

/// <param name="Proficiency">0 none, 1 proficient, 2 expertise.</param>
public sealed record SkillVm(string Id, string Name, string Ability, int Bonus, int Proficiency);

/// <param name="Cost">"action", "bonus" or "reaction" (icon ids).</param>
/// <param name="Properties">Short property words: "Versatile (1d10)", "Thrown 20/60".</param>
public sealed record AttackVm(
    string Id, string Name, string Icon, int ToHit, string Damage, string DamageType, string Range,
    IReadOnlyList<string> Properties, string Mastery = "", string MasteryText = "", string Cost = "action",
    string RulesText = "", string Citation = "");

/// <param name="Source">Where it comes from: "Fighter 2", "Human", "Soldier".</param>
/// <param name="UsesMax">0 = not limited.</param>
/// <param name="Recharge">"Short Rest", "Long Rest" or "".</param>
public sealed record FeatureVm(
    string Id, string Name, string Source, string Description,
    int UsesMax = 0, int UsesLeft = 0, string Recharge = "", string Citation = "", string Icon = "feature",
    IReadOnlyList<PowerVm>? Powers = null);

/// <summary>What using a spell or feature now, outside a fight, comes to.</summary>
/// <param name="Mode">"each" (one of the targets), "all", "self", or "tell" (say to the DM what it is for).</param>
/// <param name="Problem">Why it cannot be used now, or "".</param>
public sealed record PowerVm(string Id, string Name, bool IsSpell, string Mode, IReadOnlyList<PowerTargetVm> Targets, string Problem = "", bool Ritual = false);

public sealed record PowerTargetVm(string Id, string Name, string Problem = "");

/// <param name="School">SRD school id (also the icon id): "evocation"…</param>
/// <param name="Level">0 = cantrip.</param>
public sealed record SpellVm(
    string Id, string Name, int Level, string School, string CastingTime, string Range, string Components, string Duration,
    string RulesText, string Citation = "", bool Concentration = false, bool Ritual = false, bool AlwaysPrepared = false,
    PowerVm? Power = null);

public sealed record SpellSlotsVm(int Level, int Max, int Left);

/// <param name="Ability">"wis"… the spellcasting ability id.</param>
public sealed record SpellcastingVm(
    string Ability, int SaveDc, int AttackBonus, int PreparedCount, int PreparedMax,
    IReadOnlyList<SpellSlotsVm> Slots, IReadOnlyList<SpellVm> Spells);

public sealed record ResourceVm(string Id, string Name, int Current, int Max, string Recharge = "", string Icon = "feature", string Description = "");

/// <param name="Label">"Armor", "Weapons", "Tools", "Languages", "Senses".</param>
public sealed record ProficiencyLineVm(string Label, string Text);

public sealed record CharacterSheetVm(
    string Id, string Name, string PortraitKey,
    string Species, string Class, string Subclass, int Level, string Background,
    int Xp, int XpLevelStart, int XpNextLevel,
    int Hp, int MaxHp, int TempHp,
    int Ac, string AcSource, int Speed, int Initiative, int ProficiencyBonus, int PassivePerception,
    string HitDie, int HitDiceLeft, int HitDiceMax,
    IReadOnlyList<AbilityVm> Abilities, IReadOnlyList<SkillVm> Skills,
    IReadOnlyList<AttackVm> Attacks, IReadOnlyList<FeatureVm> Features,
    IReadOnlyList<ResourceVm> Resources, IReadOnlyList<SheetConditionVm> Conditions,
    IReadOnlyList<ProficiencyLineVm> Proficiencies,
    SpellcastingVm? Spellcasting = null,
    bool Inspiration = false, int Exhaustion = 0, string? ConcentratingOn = null, bool CanLevelUp = false);

// ── Inventory ──────────────────────────────────────────────────────────────────────────────────────────────

/// <param name="Category">"weapon", "armor", "potion", "scroll", "gear", "treasure", "quest_item" (icon ids of the filter tabs).</param>
/// <param name="Icon">Glyph id from the icon set; "" uses the category icon.</param>
/// <param name="Rarity">"common", "uncommon", "rare", "very_rare", "legendary", "quest".</param>
/// <param name="EquippedSlot">Slot id when equipped, else "".</param>
/// <param name="FitsSlots">Slot ids this item can go in (empty = not equippable).</param>
public sealed record ItemVm(
    string Id, string Name, string Category, string Icon, string Rarity, int Quantity,
    string TypeLine, string RulesText, IReadOnlyList<string> Properties,
    float WeightLb, string Value, string Citation = "",
    string EquippedSlot = "", IReadOnlyList<string>? FitsSlots = null,
    bool Usable = false, bool RequiresAttunement = false, bool Attuned = false, bool IsNew = false);

/// <param name="Slot">"head", "amulet", "cloak", "armor", "hands", "ring1", "ring2", "feet", "main_hand", "off_hand", "ammo".</param>
public sealed record EquipSlotVm(string Slot, string? ItemId);

public sealed record CoinsVm(int Pp, int Gp, int Ep, int Sp, int Cp);

public sealed record InventoryVm(
    string OwnerId, string OwnerName, string PortraitKey, string OwnerLine,
    IReadOnlyList<ItemVm> Items, IReadOnlyList<EquipSlotVm> Slots, CoinsVm Coins,
    float WeightLb, float CapacityLb, int AttunedCount, int AttunementMax = 3, int Ac = 0);

// ── Level up ───────────────────────────────────────────────────────────────────────────────────────────────

public sealed record LevelUpOptionVm(string Id, string Title, string Subtitle, string Icon, string RulesText, string Citation = "");

/// <summary>One decision the engine's <c>LevelUpChoices</c> needs.</summary>
/// <param name="Kind">"subclass", "asi", "feat", "cantrips", "spells", "mastery", "feature".</param>
/// <param name="PickCount">How many options to pick. For "asi" it is the points to spend (2) and an option may be picked twice.</param>
/// <param name="ExclusiveWith">Id of a group this one replaces (Ability Score Improvement or a feat): picking here clears the other.</param>
public sealed record LevelUpGroupVm(string Id, string Kind, string Title, string Prompt, IReadOnlyList<LevelUpOptionVm> Options, int PickCount = 1, string ExclusiveWith = "", bool AllowRepeat = false);

/// <param name="HpDetail">How the hit points came about: "d10 → 7, +2 Constitution".</param>
/// <param name="Changes">Short stat lines: ("Hit Dice", "4d10"), ("Second Wind", "3 uses").</param>
public sealed record LevelUpVm(
    string CharacterId, string Name, string PortraitKey, string Class, int FromLevel, int ToLevel,
    int HpGained, string HpDetail, int NewMaxHp,
    IReadOnlyList<KeyValuePair<string, string>> Changes,
    IReadOnlyList<FeatureVm> NewFeatures, IReadOnlyList<LevelUpGroupVm> Groups);

/// <summary>The player's picks: group id → chosen option ids (an id appears twice for +2 to one ability).</summary>
public sealed record LevelUpChoiceVm(string CharacterId, IReadOnlyDictionary<string, IReadOnlyList<string>> Picks);
