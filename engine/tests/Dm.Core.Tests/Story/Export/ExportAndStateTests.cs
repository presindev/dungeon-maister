using Dm.Core.Common;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Export;
using Dm.Core.Story.Memory;

namespace Dm.Core.Tests.Story.Export;

internal static class Played
{
    /// <summary>A sample campaign a few turns in: facts, a promise, a clue, a clock tick, a summary, a transcript, drama state.</summary>
    public static StoryState State()
    {
        var s = Sample.State();
        var dm = new DramaManager(null, Sample.Tables);
        s.Transcript.Add("player", "pc:juno", "Juno", "I object to lot six. Our wages are in that box.", 11, s.Scene.SceneId, 600);
        var ctx = new ValidationContext { State = s, EventId = "ev:0012", BanList = Sample.Names.BanList };
        var r = new DmResponse { Narration = "The bell stops mid-swing. Chalk tallies run down the mooring post, and the last three are fresh." };
        r.Lines.Add(new SpokenLine { SpeakerId = "npc:clerk", Text = "Strictly speaking, a disputed lot is held until the next sitting. I will note it." });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.PlantClue, ClueId = "clue:fresh_tally", Quote = "the last three are fresh" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.EstablishFact, Subject = "item:strongbox", Predicate = Predicates.Describes, Value = "is a disputed lot, held until the next sitting", Quote = "a disputed lot is held until the next sitting" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.MakePromise, By = "npc:clerk", To = Ids.Party, Terms = "will note the dispute in the open minutes", DueWorldMinutes = 900, Quote = "I will note it." });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.AdjustAttitude, NpcId = "npc:eeler", Delta = 1, Why = "the party took her side in public" });
        r.Proposals.Add(new Proposal { Kind = ProposalKinds.OpenThread, Title = "Who made the fresh tide tallies?", ThreadType = "mystery", Linked = new() { "npc:pilot" } });
        var v = CanonValidator.Validate(r, ctx);
        Assert.True(v.Ok, v.RenderRepairInstructions());
        CanonWriter.Apply(r, v, ctx);
        s.Transcript.Add("dm", null, "DM", r.Narration, 12, s.Scene.SceneId, 600);
        CanonWriter.SetState(s, "item:strongbox", Predicates.HeldBy, "npc:clerk", null, "ev:0013", FactVisibility.Party);
        dm.Observe(s, DramaSignal.Of(SignalKind.CheckFailed, factionId: "fac:board", eventId: "ev:0014"));
        dm.EndTurn(s);
        s.Relationships.Companion("npc:clerk")!.InParty = true;
        dm.OnAct(s, new ActRecord { EventId = "ev:0015", ActorId = "pc:juno", Tags = { "honesty" }, Summary = "Juno admitted the party has no receipt", Witnesses = { "npc:clerk" } });
        s.Summaries.Put(SummaryLevel.Scene, 1, 15, "The party disputed lot six; the clerk promised to minute it.", s.Scene.SceneId, entityIds: new[] { "npc:clerk", "item:strongbox" });
        return s;
    }
}

public class StoryStateRoundTripTests
{
    [Fact]
    public void A_fresh_state_round_trips_byte_for_byte()
    {
        var s = Sample.State();
        string json = s.Serialize();
        Assert.Equal(json, StoryState.Deserialize(json).Serialize());
    }

    [Fact]
    public void A_played_state_round_trips_byte_for_byte()
    {
        var s = Played.State();
        string json = s.Serialize();
        var back = StoryState.Deserialize(json);
        Assert.Equal(json, back.Serialize());
        Assert.Equal(s.Serialize(indented: true), back.Serialize(indented: true));
    }

    [Fact]
    public void A_restored_state_behaves_identically()
    {
        var a = Played.State();
        var b = StoryState.Deserialize(a.Serialize());
        var request = new ContextRequest { PlayerUtterance = "I ask the clerk about the strongbox" };
        Assert.Equal(ContextAssembler.Assemble(a, request).Render(), ContextAssembler.Assemble(b, request).Render());
        Assert.Equal(Json.Serialize(ContextAssembler.Assemble(a, request).Manifest), Json.Serialize(ContextAssembler.Assemble(b, request).Manifest));

        var dm = new DramaManager(null, Sample.Tables);
        Assert.Equal(Json.Serialize(dm.FactionTurn(a, Rng.FromSeed("d", "oracle"), 2, "ev:d2")), Json.Serialize(dm.FactionTurn(b, Rng.FromSeed("d", "oracle"), 2, "ev:d2")));
        Assert.Equal(a.Serialize(), b.Serialize());

        // Id counters survive: the next fact gets the same id in both.
        var fa = a.Facts.Assert(new FactDraft { Subject = "npc:clerk", Predicate = Predicates.Did, Value = "x", EventId = "ev:z" }).Fact!;
        var fb = b.Facts.Assert(new FactDraft { Subject = "npc:clerk", Predicate = Predicates.Did, Value = "x", EventId = "ev:z" }).Fact!;
        Assert.Equal(fa.Id, fb.Id);
        Assert.Equal(a.Trackers.OpenThread("t", "thread", "ev:z", 1, 0).Id, b.Trackers.OpenThread("t", "thread", "ev:z", 1, 0).Id);
    }

