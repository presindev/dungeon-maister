using Dm.Core.Common;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;

namespace Dm.Core.Tests.Story.Context;

/// <summary>
/// Retrieval tests in the must_load / must_not_load style of the knowledge research: every scenario plants decoys
/// (a dead NPC with the same first name, a superseded fact, a secret the speaker does not know, a kept promise)
/// and asserts on ids, not on prose.
/// </summary>
public class ContextSelectionTests
{
    private sealed class World
    {
        public StoryState S = Sample.State();
        public string ClerkShort = "", DeadClerk = "npc:old_clerk", OldFact = "", NewFact = "", KeptPromise = "", DuePromise = "", LaterPromise = "";
    }

    private static World Build()
    {
        var w = new World();
        var s = w.S;
        w.ClerkShort = s.Bible.Npc("npc:clerk")!.ShortName!;

        // Decoy 1: a dead man with the same first name as the clerk standing in front of the party.
        s.Register.Add(new Entity { Id = w.DeadClerk, Kind = EntityKinds.Npc, Name = w.ClerkShort + " Oldcastle", ShortName = w.ClerkShort, OneLine = "the previous committee clerk, drowned two winters ago", IntroducedEvent = "ev:0002", KnownToParty = true, Sheet = new NpcSheet { Role = "former clerk" } });
        s.Facts.Assert(new FactDraft { Subject = w.DeadClerk, Predicate = Predicates.Status, Value = "dead", EventId = "ev:0002", Visibility = FactVisibility.Party });

        // Decoy 2: a superseded fact about the strongbox.
        var old = s.Facts.Assert(new FactDraft { Subject = "item:strongbox", Predicate = Predicates.Describes, Value = "is sealed with the committee's wax", EventId = "ev:0003", Visibility = FactVisibility.Party, EvidenceQuote = "sealed" }).Fact!;
        var cur = s.Facts.Assert(new FactDraft { Subject = "item:strongbox", Predicate = Predicates.Describes, Value = "has had its seal cut", EventId = "ev:0004", Visibility = FactVisibility.Party, Supersedes = old.Id, EvidenceQuote = "cut" }).Fact!;
        w.OldFact = old.Id; w.NewFact = cur.Id;

        // Decoy 4: a promise that was kept, next to one that is due now and one due later.
        var ctx = new ValidationContext { State = s, EventId = "ev:0005" };
        string Promise(string by, string terms, long due)
        {
            var r = new DmResponse { Narration = "x." };
            r.Proposals.Add(new Proposal { Kind = ProposalKinds.MakePromise, By = by, To = Ids.Party, Terms = terms, DueWorldMinutes = due, Quote = "x." });
            var v = CanonValidator.Validate(r, ctx);
            Assert.True(v.Ok, v.RenderRepairInstructions());
            return CanonWriter.Apply(r, v, ctx).Applied.Single().Id;
        }
        w.KeptPromise = Promise("npc:clerk", "will read the open minutes aloud", 630);
        w.DuePromise = Promise("npc:eeler", "will pole the party out to the marsh at the turn of the tide", 700);
        w.LaterPromise = Promise("npc:auctioneer", "will hold lot six until tomorrow", 3000);
        s.Trackers.ResolvePromise(w.KeptPromise, PromiseStatus.Kept, "ev:0006", "he read them");
        s.Scene.WorldMinutes = 720;
        return w;
    }

    private static ContextPacket Assemble(StoryState s, string utterance, ContextTask task = ContextTask.AdjudicateAction, string? speaker = null, ContextBudgets? budgets = null) =>
        ContextAssembler.Assemble(s, new ContextRequest { Task = task, PlayerUtterance = utterance, SpeakerNpcId = speaker, Budgets = budgets ?? new ContextBudgets() });

    private static void MustLoad(ContextPacket p, params string[] ids) { foreach (var id in ids) Assert.True(p.Manifest.Loaded(id), $"must_load {id}; cards: {string.Join(", ", p.Manifest.Cards.Select(c => c.Id))}"); }
    private static void MustNotLoadCard(ContextPacket p, params string[] ids) { foreach (var id in ids) Assert.True(p.Manifest.Card(id) is null && !p.Manifest.Layer(Layers.Cards)!.Ids.Contains(id), $"must_not_load {id}"); }

