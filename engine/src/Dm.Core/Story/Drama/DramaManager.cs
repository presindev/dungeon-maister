using Dm.Core.Common;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Oracle;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Drama;

public sealed class SceneCloseReport
{
    public int ChaosFactor { get; set; }
    public List<string> StaleThreads { get; set; } = new();
    public List<ClockTickResult> NeglectTicks { get; set; } = new();
}

/// <summary>
/// Deterministic pacing. Reads events (as <see cref="DramaSignal"/>s), keeps a tension phase machine and a
/// chaos factor, advances clocks on their declared triggers, runs the faction turn, budgets interruptions and
/// companion interjections, and summarises all of it as a <see cref="DirectorNote"/>. It never decides dice
/// results or outcomes of player actions; the only dice it rolls are the world's own (scene check, faction turn).
/// </summary>
public sealed class DramaManager
{
    public DramaConfig Config { get; }
    private readonly OracleTables? _tables;

    public DramaManager(DramaConfig? config = null, OracleTables? tables = null)
    {
        Config = config ?? new DramaConfig();
        _tables = tables;
    }

    // ---- tension ---------------------------------------------------------------------------------------

    /// <summary>Tension change a signal causes. Public so the mapping can be tested and tuned.</summary>
    public int TensionDelta(DramaSignal sig, DramaState d) => sig.Kind switch
    {
        SignalKind.CombatStarted => 15,
        SignalKind.CombatEnded => -10,
        SignalKind.DamageTaken => Math.Min(30, (int)Math.Round(60 * Math.Clamp(sig.Magnitude, 0, 1))),
        SignalKind.PcDowned => 25,
        SignalKind.CheckFailed => 6,
        SignalKind.CheckSucceeded => -2,
        SignalKind.Discovery => 2,
        SignalKind.ClockTicked => 8,
        SignalKind.HostileReveal => 12,
        SignalKind.ResourceSpent => (int)Math.Round(20 * Math.Clamp(sig.Magnitude, 0, 1)),
        SignalKind.TimePassed => d.InCombat ? 0 : -Math.Min(20, sig.Minutes / 30),
        SignalKind.ShortRest => -15,
        SignalKind.LongRest => -35,
        SignalKind.ThreatRemoved => -15,
        SignalKind.ThreadResolved => -10,
        SignalKind.SecretRevealed => 5,
        SignalKind.DeadlineNear => 10,
        _ => 0,
    };

    /// <summary>
    /// Feeds one event into the drama state. Returns the clock ticks it caused (a failed roll against a faction,
    /// a long rest, travel), already applied to the trackers.
    /// </summary>
    public List<ClockTickResult> Observe(StoryState s, DramaSignal sig)
    {
        var d = s.Drama;
        var ticks = new List<ClockTickResult>();
        d.Tension = Math.Clamp(d.Tension + TensionDelta(sig, d), 0, 100);
        string ev = sig.EventId ?? "ev:drama";
        if (sig.Kind is SignalKind.CombatStarted or SignalKind.CombatEnded) d.LastEventTurn = d.Turn;
        if (sig.Kind is SignalKind.CheckSucceeded or SignalKind.CheckFailed or SignalKind.CombatStarted or SignalKind.CombatEnded) d.LastRollTurn = d.Turn;
        switch (sig.Kind)
        {
            case SignalKind.CombatStarted: d.InCombat = true; d.IdleTurns = 0; break;
            case SignalKind.CombatEnded: d.InCombat = false; break;
            case SignalKind.PlayerIdle: d.IdleTurns++; break;
            case SignalKind.CheckFailed:
                d.IdleTurns = 0;
                if (sig.FactionId is not null)
                {
                    Pressure(d, sig.FactionId, -1);
                    ticks.AddRange(OnTrigger(s, ClockTriggers.PartyFailsVsFaction, sig.FactionId, ev, "the party failed against them"));
                }
                break;
            case SignalKind.CheckSucceeded:
                d.IdleTurns = 0;
                if (sig.FactionId is not null)
                {
                    Pressure(d, sig.FactionId, 1);
                    ticks.AddRange(OnTrigger(s, ClockTriggers.PartySucceedsVsFaction, sig.FactionId, ev, "the party succeeded against them"));
                }
                break;
            case SignalKind.LongRest:
                ticks.AddRange(OnTrigger(s, ClockTriggers.LongRest, null, ev, "the party took a long rest"));
                break;
            case SignalKind.Discovery or SignalKind.SecretRevealed or SignalKind.ThreadResolved or SignalKind.DamageTaken:
                d.IdleTurns = 0;
                if (sig.Kind is SignalKind.Discovery or SignalKind.SecretRevealed) d.LastDiscoveryTurn = d.Turn;
                break;
        }
        return ticks;
    }

    private static void Pressure(DramaState d, string factionId, int delta) =>
        d.PartyPressure[factionId] = Math.Clamp(d.PartyPressure.GetValueOrDefault(factionId) + delta, -3, 3);

