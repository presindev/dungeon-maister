using Dm.Core.World;
using Dm.Core.Common;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World.Spatial;

public class PathfinderTests
{
    private static GridPos P(int x, int y) => new(x, y);

    [Fact]
    public void StraightPath_ExcludesStart_IncludesDestination()
    {
        var m = new AsciiMap("@...B");
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B']);
        Assert.True(r.Found);
        Assert.Equal(new[] { P(1, 0), P(2, 0), P(3, 0), P(4, 0) }, r.Cells);
        Assert.Equal(20, r.CostFeet);
        Assert.Equal(new[] { 5, 10, 15, 20 }, r.CumulativeCostFeet);
    }

    [Fact]
    public void A_fire_is_walked_round_and_never_offered_but_cannot_seal_a_passage()
    {
        var open = AsciiMap.Open(5, 5);
        open.Objects.Add(new MapObject { Id = "obj:fire", Kind = "campfire", Pos = P(2, 2) });
        var round = Pathfinder.FindPath(open, P(0, 2), P(4, 2));
        Assert.True(round.Found);
        Assert.DoesNotContain(P(2, 2), round.Cells);
        Assert.Equal(20, round.CostFeet);
        var reach = Pathfinder.ReachableCells(open, P(0, 2), 60);
        Assert.False(reach.ContainsKey(P(2, 2)));
        Assert.Equal(24, reach.Count);
        var hall = AsciiMap.Open(5, 1);
        hall.Objects.Add(new MapObject { Id = "obj:fire", Kind = "campfire", Pos = P(2, 0) });
        Assert.True(Pathfinder.FindPath(hall, P(0, 0), P(4, 0)).Found);
    }

    [Fact]
    public void DiagonalSteps_CostFiveFeetEach()
    {
        var r = Pathfinder.FindPath(AsciiMap.Open(5, 5), P(0, 0), P(3, 3));
        Assert.True(r.Found);
        Assert.Equal(15, r.CostFeet);
        Assert.Equal(new[] { P(1, 1), P(2, 2), P(3, 3) }, r.Cells);
    }

    [Fact]
    public void SameCell_IsFoundWithNoSteps()
    {
        var r = Pathfinder.FindPath(AsciiMap.Open(3, 3), P(1, 1), P(1, 1));
        Assert.True(r.Found);
        Assert.Empty(r.Cells);
        Assert.Equal(0, r.CostFeet);
    }

