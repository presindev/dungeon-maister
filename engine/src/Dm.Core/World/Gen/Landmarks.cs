using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>Big things a place is remembered by: a harbour with its piers and a ship.</summary>
internal static class Landmarks
{
    /// <summary>Open water along one side that no road uses. Returns the side, or null when every side has an exit.</summary>
    public static string? Shore(GenContext ctx, double share, double ragged)
    {
        var sides = new List<string> { "n", "e", "s", "w" };
        sides.RemoveAll(s => ctx.Spec.Exits.Exists(e => e.Side == s));
        if (sides.Count == 0) { ctx.Report.Warn("Lake shore skipped: every side has an exit."); return null; }
        string side = ctx.Rng.Pick(sides);
        if (ctx.HasFeature("harbour")) { share += 0.1; ragged *= 0.6; }   // ships need room, and a straighter bank to lie at
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            int dist = Out(ctx, side, p);
            double depth = Math.Min(ctx.W, ctx.H) * share + ragged * ctx.Noise.At(p.X + 11, p.Y + 5, 8);
            if (dist < depth) OutdoorTools.Wet(ctx, p, dist < depth - 2);
        }
        return side;
    }

    /// <summary>How far a cell is from that side of the map.</summary>
    public static int Out(GenContext ctx, string side, GridPos p) => side switch { "n" => p.Y, "s" => ctx.H - 1 - p.Y, "w" => p.X, _ => ctx.W - 1 - p.X };

    private static GridPos At(GenContext ctx, string side, int along, int dist) => side switch
    {
        "n" => new GridPos(along, dist), "s" => new GridPos(along, ctx.H - 1 - dist), "w" => new GridPos(dist, along), _ => new GridPos(ctx.W - 1 - dist, along),
    };

    /// <summary>
    /// One or two piers out over the water, joined to the paths on land, with a ship alongside when there is room and
    /// boats where there is not. The first pier starts at the zone that is a dock, when the place has one.
    /// </summary>
    public static void Harbour(GenContext ctx, string side)
    {
        var rng = ctx.Rng;
        bool acrossX = side is "n" or "s";
        int len = acrossX ? ctx.W : ctx.H;
        int Along(GridPos p) => acrossX ? p.X : p.Y;
        bool Water(GridPos p) => ctx.In(p) && ctx.KindAt(p) is TileKind.ShallowWater or TileKind.DeepWater;
        int Bank(int along)   // the first dry cell, counted from the open water
        {
            int d = 0;
            while (d < 40 && Water(At(ctx, side, along, d))) d++;
            return d;
        }
        var dock = ctx.Zones.Find(z => z.Request.Purpose.Key == "dock" && z.Cells.Count > 0);
        int middle = dock != null ? (int)dock.Cells.Average(Along) : len / 2 + rng.Range(-3, 3);
        var piers = new List<int>();
        for (int off = 0; off < len && piers.Count == 0; off++)
            foreach (int a in new[] { middle - off, middle + off })
                if (piers.Count == 0 && a >= 5 && a <= len - 7 && Math.Min(Bank(a), Bank(a + 1)) >= 6 && Landing(a) != null) piers.Add(a);
        if (piers.Count == 0) { ctx.Report.Warn("No room for a pier on this shore."); return; }
        foreach (int a in new[] { piers[0] + 10, piers[0] - 10 })
            if (piers.Count == 1 && len >= 28 && a >= 4 && a <= len - 6 && Math.Min(Bank(a), Bank(a + 1)) >= 5 && Landing(a) != null) piers.Add(a);

        bool shipIn = false;
        foreach (int a in piers)
        {
            int start = Math.Max(Bank(a), Bank(a + 1)), end = Math.Max(1, start - (a == piers[0] ? 9 : 6));
            var foot = Landing(a)!.Value;
            for (int d = end; d < start; d++)
                for (int w = 0; w < 2; w++)
                {
                    var p = At(ctx, side, a + w, d);
                    ctx.SetFloor(p, Surface.Bridge);
                    ctx.MarkKeep(p);
                }
            if (ctx.Catalog.FindObjectKind("pier") is { } pier) ctx.PlaceUnchecked(pier, At(ctx, side, a, end + 1), 0, dock);
            ctx.Keep[ctx.I(foot)] = true;
            if (!ctx.PathCell[ctx.I(foot)] && ctx.T(foot).Zone < 0)
                OutdoorTools.Path(ctx, foot, p => p != foot && (ctx.PathCell[ctx.I(p)] || ctx.T(p).Zone >= 0 && (ctx.T(p).Flags & TileFlags.Roofed) == 0), null, Surface.Dirt, 2, wander: 0.6);
            // moored: the ship on one hand of the first pier, boats on the other
            int hand = rng.Chance(0.5) ? 1 : -1;
            foreach (int h in new[] { hand, -hand })
            {
                if (!shipIn && Moor("ship", h, end)) { shipIn = true; continue; }
                for (int d = end + rng.Range(0, 1), n = 0; d + 1 < start && n < 2; d += 3) if (Moor("boat", h, d)) n++;
            }
            // a light and cargo, on alternate sides so that two can still pass
            ctx.TryPlace("lamp_post", At(ctx, side, a, end), 0, allowKeep: true);
            if (start - end >= 6) ctx.TryPlace(rng.Chance(0.5) ? "barrel" : "crate", At(ctx, side, a + 1, end + 3), 0, allowKeep: true);

            bool Moor(string kind, int h, int from)
            {
                var def = ctx.Catalog.FindObjectKind(kind);
                if (def == null) return false;
                int across = h > 0 ? a + 2 : a - def.W;
                var c0 = At(ctx, side, across, from); var c1 = At(ctx, side, across + def.W - 1, from + def.H - 1);
                var corner = new GridPos(Math.Min(c0.X, c1.X), Math.Min(c0.Y, c1.Y));
                foreach (var c in GenContext.Footprint(def, corner, acrossX ? 0 : 1))
                    if (!Water(c) || (ctx.Layers[ctx.I(c)] & GenContext.LayerGround) != 0) return false;
                ctx.PlaceUnchecked(def, corner, acrossX ? 0 : 1, dock);
                return true;
            }
        }
        if (!shipIn) ctx.Report.Warn("No room for a ship at the piers.");

        GridPos? Landing(int a)
        {
            var p = At(ctx, side, a, Math.Max(Bank(a), Bank(a + 1)));
            return ctx.In(p) && ctx.KindAt(p) == TileKind.Floor && !ctx.Blocked[ctx.I(p)] && (ctx.T(p).Flags & TileFlags.Roofed) == 0 ? p : null;
        }
    }

    // ------------------------------------------------------------------ waterfall

    /// <summary>Where the water comes down: the side of the map with the bluff, and how far along it.</summary>
    public readonly record struct Fall(string Side, int Along, int Foot);

    /// <summary>A rock bluff along a side no road uses, with a deep pool at its foot. Zones and paths then keep clear of both.</summary>
    public static Fall? Waterfall(GenContext ctx, string? lakeSide)
    {
        var rng = ctx.Rng;
        var sides = new List<string> { "n", "e", "s", "w" };
        sides.RemoveAll(s => s == lakeSide || ctx.Spec.Exits.Exists(e => e.Side == s));
        if (sides.Count == 0) { ctx.Report.Warn("Waterfall skipped: every side has an exit."); return null; }
        string side = rng.Pick(sides);
        int len = side is "n" or "s" ? ctx.W : ctx.H;
        int at = len / 2 + rng.Range(-len / 8, len / 8), foot = 5;
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            if (ctx.Map.Tiles[i].Kind != TileKind.Floor) continue;
            int along = side is "n" or "s" ? p.X : p.Y, off = Math.Abs(along - at);
            // straight behind the water, then ragged, lower and thinner towards the corners
            double depth = off <= 2 ? foot : foot - 1.5 + 3 * ctx.Noise.At(p.X + 41, p.Y + 23, 5, 1) - Math.Max(0, off - len * 0.3) * 0.5;
            if (Out(ctx, side, p) >= depth) continue;
            ref Tile t = ref ctx.Map.Tiles[i];
            t.Kind = TileKind.Wall; t.Surface = Surface.Rock; t.Flags = TileFlags.None;
            t.Elevation = (sbyte)(off <= 5 ? 3 : off <= 9 ? 2 : 1);
        }
        var pool = At(ctx, side, at, foot + 2);
        for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 4; dx++)
            {
                var p = new GridPos(pool.X + dx, pool.Y + dy);
                double r = Math.Sqrt(dx * dx + dy * dy) + 0.8 * (ctx.Noise2.At(p.X, p.Y, 3) - 0.5);
                if (r <= 3.2 && ctx.In(p) && ctx.KindAt(p) == TileKind.Floor) OutdoorTools.Wet(ctx, p, r < 2.1);
            }
        return new Fall(side, at, foot);
    }

    /// <summary>The water itself, and the stream that carries it off across the map.</summary>
    public static void RunOff(GenContext ctx, Fall fall)
    {
        int len = fall.Side is "n" or "s" ? ctx.W : ctx.H, wide = fall.Side is "n" or "s" ? ctx.H : ctx.W;
        var a = At(ctx, fall.Side, fall.Along, fall.Foot); var b = At(ctx, fall.Side, fall.Along - 1, fall.Foot);
        foreach (var p in new[] { a, b }) if (ctx.KindAt(p) is not TileKind.DeepWater) OutdoorTools.Wet(ctx, p, true);
        if (ctx.Catalog.FindObjectKind("waterfall") is { } def)
            ctx.PlaceUnchecked(def, new GridPos(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y)), fall.Side switch { "n" => 0, "e" => 1, "s" => 2, _ => 3 });
        var start = At(ctx, fall.Side, fall.Along, fall.Foot + 3);
        // out by the far side, or by the end of the bank when a road runs there
        int swing = ctx.Rng.Range(-len / 4, len / 4);
        var end = At(ctx, fall.Side, Math.Clamp(fall.Along + swing, 4, len - 5), wide - 1);
        var path = ctx.Route(start, p => p == end, p =>
        {
            ref Tile t = ref ctx.T(p);
            if (t.Kind is TileKind.Wall && t.Surface is not Surface.Leaves || (t.Flags & TileFlags.Roofed) != 0) return -1;
            double c = 1 + 5 * ctx.Noise.At(p.X + 57, p.Y + 13, 6, 1);
            if (t.Zone >= 0) c += 40;
            if (ctx.Map.Exits.Exists(e => e.Cells.Exists(x => x.DistanceTo(p) <= 2))) c += 60;
            return c;
        }, 0, end);
        if (path == null) { ctx.Report.Warn("The waterfall's pool has no way out."); return; }
        foreach (var p in path)
        {
            OutdoorTools.Wet(ctx, p, false);
            if (ctx.Rng.Chance(0.3)) OutdoorTools.Wet(ctx, p + ctx.Rng.Pick(GridPos.Orthogonal), false);
        }
    }

    // ------------------------------------------------------------------ quarry

    /// <summary>
    /// The ground steps down to a working floor: rim, bench, pit, three metres at a time. The steps are cut faces you
    /// see over but do not walk through; where a path or a zone crosses one there is a ramp.
    /// </summary>
    public static void Quarry(GenContext ctx)
    {
        int W = ctx.W, H = ctx.H, n = W * H;
        var pit = ctx.Zones.Where(z => z.Cells.Count > 0).OrderByDescending(z => (z.Request.Purpose.Key == "quarry_floor" ? 100000 : 0) + (z.Request.Filler ? -1000 : 0) + z.Cells.Count).FirstOrDefault();
        if (pit == null) return;
        var r = pit.Zone;
        var level = new int[n];
        bool Water(GridPos p) => ctx.KindAt(p) is TileKind.ShallowWater or TileKind.DeepWater or TileKind.Chasm;
        for (int i = 0; i < n; i++)
        {
            var p = ctx.P(i);
            double dx = Math.Max(0, Math.Max(r.X - p.X, p.X - (r.X + r.W - 1))), dy = Math.Max(0, Math.Max(r.Y - p.Y, p.Y - (r.Y + r.H - 1)));
            double d = Math.Sqrt(dx * dx + dy * dy) - 2.2 * ctx.Noise.At(p.X + 71, p.Y + 19, 7, 1);
            level[i] = d <= 0.6 ? 0 : d <= 5.2 ? 1 : 2;
        }
        // a zone lies flat, and water lies low
        foreach (var z in ctx.Zones)
        {
            if (z.Cells.Count == 0) continue;
            int l = z == pit ? 0 : level[ctx.I(GenContext.Centroid(z.Cells))];
            foreach (var c in z.Cells) level[ctx.I(c)] = l;
        }
        for (int i = 0; i < n; i++)
            if (Water(ctx.P(i)))
                foreach (var d in GridPos.Neighbours8.Append(new GridPos(0, 0))) if (ctx.In(ctx.P(i) + d) && ctx.T(ctx.P(i) + d).Zone < 0) level[ctx.I(ctx.P(i) + d)] = 0;

        bool Free(GridPos p)
        {
            int i = ctx.I(p);
            ref Tile t = ref ctx.Map.Tiles[i];
            return t.Kind == TileKind.Floor && t.Zone < 0 && !ctx.PathCell[i] && !ctx.Keep[i] && !ctx.Blocked[i] && (ctx.Layers[i] & GenContext.LayerGround) == 0 && ctx.EdgeDistance(p) >= 1 && t.Surface != Surface.Bridge;
        }
        for (int i = 0; i < n; i++)
        {
            ref Tile t = ref ctx.Map.Tiles[i];
            t.Elevation = (sbyte)(level[i] * 2);
            if (t.Kind == TileKind.Floor && t.Zone < 0 && !ctx.PathCell[i] && t.Surface != Surface.Bridge && level[i] < 2) t.Surface = level[i] == 0 ? Surface.Gravel : ctx.Noise2.At(ctx.P(i).X, ctx.P(i).Y, 4) > 0.45 ? Surface.Gravel : Surface.Dirt;
        }
        for (int i = 0; i < n; i++)
        {
            var p = ctx.P(i);
            foreach (var d in GridPos.Orthogonal)
            {
                var q = p + d;
                if (!ctx.In(q) || level[ctx.I(q)] >= level[i]) continue;
                // the step itself: on the upper side, or below when something stands on the brink
                var face = Free(p) ? p : Free(q) ? q : (GridPos?)null;
                if (face is not { } f || !ctx.SafeToBlock(f)) continue;
                ref Tile t = ref ctx.T(f);
                t.Kind = TileKind.Wall; t.Surface = Surface.Rock; t.Flags = TileFlags.Ledge; t.Elevation = (sbyte)(level[i] * 2);
            }
        }
        // ramps: wherever one can still walk from one level to the other the ground climbs a step at a time
        bool Walk(GridPos p) => ctx.In(p) && ctx.T(p).Kind == TileKind.Floor;
        for (int pass = 0; pass < 10; pass++)
        {
            bool moved = false;
            for (int i = 0; i < n; i++)
            {
                var p = ctx.P(i);
                if (!Walk(p) || ctx.T(p).Surface == Surface.Bridge) continue;
                int low = int.MaxValue;
                foreach (var d in GridPos.Orthogonal) if (Walk(p + d)) low = Math.Min(low, ctx.T(p + d).Elevation);
                if (low != int.MaxValue && ctx.T(p).Elevation > low + 1) { ctx.T(p).Elevation = (sbyte)(low + 1); moved = true; }
            }
            if (!moved) break;
        }
        r.Tags.Add("quarry");
    }
}
