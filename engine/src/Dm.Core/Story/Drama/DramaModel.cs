using System.Text;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Story.Drama;

public enum TensionPhase { BuildUp, Peak, Fade, Relax }

public enum SignalKind
{
    CombatStarted, CombatEnded, DamageTaken, PcDowned, CheckFailed, CheckSucceeded, Discovery, ClockTicked, HostileReveal, ResourceSpent,
    TimePassed, ShortRest, LongRest, ThreatRemoved, ThreadResolved, SecretRevealed, DeadlineNear, PlayerIdle,
}

/// <summary>Something that happened, in the drama manager's own vocabulary. The Director maps engine events onto these.</summary>
public sealed class DramaSignal
{
    public SignalKind Kind { get; set; }
    /// <summary>DamageTaken: share of total party HP lost (0..1). ResourceSpent: share of daily resources (0..1). Otherwise unused.</summary>
    public double Magnitude { get; set; }
    /// <summary>TimePassed: in-world minutes.</summary>
    public int Minutes { get; set; }
    /// <summary>For checks: the faction the roll was against, if any.</summary>
    public string? FactionId { get; set; }
    public string? EventId { get; set; }

    public static DramaSignal Of(SignalKind kind, double magnitude = 0, int minutes = 0, string? factionId = null, string? eventId = null) =>
        new() { Kind = kind, Magnitude = magnitude, Minutes = minutes, FactionId = factionId, EventId = eventId };
}

public sealed class DramaConfig
{
    public int PeakThreshold { get; set; } = 70;
    public int FadeBelow { get; set; } = 55;
    public int RelaxBelow { get; set; } = 30;
    public int BuildUpAbove { get; set; } = 30;
    public int MinBuildUpTurns { get; set; } = 2;
    public int MaxBuildUpTurns { get; set; } = 14;
    public int MinPeakTurns { get; set; } = 1;
    public int MaxPeakTurns { get; set; } = 6;
    /// <summary>A peak nothing led up to (the build-up ran out of time) is one event and its answer, not a long climax.</summary>
    public int MaxForcedPeakTurns { get; set; } = 2;
    public int MinFadeTurns { get; set; } = 1;
    public int MaxFadeTurns { get; set; } = 4;
    public int MinRelaxTurns { get; set; } = 3;
    public int MaxRelaxTurns { get; set; } = 8;
    /// <summary>Tension that drains each turn in fade / relax, and the slow creep in build-up.</summary>
    public int FadeDecay { get; set; } = 8;
    public int RelaxDecay { get; set; } = 4;
    public int BuildUpCreep { get; set; } = 2;
    /// <summary>Scenes a thread may go untouched before it is reported stale.</summary>
    public int DormantAfterScenes { get; set; } = 3;
    /// <summary>Scenes a front may go unengaged before its "neglect" trigger ticks.</summary>
    public int NeglectAfterScenes { get; set; } = 3;
    public int MaxHardInterruptsPerScene { get; set; } = 1;
    public int MinTurnsBetweenInterrupts { get; set; } = 3;
    public int IdleTurnsBeforeNudge { get; set; } = 3;
    public int CompanionCooldownTurns { get; set; } = 4;
    /// <summary>DC a faction rolls d20 + modifier against on its turn.</summary>
    public int FactionTurnDc { get; set; } = 11;
    public int TargetScenesMin { get; set; } = 6;
    public int TargetScenesMax { get; set; } = 10;
}

