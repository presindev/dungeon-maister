using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Checks the invariants every generated map must satisfy. Used by the generator to accept or retry an
/// attempt, and by tests. Movement here is 4-connected, which is exactly what 8-way movement without
/// corner cutting can reach.
/// </summary>
public static class MapValidator
{
    /// <summary>Zone tags that mark a zone as intentionally gated behind a locked or hidden door.</summary>
    public static readonly IReadOnlyList<string> GatedTags = new[] { "locked", "secret", "hidden", "behind_locked_door" };

    public const int MinPartySpawns = 4;
    public const int MinFreeCellsNearParty = 8;

    /// <summary>Returns every violated invariant (empty = valid). Pass the effective spec to also check zone, occupant and exit guarantees.</summary>
    public static List<string> Validate(LocationMap map, LocationSpec? spec = null)
    {
        var issues = new List<string>();
        int W = map.Width, H = map.Height;
        if (W < 3 || H < 3) { issues.Add("map is smaller than 3x3"); return issues; }
        if (map.Tiles.Length != W * H) { issues.Add("tiles length does not match width*height"); return issues; }
        if (map.Explored.Length != W * H) issues.Add("explored length does not match width*height");

        var zoneCells = new int[map.Zones.Count];
        for (int i = 0; i < map.Tiles.Length; i++)
        {
            int z = map.Tiles[i].Zone;
            if (z < -1 || z >= map.Zones.Count) { issues.Add($"tile {i} has zone index {z} out of range"); continue; }
            if (z >= 0 && map.Tiles[i].Walkable) zoneCells[z]++;
        }

        // Occupancy from objects.
        var blocked = new bool[W * H];
        var door = new bool[W * H];
        var gatedDoor = new bool[W * H];
        foreach (var o in map.Objects)
        {
            bool isDoor = o.Tags.Contains("door");
            foreach (var c in o.Cells())
            {
                if (!map.InBounds(c)) { issues.Add($"object {o.Id} ({o.Kind}) lies outside the map"); break; }
                int i = map.Index(c);
                if (isDoor)
                {
                    door[i] = true;
                    if (o.Flag("locked") || o.Flag("hidden")) gatedDoor[i] = true;
                }
                else if (o.BlocksMove && !o.Flag("broken")) blocked[i] = true;
            }
        }
        bool Passable(int i) => map.Tiles[i].Walkable && !blocked[i];

        for (int i = 0; i < door.Length; i++)
            if (door[i] && blocked[i]) issues.Add($"a blocking object stands in the doorway at {Pos(i, W)}");

        // Spawns.
        var spawnCells = new HashSet<GridPos>();
        var party = new List<GridPos>();
        foreach (var s in map.Spawns)
        {
            if (!map.InBounds(s.Pos) || !Passable(map.Index(s.Pos))) issues.Add($"spawn {s.Id} ({s.Tag}) is not on a free walkable cell");
            else if (door[map.Index(s.Pos)]) issues.Add($"spawn {s.Id} stands in a doorway");
            if (!spawnCells.Add(s.Pos)) issues.Add($"two spawn points share {s.Pos}");
            if (s.Tag == "party") party.Add(s.Pos);
        }
        if (party.Count < MinPartySpawns) issues.Add($"only {party.Count} party spawn points (need {MinPartySpawns})");
        else
        {
            int free = 0;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (!Passable(y * W + x)) continue;
                    var p = new GridPos(x, y);
                    foreach (var s in party) if (s.DistanceTo(p) <= 2) { free++; break; }
                }
            if (free < MinFreeCellsNearParty) issues.Add($"only {free} free cells near the party spawn (need {MinFreeCellsNearParty})");
            for (int a = 0; a < party.Count; a++)
                for (int b = a + 1; b < party.Count; b++)
                    if (party[a].DistanceTo(party[b]) > 6) { issues.Add("party spawn points are not clustered"); a = party.Count; break; }
        }

