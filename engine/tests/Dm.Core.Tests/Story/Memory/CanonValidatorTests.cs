using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Memory;

namespace Dm.Core.Tests.Story.Memory;

public class CanonValidatorTests
{
    private readonly StoryState _s = Sample.State();
    private string Chair => _s.Bible.Npc("npc:chair")!.Name;
    private string Clerk => _s.Bible.Npc("npc:clerk")!.Name;
    private string ClerkShort => _s.Bible.Npc("npc:clerk")!.ShortName!;
    private string Eeler => _s.Bible.Npc("npc:eeler")!.ShortName!;
    private string Town => _s.Bible.Location("loc:town")!.Name;

    private ValidationContext Ctx(bool supplied = false) => new()
    {
        State = _s, EventId = "ev:0100", BanList = Sample.Names.BanList,
        SuppliedIds = supplied ? ContextAssembler.Assemble(_s, new ContextRequest { PlayerUtterance = "I ask the clerk about the strongbox" }).Manifest.AllIds() : null,
    };

    private ValidationResult Run(DmResponse r, ValidationContext? ctx = null) => CanonValidator.Validate(r, ctx ?? Ctx());

    private static DmResponse Say(string narration, params Proposal[] proposals) => new() { Narration = narration, Proposals = proposals.ToList() };

    [Fact]
    public void A_grounded_response_passes()
    {
        string narration = $"{ClerkShort} closes the minute book on one finger. The strongbox sits on the trestle, lot six, with a tide-stained label.";
        var r = Say(narration, new Proposal
        {
            Kind = ProposalKinds.EstablishFact, Subject = "item:strongbox", Predicate = Predicates.Describes, Value = "has a tide-stained label",
            Quote = "lot six, with a tide-stained label",
        });
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:clerk", Text = "Strictly speaking, the lot is disputed the moment anyone says so." });
        r.CitedIds.AddRange(new[] { "npc:clerk", "item:strongbox", "tru:nine_days" });
        var result = Run(r, Ctx(supplied: true));
        Assert.True(result.Ok, result.RenderRepairInstructions());
        Assert.DoesNotContain(result.UnknownNames, u => u.Strong);
    }

    // ---- citations ---------------------------------------------------------------------------------------

    [Fact]
    public void Citing_an_id_that_does_not_exist_is_rejected()
    {
        var r = Say("The bell rings.");
        r.CitedIds.Add("npc:ghost");
        Assert.True(Run(r).Has("CITATION_UNKNOWN"));
    }

    [Fact]
    public void Citing_a_real_id_that_was_not_in_the_context_is_rejected()
    {
        var r = Say("The bell rings.");
        r.CitedIds.Add("sec:alive");              // exists, but the clerk-and-strongbox context never loaded it as a card
        r.CitedIds.Add("npc:surveyor");
        var result = Run(r, Ctx(supplied: true));
        Assert.Contains(result.Rejections, x => x.Code == "CITATION_NOT_SUPPLIED" && x.Ids.Contains("npc:surveyor"));
    }

    [Fact]
    public void Proposal_references_are_checked_like_citations()
    {
        var result = Run(Say("The bell rings.", new Proposal { Kind = ProposalKinds.EstablishFact, Subject = "npc:nobody", Predicate = Predicates.Wants, Value = "x", Quote = "The bell rings." }));
        Assert.Contains(result.Rejections, x => x.Code == "CITATION_UNKNOWN" && x.Proposal == 0);
    }

    // ---- names -------------------------------------------------------------------------------------------

    [Fact]
    public void An_invented_name_in_narration_is_rejected_and_returned()
    {
        var result = Run(Say($"Behind the trestles stands Captain Zorvath Hale, watching {ClerkShort} write."));
        Assert.True(result.Has("NAME_UNKNOWN"));
        var unknown = Assert.Single(result.UnknownNames);
        Assert.Equal("Captain Zorvath Hale", unknown.Phrase);
        Assert.True(unknown.Strong);
        Assert.True(result.NarrationRejected);
    }

    [Fact]
    public void Registered_names_resolve_in_all_their_forms()
    {
        string family = Chair.Split(' ')[1];
        string narration = $"{Chair} is not here; people say Chairwoman {family} never comes to auctions. {Eeler} sings on, and in {Town} that counts as a bid.";
        var result = Run(Say(narration.Replace("Chairwoman ", "Mistress ")));
        Assert.True(result.Ok, result.RenderRepairInstructions());
    }

    [Fact]
    public void Two_known_names_joined_in_Spanish_are_two_names()
    {
        var both = Run(Say($"Ya solo quedan {ClerkShort} y {Town} en el papel."));
        Assert.False(both.Has("NAME_UNKNOWN"), both.RenderRepairInstructions());
        Assert.True(Run(Say($"Ya solo quedan {ClerkShort} y Zorvath Hale en el papel.")).Has("NAME_UNKNOWN"));
    }

