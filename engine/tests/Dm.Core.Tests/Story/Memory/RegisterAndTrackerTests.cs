using Dm.Core.Story;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Core.Tests.Story.Memory;

public class TextNormTests
{
    [Theory]
    [InlineData("Íñigo Peñalver", "inigo penalver")]
    [InlineData("  El   ESCRIBANO ", "el escribano")]
    [InlineData("Kell’s", "kell's")]
    public void Fold_lowercases_strips_accents_and_collapses_space(string input, string expected) => Assert.Equal(expected, TextNorm.Fold(input));

    [Fact]
    public void Tokens_drop_possessives_and_punctuation()
    {
        Assert.Equal(new[] { "ask", "kell", "ledger", "now" }, TextNorm.Tokens("Ask Kell's ledger — now!").ToArray());
    }

    [Fact]
    public void Content_tokens_stem_and_drop_stopwords_in_both_languages()
    {
        Assert.Equal(new[] { "debt", "ledger" }, TextNorm.ContentTokens("the debts of the ledgers").ToArray());
        Assert.Equal(new[] { "monje", "viejo" }, TextNorm.ContentTokens("ese monje viejo del que te dije").Take(2).ToArray());
    }

    [Fact]
    public void Token_estimate_is_chars_over_four_rounded_up()
    {
        Assert.Equal(0, TextNorm.EstimateTokens(""));
        Assert.Equal(1, TextNorm.EstimateTokens("abc"));
        Assert.Equal(3, TextNorm.EstimateTokens("123456789"));
    }

    [Fact]
    public void Proper_noun_detector_finds_runs_and_ignores_sentence_openers()
    {
        var found = ProperNouns.Find("The rain stops. Outside, Brask Venn waits by the Keeper of the Ford. Then nothing.");
        Assert.Equal(new[] { "Brask Venn", "Keeper of the Ford" }, found.Where(c => c.Strong).Select(c => c.Phrase).ToArray());
        Assert.DoesNotContain(found, c => c.Phrase is "The" or "Then" or "Outside");
    }

    [Fact]
    public void Sentence_initial_single_names_are_strong_only_with_supporting_evidence()
    {
        Assert.True(ProperNouns.Find("Zorvath smiles at you.").Single().Strong);              // speech verb
        Assert.True(ProperNouns.Find("Zorvath's ledger lies open.").Single().Strong);         // possessive
        Assert.False(ProperNouns.Find("Rain hammers the quay.").Single().Strong);             // could be a common word
        Assert.True(ProperNouns.Find("Rain hammers the quay. You think of Rain often.").All(c => c.Strong));   // recurs mid-sentence
    }

    [Fact]
    public void Proper_noun_detector_handles_spanish()
    {
        var found = ProperNouns.Find("Entonces el escribano mira a Íñigo de la Vega y calla. ¿Dónde está Zorvath?");
        Assert.Equal(new[] { "Íñigo de la Vega", "Zorvath" }, found.Where(c => c.Strong).Select(c => c.Phrase).ToArray());
    }
}

public class EntityRegisterTests
{
    private static EntityRegister Register()
    {
        var r = new EntityRegister();
        r.Add(new Entity { Id = "npc:reeve", Name = "Ostrava Kell", ShortName = "Ostrava", OneLine = "toll reeve; courteous and exact", Sheet = new NpcSheet { Role = "antagonist" } });
        r.Add(new Entity { Id = "npc:smith", Name = "Hask Orrun", ShortName = "Hask", OneLine = "the smith at the ford" });
        r.Add(new Entity { Id = "npc:priest", Name = "Brother Aldous", ShortName = "Aldous", OneLine = "priest of the ember shrine" });
        r.Add(new Entity { Id = "npc:inigo", Name = "Íñigo Peñalver", ShortName = "Íñigo", OneLine = "escribano del concejo" });
        r.Add(new Entity { Id = "loc:cloister", Name = "Vael Drowned Cloister", OneLine = "a flooded monastery" });
        r.AddAlias("npc:reeve", "the reeve", AliasKinds.Description);
        r.AddAlias("npc:smith", "the smith", AliasKinds.Description);
        r.AddAlias("npc:inigo", "el escribano", AliasKinds.Description);
        r.AddAlias("loc:cloister", "the drowned cloister", AliasKinds.Description);
        return r;
    }

