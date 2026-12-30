using System.Collections.Generic;

namespace DmGame.UI.Models;

// View models for the shell screens (title, shelf, new campaign, forging, pause, settings, saves, death, ending).
// Plain data only. Portraits are keys resolved through UiServices.Portrait.

/// <summary>Dungeon Master model status. <paramref name="State"/>: "available" | "resting" | "local".</summary>
public sealed record ModelStatusVm(string State, string Detail = "");

public sealed record ContinueVm(string CampaignId, string Title, string Location, string When);

public sealed record TitleVm(string Version, ModelStatusVm Model, ContinueVm? Continue, bool HasSaves);

public sealed record PartyFaceVm(string Name, string PortraitKey, bool Dead = false);

/// <param name="Theme">Tint id: frost, ember, moss, violet, blood, sand.</param>
public sealed record CampaignCardVm(string Id, string Title, string Location, int Day, string Playtime, string LastDecision, int Level,
    string Theme, IReadOnlyList<PartyFaceVm> Party, string LastPlayed, bool Finished = false, string ThemeIcon = "story");

public sealed record ShelfVm(IReadOnlyList<CampaignCardVm> Campaigns, string SelectedId = "");

/// <summary>A pickable option (species, class, background, tone…).</summary>
public sealed record OptionVm(string Id, string Name, string Pitch = "", string Icon = "dot", string Detail = "", IReadOnlyList<OptionVm>? Variants = null);

/// <summary>Default ability scores of a class, in STR DEX CON INT WIS CHA order, plus headline numbers.</summary>
public sealed record AbilitySummaryVm(IReadOnlyList<int> Scores, int HitDie, string Saves, string Primary, string Background = "");

public sealed record NewCampaignVm(
    IReadOnlyList<OptionVm> Tones, IReadOnlyList<OptionVm> Lengths, IReadOnlyList<OptionVm> Challenges,
    IReadOnlyList<OptionVm> Species, IReadOnlyList<OptionVm> Classes, IReadOnlyList<OptionVm> Backgrounds,
    IReadOnlyDictionary<string, AbilitySummaryVm> AbilitiesByClass,
    IReadOnlyList<string> PremiseExamples, IReadOnlyList<string> ProtagonistExamples, IReadOnlyList<string> NameSuggestions,
    NewCampaignRequestVm Defaults);

/// <summary>What the player asked for. <paramref name="ProtagonistMode"/>: "describe" | "guided".</summary>
public sealed record NewCampaignRequestVm(
    string Premise, bool SurpriseMe, string Language, IReadOnlyList<string> Tones, string Length, string Challenge,
    string ProtagonistMode, string Description, string Species, string Class, string Background, string Name, string Lineage = "");

/// <summary>Guided protagonist pick, sent with PortraitPreviewRequested so the host can render a portrait.</summary>
public sealed record ProtagonistSpecVm(string Species, string Class, string Background, string Name, string Lineage = "");

public sealed record ForgeStageVm(string Id, string Label);

/// <summary>
/// One oracle element. <paramref name="Kind"/>: tone, theme, opening, conflict, location, hook, spark, twist,
/// antagonist, secret. Sealed cards are dealt face-down; their <paramref name="Text"/> is never shown (send "").
/// <paramref name="Silhouette"/> (locations): camp, village, interior, swamp, ruin, forest, cave, tower.
/// <paramref name="Roll"/>: the die that drew it, e.g. "d20 · 14".
/// </summary>
public sealed record ForgeCardVm(string Id, string Kind, string Label, string Text, bool Sealed = false, string Icon = "", string Silhouette = "", string Roll = "");

public sealed record ForgeVm(string Premise, IReadOnlyList<ForgeStageVm> Stages, string CurrentStage, IReadOnlyList<ForgeCardVm> Cards,
    IReadOnlyList<string> Lines, int ElapsedSeconds, int ExpectedCards = 12);

public sealed record PauseVm(string Title, string Location, string When, bool CanSave, string LastSaved);

public sealed record SettingsVm
{
    // Graphics
    public string Quality { get; init; } = "high";           // low | medium | high | ultra
    public int ResolutionScale { get; init; } = 100;          // percent
    public bool VSync { get; init; } = true;
    public bool Fullscreen { get; init; }
    // Audio (0–100)
    public int VolumeMaster { get; init; } = 80;
    public int VolumeMusic { get; init; } = 60;
    public int VolumeEffects { get; init; } = 80;
    public int VolumeAmbience { get; init; } = 70;
    // Language
    public string Language { get; init; } = "en";
    // Gameplay
    public bool AutoRollLowRisk { get; init; } = true;
    public bool ShowDcs { get; init; } = true;
    public string DiceSkin { get; init; } = "bone";            // bone | brass | gem
    public bool ReducedMotion { get; init; }
    public string TextSize { get; init; } = "normal";          // small | normal | large
    public string NarrationSpeed { get; init; } = "normal";    // slow | normal | fast | instant
    // Combat automation
    public bool AutoReactions { get; init; }
    public bool AutoEndTurn { get; init; } = true;
    public bool ConfirmRiskyMoves { get; init; } = true;
    public string EnemyTurnSpeed { get; init; } = "normal";    // slow | normal | fast
    // Dungeon Master
    public ModelStatusVm Model { get; init; } = new("local");
    public string ModelName { get; init; } = "";
    public string LocalModelName { get; init; } = "";
    public string Section { get; init; } = "gameplay";         // which section opens first
}

/// <summary>
/// A checkpoint in the save timeline. <paramref name="Lane"/> is the branch column (0 = first timeline).
/// <paramref name="Kind"/>: auto | manual | scene | combat | death | ending.
/// </summary>
public sealed record SaveNodeVm(string Id, string? ParentId, int Lane, string BranchName, int Day, string TimeOfDay, string Location,
    string Decision, string Kind, string RealTime, string Playtime);

public sealed record SaveTimelineVm(string CampaignTitle, IReadOnlyList<SaveNodeVm> Nodes, string HeadId, string SelectedId = "");

public sealed record SuccessorVm(string Id, string Name, string PortraitKey, string Role, bool Eligible = true, string Reason = "");

public sealed record DeathVm(string Name, string PortraitKey, string Epitaph, string Cause, string Where, IReadOnlyList<SuccessorVm> Companions);

/// <param name="Status">alive | dead | gone | changed.</param>
public sealed record FateVm(string Name, string PortraitKey, string Line, string Status = "alive");

public sealed record EndingClockVm(string Label, int Segments, int Filled, string Outcome);

public sealed record StatVm(string Label, string Value, string Icon = "");

/// <param name="Tone">triumph | bittersweet | tragic | open.</param>
public sealed record EndingVm(string AdventureTitle, string OutcomeTitle, string Tone, IReadOnlyList<string> Epilogue, IReadOnlyList<FateVm> Fates,
    IReadOnlyList<EndingClockVm> Clocks, IReadOnlyList<string> LooseThreads, IReadOnlyList<StatVm> Stats, bool CanContinueWorld = true);