    [Fact]
    public void Names_are_recognised_the_way_people_use_them()
    {
        _s.Register.Add(new Entity { Id = "fac:lodge", Kind = EntityKinds.Faction, Name = "The Propsetters of Brak Pit" });
        var ctx = Ctx();
        ctx.OrdinaryWord = w => w is "umpire" or "bunk" or "wind";
        foreach (string fine in new[]
        {
            $"Try {Clerk}, at the trestle.", $"Beside {ClerkShort} a lamp burns.", $"\u201cPaga {ClerkShort} y calla.\u201d", $"The room smells of the Umpire's {Clerk} and of wax.",
            $"Someone has slept in the Bunk of {Clerk}.", "Two Propsetters come in.", "A cart from Brak Pit blocks the lane.", "It is always worse on Sunday, and on Mondays too.",
        })
        {
            var ok = Run(Say(fine), ctx);
            Assert.False(ok.Has("NAME_UNKNOWN"), fine + " " + ok.RenderRepairInstructions());
        }
        foreach (string wrong in new[]
        {
            $"Beside {ClerkShort} stands Zorvath with a lamp.", $"You see Zorvath {Clerk.Split(' ')[^1]} at the door.", "Try Zorvath Hale, at the trestle.", "They serve the Bunk of Zorvath.", "He is from Brak Hollow.",
        })
            Assert.True(Run(Say(wrong), ctx).Has("NAME_UNKNOWN"), wrong);
    }

    [Fact]
    public void A_renamed_npc_is_caught_with_the_nearest_real_name()
    {
        string wrong = ClerkShort[..^1] + (ClerkShort[^1] == 'a' ? "o" : "a");
        var result = Run(Say($"You turn to {wrong} and wait."));
        var unknown = Assert.Single(result.UnknownNames);
        Assert.Equal("npc:clerk", unknown.NearestId);
        Assert.Contains(Clerk, result.Rejections.Single(x => x.Code == "NAME_UNKNOWN").Message);
    }

    [Fact]
    public void A_name_introduced_in_the_same_response_resolves_if_the_engine_minted_it()
    {
        var minted = new Dm.Core.Story.Names.NameGenerator(Sample.Names).Mint(
            new Dm.Core.Story.Names.NameRequest(Dm.Core.Story.Names.NameKind.Person, "pellish", "m"), Dm.Core.Common.Rng.FromSeed("t", "names"), _s.Names);
        var introduce = new Proposal { Kind = ProposalKinds.IntroduceEntity, EntityId = "new:bidder", Name = minted.Full, ShortName = minted.Short, EntityKind = EntityKinds.Npc, OneLine = "the committee's nominee bidder", Role = "nominee bidder", Culture = "pellish" };
        var ok = Run(Say($"A man in a good coat raises one finger. The crowd makes room for {minted.Full}, and {minted.Short} bids without looking up.", introduce));
        Assert.True(ok.Ok, ok.RenderRepairInstructions());

        introduce.Name = "Aldric Vane";
        var bad = Run(Say("The crowd makes room for Aldric Vane.", introduce));
        Assert.True(bad.Has("NAME_NOT_MINTED"));
    }

    [Fact]
    public void Plain_descriptors_can_be_introduced_without_minting()
    {
        var result = Run(Say("A ferryman leans on his pole below the quay.", new Proposal { Kind = ProposalKinds.IntroduceEntity, Name = "the ferryman", EntityKind = EntityKinds.Npc, OneLine = "a ferryman waiting for the tide", Role = "ferryman" }));
        Assert.True(result.Ok, result.RenderRepairInstructions());
    }

    [Fact]
    public void Introducing_an_existing_entity_again_is_rejected()
    {
        var result = Run(Say("The clerk looks up.", new Proposal { Kind = ProposalKinds.IntroduceEntity, Name = Clerk, EntityKind = EntityKinds.Npc, OneLine = "a clerk" }));
        Assert.True(result.Has("INTRODUCE_DUPLICATE"));
    }

    [Fact]
    public void A_sentence_initial_unknown_word_is_only_a_warning()
    {
        var result = Run(Say("Rain comes in off the estuary. Salt hangs in the air."));
        Assert.True(result.Ok);
        Assert.All(result.UnknownNames, u => Assert.False(u.Strong));
        Assert.Contains(result.Warnings, w => w.Code == "NAME_SUSPECT");
    }