    [Fact]
    public void Everyone_present_is_loaded_brief_without_being_mentioned()
    {
        var p = Assemble(Sample.State(), "I look around.");
        foreach (var id in new[] { "loc:town", "npc:auctioneer", "npc:eeler", "npc:clerk", "pc:juno", "pc:brannoc" })
        {
            Assert.Equal(CardForm.Brief, p.Manifest.Card(id)!.Form);
            Assert.Equal("present", p.Manifest.Card(id)!.Reason);
        }
        MustNotLoadCard(p, "npc:chair", "npc:pilot", "loc:works");
    }

    [Fact]
    public void A_mentioned_entity_gets_a_full_card_and_one_hop_of_neighbours()
    {
        var s = Sample.State();
        s.Register.Get("npc:chair")!.KnownToParty = true;
        var p = Assemble(s, $"What do we know about {s.Bible.Npc("npc:chair")!.Name}?");
        Assert.Equal(CardForm.Full, p.Manifest.Card("npc:chair")!.Form);
        Assert.StartsWith("seed:", p.Manifest.Card("npc:chair")!.Reason);
        Assert.Equal("hop:npc:chair:located_at", p.Manifest.Card("loc:counting_house")!.Reason);
        Assert.Equal(CardForm.Brief, p.Manifest.Card("loc:counting_house")!.Form);
        // One hop, not two: the people who live in the counting house are not pulled in.
        MustNotLoadCard(p, "npc:surveyor");
    }

    [Fact]
    public void Hops_do_not_go_through_hubs()
    {
        var p = Assemble(Sample.State(), "I talk to the clerk");
        // member_of is not a link predicate: seeding one committee member must not drag in the faction and all its members.
        MustNotLoadCard(p, "fac:board", "npc:chair", "npc:surveyor");
    }

    [Fact]
    public void Decoy_dead_npc_with_the_same_first_name_is_not_loaded()
    {
        var w = Build();
        var p = Assemble(w.S, $"I ask {w.ClerkShort} what the minutes say");
        MustLoad(p, "npc:clerk");
        Assert.Equal(CardForm.Full, p.Manifest.Card("npc:clerk")!.Form);
        MustNotLoadCard(p, w.DeadClerk);
        var hit = Assert.Single(p.Manifest.AliasHits);
        Assert.Equal("npc:clerk", hit.EntityId);
        Assert.Equal(new[] { w.DeadClerk }, hit.Alternatives.ToArray());
        Assert.Contains("could also mean", p.Section(Layers.Cards));          // the DM is told about the ambiguity
        Assert.Contains("(dead)", p.Section(Layers.Cards));
    }

    [Fact]
    public void The_dead_namesake_is_loaded_when_named_in_full()
    {
        var w = Build();
        var p = Assemble(w.S, $"What happened to {w.ClerkShort} Oldcastle?");
        Assert.Equal(CardForm.Full, p.Manifest.Card(w.DeadClerk)!.Form);
        Assert.Contains("dead", p.Section(Layers.Cards));
    }

    [Fact]
    public void Decoy_superseded_fact_is_not_loaded()
    {
        var w = Build();
        var p = Assemble(w.S, "I examine the strongbox");
        MustLoad(p, "item:strongbox", w.NewFact);
        Assert.False(p.Manifest.Loaded(w.OldFact));
        Assert.DoesNotContain("sealed with the committee's wax", p.Render());
        Assert.Contains("has had its seal cut", p.Render());
    }

    [Fact]
    public void Decoy_kept_promise_is_not_loaded_but_the_due_one_is_without_being_mentioned()
    {
        var w = Build();
        var p = Assemble(w.S, "I examine the strongbox");
        MustLoad(p, w.DuePromise);
        Assert.Equal("due", p.Manifest.Card(w.DuePromise)!.Reason);
        Assert.Equal(CardForm.Full, p.Manifest.Card(w.DuePromise)!.Form);
        Assert.Contains("DUE: promise " + w.DuePromise, p.Section(Layers.SceneStory));
        Assert.False(p.Manifest.Loaded(w.KeptPromise));
        // Not due and nobody mentioned its maker: no card. An open promise made by or to the party is still named in one
        // line of the scene state, because the player may ask about it at any time (long-play finding).
        Assert.Null(p.Manifest.Card(w.LaterPromise));
    }

