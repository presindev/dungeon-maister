using Dm.Core.Story;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Context;
using Dm.Core.Story.Memory;

namespace Dm.Core.Tests.Story.Memory;

public class PlayerJournalTests
{
    private static StoryState State()
    {
        var s = new StoryState();
        s.Bible.Npcs.Add(new BibleNpc { Id = "npc:well", Role = "antagonist", Occupation = "keeper of the free well" });
        s.Register.Add(new Entity { Id = "npc:well", Kind = EntityKinds.Npc, Name = "Barta", Sheet = new NpcSheet { Role = "antagonist" } });
        s.Register.Add(new Entity { Id = "npc:rope", Kind = EntityKinds.Npc, Name = "Orlel", Sheet = new NpcSheet { Role = "ramp scrubber" } });
        s.Register.Add(new Entity { Id = "npc:odd", Kind = EntityKinds.Npc, Name = "Dradra", Sheet = new NpcSheet { Role = "Rival" } });
        s.Trackers.Secrets.Add(new SecretTrack { Id = "sec:lock", Text = "Barta opened the lock paddle and drowned the pilot", KeyTerms = { "lock paddle", "drowned pilot" } });
        return s;
    }

    [Fact]
    public void A_part_in_the_drama_is_never_shown_only_a_job()
    {
        var s = State();
        Assert.Equal("keeper of the free well", PlayerJournal.Occupation(s, "npc:well"));
        Assert.Equal("ramp scrubber", PlayerJournal.Occupation(s, "npc:rope"));
        Assert.Equal("", PlayerJournal.Occupation(s, "npc:odd"));

        // the DM's note on somebody is not their description
        s.Register.Get("npc:well")!.OneLine = "vast in kindness, and she drowned the pilot";
        Assert.Equal("", PlayerJournal.Look(s, "npc:well"));
        s.Register.Get("npc:well")!.Sheet!.Appearance = "broad and floury";
        Assert.Equal("broad and floury", PlayerJournal.Look(s, "npc:well"));
    }

    [Fact]
    public void A_scene_told_back_keeps_its_place_and_time()
    {
        var s = State();
        s.BeginScene("loc:mill", new[] { "npc:rope" }, 500, 1, "ev:1");
        string first = s.Scene.SceneId;
        s.BeginScene("loc:hold", new[] { "npc:rope" }, 560, 9, "ev:9");
        s.Summaries.Put(SummaryLevel.Scene, 1, 8, "The ramps came up.", first);
        s.Summaries.Put(SummaryLevel.Scene, 1, 8, "Barta is afraid.", first, partyVisible: false);
        var scene = Assert.Single(PlayerJournal.Scenes(s));
        Assert.Equal(("loc:mill", 500L, "The ramps came up."), (scene.LocationId, scene.WorldMinutes!.Value, scene.Text));
    }

    [Fact]
    public void Open_questions_are_kept_without_the_notes_that_give_a_secret_away()
    {
        var s = State();
        var t = s.Trackers.OpenThread("why the ramps are being taken up", ThreadTypes.LooseEnd, "ev:1", 1, 480);
        t.KnownToParty = false;
        Assert.True(s.Trackers.AdvanceThread(t.Id, "The planks went to the wash.", "ev:2", 1, 490));
        Assert.True(s.Trackers.AdvanceThread(t.Id, "Barta opened the lock paddle, and the drowned pilot was blamed.", "ev:3", 1, 495));
        var told = s.Trackers.OpenThread("Barta opened the lock paddle and drowned the pilot", ThreadTypes.LooseEnd, "ev:4", 1, 500);
        told.KnownToParty = false;

        var shown = Assert.Single(PlayerJournal.Threads(s));
        Assert.True(shown.Question);
        Assert.Equal(new[] { "The planks went to the wash." }, shown.Notes.Select(n => n.Text));

        s.Trackers.RevealSecret("sec:lock", "ev:5");
        Assert.Equal(2, PlayerJournal.Threads(s).Count);
    }
}
