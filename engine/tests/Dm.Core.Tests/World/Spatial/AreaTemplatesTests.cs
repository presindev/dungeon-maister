using Dm.Core.Common;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World.Spatial;

public class AreaTemplatesTests
{
    private static GridPos P(int x, int y) => new(x, y);
    private static readonly GridPos O = new(10, 10);
    private static readonly GridPos East = new(1, 0), North = new(0, -1), South = new(0, 1), West = new(-1, 0), SouthEast = new(1, 1), NorthEast = new(1, -1);

    [Theory]
    [InlineData(5, 5)]
    [InlineData(10, 13)]
    [InlineData(15, 29)]
    [InlineData(20, 49)]
    [InlineData(0, 1)]
    public void Sphere_CellCounts(int radiusFeet, int expected)
    {
        var cells = AreaTemplates.Sphere(O, radiusFeet);
        Assert.Equal(expected, cells.Count);
        Assert.Contains(O, cells);
        Assert.Equal(cells, AreaTemplates.Cylinder(O, radiusFeet));
    }

    [Fact]
    public void Sphere_IsEuclidean_AndSortedRowMajor()
    {
        var cells = AreaTemplates.Sphere(O, 20);
        Assert.Contains(P(14, 10), cells);
        Assert.Contains(P(12, 13), cells);       // sqrt(13) cells ≈ 18 ft
        Assert.DoesNotContain(P(13, 13), cells); // sqrt(18) cells ≈ 21.2 ft
        Assert.Equal(cells.OrderBy(c => c.Y).ThenBy(c => c.X), cells);
        Assert.Equal(cells.Count, cells.Distinct().Count());
    }

    [Fact]
    public void Cube_FifteenFeet_IsNineCellsNextToTheOrigin()
    {
        var east = AreaTemplates.Cube(O, East, 15);
        Assert.Equal(9, east.Count);
        Assert.All(east, c => Assert.True(c.X is >= 11 and <= 13 && c.Y is >= 9 and <= 11));
        var north = AreaTemplates.Cube(O, North, 15);
        Assert.Equal(9, north.Count);
        Assert.All(north, c => Assert.True(c.Y is >= 7 and <= 9 && c.X is >= 9 and <= 11));
        var ne = AreaTemplates.Cube(O, NorthEast, 15);
        Assert.Equal(9, ne.Count);
        Assert.All(ne, c => Assert.True(c.X is >= 11 and <= 13 && c.Y is >= 7 and <= 9));
        Assert.DoesNotContain(O, east);
    }

    [Fact]
    public void Cube_OtherSizesAndCentredVariant()
    {
        Assert.Equal(4, AreaTemplates.Cube(O, West, 10).Count);
        Assert.Equal(new[] { P(8, 9), P(9, 9), P(8, 10), P(9, 10) }, AreaTemplates.Cube(O, West, 10));
        Assert.Single(AreaTemplates.Cube(O, South, 5));
        Assert.Equal(P(10, 11), AreaTemplates.Cube(O, South, 5)[0]);
        var centred = AreaTemplates.Cube(O, default, 15);
        Assert.Equal(9, centred.Count);
        Assert.Contains(O, centred);
        // A far target snaps to the nearest compass direction.
        Assert.Equal(AreaTemplates.Cube(O, East, 15), AreaTemplates.Cube(O, P(7, 1), 15));
    }

    [Fact]
    public void Cone_FifteenFeet_Orthogonal_IsSevenCells()
    {
        var east = AreaTemplates.Cone(O, East, 15);
        Assert.Equal(new[] { P(12, 9), P(13, 9), P(11, 10), P(12, 10), P(13, 10), P(12, 11), P(13, 11) }, east);
        Assert.DoesNotContain(O, east);
    }

    [Fact]
    public void Cone_IsTheSameShapeInEveryOrthogonalDirection()
    {
        var east = AreaTemplates.Cone(default, East, 30);
        Assert.Equal(24, east.Count);
        // Rotate 90° clockwise (x,y) -> (-y,x): east -> south -> west -> north.
        static HashSet<GridPos> Rot(IEnumerable<GridPos> cells) => cells.Select(c => new GridPos(-c.Y, c.X)).ToHashSet();
        var south = Rot(east);
        Assert.True(south.SetEquals(AreaTemplates.Cone(default, South, 30)));
        var west = Rot(south);
        Assert.True(west.SetEquals(AreaTemplates.Cone(default, West, 30)));
        Assert.True(Rot(west).SetEquals(AreaTemplates.Cone(default, North, 30)));
    }

    [Fact]
    public void Cone_Diagonal_AndArbitraryDirections()
    {
        var se = AreaTemplates.Cone(O, SouthEast, 15);
        Assert.Equal(new[] { P(11, 11), P(12, 11), P(13, 11), P(11, 12), P(12, 12), P(11, 13) }, se);
        // Only the direction of the vector matters.
        Assert.Equal(AreaTemplates.Cone(O, East, 15), AreaTemplates.Cone(O, P(6, 0), 15));
        // Aiming at an arbitrary target cell: the target (within length) is inside, cells behind are not.
        var target = P(13, 11);
        var aimed = AreaTemplates.Cone(O, target - O, 20);
        Assert.Contains(target, aimed);
        Assert.All(aimed, c => Assert.True(c.X > O.X));
        Assert.Empty(AreaTemplates.Cone(O, default, 15));
    }

