using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>
/// An immutable per-cell snapshot of everything the spatial algorithms need from a <see cref="LocationMap"/>:
/// terrain passability, difficult terrain, blocking objects (with doors kept apart), sight blockers,
/// solid obstacles and object cover. It is built in one pass over the tiles and one pass over
/// <see cref="LocationMap.Objects"/>, so path-finding, field of view and light floods never fall back to the
/// linear <see cref="LocationMap.ObjectsAt"/> scan.
/// <para>
/// The snapshot does not track the map: rebuild it after a door opens, an object breaks or terrain changes.
/// Every spatial API has an overload taking a <see cref="MapGrid"/> so one snapshot can serve many queries.
/// </para>
/// <para>Object rules (mirroring <see cref="LocationMap.IsWalkable"/> and <see cref="LocationMap.BlocksSight"/>):
/// an object whose state has "open"="true" or "broken"="true" is inert (blocks nothing, grants no cover).
/// A door is an object tagged "door" (or of kind "door"); a blocking door is "closed", and "locked" when its
/// state has "locked"="true".</para>
/// </summary>
public sealed class MapGrid
{
    [Flags]
    private enum Cell : ushort
    {
        None = 0,
        /// <summary>Terrain kind is walkable (floor, shallow or deep water).</summary>
        Walkable = 1,
        Difficult = 2,
        DeepWater = 4,
        /// <summary>A non-door object blocks movement.</summary>
        Blocked = 8,
        /// <summary>A closed, unlocked door blocks movement.</summary>
        ClosedDoor = 16,
        /// <summary>A closed, locked door blocks movement.</summary>
        LockedDoor = 32,
        /// <summary>Blocks sight: wall, void, heavily obscured tile or sight-blocking object.</summary>
        Opaque = 64,
        /// <summary>Physically solid for cover and areas of effect: wall, void, sight-blocking object or total-cover object.</summary>
        Solid = 128,
        /// <summary>An open fire on the ground: nobody walks into it while there is any way round.</summary>
        Fire = 256,
    }

    private readonly Cell[] _cells;
    private readonly CoverLevel[] _cover;

    public int Width { get; }
    public int Height { get; }

    private MapGrid(int width, int height)
    {
        Width = width;
        Height = height;
        _cells = new Cell[width * height];
        _cover = new CoverLevel[width * height];
    }

    /// <summary>Takes the snapshot. Cost: O(cells + object footprint cells).</summary>
    public static MapGrid Build(LocationMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var grid = new MapGrid(Math.Max(0, map.Width), Math.Max(0, map.Height));
        int n = grid._cells.Length;
        for (int i = 0; i < n; i++)
        {
            // A map whose tile array is short is treated as void there rather than throwing.
            Tile t = i < map.Tiles.Length ? map.Tiles[i] : default;
            Cell c = Cell.None;
            if (t.Walkable) c |= Cell.Walkable;
            if (t.IsDifficult) c |= Cell.Difficult;
            if (t.Kind == TileKind.DeepWater) c |= Cell.DeepWater;
            if (t.BlocksSight) c |= Cell.Opaque | Cell.Solid;
            if ((t.Flags & TileFlags.HeavilyObscured) != 0) c |= Cell.Opaque;
            grid._cells[i] = c;
        }

        foreach (var o in map.Objects)
        {
            if (o.Flag("open") || o.Flag("broken")) continue;
            Cell add = Cell.None;
            if (o.BlocksMove)
                add |= !IsDoor(o) ? Cell.Blocked : o.Flag("locked") ? Cell.LockedDoor : Cell.ClosedDoor;
            if (MapObject.IsOpenFire(o.Kind)) add |= Cell.Fire;
            if (o.BlocksSight) add |= Cell.Opaque | Cell.Solid;
            if (o.Cover == CoverLevel.Total) add |= Cell.Solid;
            if (add == Cell.None && o.Cover == CoverLevel.None) continue;
            foreach (var p in o.Cells())
            {
                if (!grid.InBounds(p)) continue;
                int i = p.Y * grid.Width + p.X;
                grid._cells[i] |= add;
                if (o.Cover > grid._cover[i]) grid._cover[i] = o.Cover;
            }
        }
        return grid;
    }

