using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>Building blocks shared by the outdoor families: zone sites, meandering paths, water, thickets, trees, palisades.</summary>
internal static class OutdoorTools
{
    /// <summary>Is this cell plain open ground that vegetation or water may claim?</summary>
    public static bool Open(GenContext ctx, GridPos p)
    {
        if (!ctx.In(p)) return false;
        int i = ctx.I(p);
        ref Tile t = ref ctx.Map.Tiles[i];
        return t.Kind == TileKind.Floor && t.Zone < 0 && !ctx.Keep[i] && !ctx.PathCell[i] && !ctx.Blocked[i]
               && (ctx.Layers[i] & GenContext.LayerGround) == 0 && (t.Flags & TileFlags.Roofed) == 0;
    }

    /// <summary>Picks the top-left corner for a w×h area by best-of-N sampling; returns null when nothing fits.</summary>
    public static Rect? PickSite(GenContext ctx, int w, int h, List<Rect> taken, int gap, int margin, Func<Rect, double> score, Func<Rect, bool>? valid = null, int tries = 60)
    {
        var rng = ctx.Rng;
        Rect? best = null;
        double bestScore = double.MinValue;
        int x1 = ctx.W - margin - w, y1 = ctx.H - margin - h;
        if (x1 < margin || y1 < margin) return null;
        for (int t = 0; t < tries; t++)
        {
            var r = new Rect(rng.Range(margin, x1), rng.Range(margin, y1), w, h);
            bool ok = true;
            foreach (var o in taken) if (o.Grow(gap).Overlaps(r)) { ok = false; break; }
            if (!ok || (valid != null && !valid(r))) continue;
            double s = score(r) + rng.NextDouble() * 0.01;
            if (s > bestScore) { bestScore = s; best = r; }
        }
        return best;
    }

    /// <summary>Cells of an organic (noisy ellipse) or squared-off area inside a rectangle.</summary>
    public static List<GridPos> AreaCells(GenContext ctx, Rect r, bool blob)
    {
        var cells = new List<GridPos>();
        double cx = r.X + r.W / 2.0, cy = r.Y + r.H / 2.0, rx = r.W / 2.0, ry = r.H / 2.0;
        foreach (var p in r.Cells())
        {
            if (!ctx.Interior(p)) continue;
            if (blob)
            {
                double nx = (p.X + 0.5 - cx) / rx, ny = (p.Y + 0.5 - cy) / ry;
                double limit = 0.82 + 0.36 * ctx.Noise.At(p.X, p.Y, 3, 1);
                if (nx * nx + ny * ny > limit * limit) continue;
            }
            else
            {
                int dx = Math.Min(p.X - r.X, r.Right - 1 - p.X), dy = Math.Min(p.Y - r.Y, r.Bottom - 1 - p.Y);
                if (dx + dy < 1 && r.W > 4 && r.H > 4) continue;
            }
            cells.Add(p);
        }
        return cells;
    }

    private static bool BuiltWall(in Tile t) =>
        t.Kind == TileKind.Wall && t.Surface is Surface.WoodPlanks or Surface.Stone or Surface.Cobble or Surface.Flagstone;

