using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>
/// Cells covered by the SRD 5.2.1 areas of effect on the 5-ft grid.
/// <para><b>Inclusion rule:</b> a cell is in the area if its <i>centre</i> lies inside (or exactly on the border of)
/// the shape, with the shape measured in true (Euclidean) feet from the <i>centre of the origin cell</i>.
/// All tests use exact integer arithmetic, so results are identical on every platform. The one exception is
/// <see cref="Emanation(IEnumerable{GridPos}, int, bool)"/>, which uses grid distance ("within N feet of the creature",
/// the same metric as reach and range).</para>
/// <para><b>Directions</b> are vectors (dx, dy) given as a <see cref="GridPos"/>, east = (1,0), south = (0,1); to aim
/// at a cell pass <c>target - origin</c>. Only the direction matters, not the length. The eight compass directions
/// are exact; other directions give the same geometric rule applied to a rotated shape (approximate on a grid).
/// A zero vector yields an empty cone/line and an origin-centred cube.</para>
/// <para>Because diagonals are measured Euclidean here, a diagonal 30-ft line covers 4 cells where an orthogonal
/// one covers 6; that is the price of true shapes.</para>
/// <para>Every method returns cells sorted row-major (Y, then X). The overloads taking a <see cref="LocationMap"/> or
/// <see cref="MapGrid"/> clip the area with <see cref="Clip(MapGrid, GridPos, IEnumerable{GridPos})"/>.</para>
/// </summary>
public static class AreaTemplates
{
    private const int Feet = GridPos.FeetPerCell;

    /// <summary>
    /// Sphere (also the footprint of any circle): cells whose centre is within <paramref name="radiusFeet"/> of the
    /// centre of <paramref name="origin"/>; the origin cell is included. 5 ft → 5 cells, 10 ft → 13, 20 ft → 49.
    /// </summary>
    public static IReadOnlyList<GridPos> Sphere(GridPos origin, int radiusFeet)
    {
        var cells = new List<GridPos>();
        if (radiusFeet < 0) return cells;
        int r = radiusFeet / Feet;
        long limit = (long)radiusFeet * radiusFeet;
        for (int dy = -r; dy <= r; dy++)
            for (int dx = -r; dx <= r; dx++)
                if ((long)Feet * Feet * (dx * dx + dy * dy) <= limit)
                    cells.Add(new GridPos(origin.X + dx, origin.Y + dy));
        return cells;
    }

    /// <summary>Cylinder: the same footprint as <see cref="Sphere(GridPos, int)"/> (height is not modelled).</summary>
    public static IReadOnlyList<GridPos> Cylinder(GridPos origin, int radiusFeet) => Sphere(origin, radiusFeet);

    /// <summary>
    /// Cube of side <paramref name="sizeFeet"/> (n = size / 5 cells) whose origin lies on one of its faces.
    /// The direction is snapped to the nearest compass direction. Orthogonal: the cube starts in the cell next to
    /// <paramref name="origin"/> and extends n cells away, centred on the origin's row/column (for even n the extra
    /// cell goes to the smaller coordinate). Diagonal: the n×n square whose near corner cell is diagonally adjacent
    /// to the origin. The origin cell is not part of the cube unless the direction is (0,0), in which case the cube
    /// is centred on the origin. 15 ft → 9 cells.
    /// </summary>
    public static IReadOnlyList<GridPos> Cube(GridPos origin, GridPos direction, int sizeFeet)
    {
        var cells = new List<GridPos>();
        int n = sizeFeet / Feet;
        if (n <= 0) return cells;
        var d = Compass.Snap(direction);
        int x0 = Start(origin.X, d.X, n), y0 = Start(origin.Y, d.Y, n);
        for (int y = y0; y < y0 + n; y++)
            for (int x = x0; x < x0 + n; x++)
                cells.Add(new GridPos(x, y));
        return cells;

        static int Start(int o, int step, int n) => step > 0 ? o + 1 : step < 0 ? o - n : o - n / 2;
    }