    [Fact]
    public void An_open_promise_comes_along_when_its_maker_is_mentioned()
    {
        var w = Build();
        var p = Assemble(w.S, "I ask the auctioneer to wait");
        Assert.Equal("hop:npc:auctioneer:promise", p.Manifest.Card(w.LaterPromise)!.Reason);
        Assert.False(p.Manifest.Loaded(w.KeptPromise));
    }

    [Fact]
    public void Decoy_secret_the_speaker_does_not_know_is_absent_from_an_npc_reply()
    {
        var w = Build();
        var p = Assemble(w.S, "Where is your father?", ContextTask.NpcReply, "npc:eeler");
        string text = p.Render();
        Assert.Equal("speaker", p.Manifest.Card("npc:eeler")!.Reason);
        foreach (var secret in new[] { "sec:alive", "sec:short_chain", "sec:within_tolerance", "sec:own_auctioneer" }) Assert.False(p.Manifest.Loaded(secret), secret);
        Assert.DoesNotContain("drowned store", text);
        Assert.DoesNotContain("one link short", text);
        Assert.DoesNotContain("within tolerance", text);
        Assert.DoesNotContain("CAMPAIGN BRIEF", text);                          // no L1 at all for an NPC
        Assert.DoesNotContain("clue", text);
        Assert.DoesNotContain("(DM-only)", text);
        Assert.True(p.Manifest.Loaded("sec:own_eeler"));                        // her own secret is hers to speak from
    }

    [Fact]
    public void An_npc_who_knows_a_secret_gets_it_in_their_reply_context()
    {
        var s = Sample.State();
        s.EnterScene("npc:keeper", "ev:0002");
        var p = Assemble(s, "Who is the bread for?", ContextTask.NpcReply, "npc:keeper");
        Assert.True(p.Manifest.Loaded("sec:alive"));
        Assert.False(p.Manifest.Loaded("sec:within_tolerance"));
    }

    [Fact]
    public void Npc_view_holds_only_what_that_npc_knows()
    {
        var s = Sample.State();
        var eeler = NpcView.For(s, "npc:eeler");
        Assert.DoesNotContain(eeler.KnownFacts, f => f.Id is "sec:alive" or "sec:short_chain" or "sec:within_tolerance" or "tru:cut_floods");
        Assert.Contains(eeler.KnownFacts, f => f.Id == "sec:own_eeler");
        Assert.Contains(eeler.KnownFacts, f => f.Id == "tru:spring_tide");
        Assert.Contains("sec:within_tolerance", eeler.DoesNotKnow);              // deny list for the validator, not for the prompt
        Assert.DoesNotContain("sec:alive", eeler.Text);
        Assert.DoesNotContain("drowned store", eeler.Text);
        Assert.Contains("# YOU", eeler.Text);
        Assert.Contains(s.Bible.Npc("npc:eeler")!.Voice.Sample, eeler.Text);

        var keeper = NpcView.For(s, "npc:keeper");
        Assert.Contains(keeper.KnownFacts, f => f.Id == "sec:alive");
        Assert.DoesNotContain("sec:alive", keeper.DoesNotKnow);
    }

    [Fact]
    public void Npc_view_updates_when_the_npc_learns_something()
    {
        var s = Sample.State();
        s.Facts.AddKnower("sec:alive", "npc:eeler", "ev:0042", "the keeper told her");
        var view = NpcView.For(s, "npc:eeler");
        Assert.Contains(view.KnownFacts, f => f.Id == "sec:alive");
        Assert.Contains("drowned store", view.Text);
    }

    [Fact]
    public void The_interpreter_sees_only_what_the_party_knows()
    {
        var s = Sample.State();
        var p = Assemble(s, $"is {s.Bible.Npc("npc:pilot")!.Name} around?", ContextTask.InterpretInput);
        Assert.Null(p.Manifest.Layer(Layers.Brief));
        MustNotLoadCard(p, "npc:pilot", "sec:alive");
        Assert.DoesNotContain("DM-only", p.Render());
        Assert.DoesNotContain("drowned store", p.Render());
        Assert.NotEmpty(p.Manifest.Misses);                                      // the party has not met him: an unknown name, not a lookup
    }

