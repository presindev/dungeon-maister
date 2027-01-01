using Dm.Core.Common;
using Dm.Core.Story;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Tests.Story.Drama;

public class DramaManagerTests
{
    private readonly StoryState _s = Sample.State();
    private readonly DramaManager _dm = new(null, Sample.Tables);

    private static Rng Rng(string seed) => Dm.Core.Common.Rng.FromSeed(seed, RngStreams.Oracle);

    // ---- tension and phases ------------------------------------------------------------------------------

    [Fact]
    public void A_new_campaign_starts_in_build_up()
    {
        Assert.Equal(TensionPhase.BuildUp, _s.Drama.Phase);
        Assert.Equal(20, _s.Drama.Tension);
        Assert.Equal(5, _s.Drama.ChaosFactor);
    }

    [Theory]
    [InlineData(SignalKind.CombatStarted, 15)]
    [InlineData(SignalKind.PcDowned, 25)]
    [InlineData(SignalKind.CheckFailed, 6)]
    [InlineData(SignalKind.LongRest, -35)]
    [InlineData(SignalKind.ThreatRemoved, -15)]
    [InlineData(SignalKind.PlayerIdle, 0)]
    public void Signals_move_tension_by_fixed_amounts(SignalKind kind, int delta) =>
        Assert.Equal(delta, _dm.TensionDelta(DramaSignal.Of(kind), new DramaState()));

    [Fact]
    public void Damage_and_time_scale_with_magnitude_and_tension_is_clamped()
    {
        Assert.Equal(30, _dm.TensionDelta(DramaSignal.Of(SignalKind.DamageTaken, 0.5), _s.Drama));
        Assert.Equal(6, _dm.TensionDelta(DramaSignal.Of(SignalKind.DamageTaken, 0.1), _s.Drama));
        Assert.Equal(-4, _dm.TensionDelta(DramaSignal.Of(SignalKind.TimePassed, minutes: 120), _s.Drama));
        for (int i = 0; i < 10; i++) _dm.Observe(_s, DramaSignal.Of(SignalKind.PcDowned));
        Assert.Equal(100, _s.Drama.Tension);
        for (int i = 0; i < 10; i++) _dm.Observe(_s, DramaSignal.Of(SignalKind.LongRest));
        Assert.Equal(0, _s.Drama.Tension);
    }

    [Fact]
    public void The_phase_machine_walks_build_up_peak_fade_relax_build_up()
    {
        var d = _s.Drama;
        var seen = new List<TensionPhase> { d.Phase };
        _dm.Observe(_s, DramaSignal.Of(SignalKind.CombatStarted));
        _dm.Observe(_s, DramaSignal.Of(SignalKind.DamageTaken, 0.5));
        _dm.Observe(_s, DramaSignal.Of(SignalKind.PcDowned));
        Assert.False(_dm.EndTurn(_s));                                   // tension is high but build-up has a minimum length
        Assert.True(_dm.EndTurn(_s));
        Assert.Equal(TensionPhase.Peak, d.Phase);
        Assert.Equal(0, d.TurnsInPhase);

        Assert.False(_dm.EndTurn(_s));                                   // still fighting: the peak holds
        _dm.Observe(_s, DramaSignal.Of(SignalKind.CombatEnded));
        _dm.Observe(_s, DramaSignal.Of(SignalKind.ThreatRemoved));
        _dm.Observe(_s, DramaSignal.Of(SignalKind.ThreatRemoved));
        Assert.True(_dm.EndTurn(_s));
        Assert.Equal(TensionPhase.Fade, d.Phase);

        int guard = 0;
        while (d.Phase == TensionPhase.Fade && guard++ < 10) _dm.EndTurn(_s);
        Assert.Equal(TensionPhase.Relax, d.Phase);
        Assert.True(d.Tension <= _dm.Config.RelaxBelow);

        guard = 0;
        while (d.Phase == TensionPhase.Relax && guard++ < 20) _dm.EndTurn(_s);
        Assert.Equal(TensionPhase.BuildUp, d.Phase);
        Assert.True(guard >= _dm.Config.MinRelaxTurns);                  // the breather is not skipped
    }

