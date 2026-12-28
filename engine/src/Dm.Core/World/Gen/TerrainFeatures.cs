using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>Terrain features shared by the underground families: chasms, fissures, streams, pools, floods, collapses.</summary>
internal static class TerrainFeatures
{
    /// <summary>A jagged crack across the largest suitable zone with a bridge; lava variant glows and burns.</summary>
    public static void Chasm(GenContext ctx, bool lava)
    {
        var rng = ctx.Rng;
        ZonePlan? best = null;
        foreach (var z in ctx.Zones)
        {
            if (z.Index == (ctx.Arrival is { } a ? ctx.T(a).Zone : -1)) continue;
            if (z.Request.Purpose.Key == "entrance" || Math.Min(z.Zone.W, z.Zone.H) < 5 || Math.Max(z.Zone.W, z.Zone.H) < 7) continue;
            if (best == null || z.Cells.Count > best.Cells.Count) best = z;
        }
        if (best == null)
        {
            ctx.Report.Warn($"No chamber is large enough for the {(lava ? "lava fissure" : "chasm")}.");
            return;
        }
        var zone = best.Zone;
        bool vertical = zone.W >= zone.H; // the crack runs across the short axis, cutting the long one
        int length = vertical ? zone.H : zone.W;
        int span = vertical ? zone.W : zone.H;
        int pos = span / 2 + rng.Range(-1, 1);
        int thickness = span >= 9 ? 2 : 1;
        int bridgeAt = rng.Range(length / 4, Math.Max(length / 4, length - 1 - length / 4));
        var bridgeCells = new List<GridPos>();
        int sinceVent = 2;
        for (int k = 0; k < length; k++)
        {
            if (k > 0 && k != bridgeAt && k != bridgeAt + 1) pos = Math.Clamp(pos + rng.Range(-1, 1), 2, span - 2 - thickness);
            for (int t = 0; t < thickness; t++)
            {
                var p = vertical ? new GridPos(zone.X + pos + t, zone.Y + k) : new GridPos(zone.X + k, zone.Y + pos + t);
                if (!ctx.In(p) || ctx.T(p).Zone != best.Index || !ctx.T(p).Walkable) continue;
                int i = ctx.I(p);
                if (ctx.Blocked[i] || ctx.DoorCell[i] || (ctx.Layers[i] & GenContext.LayerGround) != 0) continue;
                if (k == bridgeAt)
                {
                    ctx.T(p).Surface = Surface.Bridge;
                    ctx.T(p).Kind = TileKind.Floor;
                    ctx.MarkKeep(p);
                    bridgeCells.Add(p);
                    continue;
                }
                if (ctx.Keep[i]) continue;
                ref Tile tile = ref ctx.T(p);
                tile.Kind = TileKind.Chasm;
                if (lava)
                {
                    tile.Surface = Surface.Lava;
                    tile.Flags |= TileFlags.Hazard;
                    if (++sinceVent >= 4 && t == 0 && ctx.Catalog.FindObjectKind("lava_vent") is { } vent)
                    {
                        ctx.PlaceUnchecked(vent, p, 0, best);
                        sinceVent = 0;
                    }
                }
            }
        }
        if (bridgeCells.Count > 0 && ctx.Catalog.FindObjectKind("bridge") is { } bridge)
        {
            var o = ctx.PlaceUnchecked(bridge, bridgeCells[0], 0, best);
            o.W = bridgeCells.Count;
            if (vertical) { /* footprint runs east-west across a north-south crack */ }
            else { o.Rot = 1; }
            if (lava) o.Description = "A span of blackened stone crosses the glowing fissure.";
        }
        zone.Tags.Add(lava ? "lava_fissure" : "chasm");
    }

    /// <summary>A stream through the stone. In built places it only shows where it crosses floors; in caves it carves its own bed.</summary>
    public static void IndoorStream(GenContext ctx, bool carve, bool straight)
    {
        var rng = ctx.Rng;
        bool horizontal = rng.Chance(0.5);
        int W = ctx.W, H = ctx.H;
        var start = horizontal ? new GridPos(1, rng.Range(H / 4, 3 * H / 4)) : new GridPos(rng.Range(W / 4, 3 * W / 4), 1);
        var end = horizontal ? new GridPos(W - 2, rng.Range(H / 4, 3 * H / 4)) : new GridPos(rng.Range(W / 4, 3 * W / 4), H - 2);
        if (straight) end = horizontal ? new GridPos(W - 2, start.Y) : new GridPos(start.X, H - 2);
        var path = ctx.Route(start, p => p == end,
            p => !ctx.Interior(p) ? -1 : straight ? 1 : 1 + 4 * ctx.Noise2.At(p.X, p.Y, 5, 1) + (ctx.T(p).Zone >= 0 && ctx.Keep[ctx.I(p)] ? 3 : 0),
            0, end);
        if (path == null) return;
        bool wide = rng.Chance(0.4);
        int count = 0;
        foreach (var p0 in path)
        {
            foreach (var p in wide ? new[] { p0, p0 + (horizontal ? new GridPos(0, 1) : new GridPos(1, 0)) } : new[] { p0 })
            {
                if (!ctx.Interior(p)) continue;
                int i = ctx.I(p);
                if (ctx.DoorCell[i] || ctx.Blocked[i]) continue;
                ref Tile t = ref ctx.T(p);
                if (t.Kind == TileKind.Floor) { ctx.SetWater(p, false); count++; }
                else if (carve && t.Kind == TileKind.Wall)
                {
                    t.Kind = TileKind.ShallowWater;
                    t.Surface = ctx.Kind.Floor;
                    count++;
                }
            }
        }
        if (count == 0) ctx.Report.Warn("The stream does not cross any open floor on this layout.");
    }