    [Fact]
    public void An_unknown_reference_is_reported_as_a_miss_with_the_nearest_entity()
    {
        var s = Sample.State();
        var p = Assemble(s, "I look for the jovial stranger");
        var miss = Assert.Single(p.Manifest.Misses);
        Assert.Equal("npc:auctioneer", miss.NearestId);
        Assert.Contains("register: no entity matches \"jovial stranger\". Nearest: " + s.Bible.Npc("npc:auctioneer")!.Name, p.Section(Layers.Cards));
        Assert.Contains("do not invent a history", p.Section(Layers.Cards));
    }

    [Fact]
    public void A_wholly_unknown_name_is_a_miss_without_a_nearest()
    {
        var p = Assemble(Sample.State(), "We ask about Zorvath");
        var miss = Assert.Single(p.Manifest.Misses);
        Assert.Equal("Zorvath", miss.Phrase);
        Assert.Null(miss.NearestId);
    }

    [Fact]
    public void A_player_phrase_alias_seeds_the_entity_from_then_on()
    {
        var s = Sample.State();
        s.Register.Get("npc:chair")!.KnownToParty = true;
        Assert.Null(Assemble(s, "I bet that ledger witch is behind this").Manifest.Card("npc:chair"));
        s.Register.AddAlias("npc:chair", "that ledger witch", AliasKinds.PlayerPhrase, "utt:00007");
        var p = Assemble(s, "i bet that ledger witch is behind this");
        Assert.Equal(CardForm.Full, p.Manifest.Card("npc:chair")!.Form);
        Assert.Equal("seed:that ledger witch", p.Manifest.Card("npc:chair")!.Reason);
    }

    [Fact]
    public void Spanish_input_without_accents_or_capitals_seeds_the_right_entity()
    {
        var s = Sample.State();
        s.Register.Add(new Entity { Id = "npc:inigo", Kind = EntityKinds.Npc, Name = "Íñigo Peñalver", ShortName = "Íñigo", OneLine = "escribano del concejo", KnownToParty = true, IntroducedEvent = "ev:0002" });
        s.Register.AddAlias("npc:inigo", "el escribano", AliasKinds.Description);
        Assert.Equal(CardForm.Full, Assemble(s, "le pregunto a inigo por la deuda").Manifest.Card("npc:inigo")!.Form);
        Assert.Equal(CardForm.Full, Assemble(s, "¿Qué sabe el escribano?").Manifest.Card("npc:inigo")!.Form);
        Assert.Equal(CardForm.Full, Assemble(s, "busco a PEÑALVER").Manifest.Card("npc:inigo")!.Form);
    }

    [Fact]
    public void Secrets_about_the_people_and_place_in_scene_are_loaded_for_the_dm_only()
    {
        var p = Assemble(Sample.State(), "I look around.");
        Assert.Equal("secret_here", p.Manifest.Card("sec:within_tolerance")!.Reason);      // the clerk is here and it is about him
        MustNotLoadCard(p, "sec:alive");                                                   // about people and places elsewhere
        Assert.Contains("clue available here", p.Section(Layers.SceneStory));
        Assert.Contains("[clue:coiled_line]", p.Section(Layers.SceneStory));
        Assert.DoesNotContain("[clue:night_lamp]", p.Section(Layers.SceneStory));          // anchored at the works
    }

    [Fact]
    public void Used_clues_and_clues_for_revealed_secrets_stop_being_offered()
    {
        var s = Sample.State();
        s.CluesUsed.Add("clue:coiled_line");
        s.Trackers.RevealSecret("sec:within_tolerance", "ev:0009");
        string scene = Assemble(s, "I look around.").Section(Layers.SceneStory);
        Assert.DoesNotContain("[clue:coiled_line]", scene);
        Assert.DoesNotContain("[clue:missing_page]", scene);
        Assert.DoesNotContain("[clue:tolerance_phrase]", scene);
    }