    [Fact]
    public void Build_up_cannot_last_forever()
    {
        for (int i = 0; i < _dm.Config.MaxBuildUpTurns; i++)
        {
            _dm.Observe(_s, DramaSignal.Of(SignalKind.ShortRest));       // the party keeps defusing everything
            _dm.EndTurn(_s);
        }
        Assert.Equal(TensionPhase.Peak, _s.Drama.Phase);
        Assert.Equal(_dm.Config.PeakThreshold, _s.Drama.Tension);

        // Nothing led up to it, so the DM is told to make something happen, once, and the peak is short.
        var note = _dm.BuildNote(_s);
        Assert.Equal("turning_point", note.BeatDue);
        Assert.True(note.Allow.NewThreat);
        _dm.EndTurn(_s);
        Assert.False(_dm.BuildNote(_s).Allow.NewThreat);
        for (int i = 1; i < _dm.Config.MaxForcedPeakTurns; i++) _dm.EndTurn(_s);
        Assert.Equal(TensionPhase.Fade, _s.Drama.Phase);
        Assert.False(_s.Drama.ForcedPeak);
    }

    [Fact]
    public void Peak_does_not_end_during_combat_but_ends_after_its_maximum_otherwise()
    {
        var d = _s.Drama;
        d.Phase = TensionPhase.Peak; d.Tension = 90; d.InCombat = true;
        for (int i = 0; i < 12; i++) Assert.False(_dm.EndTurn(_s));
        d.InCombat = false;
        Assert.True(_dm.EndTurn(_s));
        Assert.Equal(TensionPhase.Fade, d.Phase);
    }

    [Fact]
    public void A_shock_during_fade_or_relax_returns_to_peak()
    {
        var d = _s.Drama;
        d.Phase = TensionPhase.Relax; d.Tension = 20;
        _dm.Observe(_s, DramaSignal.Of(SignalKind.CombatStarted));
        _dm.Observe(_s, DramaSignal.Of(SignalKind.PcDowned));
        _dm.Observe(_s, DramaSignal.Of(SignalKind.DamageTaken, 1));
        Assert.True(_dm.EndTurn(_s));
        Assert.Equal(TensionPhase.Peak, d.Phase);
    }

    [Fact]
    public void Phase_runs_are_deterministic_for_the_same_signals()
    {
        string Run()
        {
            var s = Sample.State();
            var dm = new DramaManager(null, Sample.Tables);
            var kinds = new[] { SignalKind.CheckFailed, SignalKind.CombatStarted, SignalKind.DamageTaken, SignalKind.CombatEnded, SignalKind.ShortRest, SignalKind.Discovery };
            var log = new List<string>();
            for (int i = 0; i < 30; i++)
            {
                dm.Observe(s, DramaSignal.Of(kinds[i % kinds.Length], 0.3));
                dm.EndTurn(s);
                log.Add($"{s.Drama.Phase}:{s.Drama.Tension}");
            }
            return string.Join(",", log);
        }
        Assert.Equal(Run(), Run());
    }

    // ---- chaos and the scene check ---------------------------------------------------------------------

    [Fact]
    public void Chaos_rises_when_the_party_loses_control_and_is_bounded()
    {
        _dm.EndScene(_s, partyInControl: false, "ev:1");
        Assert.Equal(6, _s.Drama.ChaosFactor);
        for (int i = 0; i < 10; i++) _dm.EndScene(_s, false, "ev:1");
        Assert.Equal(9, _s.Drama.ChaosFactor);
        for (int i = 0; i < 20; i++) _dm.EndScene(_s, true, "ev:1");
        Assert.Equal(1, _s.Drama.ChaosFactor);
        Assert.Equal(31, _s.Drama.ScenesPlayed);
    }

    [Fact]
    public void Scene_check_is_deterministic_by_seed_and_follows_the_roll()
    {
        for (int i = 0; i < 40; i++)
        {
            var a = _dm.StartScene(Sample.State(), Rng("scene-" + i));
            var b = _dm.StartScene(Sample.State(), Rng("scene-" + i));
            Assert.Equal(Json.Serialize(a), Json.Serialize(b));
            Assert.InRange(a.Roll, 1, 10);
            string expected = a.Roll > 5 ? "expected" : a.Roll % 2 == 1 ? "altered" : "interrupt";
            Assert.Equal(expected, a.Result);
            Assert.Equal(a.Result != "expected", a.Seed is not null);
        }
    }