    [Fact]
    public void Spanish_narration_resolves_known_names_and_flags_invented_ones()
    {
        var ok = Run(Say($"Entonces {Eeler} deja de cantar. El subastador mira a {ClerkShort}, y nadie en {Town} dice nada."));
        Assert.True(ok.Ok, ok.RenderRepairInstructions());
        var bad = Run(Say($"Entonces {Eeler} señala a Íñigo Peñalver, que espera junto al arcón."));
        Assert.Equal("Íñigo Peñalver", Assert.Single(bad.UnknownNames).Phrase);
    }

    [Fact]
    public void Culture_names_and_party_names_are_known_vocabulary()
    {
        var result = Run(Say("By Ostrel custom the wait is a full moon, as Juno has been told twice already; Brannoc counts on his fingers."));
        Assert.True(result.Ok, result.RenderRepairInstructions());
    }

    [Fact]
    public void Banned_tokens_in_narration_are_rejected()
    {
        Assert.True(Run(Say("The quay is a testament to hard lives.")).Has("BANNED_TOKEN") || Run(Say("An old lighthouse keeper watches.")).Has("BANNED_TOKEN"));
    }

    // ---- quotes ------------------------------------------------------------------------------------------

    private static Proposal Fact(string subject, string predicate, string? obj = null, string? value = null, string? quote = null) =>
        new() { Kind = ProposalKinds.EstablishFact, Subject = subject, Predicate = predicate, Object = obj, Value = value, Quote = quote };

    [Fact]
    public void A_party_visible_fact_needs_a_quote()
    {
        var result = Run(Say("The strongbox is heavier than it looks.", Fact("item:strongbox", Predicates.Describes, value: "is heavy")));
        Assert.Contains(result.Rejections, x => x.Code == "QUOTE_MISSING" && x.Proposal == 0);
    }

    [Fact]
    public void A_quote_must_be_verbatim_from_this_response()
    {
        var result = Run(Say("The strongbox is heavier than it looks.", Fact("item:strongbox", Predicates.Describes, value: "is heavy", quote: "the strongbox is very heavy")));
        Assert.True(result.Has("QUOTE_NOT_VERBATIM"));
    }

    [Fact]
    public void Quotes_tolerate_whitespace_and_typographic_quotes_and_may_come_from_dialogue()
    {
        var r = Say("The crowd goes quiet.", Fact("item:strongbox", Predicates.Describes, value: "is said to hold wages", quote: "there's   wages in that box"));
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:eeler", Text = "Everyone knows there’s wages in that box." });
        Assert.True(Run(r).Ok, Run(r).RenderRepairInstructions());
    }

    // ---- functional conflicts ----------------------------------------------------------------------------

    [Fact]
    public void An_entity_cannot_be_in_two_places()
    {
        var existing = _s.Facts.LiveTruth("npc:clerk", Predicates.LocatedAt)!;
        var p = Fact("npc:clerk", Predicates.LocatedAt, obj: "loc:counting_house", quote: "is back at his desk");
        var result = Run(Say("The clerk is back at his desk.", p));
        var rej = Assert.Single(result.Rejections, x => x.Code == "FUNCTIONAL_CONFLICT");
        Assert.Contains(existing.Id, rej.Ids);                      // both sides named: the live fact and the proposal
        Assert.Contains("proposal#0", rej.Ids);
        Assert.Contains("two places", rej.Message);

        p.Supersedes = existing.Id;
        Assert.True(Run(Say("The clerk is back at his desk.", p)).Ok);
    }

    [Fact]
    public void A_fact_the_validator_itself_named_may_be_replaced_though_it_was_not_in_the_context()
    {
        var existing = _s.Facts.LiveTruth("npc:clerk", Predicates.LocatedAt)!;
        var ctx = Ctx();
        ctx.SuppliedIds = new HashSet<string> { "npc:clerk", "loc:counting_house" };
        var p = Fact("npc:clerk", Predicates.LocatedAt, obj: "loc:counting_house", quote: "is back at his desk");
        Assert.True(Run(Say("The clerk is back at his desk.", p), ctx).Has("FUNCTIONAL_CONFLICT"));
        p.Supersedes = existing.Id;
        var result = Run(Say("The clerk is back at his desk.", p), ctx);
        Assert.True(result.Ok, result.RenderRepairInstructions());
        // Somebody else's fact is still out of bounds.
        p.Supersedes = _s.Facts.LiveTruth("item:strongbox", Predicates.HeldBy)!.Id;
        Assert.True(Run(Say("The clerk is back at his desk.", p), ctx).Has("CITATION_NOT_SUPPLIED"));
    }

