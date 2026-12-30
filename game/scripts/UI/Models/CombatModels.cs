using System.Collections.Generic;

namespace DmGame.UI.Models;

// View models for the combat HUD. Plain data only. The adapter fills them from Dm.Core.Rules.Combat:
// Encounter (order, round, TurnState), CombatEngine.GetLegalActions (LegalAction), Encounter.Pending
// (PendingReaction) and the roll events in RulesContext.Events (attack.rolled, save.rolled, damage.applied…).

/// <summary>A condition or lasting effect on a combatant. <c>Id</c> is the SRD condition id and doubles as the icon id.</summary>
public sealed record CombatConditionVm(string Id, string Name, string Description = "", int RoundsLeft = 0);

/// <summary>One entry of the initiative order.</summary>
/// <param name="Side">"party", "hostile" or "neutral" (from Creature.Kind/Attitude).</param>
/// <param name="HpBand">Word shown instead of numbers when <paramref name="ShowExactHp"/> is false: "unhurt", "hurt", "bloodied", "near_death" (localised by the widget), or "" to hide.</param>
public sealed record CombatantVm(
    string Id, string Name, string PortraitKey, string Side, int Initiative,
    int Hp = 0, int MaxHp = 0, int TempHp = 0, string HpBand = "", bool ShowExactHp = false,
    bool Dead = false, bool Surprised = false, bool Concentrating = false, bool PlayerControlled = false,
    IReadOnlyList<CombatConditionVm>? Conditions = null);

/// <summary>Initiative order as the engine holds it (<c>Encounter.Order</c>, <c>Round</c>, <c>ActiveId</c>).</summary>
public sealed record InitiativeVm(int Round, string ActiveId, IReadOnlyList<CombatantVm> Order);

public enum ActionBarMode
{
    /// <summary>The player's character is acting: slots are live.</summary>
    PlayerTurn,
    /// <summary>Someone else is acting: the bar shrinks to a status plate.</summary>
    OtherTurn,
    /// <summary>A declaration is with the DM (model call in flight): slots are locked, status shown.</summary>
    WaitingForDm,
}

/// <summary>
/// One button of the action bar; mirrors a <c>LegalAction</c> plus presentation text.
/// </summary>
/// <param name="Id">Opaque id the adapter maps back to a LegalAction (e.g. "attack:longsword", "magic:guiding_bolt", "dash").</param>
/// <param name="Group">"attack", "spell", "feature", "common" or "item".</param>
/// <param name="Cost">"action", "bonus", "reaction", "free" or "attack" (one attack of an Attack action already begun).</param>
/// <param name="DisabledReason">Shown as the warning footer of the tooltip when <paramref name="Enabled"/> is false.</param>
/// <param name="Hotkey">1–9 or 0 for none.</param>
/// <param name="UsesLeft">Limited uses left (−1 = unlimited).</param>
/// <param name="Subtitle">Small-caps tooltip line: "Melee weapon · 5 ft", "Level 1 evocation · Action · 120 ft".</param>
/// <param name="Preview">BBCode preview: to-hit, damage dice, save DC (already formatted by the adapter).</param>
/// <param name="SpellLevel">0 = cantrip, 1+ = levelled spell, −1 = not a spell.</param>
/// <param name="Tint">Optional damage type or school id used to tint the icon ("fire", "radiant"…).</param>
public sealed record ActionSlotVm(
    string Id, string Label, string Icon, string Group, string Cost = "action",
    bool Enabled = true, string DisabledReason = "", int Hotkey = 0, int UsesLeft = -1, int UsesMax = -1,
    string Subtitle = "", string RulesText = "", string Preview = "", string Citation = "",
    int SpellLevel = -1, bool Concentration = false, bool Ritual = false, string Tint = "", int TargetCount = 0);

public sealed record CombatSpellSlotsVm(int Level, int Left, int Max);

/// <summary>The active character's turn state and legal actions (from <c>TurnState</c> + <c>GetLegalActions</c>).</summary>
/// <param name="StatusText">For OtherTurn / WaitingForDm: "Reed Wolf is acting…".</param>
/// <param name="SelectedActionId">The action currently in targeting mode, highlighted in the bar.</param>
public sealed record ActionBarVm(
    string ActorId, string ActorName, string PortraitKey, ActionBarMode Mode = ActionBarMode.PlayerTurn, string StatusText = "",
    bool ActionAvailable = true, bool BonusAvailable = true, bool ReactionAvailable = true,
    int MovementLeftFt = 30, int MovementMaxFt = 30, int AttacksLeft = 0,
    IReadOnlyList<ActionSlotVm>? Slots = null, IReadOnlyList<CombatSpellSlotsVm>? SpellSlots = null,
    bool CanEndTurn = true, string ConcentratingOn = "", string SelectedActionId = "", string SubLine = "");