    [Fact]
    public void Scene_checks_vary_across_seeds_and_higher_chaos_means_more_surprises()
    {
        int Surprises(int chaos)
        {
            int n = 0;
            for (int i = 0; i < 200; i++)
            {
                var s = Sample.State();
                s.Drama.ChaosFactor = chaos;
                if (_dm.StartScene(s, Rng("c-" + i)).Result != "expected") n++;
            }
            return n;
        }
        int low = Surprises(2), mid = Surprises(5), high = Surprises(8);
        Assert.True(low < mid && mid < high, $"{low} {mid} {high}");
        Assert.InRange(mid, 70, 130);
    }

    [Fact]
    public void A_random_event_seed_has_a_focus_a_spark_and_a_target_from_live_state()
    {
        var foci = new HashSet<string>();
        for (int i = 0; i < 120; i++)
        {
            var seed = _dm.DrawSeed(_s, Rng("seed-" + i), "altered");
            foci.Add(seed.Focus);
            Assert.Contains(seed.Focus, EventFocusIds.All);
            Assert.False(string.IsNullOrWhiteSpace(seed.Spark.Action));
            Assert.False(string.IsNullOrWhiteSpace(seed.Spark.Subject));
            if (seed.NpcId is not null) Assert.True(_s.Register.Contains(seed.NpcId) && _s.IsAlive(seed.NpcId));
            if (seed.ThreadId is not null) Assert.True(_s.Trackers.Thread(seed.ThreadId)!.IsOpen);
            if (seed.FactionId is not null) Assert.NotNull(_s.Bible.Faction(seed.FactionId));
            if (seed.Focus == EventFocusIds.CompanionMoment) Assert.Null(seed.NpcId);     // nobody has joined the party yet
        }
        Assert.True(foci.Count >= 8, string.Join(",", foci));
    }

    [Fact]
    public void Nobody_left_behind_a_moment_ago_is_drawn_to_turn_up_in_the_next_place()
    {
        string left = _s.Register.OfKind(EntityKinds.Npc).First(e => _s.IsAlive(e.Id)).Id;
        _s.BeginScene("loc:town", new[] { "pc:juno", left }, 600, 10, "ev:1");
        _s.BeginScene("loc:causeway", new[] { "pc:juno" }, 605, 20, "ev:2");
        Assert.Equal(new[] { left }, _s.Scene.LeftBehind);
        for (int i = 0; i < 200; i++) Assert.NotEqual(left, _dm.DrawSeed(_s, Rng("left-" + i), "interrupt").NpcId);
        _s.BeginScene("loc:town", new[] { "pc:juno" }, 900, 30, "ev:3");
        Assert.Empty(_s.Scene.LeftBehind);   // hours later anybody may have come
    }

    [Fact]
    public void A_pending_seed_goes_into_the_director_note_as_required_and_is_cleared_at_scene_end()
    {
        _s.Drama.ChaosFactor = 9;
        Rng rng = Rng("x");
        SceneCheckResult check;
        int n = 0;
        do { check = _dm.StartScene(_s, Rng("need-surprise-" + n++)); } while (check.Seed is null);
        var note = _dm.BuildNote(_s);
        Assert.Equal("random_event", note.BeatDue);
        Assert.Contains("REQUIRED random event (" + check.Result + ")", note.Render());
        Assert.Contains(check.Seed!.Spark.Action, note.Render());
        _dm.EndScene(_s, true, "ev:9");
        Assert.Null(_dm.BuildNote(_s).RandomEvent);
        _ = rng;
    }

    // ---- clocks ----------------------------------------------------------------------------------------

    [Fact]
    public void A_failed_roll_against_a_faction_ticks_its_clock_and_queues_the_portent()
    {
        var ticks = _dm.Observe(_s, DramaSignal.Of(SignalKind.CheckFailed, factionId: "fac:board", eventId: "ev:0042"));
        var tick = Assert.Single(ticks);
        Assert.Equal("clk:board_cut", tick.ClockId);
        Assert.Equal(2, _s.Trackers.Clock("clk:board_cut")!.Filled);
        Assert.Equal("ev:0042", _s.Trackers.Clock("clk:board_cut")!.History[^1].EventId);
        var queued = Assert.Single(_s.Drama.QueuedPortents);
        Assert.Equal(2, queued.Segment);
        Assert.Equal(0, _s.Trackers.Clock("clk:pans_rising")!.Filled);       // the other faction is untouched
    }