    /// <summary>Closes a turn: applies phase drift and moves the phase machine. Returns true when the phase changed.</summary>
    public bool EndTurn(StoryState s)
    {
        var d = s.Drama;
        var c = Config;
        d.Turn++;
        d.TurnsInPhase++;
        s.Scene.Turn++;
        foreach (var p in s.Trackers.OpenPromises()) if (p.SinceTurn == 0) p.SinceTurn = d.Turn;
        int drift = d.Phase switch
        {
            TensionPhase.BuildUp => d.InCombat ? 0 : c.BuildUpCreep,
            TensionPhase.Fade => -c.FadeDecay,
            TensionPhase.Relax => -c.RelaxDecay,
            _ => 0,
        };
        d.Tension = Math.Clamp(d.Tension + drift, 0, 100);

        var next = d.Phase;
        switch (d.Phase)
        {
            case TensionPhase.BuildUp:
                if ((d.Tension >= c.PeakThreshold && d.TurnsInPhase >= c.MinBuildUpTurns) || d.TurnsInPhase >= c.MaxBuildUpTurns) next = TensionPhase.Peak;
                break;
            case TensionPhase.Peak:
                // A fight keeps the peak open past its maximum; the director does not end combats.
                if (d.TurnsInPhase >= c.MinPeakTurns && !d.InCombat && (d.Tension < c.FadeBelow || d.TurnsInPhase >= (d.ForcedPeak ? c.MaxForcedPeakTurns : c.MaxPeakTurns))) next = TensionPhase.Fade;
                break;
            case TensionPhase.Fade:
                if (d.Tension >= c.PeakThreshold) next = TensionPhase.Peak;
                else if (d.TurnsInPhase >= c.MinFadeTurns && (d.Tension <= c.RelaxBelow || d.TurnsInPhase >= c.MaxFadeTurns)) next = TensionPhase.Relax;
                break;
            case TensionPhase.Relax:
                if (d.Tension >= c.PeakThreshold) next = TensionPhase.Peak;
                else if (d.TurnsInPhase >= c.MinRelaxTurns && (d.Tension >= c.BuildUpAbove || d.TurnsInPhase >= c.MaxRelaxTurns)) next = TensionPhase.BuildUp;
                break;
        }
        if (next == d.Phase) return false;
        d.ForcedPeak = d.Phase == TensionPhase.BuildUp && next == TensionPhase.Peak && d.Tension < c.PeakThreshold;   // time is up
        if (d.ForcedPeak) d.Tension = c.PeakThreshold;
        if (next == TensionPhase.Relax) d.Tension = Math.Min(d.Tension, c.RelaxBelow);
        d.Phase = next;
        d.TurnsInPhase = 0;
        return true;
    }

    // ---- scenes and seeded surprise --------------------------------------------------------------------

    /// <summary>
    /// Scene-start check. Rolls d10 against the chaos factor: above it the scene opens as expected; at or under,
    /// an odd roll alters the scene and an even roll interrupts it. Either draws an event focus and a spark pair.
    /// </summary>
    public SceneCheckResult StartScene(StoryState s, Rng rng)
    {
        var d = s.Drama;
        d.HardInterruptsThisScene = 0;
        d.IdleTurns = 0;
        d.PendingSeed = null;
        int roll = rng.Die(10);
        var result = new SceneCheckResult { Roll = roll, ChaosFactor = d.ChaosFactor };
        if (roll > d.ChaosFactor) return result;
        result.Result = roll % 2 == 1 ? "altered" : "interrupt";
        result.Seed = DrawSeed(s, rng, result.Result, roll);
        d.PendingSeed = result.Seed;
        return result;
    }

    /// <summary>Draws a random-event seed: focus, spark words and a concrete target chosen from live story state.</summary>
    public RandomEventSeed DrawSeed(StoryState s, Rng rng, string sceneCheck, int roll = 0)
    {
        OraclePick focus = _tables is not null ? _tables.DrawEventFocus(rng) : new OraclePick("event_focus", rng.Pick(EventFocusIds.All), "");
        var spark = _tables is not null ? _tables.DrawSpark(rng) : new SparkPair();
        var seed = new RandomEventSeed { SceneCheck = sceneCheck, Focus = focus.Id, FocusText = focus.Text, Spark = spark, Roll = roll };
        string Sorted(IEnumerable<string> ids) { var list = ids.OrderBy(x => x, StringComparer.Ordinal).ToList(); return list.Count == 0 ? "" : rng.Pick(list); }
        string? OrNull(string x) => x.Length == 0 ? null : x;
        switch (focus.Id)
        {
            case EventFocusIds.NpcAction:
                // Not whom the party left elsewhere minutes ago: drawn once, a prisoner just bolted into a wagon came strolling up the next road.
                var free = s.Register.OfKind(EntityKinds.Npc).Where(e => s.IsAlive(e.Id) && !s.Scene.LeftBehind.Contains(e.Id)).ToList();
                seed.NpcId = OrNull(Sorted(free.Where(e => e.KnownToParty && !s.Scene.Present.Contains(e.Id)).Select(e => e.Id))) ?? OrNull(Sorted(free.Select(e => e.Id)));
                break;
            case EventFocusIds.ThreadAdvances or EventFocusIds.CloseThread:
                seed.ThreadId = OrNull(Sorted(s.Trackers.Threads.Where(t => t.IsOpen).Select(t => t.Id)));
                break;
            case EventFocusIds.FactionMoves or EventFocusIds.RemoteEvent:
                seed.FactionId = OrNull(Sorted(s.Bible.Factions.Select(f => f.Id)));
                break;
            case EventFocusIds.CompanionMoment:
                seed.NpcId = OrNull(Sorted(s.Relationships.Companions.Where(c => c.InParty).Select(c => c.NpcId)));
                break;
        }
        return seed;
    }

