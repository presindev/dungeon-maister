using Dm.Core.Common;
using Dm.Core.Story.Memory;

namespace Dm.Core.Tests.Story.Memory;

public class FactStoreTests
{
    private static FactStore Store() => new(Sample.Predicates());

    private static FactDraft Draft(string subject, string predicate, string? obj = null, string? value = null, string ev = "ev:1") =>
        new() { Subject = subject, Predicate = predicate, Object = obj, Value = value, EventId = ev, Visibility = FactVisibility.Party };

    [Fact]
    public void Predicate_catalog_loads_and_is_closed_defined_and_directed()
    {
        var catalog = Sample.Predicates();
        Assert.Empty(catalog.Validate());
        Assert.True(catalog.IsFunctional(Predicates.LocatedAt));
        Assert.True(catalog.IsFunctional(Predicates.Status));
        Assert.False(catalog.IsFunctional(Predicates.Wants));
        Assert.All(catalog.Predicates, p => Assert.False(string.IsNullOrWhiteSpace(p.Definition)));
    }

    [Fact]
    public void Predicate_catalog_lint_rejects_duplicates_and_undefined()
    {
        Assert.Throws<FormatException>(() => PredicateCatalog.FromJson("""{"predicates":[{"id":"a","definition":"x","direction":"y"},{"id":"a","definition":"x","direction":"y"}]}"""));
        Assert.Throws<FormatException>(() => PredicateCatalog.FromJson("""{"predicates":[{"id":"a","definition":"","direction":"y"}]}"""));
        Assert.Throws<FormatException>(() => PredicateCatalog.FromJson("""{"predicates":[]}"""));
    }

    [Fact]
    public void Assert_assigns_id_sequence_and_provenance()
    {
        var store = Store();
        var a = store.Assert(Draft("npc:a", Predicates.Wants, value: "a quiet life")).Fact!;
        var b = store.Assert(Draft("npc:a", Predicates.Fears, value: "the tide")).Fact!;
        Assert.Equal("f:0001", a.Id);
        Assert.Equal("f:0002", b.Id);
        Assert.True(b.RecordedSeq > a.RecordedSeq);
        Assert.Equal("ev:1", a.EventId);
        Assert.True(a.IsLive);
    }

    [Theory]
    [InlineData("flies_to", "FACT_PREDICATE_UNKNOWN")]
    [InlineData("wants", "FACT_NO_EVENT")]
    public void Assert_rejects_unknown_predicate_and_missing_event(string predicate, string code)
    {
        var d = Draft("npc:a", predicate, value: "x", ev: code == "FACT_NO_EVENT" ? "" : "ev:1");
        var r = Store().Assert(d);
        Assert.False(r.Ok);
        Assert.Equal(code, r.Code);
    }

    [Fact]
    public void Assert_rejects_missing_object_and_wrong_object_type()
    {
        var store = Store();
        Assert.Equal("FACT_NO_OBJECT", store.Assert(Draft("npc:a", Predicates.Wants)).Code);
        Assert.Equal("FACT_OBJECT_TYPE", store.Assert(Draft("npc:a", Predicates.LocatedAt, value: "somewhere")).Code);
        Assert.Equal("FACT_NO_SUBJECT", store.Assert(Draft("", Predicates.Wants, value: "x")).Code);
    }

    [Fact]
    public void Functional_predicate_rejects_a_second_live_value_and_names_the_conflict()
    {
        var store = Store();
        var first = store.Assert(Draft("npc:a", Predicates.LocatedAt, "loc:town")).Fact!;
        var r = store.Assert(Draft("npc:a", Predicates.LocatedAt, "loc:marsh"));
        Assert.False(r.Ok);
        Assert.Equal("FACT_FUNCTIONAL_CONFLICT", r.Code);
        Assert.Equal(new[] { first.Id }, r.ConflictsWith);
        Assert.Equal("loc:town", store.LiveValue("npc:a", Predicates.LocatedAt));
        Assert.Empty(store.FunctionalViolations());
    }

    [Fact]
    public void Restating_the_same_functional_value_is_not_a_conflict()
    {
        var store = Store();
        store.Assert(Draft("npc:a", Predicates.Status, value: "alive"));
        Assert.True(store.Assert(Draft("npc:a", Predicates.Status, value: "Alive")).Ok);
    }

    [Fact]
    public void Supersession_end_dates_the_old_fact_and_never_deletes_it()
    {
        var store = Store();
        var old = store.Assert(Draft("npc:a", Predicates.LocatedAt, "loc:town")).Fact!;
        var d = Draft("npc:a", Predicates.LocatedAt, "loc:marsh", ev: "ev:2");
        d.Supersedes = old.Id;
        d.ValidFrom = 600;
        var next = store.Assert(d).Fact!;
        Assert.False(old.IsLive);
        Assert.Equal(next.Id, old.SupersededBy);
        Assert.Equal(600, old.ValidTo);
        Assert.Equal(old.Id, next.Supersedes);
        Assert.Equal(2, store.Facts.Count);
        Assert.Equal("loc:marsh", store.LiveValue("npc:a", Predicates.LocatedAt));
        Assert.DoesNotContain(old, store.About("npc:a"));
        Assert.Contains(old, store.About("npc:a", includeSuperseded: true));
    }