public sealed class QueuedPortent
{
    public string ClockId { get; set; } = "";
    public int Segment { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>A required improvisation seed handed to the model: it must use it and make it fit canon.</summary>
public sealed class RandomEventSeed
{
    /// <summary>altered | interrupt</summary>
    public string SceneCheck { get; set; } = "";
    public string Focus { get; set; } = "";
    public string FocusText { get; set; } = "";
    public SparkPair Spark { get; set; } = new();
    public string? NpcId { get; set; }
    public string? ThreadId { get; set; }
    public string? FactionId { get; set; }
    public int Roll { get; set; }
}

public sealed class SceneCheckResult
{
    public int Roll { get; set; }
    public int ChaosFactor { get; set; }
    /// <summary>expected | altered | interrupt</summary>
    public string Result { get; set; } = "expected";
    public RandomEventSeed? Seed { get; set; }
}

public sealed class FactionTurnResult
{
    public string FactionId { get; set; } = "";
    public int Roll { get; set; }
    public int Modifier { get; set; }
    public int Dc { get; set; }
    /// <summary>advance | stall | setback | word_spreads</summary>
    public string Outcome { get; set; } = "stall";
    public string? ClockId { get; set; }
    public int Delta { get; set; }
    public ClockTickResult? Tick { get; set; }
    /// <summary>Neutral one-line description for the log; the DM later writes the rumour.</summary>
    public string Text { get; set; } = "";
}

public static class InterruptTriggers
{
    public const string Portent = "portent", PromiseDue = "promise_due", NpcGoal = "npc_goal", ChaosInterrupt = "chaos_interrupt",
        Perception = "perception", IdleNudge = "idle_nudge";
    /// <summary>Priority order; the first two ignore the per-scene budget.</summary>
    public static readonly string[] Priority = { Portent, PromiseDue, NpcGoal, ChaosInterrupt, Perception, IdleNudge };
}

public sealed class InterruptDecision
{
    public bool Allowed { get; set; }
    /// <summary>hard | soft</summary>
    public string Strength { get; set; } = "hard";
    public string Trigger { get; set; } = "";
    public string Reason { get; set; } = "";
}

public static class InterjectionTriggers
{
    public const string Values = "values", Fears = "fears", Expertise = "expertise", Bonds = "bonds", CombatBark = "combat_bark", IdleNudge = "idle_nudge";
}

public sealed class Interjection
{
    public string CompanionId { get; set; } = "";
    public string TriggerKind { get; set; } = "";
    public Stance Stance { get; set; } = Stance.Silent;
    public string? EventId { get; set; }
    public List<string> ValueIds { get; set; } = new();
    /// <summary>What it is about, for the prompt of whichever model writes the line.</summary>
    public string About { get; set; } = "";
    public Dictionary<string, DeltaRange> AllowedDeltas { get; set; } = new();
    /// <summary>True when the objection is strong enough that the player must answer it (in free text).</summary>
    public bool Escalates { get; set; }
}

/// <summary>"I'm fetching the bell-keeper to say so over your book!"</summary>
public sealed class Errand
{
    public string NpcId { get; set; } = "";
    public string Said { get; set; } = "";
    public int Turn { get; set; }
    public string LocationId { get; set; } = "";
}

/// <summary>Asked of somebody who was elsewhere: it waits for them.</summary>
public sealed class SaidToAbsent
{
    public string NpcId { get; set; } = "";
    public string Said { get; set; } = "";
    public int Turn { get; set; }
    /// <summary>The turn in which they were first found here (0: not yet).</summary>
    public int MetTurn { get; set; }
}

/// <summary>A secret said or shown in front of people who then know it.</summary>
public sealed class CameOut
{
    public string Text { get; set; } = "";
    public List<string> HeardBy { get; set; } = new();
    public int Turn { get; set; }
    public string LocationId { get; set; } = "";
}

/// <summary>Trouble in motion in one place: what it is, what comes next, and since when.</summary>
public sealed class UnderWay
{
    public string Text { get; set; } = "";
    /// <summary>How it was when it began.</summary>
    public string First { get; set; } = "";
    public int Turn { get; set; }
    /// <summary>The turn on which it last moved on.</summary>
    public int MovedTurn { get; set; }
    public int Steps { get; set; }
    public long WorldMinutes { get; set; }
}

/// <summary>Something of a place that stands differently for good.</summary>
public sealed class StandingChange
{
    public string LocationId { get; set; } = "";
    public string Thing { get; set; } = "";
    public string Now { get; set; } = "";
    public int Turn { get; set; }
}

public sealed class DramaState
{
    /// <summary>How each lost fight of this adventure was told, so that the next one is told otherwise.</summary>
    public List<string> DefeatsTold { get; set; } = new();
    /// <summary>What play has changed about places, oldest first. It goes before what their cards say.</summary>
    public List<StandingChange> Changes { get; set; } = new();
    /// <summary>The prepared moves as they were told, oldest first.</summary>
    public List<string> MovesTold { get; set; } = new();
    /// <summary>Trouble in motion, by place.</summary>
    public Dictionary<string, UnderWay> UnderWay { get; set; } = new();
    /// <summary>Trouble that is over, by place: how it began and how it was told to end. What it broke stays broken.</summary>
    public Dictionary<string, List<string>> Aftermath { get; set; } = new();
    /// <summary>People who went off saying whom or what they would come back with, oldest first.</summary>
    public List<Errand> Errands { get; set; } = new();
    public List<SaidToAbsent> SaidToAbsent { get; set; } = new();
    /// <summary>The last secret that came out in front of others: the words, who heard them, the turn and the place.</summary>
    public CameOut? CameOut { get; set; }
    /// <summary>0..100.</summary>
    public int Tension { get; set; } = 20;
    public TensionPhase Phase { get; set; } = TensionPhase.BuildUp;
    public int TurnsInPhase { get; set; }
    /// <summary>This peak came because the build-up ran out of time, not because anything was happening.</summary>
    public bool ForcedPeak { get; set; }
    /// <summary>Mythic-style chaos factor, 1..9.</summary>
    public int ChaosFactor { get; set; } = 5;
    public int Turn { get; set; }
    public int ScenesPlayed { get; set; }
    public bool InCombat { get; set; }
    public int HardInterruptsThisScene { get; set; }
    public int LastInterruptTurn { get; set; } = -100;
    public int IdleTurns { get; set; }
    public int LastInterjectionTurn { get; set; } = -100;
    /// <summary>The turn on which the party last found a clue or learned a secret, and the turn a clue was last asked for (0: never).</summary>
    public int LastDiscoveryTurn { get; set; }
    /// <summary>The last turn on which the player's luck was tried: a check, or a fight.</summary>
    public int LastRollTurn { get; set; }
    public int ClueAskedTurn { get; set; }
    /// <summary>Turns in a row answered by the characters alone, without the DM: talk in which the world stood still.</summary>
    public int VoicedInRow { get; set; }
    /// <summary>Player turns in a row, however they were answered, after which everything stood as before.</summary>
    public int StillTurns { get; set; }
    /// <summary>The last turn on which the world did something of its own: an event, an arrival somewhere, a fight.</summary>
    public int LastEventTurn { get; set; }
    /// <summary>What the last event told by the DM on its own was, and whether the player has yet to answer to it.</summary>
    public string LastStir { get; set; } = "";
    /// <summary>The last few such events, oldest first, and how many there have been.</summary>
    public List<string> Stirs { get; set; } = new();
    public int StirCount { get; set; }
    /// <summary>How many of the adventure's prepared moves have been played, and the turn of the last one.</summary>
    public int MovesPlayed { get; set; }
    public int LastMoveTurn { get; set; }
    /// <summary>How often the DM has failed to deliver the next move.</summary>
    public int MoveFailures { get; set; }
    /// <summary>The last attempt opened on a lead-in, so the next one does without.</summary>
    public bool LeadInLast { get; set; }
    public bool StirFresh { get; set; }
    /// <summary>People the player has been told are not here, with the scene in which it was said: once is enough.</summary>
    public Dictionary<string, string> SaidToBeAway { get; set; } = new();
    public Dictionary<string, int> CompanionLastSpoke { get; set; } = new();
    public List<QueuedPortent> QueuedPortents { get; set; } = new();
    public int LastFactionTurnDay { get; set; }
    public RandomEventSeed? PendingSeed { get; set; }
    /// <summary>Signals seen this turn; folded into tension at <c>EndTurn</c>.</summary>
    public int PendingTensionDelta { get; set; }
    /// <summary>Per-faction pressure from the party since the last faction turn: positive hinders the faction.</summary>
    public Dictionary<string, int> PartyPressure { get; set; } = new();
    public List<string> Log { get; set; } = new();
}

public sealed class NoteAllowances
{
    public bool NewThreat { get; set; }
    /// <summary>none | companion_only | soft | hard</summary>
    public string Interrupt { get; set; } = "soft";
    public bool FloatingClue { get; set; }
}

/// <summary>The drama manager's whole output to the prompt: what kind of beat is due. Guidance, never dice or outcomes.</summary>
public sealed class LooseEndNote
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public int AgeTurns { get; set; }
    /// <summary>What is likely to come of it, when it is the protagonist's own doing; empty otherwise.</summary>
    public string Comes { get; set; } = "";
}

public sealed class DirectorNote
{
    public TensionPhase Phase { get; set; }
    public int Tension { get; set; }
    public int TurnsInPhase { get; set; }
    /// <summary>quiet_beat | raise_stakes | deliver_portent | return_to_thread | pay_off | climax | turning_point | breather | surface_clue | random_event</summary>
    public string BeatDue { get; set; } = "";
    public string Note { get; set; } = "";
    public NoteAllowances Allow { get; set; } = new();
    public List<QueuedPortent> PendingPortents { get; set; } = new();
    public QueuedPortent? Foreshadow { get; set; }
    /// <summary>How the foreshadowed portent was first told in play, when it already has been.</summary>
    public string? ForeshadowTold { get; set; }
    public List<string> StaleThreads { get; set; } = new();
    public List<string> DuePromises { get; set; } = new();
    public RandomEventSeed? RandomEvent { get; set; }
    public Interjection? Interjection { get; set; }
    public int ChaosFactor { get; set; }
    public int ScenesPlayed { get; set; }
    public int[] TargetScenes { get; set; } = { 6, 10 };
    public List<string> EndingsSatisfied { get; set; } = new();
    /// <summary>Open set-ups (loose ends), oldest first: id, title and age in turns.</summary>
    public List<LooseEndNote> LooseEnds { get; set; } = new();
    /// <summary>The loose end asked for when the beat due is pay_off; null otherwise.</summary>
    public string? PayOffId { get; set; }
    /// <summary>The clue (or the secret ripe to come out) this note names when the beat due is surface_clue; null otherwise.</summary>
    public string? ClueDueId { get; set; }
    /// <summary>
    /// The texture the engine asks of this stretch of play, rotated so scenes do not all feel alike:
    /// reveal | complication | character | humour | danger | choice. Empty when the beat leaves no room for it.
    /// </summary>
    public string Texture { get; set; } = "";
    public string TextureHint { get; set; } = "";