    [Fact]
    public void Two_proposals_in_one_response_cannot_disagree()
    {
        var a = Fact("item:strongbox", Predicates.HeldBy, obj: "npc:clerk", quote: "The clerk takes the box");
        var b = Fact("item:strongbox", Predicates.HeldBy, obj: "npc:eeler", quote: "The clerk takes the box");
        a.Supersedes = b.Supersedes = _s.Facts.LiveTruth("item:strongbox", Predicates.HeldBy)!.Id;
        var result = Run(Say("The clerk takes the box.", a, b));
        Assert.Contains(result.Rejections, x => x.Code == "FUNCTIONAL_CONFLICT" && x.Proposal == 1);
    }

    [Fact]
    public void A_dead_npc_cannot_speak()
    {
        var dead = CanonWriter.SetState(_s, "npc:auctioneer", Predicates.Status, null, "dead", "ev:0050");
        var r = Say("The bell rings once more.");
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:auctioneer", Text = "Lot seven!" });
        var rej = Assert.Single(Run(r).Rejections, x => x.Code == "DEAD_SPEAKER");
        Assert.Contains(dead.Id, rej.Ids);
    }

    [Fact]
    public void An_absent_npc_cannot_speak_in_this_scene()
    {
        var r = Say("A voice carries over the crowd.");
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:chair", Text = "For the record, the lot stands." });
        var rej = Assert.Single(Run(r).Rejections, x => x.Code == "SPEAKER_NOT_PRESENT");
        Assert.Contains(_s.Facts.LiveTruth("npc:chair", Predicates.LocatedAt)!.Id, rej.Ids);
        Assert.Contains("two places", rej.Hint);
    }

    [Fact]
    public void Unknown_speakers_are_rejected()
    {
        var r = Say("Someone speaks.");
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:heckler", Text = "Shame!" });
        Assert.True(Run(r).Has("SPEAKER_UNKNOWN"));
    }

    [Fact]
    public void Dead_people_acting_in_narration_raise_a_warning()
    {
        CanonWriter.SetState(_s, "npc:auctioneer", Predicates.Status, null, "dead", "ev:0050");
        string name = _s.Bible.Npc("npc:auctioneer")!.ShortName!;
        var result = Run(Say($"The crowd parts and {name} smiles at you."));
        Assert.Contains(result.Warnings, w => w.Code == "DEAD_ACTING");
    }

    // ---- visibility ----------------------------------------------------------------------------------------

    [Fact]
    public void Restating_a_dm_only_secret_without_a_reveal_is_a_leak()
    {
        var result = Run(Say("You realise it at once: the pilot is alive, hiding in the drowned store of the old works and fed by the keeper."));
        var rej = Assert.Single(result.Rejections, x => x.Code == "SECRET_LEAK");
        Assert.Contains("sec:alive", rej.Ids);
        Assert.Contains("reveal_secret", rej.Hint);
    }

    [Fact]
    public void The_same_text_with_a_reveal_proposal_is_accepted()
    {
        string narration = "You realise it at once: the pilot is alive, hiding in the drowned store of the old works and fed by the keeper.";
        var result = Run(Say(narration, new Proposal { Kind = ProposalKinds.RevealSecret, SecretId = "sec:alive", Quote = "the pilot is alive, hiding in the drowned store" }));
        Assert.True(result.Ok, result.RenderRepairInstructions());
    }

    [Fact]
    public void Key_terms_catch_a_paraphrased_leak()
    {
        var result = Run(Say("Somebody mutters that the surveyor's chain was one link short, which would mean the printed table is wrong."));
        Assert.Contains(result.Rejections, x => x.Code == "SECRET_LEAK" && x.Ids.Contains("sec:short_chain"));
    }

    [Fact]
    public void Ordinary_narration_about_the_same_people_and_places_is_not_a_leak()
    {
        var result = Run(Say("Nobody has seen the pilot for nine days. The old works stand out in the tide, and the keeper walks the causeway with bread under his arm. A surveyor's chain hangs on a tent pole."));
        Assert.True(result.Ok, result.RenderRepairInstructions());
    }

    [Fact]
    public void A_clue_is_not_a_leak()
    {
        var clue = _s.Bible.Clues.First(c => c.Id == "clue:coiled_line");
        var result = Run(Say("Lot two is a skiff, 'found adrift'. Its mooring line is not snapped but untied and coiled, left-handed.",
            new Proposal { Kind = ProposalKinds.PlantClue, ClueId = clue.Id, Quote = "Its mooring line is not snapped but untied and coiled, left-handed." }));
        Assert.True(result.Ok, result.RenderRepairInstructions());
    }

    [Fact]
    public void An_npc_cannot_speak_from_a_secret_they_do_not_know()
    {
        var r = Say("She stops singing.");
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:eeler", Text = "My father is alive, hiding in the drowned store of the old works, fed by the keeper." });
        var rej = Assert.Single(Run(r).Rejections, x => x.Code == "KNOWLEDGE_BOUNDARY");
        Assert.Contains("npc:eeler", rej.Ids);
    }

