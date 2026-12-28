using System.Collections.Generic;

namespace DmGame.UI.Models;

/// <param name="Attitude">"party", "friendly", "indifferent", "hostile".</param>
/// <param name="HpBand">-1 = hidden; else 0 (down) … 4 (unhurt). Shown as a banded bar, never as numbers.</param>
public sealed record NameplateVm(string Id, string Name, string Role = "", string Attitude = "indifferent", int HpBand = -1, bool Selected = false, bool Hovered = false, IReadOnlyList<string>? ConditionIds = null);

public enum BubbleKind { Speech, Interjection, Thinking }
/// <param name="Seconds">How long it stays after the reveal; 0 = computed from the text length.</param>
public sealed record SpeechBubbleVm(string SpeakerId, string SpeakerName, string Text, BubbleKind Kind = BubbleKind.Speech, float Seconds = 0);

/// <summary>A hovered/clicked object or creature and what can be done with it. Verbs come from the object, in order.</summary>
public sealed record InteractableVm(string Id, string Name, string Kind, IReadOnlyList<VerbVm> Verbs, string DefaultVerbId = "");
/// <param name="Hotkey">Shown key label ("E", "1"); the radial also accepts 1–9 by position.</param>
/// <param name="DisabledReason">Non-empty = shown disabled with this reason as tooltip.</param>
public sealed record VerbVm(string Id, string Label, string Icon, string Hotkey = "", string DisabledReason = "");

/// <param name="HpBand">-1 hidden, 0–4; <paramref name="HpWord"/> is the word ("bloodied").</param>
/// <param name="Known">What the party has learned ("Resists cold", "Afraid of fire"). Never unlearned stats.</param>
public sealed record CreatureTipVm(string Id, string Name, string Kind, string Attitude, string AttitudeWord, int HpBand, string HpWord, IReadOnlyList<ConditionTagVm> Conditions, IReadOnlyList<string> Known);
public sealed record ConditionTagVm(string Id, string Name);

public enum CellSight : byte { Unexplored = 0, Explored = 1, Visible = 2 }
public enum CellTerrain : byte { Floor = 0, Wall = 1, Water = 2, Rough = 3, Road = 4, Ice = 5, Wood = 6 }
public enum MarkerKind { Party, Protagonist, Npc, Hostile, Door, Exit, Poi }

/// <summary>
/// Explored-cell map. <see cref="Sight"/> and <see cref="Terrain"/> are row-major arrays of Width×Height bytes
/// (<see cref="CellSight"/> / <see cref="CellTerrain"/>). <see cref="View"/> is the camera's ground footprint as
/// four corner points in cell coordinates (x0,y0,…,x3,y3), or empty.
/// </summary>
public sealed record MinimapVm(string LocationName, int Width, int Height, byte[] Sight, byte[] Terrain, IReadOnlyList<MapMarkerVm> Markers, IReadOnlyList<float> View, float CenterX, float CenterY, string Subtitle = "");
public sealed record MapMarkerVm(MarkerKind Kind, float X, float Y, string Label = "", string Id = "");

public enum ToastKind { Thread, Clock, Item, Inspiration, Promise, Ruling, Info }
/// <param name="ClockSegments">For <see cref="ToastKind.Clock"/>: the dial animates from <paramref name="ClockFrom"/> to <paramref name="ClockTo"/>.</param>
public sealed record ToastVm(ToastKind Kind, string Title, string Text = "", string RefId = "", int ClockSegments = 0, int ClockFrom = 0, int ClockTo = 0, float Seconds = 5f);
