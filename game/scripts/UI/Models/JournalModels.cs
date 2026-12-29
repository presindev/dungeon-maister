using System.Collections.Generic;

namespace DmGame.UI.Models;

public enum JournalTab { Story, Threads, Clues, People, Places, Clocks, Promises, Rulings, Rules }

/// <summary>Everything the journal shows. Only player-known information belongs here; the host projects it.</summary>
public sealed record JournalVm(
    string CampaignTitle, string DateLine, StoryVm Story,
    IReadOnlyList<ThreadVm> Threads, IReadOnlyList<PersonVm> People, IReadOnlyList<PlaceVm> Places,
    IReadOnlyList<ClockVm> Clocks, IReadOnlyList<PromiseVm> Promises, IReadOnlyList<RulingVm> Rulings, RulesInspectorVm Rules, IReadOnlyList<ClueVm>? Clues = null);

public sealed record StoryVm(string Recap, IReadOnlyList<SceneSummaryVm> Scenes);
/// <param name="When">"Day 1 · dawn".</param>
public sealed record SceneSummaryVm(string Id, string When, string Place, string Title, string Summary, IReadOnlyList<string> Highlights);

/// <param name="Status">"open", "question" (seen and not yet explained), "resolved" or "failed".</param>
/// <param name="Notes">What has happened in it so far, oldest first; the source is when.</param>
public sealed record ThreadVm(string Id, string Title, string Summary, string Status, string GivenBy, string GiverPortraitKey, string Where, bool Pinned, IReadOnlyList<ObjectiveVm> Objectives, string Outcome = "", IReadOnlyList<FactVm>? Notes = null);
/// <param name="State">"open", "done" or "failed".</param>
public sealed record ObjectiveVm(string Text, string State, bool Optional = false);

/// <param name="Attitude">"friendly", "indifferent", "hostile" or "party" (colour); <paramref name="AttitudeWord"/> is the shown word ("warm", "wary").</param>
/// <param name="Met">False for people only heard of: shown as a silhouette.</param>
public sealed record PersonVm(string Id, string Name, string Role, string PortraitKey, bool Met, string Attitude, string AttitudeWord, string Faction, string OneLine, IReadOnlyList<FactVm> Facts, string VoiceLine = "", string LastSeen = "");
public sealed record FactVm(string Text, string Source);

/// <summary>Something the party found or was told that points somewhere. Never says what it points to: joining clues is the player's part.</summary>
/// <param name="Explained">The secret behind it has come out.</param>
public sealed record ClueVm(string Id, string Text, string When, string Where, bool Explained);

public sealed record PlaceVm(string Id, string Name, string Kind, string Summary, bool Visited, bool Current, IReadOnlyList<PlaceLinkVm> Connections, IReadOnlyList<string> Notes);
public sealed record PlaceLinkVm(string PlaceId, string Name, string Via);

/// <param name="Danger">True for threats (ember), false for the party's own progress clocks (verdigris).</param>
public sealed record ClockVm(string Id, string Label, string Owner, int Segments, int Filled, string LastPortent, bool Danger = true, string KnownConsequence = "", IReadOnlyList<string>? History = null);

/// <param name="Status">"made", "kept" or "broken".</param>
public sealed record PromiseVm(string Id, string Text, string To, string ToPortraitKey, string Status, string MadeWhen, string Due, string Consequence);

/// <param name="Kind">"house" (a DM ruling beyond the book) or "srd" (a rule applied as written).</param>
/// <param name="Dc">0 = no DC involved.</param>
public sealed record RulingVm(string Id, string Title, string Ruling, string When, string Kind, string Check, int Dc, string Outcome, string AppliesWhen, string RuleRef = "");

/// <summary>Rules inspector: the host fills <see cref="Results"/> for the current <see cref="Query"/> (the panel also filters locally by title).</summary>
public sealed record RulesInspectorVm(string Query, IReadOnlyList<RuleCardVm> Results, string SelectedRef = "");
/// <param name="Text">Card body; BBCode allowed ([b], [i]).</param>
/// <param name="Citation">"SRD 5.2.1" (page is separate).</param>
public sealed record RuleCardVm(string Ref, string Title, string Category, string Text, string Citation, int Page, IReadOnlyList<RuleLinkVm> Related);
public sealed record RuleLinkVm(string Ref, string Title);
