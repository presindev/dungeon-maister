using System.Text;
using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>Limits and context for <see cref="MapDescriber.Describe"/>.</summary>
public sealed class DescribeOptions
{
    /// <summary>Maximum number of lines for notable (non-clutter) object groups. Default 12.</summary>
    public int MaxObjectGroups { get; set; } = 12;
    /// <summary>Maximum number of clutter groups mentioned (all on one line). Default 3; 0 omits clutter.</summary>
    public int MaxClutterGroups { get; set; } = 3;
    /// <summary>Maximum number of other zones listed. Default 6.</summary>
    public int MaxZones { get; set; } = 6;
    /// <summary>Maximum number of exits listed. Default 8.</summary>
    public int MaxExits { get; set; } = 8;
    /// <summary>Emit the "Location:" and "Ambience:" lines. Default true.</summary>
    public bool IncludeLocation { get; set; } = true;
    /// <summary>Carried light sources (cell, bright radius in feet) for the light level at the viewer.</summary>
    public IReadOnlyList<(GridPos Pos, int RadiusFeet)>? CarriedLights { get; set; }
    /// <summary>A current snapshot to reuse for the light computation (optional).</summary>
    public MapGrid? Grid { get; set; }
}

/// <summary>
/// Turns what a viewer can see into a compact, deterministic text block for the LLM Dungeon Master.
/// <para>Only public, visible facts are emitted: objects with state "hidden"="true" and exits with
/// <see cref="MapExit.Hidden"/> are skipped, as are object states other than locked / open / closed (doors) /
/// lit / unlit / looted / broken (in particular "trapped" is never revealed). An object or exit is visible if any
/// of its cells is in the visible set; its distance and direction are those of its nearest visible cell.</para>
/// <para>Directions are 8-way compass words with north = −Y; distances are grid feet. Objects are grouped by
/// (name, state adjectives); groups, zones and exits are ordered by distance, then id. An object is "clutter" when
/// it is tagged "clutter" or "decor", or has no mechanical role at all (does not block, no cover, no light, no
/// contents, no state, no tags); clutter is summarised on one line up to
/// <see cref="DescribeOptions.MaxClutterGroups"/>.</para>
/// </summary>
public static class MapDescriber
{
    /// <summary>Builds the description. <paramref name="visibleCells"/> is typically <see cref="Sight.FieldOfView(MapGrid, GridPos, int)"/>.</summary>
    public static string Describe(LocationMap map, GridPos viewerPos, IReadOnlyCollection<GridPos> visibleCells, DescribeOptions? options = null)
    {
        options ??= new DescribeOptions();
        var visible = visibleCells as HashSet<GridPos> ?? new HashSet<GridPos>(visibleCells);
        var sb = new StringBuilder();

        if (options.IncludeLocation)
        {
            sb.Append("Location: ").Append(Text(map.Name, map.Id)).Append(" (").Append(Words(map.Kind)).Append(')');
            if (!string.IsNullOrWhiteSpace(map.Description)) sb.Append(" — ").Append(map.Description.Trim());
            sb.Append('\n');

            var a = map.Ambience;
            var light = LightModel.LevelAt(map, options.Grid, viewerPos, options.CarriedLights);
            sb.Append("Ambience: ").Append(a.Outdoors ? "outdoors" : "indoors")
              .Append(", ").Append(Words(a.TimeOfDay))
              .Append(", weather ").Append(Words(a.Weather));
            if (!string.IsNullOrWhiteSpace(a.Mood) && a.Mood != "neutral") sb.Append(", mood ").Append(Words(a.Mood));
            sb.Append("; light at viewer: ").Append(light.ToKey()).Append('\n');
        }

        AppendZones(sb, map, viewerPos, visible, options);
        AppendObjects(sb, map, viewerPos, visible, options);
        AppendExits(sb, map, viewerPos, visible, options);
        AppendTerrain(sb, map, viewerPos, visible);
        return sb.ToString().TrimEnd('\n');
    }

    // ---- zones -------------------------------------------------------------------------------------------