    [Fact]
    public void Triggers_a_clock_does_not_declare_do_nothing()
    {
        Assert.Empty(_dm.OnTrigger(_s, ClockTriggers.LongRest, null, "ev:1", "rest"));
        Assert.Empty(_dm.Observe(_s, DramaSignal.Of(SignalKind.CheckSucceeded, factionId: "fac:board")));
        Assert.Equal(1, _s.Trackers.Clock("clk:board_cut")!.Filled);
    }

    [Fact]
    public void The_party_can_push_a_clock_back()
    {
        _dm.OnTrigger(_s, ClockTriggers.PartyFailsVsFaction, "fac:board", "ev:1", "x");
        var ticks = _dm.OnTrigger(_s, ClockTriggers.PartyExposesFaction, "fac:board", "ev:2", "the party read the closed minutes aloud on the quay");
        Assert.Equal(-1, Assert.Single(ticks).Applied);
        Assert.Equal(1, _s.Trackers.Clock("clk:board_cut")!.Filled);
        Assert.Empty(_s.Drama.QueuedPortents);                                // the portent that no longer applies is withdrawn
    }

    [Fact]
    public void A_brokered_deal_reduces_every_clock_that_lists_it()
    {
        _dm.OnTrigger(_s, ClockTriggers.PartyFailsVsFaction, "fac:board", "ev:1", "x");
        _s.Trackers.TickClock("clk:pans_rising", 2, "x", "ev:1", 0, 1);
        var ticks = _dm.OnTrigger(_s, ClockTriggers.PartyBrokersDeal, null, "ev:3", "both sides signed");
        Assert.Equal(2, ticks.Count);
        Assert.All(ticks, t => Assert.Equal(-1, t.Applied));
    }

    [Fact]
    public void Portents_stay_pending_until_the_party_perceives_them()
    {
        _dm.OnTrigger(_s, ClockTriggers.PartyFailsVsFaction, "fac:board", "ev:1", "x");
        var note = _dm.BuildNote(_s);
        Assert.Equal("deliver_portent", note.BeatDue);
        Assert.Equal("clk:board_cut", Assert.Single(note.PendingPortents).ClockId);
        Assert.True(_dm.MayInterrupt(_s, InterruptTriggers.Portent).Allowed);
        Assert.True(_dm.MarkPortentDelivered(_s, "clk:board_cut"));
        Assert.False(_dm.MarkPortentDelivered(_s, "clk:board_cut"));
        note = _dm.BuildNote(_s);
        Assert.Empty(note.PendingPortents);
        Assert.NotEqual("deliver_portent", note.BeatDue);
        Assert.NotNull(note.Foreshadow);                                      // the next one is only foreshadowed
        Assert.Equal(3, note.Foreshadow!.Segment);
    }

    [Fact]
    public void Neglected_fronts_advance_at_scene_end()
    {
        for (int scene = 2; scene <= 3; scene++)
        {
            var report = _dm.EndScene(_s, true, "ev:end" + scene);
            Assert.Empty(report.NeglectTicks);
            _s.BeginScene("loc:town", new[] { "pc:juno", "pc:brannoc" }, 600 + scene * 60, scene * 10, "ev:begin" + scene);
        }
        var late = _dm.EndScene(_s, true, "ev:end3");      // three scenes with nobody standing in their way
        Assert.Equal(new[] { "clk:board_cut", "clk:pans_rising" }, late.NeglectTicks.Select(t => t.ClockId).OrderBy(x => x).ToArray());
        Assert.Contains("thr:opening", late.StaleThreads);
    }

    [Fact]
    public void Engaging_a_front_resets_its_neglect_count()
    {
        for (int scene = 2; scene <= 4; scene++) _s.BeginScene("loc:town", new[] { "pc:juno" }, 600, scene * 10, "ev:b" + scene);
        _dm.Observe(_s, DramaSignal.Of(SignalKind.CheckSucceeded, factionId: "fac:board"));
        var report = _dm.EndScene(_s, true, "ev:end");
        Assert.Equal(new[] { "clk:pans_rising" }, report.NeglectTicks.Select(t => t.ClockId).ToArray());
    }

