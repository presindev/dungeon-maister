using Dm.Core.Common;
using Dm.Core.Director;
using Dm.Core.Llm;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Oracle;
using Dm.Core.Tests.Story.Oracle;
using Xunit;

namespace Dm.Core.Tests.Director;

public class MovesTests
{
    [Fact]
    public void No_kind_of_game_comes_back_within_six_adventures_and_every_kind_comes_up()
    {
        var tables = OracleTablesTests.Shared.Value;
        var history = new OracleHistory();
        var seen = new List<string>();
        for (int i = 0; i < 120; i++)
        {
            var hand = tables.Draw(Rng.FromSeed("f" + i, RngStreams.Oracle), history);
            hand.Form = tables.DrawForm(Rng.FromSeed("f" + i + ":form", RngStreams.Oracle), history);
            Assert.DoesNotContain(hand.Form.Id, seen.TakeLast(6));
            Assert.Contains("form", hand.Elements().Select(e => e.Key));
            seen.Add(hand.Form.Id);
            history.Record(hand);
        }
        Assert.Equal(tables.Forms.Count, seen.Distinct().Count());
        Assert.DoesNotContain("(18", string.Join(" ", tables.Forms.Select(f => f.Needs + f.Play + f.Text)));   // no source reaches a prompt
    }

    [Fact]
    public async Task Trouble_that_never_ends_holds_a_move_up_for_three_turns_and_no_longer()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new() { new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = story.Bible.Locations[0].Id, StatBlocks = { "wolf" } } };
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("The adventure turns now")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        for (int i = 0; i < TurnDirector.FirstMoveTurn + TurnDirector.MoveWaits + 4; i++)
        {
            int turn = story.Drama.Turn;
            story.Drama.UnderWay[h.Session.State.CurrentLocationId] = new() { Text = "The hearths are being smothered.", Turn = turn, MovedTurn = turn, WorldMinutes = h.Session.State.WorldMinutes };
            await h.Text("I look at the rain.");
            await h.Beats();
            if (story.Drama.Turn < TurnDirector.FirstMoveTurn + TurnDirector.MoveWaits) Assert.Empty(asked);
        }
        string move = Assert.Single(asked);
        Assert.Contains("The hearths are being smothered.", move);
        Assert.Contains("Do NOT start the fight in this answer", move);
    }

    [Fact]
    public async Task A_move_the_model_cannot_tell_is_tried_twice_and_then_passed_over()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new() { new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = story.Bible.Locations[0].Id } };
        h.Model.Handler = r => r.User.Contains("The adventure turns now")
            ? ModelResponse.Failure("scripted", "", ModelErrorKind.Unavailable, "no")
            : new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        var beats = new List<int>();
        for (int i = 0; i < 24; i++)
        {
            await h.Text("I look at the rain.");
            if (h.Session.State.PendingBeats.Any(b => b.Kind == "move")) beats.Add(i);
            await h.Beats();
        }
        Assert.Equal(2, beats.Count);
        Assert.Equal(1, story.Drama.MovesPlayed);
    }

    [Fact]
    public async Task A_sign_already_shown_is_not_asked_for_again()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        var clock = s.State.Story.Trackers.Clocks.First(c => c.Portents.Count >= 2);
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("A portent is due")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        foreach (var c in s.State.Story.Trackers.Clocks) c.PortentsDelivered = c.Filled;
        async Task Due()
        {
            s.State.PendingBeats.Clear();
            s.State.PendingBeats.Add(new() { Kind = Dm.Core.Story.Drama.InterruptTriggers.Portent, Revision = s.State.Revision });
            await h.Beats();
        }
        await Due();
        Assert.Empty(asked);
        clock.Filled = Math.Max(1, clock.Filled);
        clock.PortentsDelivered = clock.Filled - 1;
        string due = clock.Portents[clock.Filled - 1];
        await Due();
        Assert.Contains($"A portent is due: \"{due}\"", Assert.Single(asked));
    }

    [Fact]
    public async Task What_play_breaks_stays_broken_in_every_later_prompt_until_it_is_mended()
    {
        using var h = await Harness.StartAsync();
        var s = h.Session;
        string here = s.State.CurrentLocationId, there = s.State.Story.Bible.Locations.First(l => l.Id != here).Id;
        async Task Tell(string place, string thing, string now)
        {
            var plan = Harness.PlanObject("You look on.", "auto_success");
            plan["changed"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["place"] = place, ["thing"] = thing, ["now"] = now });
            h.Model.Enqueue(plan.ToJsonString());
            await h.Text("I look at the rain.");
        }
        await Tell(there, "the gate", "It lies flat in the lane, torn off its post.");
        await Tell("", "the bridge", "It is burnt through and cannot be crossed.");
        await Tell("loc:nowhere", "the moon", "It has fallen into the sea.");
        string prompt = s.PreviewPrompt("What does the heron eat?");
        Assert.Contains("# Changed in play", prompt);
        Assert.Contains("the gate: It lies flat in the lane", prompt);
        Assert.Contains("(here), the bridge: It is burnt through", prompt);
        Assert.DoesNotContain("It has fallen into the sea", prompt);
        await Tell(there, "gate", "It hangs again, on new timber.");
        prompt = s.PreviewPrompt("What does the heron eat?");
        Assert.Contains("It hangs again", prompt);
        Assert.DoesNotContain("It lies flat in the lane", prompt);
    }

    [Fact]
    public async Task The_world_makes_its_prepared_moves_in_order_and_leaves_time_between_them()
    {
        using var h = await Harness.StartAsync();
        var story = h.Session.State.Story;
        string elsewhere = story.Bible.Locations.First(l => l.Id != h.Session.State.CurrentLocationId).Id;
        story.Bible.Form = new AdventureForm { Id = "siege", Name = "Siege", Text = "hold a place", Needs = "a wall", Play = "count the hours" };
        story.Bible.Moves = new()
        {
            new() { Kind = "attack", Happens = "The gate is rammed.", Opens = "The yard is lost.", LeadsTo = elsewhere },
            new() { Kind = "reversal", Happens = "The captain opens the gate.", Opens = "He can be stopped.", LeadsTo = elsewhere },
        };
        var asked = new List<string>();
        h.Model.Handler = r =>
        {
            if (r.User.Contains("The adventure turns now")) lock (asked) asked.Add(r.User);
            return new ModelResponse { Text = Harness.Plan("Rain falls."), Usage = new ModelUsage() };
        };
        async Task Play(int turns) { for (int i = 0; i < turns; i++) { await h.Text("I look at the rain."); await h.Beats(); } }
        await Play(TurnDirector.FirstMoveTurn - 3);
        Assert.Empty(asked);
        await Play(6);
        Assert.Contains("The gate is rammed.", Assert.Single(asked));
        Assert.Equal(1, story.Drama.MovesPlayed);
        await Play(TurnDirector.MoveEvery + 4);
        Assert.Equal(2, asked.Count);
        Assert.Contains("The captain opens the gate.", asked[1]);
        Assert.Contains("# The great turns so far", asked[1]);
        await Play(TurnDirector.MoveEvery + 4);
        Assert.Equal(2, asked.Count);     // none left
    }
}
