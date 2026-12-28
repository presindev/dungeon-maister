using System.Collections.Generic;

namespace DmGame.UI.Models;

/// <summary>How much is riding on a check. High-risk checks ask "Roll / Think again"; the others roll by themselves.</summary>
public enum CheckRisk { Low, Moderate, High }

public enum RollMode { Normal, Advantage, Disadvantage }

public enum RollOutcome { None, Success, Failure, CriticalSuccess, CriticalFailure }

/// <summary>One term of a d20 test besides the die: a labelled flat modifier, or bonus dice already rolled.</summary>
/// <param name="Label">"Persuasion", "Guidance", "Cover"…</param>
/// <param name="Value">Signed value applied to the total (for bonus dice: the rolled result).</param>
/// <param name="Dice">Bonus dice expression when this term was rolled ("1d4"); empty for flat modifiers.</param>
public sealed record ModifierVm(string Label, int Value, string Dice = "");

/// <summary>A check the DM is offering, before any die is rolled: the stakes card.</summary>
/// <param name="Id">Stable id of the pending check (echoed in <see cref="RollVm.CheckId"/>).</param>
/// <param name="ActorName">Who rolls.</param>
/// <param name="PortraitKey">Resolved with <c>UiServices.Portrait</c>.</param>
/// <param name="Title">What kind of test, already localised by the host: "Persuasion check", "Dexterity save", "Attack roll".</param>
/// <param name="IconId">Icon id for the test (an ability id such as "cha", or "attack").</param>
/// <param name="Approach">Short statement of the attempt: "Talk Grag out of question four".</param>
/// <param name="Stakes">The DM's stakes sentence, shown in italics.</param>
/// <param name="Target">DC or AC; null when there is none (contests).</param>
/// <param name="ShowTarget">False hides the number ("DC hidden"), per the show-DCs setting or the DM's choice.</param>
/// <param name="TargetLabel">"DC" or "AC".</param>
/// <param name="ModeReason">Why Advantage/Disadvantage applies ("Dradra vouches for you").</param>
/// <param name="Modifiers">Known modifiers before the roll (may be empty).</param>
public sealed record CheckVm(
    string Id, string ActorName, string PortraitKey, string Title, string IconId, string Approach, string Stakes,
    int? Target, bool ShowTarget = true, string TargetLabel = "DC",
    RollMode Mode = RollMode.Normal, string ModeReason = "", CheckRisk Risk = CheckRisk.Moderate,
    IReadOnlyList<ModifierVm>? Modifiers = null);

/// <summary>A resolved d20 test, as the engine's roll events report it. The UI only shows it; it never rolls.</summary>
/// <param name="Natural">The die that counts (1–20).</param>
/// <param name="Other">The discarded die when rolled with Advantage/Disadvantage, else null.</param>
/// <param name="Total">Natural + every modifier (engine-computed; shown as is).</param>
/// <param name="Target">DC or AC, null when none.</param>
/// <param name="ShowTarget">False keeps the number hidden even after the roll.</param>
/// <param name="Consequence">Optional one-line consequence shown under the verdict.</param>
/// <param name="Title">Short caption for the compact roll ("Maren · Attack roll"); the full overlay takes it from the CheckVm.</param>
/// <param name="Reasons">Why the roll had Advantage/Disadvantage or other notes (inspector text).</param>
public sealed record RollVm(
    string CheckId, int Natural, int? Other, RollMode Mode, IReadOnlyList<ModifierVm> Modifiers, int Total,
    int? Target, RollOutcome Outcome, bool ShowTarget = true, string TargetLabel = "DC",
    string Consequence = "", string Title = "", IReadOnlyList<string>? Reasons = null);
