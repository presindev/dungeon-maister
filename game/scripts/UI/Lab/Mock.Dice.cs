using System.Collections.Generic;
using DmGame.UI.Models;

namespace DmGame.UI.Lab;

public static partial class Mock
{
    /// <summary>High-risk social check with Advantage: the stakes card that asks before rolling.</summary>
    public static readonly CheckVm CheckGrag = new(
        "chk.grag", "Maren Holt", "pc.maren", "Persuasion check", "cha", "Talk Grag out of question four",
        "If it goes badly, your name goes in the book beside Dradra's, in ink, and the whole moorings will know by breakfast.",
        Target: 15, ShowTarget: true, Mode: RollMode.Advantage, ModeReason: "Dradra swears, loudly, that you were here all night.", Risk: CheckRisk.High,
        Modifiers: new List<ModifierVm> { new("Charisma", 1), new("Proficiency", 2) });

    public static readonly RollVm RollGragSuccess = new("chk.grag", 14, 6, RollMode.Advantage,
        new List<ModifierVm> { new("Charisma", 1), new("Proficiency", 2) }, 17, 15, RollOutcome.Success,
        Consequence: "Grag touches the page, blinks, and moves his pencil to question five.");

    /// <summary>Lorem crossing black ice in Ruvwick.</summary>
    public static readonly CheckVm CheckIce = new(
        "chk.ice", "Lorem Nerholt", "npc:reedcutter", "Acrobatics check", "dex", "Skate the hauling lane with the bale on your back",
        "The ice in Ruvwick is black here. Go through it and the bale, the lantern and very possibly Lorem stay under until spring.",
        Target: 13, ShowTarget: true, Mode: RollMode.Advantage, ModeReason: "He has skated this lane every night for a month.", Risk: CheckRisk.High,
        Modifiers: new List<ModifierVm> { new("Dexterity", 3), new("Expertise", 4) });

    public static readonly RollVm RollIceCrit = new("chk.ice", 20, 7, RollMode.Advantage,
        new List<ModifierVm> { new("Dexterity", 3), new("Expertise", 4) }, 27, 13, RollOutcome.CriticalSuccess,
        Consequence: "One wolf. Elderly. He never sees which way you went.");

    /// <summary>Lying to Barta: the DC stays hidden, and she is hard to lie to.</summary>
    public static readonly CheckVm CheckBarta = new(
        "chk.barta", "Maren Holt", "pc.maren", "Deception check", "cha", "Tell Barta you have already eaten",
        "She has never once been wrong about an empty stomach. Fail, and you are sat down, fed twice, and watched until the plate is clean.",
        Target: 17, ShowTarget: false, Mode: RollMode.Disadvantage, ModeReason: "Your stomach growls as you say it.", Risk: CheckRisk.Moderate,
        Modifiers: new List<ModifierVm> { new("Charisma", 1) });

    public static readonly RollVm RollBartaFail = new("chk.barta", 6, 15, RollMode.Disadvantage,
        new List<ModifierVm> { new("Charisma", 1) }, 7, 17, RollOutcome.Failure, ShowTarget: false,
        Consequence: "\u201cSit, dumpling.\u201d A second plate arrives before the first is down.");

    /// <summary>Dradra and the frozen ramp winch: a natural 1.</summary>
    public static readonly CheckVm CheckWinch = new(
        "chk.winch", "Dradra Gorruld", "npc:drover", "Athletics check", "str", "Crowbar the ramp winch free of the ice",
        "The winch is the only way to lower the ramps. Break the pawl and the caravan is going nowhere, by your hand.",
        Target: 14, ShowTarget: true, Risk: CheckRisk.High,
        Modifiers: new List<ModifierVm> { new("Strength", 3), new("Proficiency", 2), new("Frozen solid", -2) });

    public static readonly RollVm RollWinchFumble = new("chk.winch", 1, null, RollMode.Normal,
        new List<ModifierVm> { new("Strength", 3), new("Proficiency", 2), new("Frozen solid", -2) }, 4, 14, RollOutcome.CriticalFailure,
        Consequence: "The crowbar rings, the pawl snaps, and every head on the moorings turns.");

    public static readonly RollVm RollAttackHit = new("atk.1", 13, null, RollMode.Normal,
        new List<ModifierVm> { new("Strength", 3), new("Proficiency", 2) }, 18, 13, RollOutcome.Success, TargetLabel: "AC", Title: "Maren · Longsword vs Reed Wolf");

    public static readonly RollVm RollPerception = new("chk.p", 9, 17, RollMode.Disadvantage,
        new List<ModifierVm> { new("Wisdom", 1) }, 10, 12, RollOutcome.Failure, ShowTarget: false, Title: "Lorem · Perception");
}