    /// <summary>True for objects tagged "door" or of kind "door".</summary>
    public static bool IsDoor(MapObject o) => o.Kind == "door" || o.Tags.Contains("door");

    public bool InBounds(GridPos p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
    public int Index(GridPos p) => p.Y * Width + p.X;
    public GridPos PosOf(int index) => new(index % Width, index / Width);

    private Cell Get(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height ? _cells[y * Width + x] : Cell.Opaque | Cell.Solid;

    /// <summary>Same answer as <see cref="LocationMap.BlocksSight"/> at snapshot time (out of bounds blocks).</summary>
    public bool BlocksSight(GridPos p) => (Get(p.X, p.Y) & Cell.Opaque) != 0;
    internal bool BlocksSight(int x, int y) => (Get(x, y) & Cell.Opaque) != 0;

    /// <summary>
    /// True if the cell is a physical barrier for cover and areas of effect: wall, void, out of bounds,
    /// a sight-blocking object or an object granting total cover. Unlike <see cref="BlocksSight(GridPos)"/>,
    /// heavy obscurement (fog) is not solid.
    /// </summary>
    public bool IsSolid(GridPos p) => (Get(p.X, p.Y) & Cell.Solid) != 0;
    internal bool IsSolid(int x, int y) => (Get(x, y) & Cell.Solid) != 0;

    /// <summary>Double movement cost to enter (difficult flag, shallow or deep water).</summary>
    public bool IsDifficult(GridPos p) => (Get(p.X, p.Y) & Cell.Difficult) != 0;

    public bool IsDeepWater(GridPos p) => (Get(p.X, p.Y) & Cell.DeepWater) != 0;

    /// <summary>A closed door (locked or not) stands in this cell.</summary>
    public bool HasClosedDoor(GridPos p) => (Get(p.X, p.Y) & (Cell.ClosedDoor | Cell.LockedDoor)) != 0;

    /// <summary>A closed and locked door stands in this cell.</summary>
    public bool HasLockedDoor(GridPos p) => (Get(p.X, p.Y) & Cell.LockedDoor) != 0;

    /// <summary>The strongest cover level of any active object occupying the cell (None if none).</summary>
    public CoverLevel ObjectCover(GridPos p) => InBounds(p) ? _cover[Index(p)] : CoverLevel.None;

    /// <summary>
    /// Terrain and objects only (no creatures). With all defaults this equals <see cref="LocationMap.IsWalkable"/>
    /// at snapshot time.
    /// </summary>
    /// <param name="throughClosedDoors">Treat closed, unlocked doors as passable.</param>
    /// <param name="throughLockedDoors">Treat locked doors as passable too.</param>
    /// <param name="allowDeepWater">If false, deep water is impassable.</param>
    public bool IsPassable(GridPos p, bool throughClosedDoors = false, bool throughLockedDoors = false, bool allowDeepWater = true)
    {
        Cell c = Get(p.X, p.Y);
        if ((c & Cell.Walkable) == 0 || (c & Cell.Blocked) != 0) return false;
        if ((c & Cell.ClosedDoor) != 0 && !throughClosedDoors) return false;
        if ((c & Cell.LockedDoor) != 0 && !throughLockedDoors) return false;
        if ((c & Cell.DeepWater) != 0 && !allowDeepWater) return false;
        return true;
    }

    /// <summary>What a path is charged for this cell: its cost in feet, and far more than any detour for a fire.</summary>
    public int PathCostFeet(GridPos p) => EnterCostFeet(p) + ((Get(p.X, p.Y) & Cell.Fire) != 0 ? FireCostFeet : 0);
    public const int FireCostFeet = 1000;

    /// <summary>Feet of movement spent to enter the cell: 5, or 10 for difficult terrain.</summary>
    public int EnterCostFeet(GridPos p) => IsDifficult(p) ? 2 * GridPos.FeetPerCell : GridPos.FeetPerCell;
}