    [Fact]
    public void Pending_portents_are_loaded_as_due()
    {
        var s = Sample.State();
        s.Trackers.TickClock("clk:board_cut", 1, "a day passed", "ev:0008", 700, 1);
        var p = Assemble(s, "I look around.");
        Assert.Equal("due", p.Manifest.Card("clk:board_cut")!.Reason);
        Assert.Contains("PORTENT to show (clk:board_cut segment 2)", p.Section(Layers.SceneStory));
        s.Trackers.Clock("clk:board_cut")!.PortentsDelivered = 2;
        Assert.Null(Assemble(s, "I look around.").Manifest.Card("clk:board_cut"));
    }

    [Fact]
    public void The_manifest_records_layers_ids_tokens_and_budgets()
    {
        var s = Sample.State();
        s.Transcript.Add("player", "pc:juno", "Juno", "I object to lot six.", 10, s.Scene.SceneId, 600);
        var p = Assemble(s, "I talk to the clerk");
        var m = p.Manifest;
        Assert.Equal("AdjudicateAction", m.Task);
        Assert.Equal(new[] { "L1", "L3", "L4", "L2S" }, m.Layers.Select(l => l.Layer).ToArray());
        Assert.All(m.Layers, l => Assert.True(l.Tokens > 0 && l.Tokens <= l.Budget, $"{l.Layer} {l.Tokens}/{l.Budget}"));
        Assert.Equal(p.Sections.Sum(x => x.Tokens), m.TotalTokens);
        Assert.Contains("utt:00001", m.Layer(Layers.History)!.Ids);
        Assert.Contains("npc:clerk", m.AllIds());
        // Everything the manifest lists is actually in the prompt, and vice versa for cards.
        string text = p.Render();
        Assert.All(m.Cards, c => Assert.Contains(c.Id, text));
        Assert.Equal(text, Assemble(s, "I talk to the clerk").Render());         // deterministic
        Json.Serialize(m);
    }

    [Fact]
    public void Budget_trimming_degrades_then_drops_lowest_priority_and_never_drops_what_is_present_or_due()
    {
        var w = Build();
        var s = w.S;
        s.Register.Get("npc:chair")!.KnownToParty = true;
        string utterance = $"I ask the clerk about {s.Bible.Npc("npc:chair")!.Name}, the strongbox and the old works";
        var roomy = Assemble(s, utterance);
        Assert.DoesNotContain(roomy.Manifest.Trimmed, t => t.Layer == Layers.Cards);
        Assert.Equal(CardForm.Full, roomy.Manifest.Card("npc:chair")!.Form);
        Assert.NotNull(roomy.Manifest.Card("loc:counting_house"));

        var tight = Assemble(s, utterance, budgets: new ContextBudgets { Cards = 420 });
        var m = tight.Manifest;
        Assert.NotEmpty(m.Trimmed);
        Assert.Contains(m.Trimmed, t => t.Action == "dropped" && t.Id == "loc:counting_house");       // a hop goes first
        foreach (var id in new[] { "loc:town", "npc:auctioneer", "npc:eeler", "npc:clerk", "pc:juno", "pc:brannoc" }) Assert.NotNull(m.Card(id));
        Assert.NotNull(m.Card(w.DuePromise));
        Assert.True(m.Layer(Layers.Cards)!.Tokens < roomy.Manifest.Layer(Layers.Cards)!.Tokens);
        // What was cut is listed, so a wrong answer can be traced to a missing card.
        Assert.All(m.Trimmed.Where(t => t.Action == "dropped"), t => Assert.Null(m.Card(t.Id)));
        Assert.All(m.Trimmed, t => Assert.False(string.IsNullOrWhiteSpace(t.Reason)));
    }

    [Fact]
    public void Full_cards_are_capped()
    {
        var s = Sample.State();
        foreach (var e in s.Register.Entities) e.KnownToParty = true;
        var names = new[] { "npc:chair", "npc:surveyor", "npc:keeper" }.Select(id => s.Bible.Npc(id)!.Name);
        var p = Assemble(s, "Tell me about " + string.Join(", ", names) + " and the clerk", budgets: new ContextBudgets { MaxFullCards = 2, Cards = 6000 });
        Assert.Equal(2, p.Manifest.Cards.Count(c => c.Form == CardForm.Full));
        Assert.Contains(p.Manifest.Trimmed, t => t.Action == "degraded_to_brief");
    }

