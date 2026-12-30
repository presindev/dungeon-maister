using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>Thrown by a layout when an attempt cannot satisfy the spec; the generator retries with another sub-seed.</summary>
internal sealed class LayoutFailedException : Exception
{
    public LayoutFailedException(string message) : base(message) { }
}

/// <summary>A zone the layout must realise: a requested <see cref="ZoneSpec"/> or a filler the generator adds.</summary>
internal sealed class ZoneRequest
{
    public string Id = "";
    public string Name = "";
    public string Description = "";
    public ZonePurposeDef Purpose = null!;
    public ZoneSpec? Spec;
    public bool Filler;
    public int W, H;
    public List<string> Tags = new();
    public List<string> Occupants = new();
    public List<string> Props = new();
    public bool HasTag(string tag) => Tags.Contains(tag);
    public bool Far => Purpose.FarFromEntrance;
    public int Area => W * H;
}

internal sealed class ZonePlan
{
    public ZoneRequest Request = null!;
    public int Index;
    public List<GridPos> Cells = new();
    public Zone Zone = null!;
    /// <summary>True when the zone is an enclosed room (walls around it); false for open-air areas.</summary>
    public bool Enclosed;
}

internal readonly record struct Rect(int X, int Y, int W, int H)
{
    public int Right => X + W;   // exclusive
    public int Bottom => Y + H;  // exclusive
    public GridPos Center => new(X + W / 2, Y + H / 2);
    public bool Contains(GridPos p) => p.X >= X && p.Y >= Y && p.X < Right && p.Y < Bottom;
    public Rect Grow(int n) => new(X - n, Y - n, W + 2 * n, H + 2 * n);
    public bool Overlaps(Rect o) => X < o.Right && o.X < Right && Y < o.Bottom && o.Y < Bottom;
    public IEnumerable<GridPos> Cells()
    {
        for (int y = Y; y < Bottom; y++)
            for (int x = X; x < Right; x++)
                yield return new GridPos(x, y);
    }
}

/// <summary>
/// Shared working state of one generation attempt: the map being built, occupancy layers, reserved cells,
/// and the primitive operations every layout family uses (carving, zones, doors, safe object placement,
/// routing, connectivity repair).
/// </summary>
internal sealed class GenContext
{
    public const int LayerGround = 1, LayerWall = 2, LayerCover = 4;

    public readonly LocationSpec Spec;
    public readonly LocationKindDef Kind;
    public readonly WorldCatalog Catalog;
    public readonly Rng Rng;
    public readonly GenerationReport Report;
    public readonly string Family;
    public LocationMap Map = null!;
    public int W, H;
    public List<ZoneRequest> Requests = new();
    public readonly List<ZonePlan> Zones = new();
    /// <summary>Cells that must stay free of blocking props (door fronts, paths, spawns, exits).</summary>
    public bool[] Keep = Array.Empty<bool>();
    /// <summary>Cells occupied by a movement-blocking object (doors excluded: they can be opened).</summary>
    public bool[] Blocked = Array.Empty<bool>();
    public byte[] Layers = Array.Empty<byte>();
    public bool[] DoorCell = Array.Empty<bool>();
    /// <summary>Cells of built paths/corridors (for lights and clutter rules).</summary>
    public bool[] PathCell = Array.Empty<bool>();
    public ValueNoise Noise = null!;
    public ValueNoise Noise2 = null!;
    public string ArrivalSide = "s";
    public GridPos? Arrival;
    private int _nextObject = 1;
    private int _nextSpawn = 1;

    public GenContext(LocationSpec spec, LocationKindDef kind, WorldCatalog catalog, Rng rng, GenerationReport report, string? familyOverride = null)
    {
        Spec = spec;
        Kind = kind;
        Catalog = catalog;
        Rng = rng;
        Report = report;
        Family = familyOverride ?? kind.Family;
    }