    /// <summary>
    /// Closes a scene: chaos goes up when the party lost control and down when they held it; threads untouched
    /// for too long are reported stale; fronts nobody engaged tick on their "neglect" trigger.
    /// </summary>
    public SceneCloseReport EndScene(StoryState s, bool partyInControl, string eventId)
    {
        var d = s.Drama;
        d.ChaosFactor = Math.Clamp(d.ChaosFactor + (partyInControl ? -1 : 1), 1, 9);
        d.ScenesPlayed++;
        d.PendingSeed = null;
        var report = new SceneCloseReport { ChaosFactor = d.ChaosFactor };
        report.StaleThreads = s.Trackers.DormancyAudit(s.Scene.Number, Config.DormantAfterScenes).Select(t => t.Id).ToList();
        foreach (var clock in s.Trackers.Clocks)
        {
            if (clock.IsFull || !clock.AdvancesOn.Contains(ClockTriggers.Neglect)) continue;
            if (s.Scene.Number - clock.LastEngagedScene < Config.NeglectAfterScenes) continue;
            var tick = Tick(s, clock, 1, "nobody stood in its way", eventId);
            clock.LastEngagedScene = s.Scene.Number;   // the count starts again
            if (tick.Applied != 0) report.NeglectTicks.Add(tick);
        }
        return report;
    }

    // ---- clocks ----------------------------------------------------------------------------------------

    /// <summary>
    /// Advances (or pushes back) every clock that declares this trigger. <paramref name="factionId"/> limits it
    /// to that faction's clocks; null applies to all. Party-influenceable triggers also mark the front as engaged.
    /// </summary>
    public List<ClockTickResult> OnTrigger(StoryState s, string trigger, string? factionId, string eventId, string why)
    {
        var ticks = new List<ClockTickResult>();
        foreach (var clock in s.Trackers.Clocks)
        {
            if (factionId is not null && clock.OwnerId != factionId) continue;
            int delta = clock.AdvancesOn.Contains(trigger) ? 1 : clock.ReducesOn.Contains(trigger) ? -1 : 0;
            if (ClockTriggers.CanPartyInfluence(trigger) && trigger != ClockTriggers.Neglect && (factionId is not null || delta != 0)) clock.LastEngagedScene = s.Scene.Number;
            if (delta == 0) continue;
            var tick = Tick(s, clock, delta, why, eventId);
            if (tick.Applied != 0) ticks.Add(tick);
        }
        return ticks;
    }

    private static ClockTickResult Tick(StoryState s, StoryClock clock, int delta, string why, string eventId)
    {
        var tick = s.Trackers.TickClock(clock.Id, delta, why, eventId, s.Scene.WorldMinutes, s.Scene.Number);
        if (tick.Applied > 0)
        {
            s.Drama.Tension = Math.Clamp(s.Drama.Tension + 8, 0, 100);
            for (int i = 0; i < tick.NewPortents.Count; i++)
                s.Drama.QueuedPortents.Add(new QueuedPortent { ClockId = clock.Id, Segment = tick.Filled - tick.NewPortents.Count + i + 1, Text = tick.NewPortents[i] });
        }
        else if (tick.Applied < 0)
            s.Drama.QueuedPortents.RemoveAll(q => q.ClockId == clock.Id && q.Segment > tick.Filled);
        return tick;
    }

    /// <summary>The party has perceived a queued portent (the DM narrated it): take it off the queue.</summary>
    public bool MarkPortentDelivered(StoryState s, string clockId, int? segment = null)
    {
        var clock = s.Trackers.Clock(clockId);
        var q = s.Drama.QueuedPortents.Where(x => x.ClockId == clockId && (segment is null || x.Segment == segment)).OrderBy(x => x.Segment).FirstOrDefault();
        if (clock is null || q is null) return false;
        s.Drama.QueuedPortents.Remove(q);
        clock.PortentsDelivered = Math.Max(clock.PortentsDelivered, q.Segment);
        return true;
    }

