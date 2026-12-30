using System.Text.Json.Serialization;
using Dm.Core.Common;

namespace Dm.Core.Campaign;

/// <summary>Event types the session layer adds to the rules engine's <c>RuleEvents</c>. Same <see cref="GameEvent"/> shape.</summary>
public static class SessionEvents
{
    /// <summary>A map object changed: data object_id, state (key → value), description?.</summary>
    public const string ObjectChanged = "object.changed";
    public const string ObjectAdded = "object.added";
    /// <summary>Items moved: data item_id, name, qty, from, to.</summary>
    public const string ItemTransferred = "item.transferred";
    public const string CoinsTransferred = "coins.transferred";
    /// <summary>The party arrived somewhere: data location_id, from_location_id, exit_id, minutes.</summary>
    public const string LocationEntered = "location.entered";
    public const string CreatureSpawned = "creature.spawned";
    /// <summary>A creature left the scene: data reason.</summary>
    public const string CreatureLeft = "creature.left";
    public const string CreatureSighted = "creature.sighted";
    public const string AttitudeChanged = "attitude.changed";
    public const string TimeAdvanced = "time.advanced";
    public const string WeatherChanged = "weather.changed";
    /// <summary>A raft went over the water: object_id, from, to (its berths), riders (id → where they stood, where they step off).</summary>
    public const string FerryCrossed = "ferry.crossed";
    public const string SceneStarted = "scene.started";
    public const string TrapSpotted = "trap.spotted";
    public const string TrapTriggered = "trap.triggered";
    public const string CompanionJoined = "companion.joined";
    public const string CompanionLeft = "companion.left";
    public const string ClockTicked = "clock.ticked";
    public const string FactionTurn = "faction.turn";
    public const string AdventureEnded = "adventure.ended";
    public const string Milestone = "story.milestone";
    public const string Narration = "dm.narration";
    public const string Speech = "dm.speech";
    public const string StakesOffered = "dm.stakes_offered";
    public const string StakesWithdrawn = "dm.stakes_withdrawn";
    public const string PlayerText = "player.text";
    public const string Checkpoint = "checkpoint.created";
}

/// <summary>The result of one deterministic command. Self-contained: events to animate plus the new view.</summary>
public sealed class CommandOutcome
{
    public bool Ok { get; set; }
    public string? Error { get; set; }
    /// <summary>Committed events, in order. Everything the client needs to animate what happened.</summary>
    public List<GameEvent> Events { get; set; } = new();
    /// <summary>Short template lines for routine results (combat blows, looting), already in the campaign language.</summary>
    public List<string> Narration { get; set; } = new();
    /// <summary>Why a movement stopped early: "hostile_sighted", "trap_spotted", "trap_triggered", "npc_addresses", "blocked", or null.</summary>
    public string? StopReason { get; set; }
    /// <summary>
    /// Set when the verb is not a deterministic one (locked, trapped, uncertain): free text the client should pass to
    /// <c>SubmitTextAsync</c> so the DM adjudicates the attempt. The command itself changed nothing.
    /// </summary>
    public string? Escalate { get; set; }
    /// <summary>True when the DM has something to say first: call <c>PendingDmBeatsAsync</c>.</summary>
    public bool HasPendingBeats { get; set; }
    public long Revision { get; set; }
    public SceneView View { get; set; } = new();
}

public enum TurnUpdateKind
{
    /// <summary>The DM is working; show a waiting state.</summary>
    Thinking,
    /// <summary>New narration text to append (streamed).</summary>
    NarrationDelta,
    /// <summary>Discard the streamed narration: the plan was repaired and the final text follows as <see cref="Narration"/>.</summary>
    NarrationReset,
    /// <summary>A complete narration paragraph (the final, validated text; replaces any streamed draft of it).</summary>
    Narration,
    /// <summary>A character speaks: <see cref="TurnUpdate.SpeakerId"/>, <see cref="TurnUpdate.SpeakerName"/>, <see cref="TurnUpdate.Text"/>.</summary>
    Speech,
    /// <summary>High stakes were stated; the game waits for <c>AnswerStakesAsync</c>.</summary>
    StakesOffered,
    /// <summary>A check is about to be rolled: show the d20.</summary>
    CheckRolling,
    RollResult,
    /// <summary>Committed engine events to animate.</summary>
    Events,
    /// <summary>The DM asks the player something; answer with the next <c>SubmitTextAsync</c>.</summary>
    Question,
    /// <summary>The turn is over; <see cref="TurnUpdate.Result"/> has everything.</summary>
    Completed,
    /// <summary>A fallback model is narrating ("the DM is resting — a local stand-in").</summary>
    Degraded,
    /// <summary>The turn could not be resolved; nothing was changed and the player's draft should be kept.</summary>
    Failed,
    /// <summary>
    /// The stakes of a check as the DM is writing them, before the plan is complete and validated: show the stakes
    /// card early (<see cref="TurnUpdate.Check"/>, <see cref="TurnUpdate.Text"/>). It is a draft: the next
    /// <see cref="StakesOffered"/> or <see cref="CheckRolling"/> replaces it, and <see cref="NarrationReset"/>,
    /// <see cref="Failed"/> or a <see cref="Completed"/> without a roll withdraws it. Nothing is rolled on a draft.
    /// </summary>
    StakesDraft,
}