    [Fact]
    public void Supersedes_must_name_a_live_fact_about_the_same_slot()
    {
        var store = Store();
        var a = store.Assert(Draft("npc:a", Predicates.LocatedAt, "loc:town")).Fact!;
        var other = store.Assert(Draft("npc:b", Predicates.LocatedAt, "loc:town")).Fact!;
        var d = Draft("npc:a", Predicates.LocatedAt, "loc:marsh");
        d.Supersedes = "f:9999";
        Assert.Equal("FACT_SUPERSEDES_UNKNOWN", store.Assert(d).Code);
        d.Supersedes = other.Id;
        Assert.Equal("FACT_SUPERSEDES_MISMATCH", store.Assert(d).Code);
        d.Supersedes = a.Id;
        Assert.True(store.Assert(d).Ok);
        var again = Draft("npc:a", Predicates.LocatedAt, "loc:works");
        again.Supersedes = a.Id;
        Assert.Equal("FACT_SUPERSEDES_DEAD", store.Assert(again).Code);
    }

    [Fact]
    public void Engine_state_changes_auto_supersede()
    {
        var store = Store();
        store.Assert(Draft("npc:a", Predicates.Status, value: "alive"));
        var d = Draft("npc:a", Predicates.Status, value: "dead", ev: "ev:9");
        d.AutoSupersede = true;
        Assert.True(store.Assert(d).Ok);
        Assert.Equal("dead", store.LiveValue("npc:a", Predicates.Status));
        Assert.Single(store.Live());
    }

    [Fact]
    public void A_belief_is_not_a_truth_and_does_not_change_the_world()
    {
        var store = Store();
        store.Assert(Draft("npc:king", Predicates.Status, value: "alive"));
        var belief = Draft("npc:king", Predicates.Status, value: "dead");
        belief.Kind = FactKind.Belief;
        belief.Holder = "npc:bailiff";
        var r = store.Assert(belief);
        Assert.True(r.Ok);                                                     // no conflict: different slot
        Assert.Equal("alive", store.LiveValue("npc:king", Predicates.Status)); // saying the king is dead does not kill the king
        Assert.Empty(store.FunctionalViolations());
        Assert.True(r.Fact!.KnownTo("npc:bailiff"));
    }

    [Fact]
    public void Beliefs_are_functional_per_holder()
    {
        var store = Store();
        FactDraft Belief(string holder, string value) { var d = Draft("npc:king", Predicates.Status, value: value); d.Kind = FactKind.Belief; d.Holder = holder; return d; }
        Assert.True(store.Assert(Belief("npc:a", "dead")).Ok);
        Assert.True(store.Assert(Belief("npc:b", "missing")).Ok);
        Assert.Equal("FACT_FUNCTIONAL_CONFLICT", store.Assert(Belief("npc:a", "missing")).Code);
    }

    [Fact]
    public void Rumours_and_claims_need_a_holder_and_truths_must_not_have_one()
    {
        var store = Store();
        var rumor = Draft("loc:works", Predicates.StatesThat, value: "haunted");
        rumor.Kind = FactKind.Rumor;
        Assert.Equal("FACT_HOLDER_REQUIRED", store.Assert(rumor).Code);
        var truth = Draft("loc:works", Predicates.StatesThat, value: "leaks");
        truth.Holder = "npc:a";
        Assert.Equal("FACT_TRUTH_WITH_HOLDER", store.Assert(truth).Code);
    }

    [Fact]
    public void A_rumour_that_contradicts_a_truth_coexists_with_it()
    {
        var store = Store();
        store.Assert(Draft("npc:pilot", Predicates.Status, value: "missing"));
        var rumor = Draft("npc:pilot", Predicates.Status, value: "dead");
        rumor.Kind = FactKind.Rumor;
        rumor.Holder = "fac:pans";
        Assert.True(store.Assert(rumor).Ok);
        Assert.Equal(2, store.Live().Count());
        Assert.Equal("missing", store.LiveValue("npc:pilot", Predicates.Status));
    }