    /// <summary>
    /// The off-screen faction turn, run once per day boundary. Day-driven clocks tick; then each faction whose
    /// clock lists <c>faction_turn</c> rolls d20 + modifier (resources, minus what the party did to it) against
    /// the DC. Returns typed results; the DM later writes one sentence of rumour per result.
    /// </summary>
    public List<FactionTurnResult> FactionTurn(StoryState s, Rng rng, int day, string eventId)
    {
        var results = new List<FactionTurnResult>();
        var d = s.Drama;
        if (day <= d.LastFactionTurnDay) return results;
        d.LastFactionTurnDay = day;
        foreach (var f in s.Bible.Factions)
        {
            var clock = s.Trackers.Clocks.FirstOrDefault(c => c.OwnerId == f.Id);
            if (clock is null || clock.IsFull || clock.Frozen) continue;
            var r = new FactionTurnResult { FactionId = f.Id, ClockId = clock.Id, Dc = Config.FactionTurnDc };
            if (clock.AdvancesOn.Contains(ClockTriggers.DayPasses))
            {
                r.Outcome = "advance";
                r.Delta = 1;
                r.Tick = Tick(s, clock, 1, $"day {day} passed", eventId);
                r.Text = $"{f.Name}: a day passes and their plan moves ({clock.Filled}/{clock.Segments}).";
                results.Add(r);
                if (clock.IsFull) continue;
                r = new FactionTurnResult { FactionId = f.Id, ClockId = clock.Id, Dc = Config.FactionTurnDc };
            }
            if (!clock.AdvancesOn.Contains(ClockTriggers.FactionTurn)) continue;
            r.Roll = rng.Die(20);
            r.Modifier = Math.Min(3, f.Resources.Count) - d.PartyPressure.GetValueOrDefault(f.Id);
            int total = r.Roll + r.Modifier;
            if (r.Roll == 1 || total <= Config.FactionTurnDc - 8)
            {
                r.Outcome = "setback";
                r.Delta = clock.Filled > 0 ? -1 : 0;
                if (r.Delta != 0) r.Tick = Tick(s, clock, -1, $"faction turn day {day}: setback (rolled {r.Roll}{r.Modifier:+0;-0;+0})", eventId);
                r.Text = $"{f.Name} suffers a setback ({clock.Filled}/{clock.Segments}).";
            }
            else if (total >= Config.FactionTurnDc)
            {
                r.Outcome = r.Roll == 20 ? "word_spreads" : "advance";
                r.Delta = 1;
                r.Tick = Tick(s, clock, 1, $"faction turn day {day}: advance (rolled {r.Roll}{r.Modifier:+0;-0;+0})", eventId);
                r.Text = r.Roll == 20
                    ? $"{f.Name} advances openly; word of it spreads ({clock.Filled}/{clock.Segments})."
                    : $"{f.Name} advances its plan ({clock.Filled}/{clock.Segments}).";
            }
            else
            {
                r.Outcome = "stall";
                r.Text = $"{f.Name} makes no headway today.";
            }
            results.Add(r);
        }
        d.PartyPressure.Clear();
        return results;
    }

    // ---- interruptions ---------------------------------------------------------------------------------

    /// <summary>Whether the DM may speak first for this trigger, under the per-scene budget.</summary>
    public InterruptDecision MayInterrupt(StoryState s, string trigger)
    {
        var d = s.Drama;
        var decision = new InterruptDecision { Trigger = trigger };
        if (Array.IndexOf(InterruptTriggers.Priority, trigger) < 0) { decision.Reason = "unknown trigger"; return decision; }
        if (trigger is InterruptTriggers.Portent or InterruptTriggers.PromiseDue)
        {
            decision.Allowed = true;
            decision.Reason = "portents and due promises ignore the budget";
            return decision;
        }
        if (trigger == InterruptTriggers.IdleNudge)
        {
            decision.Strength = "soft";
            if (d.Phase == TensionPhase.Relax) decision.Reason = "relax phase: let the quiet be";
            else if (d.IdleTurns < Config.IdleTurnsBeforeNudge) decision.Reason = $"idle for {d.IdleTurns} of {Config.IdleTurnsBeforeNudge} turns";
            else if (d.Turn - d.LastInterruptTurn < Config.MinTurnsBetweenInterrupts) decision.Reason = "too soon after the last interruption";
            else { decision.Allowed = true; decision.Reason = "player idle or circling"; }
            return decision;
        }
        if (d.Phase == TensionPhase.Peak) decision.Reason = "peak phase: no new interruptions";
        else if (d.Phase == TensionPhase.Relax && trigger != InterruptTriggers.Perception) decision.Reason = "relax phase: companion remarks only";
        else if (d.HardInterruptsThisScene >= Config.MaxHardInterruptsPerScene) decision.Reason = $"already {d.HardInterruptsThisScene} hard interruption(s) this scene";
        else if (d.Turn - d.LastInterruptTurn < Config.MinTurnsBetweenInterrupts) decision.Reason = $"only {d.Turn - d.LastInterruptTurn} turn(s) since the last interruption";
        else { decision.Allowed = true; decision.Reason = "within budget"; }
        return decision;
    }

    /// <summary>Picks the highest-priority trigger that is allowed right now, or null.</summary>
    public InterruptDecision? ChooseInterrupt(StoryState s, IEnumerable<string> triggers)
    {
        var set = new HashSet<string>(triggers);
        foreach (var t in InterruptTriggers.Priority)
        {
            if (!set.Contains(t)) continue;
            var decision = MayInterrupt(s, t);
            if (decision.Allowed) return decision;
        }
        return null;
    }

    public void RecordInterrupt(StoryState s, InterruptDecision decision)
    {
        if (!decision.Allowed) return;
        s.Drama.LastInterruptTurn = s.Drama.Turn;
        s.Drama.IdleTurns = 0;
        if (decision.Strength == "hard" && decision.Trigger is not (InterruptTriggers.Portent or InterruptTriggers.PromiseDue)) s.Drama.HardInterruptsThisScene++;
    }

    // ---- companions ------------------------------------------------------------------------------------

    private bool CompanionMaySpeak(DramaState d, string companionId, bool combatBark)
    {
        if (d.LastInterjectionTurn == d.Turn) return false;                                  // one per turn
        if (d.Phase == TensionPhase.Peak && !combatBark) return false;                       // peak belongs to the action
        return d.Turn - d.CompanionLastSpoke.GetValueOrDefault(companionId, -100) >= Config.CompanionCooldownTurns;
    }