    [Fact]
    public void An_npc_reply_cannot_reveal_what_the_speaker_does_not_know_or_speak_for_others()
    {
        var ctx = Ctx();
        ctx.SpeakerNpcId = "npc:eeler";
        ctx.AllowDmOnlyFacts = false;
        var r = Say("", new Proposal { Kind = ProposalKinds.RevealSecret, SecretId = "sec:within_tolerance", Quote = "They wrote it down" },
            new Proposal { Kind = ProposalKinds.EstablishFact, Subject = "npc:clerk", Predicate = Predicates.Wants, Value = "x", Visibility = FactVisibility.DmOnly, Basis = new() { "tru:nine_days" } });
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:eeler", Text = "They wrote it down and went ahead anyway." });
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:clerk", Text = "Strictly speaking, yes." });
        var result = Run(r, ctx);
        Assert.True(result.Has("KNOWLEDGE_BOUNDARY"));
        Assert.True(result.Has("DM_ONLY_NOT_ALLOWED"));
        Assert.True(result.Has("SPEAKER_NOT_ALLOWED"));
    }

    // ---- bounded deltas, clocks, promises, threads -------------------------------------------------------

    [Theory]
    [InlineData(2)]
    [InlineData(-3)]
    [InlineData(0)]
    public void Attitude_changes_are_one_step(int delta)
    {
        var result = Run(Say("She nods.", new Proposal { Kind = ProposalKinds.AdjustAttitude, NpcId = "npc:eeler", Delta = delta, Why = "the party took her side" }));
        Assert.Contains(result.Rejections, x => x.Code == "ATTITUDE_DELTA_OUT_OF_RANGE" && x.Proposal == 0);
    }

    [Fact]
    public void Attitude_cannot_be_farmed_within_a_scene()
    {
        _s.Relationships.ShiftAttitude("npc:eeler", 1, "ev:0090", "the party objected to lot six", _s.Scene.Number, 0);
        var result = Run(Say("She nods.", new Proposal { Kind = ProposalKinds.AdjustAttitude, NpcId = "npc:eeler", Delta = -1, Why = "then they laughed" }));
        Assert.True(result.Has("ATTITUDE_FARM_LIMIT"));
    }

    [Fact]
    public void Relationship_deltas_are_bounded_and_need_a_reason()
    {
        Assert.True(Run(Say("He beams.", new Proposal { Kind = ProposalKinds.AdjustRelationship, NpcId = "npc:clerk", Axis = RelationAxis.Trust, Delta = 5, Why = "flattery" })).Has("REL_DELTA_OUT_OF_RANGE"));
        Assert.True(Run(Say("He beams.", new Proposal { Kind = ProposalKinds.AdjustRelationship, NpcId = "npc:clerk", Axis = RelationAxis.Trust, Delta = 1 })).Has("REL_NO_REASON"));
        Assert.True(Run(Say("He beams.", new Proposal { Kind = ProposalKinds.AdjustRelationship, NpcId = "npc:clerk", Delta = 1, Why = "x" })).Has("REL_INCOMPLETE"));
        Assert.True(Run(Say("He beams.", new Proposal { Kind = ProposalKinds.AdjustRelationship, NpcId = "npc:clerk", Axis = RelationAxis.Trust, Delta = 1, Why = "the party told him the truth" })).Ok);
    }

    [Theory]
    [InlineData("clk:board_cut", 2, "CLOCK_TICK_OUT_OF_BOUNDS")]
    [InlineData("clk:board_cut", 0, "CLOCK_TICK_OUT_OF_BOUNDS")]
    [InlineData("clk:pans_rising", -1, "CLOCK_TICK_OUT_OF_BOUNDS")]      // already at 0
    [InlineData("clk:nothing", 1, "CITATION_UNKNOWN")]
    public void Clock_tick_requests_are_bounded(string clock, int delta, string code)
    {
        var result = Run(Say("Notices go up.", new Proposal { Kind = ProposalKinds.RequestClockTick, ClockId = clock, Delta = delta, Why = "the committee moved" }));
        Assert.True(result.Has(code), result.RenderRepairInstructions());
    }

    [Fact]
    public void A_clock_tick_needs_a_reason_and_a_valid_one_passes()
    {
        Assert.True(Run(Say("Notices go up.", new Proposal { Kind = ProposalKinds.RequestClockTick, ClockId = "clk:board_cut", Delta = 1 })).Has("CLOCK_NO_REASON"));
        Assert.True(Run(Say("Notices go up.", new Proposal { Kind = ProposalKinds.RequestClockTick, ClockId = "clk:board_cut", Delta = 1, Why = "the party walked away from the auction" })).Ok);
    }

