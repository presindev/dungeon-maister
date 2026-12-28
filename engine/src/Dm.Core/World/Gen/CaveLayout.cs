using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Cave family: cellular automata around chambers reserved for the requested zones (so every zone exists with
/// the right size and the goal lies far from the mouth), connectivity repair by tunnelling (tight passages),
/// optional stream, pools, chasm.
/// </summary>
internal static class CaveLayout
{
    public static void Build(GenContext ctx, int width, int height)
    {
        var rng = ctx.Rng;
        ctx.CreateMap(width, height, TileKind.Wall, Surface.Rock);
        int W = width, H = height;
        var firstExit = ctx.Spec.Exits.Count > 0 ? ctx.Spec.Exits[0] : null;
        ctx.ArrivalSide = firstExit != null && firstExit.Side != "" ? firstExit.Side : rng.Pick(new[] { "n", "e", "s", "w" });
        GridPos arrivalPoint = ctx.ArrivalSide switch
        {
            "n" => new GridPos(W / 2, 0), "s" => new GridPos(W / 2, H - 1), "w" => new GridPos(0, H / 2), _ => new GridPos(W - 1, H / 2),
        };

        var entranceReq = ctx.Requests.Find(r => firstExit?.ZoneId != null && r.Id == firstExit.ZoneId)
                          ?? ctx.Requests.Find(r => r.Purpose.Key == "entrance")
                          ?? ctx.Requests.Find(r => !r.Far && !r.Filler)
                          ?? ctx.Requests[0];
        var order = new List<ZoneRequest> { entranceReq };
        order.AddRange(ctx.Requests.Where(r => r != entranceReq && r.Far).OrderByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => r != entranceReq && !r.Far && !r.Filler).OrderByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => r != entranceReq && !r.Far && r.Filler));

        var taken = new List<Rect>();
        var sites = new Dictionary<ZoneRequest, Rect>();
        Rect? entranceSite = null;
        foreach (var req in order)
        {
            int w = Math.Min(req.W, W - 5), h = Math.Min(req.H, H - 5);
            Rect? site = null;
            while (site == null && w >= 3 && h >= 3)
            {
                site = OutdoorTools.PickSite(ctx, w, h, taken, 3, 2, r =>
                {
                    if (entranceSite == null) return -r.Center.ManhattanTo(arrivalPoint);
                    if (req.Far) return r.Center.ManhattanTo(entranceSite.Value.Center);
                    double score = rng.NextDouble() * 10;
                    int farLimit = int.MaxValue;
                    foreach (var (other, rect) in sites) if (other.Far) farLimit = Math.Min(farLimit, rect.Center.ManhattanTo(entranceSite.Value.Center));
                    if (farLimit != int.MaxValue) score -= Math.Max(0, r.Center.ManhattanTo(entranceSite.Value.Center) - farLimit + 4) * 2.0;
                    return score;
                });
                if (site == null) { if (w >= h) w--; else h--; }
            }
            if (site == null)
            {
                if (req.Filler) continue;
                throw new LayoutFailedException($"No space for zone '{req.Id}'.");
            }
            taken.Add(site.Value);
            sites[req] = site.Value;
            entranceSite ??= site;
        }

        // ---------------------------------------------------------------- cellular automata around reserved chambers
        var forced = new bool[W * H];
        var zoneCells = new Dictionary<ZoneRequest, List<GridPos>>();
        foreach (var (req, site) in sites)
        {
            var cells = OutdoorTools.AreaCells(ctx, site, blob: true);
            zoneCells[req] = cells;
            foreach (var c in cells) forced[ctx.I(c)] = true;
        }
        var open = new bool[W * H];
        double fill = 0.56 + rng.NextDouble() * 0.06;
        for (int i = 0; i < open.Length; i++)
            open[i] = forced[i] || (ctx.Interior(ctx.P(i), 2) && !rng.Chance(fill));
        for (int iter = 0; iter < 5; iter++)
        {
            var next = new bool[W * H];
            for (int y = 1; y < H - 1; y++)
                for (int x = 1; x < W - 1; x++)
                {
                    int i = y * W + x;
                    if (forced[i]) { next[i] = true; continue; }
                    int walls = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (dx == 0 && dy == 0) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 1 || ny < 1 || nx >= W - 1 || ny >= H - 1 || !open[ny * W + nx]) walls++;
                        }
                    next[i] = walls <= 4;
                }
            open = next;
        }
        // Erosion-only passes: remove spikes and the period-2 flicker the automaton leaves on straight edges.
        for (int pass = 0; pass < 3; pass++)
        {
            for (int y = 1; y < H - 1; y++)
                for (int x = 1; x < W - 1; x++)
                {
                    int i = y * W + x;
                    if (!open[i] || forced[i]) continue;
                    int walls = 0;
                    foreach (var d in GridPos.Neighbours8)
                    {
                        int nx = x + d.X, ny = y + d.Y;
                        if (nx < 1 || ny < 1 || nx >= W - 1 || ny >= H - 1 || !open[ny * W + nx]) walls++;
                    }
                    if (walls >= 5) open[i] = false;
                }
        }
        for (int i = 0; i < open.Length; i++)
            if (open[i]) ctx.SetFloor(ctx.P(i), Surface.Rock);
        foreach (var req in ctx.Requests)
            if (zoneCells.TryGetValue(req, out var cells))
            {
                var plan = ctx.AddZone(req, cells, enclosed: true);
                if (req.Purpose.Shapes.Contains("pool") && cells.Count > 12)
                {
                    var c0 = GenContext.Centroid(cells);
                    double limit = Math.Min(plan.Zone.W, plan.Zone.H) / 2.0 - 1.5;
                    foreach (var c in cells)
                    {
                        double d = Math.Sqrt((c.X - c0.X) * (c.X - c0.X) + (c.Y - c0.Y) * (c.Y - c0.Y));
                        if (d < limit) ctx.SetWater(c, d < limit - 1.5);
                    }
                }
            }

        // ---------------------------------------------------------------- exits
        var takenExits = new List<GridPos>();
        var entrancePlan = ctx.FindZone(entranceReq.Id)!;
        for (int n = 0; n < ctx.Spec.Exits.Count; n++)
        {
            var ex = ctx.Spec.Exits[n];
            ZonePlan? target = ctx.FindZone(ex.ZoneId) ?? (n == 0 ? entrancePlan : null);
            if (ex.Side == "")
            {
                target ??= ctx.Zones.Where(z => z.Cells.Count > 0).OrderByDescending(z => z.Zone.Center.ManhattanTo(entrancePlan.Zone.Center) + rng.NextDouble()).First();
                ExitTools.AddInteriorExit(ctx, ex, target);
                continue;
            }
            bool horizontal = ex.Side is "n" or "s";
            int len = horizontal ? W : H;
            if (target == null)
            {
                // The chamber nearest that side.
                target = ctx.Zones.Where(z => z.Cells.Count > 0).OrderBy(z => (ex.Side switch
                {
                    "n" => z.Zone.Y, "s" => H - z.Zone.Y - z.Zone.H, "w" => z.Zone.X, _ => W - z.Zone.X - z.Zone.W,
                }) + (ctx.Map.Exits.Exists(e => e.Cells.Count > 0 && ctx.ZoneOf(e.Cells[0]) == z) ? 8 : 0) + rng.NextDouble()).First();
            }
            int want = horizontal ? target.Zone.Center.X : target.Zone.Center.Y;
            int k = Math.Clamp(want + rng.Range(-3, 3), 3, len - 4);
            for (int tries = 0; tries < 30 && takenExits.Exists(q => q.DistanceTo(ExitTools.EdgeCell(ctx, ex.Side, k)) < 4); tries++)
                k = rng.Range(3, len - 4);
            var cell = ExitTools.EdgeCell(ctx, ex.Side, k);
            var inner = cell + ExitTools.Inward(ex.Side);
            int targetIndex = target.Index;
            var route = ctx.Route(inner, p => ctx.T(p).Zone == targetIndex,
                p => !ctx.Interior(p) ? -1 : (ctx.T(p).Walkable ? 1 : 2.5 + 3 * ctx.Noise.At(p.X, p.Y, 3, 1)), 0, target.Zone.Center);
            if (route == null) throw new LayoutFailedException($"Exit '{ex.Id}' could not be connected.");
            foreach (var p in route)
            {
                if (!ctx.T(p).Walkable) ctx.SetFloor(p, Surface.Rock);
                if (ctx.T(p).Zone < 0) { ctx.PathCell[ctx.I(p)] = true; ctx.Keep[ctx.I(p)] = true; }
            }
            ctx.SetFloor(cell, Surface.Rock);
            ctx.PathCell[ctx.I(cell)] = true;
            takenExits.Add(cell);
            ExitTools.AddEdgeExit(ctx, ex, new List<GridPos> { cell });
        }
        if (ctx.Map.Exits.Count > 0 && ctx.Map.Exits[0].Cells.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];

        // ---------------------------------------------------------------- features
        if (ctx.HasFeature("underground_stream")) TerrainFeatures.IndoorStream(ctx, carve: true, straight: false);
        if (ctx.HasFeature("chasm")) TerrainFeatures.Chasm(ctx, lava: false);
        if (ctx.HasFeature("lava_fissure")) TerrainFeatures.Chasm(ctx, lava: true);
        if (ctx.HasFeature("flooded")) TerrainFeatures.Flooded(ctx, 0.58);
        if (ctx.HasFeature("pools")) TerrainFeatures.Pools(ctx);
        if (ctx.HasFeature("collapsed_section")) TerrainFeatures.Collapsed(ctx, Surface.Rock);

        ctx.ConnectComponents(p =>
        {
            ctx.SetFloor(p, ctx.KindAt(p) == TileKind.Chasm ? Surface.Bridge : Surface.Rock);
        }, p => ctx.SetWall(p, Surface.Rock), pocketSize: 12);
        ctx.RefreshZones();
    }
}