    /// <summary>
    /// A witnessed act: every companion present stores their memory of it and judges it against their values;
    /// the one who feels most strongly speaks, if cooldowns allow. The engine decides that they speak and with
    /// what stance; a model writes the line. Companions who were not there remember nothing.
    /// </summary>
    public Interjection? OnAct(StoryState s, ActRecord act)
    {
        Interjection? best = null;
        int bestScore = 0;
        foreach (var c in s.Relationships.Companions.OrderBy(c => c.NpcId, StringComparer.Ordinal))
        {
            if (!c.InParty || c.Observe(act) is null) continue;
            var j = c.Judge(act.Tags);
            if (j.Stance == Stance.Silent || !CompanionMaySpeak(s.Drama, c.NpcId, false)) continue;
            int score = Math.Abs(j.Score) + (j.LineCrossed ? 10 : 0);
            if (score <= bestScore) continue;
            bestScore = score;
            best = new Interjection
            {
                CompanionId = c.NpcId, TriggerKind = InterjectionTriggers.Values, Stance = j.Stance, EventId = act.EventId, ValueIds = j.ValueIds,
                About = act.Summary, AllowedDeltas = j.AllowedDeltas, Escalates = j.LineCrossed,
            };
        }
        return Commit(s, best);
    }

    /// <summary>
    /// A situation that touches a companion's fears, expertise or bonds (an arcane puzzle with the scholar
    /// present; a thread tied to their hook), or a combat bark / idle nudge. <paramref name="topic"/> is free
    /// text matched by word overlap against the companion's lists.
    /// </summary>
    public Interjection? OnTopic(StoryState s, string triggerKind, string topic, IEnumerable<string> presentCompanions, string? eventId = null)
    {
        var present = new HashSet<string>(presentCompanions);
        var topicSet = TextNorm.ContentSet(topic);
        bool bark = triggerKind == InterjectionTriggers.CombatBark;
        Interjection? best = null;
        int bestScore = 0;
        foreach (var c in s.Relationships.Companions.OrderBy(c => c.NpcId, StringComparer.Ordinal))
        {
            if (!c.InParty || !present.Contains(c.NpcId) || !CompanionMaySpeak(s.Drama, c.NpcId, bark)) continue;
            var list = triggerKind switch
            {
                InterjectionTriggers.Fears => c.Fears, InterjectionTriggers.Expertise => c.Expertise, InterjectionTriggers.Bonds => c.Bonds, _ => null,
            };
            int score;
            if (list is null) score = 1 + (s.Drama.Turn - s.Drama.CompanionLastSpoke.GetValueOrDefault(c.NpcId, -100)) / 100;   // bark / nudge: whoever has been quiet longest
            else score = list.Sum(item => TextNorm.ContentSet(item).Count(topicSet.Contains));
            if (score <= bestScore) continue;
            bestScore = score;
            best = new Interjection
            {
                CompanionId = c.NpcId, TriggerKind = triggerKind, EventId = eventId, About = topic,
                Stance = triggerKind switch
                {
                    InterjectionTriggers.Fears => Stance.Warn, InterjectionTriggers.Expertise => Stance.OfferHelp, InterjectionTriggers.Bonds => Stance.Warn,
                    InterjectionTriggers.IdleNudge => Stance.OfferHelp, _ => Stance.Joke,
                },
            };
        }
        return Commit(s, best);
    }

    private static Interjection? Commit(StoryState s, Interjection? i)
    {
        if (i is null) return null;
        s.Drama.LastInterjectionTurn = s.Drama.Turn;
        s.Drama.CompanionLastSpoke[i.CompanionId] = s.Drama.Turn;
        return i;
    }

    // ---- the note ----------------------------------------------------------------------------------------