    /// <summary>Low ground under ankle-deep water, by noise.</summary>
    public static void Flooded(GenContext ctx, double threshold)
    {
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            if (ctx.Map.Tiles[i].Kind != TileKind.Floor || ctx.DoorCell[i] || ctx.Blocked[i]) continue;
            if (ctx.Map.Tiles[i].Surface == Surface.Bridge) continue;
            if (ctx.Noise2.At(p.X + 31, p.Y + 7, 6) > threshold) ctx.SetWater(p, false);
        }
    }

    /// <summary>A few standing pools on open floor; the larger ones are deep in the middle.</summary>
    public static void Pools(GenContext ctx)
    {
        var rng = ctx.Rng;
        var candidates = new List<GridPos>();
        foreach (var z in ctx.Zones)
            foreach (var c in z.Cells)
                if (!ctx.Keep[ctx.I(c)] && ctx.T(c).Kind == TileKind.Floor) candidates.Add(c);
        if (candidates.Count == 0) return;
        int pools = Math.Clamp(candidates.Count / 60, 1, 5);
        for (int n = 0; n < pools; n++)
        {
            var centre = rng.Pick(candidates);
            int radius = rng.Range(1, 2);
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    var p = new GridPos(centre.X + dx, centre.Y + dy);
                    if (!ctx.In(p) || dx * dx + dy * dy > radius * radius + 1) continue;
                    int i = ctx.I(p);
                    if (ctx.Map.Tiles[i].Kind != TileKind.Floor || ctx.Keep[i] || ctx.DoorCell[i] || ctx.Blocked[i] || ctx.Map.Tiles[i].Zone < 0) continue;
                    ctx.SetWater(p, radius == 2 && dx == 0 && dy == 0);
                }
        }
    }

    /// <summary>A cave-in: loose rubble (difficult ground) with a core of fallen rock that narrows or closes the way.</summary>
    public static void Collapsed(GenContext ctx, Surface wallSurface)
    {
        var rng = ctx.Rng;
        var candidates = new List<GridPos>();
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
            if (ctx.Map.Tiles[i].Kind == TileKind.Floor && !ctx.DoorCell[i] && ctx.EdgeDistance(ctx.P(i)) >= 3) candidates.Add(ctx.P(i));
        if (candidates.Count == 0) return;
        int sites = ctx.W * ctx.H > 1500 ? 2 : 1;
        for (int n = 0; n < sites; n++)
        {
            GridPos centre = rng.Pick(candidates);
            if (ctx.Arrival is { } a && centre.DistanceTo(a) < 6) centre = rng.Pick(candidates);
            int radius = rng.Range(2, 3);
            var rubble = ctx.Catalog.FindObjectKind("rubble");
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                {
                    var p = new GridPos(centre.X + dx, centre.Y + dy);
                    if (!ctx.Interior(p)) continue;
                    double d2 = dx * dx + dy * dy;
                    if (d2 > radius * radius + rng.Range(0, 2)) continue;
                    int i = ctx.I(p);
                    if (ctx.Map.Tiles[i].Kind != TileKind.Floor || ctx.DoorCell[i] || ctx.Blocked[i]) continue;
                    if (ctx.Map.Tiles[i].Surface == Surface.Bridge) continue;
                    bool exitCell = false;
                    foreach (var e in ctx.Map.Exits) if (e.Cells.Contains(p)) exitCell = true;
                    if (exitCell) continue;
                    if (d2 <= 2 && !ctx.Keep[i] && rng.Chance(0.55) && ctx.SafeToBlock(p) && (ctx.Layers[i] & GenContext.LayerGround) == 0)
                    {
                        ctx.SetWall(p, wallSurface);
                        continue;
                    }
                    ctx.T(p).Flags |= TileFlags.Difficult;
                    ctx.T(p).Surface = Surface.Gravel;
                    if (rubble != null && rng.Chance(0.45) && ctx.CanPlace(rubble, p, 0)) ctx.PlaceUnchecked(rubble, p, 0);
                }
        }
    }
}