    [Fact]
    public void Faction_turn_runs_once_per_day_and_is_deterministic_by_seed()
    {
        List<FactionTurnResult> Run(StoryState s, string seed, int day) => new DramaManager(null, Sample.Tables).FactionTurn(s, Rng(seed), day, "ev:day" + day);
        var a = Sample.State();
        var b = Sample.State();
        var ra = Run(a, "ft", 2);
        var rb = Run(b, "ft", 2);
        Assert.Equal(Json.Serialize(ra), Json.Serialize(rb));
        Assert.Equal(a.Serialize(), b.Serialize());

        var board = ra.First(r => r.FactionId == "fac:board");
        Assert.Equal("advance", board.Outcome);                               // day_passes: no roll
        Assert.Equal(0, board.Roll);
        Assert.Equal(2, a.Trackers.Clock("clk:board_cut")!.Filled);
        var pans = ra.Single(r => r.FactionId == "fac:pans");
        Assert.InRange(pans.Roll, 1, 20);
        Assert.Equal(3, pans.Modifier);
        Assert.Contains(pans.Outcome, new[] { "advance", "stall", "setback", "word_spreads" });
        Assert.All(ra, r => Assert.False(string.IsNullOrWhiteSpace(r.Text)));

        Assert.Empty(Run(a, "ft", 2));                                        // idempotent for the same day
        Assert.NotEmpty(Run(a, "ft", 3));
    }

    [Fact]
    public void Faction_turn_outcomes_follow_the_dice_and_party_pressure_matters()
    {
        var outcomes = new Dictionary<string, int>();
        int advancesFree = 0, advancesPressed = 0;
        for (int i = 0; i < 300; i++)
        {
            var free = Sample.State();
            var r = _dm.FactionTurn(free, Rng("p-" + i), 2, "ev:d").Single(x => x.FactionId == "fac:pans");
            outcomes[r.Outcome] = outcomes.GetValueOrDefault(r.Outcome) + 1;
            Assert.Equal(r.Outcome is "advance" or "word_spreads", r.Roll + r.Modifier >= r.Dc && r.Roll != 1);
            if (r.Delta > 0) advancesFree++;

            var pressed = Sample.State();
            pressed.Drama.PartyPressure["fac:pans"] = 3;
            if (_dm.FactionTurn(pressed, Rng("p-" + i), 2, "ev:d").Single(x => x.FactionId == "fac:pans").Delta > 0) advancesPressed++;
        }
        Assert.True(outcomes.ContainsKey("advance") && outcomes.ContainsKey("stall"), string.Join(",", outcomes.Keys));
        Assert.True(advancesPressed < advancesFree, $"{advancesPressed} vs {advancesFree}");
    }

    [Fact]
    public void A_full_clock_satisfies_its_ending_and_the_note_says_so()
    {
        _s.Trackers.TickClock("clk:pans_rising", 4, "x", "ev:1", 0, 1);
        var note = _dm.BuildNote(_s);
        Assert.Equal(new[] { "end:seized" }, note.EndingsSatisfied.ToArray());
        Assert.Equal("climax", note.BeatDue);
        Assert.Contains("[end:seized]", note.Render());
    }

    // ---- interruptions ---------------------------------------------------------------------------------

    [Fact]
    public void Hard_interruptions_are_budgeted_per_scene()
    {
        var first = _dm.MayInterrupt(_s, InterruptTriggers.NpcGoal);
        Assert.True(first.Allowed);
        _dm.RecordInterrupt(_s, first);
        for (int i = 0; i < 5; i++) _dm.EndTurn(_s);
        var second = _dm.MayInterrupt(_s, InterruptTriggers.ChaosInterrupt);
        Assert.False(second.Allowed);
        Assert.Contains("this scene", second.Reason);
        _dm.StartScene(_s, Rng("next"));
        _s.Drama.PendingSeed = null;
        Assert.True(_dm.MayInterrupt(_s, InterruptTriggers.NpcGoal).Allowed);
    }