    /// <summary>Summarises the drama state for the prompt. Pure: calling it twice gives the same note.</summary>
    public DirectorNote BuildNote(StoryState s, Interjection? interjection = null)
    {
        var d = s.Drama;
        var note = new DirectorNote
        {
            Phase = d.Phase, Tension = d.Tension, TurnsInPhase = d.TurnsInPhase, ChaosFactor = d.ChaosFactor, ScenesPlayed = d.ScenesPlayed,
            TargetScenes = new[] { Config.TargetScenesMin, Config.TargetScenesMax }, RandomEvent = d.PendingSeed, Interjection = interjection,
        };
        foreach (var c in s.Trackers.Clocks)
            foreach (var (segment, text) in c.PendingPortents())
                note.PendingPortents.Add(new QueuedPortent { ClockId = c.Id, Segment = segment, Text = text });
        var nearest = s.Trackers.Clocks.Where(c => !c.IsFull && !c.Frozen && c.NextPortent is not null)
            .OrderByDescending(c => (double)c.Filled / c.Segments).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        if (nearest is not null && d.Phase != TensionPhase.Peak)
        {
            note.Foreshadow = new QueuedPortent { ClockId = nearest.Id, Segment = nearest.Filled + 1, Text = nearest.NextPortent! };
            if (s.Transcript.AlreadyTold(nearest.NextPortent!) is { } told) note.ForeshadowTold = (told.Kind == "npc" ? told.Speaker + ": " : "") + (told.Text.Length > 240 ? told.Text[..240] + "…" : told.Text);
        }
        note.StaleThreads = s.Trackers.Threads.Where(t => t.IsOpen && (t.Status == ThreadStatus.Dormant || s.Scene.Number - t.LastTouchedScene >= Config.DormantAfterScenes))
            .OrderBy(t => t.LastTouchedScene).Select(t => t.Id).ToList();
        note.DuePromises = s.Trackers.DuePromises(s.Scene.WorldMinutes).Select(p => p.Id).ToList();
        note.EndingsSatisfied = s.SatisfiedEndings().Select(e => e.Id).ToList();

        note.LooseEnds = s.Trackers.OpenLooseEnds().Select(t => new LooseEndNote { Id = t.Id, Title = t.Title, AgeTurns = Math.Max(0, d.Turn - t.LastTouchedTurn), Comes = t.Comes }).ToList();

        note.Allow = d.Phase switch
        {
            TensionPhase.BuildUp => new NoteAllowances { NewThreat = true, Interrupt = "hard", FloatingClue = true },
            TensionPhase.Peak when d.ForcedPeak && !d.InCombat => new NoteAllowances { NewThreat = d.TurnsInPhase == 0, Interrupt = "none", FloatingClue = false },
            TensionPhase.Peak => new NoteAllowances { NewThreat = false, Interrupt = "none", FloatingClue = false },
            TensionPhase.Fade => new NoteAllowances { NewThreat = false, Interrupt = "soft", FloatingClue = true },
            _ => new NoteAllowances { NewThreat = false, Interrupt = "companion_only", FloatingClue = true },
        };

        bool cluesLeft = s.Bible.Clues.Any(c => c.Floating && !s.CluesUsed.Contains(c.Id) && !(s.Trackers.Secret(c.Reveals)?.Revealed ?? false));
        if (note.EndingsSatisfied.Count > 0)
        {
            note.BeatDue = "climax";
            note.Note = "An ending predicate holds. Bring the adventure to its close from what the party actually did; do not script a new twist.";
        }
        else if (note.RandomEvent is not null)
        {
            note.BeatDue = "random_event";
            note.Note = "Open this scene through the required random event below. Make it fit canon; it must not resolve the party's problems for them.";
            if (RipeSecret(s) is { } near)
            {
                var concerned = near.PointsTo.Where(id => Ids.Is(id, Ids.Npc) && s.Facts.LiveValue(id, Predicates.Status) != "dead").Select(id => $"{s.Register.NameOf(id)} [{id}]").ToList();
                note.Note += $" The party is one step from a secret [{near.Id}]: {near.Text} Let the event come out of that matter{(concerned.Count > 0 ? $", or fall on someone concerned in it ({string.Join(", ", concerned)})" : "")}, so that it leads towards the truth instead of away from it. Do not tell the secret here, and bring in no stranger with a trouble of their own.";
            }
        }
        else if (note.PendingPortents.Count > 0 && d.Phase != TensionPhase.Peak)
        {
            note.BeatDue = "deliver_portent";
            note.Note = "The world moved while the party was busy. Let them perceive the portent below at the first natural opening.";
        }
        else if (note.DuePromises.Count > 0)
        {
            note.BeatDue = "promise_due";
            note.Note = "A promise has come due. Someone keeps it, breaks it, or asks after it — now.";
        }
        else if (d.Phase != TensionPhase.Peak && Claimable(s) is { } owed)
        {
            string who = s.Register.NameOf(owed.To);
            note.PayOffId = owed.Id;
            note.BeatDue = "promise_owed";
            note.Note = $"The protagonist gave {who} [{owed.To}] their word and has let it lie: {owed.Terms} [{owed.Id}]. {who} is here and has not forgotten: in answering the player, {who} claims it, in their own way and once, or acts as somebody left waiting would. If its moment has not come yet, a short reminder is enough. When it is kept, broken or let go, record it with resolve_promise.";
        }
        else if (d.Phase != TensionPhase.Peak && ClueDue(s) is { } find)
        {
            note.BeatDue = "surface_clue";
            note.ClueDueId = find.Id;
            note.Note = find.Note;
        }
        else if (d.Phase != TensionPhase.Peak && Unspoken(s) is { } silent)
        {
            note.PayOffId = silent.Id;
            note.BeatDue = "return_to_thread";
            note.Note = $"Nobody has spoken of this for {d.Turn - Math.Max(silent.LastToldTurn, silent.LastTouchedTurn)} turns, and it is what the party is here for: {silent.Title} [{silent.Id}]. In answering the player, let someone or something in this scene bring it up, with what it costs that time is passing. A line is enough; do not steer the player.";
        }
        else if (d.Phase != TensionPhase.Peak && PayOffDue(s, note) is { } due)
        {
            note.PayOffId = due.Id;
            note.BeatDue = "pay_off";
            note.Note = due.Comes.Length > 0
                ? $"The protagonist did something that the world has not answered yet: {due.Title} [{due.Id}]. Likely: {due.Comes}. Let it land now, as far as this scene allows: somebody acts on it, comes about it or has already drawn the consequence, and the player sees or hears that; a mere mention is not enough. When it has landed, put its id in `settled`. Open nothing new."
                : $"A loose end is owed: {due.Title} [{due.Id}]. Bring it back now — let it turn out to matter, or lay it to rest in plain sight — and record it with advance_thread or close_thread. Open nothing new.";
        }
        else
        {
            switch (d.Phase)
            {
                case TensionPhase.BuildUp when note.StaleThreads.Count > 0 && d.Tension < 50:
                    note.BeatDue = "return_to_thread";
                    note.Note = "A thread has gone quiet. Return to it or let its consequence land; do not open a new one.";
                    break;
                case TensionPhase.BuildUp:
                    note.BeatDue = "raise_stakes";
                    note.Note = "Build pressure: a complication, a cost, a deadline made visible. Foreshadow the next portent rather than springing it.";
                    break;
                case TensionPhase.Peak when d.ForcedPeak && !d.InCombat:
                    // Measured without this: six turns told "this is the peak, nothing new" while the player chatted.
                    note.BeatDue = "turning_point";
                    note.Note = d.TurnsInPhase == 0
                        ? "It has been quiet long enough: something happens now. After answering the player, let someone who wants something take a step they cannot take back, in front of the party: a theft, an accusation, a flight, a door barred, a truth blurted out. It must follow from what this person already wants, change what the party can do next, and leave the answer to the player."
                        : "Follow through on what has just happened: who reacts, what it costs, what is now different. Nothing new.";
                    break;
                case TensionPhase.Peak:
                    note.BeatDue = "climax";
                    note.Note = "This is the peak. Keep it tight and consequential; no new threads, no side remarks, no fresh threats.";
                    break;
                case TensionPhase.Fade:
                    note.BeatDue = "breather";
                    note.Note = "Let the pressure drain. Show consequences of what just happened; answer questions; no new threats.";
                    break;
                default:
                    note.BeatDue = cluesLeft && d.ScenesPlayed >= 1 ? "surface_clue" : "quiet_beat";
                    note.Note = cluesLeft && d.ScenesPlayed >= 1
                        ? "No new threats. A quiet character beat, and a clue may surface naturally."
                        : "No new threats this turn. Offer a quiet character beat or let a companion speak.";
                    break;
            }
        }
        if (note.BeatDue is "raise_stakes" or "breather" or "surface_clue" or "quiet_beat")
        {
            var options = Textures.Where(t => t.Allowed(note.Allow, d.Phase)).ToList();
            // Two turns per texture; the scene count shifts the cycle so every scene does not start alike.
            var pick = options[(d.Turn / 2 + d.ScenesPlayed * 2) % options.Count];
            note.Texture = pick.Id;
            note.TextureHint = pick.Hint;
        }
        return note;
    }