    [Fact]
    public void The_save_carries_its_own_predicate_catalog_hand_bible_and_names()
    {
        var back = StoryState.Deserialize(Played.State().Serialize());
        Assert.True(back.Facts.Predicates.IsFunctional(Predicates.LocatedAt));
        Assert.Equal("oh_sample", back.Hand.Id);
        Assert.Equal(7, back.Bible.Npcs.Count);
        Assert.True(back.Names.IsUsed(back.Bible.Npc("npc:chair")!.Name));
        Assert.Equal(TensionPhase.BuildUp, back.Drama.Phase);
        Assert.Equal(1, back.Version);
    }

    [Fact]
    public void Serialisation_uses_snake_case_and_omits_nothing_load_bearing()
    {
        string json = Played.State().Serialize();
        Assert.Contains("\"valid_from\"", json);
        Assert.Contains("\"superseded_by\"", json);
        Assert.Contains("\"evidence_quote\"", json);
        Assert.Contains("\"queued_portents\"", json);
        Assert.DoesNotContain("\"object_or_value\"", json);
    }

    [Fact]
    public void Scene_changes_move_people_and_keep_location_history()
    {
        var s = Sample.State();
        var before = s.Facts.LiveTruth("pc:juno", Predicates.LocatedAt);
        s.BeginScene("loc:causeway", new[] { "pc:juno", "pc:brannoc", "npc:eeler" }, 660, 30, "ev:0030");
        Assert.Equal("scn:0002", s.Scene.SceneId);
        Assert.Equal(2, s.Scene.Number);
        Assert.Equal("loc:causeway", s.Facts.LiveValue("npc:eeler", Predicates.LocatedAt));
        Assert.Equal("loc:town", s.Facts.LiveValue("npc:clerk", Predicates.LocatedAt));       // he stayed behind
        Assert.Empty(s.Facts.FunctionalViolations());
        Assert.True(s.Register.Get("loc:causeway")!.KnownToParty);
        Assert.Equal(2, s.Register.Get("npc:eeler")!.LastSeenScene);
        if (before is not null) Assert.False(before.IsLive);
        s.LeaveScene("npc:eeler");
        Assert.DoesNotContain("npc:eeler", s.Scene.Present);
    }

    [Theory]
    [InlineData(0, "day 1, 00:00")]
    [InlineData(600, "day 1, 10:00")]
    [InlineData(1440 * 5 + 75, "day 6, 01:15")]
    public void World_time_formats_as_day_and_clock(long minutes, string prefix) => Assert.StartsWith(prefix, WorldTime.Format(minutes));
}

public class CampaignExporterTests
{
    private static List<ExportFile> Export(StoryState s) => CampaignExporter.Export(s, new ExportOptions { CampaignSlug = "Low Tide Auction", Branch = "main", Revision = 15, Rulepack = "srd-5.2.1" });

    private static string File(List<ExportFile> files, string suffix) => files.Single(f => f.Path.EndsWith(suffix, StringComparison.Ordinal) || f.Path.Contains("/" + suffix + "-", StringComparison.Ordinal)).Text;

    [Fact]
    public void Export_has_the_documented_layout()
    {
        var files = Export(Played.State());
        const string root = "campaign-low-tide-auction/main/";
        Assert.All(files, f => Assert.StartsWith(root, f.Path));
        Assert.Equal(files.Count, files.Select(f => f.Path).Distinct().Count());
        foreach (var path in new[]
                 {
                     "AGENTS.md", "CONTEXT.md", "01_bible/bible.md", "01_bible/brief.md", "01_bible/clocks.md", "01_bible/secrets/sec-alive.md",
                     "02_scene/current.md", "03_entities/_index.md", "03_entities/npcs/npc-clerk", "03_entities/locations/loc-town",
                     "03_entities/items/item-strongbox", "03_entities/factions/fac-board", "03_entities/threads/thr-opening",
                     "03_entities/promises/prm-001", "03_entities/party/pc-juno", "facts.jsonl", "check.md",
                 })
            Assert.Contains(files, f => f.Path == root + path || f.Path.StartsWith(root + path + "-", StringComparison.Ordinal));
        Assert.Contains(files, f => f.Path.StartsWith(root + "04_history/", StringComparison.Ordinal));
    }

    [Fact]
    public void A_healthy_campaign_passes_the_integrity_check()
    {
        var s = Played.State();
        Assert.Empty(IntegrityCheck.Run(s));
        Assert.StartsWith("pass", File(Export(s), "check.md"));
    }

    [Fact]
    public void Export_is_deterministic_and_does_not_change_the_state()
    {
        var s = Played.State();
        string before = s.Serialize();
        var a = Export(s);
        var b = Export(s);
        Assert.Equal(a.Select(f => f.Path + "\n" + f.Text), b.Select(f => f.Path + "\n" + f.Text));
        Assert.Equal(before, s.Serialize());
    }