    [Fact]
    public void A_promise_needs_promiser_promisee_terms_and_a_due_condition()
    {
        var incomplete = Run(Say("He hesitates.", new Proposal { Kind = ProposalKinds.MakePromise, By = "npc:clerk", Terms = "" }));
        var rej = Assert.Single(incomplete.Rejections, x => x.Code == "PROMISE_INCOMPLETE");
        Assert.Contains("to (promisee)", rej.Message);
        Assert.Contains("terms", rej.Message);

        var noDue = Run(Say("He hesitates.", new Proposal { Kind = ProposalKinds.MakePromise, By = "npc:clerk", To = Ids.Party, Terms = "will leave the strongroom key on his desk" }));
        Assert.True(noDue.Has("PROMISE_NO_DUE"));

        var past = Run(Say("He hesitates.", new Proposal { Kind = ProposalKinds.MakePromise, By = "npc:clerk", To = Ids.Party, Terms = "x", DueWorldMinutes = 5 }));
        Assert.True(past.Has("PROMISE_DUE_PAST"));

        var r = Say("He hesitates.", new Proposal { Kind = ProposalKinds.MakePromise, By = "npc:clerk", To = Ids.Party, Terms = "will leave the strongroom key on his desk tonight", DueWorldMinutes = 22 * 60, Quote = "I can be called away" });
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:clerk", Text = "Strictly speaking I can be called away tonight." });
        Assert.True(Run(r).Ok, Run(r).RenderRepairInstructions());
    }

    [Fact]
    public void Threads_need_reasons_and_cannot_be_duplicated()
    {
        Assert.True(Run(Say("x.", new Proposal { Kind = ProposalKinds.CloseThread, ThreadId = "thr:opening", Resolved = true })).Has("THREAD_CLOSE_NO_REASON"));
        Assert.True(Run(Say("x.", new Proposal { Kind = ProposalKinds.CloseThread, ThreadId = "thr:opening", Reason = "paid" })).Has("THREAD_CLOSE_NO_OUTCOME"));
        Assert.True(Run(Say("x.", new Proposal { Kind = ProposalKinds.OpenThread, Title = "get what the pilot owes us before it is sold" })).Has("THREAD_DUPLICATE"));
        Assert.True(Run(Say("x.", new Proposal { Kind = ProposalKinds.AdvanceThread, ThreadId = "thr:999", Reason = "x" })).Has("CITATION_UNKNOWN"));
        Assert.True(Run(Say("x.", new Proposal { Kind = ProposalKinds.OpenThread, Title = "Who is the nominee bidder?", ThreadType = "mystery" })).Ok);
    }

    [Fact]
    public void Facts_are_typed_beliefs_need_holders_and_dm_only_facts_need_a_basis()
    {
        Assert.True(Run(Say("x.", Fact("npc:clerk", "is_secretly", value: "a spy", quote: "x."))).Has("PREDICATE_UNKNOWN"));
        var belief = Fact("npc:pilot", Predicates.Status, value: "dead", quote: "He is with the water now");
        belief.FactKind = FactKind.Belief;
        var r = Say("She looks at the tide.", belief);
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:eeler", Text = "He is with the water now." });
        Assert.True(Run(r).Has("FACT_HOLDER_REQUIRED"));
        belief.Holder = "npc:eeler";
        Assert.True(Run(r).Ok, Run(r).RenderRepairInstructions());                 // a belief that he is dead does not conflict with "missing"

        var intent = Fact("npc:clerk", Predicates.Wants, value: "to be asked the right question");
        intent.Visibility = FactVisibility.DmOnly;
        Assert.True(Run(Say("x.", intent)).Has("FACT_NO_BASIS"));
        intent.Basis = new() { "sec:within_tolerance" };
        Assert.True(Run(Say("x.", intent)).Ok);
    }

    [Fact]
    public void Unknown_proposal_kinds_are_rejected_with_the_closed_list()
    {
        var rej = Assert.Single(Run(Say("x.", new Proposal { Kind = "give_item" })).Rejections);
        Assert.Equal("PROPOSAL_KIND_UNKNOWN", rej.Code);
        Assert.Contains("establish_fact", rej.Hint);
    }