/// <summary>What the client needs to show a check: who, what, how hard, and the stakes.</summary>
public sealed class CheckInfo
{
    public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    public string Ability { get; set; } = "";
    public string? Skill { get; set; }
    /// <summary>"Charisma (Performance)".</summary>
    public string Label { get; set; } = "";
    /// <summary>The difficulty word ("Hard"). The number is in <see cref="Dc"/> only when the show-DC setting is on.</summary>
    public string Difficulty { get; set; } = "";
    public int? Dc { get; set; }
    /// <summary>none | advantage | disadvantage</summary>
    public string Advantage { get; set; } = "none";
    public string Stakes { get; set; } = "";
    public string Risk { get; set; } = "low";
}

public sealed class RollInfo
{
    public string ActorId { get; set; } = "";
    public string Label { get; set; } = "";
    public int Natural { get; set; }
    /// <summary>The other d20 when rolled with advantage or disadvantage.</summary>
    public int? OtherDie { get; set; }
    public int Total { get; set; }
    public int? Dc { get; set; }
    public bool Success { get; set; }
    /// <summary>success | failure | great_success | bad_failure</summary>
    public string Band { get; set; } = "";
    public List<string> Modifiers { get; set; } = new();
}

public sealed class SpokenText
{
    public string SpeakerId { get; set; } = "";
    public string SpeakerName { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>The summary of one finished free-text or DM-initiated turn. Stored for idempotent retries.</summary>
/// <summary>Timing of one model call inside a turn.</summary>
public sealed class StageTiming
{
    /// <summary>talk | leadin | ruling | repair | outcome | outcome_pregen</summary>
    public string Stage { get; set; } = "";
    public string Model { get; set; } = "";
    public bool Ok { get; set; }
    /// <summary>When the call started, in milliseconds from the start of the turn.</summary>
    public long StartMs { get; set; }
    public long Ms { get; set; }
    /// <summary>First narration text of this call, from the start of the turn; -1 if none was streamed.</summary>
    public long FirstTextMs { get; set; } = -1;
    public int InputTokens { get; set; }
    public int CacheReadTokens { get; set; }
    public int OutputTokens { get; set; }
    public int ThinkingTokens { get; set; }
}

public sealed class TurnResult
{
    public string RequestId { get; set; } = "";
    public bool Ok { get; set; }
    public string? Error { get; set; }
    /// <summary>"dm_turn", "combat_turn", "open_scene", "npc_minor", "beat", "stakes", "replay".</summary>
    public string Task { get; set; } = "dm_turn";
    /// <summary>All narration delivered this turn, in order.</summary>
    public List<string> Narration { get; set; } = new();
    public List<SpokenText> Speech { get; set; } = new();
    public string Resolution { get; set; } = "none";
    /// <summary>The check's band when one was rolled.</summary>
    public string? Outcome { get; set; }
    public CheckInfo? Check { get; set; }
    public RollInfo? Roll { get; set; }
    /// <summary>The game now waits for the player's go-ahead on stated stakes.</summary>
    public bool AwaitingStakes { get; set; }
    /// <summary>The DM asked this; the next text answers it.</summary>
    public string? Question { get; set; }
    /// <summary>The turn did not go through: keep what the player typed in the composer.</summary>
    public bool KeepDraft { get; set; }
    /// <summary>A fallback model answered.</summary>
    public bool Degraded { get; set; }
    public int Repairs { get; set; }
    /// <summary>Why the engine rejected the plan(s), if it did (codes).</summary>
    public List<string> Rejections { get; set; } = new();
    public List<GameEvent> Events { get; set; } = new();
    public long Revision { get; set; }
    public long LatencyMs { get; set; }
    public long FirstTextMs { get; set; }
    /// <summary>How the turn was routed: "talk" (lean call only), "leadin+ruling", "leadin|ruling" (side by side), "full", or "".</summary>
    public string Path { get; set; } = "";
    /// <summary>Milliseconds from submission to the roll (or to the stakes being offered); -1 when nothing was rolled.</summary>
    public long RollAtMs { get; set; } = -1;
    /// <summary>Milliseconds from submission until the stakes of the check were first shown (as a draft or final); -1 when there was no check.</summary>
    public long StakesShownMs { get; set; } = -1;
    /// <summary>One entry per model call of this turn, for diagnostics and tuning.</summary>
    public List<StageTiming> Stages { get; set; } = new();
    public bool HasPendingBeats { get; set; }
    /// <summary>The view after the turn. Not stored with the request; rebuilt on replay.</summary>
    [JsonIgnore] public SceneView? View { get; set; }
}

/// <summary>One step of an asynchronous turn. Self-contained; the client applies them in order.</summary>
public sealed class TurnUpdate
{
    public TurnUpdateKind Kind { get; set; }
    public string? Text { get; set; }
    public string? SpeakerId { get; set; }
    public string? SpeakerName { get; set; }
    public CheckInfo? Check { get; set; }
    public RollInfo? Roll { get; set; }
    public List<GameEvent>? Events { get; set; }
    public TurnResult? Result { get; set; }

    public static TurnUpdate Of(TurnUpdateKind kind, string? text = null) => new() { Kind = kind, Text = text };
}

public sealed class LevelUpInfo
{
    public string CreatureId { get; set; } = "";
    public int NewLevel { get; set; }
}