    [Fact]
    public void Entity_cards_carry_facts_with_their_ids_and_frontmatter()
    {
        var s = Played.State();
        var files = Export(s);
        string clerk = File(files, "03_entities/npcs/npc-clerk");
        Assert.StartsWith("---\n", clerk);
        Assert.Contains("id: \"npc:clerk\"", clerk);
        Assert.Contains(s.Bible.Npc("npc:clerk")!.Name, clerk);
        Assert.Contains("[" + s.Facts.LiveTruth("npc:clerk", Predicates.LocatedAt)!.Id + "]", clerk);
        Assert.Contains("prm:001", clerk);
        string box = File(files, "03_entities/items/item-strongbox");
        Assert.Contains("held by", box);
        Assert.Contains("superseded", box);                                    // history is kept, marked
    }

    [Fact]
    public void Facts_jsonl_has_one_valid_row_per_fact_including_superseded_ones()
    {
        var s = Played.State();
        var lines = File(Export(s), "facts.jsonl").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(s.Facts.Facts.Count, lines.Length);
        var rows = lines.Select(l => Json.Deserialize<Fact>(l)).ToList();
        Assert.Contains(rows, f => f.SupersededBy is not null);
        Assert.Equal(s.Facts.Facts.Select(f => f.Id), rows.Select(f => f.Id));
    }

    [Fact]
    public void Secrets_are_marked_dm_only_and_the_brief_matches_the_prompt_brief()
    {
        var s = Played.State();
        var files = Export(s);
        Assert.StartsWith("<!-- DM-ONLY -->", File(files, "01_bible/secrets/sec-alive.md"));
        Assert.Equal(BibleBrief.Render(s, true, int.MaxValue) + "\n", File(files, "01_bible/brief.md"));
        Assert.Contains("do not commit", File(files, "AGENTS.md"));
        Assert.Contains("revision: 15", File(files, "AGENTS.md"));
    }

    public static IEnumerable<object[]> Corruptions()
    {
        (string, Action<StoryState>)[] list =
        {
            ("does not resolve", s => s.Facts.Facts[5].Subject = "npc:deleted"),
            ("no committing event", s => s.Facts.Facts[5].EventId = ""),
            ("not in the catalog", s => s.Facts.Facts[5].Predicate = "loves"),
            ("live values", s => s.Facts.Facts.Add(new Fact { Id = "f:9999", Subject = "npc:clerk", Predicate = Predicates.LocatedAt, Object = "loc:works", EventId = "ev:bad", Kind = FactKind.Truth })),
            ("duplicate id", s => s.Facts.Facts.Add(Json.Clone(s.Facts.Facts[0]))),
            ("superseded_by", s => s.Facts.Facts.First(f => f.SupersededBy is not null).SupersededBy = "f:8888"),
            ("without a holder", s => s.Facts.Facts[5].Kind = FactKind.Rumor),
            ("without an evidence quote", s => s.Facts.Facts.First(f => f.Source == FactSources.DmProposal).EvidenceQuote = null),
            ("open without a due condition", s => s.Trackers.Promises[0].Due = new Deadline()),
            ("promiser", s => s.Trackers.Promises[0].By = "npc:nobody"),
            ("without a resolving event", s => s.Trackers.Promises[0].Status = PromiseStatus.Broken),
            ("closed without a reason", s => s.Trackers.Threads[0].Status = ThreadStatus.Resolved),
            ("outside 0..", s => s.Trackers.Clocks[0].Filled = 99),
            ("revealed but the party is not a knower", s => { s.Trackers.Secrets[0].RevealedAtEvent = "ev:x"; s.Trackers.Secrets[0].PartyKnows = PartyKnowledge.Knows; }),
            ("truth fact", s => s.Trackers.Secrets[0].TruthFactId = "f:7777"),
            ("present 'npc:phantom'", s => s.Scene.Present.Add("npc:phantom")),
            ("relationship", s => s.Relationships.Ensure("npc:phantom")),
        };
        Table = list;
        for (int i = 0; i < list.Length; i++) yield return new object[] { i, list[i].Item1 };
    }

    private static (string Expect, Action<StoryState> Corrupt)[] Table = Array.Empty<(string, Action<StoryState>)>();

    [Theory]
    [MemberData(nameof(Corruptions))]
    public void Integrity_pass_catches_each_kind_of_corruption(int index, string expect)
    {
        if (Table.Length == 0) _ = Corruptions().ToList();
        var s = Played.State();
        Table[index].Corrupt(s);
        var problems = IntegrityCheck.Run(s);
        Assert.True(problems.Any(p => p.Contains(expect)), $"expected '{expect}' in: {string.Join(" | ", problems)}");
        string check = File(Export(s), "check.md");
        Assert.StartsWith("fail: ", check);
        Assert.Contains(expect, check);
    }
}