    [Fact]
    public void An_anchored_clue_cannot_be_planted_elsewhere_or_twice()
    {
        Assert.True(Run(Say("A lamp moves.", new Proposal { Kind = ProposalKinds.PlantClue, ClueId = "clue:night_lamp", Quote = "A lamp moves." })).Has("CLUE_NOT_HERE"));
        _s.CluesUsed.Add("clue:coiled_line");
        Assert.True(Run(Say("The line is coiled.", new Proposal { Kind = ProposalKinds.PlantClue, ClueId = "clue:coiled_line", Quote = "The line is coiled." })).Has("CLUE_ALREADY_USED"));
        Assert.True(Run(Say("Chalk marks on a post.", new Proposal { Kind = ProposalKinds.PlantClue, ClueId = "clue:fresh_tally", Quote = "Chalk marks on a post." })).Ok);
    }

    [Fact]
    public void Repair_instructions_list_every_rejection_with_its_code()
    {
        var result = Run(Say("Zorvath Hale arrives.", new Proposal { Kind = ProposalKinds.RequestClockTick, ClockId = "clk:board_cut", Delta = 3, Why = "x" }));
        string text = result.RenderRepairInstructions();
        Assert.Contains("[NAME_UNKNOWN]", text);
        Assert.Contains("[CLOCK_TICK_OUT_OF_BOUNDS] proposal #0", text);
    }
}

public class CanonWriterTests
{
    private readonly StoryState _s = Sample.State();

    private ApplyResult Commit(DmResponse r, string ev = "ev:0100")
    {
        var ctx = new ValidationContext { State = _s, EventId = ev };
        var v = CanonValidator.Validate(r, ctx);
        return CanonWriter.Apply(r, v, ctx);
    }

