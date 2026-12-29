using Dm.Core.Campaign;
using Dm.Core.Director;
using Dm.Core.Story.Context;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>What long simulated sessions showed to be missing (docs/research/dm-latency.md, section 5).</summary>
public class LongPlayTests
{
    [Fact]
    public async Task A_player_turn_carries_earlier_scenes_and_recalls_older_ones_by_the_players_words()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var sums = s.State.Story.Summaries;
        sums.Put(SummaryLevel.Scene, 1, 9, "The protagonist cut three notches into the mooring post by the bunk barge to find the spot again.", "scn:9001");
        sums.Put(SummaryLevel.Scene, 10, 19, "A long talk about fodder bills.", "scn:9002");
        sums.Put(SummaryLevel.Scene, 20, 29, "A quarrel over a crowbar was settled.", "scn:9003");
        sums.Put(SummaryLevel.Scene, 30, 39, "Supper in the hold.", "scn:9004");

        // The three newest earlier scenes are always there; the oldest comes back only when the words point at it.
        string plain = s.PreviewPrompt("I look at the sky.");
        Assert.Contains("PREVIOUS SCENES", plain);
        Assert.Contains("Supper in the hold.", plain);
        Assert.DoesNotContain("three notches", plain);
        string asked = s.PreviewPrompt("How many notches did I cut into that mooring post, and why?");
        Assert.Contains("EARLIER SCENES THE PLAYER'S WORDS POINT AT", asked);
        Assert.Contains("three notches", asked);
    }

    [Fact]
    public async Task A_portent_told_in_passing_is_delivered_and_leaves_the_directors_note()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var clock = s.State.Story.Trackers.Clocks.First(c => c.Portents.Count > c.Filled);
        s.State.Story.Trackers.TickClock(clock.Id, 1, "test", "ev:test", s.State.WorldMinutes, 1);
        var (segment, text) = clock.PendingPortents().First();
        Assert.Contains(text, s.PreviewPrompt("I wait."));

        h.Model.Enqueue(Plan("Something else entirely happens by the stove."));
        Assert.True(Result(await h.Text("I wait.")).Ok);
        Assert.Contains(text, s.PreviewPrompt("I wait."));

        h.Model.Enqueue(Plan("While you wait: " + text));
        Assert.True(Result(await h.Text("I wait a little longer.")).Ok);
        Assert.Equal(segment, clock.PortentsDelivered);
        Assert.DoesNotContain("PORTENT to show", s.PreviewPrompt("I wait."));
    }

    [Fact]
    public async Task A_clock_does_not_run_its_days_down_in_a_quarter_of_an_hour_of_talk()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var clock = s.State.Story.Trackers.Clock("clk:kept")!;
        int start = clock.Filled;
        string Tick(string narration)
        {
            var plan = PlanObject(narration, "none");
            ((System.Text.Json.Nodes.JsonArray)plan["proposals"]!).Add(new System.Text.Json.Nodes.JsonObject
                { ["kind"] = "request_clock_tick", ["clock_id"] = clock.Id, ["delta"] = 1, ["why"] = "it was shown" });
            return plan.ToJsonString();
        }
        h.Model.Enqueue(Tick("Someone lifts the first plank."));
        Assert.True(Result(await h.Text("I watch.")).Ok);
        Assert.Equal(start + 1, clock.Filled);
        s.State.PendingBeats.Clear();

        // Asked again minutes later: left out, without a repair.
        h.Model.Enqueue(Tick("Someone leads the beasts away."));
        var again = Result(await h.Text("I go on watching."));
        Assert.True(again.Ok);
        Assert.Equal(0, again.Repairs);
        Assert.Equal(start + 1, clock.Filled);

        Assert.True(s.Wait(TurnDirector.ClockRestMinutes).Ok);
        s.State.PendingBeats.Clear();
        int waited = clock.Filled;
        h.Model.Enqueue(Tick("Hours later, another plank goes."));
        Assert.True(Result(await h.Text("I watch the ramps.")).Ok);
        Assert.Equal(waited + 1, clock.Filled);
    }

    [Fact]
    public async Task What_others_demand_of_the_protagonist_is_not_the_protagonists_promise()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var other = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && c.Id.StartsWith("npc:") && s.State.Story.Register.Contains(c.Id));
        string Promise(string? quote)
        {
            var plan = PlanObject("The terms hang in the cold air.", "none");
            var p = new System.Text.Json.Nodes.JsonObject
                { ["kind"] = "make_promise", ["by"] = s.State.PlayerId, ["to"] = other.Id, ["terms"] = "Bring the oxen home.", ["due_condition"] = "by dawn" };
            if (quote is not null) p["quote"] = quote;
            ((System.Text.Json.Nodes.JsonArray)plan["proposals"]!).Add(p);
            return plan.ToJsonString();
        }
        h.Model.Enqueue(Promise(null));
        h.Model.Enqueue(Plan("The terms hang in the cold air."));
        var demanded = Result(await h.Text("The oxen sleep where I say."));
        Assert.True(demanded.Ok, demanded.Error);
        Assert.Contains("PROMISE_NOT_GIVEN", demanded.Rejections);
        Assert.Empty(s.State.Story.Trackers.Promises);

        h.Model.Enqueue(Promise("i give you my word"));
        var given = Result(await h.Text("Fine. I give you my word, they will be home."));
        Assert.True(given.Ok, given.Error + string.Join(" ", given.Rejections));
        Assert.Equal(0, given.Repairs);
        Assert.Single(s.State.Story.Trackers.Promises);
    }

    [Fact]
    public async Task After_a_long_rest_the_dm_tells_what_the_hours_did()
    {
        using var h = await StartAsync(configure: x => x.Options.DmAfterRest = true);
        var s = h.Session;
        var rest = s.Rest(Dm.Core.Campaign.RestKind.Long);
        Assert.True(rest.Ok, rest.Error);
        Assert.True(rest.HasPendingBeats);
        h.Model.Enqueue(Plan("You wake to lamplight on the ice; the count went ahead without you."));
        var told = Result(await h.Beats());
        Assert.True(told.Ok, told.Error);
        Assert.Contains("long rest", h.Model.Requests[^1].User);
        Assert.Contains("count went ahead", string.Join(" ", told.Narration));
        Assert.False(s.HasPendingBeats);
    }

    [Fact]
    public async Task Someone_can_travel_with_the_party_and_someone_elsewhere_can_arrive()
    {
        using var h = await StartAsync();
        var s = h.Session;
        var here = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !s.State.PartyIds.Contains(c.Id) && !c.Dead && c.Id.StartsWith("npc:") && s.State.Story.Register.Contains(c.Id));
        var staysBehind = s.State.Creatures.Values.First(c => c.LocationId == s.State.CurrentLocationId && !s.State.PartyIds.Contains(c.Id) && c.Id != here.Id && c.Id.StartsWith("npc:") && s.State.Story.Register.Contains(c.Id));

        var go = PlanObject("You take the towpath south, and they come with you.", "none");
        ((System.Text.Json.Nodes.JsonArray)go["effects"]!).Add(Effect("travel_to", ("exit_id", "exit_hamlet"), ("target_ids", Ids(here.Id))));
        h.Model.Enqueue(go.ToJsonString());
        var went = Result(await h.Text("I walk to the hamlet and bring them along."));
        Assert.True(went.Ok, went.Error + string.Join(" ", went.Rejections));
        Assert.Equal("loc:hamlet", s.State.CurrentLocationId);
        Assert.Equal("loc:hamlet", here.LocationId);
        Assert.Contains(here.Id, s.State.Story.Scene.Present);
        Assert.True(here.Pos.DistanceTo(s.State.Leader.Pos) <= 8);
        Assert.NotEqual("loc:hamlet", staysBehind.LocationId);
        h.Model.Enqueue(Plan("Peat smoke and a barking dog."));
        await h.Beats();

        // The one left behind walks in later: until the plan brings them, touching them is refused.
        var touch = PlanObject("They flinch.", "none");
        ((System.Text.Json.Nodes.JsonArray)touch["effects"]!).Add(Effect("condition", ("target_ids", Ids(staysBehind.Id)), ("condition", "prone")));
        var arrive = PlanObject("A figure comes down the path from the moorings, out of breath.", "none");
        ((System.Text.Json.Nodes.JsonArray)arrive["effects"]!).Add(Effect("move_creature", ("target_ids", Ids(staysBehind.Id)), ("where", "near:" + s.State.PlayerId)));
        h.Model.Enqueue(touch.ToJsonString());
        h.Model.Enqueue(arrive.ToJsonString());
        var came = Result(await h.Text("I wait by the path."));
        Assert.True(came.Ok, came.Error + string.Join(" ", came.Rejections));
        Assert.Contains("CREATURE_ABSENT", came.Rejections);
        Assert.Equal("loc:hamlet", staysBehind.LocationId);
        Assert.Contains(staysBehind.Id, s.State.Story.Scene.Present);
    }
}
