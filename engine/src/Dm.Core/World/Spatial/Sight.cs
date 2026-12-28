using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>Line of sight, field of view, cover and fog-of-war bookkeeping on the tactical grid.</summary>
public static class Sight
{
    /// <summary>
    /// Whether the straight segment between the centres of cells <paramref name="a"/> and <paramref name="b"/>
    /// is unobstructed.
    /// <para>Rule: every cell whose interior the segment crosses (exact integer "supercover" walk) must not block
    /// sight, <b>except the two endpoint cells, which never block</b> (so a wall, a closed door or a fog cell can
    /// itself be seen). When the segment passes exactly through a corner shared by four cells, the two cells it
    /// only touches block the line only if <b>both</b> block sight.</para>
    /// <para>The relation is exactly symmetric: <c>HasLineOfSight(a, b) == HasLineOfSight(b, a)</c> (the walk is
    /// always performed from the lexicographically smaller endpoint). What blocks is
    /// <see cref="MapGrid.BlocksSight(GridPos)"/>: walls, void, out of bounds, heavily obscured tiles and
    /// sight-blocking objects that are neither open nor broken. Elevation is ignored.</para>
    /// </summary>
    public static bool HasLineOfSight(LocationMap map, GridPos a, GridPos b) => HasLineOfSight(MapGrid.Build(map), a, b);

    /// <inheritdoc cref="HasLineOfSight(LocationMap, GridPos, GridPos)"/>
    public static bool HasLineOfSight(MapGrid grid, GridPos a, GridPos b) => LineClear(grid, a, b, solidOnly: false);

    /// <summary>
    /// Like <see cref="HasLineOfSight(MapGrid, GridPos, GridPos)"/> but only physical barriers
    /// (<see cref="MapGrid.IsSolid(GridPos)"/>) stop the line; fog and other obscurement do not.
    /// This is the "line of effect" used for total cover and for clipping areas of effect.
    /// </summary>
    public static bool HasLineOfEffect(MapGrid grid, GridPos a, GridPos b) => LineClear(grid, a, b, solidOnly: true);

    private static bool LineClear(MapGrid grid, GridPos a, GridPos b, bool solidOnly)
    {
        // Canonical direction guarantees symmetry independent of tie handling below.
        if (b.Y < a.Y || (b.Y == a.Y && b.X < a.X)) (a, b) = (b, a);
        int nx = Math.Abs(b.X - a.X), ny = Math.Abs(b.Y - a.Y);
        int sx = Math.Sign(b.X - a.X), sy = Math.Sign(b.Y - a.Y);
        int x = a.X, y = a.Y, ix = 0, iy = 0;
        while (ix < nx || iy < ny)
        {
            // Compare where the segment next crosses a vertical vs a horizontal cell border.
            long cmp = (long)(1 + 2 * ix) * ny - (long)(1 + 2 * iy) * nx;
            if (cmp == 0)
            {
                // Exactly through a corner: blocked only if both touched cells block.
                if (Blocks(grid, x + sx, y, solidOnly) && Blocks(grid, x, y + sy, solidOnly)) return false;
                x += sx; y += sy; ix++; iy++;
            }
            else if (cmp < 0) { x += sx; ix++; }
            else { y += sy; iy++; }
            if ((x != b.X || y != b.Y) && Blocks(grid, x, y, solidOnly)) return false;
        }
        return true;
    }

    private static bool Blocks(MapGrid grid, int x, int y, bool solidOnly) => solidOnly ? grid.IsSolid(x, y) : grid.BlocksSight(x, y);

    /// <summary>
    /// What a viewer in <paramref name="origin"/> can see of <paramref name="cell"/>, for display and lighting:
    /// true if <see cref="HasLineOfSight(MapGrid, GridPos, GridPos)"/> holds, <b>or</b> the cell blocks sight itself
    /// (wall, closed door, fog) and one of its up to three neighbours on the viewer's side is a see-through cell
    /// (or the origin) in line of sight. The second clause shows the whole face of a wall running away from the
    /// viewer, which strict centre-to-centre lines miss at shallow angles. For cells that do not block sight this is
    /// exactly <see cref="HasLineOfSight(MapGrid, GridPos, GridPos)"/> and therefore symmetric.
    /// </summary>
    public static bool CanSee(MapGrid grid, GridPos origin, GridPos cell)
    {
        if (LineClear(grid, origin, cell, solidOnly: false)) return true;
        if (!grid.BlocksSight(cell)) return false;
        int tx = Math.Sign(origin.X - cell.X), ty = Math.Sign(origin.Y - cell.Y);
        return (tx != 0 && Facing(new GridPos(cell.X + tx, cell.Y)))
            || (ty != 0 && Facing(new GridPos(cell.X, cell.Y + ty)))
            || (tx != 0 && ty != 0 && Facing(new GridPos(cell.X + tx, cell.Y + ty)));

        bool Facing(GridPos n) => n == origin || (!grid.BlocksSight(n) && LineClear(grid, origin, n, solidOnly: false));
    }

