using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World.Spatial;

public class SightTests
{
    private static GridPos P(int x, int y) => new(x, y);

    [Fact]
    public void OpenGround_HasLineOfSight()
    {
        var map = AsciiMap.Open(8, 6);
        Assert.True(Sight.HasLineOfSight(map, P(0, 0), P(7, 5)));
        Assert.True(Sight.HasLineOfSight(map, P(3, 3), P(3, 3)));
    }

    [Fact]
    public void WallBetween_Blocks_ButEndpointsNeverBlock()
    {
        var m = new AsciiMap("@.#.B");
        Assert.False(Sight.HasLineOfSight(m.Map, m['@'], m['B']));
        Assert.True(Sight.HasLineOfSight(m.Map, m['@'], P(2, 0)));   // the wall itself is seen
        Assert.True(Sight.HasLineOfSight(m.Map, P(2, 0), m['B']));
    }

    [Fact]
    public void CornerRule_BlockedOnlyIfBothCornerCellsBlock()
    {
        var both = new AsciiMap(
            "@#",
            "#B");
        Assert.False(Sight.HasLineOfSight(both.Map, both['@'], both['B']));
        var one = new AsciiMap(
            "@#",
            ".B");
        Assert.True(Sight.HasLineOfSight(one.Map, one['@'], one['B']));
        var far = new AsciiMap(
            "@...",
            "..#.",
            ".#..",
            "...B");
        Assert.False(Sight.HasLineOfSight(far.Map, far['@'], far['B']));
        var farOne = new AsciiMap(
            "@...",
            "..#.",
            "....",
            "...B");
        Assert.True(Sight.HasLineOfSight(farOne.Map, farOne['@'], farOne['B']));
    }

    [Fact]
    public void Doors_BlockSightWhenClosed_NotWhenOpen()
    {
        var closed = new AsciiMap("@.D.B");
        Assert.False(Sight.HasLineOfSight(closed.Map, closed['@'], closed['B']));
        var locked = new AsciiMap("@.L.B");
        Assert.False(Sight.HasLineOfSight(locked.Map, locked['@'], locked['B']));
        var open = new AsciiMap("@.O.B");
        Assert.True(Sight.HasLineOfSight(open.Map, open['@'], open['B']));
    }

    [Fact]
    public void SeeThroughObjectsWaterAndChasms_DoNotBlock_FogAndVoidDo()
    {
        foreach (var row in new[] { "@.T.B", "@.P.B", "@~w_B" })
        {
            var m = new AsciiMap(row);
            Assert.True(Sight.HasLineOfSight(m.Map, m['@'], m['B']));
        }
        foreach (var row in new[] { "@.f.B", "@. .B" })
        {
            var m = new AsciiMap(row);
            Assert.False(Sight.HasLineOfSight(m.Map, m['@'], m['B']));
        }
    }

    [Fact]
    public void OutOfBoundsEndpoints_AreHandled()
    {
        var map = AsciiMap.Open(3, 3);
        Assert.True(Sight.HasLineOfSight(map, P(1, 1), P(3, 1)));    // just outside: an endpoint
        Assert.False(Sight.HasLineOfSight(map, P(1, 1), P(5, 1)));   // passes through out-of-bounds cells
    }

    [Theory]
    [InlineData(101UL)]
    [InlineData(102UL)]
    [InlineData(103UL)]
    [InlineData(104UL)]
    [InlineData(105UL)]
    [InlineData(106UL)]
    public void LineOfSight_IsExactlySymmetric_OnRandomMaps(ulong seed)
    {
        const int w = 13, h = 11;
        var grid = MapGrid.Build(AsciiMap.Random(seed, w, h, 22));
        int seen = 0, unseen = 0;
        for (int i = 0; i < w * h; i++)
            for (int j = i + 1; j < w * h; j++)
            {
                var a = grid.PosOf(i);
                var b = grid.PosOf(j);
                bool ab = Sight.HasLineOfSight(grid, a, b);
                Assert.Equal(ab, Sight.HasLineOfSight(grid, b, a));
                if (ab) seen++; else unseen++;
            }
        Assert.True(seen > 100 && unseen > 100); // the maps exercise both outcomes
    }