    [Theory]
    [InlineData("Ostrava Kell", "npc:reeve")]
    [InlineData("ostrava", "npc:reeve")]
    [InlineData("KELL", "npc:reeve")]
    [InlineData("the reeve", "npc:reeve")]
    [InlineData("Brother Aldous", "npc:priest")]
    [InlineData("Aldous", "npc:priest")]
    [InlineData("Father Aldous", "npc:priest")]
    [InlineData("inigo", "npc:inigo")]
    [InlineData("Iñigo Penalver", "npc:inigo")]
    [InlineData("PEÑALVER", "npc:inigo")]
    [InlineData("El Escribano", "npc:inigo")]
    [InlineData("Drowned Cloister", "loc:cloister")]
    public void Resolve_is_alias_aware_and_folds_case_and_accents(string text, string expected) =>
        Assert.Equal(new[] { expected }, Register().Resolve(text).ToArray());

    [Fact]
    public void Resolve_returns_nothing_for_unknown_names_and_titles_alone()
    {
        Assert.Empty(Register().Resolve("Zorvath"));
        Assert.Empty(Register().Resolve("Brother"));
    }

    [Fact]
    public void Add_rejects_duplicate_ids_and_alias_is_idempotent()
    {
        var r = Register();
        Assert.Throws<InvalidOperationException>(() => r.Add(new Entity { Id = "npc:reeve", Name = "Other" }));
        Assert.False(r.AddAlias("npc:reeve", "The Reeve"));
        Assert.True(r.AddAlias("npc:reeve", "the Creditor"));
        Assert.Equal(new[] { "npc:reeve" }, r.Resolve("creditor").ToArray());
    }

    [Fact]
    public void Seeding_matches_the_longest_alias_first()
    {
        var hits = Register().Seed("I row out to the drowned cloister to look for Ostrava Kell").Hits;
        Assert.Equal(new[] { "loc:cloister", "npc:reeve" }, hits.Select(h => h.EntityId).ToArray());
        Assert.Equal("the drowned cloister", hits[0].Alias);
        Assert.Equal("ostrava kell", hits[1].Alias);
        Assert.Equal(2, hits[1].TokenCount);
    }

    [Fact]
    public void Seeding_understands_colloquial_player_phrases_once_captured()
    {
        var r = Register();
        Assert.DoesNotContain(r.Seed("i don't trust that liar").Hits, h => h.EntityId == "npc:reeve");
        r.AddAlias("npc:reeve", "that liar", AliasKinds.PlayerPhrase, "utt:00012");
        var hit = Assert.Single(r.Seed("i don't trust that liar one bit").Hits);
        Assert.Equal("npc:reeve", hit.EntityId);
        Assert.Equal("alias", hit.Match);
    }

    [Fact]
    public void Seeding_works_on_lowercase_spanish_with_and_without_accents()
    {
        var r = Register();
        Assert.Equal(new[] { "npc:inigo" }, r.Seed("le pregunto al escribano por la deuda").Hits.Select(h => h.EntityId).ToArray());
        Assert.Equal(new[] { "npc:inigo" }, r.Seed("¿dónde está íñigo?").Hits.Select(h => h.EntityId).ToArray());
        Assert.Equal(new[] { "npc:inigo" }, r.Seed("donde esta inigo penalver").Hits.Select(h => h.EntityId).ToArray());
    }

    [Fact]
    public void Seeding_falls_back_to_token_overlap_for_descriptions()
    {
        var hits = Register().Seed("what does the priest want from us").Hits;
        var hit = Assert.Single(hits);
        Assert.Equal("npc:priest", hit.EntityId);
        Assert.Equal("overlap", hit.Match);
    }

    [Fact]
    public void A_partial_description_is_a_miss_with_the_nearest_entity()
    {
        var result = Register().Seed("I look for the red priest");
        Assert.Empty(result.Hits);
        var miss = Assert.Single(result.Misses);
        Assert.Equal("red priest", miss.Phrase);
        Assert.Equal("npc:priest", miss.NearestId);
    }

    [Fact]
    public void An_unknown_proper_name_is_a_miss_and_plain_scene_nouns_are_ignored()
    {
        var result = Register().Seed("I open the door and ask about Ostrava Kull");
        Assert.DoesNotContain(result.Misses, m => m.Phrase == "door");
        // "Ostrava" seeds the reeve; the unknown family name is reported, not silently accepted.
        Assert.Contains(result.Hits, h => h.EntityId == "npc:reeve");
        var result2 = Register().Seed("we ask about Zorvath");
        Assert.Equal("Zorvath", Assert.Single(result2.Misses).Phrase);
        Assert.Null(result2.Misses[0].NearestId);
    }