        // Exits.
        if (map.Exits.Count == 0) issues.Add("map has no exits");
        var exitCells = new HashSet<GridPos>();
        foreach (var e in map.Exits)
        {
            if (e.Cells.Count == 0) { issues.Add($"exit {e.Id} has no cells"); continue; }
            foreach (var c in e.Cells)
            {
                exitCells.Add(c);
                if (!map.InBounds(c) || !Passable(map.Index(c))) issues.Add($"exit {e.Id} cell {c} is not walkable");
            }
        }

        // Reachability.
        GridPos? origin = party.Count > 0 ? party[0] : map.Exits.Count > 0 && map.Exits[0].Cells.Count > 0 ? map.Exits[0].Cells[0] : null;
        if (origin == null || !map.InBounds(origin.Value) || !Passable(map.Index(origin.Value)))
        {
            issues.Add("no valid origin for reachability");
            return issues;
        }
        bool[] open = Flood(map, origin.Value, Passable, gatedDoor, throughGates: false);
        bool[] all = Flood(map, origin.Value, Passable, gatedDoor, throughGates: true);
        int isolated = 0;
        GridPos firstIsolated = default;
        for (int i = 0; i < all.Length; i++)
            if (Passable(i) && !all[i]) { if (isolated++ == 0) firstIsolated = Pos(i, W); }
        if (isolated > 0) issues.Add($"{isolated} walkable cells are cut off (e.g. {firstIsolated}): an object or wall blocks a chokepoint");