    /// <summary>
    /// All in-bounds cells within <paramref name="radiusFeet"/> (grid distance, so a square region) of
    /// <paramref name="origin"/> for which <see cref="CanSee"/> holds, the origin included. Consequently, for cells
    /// that do not block sight, <c>FieldOfView(o, r).Contains(c)</c> ⇔ in range ∧ <c>HasLineOfSight(o, c)</c>, so
    /// creature-to-creature visibility is symmetric; in addition the walls, closed doors and fog cells that bound
    /// the view are included so a renderer can draw them. Light is not considered (see <see cref="LightModel"/>).
    /// </summary>
    public static HashSet<GridPos> FieldOfView(LocationMap map, GridPos origin, int radiusFeet) =>
        FieldOfView(MapGrid.Build(map), origin, radiusFeet);

    /// <inheritdoc cref="FieldOfView(LocationMap, GridPos, int)"/>
    public static HashSet<GridPos> FieldOfView(MapGrid grid, GridPos origin, int radiusFeet)
    {
        var visible = new HashSet<GridPos>();
        if (radiusFeet < 0) return visible;
        int r = radiusFeet / GridPos.FeetPerCell;
        int x0 = Math.Max(0, origin.X - r), x1 = Math.Min(grid.Width - 1, origin.X + r);
        int y0 = Math.Max(0, origin.Y - r), y1 = Math.Min(grid.Height - 1, origin.Y + r);
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                var p = new GridPos(x, y);
                if (CanSee(grid, origin, p)) visible.Add(p);
            }
        return visible;
    }

    /// <summary>
    /// Cover of a creature in cell <paramref name="target"/> against an attack or effect originating in cell
    /// <paramref name="attacker"/> (SRD 5.2.1: half +2 AC/Dex saves, three-quarters +5, total = cannot be targeted
    /// directly). Cover does not stack: the most protective obstacle counts.
    /// <para>Algorithm (the grid method: best attacker corner to the four target corners):</para>
    /// <list type="number">
    /// <item>Same cell → None.</item>
    /// <item>If the centre-to-centre line is stopped by a solid obstacle (<see cref="HasLineOfEffect"/>: wall, void,
    /// sight-blocking object, object with <c>Cover = Total</c>) → <b>Total</b>. Fog does not grant cover.</item>
    /// <item>Otherwise, for each of the attacker cell's four corners, trace segments to the four corners of the target
    /// cell. A segment is <i>blocked</i> if it crosses the interior of a solid cell, or runs exactly along a grid
    /// line / through a grid corner whose two flanking cells are both solid (the same corner rule as line of
    /// sight). The attacker's and the target's own cells never count. 0 blocked → None, 1–2 → Half,
    /// 3–4 → Three-quarters (4 is capped below Total because step 2 established a line of effect).</item>
    /// <item>On top of that, if any of the corner's four segments crosses the interior of a cell holding an active
    /// object with <c>Cover</c> Half or ThreeQuarters, the corner's result is at least that level (a low wall or
    /// table grants its cover even though it does not stop the line); if any crosses the interior of a cell for
    /// which <paramref name="creatureAt"/> is true, at least Half.</item>
    /// <item>The attacker uses the corner with the <b>least</b> resulting cover.</item>
    /// </list>
    /// <para>Consequences: adjacent cells never give cover (they share a corner or edge); open or broken objects
    /// grant none; elevation and creature size are ignored (every creature fills one cell).</para>
    /// </summary>
    public static CoverLevel CoverBetween(LocationMap map, GridPos attacker, GridPos target, Func<GridPos, bool>? creatureAt = null) =>
        CoverBetween(MapGrid.Build(map), attacker, target, creatureAt);

    /// <inheritdoc cref="CoverBetween(LocationMap, GridPos, GridPos, Func{GridPos, bool}?)"/>
    public static CoverLevel CoverBetween(MapGrid grid, GridPos attacker, GridPos target, Func<GridPos, bool>? creatureAt = null)
    {
        if (attacker == target) return CoverLevel.None;
        if (!LineClear(grid, attacker, target, solidOnly: true)) return CoverLevel.Total;

        var trace = new CornerTrace(grid, attacker, target, creatureAt);
        var best = CoverLevel.Total;
        for (int corner = 0; corner < 4 && best != CoverLevel.None; corner++)
        {
            int cx = attacker.X + (corner & 1), cy = attacker.Y + (corner >> 1);
            int blocked = 0;
            var partial = CoverLevel.None;
            for (int t = 0; t < 4; t++)
            {
                if (trace.Run(cx, cy, target.X + (t & 1), target.Y + (t >> 1), ref partial)) blocked++;
            }
            var level = blocked switch { 0 => CoverLevel.None, 1 or 2 => CoverLevel.Half, _ => CoverLevel.ThreeQuarters };
            if (partial > level) level = partial;
            if (level < best) best = level;
        }
        return best;
    }

    /// <summary>Traces one segment between grid corners (lattice points) for the cover computation.</summary>
    private readonly struct CornerTrace(MapGrid grid, GridPos attacker, GridPos target, Func<GridPos, bool>? creatureAt)
    {
        /// <summary>Returns true if the segment is blocked by solids; raises <paramref name="partial"/> for cover objects/creatures crossed.</summary>
        public bool Run(int x0, int y0, int x1, int y1, ref CoverLevel partial)
        {
            int dx = x1 - x0, dy = y1 - y0;
            bool blocked = false;
            if (dx == 0 && dy == 0) return false;
            if (dx == 0)
            {
                // Runs along the vertical grid line x = x0: only blocked where both sides are solid.
                for (int y = Math.Min(y0, y1); y < Math.Max(y0, y1); y++) blocked |= Solid(x0 - 1, y) && Solid(x0, y);
                return blocked;
            }
            if (dy == 0)
            {
                for (int x = Math.Min(x0, x1); x < Math.Max(x0, x1); x++) blocked |= Solid(x, y0 - 1) && Solid(x, y0);
                return blocked;
            }

            int nx = Math.Abs(dx), ny = Math.Abs(dy), sx = Math.Sign(dx), sy = Math.Sign(dy);
            int cx = sx > 0 ? x0 : x0 - 1, cy = sy > 0 ? y0 : y0 - 1;
            int ix = 0, iy = 0;
            blocked |= Visit(cx, cy, ref partial);
            while (true)
            {
                long cmp = (long)(ix + 1) * ny - (long)(iy + 1) * nx;
                if (cmp == 0)
                {
                    ix++; iy++;
                    if (ix == nx) break; // reached the end corner
                    blocked |= Solid(cx + sx, cy) && Solid(cx, cy + sy);
                    cx += sx; cy += sy;
                }
                else if (cmp < 0) { ix++; cx += sx; }
                else { iy++; cy += sy; }
                blocked |= Visit(cx, cy, ref partial);
            }
            return blocked;
        }

        private bool IsEndpoint(int x, int y) => (x == attacker.X && y == attacker.Y) || (x == target.X && y == target.Y);

        private bool Solid(int x, int y) => !IsEndpoint(x, y) && grid.IsSolid(x, y);

        private bool Visit(int x, int y, ref CoverLevel partial)
        {
            if (IsEndpoint(x, y)) return false;
            if (grid.IsSolid(x, y)) return true;
            var p = new GridPos(x, y);
            var c = grid.ObjectCover(p);
            if (c > partial) partial = c;
            if (partial < CoverLevel.Half && creatureAt != null && creatureAt(p)) partial = CoverLevel.Half;
            return false;
        }
    }

    /// <summary>
    /// Marks the given cells as seen in <see cref="LocationMap.Explored"/> (re-allocating the array, keeping old
    /// marks, if its length does not match the map). Out-of-bounds cells are ignored.
    /// </summary>
    /// <returns>The number of cells that were not explored before.</returns>
    public static int MarkExplored(LocationMap map, IEnumerable<GridPos> visible)
    {
        int n = map.Width * map.Height;
        if (map.Explored.Length != n)
        {
            var resized = new bool[n];
            Array.Copy(map.Explored, resized, Math.Min(n, map.Explored.Length));
            map.Explored = resized;
        }
        int added = 0;
        foreach (var p in visible)
        {
            if (!map.InBounds(p)) continue;
            int i = map.Index(p);
            if (map.Explored[i]) continue;
            map.Explored[i] = true;
            added++;
        }
        return added;
    }
}
