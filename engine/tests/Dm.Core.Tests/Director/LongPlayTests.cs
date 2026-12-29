using Dm.Core.Campaign;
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
}