    private static void AppendZones(StringBuilder sb, LocationMap map, GridPos viewer, HashSet<GridPos> visible, DescribeOptions options)
    {
        var here = map.ZoneAt(viewer);
        sb.Append("Viewer zone: ");
        if (here == null) sb.Append("none (open ground)");
        else
        {
            sb.Append(Text(here.Name, here.Id)).Append(" (").Append(Words(here.Kind)).Append(')');
            if (!string.IsNullOrWhiteSpace(here.Description)) sb.Append(" — ").Append(here.Description.Trim());
        }
        sb.Append('\n');

        // Nearest visible cell per other zone.
        var nearest = new Dictionary<int, Near>();
        foreach (var p in visible)
        {
            if (!map.InBounds(p)) continue;
            int z = map.Tiles[map.Index(p)].Zone;
            if (z < 0 || z >= map.Zones.Count || ReferenceEquals(map.Zones[z], here)) continue;
            var cand = Near.Of(viewer, p);
            if (!nearest.TryGetValue(z, out var cur) || cand.CloserThan(cur)) nearest[z] = cand;
        }
        if (nearest.Count == 0) return;
        var ordered = nearest.OrderBy(kv => kv.Value.Dist).ThenBy(kv => kv.Key).ToList();
        sb.Append("Other zones in view: ");
        for (int i = 0; i < ordered.Count && i < options.MaxZones; i++)
        {
            var zone = map.Zones[ordered[i].Key];
            if (i > 0) sb.Append("; ");
            sb.Append(Text(zone.Name, zone.Id)).Append(" (").Append(Words(zone.Kind)).Append(", ")
              .Append(Where(viewer, ordered[i].Value.Cell)).Append(')');
        }
        if (ordered.Count > options.MaxZones) sb.Append("; and ").Append(ordered.Count - options.MaxZones).Append(" more");
        sb.Append('\n');
    }

    // ---- objects -----------------------------------------------------------------------------------------

    private sealed class Group
    {
        public string Name = "";
        public string Adjectives = "";
        public bool Clutter, Landmark;
        public int Count;
        public Near Nearest;
        public int MinDist => Nearest.Dist;
        public GridPos NearestCell => Nearest.Cell;
        public int MaxDist;
        public string FirstId = "";
        public int Sector = -2;      // -2 unset, -3 mixed
    }

    private static void AppendObjects(StringBuilder sb, LocationMap map, GridPos viewer, HashSet<GridPos> visible, DescribeOptions options)
    {
        var groups = new Dictionary<(string, string, bool), Group>();
        foreach (var o in map.Objects)
        {
            if (o.Flag("hidden")) continue;
            bool seen = false;
            Near near = default;
            foreach (var c in o.Cells())
            {
                if (!visible.Contains(c)) continue;
                var cand = Near.Of(viewer, c);
                if (!seen || cand.CloserThan(near)) near = cand;
                seen = true;
            }
            if (!seen) continue;

            var key = (Text(o.Name, Words(o.Kind)), Adjectives(o), IsClutter(o));
            if (!groups.TryGetValue(key, out var g))
                groups[key] = g = new Group { Name = key.Item1, Adjectives = key.Item2, Clutter = key.Item3, Landmark = IsLandmark(o), FirstId = o.Id };
            g.Count++;
            if (string.CompareOrdinal(o.Id, g.FirstId) < 0) g.FirstId = o.Id;
            if (g.Count == 1 || near.CloserThan(g.Nearest)) g.Nearest = near;
            g.MaxDist = Math.Max(g.MaxDist, near.Dist);
            int sector = Compass.Sector(viewer, near.Cell);
            g.Sector = g.Sector == -2 || g.Sector == sector ? sector : -3;
        }

        var ordered = groups.Values
            .OrderBy(g => g.MinDist).ThenBy(g => g.FirstId, StringComparer.Ordinal)
            .ThenBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.Adjectives, StringComparer.Ordinal).ToList();
        var notable = ordered.Where(g => !g.Clutter).ToList();
        var clutter = ordered.Where(g => g.Clutter).ToList();

        if (notable.Count == 0) sb.Append("Objects in view: none\n");
        else
        {
            sb.Append("Objects in view:\n");
            // What a place is known by is named however far it stands; the rest is cut by distance.
            int cut = Math.Max(0, options.MaxObjectGroups);
            foreach (var g in notable.Where((g, i) => i < cut || g.Landmark))
                sb.Append("- ").Append(Phrase(g, viewer)).Append('\n');
            int left = notable.Skip(cut).Where(g => !g.Landmark).Sum(g => g.Count);
            if (left > 0) sb.Append("- and ").Append(left).Append(" more objects farther away\n");
        }