    public void CreateMap(int width, int height, TileKind fill, Surface surface)
    {
        W = width;
        H = height;
        Map = new LocationMap(Spec.Id, width, height)
        {
            Name = Spec.Name,
            Kind = Kind.Key,
            Theme = Spec.Theme ?? Kind.Theme,
            Description = Spec.Description,
        };
        for (int i = 0; i < Map.Tiles.Length; i++)
        {
            Map.Tiles[i].Kind = fill;
            Map.Tiles[i].Surface = surface;
        }
        Keep = new bool[width * height];
        Blocked = new bool[width * height];
        Layers = new byte[width * height];
        DoorCell = new bool[width * height];
        PathCell = new bool[width * height];
        Noise = new ValueNoise(Rng);
        Noise2 = new ValueNoise(Rng);
    }

    public bool HasFeature(string key) => Spec.Features.Contains(key);
    public bool Outdoors => Kind.Outdoors;

    // ------------------------------------------------------------------ grid primitives

    public bool In(GridPos p) => p.X >= 0 && p.Y >= 0 && p.X < W && p.Y < H;
    public bool Interior(GridPos p, int margin = 1) => p.X >= margin && p.Y >= margin && p.X < W - margin && p.Y < H - margin;
    public int I(GridPos p) => p.Y * W + p.X;
    public GridPos P(int index) => new(index % W, index / W);
    public ref Tile T(GridPos p) => ref Map.Tiles[p.Y * W + p.X];
    public TileKind KindAt(GridPos p) => In(p) ? Map.Tiles[I(p)].Kind : TileKind.Void;
    public bool IsFloorLike(GridPos p) => In(p) && Map.Tiles[I(p)].Walkable;
    /// <summary>Solid for placement purposes: wall, void or outside the map.</summary>
    public bool IsSolid(GridPos p) => !In(p) || Map.Tiles[I(p)].Kind is TileKind.Wall or TileKind.Void;
    public bool Passable(GridPos p) => In(p) && Map.Tiles[I(p)].Walkable && !Blocked[I(p)];
    public int EdgeDistance(GridPos p) => Math.Min(Math.Min(p.X, p.Y), Math.Min(W - 1 - p.X, H - 1 - p.Y));

    public void SetFloor(GridPos p, Surface surface, TileFlags flags = TileFlags.None)
    {
        ref Tile t = ref T(p);
        t.Kind = TileKind.Floor;
        t.Surface = surface;
        t.Flags = flags;
    }

    public void SetWall(GridPos p, Surface surface)
    {
        ref Tile t = ref T(p);
        t.Kind = TileKind.Wall;
        t.Surface = surface;
        t.Flags = TileFlags.None;
        t.Zone = -1;
    }

    public void SetWater(GridPos p, bool deep)
    {
        // Water never rises under something that could not have been placed on it (see AllowedOnWater).
        if (In(p) && Layers[I(p)] != 0)
            foreach (var o in Map.Objects)
            {
                if (o.Tags.Contains("in_wall") || o.Tags.Contains("door")) continue;
                if (Catalog.FindObjectKind(o.Kind) is not { } od || AllowedOnWater(od)) continue;
                foreach (var c in o.Cells()) if (c == p) return;
            }
        ref Tile t = ref T(p);
        t.Kind = deep ? TileKind.DeepWater : TileKind.ShallowWater;
        t.Flags &= ~TileFlags.Hazard;
    }

    public void MarkKeep(GridPos p)
    {
        if (In(p)) Keep[I(p)] = true;
    }

    public void MarkKeepAround(GridPos p)
    {
        MarkKeep(p);
        foreach (var d in GridPos.Orthogonal) MarkKeep(p + d);
    }

    // ------------------------------------------------------------------ zones