    [Fact]
    public void Portents_and_due_promises_always_get_through()
    {
        _s.Drama.Phase = TensionPhase.Peak;
        _s.Drama.HardInterruptsThisScene = 5;
        Assert.True(_dm.MayInterrupt(_s, InterruptTriggers.Portent).Allowed);
        Assert.True(_dm.MayInterrupt(_s, InterruptTriggers.PromiseDue).Allowed);
        Assert.False(_dm.MayInterrupt(_s, InterruptTriggers.NpcGoal).Allowed);
        Assert.False(_dm.MayInterrupt(_s, "whim").Allowed);
    }

    [Fact]
    public void Idle_nudges_wait_for_real_idleness_and_respect_relax()
    {
        Assert.False(_dm.MayInterrupt(_s, InterruptTriggers.IdleNudge).Allowed);
        for (int i = 0; i < 3; i++) _dm.Observe(_s, DramaSignal.Of(SignalKind.PlayerIdle));
        var nudge = _dm.MayInterrupt(_s, InterruptTriggers.IdleNudge);
        Assert.True(nudge.Allowed);
        Assert.Equal("soft", nudge.Strength);
        _s.Drama.Phase = TensionPhase.Relax;
        Assert.False(_dm.MayInterrupt(_s, InterruptTriggers.IdleNudge).Allowed);
        _s.Drama.Phase = TensionPhase.BuildUp;
        _dm.Observe(_s, DramaSignal.Of(SignalKind.Discovery));               // the player did something
        Assert.False(_dm.MayInterrupt(_s, InterruptTriggers.IdleNudge).Allowed);
    }

    [Fact]
    public void The_highest_priority_allowed_trigger_wins()
    {
        var pick = _dm.ChooseInterrupt(_s, new[] { InterruptTriggers.ChaosInterrupt, InterruptTriggers.PromiseDue, InterruptTriggers.NpcGoal });
        Assert.Equal(InterruptTriggers.PromiseDue, pick!.Trigger);
        _s.Drama.Phase = TensionPhase.Peak;
        Assert.Null(_dm.ChooseInterrupt(_s, new[] { InterruptTriggers.ChaosInterrupt, InterruptTriggers.NpcGoal }));
    }

    // ---- companions ------------------------------------------------------------------------------------

    private void Join(params string[] ids) { foreach (var id in ids) _s.Relationships.Companion(id)!.InParty = true; }

    private static ActRecord Lie(string ev = "ev:0050") => new()
    {
        EventId = ev, ActorId = "pc:juno", Tags = { "deception" }, Summary = "Juno told the bailiff the strongbox was already sold",
        Witnesses = { "npc:clerk", "npc:eeler", "pc:juno" },
    };

    [Fact]
    public void A_companion_objects_when_a_witnessed_act_crosses_their_values()
    {
        Join("npc:clerk", "npc:eeler");
        var i = _dm.OnAct(_s, Lie());
        Assert.NotNull(i);
        Assert.Equal("npc:clerk", i!.CompanionId);                            // the one it matters most to
        Assert.Equal(Stance.Object, i.Stance);
        Assert.True(i.Escalates);
        Assert.Equal("ev:0050", i.EventId);
        Assert.True(i.AllowedDeltas["trust"].Min < 0);
        Assert.Contains("a real objection", _dm.BuildNote(_s, i).Render());
        // Both witnesses remember, whoever spoke.
        Assert.Single(_s.Relationships.Companion("npc:eeler")!.Memories);
    }

    [Fact]
    public void Companions_outside_the_party_or_out_of_sight_say_and_remember_nothing()
    {
        Assert.Null(_dm.OnAct(_s, Lie()));                                    // nobody has joined yet
        Join("npc:clerk");
        var unseen = Lie();
        unseen.Witnesses.Remove("npc:clerk");
        Assert.Null(_dm.OnAct(_s, unseen));
        Assert.Empty(_s.Relationships.Companion("npc:clerk")!.Memories);
    }