    [Fact]
    public void Visibility_filters_by_viewer()
    {
        var store = Store();
        var pub = store.Assert(Draft("loc:town", Predicates.Describes, value: "on stilts")).Fact!;
        var secret = new FactDraft { Subject = "loc:town", Predicate = Predicates.StatesThat, Value = "will flood", EventId = "ev:1", Visibility = FactVisibility.DmOnly, Knowers = { "npc:pilot" } };
        var hidden = store.Assert(secret).Fact!;
        var some = new FactDraft { Subject = "loc:town", Predicate = Predicates.OwnsLore, Value = "built by the committee", EventId = "ev:1", Visibility = FactVisibility.KnownBy, Knowers = { "npc:clerk", Ids.Party } };
        var shared = store.Assert(some).Fact!;

        Assert.Equal(3, store.About("loc:town").Count());
        Assert.Equal(new[] { pub.Id, shared.Id }, store.About("loc:town", Viewer.Party).Select(f => f.Id).ToArray());
        Assert.Equal(new[] { hidden.Id }, store.About("loc:town", Viewer.Npc, "npc:pilot").Select(f => f.Id).ToArray());
        Assert.Equal(new[] { shared.Id }, store.About("loc:town", Viewer.Npc, "npc:clerk").Select(f => f.Id).ToArray());
        Assert.Empty(store.About("loc:town", Viewer.Npc, "npc:stranger"));
    }

    [Fact]
    public void Common_knowledge_is_known_to_everyone()
    {
        var store = Store();
        var d = Draft("world", Predicates.StatesThat, value: "the spring tide is in five days");
        d.Knowers.Add(Ids.Everyone);
        var f = store.Assert(d).Fact!;
        Assert.True(f.KnownTo("npc:anyone"));
        Assert.True(f.PartyKnows());
    }

    [Fact]
    public void Knowledge_spreads_only_by_adding_a_knower_with_an_event()
    {
        var store = Store();
        var f = store.Assert(new FactDraft { Subject = "npc:a", Predicate = Predicates.StatesThat, Value = "x", EventId = "ev:1" }).Fact!;
        Assert.False(f.KnownTo("npc:b"));
        Assert.True(store.AddKnower(f.Id, "npc:b", "ev:7", "was told"));
        Assert.False(store.AddKnower(f.Id, "npc:b", "ev:8"));
        Assert.True(f.KnownTo("npc:b"));
        Assert.Equal("ev:7", f.Knowers.Single().LearnedEvent);
        Assert.Contains(f, store.KnownTo("npc:b"));
    }

    [Fact]
    public void AsOf_reads_past_world_time()
    {
        var store = Store();
        var a = Draft("npc:a", Predicates.LocatedAt, "loc:town"); a.ValidFrom = 0;
        var first = store.Assert(a).Fact!;
        var b = Draft("npc:a", Predicates.LocatedAt, "loc:marsh"); b.ValidFrom = 1000; b.Supersedes = first.Id;
        store.Assert(b);
        Assert.Equal("loc:town", store.AsOf(500).Single().Object);
        Assert.Equal("loc:marsh", store.AsOf(1500).Single().Object);
    }

    [Fact]
    public void Retire_ends_a_fact_without_a_successor()
    {
        var store = Store();
        var f = store.Assert(Draft("npc:a", Predicates.Wants, value: "revenge")).Fact!;
        Assert.True(store.Retire(f.Id, 300));
        Assert.False(f.IsLive);
        Assert.False(store.Retire(f.Id, 400));
    }

    [Fact]
    public void Store_round_trips_through_json()
    {
        var store = Store();
        store.Assert(Draft("npc:a", Predicates.LocatedAt, "loc:town"));
        var d = Draft("npc:a", Predicates.LocatedAt, "loc:marsh"); d.AutoSupersede = true;
        store.Assert(d);
        string json = Json.Serialize(store);
        var back = Json.Deserialize<FactStore>(json);
        Assert.Equal(json, Json.Serialize(back));
        Assert.Equal("loc:marsh", back.LiveValue("npc:a", Predicates.LocatedAt));
        Assert.Equal("f:0003", back.Assert(Draft("npc:b", Predicates.Wants, value: "x")).Fact!.Id);
    }

    [Fact]
    public void Bootstrap_seeds_truths_secrets_and_knowers_from_the_bible()
    {
        var s = Sample.State(beginScene: false);
        var secret = s.Facts.Get("sec:alive")!;
        Assert.False(secret.PartyKnows());
        Assert.True(secret.KnownTo("npc:pilot"));
        Assert.True(secret.KnownTo("npc:keeper"));
        Assert.False(secret.KnownTo("npc:chair"));
        Assert.False(secret.KnownTo("npc:eeler"));                     // his own daughter does not know
        Assert.True(s.Facts.Get("tru:spring_tide")!.PartyKnows());
        Assert.False(s.Facts.Get("tru:cut_floods")!.PartyKnows());
        Assert.Equal("missing", s.Facts.LiveValue("npc:pilot", Predicates.Status));
        Assert.Null(s.Facts.LiveValue("npc:pilot", Predicates.LocatedAt));  // missing people have no public whereabouts
        Assert.Equal("loc:counting_house", s.Facts.LiveValue("npc:chair", Predicates.LocatedAt));
        Assert.NotNull(s.Trackers.Secret("sec:own_eeler"));
        Assert.All(s.Facts.Facts, f => Assert.Equal(Ids.GenesisEvent, f.EventId));
    }
}