    public ZonePlan AddZone(ZoneRequest request, IEnumerable<GridPos> cells, bool enclosed)
    {
        var plan = new ZonePlan { Request = request, Index = Zones.Count, Enclosed = enclosed };
        var zone = new Zone
        {
            Id = request.Id,
            Name = request.Name,
            Kind = request.Purpose.Key,
            Description = request.Description,
            Tags = new List<string>(request.Tags),
        };
        plan.Zone = zone;
        foreach (var c in cells)
        {
            if (!In(c)) continue;
            ref Tile t = ref T(c);
            if (!t.Walkable || t.Zone >= 0) continue;
            t.Zone = (short)plan.Index;
            plan.Cells.Add(c);
        }
        Zones.Add(plan);
        Map.Zones.Add(zone);
        UpdateBounds(plan);
        return plan;
    }

    public void UpdateBounds(ZonePlan plan)
    {
        if (plan.Cells.Count == 0) return;
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = int.MinValue, y1 = int.MinValue;
        foreach (var c in plan.Cells)
        {
            x0 = Math.Min(x0, c.X); y0 = Math.Min(y0, c.Y);
            x1 = Math.Max(x1, c.X); y1 = Math.Max(y1, c.Y);
        }
        plan.Zone.X = x0; plan.Zone.Y = y0; plan.Zone.W = x1 - x0 + 1; plan.Zone.H = y1 - y0 + 1;
    }

    /// <summary>Drops cells that stopped being walkable zone cells (after features carved water/chasms/walls) and refreshes bounds.</summary>
    public void RefreshZones()
    {
        foreach (var plan in Zones)
        {
            plan.Cells.RemoveAll(c => !T(c).Walkable || T(c).Zone != plan.Index);
            UpdateBounds(plan);
        }
    }

    public ZonePlan? ZoneOf(GridPos p) => In(p) && T(p).Zone >= 0 && T(p).Zone < Zones.Count ? Zones[T(p).Zone] : null;
    public ZonePlan? FindZone(string? id) => id == null ? null : Zones.Find(z => z.Request.Id == id);

    public static GridPos Centroid(IReadOnlyList<GridPos> cells)
    {
        if (cells.Count == 0) return default;
        long sx = 0, sy = 0;
        foreach (var c in cells) { sx += c.X; sy += c.Y; }
        var mean = new GridPos((int)Math.Round(sx / (double)cells.Count), (int)Math.Round(sy / (double)cells.Count));
        // Snap to a real cell of the set (concave shapes).
        GridPos best = cells[0];
        int bestD = int.MaxValue;
        foreach (var c in cells)
        {
            int d = (c.X - mean.X) * (c.X - mean.X) + (c.Y - mean.Y) * (c.Y - mean.Y);
            if (d < bestD) { bestD = d; best = c; }
        }
        return best;
    }

    // ------------------------------------------------------------------ objects

    public string NextObjectId() => $"obj_{_nextObject++}";
    public string NextSpawnId() => $"spawn_{_nextSpawn++}";

    public static int LayerOf(ObjectKindDef def)
    {
        if (def.Tags.Contains("wall_mounted") || def.Tags.Contains("in_wall")) return LayerWall;
        if (def.Tags.Contains("floor_cover") || def.Tags.Contains("overhead")) return LayerCover;
        return LayerGround;
    }

    public static IEnumerable<GridPos> Footprint(ObjectKindDef def, GridPos pos, int rot)
    {
        bool swap = (rot & 1) == 1;
        int w = swap ? def.H : def.W, h = swap ? def.W : def.H;
        for (int dy = 0; dy < h; dy++)
            for (int dx = 0; dx < w; dx++)
                yield return new GridPos(pos.X + dx, pos.Y + dy);
    }