    [Fact]
    public void Line_ThirtyFeet_IsSixCells()
    {
        Assert.Equal(new[] { P(11, 10), P(12, 10), P(13, 10), P(14, 10), P(15, 10), P(16, 10) }, AreaTemplates.Line(O, East, 30));
        Assert.Equal(new[] { P(10, 4), P(10, 5), P(10, 6), P(10, 7), P(10, 8), P(10, 9) }, AreaTemplates.Line(O, North, 30));
        Assert.Equal(12, AreaTemplates.Line(O, West, 60).Count);
    }

    [Fact]
    public void Line_DiagonalWidthAndArbitraryDirection()
    {
        // Euclidean length: 30 ft along a diagonal is 4 cell-diagonals (28.3 ft).
        Assert.Equal(new[] { P(11, 11), P(12, 12), P(13, 13), P(14, 14) }, AreaTemplates.Line(O, SouthEast, 30));
        // Width 10 ft around a centre-line axis: three cells wide.
        Assert.Equal(18, AreaTemplates.Line(O, East, 30, 10).Count);
        var slanted = AreaTemplates.Line(O, P(2, 1), 30);
        Assert.Contains(P(12, 11), slanted);
        Assert.Contains(P(14, 12), slanted);
        Assert.DoesNotContain(O, slanted);
        Assert.All(slanted, c => Assert.True(c.X > O.X && c.Y >= O.Y));
        Assert.Empty(AreaTemplates.Line(O, default, 30));
    }

    [Fact]
    public void Emanation_UsesGridDistance_AndExcludesTheOriginByDefault()
    {
        var aura = AreaTemplates.Emanation(new[] { O }, 10);
        Assert.Equal(24, aura.Count);
        Assert.DoesNotContain(O, aura);
        Assert.Contains(P(12, 12), aura);
        Assert.Equal(25, AreaTemplates.Emanation(new[] { O }, 10, includeOrigin: true).Count);
        // A two-cell creature: 4x3 block minus its own cells.
        Assert.Equal(10, AreaTemplates.Emanation(new[] { O, P(11, 10) }, 5).Count);
        Assert.Empty(AreaTemplates.Emanation(new[] { O }, 0));
    }

    [Fact]
    public void MapVariants_ClipOutOfBoundsWallsAndCellsBehindTotalCover()
    {
        var m = new AsciiMap(
            ".....",
            ".@#x.",
            ".....");
        var o = m['@'];
        var sphere = AreaTemplates.Sphere(m.Map, o, 20);
        Assert.All(sphere, c => Assert.True(m.Map.InBounds(c)));
        Assert.Contains(o, sphere);
        Assert.Contains(P(0, 0), sphere);
        Assert.DoesNotContain(P(2, 1), sphere);  // the wall itself
        Assert.DoesNotContain(m['x'], sphere);   // directly behind it
        Assert.DoesNotContain(P(4, 1), sphere);
        Assert.Contains(P(2, 0), sphere);
        Assert.Contains(P(2, 2), sphere);
        Assert.DoesNotContain(P(4, 0), sphere);  // the centre-to-centre line still clips the wall cell
        var grid = MapGrid.Build(m.Map);
        Assert.Equal(sphere, AreaTemplates.Sphere(grid, o, 20));
        Assert.Equal(sphere, AreaTemplates.Cylinder(m.Map, o, 20));

        Assert.Empty(AreaTemplates.Line(m.Map, o, East, 30));
        Assert.Equal(new[] { P(0, 1) }, AreaTemplates.Line(m.Map, o, West, 30));
        Assert.Empty(AreaTemplates.Cone(m.Map, o, East, 10));
        Assert.Equal(new[] { P(0, 1) }, AreaTemplates.Cone(m.Map, o, West, 10));
        Assert.Equal(6, AreaTemplates.Cube(m.Map, P(2, 1), East, 15).Count); // 2 columns in bounds
        var aura = AreaTemplates.Emanation(m.Map, new[] { o }, 10);
        Assert.DoesNotContain(m['x'], aura);
        Assert.DoesNotContain(P(2, 1), aura);
        Assert.Contains(P(2, 0), aura);
        Assert.Equal(7, aura.Count); // 12 in-bounds cells minus origin, wall and the 3 shadowed cells behind it
    }

    [Fact]
    public void Clip_FogDoesNotStopAnAreaOfEffect()
    {
        var m = new AsciiMap("@.f.x");
        Assert.Equal(4, AreaTemplates.Line(m.Map, m['@'], East, 20).Count);
        var door = new AsciiMap("@.D.x");
        Assert.Equal(new[] { P(1, 0) }, AreaTemplates.Line(door.Map, door['@'], East, 20));
    }
}
