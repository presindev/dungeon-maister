using Dm.Core.Campaign;
using Dm.Core.World;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>Coming in under a roof: the party ends up inside the room, not on a doorstep behind a shut door.</summary>
public class ArrivalTests
{
    [Fact]
    public async Task Arriving_indoors_opens_the_door_and_stands_inside()
    {
        using var h = await StartAsync();
        var s = h.Session;
        // The way down is found (that is another test's business) and the hero stands at it.
        var start = s.State.Map;
        Array.Fill(start.Explored, true);
        var down = start.Exits.First(e => e.ToLocationId == "loc:barge_hold");
        s.State.Leader.Pos = down.Cells.First(start.IsWalkable);
        var o = s.UseExit(down.Id);
        Assert.True(o.Ok, o.Error);
        var map = s.State.Map;
        Assert.Equal("loc:barge_hold", s.State.CurrentLocationId);
        Assert.False(map.Ambience.Outdoors);

        var back = map.Exits.First(e => e.ToLocationId == "loc:moorings");
        var door = map.Objects.Where(d => d.Kind.Contains("door")).OrderBy(d => back.Cells.Min(c => c.DistanceTo(d.Pos))).First();
        Assert.True(door.Flag("open"));
        Assert.True(map.IsWalkable(s.State.Leader.Pos));
        Assert.DoesNotContain(s.State.Leader.Pos, back.Cells);
        Assert.NotNull(map.ZoneAt(s.State.Leader.Pos));
        // Still close enough to turn round and leave, and there is a room to look at.
        Assert.True(back.Cells.Min(c => c.DistanceTo(s.State.Leader.Pos)) <= 4);
        Assert.True(map.Explored.Count(e => e) > 60, $"only {map.Explored.Count(e => e)} cells seen on arrival");
    }
}
