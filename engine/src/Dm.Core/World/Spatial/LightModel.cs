using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>SRD 5.2.1 illumination: bright light, dim light (lightly obscured), darkness (heavily obscured). Ordered so a higher value is brighter.</summary>
public enum LightLevel : byte { Dark = 0, Dim = 1, Bright = 2 }

/// <summary>
/// Computes the light level of cells from the location's ambient light plus point sources.
/// <list type="bullet">
/// <item><b>Base light</b> is <see cref="Ambience.BaseLight"/> ("bright", "dim" or "dark"; anything else counts
/// as bright). On an <see cref="Ambience.Outdoors"/> map the base light is sky light: cells flagged
/// <see cref="TileFlags.Roofed"/> get at most dim from it. Indoors the base light applies everywhere.</item>
/// <item><b>Map light sources</b> are objects with <c>LightRadius &gt; 0</c> whose state does not say
/// "lit"="false" (absent "lit" means lit) and that are not "broken". Every cell of the footprint emits.</item>
/// <item><b>Carried sources</b> are passed by the caller as (cell, bright radius in feet).</item>
/// <item>A source sheds bright light out to its radius and dim light for the same distance again (grid distance),
/// but only onto cells it can see (<see cref="Sight.CanSee"/>: line of sight, plus the faces of walls bounding
/// the lit space, so walls around a torch are lit and the cells behind them are not).</item>
/// <item>The result is the brightest contribution; lights never add up.</item>
/// </list>
/// </summary>
public static class LightModel
{
    /// <summary>"bright", "dim" or "dark".</summary>
    public static string ToKey(this LightLevel level) => level switch
    {
        LightLevel.Dark => "dark",
        LightLevel.Dim => "dim",
        _ => "bright",
    };

    /// <summary>Parses "bright"/"dim"/"dark" (case-insensitive); unknown or empty text is bright.</summary>
    public static LightLevel Parse(string? key) => key?.Trim().ToLowerInvariant() switch
    {
        "dark" => LightLevel.Dark,
        "dim" => LightLevel.Dim,
        _ => LightLevel.Bright,
    };

    /// <summary>True if the object currently emits light.</summary>
    public static bool IsLit(MapObject o) =>
        o.LightRadius > 0 && !(o.State.TryGetValue("lit", out var lit) && lit == "false") && !o.Flag("broken");

    /// <summary>Ambient light of a cell before point sources (see the class remarks for the roof rule). Out of bounds is dark.</summary>
    public static LightLevel BaseLevelAt(LocationMap map, GridPos cell)
    {
        if (!map.InBounds(cell)) return LightLevel.Dark;
        var level = Parse(map.Ambience.BaseLight);
        if (level == LightLevel.Bright && map.Ambience.Outdoors && (map.Tiles[map.Index(cell)].Flags & TileFlags.Roofed) != 0)
            level = LightLevel.Dim;
        return level;
    }

    /// <summary>All active point sources: lit map objects (one entry per footprint cell, in object order) then carried ones.</summary>
    public static List<(GridPos Pos, int RadiusFeet)> Sources(LocationMap map, IEnumerable<(GridPos Pos, int RadiusFeet)>? carried = null)
    {
        var list = new List<(GridPos, int)>();
        foreach (var o in map.Objects)
        {
            if (!IsLit(o)) continue;
            foreach (var p in o.Cells()) list.Add((p, o.LightRadius));
        }
        if (carried != null)
            foreach (var c in carried)
                if (c.RadiusFeet > 0) list.Add(c);
        return list;
    }

    /// <summary>Light level of one cell. Builds a <see cref="MapGrid"/> only if a source is in range; pass one to reuse it.</summary>
    public static LightLevel LevelAt(LocationMap map, GridPos cell, IEnumerable<(GridPos Pos, int RadiusFeet)>? carried = null) =>
        LevelAt(map, null, cell, carried);

    /// <inheritdoc cref="LevelAt(LocationMap, GridPos, IEnumerable{ValueTuple{GridPos, int}}?)"/>
    public static LightLevel LevelAt(LocationMap map, MapGrid? grid, GridPos cell, IEnumerable<(GridPos Pos, int RadiusFeet)>? carried = null)
    {
        if (!map.InBounds(cell)) return LightLevel.Dark;
        var level = BaseLevelAt(map, cell);
        if (level == LightLevel.Bright) return level;
        foreach (var (pos, radius) in Sources(map, carried))
        {
            int d = pos.DistanceFeet(cell);
            var gives = d <= radius ? LightLevel.Bright : d <= 2 * radius ? LightLevel.Dim : LightLevel.Dark;
            if (gives <= level) continue;
            grid ??= MapGrid.Build(map);
            if (!Sight.CanSee(grid, pos, cell)) continue;
            level = gives;
            if (level == LightLevel.Bright) break;
        }
        return level;
    }

    /// <summary>Light level of every cell, row-major (index = y * Width + x), for the renderer and vision overlay.</summary>
    public static LightLevel[] ComputeAll(LocationMap map, IEnumerable<(GridPos Pos, int RadiusFeet)>? carried = null) =>
        ComputeAll(map, MapGrid.Build(map), carried);

    /// <inheritdoc cref="ComputeAll(LocationMap, IEnumerable{ValueTuple{GridPos, int}}?)"/>
    public static LightLevel[] ComputeAll(LocationMap map, MapGrid grid, IEnumerable<(GridPos Pos, int RadiusFeet)>? carried = null)
    {
        var levels = new LightLevel[map.Width * map.Height];
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                levels[y * map.Width + x] = BaseLevelAt(map, new GridPos(x, y));

        foreach (var (pos, radius) in Sources(map, carried))
        {
            int r = 2 * radius / GridPos.FeetPerCell;
            int x0 = Math.Max(0, pos.X - r), x1 = Math.Min(map.Width - 1, pos.X + r);
            int y0 = Math.Max(0, pos.Y - r), y1 = Math.Min(map.Height - 1, pos.Y + r);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    var p = new GridPos(x, y);
                    int i = y * map.Width + x;
                    var gives = pos.DistanceFeet(p) <= radius ? LightLevel.Bright : LightLevel.Dim;
                    if (gives <= levels[i]) continue;
                    if (Sight.CanSee(grid, pos, p)) levels[i] = gives;
                }
        }
        return levels;
    }
}