    [Fact]
    public void Accepted_facts_are_committed_with_quote_event_and_witnesses()
    {
        var r = new DmResponse { Narration = "The strongbox has a tide-stained label." };
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.EstablishFact, Subject = "item:strongbox", Predicate = Predicates.Describes, Value = "has a tide-stained label", Quote = "has a tide-stained label" });
        var applied = Commit(r);
        var fact = _s.Facts.Get(applied.Applied.Single().Id)!;
        Assert.Equal("ev:0100", fact.EventId);
        Assert.Equal(FactSources.DmProposal, fact.Source);
        Assert.Equal("has a tide-stained label", fact.EvidenceQuote);
        Assert.True(fact.PartyKnows());
        Assert.True(fact.KnownTo("npc:clerk"));                    // present, so a witness
        Assert.False(fact.KnownTo("npc:chair"));                   // not in the room
        Assert.Contains(fact.Id, _s.Scene.FactsEstablished);
    }

    [Fact]
    public void Rejected_proposals_are_not_applied_but_valid_ones_in_the_same_response_are()
    {
        var r = new DmResponse { Narration = "Notices go up along the quay." };
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.RequestClockTick, ClockId = "clk:board_cut", Delta = 3, Why = "x" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.OpenThread, Title = "Who is the nominee bidder?", ThreadType = "mystery" });
        var applied = Commit(r);
        Assert.Equal(1, _s.Trackers.Clock("clk:board_cut")!.Filled);
        Assert.Equal(ProposalKinds.OpenThread, Assert.Single(applied.Applied).Kind);
        Assert.NotNull(_s.Register.Get(applied.Applied[0].Id));
    }

    [Fact]
    public void Introduced_entities_get_ids_enter_the_scene_and_can_be_referenced_in_the_same_response()
    {
        var r = new DmResponse { Narration = "A ferryman leans on his pole below the quay, waiting for the tide." };
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.IntroduceEntity, EntityId = "new:ferryman", Name = "the ferryman", EntityKind = EntityKinds.Npc, OneLine = "a ferryman waiting for the tide", Role = "ferryman" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.EstablishFact, Subject = "new:ferryman", Predicate = Predicates.Wants, Value = "the tide to turn", Quote = "waiting for the tide" });
        var applied = Commit(r);
        string id = applied.NewIds["new:ferryman"];
        Assert.Equal("npc:ferryman", id);
        Assert.Contains(id, _s.Scene.Present);
        Assert.Equal("alive", _s.Facts.LiveValue(id, Predicates.Status));
        Assert.Equal(_s.Scene.LocationId, _s.Facts.LiveValue(id, Predicates.LocatedAt));
        Assert.Contains(_s.Facts.About(id), f => f.Predicate == Predicates.Wants);
        Assert.Equal(new[] { id }, _s.Register.Resolve("the ferryman").ToArray());
    }

    [Fact]
    public void Promises_become_nodes_with_witnesses()
    {
        var r = new DmResponse();
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:clerk", Text = "I will leave the key on my desk at dusk." });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.MakePromise, By = "npc:clerk", To = Ids.Party, Terms = "leave the strongroom key on his desk at dusk", DueWorldMinutes = 19 * 60, Quote = "I will leave the key on my desk at dusk." });
        var applied = Commit(r);
        var promise = _s.Trackers.Promise(applied.Applied.Single().Id)!;
        Assert.Equal("ev:0100", promise.MadeAtEvent);
        Assert.Contains("npc:eeler", promise.Witnesses);
        Assert.DoesNotContain("npc:clerk", promise.Witnesses);
        Assert.NotNull(_s.Register.Get(promise.Id));
        Assert.Contains(promise.Id, new CardRenderer(_s).Full("npc:clerk"));
    }

    [Fact]
    public void Revealing_a_secret_makes_the_party_and_those_present_knowers()
    {
        var r = new DmResponse { Narration = "The chain was one link short; the printed table is a hand too low, and the cut will carry the spring tide into the lower town." };
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.RevealSecret, SecretId = "sec:short_chain", Quote = "The chain was one link short" });
        Commit(r);
        Assert.True(_s.Trackers.Secret("sec:short_chain")!.Revealed);
        Assert.True(_s.Facts.Get("sec:short_chain")!.PartyKnows());
        Assert.True(_s.Facts.Get("sec:short_chain")!.KnownTo("npc:eeler"));
        Assert.Contains("npc:eeler", _s.Trackers.Secret("sec:short_chain")!.KnownBy);
        // And now saying it again is no leak.
        Assert.True(CanonValidator.Validate(r, new ValidationContext { State = _s, EventId = "ev:0101" }).Has("SECRET_ALREADY_REVEALED"));
        r.Proposals.Clear();
        Assert.True(CanonValidator.Validate(r, new ValidationContext { State = _s, EventId = "ev:0101" }).Ok);
    }

    [Fact]
    public void Planted_clues_are_marked_used_and_raise_party_suspicion()
    {
        var r = new DmResponse { Narration = "Chalk tallies run down the mooring post, and the last three are fresh." };
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.PlantClue, ClueId = "clue:fresh_tally", Quote = "the last three are fresh" });
        Commit(r);
        Assert.Contains("clue:fresh_tally", _s.CluesUsed);
        Assert.Equal(PartyKnowledge.Suspects, _s.Trackers.Secret("sec:alive")!.PartyKnows);
        Assert.Equal("ev:0100", _s.Trackers.Secret("sec:alive")!.CluesPlanted.Single().EventId);
    }

    [Fact]
    public void Clock_ticks_attitudes_relationships_aliases_flags_and_learning_are_applied()
    {
        var r = new DmResponse { Narration = "Notices go up." };
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.RequestClockTick, ClockId = "clk:board_cut", Delta = 1, Why = "the party left the quay" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.AdjustAttitude, NpcId = "npc:eeler", Delta = 1, Why = "the party disputed lot six" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.AdjustRelationship, NpcId = "npc:clerk", Axis = RelationAxis.Respect, Delta = 1, Why = "a properly worded objection" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.AddAlias, EntityId = "npc:clerk", Alias = "the pen-pusher" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.SetFlag, Flag = "cut_halted", Why = "the diggers downed tools" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.NpcLearns, NpcId = "npc:eeler", FactId = "sec:within_tolerance", Why = "overheard the clerk" });
        var applied = Commit(r);
        Assert.Equal(6, applied.Applied.Count);
        Assert.Equal(2, _s.Trackers.Clock("clk:board_cut")!.Filled);
        Assert.Equal("Printed notices go up on every stilt-post: the old works close in three days.", applied.ClockTicks.Single().NewPortents.Single());
        Assert.Equal(Attitude.Friendly, _s.Relationships.Find("npc:eeler")!.Attitude);
        Assert.Equal(1, _s.Relationships.Find("npc:clerk")!.Respect);
        Assert.Equal("npc:clerk", _s.Register.Seed("i ask the pen-pusher").Hits.Single().EntityId);
        Assert.Contains("cut_halted", _s.Flags);
        Assert.True(_s.Facts.Get("sec:within_tolerance")!.KnownTo("npc:eeler"));
    }

    [Fact]
    public void Engine_state_changes_supersede_and_keep_history()
    {
        var before = _s.Facts.LiveTruth("npc:clerk", Predicates.LocatedAt)!;
        var after = CanonWriter.SetState(_s, "npc:clerk", Predicates.LocatedAt, "loc:counting_house", null, "ev:0200");
        Assert.False(before.IsLive);
        Assert.Equal(after.Id, before.SupersededBy);
        Assert.Empty(_s.Facts.FunctionalViolations());
    }

    [Fact]
    public void Commit_requires_an_event_id()
    {
        var r = new DmResponse { Narration = "x." };
        var ctx = new ValidationContext { State = _s, EventId = "" };
        Assert.Throws<ArgumentException>(() => CanonWriter.Apply(r, new ValidationResult(), ctx));
    }
}