    /// <summary>
    /// Cone: as wide at every point as that point is far from the origin (SRD), i.e. a half-angle of atan(½).
    /// A cell is included if its centre lies strictly ahead of the origin centre, at most
    /// <paramref name="lengthFeet"/> along the axis, and no further from the axis than half that along-distance.
    /// The origin cell is excluded. An orthogonal 15-ft cone is 7 cells (1 + 3 + 3), a diagonal one 6;
    /// an orthogonal 30-ft cone is 24.
    /// </summary>
    public static IReadOnlyList<GridPos> Cone(GridPos origin, GridPos direction, int lengthFeet)
    {
        var cells = new List<GridPos>();
        long dx = direction.X, dy = direction.Y, len2 = dx * dx + dy * dy;
        if (len2 == 0 || lengthFeet <= 0) return cells;
        int r = lengthFeet / Feet + 1;
        for (int vy = -r; vy <= r; vy++)
            for (int vx = -r; vx <= r; vx++)
            {
                long along = vx * dx + vy * dy;          // = |v|·|d|·cos
                long cross = Math.Abs(vx * dy - vy * dx); // = |v|·|d|·sin
                if (along <= 0 || 2 * cross > along) continue;
                if (Feet * Feet * along * along > (long)lengthFeet * lengthFeet * len2) continue;
                cells.Add(new GridPos(origin.X + vx, origin.Y + vy));
            }
        return cells;
    }

    /// <summary>
    /// Line from the origin: cells whose centre lies strictly ahead of the origin centre, at most
    /// <paramref name="lengthFeet"/> along the axis and at most half of <paramref name="widthFeet"/> from it.
    /// The origin cell is excluded. Orthogonal 30-ft, 5-ft-wide line → 6 cells; diagonal → 4 cells.
    /// Because the axis runs through cell centres, a 10-ft-wide orthogonal line is 3 cells wide.
    /// </summary>
    public static IReadOnlyList<GridPos> Line(GridPos origin, GridPos direction, int lengthFeet, int widthFeet = 5)
    {
        var cells = new List<GridPos>();
        long dx = direction.X, dy = direction.Y, len2 = dx * dx + dy * dy;
        if (len2 == 0 || lengthFeet <= 0 || widthFeet <= 0) return cells;
        int r = lengthFeet / Feet + widthFeet / Feet + 1;
        for (int vy = -r; vy <= r; vy++)
            for (int vx = -r; vx <= r; vx++)
            {
                long along = vx * dx + vy * dy;
                long cross = Math.Abs(vx * dy - vy * dx);
                if (along <= 0) continue;
                if (Feet * Feet * along * along > (long)lengthFeet * lengthFeet * len2) continue;
                if (4 * Feet * Feet * cross * cross > (long)widthFeet * widthFeet * len2) continue;
                cells.Add(new GridPos(origin.X + vx, origin.Y + vy));
            }
        return cells;
    }