    [Fact]
    public void Nearest_by_name_catches_misspellings()
    {
        Assert.Equal("npc:reeve", Register().NearestByName("Ostrova Kel"));
        Assert.Null(Register().NearestByName("Quixibald"));
    }

    [Fact]
    public void Ambiguous_first_names_prefer_the_present_living_one_and_keep_the_other_as_alternative()
    {
        var r = Register();
        r.Add(new Entity { Id = "npc:hask_elder", Name = "Hask Torwen", ShortName = "Hask", OneLine = "the old ferryman, dead" });
        var plain = r.Seed("I ask Hask about the weather");
        Assert.Equal(2, plain.Hits.Count);                                             // genuinely ambiguous without context
        var preferred = r.Seed("I ask Hask about the weather", id => id == "npc:smith" ? 10 : 0);
        var hit = Assert.Single(preferred.Hits);
        Assert.Equal("npc:smith", hit.EntityId);
        Assert.Equal(new[] { "npc:hask_elder" }, hit.Alternatives.ToArray());
    }

    [Fact]
    public void Party_only_seeding_ignores_entities_the_party_has_not_met()
    {
        var r = Register();
        r.Get("npc:reeve")!.KnownToParty = false;
        Assert.Empty(r.Seed("I ask about Ostrava", partyOnly: true).Hits);
        Assert.Single(r.Seed("I ask about Ostrava").Hits);
    }

    [Fact]
    public void Vocabulary_terms_are_not_reported_as_unknown_names()
    {
        var r = Register();
        r.Vocabulary.Add("Ostrel");
        Assert.Empty(r.Seed("is this an Ostrel custom?").Misses);
        Assert.Single(r.Seed("is this a Zentish custom?").Misses);
    }

    [Fact]
    public void Sample_register_knows_roles_epithets_and_name_parts()
    {
        var s = Sample.State();
        var chair = s.Bible.Npc("npc:chair")!;
        Assert.Equal(new[] { "npc:chair" }, s.Register.Resolve(chair.Name).ToArray());
        Assert.Equal(new[] { "npc:chair" }, s.Register.Resolve(chair.ShortName!).ToArray());
        Assert.Equal(new[] { "npc:clerk" }, s.Register.Resolve("the committee clerk").ToArray());
        Assert.Equal(new[] { "loc:works" }, s.Register.Resolve("the old works").ToArray());
        Assert.Equal("npc:clerk", s.Register.Seed("i talk to the clerk").Hits.Single().EntityId);
        Assert.Equal("npc:auctioneer", s.Register.Seed("I shout at the auctioneer").Hits.Single().EntityId);
        Assert.True(s.Register.Get("npc:clerk")!.KnownToParty);
        Assert.False(s.Register.Get("npc:pilot")!.KnownToParty);
    }
}

public class TrackerTests
{
    [Fact]
    public void Thread_lifecycle_records_history_and_objectives()
    {
        var t = new Trackers();
        var thread = t.OpenThread("Find the ledger", "quest", "ev:1", 1, 60);
        thread.Objectives.Add(new Objective { Text = "Reach the cloister" });
        Assert.Equal("thr:001", thread.Id);
        Assert.True(t.AdvanceThread(thread.Id, "crossed at low tide", "ev:2", 2, 120, objectiveDone: 0));
        Assert.Equal(ThreadStatus.Advanced, thread.Status);
        Assert.Equal("ev:2", thread.Objectives[0].DoneAtEvent);
        Assert.Equal(2, thread.LastTouchedScene);
        Assert.True(t.CloseThread(thread.Id, true, "the ledger was found", "ev:3", 3, 200));
        Assert.Equal(ThreadStatus.Resolved, thread.Status);
        Assert.False(t.AdvanceThread(thread.Id, "again", "ev:4", 4, 300));
        Assert.Equal(3, thread.History.Count);
    }

    [Fact]
    public void A_thread_never_closes_without_a_reason()
    {
        var t = new Trackers();
        var thread = t.OpenThread("x", "thread", "ev:1", 1, 0);
        Assert.False(t.CloseThread(thread.Id, false, " ", "ev:2", 2, 0));
        Assert.True(thread.IsOpen);
        Assert.True(t.CloseThread(thread.Id, false, "the witness left town", "ev:2", 2, 0));
        Assert.Equal(ThreadStatus.Failed, thread.Status);
    }

