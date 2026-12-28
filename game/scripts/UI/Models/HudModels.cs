using System.Collections.Generic;

namespace DmGame.UI.Models;

/// <summary>What a line in the narration column is; decides its typography.</summary>
public enum NarrationKind
{
    /// <summary>The DM's narration (prose).</summary>
    Narration,
    /// <summary>An NPC speaking in character.</summary>
    NpcSpeech,
    /// <summary>A companion's short interjection.</summary>
    Companion,
    /// <summary>What the player typed, as speech or a declared action. Never world truth by itself.</summary>
    Player,
    /// <summary>A compact roll result line ("Persuasion 19 vs DC 15 · Success").</summary>
    Roll,
    /// <summary>A compact system line (item received, time passes, rule note).</summary>
    System,
}

/// <summary>One line of the narration column. Text is plain (it may come from a model): the widget escapes it.</summary>
/// <param name="Id">Stable id (event id) so a line can be updated or referenced.</param>
/// <param name="SpeakerId">Stable speaker id; selects the voice colour.</param>
/// <param name="PortraitKey">Resolved through <c>UiServices.Portrait</c>; empty shows the initial.</param>
/// <param name="Tag">Small trailing note: addressee for player lines ("to Grag"), source for system lines.</param>
/// <param name="Outcome">For rolls: "success", "failure", "crit_success", "crit_failure" or empty.</param>
/// <param name="Icon">Icon id for roll/system lines (defaults: d20 / info).</param>
public sealed record NarrationLineVm(
    string Id, NarrationKind Kind, string Text,
    string SpeakerId = "", string SpeakerName = "", string PortraitKey = "",
    string Tag = "", string Outcome = "", string Icon = "");

/// <summary>What the Dungeon Master is doing right now, for the ambient indicator.</summary>
public enum DmActivity { Idle, Thinking, Speaking }

/// <summary>Which model is behind the DM, for the status badge.</summary>
public enum DmBackend
{
    /// <summary>The full model is answering.</summary>
    Available,
    /// <summary>The full model is unavailable or paused; a local stand-in answers.</summary>
    Resting,
    /// <summary>Running on the local model by choice.</summary>
    Local,
}

/// <summary>Someone the player can address from the composer.</summary>
/// <param name="Kind">"dm", "npc" or "party".</param>
public sealed record AddresseeVm(string Id, string Name, string Kind, string PortraitKey = "");

/// <summary>Who is speaking through the composer (the controlled character).</summary>
public sealed record SpeakerVm(string Id, string Name, string PortraitKey = "");

/// <summary>Everything the composer needs besides its own draft.</summary>
/// <param name="Addressees">The DM first, then present NPCs and party members.</param>
/// <param name="Hints">Open-ended example lines rotated as placeholder text; empty uses the localised defaults. Never choices.</param>
public sealed record ComposerVm(SpeakerVm Speaker, IReadOnlyList<AddresseeVm> Addressees, string AddresseeId = "dm", IReadOnlyList<string>? Hints = null);