    [Theory]
    [InlineData(201UL)]
    [InlineData(202UL)]
    [InlineData(203UL)]
    public void FieldOfView_MatchesLineOfSight_ForSeeThroughCells_AndContainsAllLosCells(ulong seed)
    {
        const int w = 14, h = 12;
        var map = AsciiMap.Random(seed, w, h, 22);
        var grid = MapGrid.Build(map);
        var rng = new Rng(seed, 5);
        for (int trial = 0; trial < 6; trial++)
        {
            var origin = P(rng.Next(w), rng.Next(h));
            const int radius = 30;
            var fov = Sight.FieldOfView(grid, origin, radius);
            Assert.Contains(origin, fov);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = P(x, y);
                    bool inRange = origin.DistanceFeet(c) <= radius;
                    bool los = inRange && Sight.HasLineOfSight(grid, origin, c);
                    if (los) Assert.Contains(c, fov);
                    if (!inRange) Assert.DoesNotContain(c, fov);
                    if (!grid.BlocksSight(c)) Assert.Equal(los, fov.Contains(c));
                    // Symmetry between two see-through cells.
                    if (!grid.BlocksSight(c) && !grid.BlocksSight(origin) && fov.Contains(c))
                        Assert.Contains(origin, Sight.FieldOfView(grid, c, radius));
                }
        }
    }

    [Fact]
    public void FieldOfView_ShowsTheWallsOfARoom_ButNotBeyond()
    {
        var m = new AsciiMap(
            "#######..",
            "#@....#..",
            "#.....D..",
            "#######..");
        var fov = Sight.FieldOfView(m.Map, m['@'], 60);
        for (int y = 0; y < 4; y++)
            for (int x = 0; x < 7; x++)
                Assert.Contains(P(x, y), fov);          // floor, every wall face incl. corners, and the closed door
        for (int y = 0; y < 4; y++)
            for (int x = 7; x < 9; x++)
                Assert.DoesNotContain(P(x, y), fov);    // nothing outside
    }

    [Fact]
    public void FieldOfView_RespectsRadius_AndMapOverloadMatchesGrid()
    {
        var map = AsciiMap.Open(20, 20);
        var fov = Sight.FieldOfView(map, P(10, 10), 15);
        Assert.Equal(49, fov.Count);
        Assert.Contains(P(13, 13), fov);
        Assert.DoesNotContain(P(14, 10), fov);
        Assert.Single(Sight.FieldOfView(map, P(10, 10), 0));
        Assert.True(fov.SetEquals(Sight.FieldOfView(MapGrid.Build(map), P(10, 10), 15)));
    }

    [Fact]
    public void FieldOfView_OpeningADoorRevealsTheCorridor()
    {
        var m = new AsciiMap(
            "#####",
            "#@D.B",
            "#####");
        Assert.DoesNotContain(m['B'], Sight.FieldOfView(m.Map, m['@'], 60));
        m.Map.Objects[0].SetFlag("open", true);
        Assert.Contains(m['B'], Sight.FieldOfView(m.Map, m['@'], 60));
    }

    // ---- cover -------------------------------------------------------------------------------------------

    [Fact]
    public void Cover_None_InTheOpen_AndForAdjacentCells()
    {
        var m = new AsciiMap("@...B");
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(m.Map, m['@'], m['B']));
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(m.Map, m['@'], m['@']));
        var diag = new AsciiMap(
            "@#",
            ".B");
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(diag.Map, diag['@'], diag['B']));
    }

    [Fact]
    public void Cover_None_WhenWallsOnlyFlankTheLineOfFire()
    {
        var m = new AsciiMap(
            "#####",
            "@...B",
            "#####");
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(m.Map, m['@'], m['B']));
        var doorway = new AsciiMap(
            "..@..",
            "##.##",
            "..B..");
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(doorway.Map, doorway['@'], doorway['B']));
    }

    [Fact]
    public void Cover_Total_BehindAWallOrClosedDoor()
    {
        foreach (var row in new[] { "@.#.B", "@.D.B", "@. .B" })
        {
            var m = new AsciiMap(row);
            Assert.Equal(CoverLevel.Total, Sight.CoverBetween(m.Map, m['@'], m['B']));
        }
        var gap = new AsciiMap(
            "@#",
            "#B");
        Assert.Equal(CoverLevel.Total, Sight.CoverBetween(gap.Map, gap['@'], gap['B']));
    }

    [Fact]
    public void Cover_Half_ShootingThroughADoorwayAtAnAngle()
    {
        // From the best attacker corner one of the four lines to the target's corners clips the door jamb.
        var m = new AsciiMap(
            ".@...",
            "##.##",
            "...B.");
        Assert.Equal(CoverLevel.Half, Sight.CoverBetween(m.Map, m['@'], m['B']));
        Assert.Equal(CoverLevel.Half, Sight.CoverBetween(m.Map, m['B'], m['@']));
    }

    [Fact]
    public void Cover_Half_FromALowObjectOrAnInterveningCreature()
    {
        var table = new AsciiMap("@.T.B");
        Assert.Equal(CoverLevel.Half, Sight.CoverBetween(table.Map, table['@'], table['B']));

        var open = new AsciiMap("@.c.B", "....x");
        var creature = open['c'];
        Assert.Equal(CoverLevel.Half, Sight.CoverBetween(open.Map, open['@'], open['B'], p => p == creature));
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(open.Map, open['@'], open['B']));
        // A creature that is not between them, and the two combatants themselves, grant nothing.
        var bystander = open['x'];
        var a = open['@'];
        var b = open['B'];
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(open.Map, a, b, p => p == bystander || p == a || p == b));
    }

    [Fact]
    public void Cover_ThreeQuarters_FromAPortcullis_AndCoverDoesNotStack()
    {
        var m = new AsciiMap("@.P.B");
        Assert.Equal(CoverLevel.ThreeQuarters, Sight.CoverBetween(m.Map, m['@'], m['B']));
        var both = new AsciiMap("@TPcB");
        var creature = both['c'];
        Assert.Equal(CoverLevel.ThreeQuarters, Sight.CoverBetween(both.Map, both['@'], both['B'], p => p == creature));
    }

    [Theory]
    [InlineData(301UL)]
    [InlineData(302UL)]
    [InlineData(303UL)]
    public void Cover_Invariants_OnRandomMaps(ulong seed)
    {
        const int w = 10, h = 9;
        var grid = MapGrid.Build(AsciiMap.Random(seed, w, h, 22));
        var levels = new int[4];
        for (int i = 0; i < w * h; i++)
            for (int j = 0; j < w * h; j++)
            {
                var a = grid.PosOf(i);
                var b = grid.PosOf(j);
                var cover = Sight.CoverBetween(grid, a, b);
                levels[(int)cover]++;
                // Total cover is exactly "no line of effect".
                Assert.Equal(!Sight.HasLineOfEffect(grid, a, b), cover == CoverLevel.Total);
                // Adjacent cells with a line of effect never have cover.
                if (a.DistanceTo(b) <= 1 && cover != CoverLevel.Total) Assert.Equal(CoverLevel.None, cover);
                // An extra creature somewhere can only add cover, and at most raises None to Half.
                var withCreature = Sight.CoverBetween(grid, a, b, p => p.X == 4);
                Assert.True(withCreature >= cover);
                if (cover >= CoverLevel.Half) Assert.Equal(cover, withCreature);
            }
        // None, Half and Total all occur. (Three-quarters from full-cell walls alone is geometrically rare;
        // in practice it comes from objects with Cover = ThreeQuarters, tested separately.)
        Assert.True(levels[0] > 0 && levels[1] > 0 && levels[3] > 0);
    }

    [Fact]
    public void Cover_OpenDoorAndFog_GrantNoCover_TotalCoverObjectDoes()
    {
        var open = new AsciiMap("@.O.B");
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(open.Map, open['@'], open['B']));
        var fog = new AsciiMap("@.f.B");
        Assert.False(Sight.HasLineOfSight(fog.Map, fog['@'], fog['B']));
        Assert.Equal(CoverLevel.None, Sight.CoverBetween(fog.Map, fog['@'], fog['B']));

        var glass = new AsciiMap("@...B");
        glass.Map.Objects.Add(new MapObject { Id = "glass", Kind = "glass_wall", Pos = P(2, 0), BlocksMove = true, Cover = CoverLevel.Total });
        Assert.True(Sight.HasLineOfSight(glass.Map, glass['@'], glass['B']));
        Assert.Equal(CoverLevel.Total, Sight.CoverBetween(glass.Map, glass['@'], glass['B']));
    }

    // ---- explored ----------------------------------------------------------------------------------------

    [Fact]
    public void MarkExplored_CountsNewCellsOnly()
    {
        var map = AsciiMap.Open(4, 3);
        Assert.Equal(3, Sight.MarkExplored(map, new[] { P(0, 0), P(1, 0), P(1, 0), P(3, 2), P(9, 9), P(-1, 0) }));
        Assert.Equal(1, Sight.MarkExplored(map, new[] { P(0, 0), P(2, 2) }));
        Assert.True(map.Explored[map.Index(P(3, 2))]);
        Assert.False(map.Explored[map.Index(P(2, 0))]);
        Assert.Equal(4, map.Explored.Count(e => e));
    }

    [Fact]
    public void MarkExplored_ResizesAMismatchedArray_KeepingMarks()
    {
        var map = AsciiMap.Open(4, 3);
        map.Explored = new[] { true, false };
        Assert.Equal(1, Sight.MarkExplored(map, new[] { P(0, 0), P(3, 2) }));
        Assert.Equal(12, map.Explored.Length);
        Assert.True(map.Explored[0]);

        var fov = Sight.FieldOfView(map, P(1, 1), 5);
        Assert.Equal(8, Sight.MarkExplored(map, fov)); // 9 cells, (0,0) already known
    }
}