    /// <summary>
    /// True if blocking <paramref name="p"/> cannot disconnect the walkable area: its passable orthogonal neighbours
    /// are all linked to each other through the passable cells of the surrounding 8-ring (conservative local test).
    /// </summary>
    public bool SafeToBlock(GridPos p)
    {
        Span<bool> ring = stackalloc bool[8];
        for (int i = 0; i < 8; i++) ring[i] = Passable(p + GridPos.Neighbours8[i]);
        // Orthogonal neighbours sit at even ring indices. Count maximal runs of passable ring cells that contain an orthogonal cell.
        int runs = 0;
        bool all = true;
        for (int i = 0; i < 8; i++) all &= ring[i];
        if (all) return true;
        int start = 0;
        while (ring[start]) start++; // a blocked ring cell exists
        bool inRun = false, runHasOrth = false;
        for (int k = 1; k <= 8; k++)
        {
            int i = (start + k) % 8;
            if (ring[i])
            {
                inRun = true;
                if ((i & 1) == 0) runHasOrth = true;
            }
            else
            {
                if (inRun && runHasOrth) runs++;
                inRun = false;
                runHasOrth = false;
            }
        }
        return runs <= 1;
    }

    /// <summary>Checks whether an object of this kind may go at pos/rot without stacking, leaving the map or cutting the map in two.</summary>
    /// <summary>Object kinds that may be placed on water cells.</summary>
    public static readonly HashSet<string> WaterKinds = new(StringComparer.Ordinal)
    {
        "boat", "lily_pads", "stepping_stones", "reeds", "dock_post", "fishing_net", "bridge", "rope_bridge", "raft", "cattails", "ship", "pier", "ferry", "ferry_cable", "waterfall",
    };

    /// <summary>
    /// Indoors nothing but water kinds goes on water. Outdoors natural things (logs, dead trees, rocks) may stand in
    /// the shallows, but made things (furniture, containers, lights, signs, wall fittings) may not.
    /// </summary>
    public bool AllowedOnWater(ObjectKindDef def)
    {
        if (WaterKinds.Contains(def.Key)) return true;
        if (!Kind.Outdoors) return false;
        foreach (var t in def.Tags)
            if (t is "furniture" or "container" or "light" or "fire" or "wall_mounted" or "text" or "cloth" or "floor_cover") return false;
        return true;
    }

    public bool CanPlace(ObjectKindDef def, GridPos pos, int rot, ZonePlan? zone = null, bool allowKeep = false)
    {
        int layer = LayerOf(def);
        bool inWall = def.Tags.Contains("in_wall");
        var cells = new List<GridPos>(4);
        foreach (var c in Footprint(def, pos, rot))
        {
            if (!In(c)) return false;
            int i = I(c);
            if ((Layers[i] & layer) != 0) return false;
            if (MapObject.IsOpenFire(def.Key) && SpawnAt(c)) return false;   // somebody is going to stand there
            if (inWall)
            {
                if (Map.Tiles[i].Kind != TileKind.Wall) return false;
                continue;
            }
            if (!Map.Tiles[i].Walkable) return false;
            if (DoorCell[i]) return false;
            // Furniture, statues, crates and wall fittings never stand in (or hang over) water; only things made for it do.
            if (Map.Tiles[i].Kind is TileKind.ShallowWater or TileKind.DeepWater && !AllowedOnWater(def)) return false;
            if (zone != null && Map.Tiles[i].Zone != zone.Index) return false;
            if (def.BlocksMove)
            {
                if (Blocked[i] || (Keep[i] && !allowKeep)) return false;
            }
            else if (layer == LayerGround && Blocked[i]) return false;
            cells.Add(c);
        }
        if (!def.BlocksMove || inWall) return true;
        // Block cell by cell so each step keeps the walkable area connected; roll back afterwards.
        int done = 0;
        bool ok = true;
        foreach (var c in cells)
        {
            if (!SafeToBlock(c)) { ok = false; break; }
            Blocked[I(c)] = true;
            done++;
        }
        for (int k = 0; k < done; k++) Blocked[I(cells[k])] = false;
        return ok;
    }

    /// <summary>True when any cell of the footprint is off the map or already holds something on the object's layer.</summary>
    public bool Occupied(ObjectKindDef def, GridPos pos, int rot)
    {
        int layer = LayerOf(def);
        foreach (var c in Footprint(def, pos, rot))
            if (!In(c) || (Layers[I(c)] & layer) != 0) return true;
        return false;
    }