        int cap = Math.Max(0, options.MaxClutterGroups);
        if (clutter.Count > 0 && cap > 0)
        {
            sb.Append("Clutter: ").Append(string.Join("; ", clutter.Take(cap).Select(g => Phrase(g, viewer))));
            if (clutter.Count > cap) sb.Append("; and ").Append(clutter.Skip(cap).Sum(g => g.Count)).Append(" more");
            sb.Append('\n');
        }
    }

    private static readonly HashSet<string> Landmarks = new(StringComparer.Ordinal)
    {
        "bridge", "rope_bridge", "gate", "portcullis", "portal_arch", "cave_mouth", "well", "fountain", "altar", "statue", "obelisk", "throne", "magic_circle", "winch",
        "watch_platform", "sarcophagus", "boat", "ship", "pier", "broken_bridge", "ferry", "waterfall", "crane",
    };

    /// <summary>Something people would name when they describe the place.</summary>
    public static bool IsLandmark(MapObject o) => Landmarks.Contains(o.Kind);

    private static bool IsClutter(MapObject o)
    {
        if (IsLandmark(o)) return false;
        if (o.Tags.Contains("clutter") || o.Tags.Contains("decor")) return true;
        return !o.BlocksMove && !o.BlocksSight && o.Cover == CoverLevel.None && o.LightRadius <= 0
            && o.Contents.Count == 0 && o.State.Count == 0 && o.Tags.Count == 0;
    }

    private static string Adjectives(MapObject o)
    {
        var parts = new List<string>(3);
        if (o.Flag("broken")) parts.Add("broken");
        if (o.Flag("locked")) parts.Add("locked");
        else if (o.Flag("open")) parts.Add("open");
        else if (MapGrid.IsDoor(o) && !o.Flag("broken")) parts.Add("closed");
        if (o.LightRadius > 0 && !o.Flag("broken")) parts.Add(LightModel.IsLit(o) ? "lit" : "unlit");
        if (o.Flag("looted")) parts.Add("looted");
        return string.Join(" ", parts);
    }

    private static string Phrase(Group g, GridPos viewer)
    {
        string noun = g.Count == 1 ? g.Name : Plural(g.Name);
        string phrase = g.Adjectives.Length == 0 ? noun : g.Adjectives + " " + noun;
        string head = g.Count == 1 ? Article(phrase) + " " + phrase : g.Count + " " + phrase;
        if (g.MaxDist == 0) return head + " here";
        if (g.MinDist == g.MaxDist && g.Sector >= 0) return $"{head} {g.MinDist} ft {Compass.Name(viewer, g.NearestCell)}";
        string range = g.MinDist == g.MaxDist ? $"{g.MinDist} ft" : $"{g.MinDist}–{g.MaxDist} ft";
        return g.Sector >= 0
            ? $"{head} {range} {Compass.Name(viewer, g.NearestCell)}"
            : $"{head} {range}, nearest {Compass.Name(viewer, g.NearestCell)}";
    }

    // ---- exits -------------------------------------------------------------------------------------------

    private static void AppendExits(StringBuilder sb, LocationMap map, GridPos viewer, HashSet<GridPos> visible, DescribeOptions options)
    {
        var found = new List<(int Dist, GridPos Cell, MapExit Exit)>();
        foreach (var e in map.Exits)
        {
            if (e.Hidden) continue;
            bool seen = false;
            Near near = default;
            foreach (var c in e.Cells)
            {
                if (!visible.Contains(c)) continue;
                var cand = Near.Of(viewer, c);
                if (!seen || cand.CloserThan(near)) near = cand;
                seen = true;
            }
            if (seen) found.Add((near.Dist, near.Cell, e));
        }
        if (found.Count == 0) { sb.Append("Exits in view: none\n"); return; }
        var ordered = found.OrderBy(f => f.Dist).ThenBy(f => f.Exit.Id, StringComparer.Ordinal).ToList();
        sb.Append("Exits in view: ");
        for (int i = 0; i < ordered.Count && i < options.MaxExits; i++)
        {
            var (_, cell, e) = ordered[i];
            if (i > 0) sb.Append("; ");
            sb.Append(Text(e.Label, Words(e.Kind))).Append(" (").Append(Words(e.Kind));
            if (e.Locked) sb.Append(", locked");
            sb.Append(") ").Append(Where(viewer, cell));
        }
        if (ordered.Count > options.MaxExits) sb.Append("; and ").Append(ordered.Count - options.MaxExits).Append(" more");
        sb.Append('\n');
    }

    // ---- terrain -----------------------------------------------------------------------------------------

    private static readonly string[] TerrainNames = { "shallow water", "deep water", "chasm", "difficult ground", "hazardous ground", "light obscurement", "heavy obscurement" };

    private static void AppendTerrain(StringBuilder sb, LocationMap map, GridPos viewer, HashSet<GridPos> visible)
    {
        var nearest = new Near?[TerrainNames.Length];
        var counts = new int[TerrainNames.Length];
        foreach (var p in visible)
        {
            if (!map.InBounds(p)) continue;
            var t = map.Tiles[map.Index(p)];
            Note(t.Kind == TileKind.ShallowWater, 0);
            Note(t.Kind == TileKind.DeepWater, 1);
            Note(t.Kind == TileKind.Chasm, 2);
            Note(t.Kind == TileKind.Floor && (t.Flags & TileFlags.Difficult) != 0, 3);
            Note(t.Walkable && (t.Flags & TileFlags.Hazard) != 0, 4);
            Note(t.Walkable && (t.Flags & TileFlags.LightlyObscured) != 0, 5);
            Note(t.Walkable && (t.Flags & TileFlags.HeavilyObscured) != 0, 6);

            void Note(bool applies, int kind)
            {
                if (!applies) return;
                counts[kind]++;
                var cand = Near.Of(viewer, p);
                if (nearest[kind] is not { } cur || cand.CloserThan(cur)) nearest[kind] = cand;
            }
        }
        var parts = new List<string>();
        for (int k = 0; k < TerrainNames.Length; k++)
            if (nearest[k] is { } n)
                parts.Add($"{TerrainNames[k]} {Where(viewer, n.Cell)} ({counts[k]} {(counts[k] == 1 ? "cell" : "cells")})");
        if (parts.Count > 0) sb.Append("Terrain: ").Append(string.Join("; ", parts)).Append('\n');
    }

    // ---- wording helpers ---------------------------------------------------------------------------------

    /// <summary>
    /// A candidate "nearest cell" with a total order (grid distance, then straight-line distance, then Y, then X),
    /// so that "nearest" and its compass direction never depend on set enumeration order and ties resolve to the
    /// most directly facing cell.
    /// </summary>
    private readonly record struct Near(int Dist, int Sq, GridPos Cell)
    {
        public static Near Of(GridPos viewer, GridPos cell)
        {
            int dx = cell.X - viewer.X, dy = cell.Y - viewer.Y;
            return new Near(viewer.DistanceFeet(cell), dx * dx + dy * dy, cell);
        }

        public bool CloserThan(Near o) =>
            Dist != o.Dist ? Dist < o.Dist : Sq != o.Sq ? Sq < o.Sq : Cell.Y != o.Cell.Y ? Cell.Y < o.Cell.Y : Cell.X < o.Cell.X;
    }

    private static string Where(GridPos viewer, GridPos cell) =>
        viewer == cell ? "here" : $"{viewer.DistanceFeet(cell)} ft {Compass.Name(viewer, cell)}";

    private static string Text(string? preferred, string fallback) => string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();

    private static string Words(string? key) => string.IsNullOrWhiteSpace(key) ? "unknown" : key.Trim().Replace('_', ' ');

    private static string Article(string phrase) => phrase.Length > 0 && "aeiouAEIOU".Contains(phrase[0]) ? "an" : "a";

    private static string Plural(string noun)
    {
        if (noun.Length == 0) return noun;
        if (noun.EndsWith("s", StringComparison.Ordinal) && (!noun.EndsWith("ss", StringComparison.Ordinal) || noun.EndsWith("grass", StringComparison.Ordinal))) return noun;   // wildflowers, chains, tall grass
        if (noun.EndsWith("s", StringComparison.Ordinal) || noun.EndsWith("x", StringComparison.Ordinal)
            || noun.EndsWith("ch", StringComparison.Ordinal) || noun.EndsWith("sh", StringComparison.Ordinal))
            return noun + "es";
        if (noun.EndsWith("y", StringComparison.Ordinal) && noun.Length > 1 && !"aeiou".Contains(noun[^2]))
            return noun[..^1] + "ies";
        return noun + "s";
    }
}