    [Fact]
    public void Dormancy_audit_flags_threads_untouched_for_n_scenes()
    {
        var t = new Trackers();
        var old = t.OpenThread("old", "thread", "ev:1", 1, 0);
        var fresh = t.OpenThread("fresh", "thread", "ev:2", 4, 0);
        var stale = t.DormancyAudit(currentScene: 5, scenes: 3);
        Assert.Equal(new[] { old.Id }, stale.Select(x => x.Id).ToArray());
        Assert.Equal(ThreadStatus.Dormant, old.Status);
        Assert.Equal(ThreadStatus.Open, fresh.Status);
        Assert.True(t.AdvanceThread(old.Id, "picked up again", "ev:3", 5, 0));
        Assert.Equal(ThreadStatus.Advanced, old.Status);
    }

    [Fact]
    public void Promises_fall_due_by_world_time_and_resolve_once()
    {
        var t = new Trackers();
        var p = t.MakePromise("npc:reeve", Ids.Party, "no foreclosure before day 6", new Deadline { WorldMinutes = 5 * 1440 }, "ev:1", 100);
        Assert.Empty(t.DuePromises(4 * 1440));
        Assert.Equal(new[] { p.Id }, t.DuePromises(5 * 1440).Select(x => x.Id).ToArray());
        Assert.True(t.ResolvePromise(p.Id, PromiseStatus.Kept, "ev:2", "she waited"));
        Assert.False(t.ResolvePromise(p.Id, PromiseStatus.Broken, "ev:3"));
        Assert.Empty(t.DuePromises(9 * 1440));                                  // a kept promise is never due again
        Assert.Equal("ev:2", p.ResolvedEvent);
    }

    [Fact]
    public void Secrets_track_planted_clues_and_reveal()
    {
        var t = new Trackers();
        t.Secrets.Add(new SecretTrack { Id = "sec:x", Text = "the dike was cut on purpose" });
        Assert.True(t.PlantClue("sec:x", "clue:marks", "tool marks on the stones", "ev:1", 2));
        Assert.False(t.PlantClue("sec:x", "clue:marks", "again", "ev:2", 2));
        Assert.Equal(PartyKnowledge.Suspects, t.Secret("sec:x")!.PartyKnows);
        Assert.True(t.RevealSecret("sec:x", "ev:3"));
        Assert.False(t.RevealSecret("sec:x", "ev:4"));
        Assert.Equal(PartyKnowledge.Knows, t.Secret("sec:x")!.PartyKnows);
        Assert.Contains(Ids.Party, t.Secret("sec:x")!.KnownBy);
    }

    private static Trackers WithClock(int filled = 0)
    {
        var t = new Trackers();
        t.Clocks.Add(new StoryClock { Id = "clk:x", Name = "x", Segments = 4, Filled = filled, PortentsDelivered = filled, Portents = { "one", "two", "three", "doom" } });
        return t;
    }

    [Fact]
    public void Clock_ticks_are_clamped_and_report_new_portents()
    {
        var t = WithClock();
        var r = t.TickClock("clk:x", 2, "why", "ev:1", 0, 1);
        Assert.Equal(2, r.Applied);
        Assert.Equal(new[] { "one", "two" }, r.NewPortents.ToArray());
        Assert.False(r.BecameFull);
        var r2 = t.TickClock("clk:x", 5, "why", "ev:2", 0, 1);
        Assert.Equal(2, r2.Applied);
        Assert.True(r2.BecameFull);
        Assert.Equal("doom", r2.NewPortents.Last());
        Assert.Equal(0, t.TickClock("clk:x", 1, "why", "ev:3", 0, 1).Applied);
        Assert.Equal(2, t.Clock("clk:x")!.History.Count);
    }

    [Fact]
    public void Clocks_can_be_pushed_back_and_frozen()
    {
        var t = WithClock(2);
        Assert.Equal(-1, t.TickClock("clk:x", -1, "the party exposed them", "ev:1", 0, 1).Applied);
        Assert.Equal(1, t.Clock("clk:x")!.PortentsDelivered);
        Assert.Equal(-1, t.TickClock("clk:x", -5, "x", "ev:2", 0, 1).Applied);
        t.Clock("clk:x")!.Frozen = true;
        Assert.Equal(0, t.TickClock("clk:x", 1, "x", "ev:3", 0, 1).Applied);
    }