    /// <summary>After this many turns without a find, the director names one; asked for in vain, it waits before asking again.</summary>
    public const int ClueDueAfterTurns = 8, ClueRestTurns = 4;
    /// <summary>Clues found after which a secret is ripe to come out, and the shorter wait for it: the party has earned it.</summary>
    public const int CluesForReveal = 2, RevealDueAfterTurns = 4;

    private static bool Here(StoryState s, Bible.BibleClue c) => c.Anchors.Contains(s.Scene.LocationId) || c.Anchors.Any(s.Scene.Present.Contains);
    private static int Found(StoryState s, string secret) => s.Trackers.Secret(secret)?.CluesPlanted.Count ?? 0;

    /// <summary>The untold secret the party holds most clues to, if they hold enough and it can come within reach here.</summary>
    private static Bible.BibleSecret? RipeSecret(StoryState s)
    {
        string? ripe = s.Bible.Clues.Where(c => s.Trackers.Secret(c.Reveals) is { Revealed: false } && (Here(s, c) || c.Floating)).Select(c => c.Reveals).Distinct()
            .Where(id => Found(s, id) >= CluesForReveal).OrderByDescending(id => Found(s, id)).ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault();
        return ripe is null ? null : s.Bible.Secrets.FirstOrDefault(x => x.Id == ripe);
    }

    /// <summary>
    /// What the party should be able to find now. Measured without this: one to three clues in forty turns and hardly a
    /// secret, so adventures never turned. A secret the party has two clues to comes out; otherwise the next clue that
    /// can be had here is named, first for the secret they already know most about.
    /// </summary>
    private static (string Id, string Note)? ClueDue(StoryState s)
    {
        var d = s.Drama;
        int dry = d.Turn - d.LastDiscoveryTurn;
        if (dry < RevealDueAfterTurns || (d.ClueAskedTurn > 0 && d.Turn - d.ClueAskedTurn < ClueRestTurns)) return null;
        var open = s.Bible.Clues.Where(c => s.Trackers.Secret(c.Reveals) is { Revealed: false }).ToList();
        if (RipeSecret(s) is { } secret)
        {
            var knowers = secret.PointsTo.Where(id => Ids.Is(id, Ids.Npc) && s.Scene.Present.Contains(id)).Select(id => $"{s.Register.NameOf(id)} [{id}]").ToList();
            // Nobody here can tell it: say who could and where they are, so that a player may choose to go.
            var elsewhere = secret.PointsTo.Where(id => Ids.Is(id, Ids.Npc) && !s.Scene.Present.Contains(id) && s.Facts.LiveValue(id, Predicates.Status) != "dead")
                .Select(id => (Id: id, At: s.Facts.LiveTruth(id, Predicates.LocatedAt)?.Object)).Where(x => x.At is not null)
                .Select(x => $"{s.Register.NameOf(x.Id)} [{x.Id}] {(x.At == s.Scene.LocationId ? "close by, out of this scene, and free to walk in" : "at " + s.Register.NameOf(x.At!))}").ToList();
            return (secret.Id, $"The party holds enough clues to learn this secret [{secret.Id}]: {secret.Text} How it comes out: {(secret.RevealConditions.Length > 0 ? secret.RevealConditions : "someone who knows admits it, or the evidence says it.")} Bring that within reach in this scene: the person who knows is shaken, the proof lies where the player can take it, someone lets half of it slip.{(knowers.Count > 0 ? $" Here and concerned in it: {string.Join(", ", knowers)}; have one of them speak up, even if the player is busy with somebody else." : elsewhere.Count > 0 ? $" Nobody here can tell it. Those who could: {string.Join(", ", elsewhere)}. Let someone here say in plain words, as their own remark, that one of them is the person to ask and where to find them (or, if close by, let them come over); what the player does with it is their choice." : "")} If the player's action reaches it, it comes out plainly, now, and is recorded with reveal_secret. They have earned it: a roll may decide what it costs, never whether it comes out, so if there is a check, reveal it on failure too, at a price. Do not recite it unasked.");
        }
        if (dry < ClueDueAfterTurns) return null;
        var next = open.Where(c => !s.CluesUsed.Contains(c.Id) && (Here(s, c) || c.Floating))
            .OrderByDescending(c => Found(s, c.Reveals)).ThenByDescending(c => Here(s, c)).ThenByDescending(c => s.Trackers.Secret(c.Reveals)!.Importance).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        return next is null ? null : (next.Id, $"The party has found nothing for a while. In answering what the player does, let them come across this clue: {next.Form} [{next.Id}] (points to [{next.Reveals}]). Show it, do not explain it, and record it with plant_clue. No new threats.");
    }

