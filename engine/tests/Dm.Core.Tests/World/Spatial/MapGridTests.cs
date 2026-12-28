using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World.Spatial;

public class MapGridTests
{
    [Theory]
    [InlineData(11UL)]
    [InlineData(12UL)]
    [InlineData(13UL)]
    public void Snapshot_AgreesWithLocationMapQueries(ulong seed)
    {
        var map = AsciiMap.Random(seed, 14, 10);
        var grid = MapGrid.Build(map);
        for (int y = -1; y <= map.Height; y++)
            for (int x = -1; x <= map.Width; x++)
            {
                var p = new GridPos(x, y);
                Assert.Equal(map.IsWalkable(p), grid.IsPassable(p));
                Assert.Equal(map.BlocksSight(p), grid.BlocksSight(p));
            }
    }

    [Fact]
    public void DoorsCoverAndSolidity()
    {
        var m = new AsciiMap("DLOTPf#.");
        var g = MapGrid.Build(m.Map);
        GridPos P(int x) => new(x, 0);
        Assert.True(g.HasClosedDoor(P(0)) && !g.HasLockedDoor(P(0)));
        Assert.True(g.HasClosedDoor(P(1)) && g.HasLockedDoor(P(1)));
        Assert.False(g.HasClosedDoor(P(2)));
        Assert.True(g.IsPassable(P(0), throughClosedDoors: true));
        Assert.False(g.IsPassable(P(1), throughClosedDoors: true));
        Assert.True(g.IsPassable(P(1), throughLockedDoors: true));
        Assert.Equal(CoverLevel.Half, g.ObjectCover(P(3)));
        Assert.Equal(CoverLevel.ThreeQuarters, g.ObjectCover(P(4)));
        Assert.False(g.IsSolid(P(3)));
        Assert.True(g.IsSolid(P(0)));
        Assert.True(g.BlocksSight(P(5)) && !g.IsSolid(P(5)));
        Assert.True(g.IsSolid(P(6)) && g.IsSolid(P(99)));
        Assert.Equal(5, g.EnterCostFeet(P(7)));
    }

    [Fact]
    public void BrokenObjects_AreInert_AndMultiCellFootprintsBlock()
    {
        var map = AsciiMap.Open(4, 3);
        var wagon = new MapObject { Id = "wagon", Kind = "wagon", Pos = new GridPos(1, 0), W = 2, H = 1, Rot = 1, BlocksMove = true, Cover = CoverLevel.Half };
        map.Objects.Add(wagon);
        var g = MapGrid.Build(map);
        Assert.False(g.IsPassable(new GridPos(1, 0)));
        Assert.False(g.IsPassable(new GridPos(1, 1))); // rotated: 1 wide, 2 tall
        Assert.True(g.IsPassable(new GridPos(2, 0)));
        wagon.SetFlag("broken", true);
        g = MapGrid.Build(map);
        Assert.True(g.IsPassable(new GridPos(1, 1)));
        Assert.Equal(CoverLevel.None, g.ObjectCover(new GridPos(1, 1)));
    }

    [Theory]
    [InlineData(0, -3, "north")]
    [InlineData(3, -3, "northeast")]
    [InlineData(4, 0, "east")]
    [InlineData(2, 2, "southeast")]
    [InlineData(0, 1, "south")]
    [InlineData(-2, 2, "southwest")]
    [InlineData(-5, 0, "west")]
    [InlineData(-1, -1, "northwest")]
    [InlineData(5, 1, "east")]
    [InlineData(5, 3, "southeast")]
    [InlineData(1, -5, "north")]
    [InlineData(0, 0, "here")]
    public void Compass_NamesEightWayDirections(int dx, int dy, string expected)
    {
        Assert.Equal(expected, Compass.Name(new GridPos(10, 10), new GridPos(10 + dx, 10 + dy)));
    }
}