    [Fact]
    public void Pending_portents_are_those_filled_but_not_yet_perceived()
    {
        var t = WithClock(1);
        var c = t.Clock("clk:x")!;
        Assert.Empty(c.PendingPortents());
        Assert.Equal("two", c.NextPortent);
        t.TickClock("clk:x", 2, "x", "ev:1", 0, 1);
        Assert.Equal(new[] { (2, "two"), (3, "three") }, c.PendingPortents().ToArray());
        Assert.Equal("doom", c.NextPortent);
    }

    [Fact]
    public void Unknown_clock_throws()
    {
        Assert.Throws<KeyNotFoundException>(() => new Trackers().TickClock("clk:none", 1, "x", "ev:1", 0, 1));
    }

    [Fact]
    public void Clock_triggers_are_a_closed_list_with_party_influence_flags()
    {
        Assert.True(ClockTriggers.IsKnown("day_passes"));
        Assert.False(ClockTriggers.IsKnown("whenever"));
        Assert.False(ClockTriggers.CanPartyInfluence("day_passes"));
        Assert.True(ClockTriggers.CanPartyInfluence("party_fails_vs_faction"));
    }
}

public class RelationshipTests
{
    [Fact]
    public void Attitude_moves_one_step_at_most_once_per_scene()
    {
        var r = new Relationships();
        Assert.Equal("ATTITUDE_DELTA_OUT_OF_RANGE", r.CheckAttitudeShift("npc:a", 2, "ev:1", "why", 1).Code);
        Assert.True(r.ShiftAttitude("npc:a", 1, "ev:1", "the party returned her ledger", 1, 0).Ok);
        Assert.Equal(Attitude.Friendly, r.Find("npc:a")!.Attitude);
        Assert.Equal("ATTITUDE_FARM_LIMIT", r.ShiftAttitude("npc:a", -1, "ev:2", "why", 1, 0).Code);
        Assert.Equal("ATTITUDE_AT_LIMIT", r.ShiftAttitude("npc:a", 1, "ev:3", "why", 2, 0).Code);
        Assert.True(r.ShiftAttitude("npc:a", -1, "ev:4", "an insult", 2, 0).Ok);
        Assert.Equal(Attitude.Indifferent, r.Find("npc:a")!.Attitude);
    }

    [Fact]
    public void Relationship_changes_need_an_event_and_a_reason()
    {
        var r = new Relationships();
        Assert.Equal("REL_NO_EVENT", r.CheckDelta("npc:a", RelationAxis.Trust, 1, null, "why", 1).Code);
        Assert.Equal("REL_NO_REASON", r.CheckDelta("npc:a", RelationAxis.Trust, 1, "ev:1", "", 1).Code);
        Assert.Equal("REL_DELTA_ZERO", r.CheckDelta("npc:a", RelationAxis.Trust, 0, "ev:1", "why", 1).Code);
        Assert.Equal("REL_NO_EVENT", r.CheckAttitudeShift("npc:a", 1, "", "why", 1).Code);
    }

    [Fact]
    public void Axis_deltas_are_bounded_per_event_and_per_scene()
    {
        var r = new Relationships();
        Assert.Equal("REL_DELTA_OUT_OF_RANGE", r.ApplyDelta("npc:a", RelationAxis.Trust, 3, "ev:1", "why", 1, 0).Code);
        Assert.True(r.ApplyDelta("npc:a", RelationAxis.Trust, 2, "ev:1", "kept a promise", 1, 0).Ok);
        Assert.True(r.ApplyDelta("npc:a", RelationAxis.Trust, 1, "ev:2", "told the truth", 1, 0).Ok);
        Assert.Equal("REL_FARM_LIMIT", r.ApplyDelta("npc:a", RelationAxis.Trust, 1, "ev:3", "flattery", 1, 0).Code);
        Assert.Equal(3, r.Find("npc:a")!.Trust);
        Assert.True(r.ApplyDelta("npc:a", RelationAxis.Respect, 2, "ev:4", "other axis is separate", 1, 0).Ok);
        Assert.True(r.ApplyDelta("npc:a", RelationAxis.Trust, 1, "ev:5", "next scene", 2, 0).Ok);
        Assert.Equal(4, r.Find("npc:a")!.Trust);
        Assert.Equal(4, r.Find("npc:a")!.History.Count);
    }