    [Fact]
    public void Interjections_obey_one_per_turn_and_a_cooldown()
    {
        Join("npc:clerk", "npc:eeler");
        Assert.NotNull(_dm.OnAct(_s, Lie("ev:1")));
        Assert.Null(_dm.OnAct(_s, Lie("ev:2")));                              // same turn
        _dm.EndTurn(_s);
        var next = _dm.OnAct(_s, new ActRecord { EventId = "ev:3", Tags = { "deception", "cruelty" }, Summary = "x", Witnesses = { "npc:clerk", "npc:eeler" } });
        Assert.True(next is null || next.CompanionId != "npc:clerk");         // the clerk is on cooldown
        for (int i = 0; i < _dm.Config.CompanionCooldownTurns; i++) _dm.EndTurn(_s);
        Assert.Equal("npc:clerk", _dm.OnAct(_s, Lie("ev:4"))!.CompanionId);
        Assert.Equal(4, _s.Relationships.Companion("npc:clerk")!.Memories.Count);   // memory does not depend on speaking
    }

    [Fact]
    public void Nobody_chatters_at_the_peak_except_combat_barks()
    {
        Join("npc:clerk");
        _s.Drama.Phase = TensionPhase.Peak;
        Assert.Null(_dm.OnAct(_s, Lie()));
        Assert.NotNull(_dm.OnTopic(_s, InterjectionTriggers.CombatBark, "the bailiff goes down", new[] { "npc:clerk" }));
    }

    [Fact]
    public void Topic_triggers_pick_the_companion_whose_list_matches()
    {
        Join("npc:clerk", "npc:eeler");
        var clerk = _s.Relationships.Companion("npc:clerk")!;
        var eeler = _s.Relationships.Companion("npc:eeler")!;
        clerk.Expertise = new() { "committee minutes and procedure" };
        eeler.Expertise = new() { "tides, channels and mud" };
        var i = _dm.OnTopic(_s, InterjectionTriggers.Expertise, "which channel is safe at this tide?", new[] { "npc:clerk", "npc:eeler" });
        Assert.Equal("npc:eeler", i!.CompanionId);
        Assert.Equal(Stance.OfferHelp, i.Stance);
        _dm.EndTurn(_s);
        Assert.Null(_dm.OnTopic(_s, InterjectionTriggers.Expertise, "how do you pick a lock?", new[] { "npc:clerk", "npc:eeler" }));
        Assert.Null(_dm.OnTopic(_s, InterjectionTriggers.Expertise, "what do the minutes say?", new[] { "npc:eeler" }));   // the clerk is not here
    }

    // ---- the note --------------------------------------------------------------------------------------

    [Theory]
    [InlineData(TensionPhase.BuildUp, true, "hard")]
    [InlineData(TensionPhase.Peak, false, "none")]
    [InlineData(TensionPhase.Fade, false, "soft")]
    [InlineData(TensionPhase.Relax, false, "companion_only")]
    public void The_note_says_what_each_phase_allows(TensionPhase phase, bool newThreat, string interrupt)
    {
        _s.Drama.Phase = phase;
        var note = _dm.BuildNote(_s);
        Assert.Equal(newThreat, note.Allow.NewThreat);
        Assert.Equal(interrupt, note.Allow.Interrupt);
        Assert.False(string.IsNullOrWhiteSpace(note.Note));
        Assert.StartsWith("phase: " + phase.ToString().ToLowerInvariant(), note.Render());
    }

    [Fact]
    public void A_due_promise_and_a_stale_thread_show_up_in_the_note()
    {
        _s.Trackers.MakePromise("npc:clerk", Ids.Party, "leave the key", new Deadline { WorldMinutes = 500 }, "ev:1", 400);
        var note = _dm.BuildNote(_s);
        Assert.Equal("promise_due", note.BeatDue);
        Assert.Single(note.DuePromises);
        _s.Trackers.Promises.Clear();
        _s.BeginScene("loc:town", new[] { "pc:juno" }, 700, 50, "ev:2");
        _s.BeginScene("loc:town", new[] { "pc:juno" }, 800, 60, "ev:3");
        _s.BeginScene("loc:town", new[] { "pc:juno" }, 900, 70, "ev:4");
        note = _dm.BuildNote(_s);
        Assert.Equal("return_to_thread", note.BeatDue);
        Assert.Contains("thr:opening", note.StaleThreads);
    }

    [Fact]
    public void Building_the_note_is_pure()
    {
        string before = _s.Serialize();
        string a = Json.Serialize(_dm.BuildNote(_s));
        string b = Json.Serialize(_dm.BuildNote(_s));
        Assert.Equal(a, b);
        Assert.Equal(before, _s.Serialize());
    }
}