    [Fact]
    public void OutOfBoundsOrWallDestination_NotFound()
    {
        var m = new AsciiMap("@.#");
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], P(2, 0)).Found);
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], P(9, 0)).Found);
        Assert.False(Pathfinder.FindPath(m.Map, P(-1, 0), P(1, 0)).Found);
        Assert.Equal(0, PathResult.NotFound.CostFeet);
    }

    [Fact]
    public void NoCornerCutting_AroundAnLCorner()
    {
        var m = new AsciiMap(
            "@#",
            ".B");
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B']);
        Assert.True(r.Found);
        Assert.Equal(new[] { P(0, 1), P(1, 1) }, r.Cells);
        Assert.Equal(10, r.CostFeet);
    }

    [Fact]
    public void NoCornerCutting_ThroughADiagonalGapBetweenTwoWalls()
    {
        var m = new AsciiMap(
            "@#",
            "#B");
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B']).Found);
    }

    [Fact]
    public void NoCornerCutting_PastBlockingObjectsAndChasms()
    {
        var table = new AsciiMap(
            "@T",
            "#B");
        Assert.False(Pathfinder.FindPath(table.Map, table['@'], table['B']).Found);
        var chasm = new AsciiMap(
            "@_",
            ".B");
        Assert.Equal(10, Pathfinder.FindPath(chasm.Map, chasm['@'], chasm['B']).CostFeet);
    }

    [Fact]
    public void DifficultTerrain_CostsDouble()
    {
        var m = new AsciiMap("@:B");
        Assert.Equal(15, Pathfinder.FindPath(m.Map, m['@'], m['B']).CostFeet);
        var water = new AsciiMap("@~B");
        Assert.Equal(15, Pathfinder.FindPath(water.Map, water['@'], water['B']).CostFeet);
        var into = new AsciiMap("@.:");
        Assert.Equal(15, Pathfinder.FindPath(into.Map, into['@'], P(2, 0)).CostFeet);
    }

    [Fact]
    public void PrefersRouteAroundDifficultTerrain()
    {
        var m = new AsciiMap(
            "@:::B",
            ".....");
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B']);
        Assert.Equal(20, r.CostFeet);
        var grid = MapGrid.Build(m.Map);
        Assert.DoesNotContain(r.Cells, c => grid.IsDifficult(c));
    }

    [Fact]
    public void Budget_CutsOffLongerPaths()
    {
        var m = new AsciiMap("@....B");
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { MaxCostFeet = 20 }).Found);
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { MaxCostFeet = 25 });
        Assert.True(r.Found);
        Assert.Equal(25, r.CostFeet);
    }

    [Fact]
    public void TrimToBudget_KeepsAffordablePrefix()
    {
        var m = new AsciiMap("@.:..B");
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B']);
        Assert.Equal(30, r.CostFeet);
        var trimmed = r.TrimToBudget(15);
        Assert.True(trimmed.Found);
        Assert.Equal(new[] { P(1, 0), P(2, 0) }, trimmed.Cells);
        Assert.Equal(15, trimmed.CostFeet);
        Assert.Single(r.TrimToBudget(14).Cells);
        Assert.Same(r, r.TrimToBudget(30));
    }

    [Fact]
    public void OccupiedCells_AreImpassable_ButDoNotBlockDiagonals()
    {
        var corridor = new AsciiMap("@...B");
        var blocker = P(2, 0);
        Assert.False(Pathfinder.FindPath(corridor.Map, corridor['@'], corridor['B'], new PathOptions { Occupied = p => p == blocker }).Found);

        var wide = new AsciiMap(
            "@...B",
            ".....");
        var r = Pathfinder.FindPath(wide.Map, wide['@'], wide['B'], new PathOptions { Occupied = p => p == blocker });
        Assert.True(r.Found);
        Assert.Equal(20, r.CostFeet);
        Assert.DoesNotContain(blocker, r.Cells);
    }

    [Fact]
    public void OccupiedDestination_NotFound()
    {
        var m = new AsciiMap("@..B");
        var dest = m['B'];
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], dest, new PathOptions { Occupied = p => p == dest }).Found);
    }

    [Fact]
    public void ClosedDoor_BlocksUnlessPlanningThroughDoors()
    {
        var m = new AsciiMap("@.D.B");
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B']).Found);
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { ThroughClosedDoors = true });
        Assert.True(r.Found);
        Assert.Equal(20, r.CostFeet);
    }

    [Fact]
    public void LockedDoor_NeedsThroughLockedDoors()
    {
        var m = new AsciiMap("@.L.B");
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B']).Found);
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { ThroughClosedDoors = true }).Found);
        Assert.True(Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { ThroughLockedDoors = true }).Found);
    }

    [Fact]
    public void OpenDoor_IsPassable_AndOpeningADoorNeedsANewSnapshot()
    {
        var open = new AsciiMap("@.O.B");
        Assert.True(Pathfinder.FindPath(open.Map, open['@'], open['B']).Found);

        var m = new AsciiMap("@.D.B");
        var stale = MapGrid.Build(m.Map);
        m.Map.Objects[0].SetFlag("open", true);
        Assert.False(Pathfinder.FindPath(stale, m['@'], m['B']).Found);
        Assert.True(Pathfinder.FindPath(MapGrid.Build(m.Map), m['@'], m['B']).Found);
    }

    [Fact]
    public void ClosedDoorAtACorner_StillBlocksDiagonalWhenPlanningThroughDoors()
    {
        var m = new AsciiMap(
            "@D",
            ".B");
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { ThroughClosedDoors = true });
        Assert.Equal(10, r.CostFeet);
    }

    [Fact]
    public void DeepWater_AllowedByDefault_OptionalForNonSwimmers()
    {
        var m = new AsciiMap("@wB");
        Assert.Equal(15, Pathfinder.FindPath(m.Map, m['@'], m['B']).CostFeet);
        Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B'], new PathOptions { AllowDeepWater = false }).Found);
    }

    [Fact]
    public void ChasmVoidAndBlockingObjects_AreImpassable()
    {
        foreach (var row in new[] { "@_B", "@ B", "@TB", "@#B" })
        {
            var m = new AsciiMap(row);
            Assert.False(Pathfinder.FindPath(m.Map, m['@'], m['B']).Found);
        }
    }

    [Fact]
    public void FindsWayThroughAMaze()
    {
        var m = new AsciiMap(
            "@#...",
            ".#.#.",
            ".#.#.",
            "...#B");
        var r = Pathfinder.FindPath(m.Map, m['@'], m['B']);
        Assert.True(r.Found);
        Assert.Equal(P(4, 3), r.Cells[^1]);
        var grid = MapGrid.Build(m.Map);
        var prev = m['@'];
        foreach (var c in r.Cells)
        {
            Assert.True(Pathfinder.CanStep(grid, prev, c - prev));
            prev = c;
        }
        Assert.Equal(Pathfinder.ReachableCells(m.Map, m['@'], 500)[m['B']], r.CostFeet);
    }

    [Fact]
    public void IsDeterministic()
    {
        var map = AsciiMap.Random(7, 20, 15, 20);
        var a = Pathfinder.FindPath(map, P(0, 0), P(19, 14), new PathOptions { ThroughClosedDoors = true });
        var b = Pathfinder.FindPath(map, P(0, 0), P(19, 14), new PathOptions { ThroughClosedDoors = true });
        Assert.Equal(a.Found, b.Found);
        Assert.Equal(a.Cells, b.Cells);
    }

    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    [InlineData(4UL)]
    public void AStarCost_MatchesDijkstraFlood_OnRandomMaps(ulong seed)
    {
        var map = AsciiMap.Random(seed, 16, 12, 20);
        var grid = MapGrid.Build(map);
        var rng = new Rng(seed, 99);
        GridPos from;
        do from = P(rng.Next(16), rng.Next(12)); while (!grid.IsPassable(from));
        var reach = Pathfinder.ReachableCells(grid, from, 1000);
        int found = 0;
        for (int y = 0; y < 12; y++)
            for (int x = 0; x < 16; x++)
            {
                var to = P(x, y);
                var r = Pathfinder.FindPath(grid, from, to);
                Assert.Equal(reach.ContainsKey(to), r.Found);
                if (!r.Found) continue;
                found++;
                Assert.Equal(reach[to], r.CostFeet);
                // The returned cells really are a legal walk of that cost.
                var prev = from;
                int cost = 0;
                foreach (var c in r.Cells)
                {
                    Assert.True(Pathfinder.CanStep(grid, prev, c - prev));
                    cost += grid.EnterCostFeet(c);
                    prev = c;
                }
                Assert.Equal(r.CostFeet, cost);
            }
        Assert.True(found > 1);
    }

    [Fact]
    public void ReachableCells_OpenField_ThirtyFeet()
    {
        var map = AsciiMap.Open(15, 15);
        var reach = Pathfinder.ReachableCells(map, P(7, 7), 30);
        Assert.Equal(13 * 13, reach.Count);
        Assert.Equal(0, reach[P(7, 7)]);
        Assert.Equal(30, reach[P(13, 13)]);
        Assert.Equal(30, reach[P(1, 7)]);
        Assert.Equal(15, reach[P(10, 6)]);
        Assert.False(reach.ContainsKey(P(0, 7)));
        Assert.Equal(25, Pathfinder.ReachableCells(map, P(7, 7), 10).Count);
        Assert.Single(Pathfinder.ReachableCells(map, P(7, 7), 4));
    }

    [Fact]
    public void ReachableCells_RespectsDifficultTerrainWallsAndOccupancy()
    {
        var m = new AsciiMap("@::.");
        var reach = Pathfinder.ReachableCells(m.Map, m['@'], 20);
        Assert.Equal(3, reach.Count);
        Assert.Equal(10, reach[P(1, 0)]);
        Assert.Equal(20, reach[P(2, 0)]);

        var room = new AsciiMap(
            "@.#.",
            "..#.",
            "....");
        var occupied = P(1, 2);
        var r2 = Pathfinder.ReachableCells(room.Map, room['@'], 30, p => p == occupied);
        Assert.False(r2.ContainsKey(occupied));
        Assert.False(r2.ContainsKey(P(2, 0)));
        // (1,1)->(2,2) would cut the wall corner at (2,1) and (1,2) is occupied, so the east side is cut off.
        Assert.False(r2.ContainsKey(P(3, 0)));
        var r3 = Pathfinder.ReachableCells(room.Map, room['@'], 30);
        Assert.Equal(30, r3[P(3, 0)]); // (1,1), (1,2), (2,2), (3,2), (3,1), (3,0): no diagonal past the wall end
    }

    [Fact]
    public void ReachableCells_OptionsOverload_PlansThroughDoors()
    {
        var m = new AsciiMap("@D.");
        var grid = MapGrid.Build(m.Map);
        Assert.Single(Pathfinder.ReachableCells(grid, m['@'], 30));
        Assert.Equal(3, Pathfinder.ReachableCells(grid, m['@'], 30, new PathOptions { ThroughClosedDoors = true }).Count);
    }

    [Fact]
    public void FindPathAdjacent_StopsNextToABlockedOrOccupiedTarget()
    {
        var m = new AsciiMap("@...#");
        var r = Pathfinder.FindPathAdjacent(m.Map, m['@'], P(4, 0));
        Assert.True(r.Found);
        Assert.Equal(P(3, 0), r.Cells[^1]);
        Assert.Equal(15, r.CostFeet);

        var open = AsciiMap.Open(7, 7);
        var foe = P(5, 5);
        var r2 = Pathfinder.FindPathAdjacent(open, P(0, 0), foe, new PathOptions { Occupied = p => p == foe });
        Assert.True(r2.Found);
        Assert.Equal(20, r2.CostFeet);
        Assert.Equal(P(4, 4), r2.Cells[^1]);
    }

    [Fact]
    public void FindPathAdjacent_AlreadyAdjacent_NoSteps_AndUnreachable_NotFound()
    {
        var open = AsciiMap.Open(4, 4);
        var r = Pathfinder.FindPathAdjacent(open, P(1, 1), P(2, 2));
        Assert.True(r.Found);
        Assert.Empty(r.Cells);

        var walled = new AsciiMap("@.#.B");
        Assert.False(Pathfinder.FindPathAdjacent(walled.Map, walled['@'], walled['B']).Found);
    }

    [Fact]
    public void FindPathAdjacent_SkipsOccupiedNeighbours()
    {
        var m = new AsciiMap("@..aB");
        var ally = m['a'];
        Assert.False(Pathfinder.FindPathAdjacent(m.Map, m['@'], m['B'], new PathOptions { Occupied = p => p == ally }).Found);
    }

    [Fact]
    public void FindPathWithin_ReachAndRangedWithLineOfSight()
    {
        var m = new AsciiMap("@....B");
        var r = Pathfinder.FindPathWithin(m.Map, m['@'], m['B'], 10);
        Assert.Equal(P(3, 0), r.Cells[^1]);
        Assert.Equal(15, r.CostFeet);

        var corner = new AsciiMap(
            "@.#B",
            "....");
        var noLos = Pathfinder.FindPathWithin(corner.Map, corner['@'], corner['B'], 30);
        Assert.True(noLos.Found);
        Assert.Empty(noLos.Cells);
        var los = Pathfinder.FindPathWithin(corner.Map, corner['@'], corner['B'], 30, requireLineOfSight: true);
        Assert.True(los.Found);
        Assert.Equal(P(2, 1), los.Cells[^1]);
        Assert.Equal(10, los.CostFeet);
    }
}