    [Fact]
    public void Axes_are_clamped_and_fear_never_goes_negative()
    {
        var r = new Relationships();
        for (int scene = 1; scene <= 8; scene++) r.ApplyDelta("npc:a", RelationAxis.Affection, 2, $"ev:{scene}", "gift", scene, 0);
        Assert.Equal(10, r.Find("npc:a")!.Affection);
        Assert.True(r.ApplyDelta("npc:a", RelationAxis.Fear, -2, "ev:x", "reassured", 20, 0).Ok);
        Assert.Equal(0, r.Find("npc:a")!.Fear);
    }

    private static CompanionModel Clerk() => Sample.State().Relationships.Companion("npc:clerk")!;

    [Fact]
    public void Companion_judges_acts_against_values()
    {
        var c = Clerk();
        var approve = c.Judge(new[] { "honesty" });
        Assert.Equal(Stance.Approve, approve.Stance);
        Assert.Contains("v_record", approve.ValueIds);
        Assert.True(approve.AllowedDeltas["trust"].Max > 0 && approve.AllowedDeltas["trust"].Min == 0);

        var mild = c.Judge(new[] { "law_broken" });
        Assert.Equal(Stance.Warn, mild.Stance);
        Assert.False(mild.LineCrossed);

        var hard = c.Judge(new[] { "deception" });
        Assert.Equal(Stance.Object, hard.Stance);
        Assert.True(hard.LineCrossed);                                   // weight-3 value violated
        Assert.True(hard.AllowedDeltas["trust"].Min < 0 && hard.AllowedDeltas["trust"].Max == 0);

        Assert.Equal(Stance.Silent, c.Judge(new[] { "curiosity" }).Stance);
    }

    [Fact]
    public void Conflicting_values_can_cancel_out()
    {
        var c = Clerk();
        // Exposing a secret (approved, weight 3) by breaking the law (objected, weight 2): net approval, but weaker.
        var j = c.Judge(new[] { "secret_exposed", "law_broken" });
        Assert.Equal(1, j.Score);
        Assert.Equal(Stance.Approve, j.Stance);
    }

    [Fact]
    public void Only_witnesses_remember_an_act()
    {
        var c = Clerk();
        var act = new ActRecord { EventId = "ev:9", ActorId = "pc:juno", Tags = { "theft" }, Summary = "Juno pocketed the bailiff's key", Witnesses = { "npc:eeler" } };
        Assert.Null(c.Observe(act));
        Assert.Empty(c.Memories);
        act.Witnesses.Add("npc:clerk");
        Assert.NotNull(c.Observe(act));
        Assert.Single(c.Memories);
        Assert.NotNull(c.Observe(act));
        Assert.Single(c.Memories);                                        // idempotent per event
    }

    [Fact]
    public void A_companion_judges_what_they_believe_happened_not_what_did()
    {
        var c = Clerk();
        var act = new ActRecord { EventId = "ev:9", ActorId = "pc:juno", Tags = { "deception", "law_broken" }, Summary = "Juno forged the chair's signature on the release", Witnesses = { "pc:juno" } };
        var told = c.Tell(act, "The chair signed the release herself", new[] { "law_kept" }, toldBy: "pc:juno");
        Assert.False(told.Witnessed);
        Assert.True(told.BelievesAFalsehood);
        Assert.Equal(Stance.Approve, told.Stance);
        Assert.Equal("Juno forged the chair's signature on the release", told.Actual);

        var corrected = c.LearnTruth("ev:9", act.Tags);
        Assert.NotNull(corrected);
        Assert.False(corrected!.BelievesAFalsehood);
        Assert.Equal(Stance.Object, corrected.Stance);                    // and now the lie itself counts against the party
        Assert.Contains("deception", corrected.Tags);
        Assert.Null(c.LearnTruth("ev:9", act.Tags));
    }

    [Fact]
    public void Being_told_does_not_overwrite_what_was_seen()
    {
        var c = Clerk();
        var act = new ActRecord { EventId = "ev:9", Tags = { "violence" }, Summary = "Juno struck the bailiff", Witnesses = { "npc:clerk" } };
        c.Observe(act);
        var m = c.Tell(act, "The bailiff slipped", new[] { "caution" }, "pc:juno");
        Assert.True(m.Witnessed);
        Assert.Equal("Juno struck the bailiff", m.Believed);
    }
}