        // Everything on the far side of an intentionally gated zone (its back door, a stair beyond it) counts as flagged too.
        var beyond = new bool[W * H];
        {
            var stack = new Stack<int>();
            for (int i = 0; i < map.Tiles.Length; i++)
            {
                int z = map.Tiles[i].Zone;
                if (z < 0 || z >= map.Zones.Count || !Passable(i) || open[i]) continue;
                if (!GatedTags.Any(map.Zones[z].Tags.Contains)) continue;
                beyond[i] = true;
                stack.Push(i);
            }
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                var p = Pos(c, W);
                foreach (var d in GridPos.Orthogonal)
                {
                    var n = p + d;
                    if (!map.InBounds(n)) continue;
                    int ni = map.Index(n);
                    if (beyond[ni] || open[ni] || !Passable(ni)) continue;
                    beyond[ni] = true;
                    if (!gatedDoor[ni]) stack.Push(ni);
                }
            }
        }
        bool Flagged(GridPos p)
        {
            if (map.InBounds(p) && beyond[map.Index(p)]) return true;
            var z = map.ZoneAt(p);
            if (z != null) foreach (string t in GatedTags) if (z.Tags.Contains(t)) return true;
            return false;
        }
        foreach (var e in map.Exits)
        {
            if (e.Cells.Count == 0) continue;
            if (!e.Cells.Exists(c => map.InBounds(c) && all[map.Index(c)])) issues.Add($"exit {e.Id} is unreachable");
            else if (!e.Cells.Exists(c => open[map.Index(c)]) && !e.Locked && !e.Hidden && !e.Cells.Exists(Flagged))
                issues.Add($"exit {e.Id} is only reachable through a locked or hidden door and is not flagged");
        }
        foreach (var s in map.Spawns)
        {
            if (!map.InBounds(s.Pos)) continue;
            int i = map.Index(s.Pos);
            if (!all[i]) issues.Add($"spawn {s.Id} is unreachable");
            else if (!open[i] && !Flagged(s.Pos)) issues.Add($"spawn {s.Id} is behind a locked or hidden door in an unflagged zone");
        }
        var zoneOpen = new bool[map.Zones.Count];
        var zoneAll = new bool[map.Zones.Count];
        for (int i = 0; i < map.Tiles.Length; i++)
        {
            int z = map.Tiles[i].Zone;
            if (z < 0 || z >= map.Zones.Count) continue;
            if (open[i]) zoneOpen[z] = true;
            if (all[i]) zoneAll[z] = true;
        }
        for (int z = 0; z < map.Zones.Count; z++)
        {
            var zone = map.Zones[z];
            if (zoneCells[z] == 0) { issues.Add($"zone {zone.Id} has no walkable cells"); continue; }
            if (!zoneAll[z]) issues.Add($"zone {zone.Id} is unreachable");
            else if (!zoneOpen[z] && !GatedTags.Any(zone.Tags.Contains)) issues.Add($"zone {zone.Id} is only reachable through a locked or hidden door and is not flagged");
        }

        // Blocking objects must not sit on exits or spawns.
        foreach (var o in map.Objects)
        {
            if (!o.BlocksMove || o.Tags.Contains("door")) continue;
            foreach (var c in o.Cells())
            {
                if (exitCells.Contains(c)) issues.Add($"object {o.Id} ({o.Kind}) blocks exit cell {c}");
                if (spawnCells.Contains(c)) issues.Add($"object {o.Id} ({o.Kind}) stands on a spawn point at {c}");
            }
        }

        if (spec != null)
        {
            foreach (var z in spec.Zones)
            {
                int idx = map.Zones.FindIndex(m => m.Id == z.Id);
                if (idx < 0) { issues.Add($"requested zone '{z.Id}' is missing"); continue; }
                foreach (string occupant in z.Occupants)
                {
                    var s = map.Spawns.Find(sp => sp.ReservedFor == occupant && sp.ZoneId == z.Id) ?? map.Spawns.Find(sp => sp.ReservedFor == occupant);
                    if (s == null) issues.Add($"no spawn point reserved for '{occupant}'");
                    else if (s.ZoneId != z.Id) issues.Add($"spawn for '{occupant}' is not in zone '{z.Id}'");
                }
            }
            foreach (var e in spec.Exits)
                if (!map.Exits.Exists(m => m.Id == e.Id)) issues.Add($"requested exit '{e.Id}' is missing");
        }
        return issues;
    }

    private static GridPos Pos(int i, int w) => new(i % w, i / w);

    private static bool[] Flood(LocationMap map, GridPos start, Func<int, bool> passable, bool[] gatedDoor, bool throughGates)
    {
        var seen = new bool[map.Tiles.Length];
        var stack = new Stack<int>();
        int s = map.Index(start);
        seen[s] = true;
        stack.Push(s);
        while (stack.Count > 0)
        {
            int c = stack.Pop();
            // A gated door cell can be reached (you can stand at it) but not passed.
            if (!throughGates && gatedDoor[c] && c != s) continue;
            var p = new GridPos(c % map.Width, c / map.Width);
            foreach (var d in GridPos.Orthogonal)
            {
                var n = p + d;
                if (!map.InBounds(n)) continue;
                int ni = map.Index(n);
                if (seen[ni] || !passable(ni)) continue;
                seen[ni] = true;
                stack.Push(ni);
            }
        }
        return seen;
    }

    /// <summary>
    /// Structural fingerprint of a layout (coarse walkability grid, zone positions, exit and door positions).
    /// Two maps with the same fingerprint have essentially the same floor plan.
    /// </summary>
    public static string Fingerprint(LocationMap map)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append(map.Width).Append('x').Append(map.Height).Append('|');
        const int block = 3;
        for (int by = 0; by < map.Height; by += block)
        {
            for (int bx = 0; bx < map.Width; bx += block)
            {
                int walk = 0, total = 0;
                for (int y = by; y < Math.Min(map.Height, by + block); y++)
                    for (int x = bx; x < Math.Min(map.Width, bx + block); x++)
                    {
                        total++;
                        if (map.Tiles[y * map.Width + x].Walkable) walk++;
                    }
                sb.Append(walk * 3 / Math.Max(1, total));
            }
        }
        sb.Append('|');
        foreach (var z in map.Zones) sb.Append(z.Id).Append('@').Append(z.X / 2).Append(',').Append(z.Y / 2).Append(';');
        sb.Append('|');
        foreach (var e in map.Exits) if (e.Cells.Count > 0) sb.Append(e.Cells[0].X / 2).Append(',').Append(e.Cells[0].Y / 2).Append(';');
        sb.Append('|');
        foreach (var o in map.Objects) if (o.Tags.Contains("door")) sb.Append(o.Pos.X).Append(',').Append(o.Pos.Y).Append(';');
        return StableHash.Hash64(sb.ToString()).ToString("x16");
    }
}
