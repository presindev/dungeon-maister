using Dm.Core.Story.Oracle;
using Dm.Core.Story.Drama;
using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Story.Memory;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>Waiting, milestones and the way an adventure closes.</summary>
public class EndingTests
{
    private const string Hero = "pc:mara_voss";

    [Fact]
    public async Task Waiting_turns_the_days_fills_the_clock_and_the_dm_closes_with_an_epilogue()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var clock = s.State.Story.Trackers.Clock("clk:kept")!;
        Assert.False(clock.IsFull);
        Assert.Null(s.EndingSummary());
        Assert.False(s.Wait(5).Ok);
        Assert.False(s.Wait(3000).Ok);
        long before = s.State.WorldMinutes;
        int hp = s.State.Player.Hp;
        for (int day = 0; day < 8 && !clock.IsFull; day++) Assert.True(s.Wait(1440).Ok);
        Assert.True(clock.IsFull);
        Assert.Equal(hp, s.State.Player.Hp);
        Assert.True(s.State.WorldMinutes >= before + 1440);
        Assert.Contains(s.State.PendingBeats, b => b.Kind == "ending" && b.Detail.Contains("end:kept"));

        var plan = PlanObject("The ice groans under the first loaded sledge, and nobody moves it.\n\nBy spring the drovers have learned every name in the hamlet.");
        ((JsonArray)plan["effects"]!).Add(Effect("end_adventure", ("ending_id", "end:kept")));
        h.Model.Enqueue(plan.ToJsonString());
        var updates = await h.Beats();
        Assert.Contains(h.Model.Requests, q => q.User.Contains("the epilogue"));
        Assert.NotNull(s.State.Ended);
        var summary = s.EndingSummary()!;
        Assert.Equal("end:kept", summary.EndingId);
        Assert.Contains(summary.Epilogue, p => p.Contains("first loaded sledge"));
        Assert.NotEmpty(summary.Aftermath);
        Assert.Contains(summary.Clocks, c => c.Id == "clk:kept" && c.Filled == c.Segments && c.Consequence.Length > 0);
        Assert.DoesNotContain(summary.LooseThreads, t => s.State.Story.Trackers.Threads.Any(x => x.Title == t && (x.IsLooseEnd || !x.KnownToParty)));
        // It survives a save and reload.
        s.Save();
        var again = h.Reopen();
        Assert.Contains(again.EndingSummary()!.Epilogue, p => p.Contains("first loaded sledge"));
        Assert.False(again.Wait(60).Ok);
    }

    [Fact]
    public async Task A_dry_spell_names_a_clue_and_finding_it_is_worth_experience()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var drama = new DramaManager();
        story.Drama.Phase = TensionPhase.BuildUp;
        story.Drama.Turn = story.Drama.LastDiscoveryTurn + DramaManager.ClueDueAfterTurns - 1;
        Assert.Null(drama.BuildNote(story).ClueDueId);
        story.Drama.Turn++;
        var note = drama.BuildNote(story);
        Assert.Equal("surface_clue", note.BeatDue);
        var clue = story.Bible.Clues.Single(c => c.Id == note.ClueDueId);
        Assert.Contains(clue.Form, note.Note);

        // Asked for once, it is not asked for again on the next turn.
        story.Drama.ClueAskedTurn = story.Drama.Turn;
        Assert.Null(drama.BuildNote(story).ClueDueId);
        story.Drama.ClueAskedTurn = 0;

        int xp0 = s.State.Player.Xp;
        var plan = PlanObject("Something is scratched into the wood here.", "auto_success", actor: Hero);
        ((JsonArray)plan["proposals"]!).Add(new JsonObject { ["kind"] = "plant_clue", ["clue_id"] = clue.Id, ["quote"] = "Something is scratched into the wood here." });
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("I look over the woodwork."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains(clue.Id, story.CluesUsed);
        Assert.Equal(xp0 + 50, s.State.Player.Xp);
        Assert.Null(drama.BuildNote(story).ClueDueId);

        // Two clues to one secret: the next dry spell asks for the secret itself.
        story.Trackers.PlantClue(clue.Reveals, null, "another sign", "ev:1", 1);
        story.Drama.Turn = story.Drama.LastDiscoveryTurn + DramaManager.ClueDueAfterTurns; story.Drama.ClueAskedTurn = 0;
        Assert.Equal(clue.Reveals, drama.BuildNote(story).ClueDueId);

        // The DM is told what it is and who here is concerned in it, and that no roll may withhold it.
        var secret = story.Bible.Secrets.Single(x => x.Id == clue.Reveals);
        string ask = drama.BuildNote(story).Note;
        Assert.Contains(secret.Text, ask);
        Assert.Contains("reveal it on failure too", ask);
        foreach (string id in secret.PointsTo.Where(id => id.StartsWith("npc:") && story.Scene.Present.Contains(id)))
            Assert.Contains("[" + id + "]", ask);

        // When everybody concerned is somewhere else, the DM is told who and where, to let the player choose to go.
        string other = story.Bible.Locations.First(l => l.Id != story.Scene.LocationId).Id;
        foreach (string id in secret.PointsTo.Where(id => id.StartsWith("npc:")))
        {
            story.Scene.Present.Remove(id);
            CanonWriter.SetState(story, id, Predicates.LocatedAt, other, null, "ev:1");
        }
        ask = drama.BuildNote(story).Note;
        Assert.Contains("Nobody here can tell it", ask);
        Assert.Contains("at " + story.Register.NameOf(other), ask);

        // A random event drawn now comes out of that matter; without a secret this near, it is free.
        story.Drama.PendingSeed = new RandomEventSeed { Focus = EventFocusIds.NpcAction, Spark = new SparkPair() };
        var happening = drama.BuildNote(story);
        Assert.Equal("random_event", happening.BeatDue);
        Assert.Contains(secret.Text, happening.Note);
        story.Trackers.RevealSecret(secret.Id, "ev:2");
        Assert.DoesNotContain("one step from a secret", drama.BuildNote(story).Note);
    }

    [Fact]
    public async Task An_improvised_clue_earns_experience_until_its_secret_has_enough()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string secret = s.State.Story.Bible.Secrets[0].Id;
        int xp0 = s.State.Player.Xp;
        for (int i = 0; i < 6; i++)
        {
            string found = $"A crushed lead seal, number {i}, is knotted into the twine.";
            var plan = PlanObject(found, "auto_success", actor: Hero);
            ((JsonArray)plan["proposals"]!).Add(new JsonObject { ["kind"] = "plant_clue", ["secret_id"] = secret, ["quote"] = found });
            h.Model.Enqueue(plan.ToJsonString());
            var r = Result(await h.Text("I look at the twine."));
            Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        }
        Assert.Equal(xp0 + 4 * 50, s.State.Player.Xp);

        // the journal shows the words the player read, with when and where
        var kept = s.State.Story.Trackers.Secret(secret)!.CluesPlanted;
        Assert.Equal(6, kept.Count);
        Assert.Equal("A crushed lead seal, number 0, is knotted into the twine.", kept[0].Text);
        Assert.All(kept, c => { Assert.NotNull(c.WorldMinutes); Assert.Equal(s.State.Story.Scene.LocationId, c.LocationId); });
    }

    [Fact]
    public async Task A_resolved_thread_is_a_milestone_and_three_of_them_are_a_level()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        int xp0 = s.State.Player.Xp;
        for (int i = 0; i < 3; i++)
        {
            var thread = new StoryThread { Id = $"thr:test_{i}", Title = $"Find the missing winch handle number {i}", Type = "quest", KnownToParty = true };
            story.Trackers.Threads.Add(thread);
            var plan = PlanObject("The handle turns up in the bilge, wrapped in a sock.", "auto_success", actor: Hero);
            ((JsonArray)plan["proposals"]!).Add(new JsonObject { ["kind"] = "close_thread", ["thread_id"] = thread.Id, ["resolved"] = true, ["reason"] = "The handle was found." });
            h.Model.Enqueue(plan.ToJsonString());
            var r = Result(await h.Text("I search the bilge for the handle."));
            Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
            Assert.Equal(ThreadStatus.Resolved, thread.Status);
            Assert.Contains(r.Events, e => e.Type == SessionEvents.Milestone);
        }
        Assert.Equal(xp0 + 300, s.State.Player.Xp);
        Assert.True(s.View().Party.First(m => m.IsPlayer).CanLevelUp);
        Assert.True(s.LevelUp(Hero).Ok);
        Assert.Equal(2, s.State.Player.Level);

        // The DM's own loose ends are bookkeeping, not achievements.
        var loose = new StoryThread { Id = "thr:loose", Title = "Something scratches behind the bunk curtain", Type = ThreadTypes.LooseEnd, KnownToParty = false };
        story.Trackers.Threads.Add(loose);
        int xp1 = s.State.Player.Xp;
        var closing = PlanObject("It was the cat.", "auto_success", actor: Hero);
        ((JsonArray)closing["proposals"]!).Add(new JsonObject { ["kind"] = "close_thread", ["thread_id"] = loose.Id, ["resolved"] = true, ["reason"] = "It was the cat." });
        h.Model.Enqueue(closing.ToJsonString());
        Assert.True(Result(await h.Text("I pull the curtain back.")).Ok);
        Assert.Equal(xp1, s.State.Player.Xp);
    }

    [Fact]
    public async Task The_first_stretch_of_the_way_to_a_far_place_is_no_detour()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string near = s.State.Map.Exits.First(e => e.ToLocationId is not null).ToLocationId!;
        s.State.Story.Bible.Locations.Add(new() { Id = "loc:far", Name = "Blackwater Cove", Entrances = { new() { From = near, Kind = "the cliff stair" } } });
        const string line = "I set out for Blackwater Cove.";
        string prompt = s.PreviewPrompt(line);
        Assert.Contains("=== THE WAY THERE ===", prompt);
        Assert.Contains($"[{near}] → ", prompt);
        Assert.DoesNotContain("=== THE WAY THERE ===", s.PreviewPrompt("Good morning."));
        var plan = PlanObject("You set off along the towpath.", "auto_success", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("travel_to", ("location_id", near)));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text(line));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.DoesNotContain("TRAVEL_ELSEWHERE", r.Rejections);
        Assert.Equal(near, s.State.CurrentLocationId);
    }

    [Fact]
    public async Task The_dm_may_not_take_the_party_somewhere_other_than_the_place_the_player_named()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var exits = s.State.Map.Exits.Where(e => e.ToLocationId is not null).ToList();
        var named = s.State.Story.Bible.Location(exits[0].ToLocationId!)!;
        var other = exits.First(e => e.ToLocationId != named.Id);
        var wrong = PlanObject("You set off along the ice.", "auto_success", actor: Hero);
        ((JsonArray)wrong["effects"]!).Add(Effect("travel_to", ("location_id", other.ToLocationId)));
        var right = PlanObject("You set off along the towpath.", "auto_success", actor: Hero);
        ((JsonArray)right["effects"]!).Add(Effect("travel_to", ("location_id", named.Id)));
        h.Model.Enqueue(wrong.ToJsonString());
        h.Model.Enqueue(right.ToJsonString());
        var r = Result(await h.Text($"I walk to {named.Name}."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains("TRAVEL_ELSEWHERE", r.Rejections);
        Assert.Equal(named.Id, s.State.CurrentLocationId);
    }

    [Fact]
    public async Task A_portent_once_shown_is_a_debt_on_the_dms_ledger()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var story = s.State.Story;
        var clock = story.Trackers.Clock("clk:kept")!;
        Assert.True(s.Wait(1440).Ok);
        s.State.PendingBeats.Clear();
        var (segment, text) = clock.PendingPortents().First();
        Assert.Equal(clock.PortentsDelivered + 1, segment);
        h.Model.Enqueue(PlanObject(text, "none", "ask_dm", Hero).ToJsonString());
        Assert.True(Result(await h.Text("I look about the moorings.")).Ok);
        Assert.Equal(segment, clock.PortentsDelivered);
        var debt = Assert.Single(story.Trackers.OpenLooseEnds());
        Assert.False(debt.KnownToParty);
        Assert.Contains(debt.Id, s.PreviewPrompt("I wait."));
    }
}