    [Fact]
    public void The_brief_is_trimmed_to_its_budget_and_says_what_it_dropped()
    {
        var s = Sample.State();
        var p = ContextAssembler.Assemble(s, new ContextRequest { PlayerUtterance = "I look around.", Budgets = new ContextBudgets { Brief = 900 } });
        Assert.True(p.Manifest.Layer(Layers.Brief)!.Tokens <= 900, p.Manifest.Layer(Layers.Brief)!.Tokens.ToString());
        Assert.Contains(p.Manifest.Trimmed, t => t.Layer == Layers.Brief);
        Assert.Contains("premise:", p.Section(Layers.Brief));                    // the core survives
    }

    [Fact]
    public void Task_contracts_differ()
    {
        var s = Sample.State();
        var note = new DramaManager().BuildNote(s);
        ContextPacket For(ContextTask t) => ContextAssembler.Assemble(s, new ContextRequest { Task = t, PlayerUtterance = "I talk to the clerk", SpeakerNpcId = "npc:clerk", DirectorNote = note });
        Assert.NotNull(For(ContextTask.AdjudicateAction).Manifest.Layer(Layers.Director));
        Assert.Null(For(ContextTask.NpcReply).Manifest.Layer(Layers.Director));
        Assert.Null(For(ContextTask.CombatNarration).Manifest.Layer(Layers.Brief));
        var world = For(ContextTask.AdvanceWorld);
        Assert.NotNull(world.Manifest.Card("clk:board_cut"));
        Assert.NotNull(world.Manifest.Card("clk:pans_rising"));
        Assert.Null(world.Manifest.Card("npc:auctioneer"));                      // no present cards off-screen
        Assert.Throws<ArgumentException>(() => ContextAssembler.Assemble(s, new ContextRequest { Task = ContextTask.NpcReply, PlayerUtterance = "hi" }));
    }

    [Fact]
    public void The_dm_brief_marks_secrets_and_the_party_brief_omits_them()
    {
        var s = Sample.State();
        string dm = BibleBrief.Render(s, dmOnly: true, 1200);
        string party = BibleBrief.Render(s, dmOnly: false, 1200);
        Assert.Contains("secrets index (DM-ONLY", dm);
        Assert.Contains("[sec:alive]", dm);
        Assert.DoesNotContain("sec:", party);
        Assert.DoesNotContain("tru:cut_floods", party);
        Assert.Contains("[tru:spring_tide]", party);
    }
}

public class HistoryTests
{
    [Fact]
    public void Transcript_is_a_ring_with_stable_ids()
    {
        var t = new Transcript { Capacity = 3 };
        for (int i = 1; i <= 5; i++) t.Add("player", "pc:juno", "Juno", $"line {i}", i, "scn:0001", 600);
        Assert.Equal(new[] { "utt:00003", "utt:00004", "utt:00005" }, t.Items.Select(u => u.Id).ToArray());
        Assert.Null(t.Get("utt:00001"));
        Assert.Equal("line 4", t.Get("utt:00004")!.Text);
    }

    [Fact]
    public void Recent_respects_count_budget_and_scene_and_keeps_order()
    {
        var t = new Transcript();
        for (int i = 1; i <= 6; i++) t.Add(i % 2 == 0 ? "dm" : "player", null, i % 2 == 0 ? "DM" : "Juno", new string('x', 40), i, i <= 2 ? "scn:0001" : "scn:0002", 600);
        Assert.Equal(new[] { "utt:00004", "utt:00005", "utt:00006" }, t.Recent(3, 10_000).Select(u => u.Id).ToArray());
        Assert.Equal(2, t.Recent(12, 32).Count);                                  // 16 tokens each
        Assert.Single(t.Recent(12, 1));                                           // always at least the latest
        Assert.Equal(4, t.Recent(12, 10_000, "scn:0002").Count);
        Assert.Contains("[utt:00006] DM:", Transcript.Render(t.Recent(1, 100)));
    }