    /// <summary>Places an object if <see cref="CanPlace"/> allows it. Returns null otherwise.</summary>
    public MapObject? TryPlace(string kind, GridPos pos, int rot = 0, ZonePlan? zone = null, bool allowKeep = false)
    {
        var def = Catalog.FindObjectKind(kind);
        if (def == null || !CanPlace(def, pos, rot, zone, allowKeep)) return null;
        return PlaceUnchecked(def, pos, rot, zone ?? ZoneOf(pos));
    }

    /// <summary>Adds an object without placement checks (layouts use it for doors, bridges, hazards on non-walkable cells).</summary>
    public MapObject PlaceUnchecked(ObjectKindDef def, GridPos pos, int rot, ZonePlan? zone = null, bool markBlocked = true)
    {
        var o = Catalog.CreateObject(def.Key, NextObjectId(), pos, rot)!;
        o.Description = def.Description.Replace("{zone}", zone?.Request.Name ?? Spec.Name).Replace("{location}", Spec.Name);
        int layer = LayerOf(def);
        foreach (var c in o.Cells())
        {
            if (!In(c)) continue;
            Layers[I(c)] |= (byte)layer;
            if (def.BlocksMove && markBlocked && Map.Tiles[I(c)].Walkable) Blocked[I(c)] = true;
        }
        Map.Objects.Add(o);
        return o;
    }

    /// <summary>
    /// Puts a door in a doorway cell (already floor). Doors do not count as blocked cells: closed doors open,
    /// locked/secret ones are reported. The cells in front of and behind the door are kept clear.
    /// </summary>
    public MapObject? AddDoor(GridPos cell, string kind, bool horizontalWall, bool locked = false, bool secret = false, int width = 1)
    {
        var def = Catalog.FindObjectKind(secret ? "secret_door" : kind) ?? Catalog.FindObjectKind("door")!;
        if (def.W != width) def = width == 2 ? (Catalog.FindObjectKind("double_door") ?? def) : (def.W == 1 ? def : Catalog.FindObjectKind("door")!);
        if (def.W != width) width = def.W;
        int rot = horizontalWall ? 0 : 1;
        foreach (var c in Footprint(def, cell, rot))
            if (!In(c) || DoorCell[I(c)]) return null;
        var o = PlaceUnchecked(def, cell, rot, null, markBlocked: false);
        o.SetFlag("open", false);
        if (locked)
        {
            o.SetFlag("locked", true);
            o.State["dc"] = "15";
        }
        if (secret)
        {
            o.SetFlag("hidden", true);
            o.State["dc"] = "15";
        }
        foreach (var c in o.Cells())
        {
            DoorCell[I(c)] = true;
            MarkKeepAround(c);
        }
        return o;
    }

    /// <summary>Removes blocking objects that cover a cell (used when repair digs through props).</summary>
    public void ClearBlockersAt(GridPos p)
    {
        if (!In(p)) return;
        for (int k = Map.Objects.Count - 1; k >= 0; k--)
        {
            var o = Map.Objects[k];
            if (!o.BlocksMove || o.Tags.Contains("door")) continue;
            bool hit = false;
            foreach (var c in o.Cells()) if (c == p) { hit = true; break; }
            if (!hit) continue;
            int layer = Catalog.FindObjectKind(o.Kind) is { } def ? LayerOf(def) : LayerGround;
            foreach (var c in o.Cells())
                if (In(c)) { Blocked[I(c)] = false; Layers[I(c)] &= (byte)~layer; }
            Map.Objects.RemoveAt(k);
        }
    }

    public SpawnPoint AddSpawn(GridPos pos, string tag, string? zoneId, string? reservedFor = null)
    {
        var s = new SpawnPoint { Id = NextSpawnId(), Pos = pos, Tag = tag, ZoneId = zoneId, ReservedFor = reservedFor };
        Map.Spawns.Add(s);
        MarkKeep(pos);
        return s;
    }