    /// <summary>
    /// Routes and stamps a meandering path. Cells outside zones become path ground; inside zones the ground is left
    /// to the zone. Returns the route or null.
    /// </summary>
    public static List<GridPos>? Path(GenContext ctx, GridPos from, Func<GridPos, bool> goal, GridPos? toward, Surface surface, int width, int fromZone = -1, int toZone = -1, double wander = 3)
    {
        double Cost(GridPos p)
        {
            if (!ctx.Interior(p)) return -1;
            int i = ctx.I(p);
            ref Tile t = ref ctx.Map.Tiles[i];
            if (ctx.Blocked[i] || (t.Flags & TileFlags.Roofed) != 0 || BuiltWall(t) || t.Kind == TileKind.Void) return -1;
            double c = ctx.PathCell[i] ? 0.5 : 1 + wander * ctx.Noise2.At(p.X, p.Y, 4, 1);
            if (t.Zone >= 0 && t.Zone != fromZone && t.Zone != toZone) c += 18;
            if (t.Kind is TileKind.ShallowWater or TileKind.DeepWater) c += 5;
            if (t.Kind == TileKind.Wall) c += 2;
            return c;
        }
        var route = ctx.Route(from, goal, Cost, 0.4, toward);
        if (route == null) return null;
        foreach (var p0 in route)
        {
            for (int b = 0; b < width * width; b++)
            {
                var p = new GridPos(p0.X + b % width, p0.Y + b / width);
                if (!ctx.Interior(p) && p != p0) continue;
                int i = ctx.I(p);
                ref Tile t = ref ctx.Map.Tiles[i];
                if ((t.Flags & TileFlags.Roofed) != 0 || ctx.Blocked[i] || BuiltWall(t) || t.Kind == TileKind.Void) continue;
                if (t.Zone >= 0)
                {
                    if (p == p0 && t.Zone != fromZone && t.Zone != toZone) ctx.Keep[i] = true; // a way through someone else's area stays clear
                    continue;
                }
                if (t.Kind is TileKind.ShallowWater or TileKind.DeepWater)
                {
                    ctx.PathCell[i] = true; // becomes a crossing later
                    ctx.Keep[i] = true;
                    continue;
                }
                t.Kind = TileKind.Floor;
                t.Surface = surface;
                ctx.PathCell[i] = true;
                ctx.Keep[i] = true;
            }
        }
        return route;
    }

    /// <summary>River (deep channel with shallow banks) or stream (shallow) from one side of the map to the opposite one.</summary>
    public static void Watercourse(GenContext ctx, bool river)
    {
        var rng = ctx.Rng;
        int W = ctx.W, H = ctx.H;
        // Flow across the arrival axis so the party's route has to deal with it.
        bool horizontal = ctx.ArrivalSide is "n" or "s" ? rng.Chance(0.8) : rng.Chance(0.2);
        GridPos start = horizontal ? new GridPos(0, rng.Range(H / 4, 3 * H / 4)) : new GridPos(rng.Range(W / 4, 3 * W / 4), 0);
        GridPos end = horizontal ? new GridPos(W - 1, rng.Range(H / 4, 3 * H / 4)) : new GridPos(rng.Range(W / 4, 3 * W / 4), H - 1);
        var path = ctx.Route(start, p => p == end, p =>
        {
            int i = ctx.I(p);
            ref Tile t = ref ctx.Map.Tiles[i];
            if ((t.Flags & TileFlags.Roofed) != 0 || BuiltWall(t)) return -1;
            double c = 1 + 5 * ctx.Noise.At(p.X + 57, p.Y + 13, 6, 1);
            if (t.Zone >= 0) c += 40;
            if (ctx.EdgeDistance(p) == 0 && p != end && p != start) c += 30;
            return c;
        }, 0, end);
        if (path == null) return;
        foreach (var p0 in path)
        {
            Wet(ctx, p0, river);
            if (river || rng.Chance(0.25))
                foreach (var d in GridPos.Orthogonal) Wet(ctx, p0 + d, false);
        }
    }