    /// <summary>The protagonist's word, given to somebody present without a day for it, is asked after when it has lain this many turns, and rests as long again.</summary>
    public const int PromiseClaimedAfterTurns = 5, PromiseRestTurns = 10, PromiseAskedAtMost = 2;

    private static Promise? Claimable(StoryState s) => s.Trackers.OpenPromises()
        .Where(p => (Ids.Is(p.By, Ids.Pc) || p.By == Ids.Party) && Ids.Is(p.To, Ids.Npc) && s.Scene.Present.Contains(p.To) && p.Due.WorldMinutes is null && p.Due.ClockId is null
            && s.Facts.LiveValue(p.To, Predicates.Status) != "dead" && p.SinceTurn > 0 && s.Drama.Turn - p.SinceTurn >= PromiseClaimedAfterTurns
            && p.AskedTimes < PromiseAskedAtMost && (p.AskedTurn == 0 || s.Drama.Turn - p.AskedTurn >= PromiseRestTurns))
        .OrderBy(p => p.SinceTurn).ThenBy(p => p.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>A purpose the party knows of that nobody has mentioned for this long is brought up again.</summary>
    public const int UnspokenAfterTurns = 10;

    /// <summary>
    /// The thread the table has forgotten: open, known to the party, not a loose end, and out of every sentence told for
    /// <see cref="UnspokenAfterTurns"/> turns. The oldest silence first; asked for, it rests like a loose end.
    /// </summary>
    private static StoryThread? Unspoken(StoryState s) => s.Trackers.Threads
        .Where(t => t.IsOpen && t.KnownToParty && !t.IsLooseEnd && s.Drama.Turn - Math.Max(t.LastToldTurn, t.LastTouchedTurn) >= UnspokenAfterTurns
            && (t.AskedTurn == 0 || s.Drama.Turn - t.AskedTurn >= LooseEndRestTurns))
        .OrderBy(t => Math.Max(t.LastToldTurn, t.LastTouchedTurn)).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault();

    /// <summary>A loose end is due when three or more are open, or the oldest has waited this long.</summary>
    public const int LooseEndDueAfterTurns = 7;

    /// <summary>A loose end asked for and brought back without an end is left alone this long: asked for every turn, it becomes a refrain.</summary>
    public const int LooseEndRestTurns = 6;

    /// <summary>Something the protagonist did is due this many turns after it was noted.</summary>
    public const int OwnDoingDueAfterTurns = 2;

    private static LooseEndNote? PayOffDue(StoryState s, DirectorNote note)
    {
        // What the protagonist did comes back sooner, and before what was only shown.
        if (note.LooseEnds.FirstOrDefault(l => l.Comes.Length > 0 && l.AgeTurns >= OwnDoingDueAfterTurns && s.Trackers.Thread(l.Id) is { } t && (t.AskedTurn == 0 || s.Drama.Turn - t.AskedTurn >= LooseEndRestTurns)) is { } own) return own;
        if (note.LooseEnds.Count == 0 || (note.LooseEnds.Count < 3 && note.LooseEnds[0].AgeTurns < LooseEndDueAfterTurns)) return null;
        return note.LooseEnds.FirstOrDefault(l => s.Trackers.Thread(l.Id) is { } t && (t.AskedTurn == 0 || s.Drama.Turn - t.AskedTurn >= LooseEndRestTurns));
    }

    private sealed record TextureKind(string Id, string Hint, Func<NoteAllowances, TensionPhase, bool> Allowed);

    private static readonly TextureKind[] Textures =
    {
        new("reveal", "something already in play shows a new side: a fact comes out, a motive, a connection the party can use.", (_, _) => true),
        new("complication", "what the party is doing meets a snag that comes from someone's goal, not from bad luck.", (_, p) => p != TensionPhase.Fade),
        new("character", "a quiet human moment: someone here shows who they are, in a gesture or one unguarded line, with nothing at stake.", (_, _) => true),
        new("humour", "let something be funny in the fiction: a deadpan remark, a small indignity, a misunderstanding. One touch, not a routine.", (_, _) => true),
        new("danger", "let a real risk come close enough to be felt, without springing it.", (a, _) => a.NewThreat),
        new("choice", "put two things the protagonist wants at odds, and let the scene wait on which they take. Do not list options.", (_, p) => p != TensionPhase.Fade),
    };
}