    public bool SpawnAt(GridPos p)
    {
        foreach (var s in Map.Spawns) if (s.Pos == p) return true;
        return false;
    }

    // ------------------------------------------------------------------ routing

    /// <summary>
    /// Cheapest 4-connected route from <paramref name="start"/> to any cell satisfying <paramref name="goal"/>.
    /// <paramref name="cost"/> returns the price of entering a cell (negative = impassable). A turn costs <paramref name="turnPenalty"/>.
    /// Deterministic: ties resolve by insertion order.
    /// </summary>
    public List<GridPos>? Route(GridPos start, Func<GridPos, bool> goal, Func<GridPos, double> cost, double turnPenalty = 0, GridPos? heuristicTarget = null)
    {
        if (!In(start)) return null;
        int states = W * H * 5;
        var best = new double[states];
        Array.Fill(best, double.MaxValue);
        var prev = new int[states];
        Array.Fill(prev, -1);
        var queue = new PriorityQueue<int, (double, int)>();
        int seq = 0;
        int s0 = I(start) * 5 + 4;
        best[s0] = 0;
        queue.Enqueue(s0, (Heur(start), seq++));
        double Heur(GridPos p) => heuristicTarget is { } t ? Math.Abs(p.X - t.X) + Math.Abs(p.Y - t.Y) : 0;
        while (queue.TryDequeue(out int state, out var pri))
        {
            int cell = state / 5, dir = state % 5;
            var p = P(cell);
            double g = best[state];
            if (pri.Item1 > g + Heur(p) + 1e-9) continue;
            if (goal(p) && state != s0 || (state == s0 && goal(p)))
            {
                var path = new List<GridPos>();
                for (int s = state; s >= 0; s = prev[s]) path.Add(P(s / 5));
                path.Reverse();
                return path;
            }
            for (int d = 0; d < 4; d++)
            {
                var n = p + GridPos.Orthogonal[d];
                if (!In(n)) continue;
                double c = cost(n);
                if (c < 0) continue;
                double ng = g + c + (dir != 4 && dir != d ? turnPenalty : 0);
                int ns = I(n) * 5 + d;
                if (ng + 1e-9 < best[ns])
                {
                    best[ns] = ng;
                    prev[ns] = state;
                    queue.Enqueue(ns, (ng + Heur(n), seq++));
                }
            }
        }
        return null;
    }

    // ------------------------------------------------------------------ connectivity

