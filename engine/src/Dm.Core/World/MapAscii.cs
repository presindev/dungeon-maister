using System.Text;
using Dm.Core.Common;

namespace Dm.Core.World;

/// <summary>Plain-text rendering of a map for debugging, tests and CLI play.</summary>
public static class MapAscii
{
    private static readonly (char Glyph, string Meaning)[] LegendEntries =
    {
        ('#', "wall / rock"), ('%', "thicket"), ('.', "floor / ground"), (',', "path / dirt"), (':', "road / cobble"), ('"', "tall grass"),
        (';', "difficult ground"), ('~', "shallow water"), ('W', "deep water"), ('_', "chasm"), ('^', "lava"), ('=', "bridge"),
        ('+', "door"), ('L', "locked door"), ('S', "secret door"), ('/', "open door or gate"), ('-', "window"), ('<', "stairs up / ladder"), ('>', "stairs down / trapdoor"),
        ('E', "exit"), ('*', "light source"), ('T', "tree"), ('O', "pillar / standing stone"), ('&', "statue / altar / idol"), ('c', "container"),
        ('|', "fence / palisade"), ('o', "blocking prop"), ('\'', "small prop"), ('!', "trap"),
        ('@', "party spawn"), ('N', "reserved spawn (npc)"), ('B', "reserved boss spawn"), ('m', "monster spawn"),
    };

    /// <summary>
    /// Renders the map as text, one character per cell. Priority per cell: caller markers, spawns, objects, exits, terrain.
    /// </summary>
    /// <param name="markers">Extra glyphs to overlay (creatures, path, cursor).</param>
    /// <param name="legend">Append a legend of the glyphs that appear.</param>
    /// <param name="spawns">Show spawn points.</param>
    /// <param name="zones">Append the zone list with bounds.</param>
    public static string Render(LocationMap map, IReadOnlyDictionary<GridPos, char>? markers = null, bool legend = true, bool spawns = true, bool zones = false)
    {
        int W = map.Width, H = map.Height;
        var grid = new char[W * H];
        for (int i = 0; i < grid.Length; i++) grid[i] = TerrainGlyph(map.Tiles[i]);
        foreach (var e in map.Exits)
            foreach (var c in e.Cells)
                if (map.InBounds(c)) grid[map.Index(c)] = 'E';
        // Low-priority objects first so that doors, lights and containers win a shared cell.
        foreach (var o in map.Objects.OrderBy(ObjectPriority))
        {
            char g = ObjectGlyph(o);
            if (g == '\0') continue;
            foreach (var c in o.Cells())
                if (map.InBounds(c)) grid[map.Index(c)] = g;
        }
        if (spawns)
            foreach (var s in map.Spawns)
            {
                if (!map.InBounds(s.Pos)) continue;
                char g = s.Tag switch
                {
                    "party" => '@',
                    "boss" => s.ReservedFor != null ? 'B' : 'm',
                    "monster" => s.ReservedFor != null ? 'N' : 'm',
                    "ambient" or "loot" => '\0',
                    _ => s.ReservedFor != null ? 'N' : '\0',
                };
                if (g != '\0') grid[map.Index(s.Pos)] = g;
            }
        if (markers != null)
            foreach (var (p, g) in markers)
                if (map.InBounds(p)) grid[map.Index(p)] = g;

        var sb = new StringBuilder((W + 1) * H + 256);
        for (int y = 0; y < H; y++)
        {
            int end = W;
            while (end > 0 && grid[y * W + end - 1] == ' ') end--;
            sb.Append(grid, y * W, end).Append('\n');
        }
        if (legend)
        {
            var used = new HashSet<char>(grid);
            var parts = new List<string>();
            foreach (var (g, meaning) in LegendEntries)
                if (used.Contains(g)) parts.Add($"{g} {meaning}");
            sb.Append("Legend: ").Append(string.Join("  ", parts)).Append('\n');
        }
        if (zones)
            foreach (var z in map.Zones)
                sb.Append($"Zone {z.Id} [{z.Kind}] \"{z.Name}\" at ({z.X},{z.Y}) {z.W}x{z.H}{(z.Tags.Count > 0 ? " tags: " + string.Join(",", z.Tags) : "")}\n");
        return sb.ToString();
    }

    private static char TerrainGlyph(in Tile t)
    {
        switch (t.Kind)
        {
            case TileKind.Void: return ' ';
            case TileKind.Wall: return t.Surface == Surface.Leaves ? '%' : '#';
            case TileKind.ShallowWater: return '~';
            case TileKind.DeepWater: return 'W';
            case TileKind.Chasm: return t.Surface == Surface.Lava ? '^' : '_';
        }
        if (t.Surface == Surface.Bridge) return '=';
        if ((t.Flags & TileFlags.Difficult) != 0) return ';';
        return t.Surface switch
        {
            Surface.Dirt or Surface.Mud => ',',
            Surface.Cobble or Surface.Gravel => ':',
            Surface.TallGrass => '"',
            _ => '.',
        };
    }

    private static int ObjectPriority(MapObject o)
    {
        if (o.Tags.Contains("door") || o.Tags.Contains("exit")) return 9;
        if (o.LightRadius > 0) return 7;
        if (o.BlocksMove) return 6;
        if (o.Tags.Contains("container")) return 5;
        if (o.Tags.Contains("floor_cover") || o.Tags.Contains("clutter")) return 1;
        return 3;
    }

    private static char ObjectGlyph(MapObject o)
    {
        if (o.Tags.Contains("door"))
        {
            if (o.Flag("hidden")) return 'S';
            if (o.Flag("locked")) return 'L';
            return o.Flag("open") ? '/' : '+';
        }
        switch (o.Kind)
        {
            case "window" or "arrow_slit": return '-';
            case "stairs_up" or "ladder": return '<';
            case "stairs_down" or "trapdoor": return '>';
            case "portal_arch" or "cave_mouth": return 'E';
            case "pillar" or "standing_stone" or "obelisk" or "broken_pillar": return 'O';
            case "statue" or "altar" or "shrine_idol" or "broken_statue" or "gargoyle" or "font": return '&';
            case "fence" or "palisade_stake": return '|';
            case "bridge" or "rope_bridge" or "stepping_stones": return '\0';
        }
        if (o.Tags.Contains("trap")) return '!';
        if (o.Tags.Contains("tree")) return 'T';
        if (o.Tags.Contains("floor_cover") || o.Tags.Contains("overhead")) return o.LightRadius > 0 && o.BlocksMove ? '*' : '\0';
        if (o.LightRadius > 0) return '*';
        if (o.Tags.Contains("container") && o.BlocksMove) return 'c';
        if (o.BlocksMove) return 'o';
        if (o.Tags.Contains("clutter") || o.Tags.Contains("wall_mounted")) return '\0';
        return '\'';
    }
}