    public string Render()
    {
        var sb = new StringBuilder();
        sb.Append("phase: ").Append(Phase.ToString().ToLowerInvariant()).Append(" (tension ").Append(Tension).Append(", ").Append(TurnsInPhase).Append(" turns) · beat due: ").Append(BeatDue).Append('\n');
        sb.Append(Note).Append('\n');
        sb.Append("allowed: new threat ").Append(Allow.NewThreat ? "yes" : "no").Append(" · interrupt ").Append(Allow.Interrupt).Append(" · floating clue ").Append(Allow.FloatingClue ? "yes" : "no").Append('\n');
        foreach (var p in PendingPortents) sb.Append("show this portent now if perceivable here: ").Append(p.Text).Append(" [").Append(p.ClockId).Append("] (once shown, put that id in `settled`; if RECENT EXCHANGES show it already, do only that)\n");
        if (Foreshadow is not null && ForeshadowTold is { } told)
            sb.Append("word of this is already out, so nobody announces it again or hears it as news, and whoever spoke of it stands by what they said; show what people do about it, or leave it be: ").Append(Foreshadow.Text)
                .Append(" [").Append(Foreshadow.ClockId).Append("] — first told: \"").Append(told).Append("\"\n");
        else if (Foreshadow is not null) sb.Append("foreshadow (not yet happened): ").Append(Foreshadow.Text).Append(" [").Append(Foreshadow.ClockId).Append("]\n");
        if (StaleThreads.Count > 0) sb.Append("stale threads — return to one or let its consequence land: ").Append(string.Join(", ", StaleThreads.Select(t => $"[{t}]"))).Append('\n');
        if (LooseEnds.Count > 0)
        {
            sb.Append("loose ends you opened (pay one off, or close it in the fiction, before raising another): ")
                .Append(string.Join("; ", LooseEnds.Select(l => $"{l.Title} [{l.Id}] {l.AgeTurns} turns ago{(l.Comes.Length > 0 ? $" (the protagonist's own doing; likely: {l.Comes})" : "")}"))).Append('\n');
        }
        if (Texture.Length > 0) sb.Append("texture for this stretch: ").Append(Texture).Append(" — ").Append(TextureHint).Append('\n');
        if (DuePromises.Count > 0) sb.Append("promises due now: ").Append(string.Join(", ", DuePromises.Select(t => $"[{t}]"))).Append('\n');
        if (RandomEvent is { } r)
        {
            sb.Append("REQUIRED random event (").Append(r.SceneCheck).Append("): focus ").Append(r.Focus).Append(" — ").Append(r.FocusText).Append("; spark: ").Append(r.Spark.Action).Append(" / ").Append(r.Spark.Subject);
            if (r.NpcId is not null) sb.Append("; npc [").Append(r.NpcId).Append(']');
            if (r.ThreadId is not null) sb.Append("; thread [").Append(r.ThreadId).Append(']');
            if (r.FactionId is not null) sb.Append("; faction [").Append(r.FactionId).Append(']');
            sb.Append(". Use it and make it fit canon.\n");
        }
        if (Interjection is { } i)
            sb.Append("companion [").Append(i.CompanionId).Append("] speaks up (").Append(i.Stance.ToString().ToLowerInvariant()).Append(", ").Append(i.TriggerKind).Append("): ").Append(i.About).Append(i.Escalates ? " — a real objection the player must answer" : "").Append('\n');
        if (EndingsSatisfied.Count > 0) sb.Append("ending predicates now true: ").Append(string.Join(", ", EndingsSatisfied.Select(t => $"[{t}]"))).Append(" — you may propose the ending\n");
        sb.Append("scenes played: ").Append(ScenesPlayed).Append(" (target ").Append(TargetScenes[0]).Append('–').Append(TargetScenes[1]).Append(") · chaos ").Append(ChaosFactor);
        return sb.ToString();
    }
}