/// <summary>Targeting mode banner.</summary>
public sealed record TargetPromptVm(string ActionId, string ActionName, string Icon = "attack", int ValidTargets = 0, int RangeFt = 0, int MaxTargets = 1, int Chosen = 0, bool NeedsPoint = false, string AreaText = "", string Picks = "");

/// <summary>Preview for the hovered target of the selected action.</summary>
/// <param name="Kind">"attack" (to-hit vs AC), "save" (target saves vs DC) or "auto" (no roll).</param>
/// <param name="Mode">"normal", "advantage" or "disadvantage".</param>
/// <param name="Reasons">Why the mode applies / other modifiers ("Target is prone", "Half cover +2 AC").</param>
/// <param name="Riders">On-hit extras ("Sap: Disadvantage on its next attack").</param>
public sealed record TargetPreviewVm(
    string TargetName, string Attitude, string Kind = "attack",
    int ToHitBonus = 0, int TargetAc = 10, int HitChancePct = 50, int CritChancePct = 5, string Mode = "normal",
    string SaveAbility = "", int SaveDc = 0,
    string DamageDice = "", string DamageType = "", float AverageDamage = 0, string HpBand = "",
    IReadOnlyList<string>? Reasons = null, IReadOnlyList<string>? Riders = null, string Warning = "", bool OutOfRange = false);

/// <summary>A reaction window (<c>Encounter.Pending</c>): the engine has already rolled the triggering attack.</summary>
/// <param name="ReactionId">"shield", "uncanny_dodge", "opportunity_attack"… sent back with the answer.</param>
/// <param name="TriggerText">Who did what: "The Grey Wolf lunges at you."</param>
/// <param name="RollText">BBCode roll line: "Bite: 17 to hit vs your AC 16 — hits".</param>
/// <param name="EffectText">What the reaction does here: "+5 AC until your next turn (AC 21): the bite would miss."</param>
/// <param name="CostText">"Your reaction · one level 1 slot (2 left)".</param>
public sealed record ReactionPromptVm(
    string ReactionId, string Title, string Icon, string DeciderName, string PortraitKey,
    string TriggerText, string RollText = "", string EffectText = "", string CostText = "", string Citation = "",
    string TriggerPortraitKey = "", IReadOnlyList<ReactionChoiceVm>? Others = null);

/// <summary>Another reaction to the same trigger.</summary>
public sealed record ReactionChoiceVm(string ReactionId, string Title, string Tip = "");

public enum FloatingTextKind { Damage, Heal, Miss, Crit, Save, Resisted, ConditionGained, ConditionLost, Xp, Note }

/// <summary>One floating combat text. <c>Text</c> overrides the default wording (number, "MISS"…).</summary>
/// <param name="DamageType">For Damage: SRD damage type (colour and icon). For conditions: the condition id (icon).</param>
public sealed record FloatingTextVm(FloatingTextKind Kind, int Amount = 0, string DamageType = "", bool Crit = false, string Text = "");

public sealed record LogModVm(string Label, int Value);
public sealed record LogDamageVm(string Dice, IReadOnlyList<int> Rolls, int Bonus, int Total, string Type, string Note = "");

/// <summary>A d20 test breakdown, straight from a roll event.</summary>
/// <param name="Other">The discarded die when rolled with Advantage/Disadvantage (0 = single die).</param>
/// <param name="Mode">"normal", "advantage" or "disadvantage".</param>
/// <param name="TargetLabel">"AC" or "DC".</param>
public sealed record LogRollVm(string Label, int Natural, int Other, string Mode, IReadOnlyList<LogModVm> Mods, int Total, string TargetLabel, int Target, bool Success, bool Crit = false, string Reason = "");

/// <summary>One line of the combat log.</summary>
/// <param name="Category">"attack", "save", "damage", "condition" or "other" (filter chips).</param>
/// <param name="Side">Side of the actor: "party", "hostile", "neutral".</param>
/// <param name="Summary">BBCode one-liner, names already resolved.</param>
/// <param name="Outcome">"hit", "miss", "crit", "saved", "failed", "" — drawn as a text tag, not just colour.</param>
/// <param name="RuleRef">Rule card id for the inspector ("" = none); <paramref name="RuleLabel"/> is its link text.</param>
public sealed record CombatLogEntryVm(
    string Id, int Round, string TurnOwner, string Category, string Side, string Summary, string Outcome = "",
    LogRollVm? Roll = null, IReadOnlyList<LogDamageVm>? Damage = null, string RuleRef = "", string RuleLabel = "", string Detail = "");

public sealed record CombatLogVm(IReadOnlyList<CombatLogEntryVm> Entries);

/// <summary>Full-width momentary banner: turn start, encounter start/end.</summary>
/// <param name="Tone">"turn", "start", "victory" or "defeat".</param>
public sealed record CombatBannerVm(string Title, string Subtitle = "", string Tone = "turn", string Icon = "");