    static readonly System.Text.RegularExpressions.Regex GorgeWords = new(@"\b(gorge|ravine|chasm|abyss|canyon|crevasse|barranco|garganta|desfiladero|ca[ñn][óo]n|abismo|sima)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly System.Text.RegularExpressions.Regex BridgeWords = new(@"bridge|puente", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The bridge here spans a drop and not a stream: asked for as a feature, or said in the place's own words.</summary>
    public static bool HasGorge(GenContext ctx) => ctx.HasFeature("chasm")
        || ctx.HasFeature("bridge") && !ctx.HasFeature("ford") && !ctx.HasFeature("river") && !ctx.HasFeature("stream")
            && (GorgeWords.IsMatch(ctx.Spec.Name + " " + ctx.Spec.Description) || ctx.Spec.Zones.Exists(z => GorgeWords.IsMatch(z.Name + " " + z.Description)));

    /// <summary>
    /// A deep cut from side to side of the map, across the way in, with one bridge: beside the zone that is called
    /// a bridge when there is one, else where the main path crosses.
    /// </summary>
    public static void Gorge(GenContext ctx)
    {
        var rng = ctx.Rng;
        int W = ctx.W, H = ctx.H;
        bool horizontal = ctx.ArrivalSide is "n" or "s";
        int length = horizontal ? W : H, across = horizontal ? H : W;
        int Along(GridPos p) => horizontal ? p.X : p.Y;
        int Over(GridPos p) => horizontal ? p.Y : p.X;
        GridPos At(int along, int over) => horizontal ? new GridPos(along, over) : new GridPos(over, along);
        bool lowArrival = ctx.ArrivalSide is "n" or "w";

        // where it runs: just past the bridge head as seen from the way in, else two thirds of the way over
        var head = ctx.Zones.Find(z => z.Cells.Count > 0 && BridgeWords.IsMatch(z.Zone.Id + " " + z.Zone.Name));
        int row = lowArrival ? across * 2 / 3 : across / 3, cross = length / 2;
        if (head != null)
        {
            var overs = head.Cells.Select(Over).ToList();
            row = lowArrival ? overs.Max() + 4 : overs.Min() - 4;
            if (row < 6 || row > across - 7) row = lowArrival ? overs.Min() - 4 : overs.Max() + 4;   // no room behind it: cut in front
            cross = (int)head.Cells.Average(Along);
        }
        row = Math.Clamp(row, 5, across - 6);

        GridPos start = At(0, Math.Clamp(row + rng.Range(-3, 3), 4, across - 5)), mid = At(cross, row), end = At(length - 1, Math.Clamp(row + rng.Range(-3, 3), 4, across - 5));
        double Cost(GridPos p)
        {
            int i = ctx.I(p);
            ref Tile t = ref ctx.Map.Tiles[i];
            if ((t.Flags & TileFlags.Roofed) != 0 || BuiltWall(t)) return -1;
            double c = 1 + 3 * ctx.Noise.At(p.X + 57, p.Y + 13, 6, 1);
            if (ctx.PathCell[i]) c += 5;
            for (int dy = -2; dy <= 2; dy += 2)
                for (int dx = -2; dx <= 2; dx += 2)
                    if (ctx.In(new GridPos(p.X + dx, p.Y + dy)) && ctx.T(new GridPos(p.X + dx, p.Y + dy)).Zone >= 0) c += 12;   // room for its whole width
            int e = Math.Min(Over(p), across - 1 - Over(p));
            if (e < 4) c += 20;
            return c;
        }
        var first = ctx.Route(start, p => p == mid, Cost, 0, mid);
        var second = ctx.Route(mid, p => p == end, Cost, 0, end);
        if (first == null || second == null) { ctx.Report.Warn("No room for the gorge."); return; }

        if (head != null)
        {
            // the road onto the bridge: from the bridge head straight over to the other side
            int far = Over(mid) > head.Cells.Average(Over) ? 1 : -1;
            for (int k = -5; k <= 5; k++)
                for (int w = 0; w < 2; w++)
                {
                    var p = At(cross + w, row + far * k);
                    if (!ctx.Interior(p)) continue;
                    int i = ctx.I(p);
                    ref Tile t = ref ctx.Map.Tiles[i];
                    if (t.Zone >= 0 || ctx.Blocked[i] || BuiltWall(t) || t.Kind == TileKind.Void) continue;
                    t.Kind = TileKind.Floor; t.Surface = Surface.Gravel;
                    ctx.PathCell[i] = ctx.Keep[i] = true;
                }
        }
        foreach (var c in first.Concat(second))
        {
            double r = 1.7 + 0.9 * ctx.Noise2.At(c.X + 31, c.Y + 77, 5, 1);
            for (int dy = -3; dy <= 3; dy++)
                for (int dx = -3; dx <= 3; dx++)
                {
                    var p = new GridPos(c.X + dx, c.Y + dy);
                    if (dx * dx + dy * dy > r * r || !ctx.In(p)) continue;
                    int i = ctx.I(p);
                    ref Tile t = ref ctx.Map.Tiles[i];
                    if (t.Zone >= 0 || (t.Flags & TileFlags.Roofed) != 0 || ctx.Blocked[i] || t.Kind == TileKind.Void || BuiltWall(t)) continue;
                    if (ctx.Map.Exits.Exists(e => e.Cells.Contains(p))) continue;
                    t.Kind = TileKind.Chasm; t.Surface = Surface.Rock; t.Flags = TileFlags.None;
                }
        }
        OneCrossing(ctx, mid);
    }

    /// <summary>Paths over the gorge other than the one nearest to <paramref name="bridge"/> stop at its edge.</summary>
    static void OneCrossing(GenContext ctx, GridPos bridge)
    {
        int best = -1, bestD = int.MaxValue;
        for (int i = 0; i < ctx.PathCell.Length; i++)
            if (ctx.PathCell[i] && ctx.Map.Tiles[i].Kind == TileKind.Chasm && ctx.P(i).ManhattanTo(bridge) is var d && d < bestD) { bestD = d; best = i; }
        if (best < 0) return;
        var keep = new HashSet<int> { best };
        var stack = new Stack<int>(keep);
        while (stack.Count > 0)
        {
            var p = ctx.P(stack.Pop());
            foreach (var d in GridPos.Orthogonal)
            {
                var n = p + d;
                if (ctx.In(n) && ctx.PathCell[ctx.I(n)] && ctx.KindAt(n) == TileKind.Chasm && keep.Add(ctx.I(n))) stack.Push(ctx.I(n));
            }
        }
        // a bridge is a straight thing: fill its corners when the path took a small bend over the drop
        var at = keep.Select(ctx.P).ToList();
        int x0 = at.Min(p => p.X), x1 = at.Max(p => p.X), y0 = at.Min(p => p.Y), y1 = at.Max(p => p.Y);
        if (Math.Min(x1 - x0, y1 - y0) <= 2)
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (ctx.KindAt(new GridPos(x, y)) == TileKind.Chasm) { int i = ctx.I(new GridPos(x, y)); keep.Add(i); ctx.PathCell[i] = ctx.Keep[i] = true; }
        for (int i = 0; i < ctx.PathCell.Length; i++)
            if (ctx.PathCell[i] && ctx.Map.Tiles[i].Kind == TileKind.Chasm && !keep.Contains(i)) ctx.PathCell[i] = ctx.Keep[i] = false;
    }

    public static void Wet(GenContext ctx, GridPos p, bool deep)
    {
        if (!ctx.In(p)) return;
        int i = ctx.I(p);
        ref Tile t = ref ctx.Map.Tiles[i];
        if (t.Zone >= 0 || (t.Flags & TileFlags.Roofed) != 0 || ctx.Blocked[i] || t.Kind == TileKind.Void || BuiltWall(t)) return;
        if (t.Kind == TileKind.DeepWater && !deep) return;
        t.Kind = deep ? TileKind.DeepWater : TileKind.ShallowWater;
        t.Surface = Surface.Mud;
        t.Flags = TileFlags.None;
    }

    /// <summary>A pond away from zones and paths: shallow rim, deep heart.</summary>
    public static bool Pond(GenContext ctx, int radius)
    {
        var rng = ctx.Rng;
        if (ctx.W < 2 * radius + 9 || ctx.H < 2 * radius + 9) return false;
        for (int tries = 0; tries < 40; tries++)
        {
            var c = new GridPos(rng.Range(radius + 3, ctx.W - radius - 4), rng.Range(radius + 3, ctx.H - radius - 4));
            bool ok = true;
            for (int dy = -radius - 1; dy <= radius + 1 && ok; dy++)
                for (int dx = -radius - 1; dx <= radius + 1 && ok; dx++)
                {
                    var p = new GridPos(c.X + dx, c.Y + dy);
                    int i = ctx.I(p);
                    if (ctx.Map.Tiles[i].Zone >= 0 || ctx.PathCell[i] || ctx.Keep[i] || (ctx.Map.Tiles[i].Flags & TileFlags.Roofed) != 0 || ctx.Map.Tiles[i].Kind == TileKind.Wall) ok = false;
                }
            if (!ok) continue;
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    var p = new GridPos(c.X + dx, c.Y + dy);
                    double d = Math.Sqrt(dx * dx + dy * dy) + (ctx.Noise.At(p.X, p.Y, 2.5, 1) - 0.5) * 1.6;
                    if (d > radius) continue;
                    Wet(ctx, p, d < radius - 1.4);
                }
            return true;
        }
        return false;
    }