    /// <summary>
    /// Emanation: every cell within <paramref name="distanceFeet"/> (grid distance) of any of the origin creature's
    /// or object's cells. The origin cells themselves are excluded unless <paramref name="includeOrigin"/> is set
    /// (SRD: the origin is not part of the area unless the effect says so). A 10-ft emanation from one cell is 24 cells.
    /// </summary>
    public static IReadOnlyList<GridPos> Emanation(IEnumerable<GridPos> originCells, int distanceFeet, bool includeOrigin = false)
    {
        var origins = new HashSet<GridPos>(originCells);
        var seen = new HashSet<GridPos>();
        if (distanceFeet < 0) return new List<GridPos>();
        int r = distanceFeet / Feet;
        foreach (var o in origins)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var p = new GridPos(o.X + dx, o.Y + dy);
                    if (includeOrigin || !origins.Contains(p)) seen.Add(p);
                }
        return Sorted(seen);
    }

    /// <summary>
    /// Restricts an area to the cells it actually reaches on a map: in bounds, not a solid cell (wall, void,
    /// sight-blocking or total-cover object) and not behind total cover from the point of origin, i.e. with a line
    /// of effect from <paramref name="origin"/> (<see cref="Sight.HasLineOfEffect"/>; fog does not stop effects).
    /// The origin cell is kept if it is in the area, even if solid.
    /// </summary>
    public static IReadOnlyList<GridPos> Clip(MapGrid grid, GridPos origin, IEnumerable<GridPos> cells)
    {
        var kept = new List<GridPos>();
        foreach (var p in cells)
        {
            if (!grid.InBounds(p)) continue;
            if (p != origin && (grid.IsSolid(p) || !Sight.HasLineOfEffect(grid, origin, p))) continue;
            kept.Add(p);
        }
        return kept;
    }

    /// <summary><see cref="Sphere(GridPos, int)"/> clipped to the map (see <see cref="Clip(MapGrid, GridPos, IEnumerable{GridPos})"/>).</summary>
    public static IReadOnlyList<GridPos> Sphere(MapGrid grid, GridPos origin, int radiusFeet) => Clip(grid, origin, Sphere(origin, radiusFeet));
    /// <inheritdoc cref="Sphere(MapGrid, GridPos, int)"/>
    public static IReadOnlyList<GridPos> Sphere(LocationMap map, GridPos origin, int radiusFeet) => Sphere(MapGrid.Build(map), origin, radiusFeet);

    /// <summary><see cref="Cylinder(GridPos, int)"/> clipped to the map.</summary>
    public static IReadOnlyList<GridPos> Cylinder(MapGrid grid, GridPos origin, int radiusFeet) => Sphere(grid, origin, radiusFeet);
    /// <inheritdoc cref="Cylinder(MapGrid, GridPos, int)"/>
    public static IReadOnlyList<GridPos> Cylinder(LocationMap map, GridPos origin, int radiusFeet) => Sphere(map, origin, radiusFeet);

    /// <summary><see cref="Cube(GridPos, GridPos, int)"/> clipped to the map.</summary>
    public static IReadOnlyList<GridPos> Cube(MapGrid grid, GridPos origin, GridPos direction, int sizeFeet) => Clip(grid, origin, Cube(origin, direction, sizeFeet));
    /// <inheritdoc cref="Cube(MapGrid, GridPos, GridPos, int)"/>
    public static IReadOnlyList<GridPos> Cube(LocationMap map, GridPos origin, GridPos direction, int sizeFeet) => Cube(MapGrid.Build(map), origin, direction, sizeFeet);

    /// <summary><see cref="Cone(GridPos, GridPos, int)"/> clipped to the map.</summary>
    public static IReadOnlyList<GridPos> Cone(MapGrid grid, GridPos origin, GridPos direction, int lengthFeet) => Clip(grid, origin, Cone(origin, direction, lengthFeet));
    /// <inheritdoc cref="Cone(MapGrid, GridPos, GridPos, int)"/>
    public static IReadOnlyList<GridPos> Cone(LocationMap map, GridPos origin, GridPos direction, int lengthFeet) => Cone(MapGrid.Build(map), origin, direction, lengthFeet);

    /// <summary><see cref="Line(GridPos, GridPos, int, int)"/> clipped to the map.</summary>
    public static IReadOnlyList<GridPos> Line(MapGrid grid, GridPos origin, GridPos direction, int lengthFeet, int widthFeet = 5) => Clip(grid, origin, Line(origin, direction, lengthFeet, widthFeet));
    /// <inheritdoc cref="Line(MapGrid, GridPos, GridPos, int, int)"/>
    public static IReadOnlyList<GridPos> Line(LocationMap map, GridPos origin, GridPos direction, int lengthFeet, int widthFeet = 5) => Line(MapGrid.Build(map), origin, direction, lengthFeet, widthFeet);

    /// <summary>
    /// <see cref="Emanation(IEnumerable{GridPos}, int, bool)"/> clipped to the map: a cell is kept if it is in bounds,
    /// not solid, and has a line of effect from at least one origin cell.
    /// </summary>
    public static IReadOnlyList<GridPos> Emanation(MapGrid grid, IEnumerable<GridPos> originCells, int distanceFeet, bool includeOrigin = false)
    {
        var origins = Sorted(new HashSet<GridPos>(originCells));
        var kept = new List<GridPos>();
        foreach (var p in Emanation(origins, distanceFeet, includeOrigin))
        {
            if (!grid.InBounds(p)) continue;
            bool isOrigin = origins.Contains(p);
            if (!isOrigin && grid.IsSolid(p)) continue;
            if (isOrigin || origins.Any(o => Sight.HasLineOfEffect(grid, o, p))) kept.Add(p);
        }
        return kept;
    }

    /// <inheritdoc cref="Emanation(MapGrid, IEnumerable{GridPos}, int, bool)"/>
    public static IReadOnlyList<GridPos> Emanation(LocationMap map, IEnumerable<GridPos> originCells, int distanceFeet, bool includeOrigin = false) =>
        Emanation(MapGrid.Build(map), originCells, distanceFeet, includeOrigin);

    private static List<GridPos> Sorted(IEnumerable<GridPos> cells)
    {
        var list = cells.ToList();
        list.Sort((a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.X.CompareTo(b.X));
        return list;
    }
}