    /// <summary>Labels 4-connected components of passable cells (doors passable). Returns label per cell (-1 = not passable) and sizes.</summary>
    public int[] Components(out List<int> sizes)
    {
        var label = new int[W * H];
        Array.Fill(label, -1);
        sizes = new List<int>();
        var stack = new Stack<int>();
        for (int i = 0; i < label.Length; i++)
        {
            if (label[i] != -1 || !Passable(P(i))) continue;
            int id = sizes.Count, size = 0;
            label[i] = id;
            stack.Push(i);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                size++;
                var p = P(c);
                foreach (var d in GridPos.Orthogonal)
                {
                    var n = p + d;
                    if (!Passable(n)) continue;
                    int ni = I(n);
                    if (label[ni] != -1) continue;
                    label[ni] = id;
                    stack.Push(ni);
                }
            }
            sizes.Add(size);
        }
        return label;
    }

    /// <summary>
    /// Makes the whole walkable area one connected region: small unimportant pockets are filled, everything else is
    /// joined to the main region by digging the shortest tunnel through solid cells, chasms or blocking props.
    /// </summary>
    /// <param name="dig">Turns a non-passable cell into walkable ground in the family's style.</param>
    /// <param name="fill">Turns a walkable pocket cell into solid terrain.</param>
    /// <param name="pocketSize">Regions smaller than this without zones, exits or spawns are filled instead of connected.</param>
    public void ConnectComponents(Action<GridPos> dig, Action<GridPos> fill, int pocketSize = 8)
    {
        for (int guard = 0; guard < 400; guard++)
        {
            var label = Components(out var sizes);
            if (sizes.Count <= 1) return;
            int main = 0;
            if (Arrival is { } a && In(a) && label[I(a)] >= 0) main = label[I(a)];
            else for (int k = 1; k < sizes.Count; k++) if (sizes[k] > sizes[main]) main = k;

            // Importance: zone cells, exits, spawns.
            var important = new bool[sizes.Count];
            for (int i = 0; i < label.Length; i++)
                if (label[i] >= 0 && (Map.Tiles[i].Zone >= 0 || Keep[i] && PathCell[i])) important[label[i]] = true;
            foreach (var e in Map.Exits) foreach (var c in e.Cells) if (In(c) && label[I(c)] >= 0) important[label[I(c)]] = true;
            foreach (var s in Map.Spawns) if (In(s.Pos) && label[I(s.Pos)] >= 0) important[label[I(s.Pos)]] = true;

            bool filledAny = false;
            for (int i = 0; i < label.Length; i++)
            {
                int l = label[i];
                if (l < 0 || l == main || important[l] || sizes[l] >= pocketSize) continue;
                fill(P(i));
                filledAny = true;
            }
            if (filledAny) continue;

            // Pick the largest non-main component and dig from it to the main one.
            int other = -1;
            for (int k = 0; k < sizes.Count; k++)
                if (k != main && (other < 0 || sizes[k] > sizes[other])) other = k;
            if (other < 0) return;
            var dist = new int[label.Length];
            Array.Fill(dist, -1);
            var from = new int[label.Length];
            var queue = new Queue<int>();
            for (int i = 0; i < label.Length; i++)
                if (label[i] == other) { dist[i] = 0; from[i] = -1; queue.Enqueue(i); }
            int reached = -1;
            while (queue.Count > 0 && reached < 0)
            {
                int c = queue.Dequeue();
                var p = P(c);
                foreach (var d in GridPos.Orthogonal)
                {
                    var n = p + d;
                    if (!Interior(n)) continue;
                    int ni = I(n);
                    if (dist[ni] != -1) continue;
                    dist[ni] = dist[c] + 1;
                    from[ni] = c;
                    if (label[ni] >= 0 && label[ni] != other) { reached = ni; break; }
                    if (label[ni] == -1) queue.Enqueue(ni);
                }
            }
            if (reached < 0) throw new LayoutFailedException("Could not connect an isolated region.");
            for (int c = from[reached]; c >= 0 && label[c] != other; c = from[c])
            {
                var p = P(c);
                ClearBlockersAt(p);
                if (!Map.Tiles[c].Walkable) dig(p);
                Keep[c] = true;
            }
        }
        throw new LayoutFailedException("Connectivity repair did not converge.");
    }

    // ------------------------------------------------------------------ misc helpers

    /// <summary>Deterministic unit-circle point for an angle given in turns (0..1); avoids platform libm differences.</summary>
    public static (double X, double Y) Circle(double turns)
    {
        turns -= Math.Floor(turns);
        return (CosTurns(turns), CosTurns(turns - 0.25));
    }

    private static double CosTurns(double t)
    {
        t -= Math.Floor(t);
        if (t > 0.5) t = 1 - t;          // symmetry: cos(2πt), t in [0,0.5]
        bool neg = t > 0.25;
        if (neg) t = 0.5 - t;            // t in [0,0.25]
        double x = t * 2 * Math.PI;
        double x2 = x * x;
        double c = 1 - x2 / 2 + x2 * x2 / 24 - x2 * x2 * x2 / 720 + x2 * x2 * x2 * x2 / 40320;
        return neg ? -c : c;
    }

    public T Pick<T>(IReadOnlyList<T> items) => Rng.Pick(items);
}