    [Fact]
    public void Summaries_are_derived_ranged_and_replaceable()
    {
        var store = new SummaryStore();
        var a = store.Put(SummaryLevel.Scene, 1, 20, "The auction began.", "scn:0001");
        var again = store.Put(SummaryLevel.Scene, 1, 20, "The auction began; lot six was disputed.", "scn:0001");
        Assert.Equal(a.Id, again.Id);                                             // same range: regenerated, not duplicated
        Assert.Single(store.Items);
        store.Put(SummaryLevel.Scene, 21, 40, "The party crossed the causeway.", "scn:0002");
        Assert.Equal("The auction began; lot six was disputed.", store.ForScene("scn:0001")!.Text);
        Assert.Equal(new[] { "scn:0001" }, store.PreviousScenes(3, "scn:0002").Select(s => s.SceneId).ToArray());
        Assert.Throws<ArgumentException>(() => store.Put(SummaryLevel.Scene, 9, 3, "x"));
    }

    [Fact]
    public void Summary_gaps_show_unsummarised_event_ranges()
    {
        var store = new SummaryStore();
        store.Put(SummaryLevel.Scene, 1, 20, "a", "scn:0001");
        store.Put(SummaryLevel.Scene, 31, 40, "b", "scn:0003");
        Assert.Equal(new[] { (21L, 30L), (41L, 55L) }, store.Gaps(55).ToArray());
        store.DropAll();
        Assert.Equal(new[] { (1L, 55L) }, store.Gaps(55).ToArray());
    }

    [Fact]
    public void Dm_only_summaries_are_hidden_from_party_views()
    {
        var s = Sample.State();
        s.Summaries.Put(SummaryLevel.Scene, 1, 9, "The pilot watched from the works.", "scn:0000", partyVisible: false);
        s.Summaries.Put(SummaryLevel.Scene, 1, 9, "The party arrived at the quay.", "scn:0000");
        var dm = ContextAssembler.Assemble(s, new ContextRequest { Task = ContextTask.OpenScene });
        Assert.Contains("The party arrived at the quay.", dm.Section(Layers.History));
        Assert.Contains("The pilot watched", dm.Section(Layers.History));
        Assert.Null(s.Summaries.PreviousScenes(3, null, partyOnly: true).FirstOrDefault(x => !x.PartyVisible));
    }

    [Fact]
    public void What_was_said_earlier_with_the_people_here_is_kept_after_it_leaves_the_recent_lines()
    {
        var s = Sample.State();
        string npc = s.Scene.Present.First(id => Ids.Is(id, Ids.Npc));
        string name = s.Register.Get(npc)!.Name;
        long seq = 1;
        void Add(string kind, string? id, string who, string text) => s.Transcript.Add(kind, id, who, text, seq++, s.Scene.SceneId, 600);
        Add("player", "pc:juno", "Juno", $"{name}, the bunk by the stove is mine.");
        Add("npc", npc, name, "The bunk by the stove, then. It is written.");
        Add("npc", "npc:somebody_far", "Somebody", "I am not here.");
        Add("player", "pc:juno", "Juno", "I look at the ceiling.");
        for (int i = 0; i < 40; i++) Add("dm", null, "DM", "Rain.");

        string history = ContextAssembler.Assemble(s, new ContextRequest { PlayerUtterance = $"{name}, I slept in the cart." }).Section(Layers.History);
        Assert.Contains("the bunk by the stove is mine", history);
        Assert.Contains("It is written.", history);
        Assert.DoesNotContain("I am not here.", history);
        Assert.DoesNotContain("I look at the ceiling.", history);
        string npcView = ContextAssembler.Assemble(s, new ContextRequest { Task = ContextTask.NpcReply, SpeakerNpcId = npc, PlayerUtterance = "Well?" }).Section(Layers.History);
        Assert.DoesNotContain("the bunk by the stove is mine", npcView);
    }

    [Fact]
    public void Recent_exchanges_are_truncated_to_budget_and_recorded()
    {
        var s = Sample.State();
        for (int i = 1; i <= 10; i++) s.Transcript.Add("player", "pc:juno", "Juno", new string('y', 200), i, s.Scene.SceneId, 600);
        var p = ContextAssembler.Assemble(s, new ContextRequest { PlayerUtterance = "I wait.", Budgets = new ContextBudgets { RecentExchanges = 150 } });
        Assert.Contains(p.Manifest.Trimmed, t => t.Id == "recent_exchanges" && t.Action == "truncated");
        Assert.Contains("utt:00010", p.Manifest.Layer(Layers.History)!.Ids);
        Assert.DoesNotContain("utt:00001", p.Manifest.Layer(Layers.History)!.Ids);
    }
}