    /// <summary>Turns path cells that ended up in water into bridges or fords.</summary>
    public static void Crossings(GenContext ctx, bool bridges)
    {
        var bridge = ctx.Catalog.FindObjectKind("bridge");
        var stones = ctx.Catalog.FindObjectKind("stepping_stones");
        var done = new bool[ctx.W * ctx.H];
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            if (!ctx.PathCell[i] || done[i]) continue;
            if (ctx.Map.Tiles[i].Kind is not (TileKind.ShallowWater or TileKind.DeepWater or TileKind.Chasm)) continue;
            var group = new List<int>();
            var stack = new Stack<int>();
            stack.Push(i);
            done[i] = true;
            bool anyDeep = false;
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                group.Add(c);
                anyDeep |= ctx.Map.Tiles[c].Kind is TileKind.DeepWater or TileKind.Chasm;
                foreach (var d in GridPos.Orthogonal)
                {
                    var n = ctx.P(c) + d;
                    if (!ctx.In(n)) continue;
                    int ni = ctx.I(n);
                    if (done[ni] || !ctx.PathCell[ni] || ctx.Map.Tiles[ni].Kind is not (TileKind.ShallowWater or TileKind.DeepWater or TileKind.Chasm)) continue;
                    done[ni] = true;
                    stack.Push(ni);
                }
            }
            group.Sort();
            bool asBridge = bridges || anyDeep;
            foreach (int c in group)
            {
                if (asBridge)
                {
                    ctx.Map.Tiles[c].Kind = TileKind.Floor;
                    ctx.Map.Tiles[c].Surface = Surface.Bridge;
                }
                else ctx.Map.Tiles[c].Kind = TileKind.ShallowWater;
            }
            var def = asBridge ? bridge : stones;
            // the object sits mid-span: "I walk onto the bridge" ends there, over the drop
            double mx = group.Average(c => ctx.P(c).X), my = group.Average(c => ctx.P(c).Y);
            int middle = group.OrderBy(c => Math.Pow(ctx.P(c).X - mx, 2) + Math.Pow(ctx.P(c).Y - my, 2)).ThenBy(c => c).First();
            if (def != null && (ctx.Layers[middle] & GenContext.LayerGround) == 0) ctx.PlaceUnchecked(def, ctx.P(middle), 0);
        }
    }

    /// <summary>Impassable thickets around the map edge; exits and paths remain as gaps.</summary>
    public static void BorderThicket(GenContext ctx, double baseDepth, double extra)
    {
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            int edge = ctx.EdgeDistance(p);
            if (edge > baseDepth + extra) continue;
            ref Tile t = ref ctx.Map.Tiles[i];
            if (t.Kind != TileKind.Floor || t.Zone >= 0 || ctx.PathCell[i] || ctx.Blocked[i]) continue;
            if (ctx.Keep[i] && edge > 0) continue;
            // The thicket opens into a bay at every way in, so whoever arrives sees the place and not a hedge.
            bool bay = false;
            if (edge > 0)
                foreach (var e in ctx.Map.Exits)
                {
                    foreach (var c in e.Cells) if (c.DistanceTo(p) <= 3 && Math.Abs(c.X - p.X) + Math.Abs(c.Y - p.Y) <= 5) { bay = true; break; }
                    if (bay) break;
                }
            if (bay) continue;
            if (edge == 0 || edge < baseDepth + extra * ctx.Noise.At(p.X, p.Y, 5))
            {
                t.Kind = TileKind.Wall;
                t.Surface = ctx.Noise2.At(p.X, p.Y, 6) > 0.7 ? Surface.Rock : Surface.Leaves;
                t.Flags = TileFlags.None;
            }
        }
    }

    /// <summary>
    /// Trees by noise density: dense cores become impassable thicket clumps (when <paramref name="thickets"/>),
    /// their fringes individual trees. Never disconnects the map.
    /// </summary>
    public static void ScatterTrees(GenContext ctx, double low, double high, bool thickets)
    {
        var rng = ctx.Rng;
        var species = ctx.Kind.Trees.Where(k => ctx.Catalog.FindObjectKind(k) != null).ToList();
        if (species.Count == 0) return;
        // Trees and thickets keep clear of the places people use: two cells from any zone or spawn, one from a
        // path, five from the arrival point. A crown over the camp hides the camp.
        var clear = new bool[ctx.W * ctx.H];
        void Clear(GridPos c, int r)
        {
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var q = new GridPos(c.X + dx, c.Y + dy);
                    if (ctx.In(q)) clear[ctx.I(q)] = true;
                }
        }
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            if (ctx.Map.Tiles[i].Kind != TileKind.Floor) continue;
            if (ctx.Map.Tiles[i].Zone >= 0) Clear(ctx.P(i), 2);
            else if (ctx.PathCell[i]) Clear(ctx.P(i), 1);
        }
        foreach (var sp in ctx.Map.Spawns) Clear(sp.Pos, 2);
        if (ctx.Arrival is { } arrive) Clear(arrive, 5);
        for (int y = 1; y < ctx.H - 1; y++)
            for (int x = 1; x < ctx.W - 1; x++)
            {
                var p = new GridPos(x, y);
                if (!Open(ctx, p) || clear[ctx.I(p)]) continue;
                ref Tile t = ref ctx.T(p);
                if (t.Surface is not (Surface.Grass or Surface.TallGrass or Surface.Leaves or Surface.Mud or Surface.Moss)) continue;
                double d = ctx.Noise.At(x + 200, y + 90, 7);
                if (thickets && d > high && ctx.EdgeDistance(p) >= 2)
                {
                    if (ctx.SafeToBlock(p))
                    {
                        t.Kind = TileKind.Wall;
                        t.Surface = Surface.Leaves;
                        t.Flags = TileFlags.None;
                    }
                    continue;
                }
                double chance = d > low ? 0.22 + 0.5 * Math.Min(1, (d - low) / Math.Max(0.01, high - low)) : 0.015;
                if (!rng.Chance(chance)) continue;
                int idx = (int)(ctx.Noise2.At(x + 300, y, 14, 1) * species.Count);
                string kind = rng.Chance(0.3) ? rng.Pick(species) : species[Math.Clamp(idx, 0, species.Count - 1)];
                if (ctx.TryPlace(kind, p) != null && d > low && t.Surface == Surface.Grass) t.Surface = Surface.Leaves;
            }
    }

    /// <summary>Reeds along banks and lily pads on still water.</summary>
    public static void DressWater(GenContext ctx)
    {
        var rng = ctx.Rng;
        var reeds = ctx.Catalog.FindObjectKind("reeds");
        var lilies = ctx.Catalog.FindObjectKind("lily_pads");
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            ref Tile t = ref ctx.Map.Tiles[i];
            if (t.Kind != TileKind.ShallowWater || ctx.PathCell[i]) continue;
            var p = ctx.P(i);
            bool bank = false;
            foreach (var d in GridPos.Orthogonal) if (ctx.KindAt(p + d) == TileKind.Floor) bank = true;
            if (bank && reeds != null && rng.Chance(0.16) && ctx.CanPlace(reeds, p, 0)) ctx.PlaceUnchecked(reeds, p, 0);
            else if (!bank && lilies != null && rng.Chance(0.1) && ctx.CanPlace(lilies, p, 0)) ctx.PlaceUnchecked(lilies, p, 0);
        }
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            ref Tile t = ref ctx.Map.Tiles[i];
            if (t.Kind != TileKind.Floor || t.Zone >= 0 || ctx.PathCell[i] || t.Surface is not (Surface.Grass or Surface.TallGrass)) continue;
            var p = ctx.P(i);
            foreach (var d in GridPos.Orthogonal)
                if (ctx.KindAt(p + d) is TileKind.ShallowWater or TileKind.DeepWater) { t.Surface = ctx.Kind.Key == "swamp" ? Surface.Mud : Surface.Sand; break; }
        }
    }

    /// <summary>A ring of sharpened logs around an area, with gates where paths pass through.</summary>
    public static void Palisade(GenContext ctx, Rect around)
    {
        var stake = ctx.Catalog.FindObjectKind("palisade_stake");
        if (stake == null) return;
        var r = around.Grow(1);
        int gates = 0;
        foreach (var p in r.Cells())
        {
            bool perimeter = p.X == r.X || p.Y == r.Y || p.X == r.Right - 1 || p.Y == r.Bottom - 1;
            if (!perimeter || !ctx.Interior(p)) continue;
            int i = ctx.I(p);
            ref Tile t = ref ctx.Map.Tiles[i];
            if (!t.Walkable || (t.Flags & TileFlags.Roofed) != 0) continue;
            if (ctx.PathCell[i])
            {
                bool horizontalWall = p.Y == r.Y || p.Y == r.Bottom - 1;
                if (gates < 6 && t.Kind == TileKind.Floor && (ctx.Layers[i] & GenContext.LayerGround) == 0 && ctx.AddDoor(p, "gate", horizontalWall) is { } gate) { gate.SetFlag("open", true); gates++; }
                continue;
            }
            if (t.Kind != TileKind.Floor || ctx.Blocked[i] || (ctx.Layers[i] & GenContext.LayerGround) != 0 || ctx.DoorCell[i]) continue;
            if (ctx.SpawnAt(p)) continue;
            ctx.PlaceUnchecked(stake, p, 0);
        }
    }

    /// <summary>Applies an outdoor exit on a map side: opens the border and returns the cell just inside.</summary>
    public static GridPos OpenEdgeExit(GenContext ctx, ExitSpec ex, List<GridPos> taken, Surface surface, int width, int? preferAlong = null)
    {
        var rng = ctx.Rng;
        bool horizontal = ex.Side is "n" or "s";
        int len = horizontal ? ctx.W : ctx.H;
        int k = len / 2;
        for (int tries = 0; tries < 40; tries++)
        {
            k = preferAlong is { } pa && tries < 6 ? Math.Clamp(pa + rng.Range(-2 - tries, 2 + tries), 4, len - 5) : rng.Range(Math.Min(4, len / 4), Math.Max(len - 5, 3 * len / 4));
            if (tries < 20) k = Math.Clamp(k, len / 4, 3 * len / 4);
            var probe = ExitTools.EdgeCell(ctx, ex.Side, k);
            bool clash = taken.Exists(q => q.DistanceTo(probe) < 5);
            var t = ctx.Map.Tiles[ctx.I(probe)];
            var inner = ctx.Map.Tiles[ctx.I(probe + ExitTools.Inward(ex.Side))];
            if (!clash && t.Kind is not (TileKind.ShallowWater or TileKind.DeepWater) && (inner.Flags & TileFlags.Roofed) == 0 && !BuiltWall(inner)) break;
        }
        var cells = new List<GridPos>();
        var along = horizontal ? new GridPos(1, 0) : new GridPos(0, 1);
        var inward = ExitTools.Inward(ex.Side);
        for (int w = 0; w < width; w++)
        {
            var c = ExitTools.EdgeCell(ctx, ex.Side, k) + new GridPos(along.X * w, along.Y * w);
            if (!ctx.In(c)) continue;
            cells.Add(c);
            for (int depth = 0; depth < 2; depth++)
            {
                var p = new GridPos(c.X + inward.X * depth, c.Y + inward.Y * depth);
                int i = ctx.I(p);
                if ((ctx.Map.Tiles[i].Flags & TileFlags.Roofed) != 0 || BuiltWall(ctx.Map.Tiles[i])) continue;
                ctx.Map.Tiles[i].Kind = TileKind.Floor;
                ctx.Map.Tiles[i].Surface = surface;
                ctx.Map.Tiles[i].Flags = TileFlags.None;
                ctx.PathCell[i] = true;
                ctx.Keep[i] = true;
            }
        }
        taken.Add(cells[0]);
        ExitTools.AddEdgeExit(ctx, ex, cells);
        return cells[0] + inward;
    }
}
