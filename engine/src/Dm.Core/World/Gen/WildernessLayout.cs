using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Outdoor wilderness family (forest, swamp, road, camp): noise-driven vegetation, clearings for the requested
/// zones, meandering paths joining exits and clearings, water with bridges or fords, an occasional cliff-edged
/// plateau, and an impassable thicket border with the exits as gaps.
/// </summary>
internal static class WildernessLayout
{
    public static void Build(GenContext ctx, int width, int height)
    {
        var rng = ctx.Rng;
        ctx.CreateMap(width, height, TileKind.Floor, ctx.Kind.Floor);
        int W = width, H = height;
        bool mainRoad = ctx.Kind.Param("main_road") > 0;
        bool swamp = ctx.Kind.Param("water") > 0;
        Surface pathSurface = mainRoad ? Surface.Gravel : Surface.Dirt;

        var firstExit = ctx.Spec.Exits.Count > 0 ? ctx.Spec.Exits[0] : null;
        ctx.ArrivalSide = firstExit != null && firstExit.Side != "" ? firstExit.Side : rng.Pick(new[] { "n", "e", "s", "w" });
        GridPos arrivalPoint = ctx.ArrivalSide switch
        {
            "n" => new GridPos(W / 2, 0), "s" => new GridPos(W / 2, H - 1), "w" => new GridPos(0, H / 2), _ => new GridPos(W - 1, H / 2),
        };

        // Base ground texture.
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            if (ctx.Kind.Floor == Surface.Grass && ctx.Noise2.At(p.X + 80, p.Y + 80, 6) > 0.6) ctx.Map.Tiles[i].Surface = Surface.TallGrass;
        }

        // ---------------------------------------------------------------- lake shore first (zones avoid it)
        bool down = ctx.HasFeature("broken_bridge");
        string? lakeSide = ctx.HasFeature("lake_shore") || ctx.HasFeature("harbour") ? Landmarks.Shore(ctx, 0.16, 4, down ? new Landmarks.Banks { Horizontal = ctx.ArrivalSide is "n" or "s" } : null) : null;
        var fall = ctx.HasFeature("waterfall") ? Landmarks.Waterfall(ctx, lakeSide) : null;
        var banks = down ? Landmarks.River(ctx, fall) : null;

        // ---------------------------------------------------------------- zone sites
        var taken = new List<Rect>();
        ZoneRequest? central = ctx.Kind.Param("central_camp") > 0 ? ctx.Requests.Find(r => r.Purpose.Key == "camp") ?? ctx.Requests.FirstOrDefault() : null;
        var order = new List<ZoneRequest>();
        if (banks != null) order.AddRange(ctx.Requests.Where(Landmarks.AtTheBridge));
        if (central != null && !order.Contains(central)) order.Add(central);
        order.AddRange(ctx.Requests.Where(r => r != central && r.Far && !order.Contains(r)).OrderByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => r != central && !r.Far && !r.Filler && !order.Contains(r)).OrderByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => r != central && !r.Far && r.Filler));
        var sites = new Dictionary<ZoneRequest, Rect>();
        // The camp is pitched where whoever arrives walks straight into it: a little way in from the arrival
        // side, and along the bank when there is a lake or canal.
        var campTarget = new GridPos(W / 2, H / 2);
        if (central != null)
        {
            int half = Math.Max(central.W, central.H) / 2, inFrom = half + 5;
            campTarget = ctx.ArrivalSide switch
            {
                "n" => new GridPos(W / 2, inFrom), "s" => new GridPos(W / 2, H - 1 - inFrom),
                "w" => new GridPos(inFrom, H / 2), _ => new GridPos(W - 1 - inFrom, H / 2),
            };
            if (lakeSide != null)
            {
                int bank = (int)(Math.Min(W, H) * 0.16) + 5 + Math.Min(central.H, central.W) / 2;
                campTarget = lakeSide switch
                {
                    "n" => new GridPos(campTarget.X, bank), "s" => new GridPos(campTarget.X, H - 1 - bank),
                    "w" => new GridPos(bank, campTarget.Y), _ => new GridPos(W - 1 - bank, campTarget.Y),
                };
            }
        }
        foreach (var req in order)
        {
            int w = Math.Min(req.W, W - 8), h = Math.Min(req.H, H - 8);
            Rect? site = null;
            while (site == null && w >= 3 && h >= 3)
            {
                site = OutdoorTools.PickSite(ctx, w, h, taken, 2, 4, r =>
                {
                    if (lakeSide != null && req.Purpose.Key == "dock") return -Landmarks.Out(ctx, lakeSide, r.Center) * 3 + rng.NextDouble();
                    // the bridge landing is at the bridge, and so is the bank one calls across to
                    if (banks != null && (banks.Far.Contains(req) || Landmarks.AtTheBridge(req))) return -r.Center.ManhattanTo(banks.At(banks.Cross, banks.Row)) * 3 + rng.NextDouble();
                    if (req == central) return -r.Center.ManhattanTo(campTarget);
                    if (req.Far) return r.Center.ManhattanTo(arrivalPoint);
                    return rng.NextDouble() * 10;
                }, r =>
                {
                    if (banks != null && banks.OnFar(r.Center) != banks.Far.Contains(req)) return false;
                    foreach (var c in r.Cells())
                        if (ctx.Map.Tiles[ctx.I(c)].Kind != TileKind.Floor) return false;
                    return true;
                }, banks != null ? 300 : lakeSide != null && req.Purpose.Key == "dock" ? 1500 : 60);
                if (site == null) { if (w >= h) w--; else h--; }   // smaller, then
            }
            if (site == null)
            {
                if (req.Filler) continue;
                throw new LayoutFailedException($"No space for zone '{req.Id}'.");
            }
            taken.Add(site.Value);
            sites[req] = site.Value;
        }
        var plans = new Dictionary<ZoneRequest, ZonePlan>();
        foreach (var req in ctx.Requests)
        {
            if (!sites.TryGetValue(req, out var site)) continue;
            bool blob = req.Purpose.Shapes.Contains("blob") || req.Purpose.Shapes.Contains("circle") || req.Purpose.Setting != "outdoor";
            if (req.Purpose.Key is "market" or "graveyard" or "farmyard" or "garden" or "dock" or "well_square" or "watchtower") blob = false;
            var cells = OutdoorTools.AreaCells(ctx, site, blob).Where(c => ctx.Map.Tiles[ctx.I(c)].Kind == TileKind.Floor).ToList();
            Surface floor = req.Purpose.Setting == "indoor" ? Surface.Dirt : req.Purpose.Floor;
            if (swamp && floor == Surface.Grass) floor = Surface.Moss;
            foreach (var c in cells) ctx.SetFloor(c, floor);
            var plan = ctx.AddZone(req, cells, enclosed: false);
            plans[req] = plan;
            if (req.Purpose.Shapes.Contains("pool") && cells.Count > 12)
            {
                var centre = GenContext.Centroid(cells);
                foreach (var c in cells)
                {
                    double d = Math.Sqrt((c.X - centre.X) * (c.X - centre.X) + (c.Y - centre.Y) * (c.Y - centre.Y));
                    double limit = Math.Min(site.W, site.H) / 2.0 - 1.6;
                    if (d < limit) { ctx.T(c).Kind = d < limit - 1.5 ? TileKind.DeepWater : TileKind.ShallowWater; ctx.T(c).Surface = Surface.Mud; }
                }
            }
        }
        if (ctx.Zones.Count == 0) throw new LayoutFailedException("No zones could be placed.");

        // ---------------------------------------------------------------- exits
        var takenExits = new List<GridPos>();
        var edgeStarts = new List<(ExitSpec Ex, GridPos Inner)>();
        var interiorExits = new List<ExitSpec>();
        foreach (var ex in ctx.Spec.Exits)
        {
            if (ex.Side == "" || ex.Side == lakeSide) { interiorExits.Add(ex); continue; }
            int? prefer = null;
            if (ctx.FindZone(ex.ZoneId) is { } zp && zp.Cells.Count > 0)
                prefer = ex.Side is "n" or "s" ? zp.Zone.Center.X : zp.Zone.Center.Y;
            else if (ex == firstExit && central != null && plans.TryGetValue(central, out var campPlan))
                prefer = ex.Side is "n" or "s" ? campPlan.Zone.Center.X : campPlan.Zone.Center.Y;   // the way in leads to the camp
            if (banks != null && banks.EndsAt(ex.Side) && prefer == null) prefer = banks.Row / 2 + (banks.FarIsLow ? (banks.Horizontal ? H : W) / 2 : 0);   // on the near bank, not in the water
            int widthCells = ex.Kind == "road" || mainRoad ? 2 : 1;
            var inner = OutdoorTools.OpenEdgeExit(ctx, ex, takenExits, ex.Kind == "road" ? Surface.Gravel : pathSurface, widthCells, prefer);
            edgeStarts.Add((ex, inner));
        }
        if (ctx.Map.Exits.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];

        // ---------------------------------------------------------------- paths
        ZonePlan NearestZone(GridPos p, ZonePlan? not = null)
        {
            ZonePlan best = ctx.Zones[0];
            int bestD = int.MaxValue;
            foreach (var z in ctx.Zones)
            {
                if (z == not || z.Cells.Count == 0) continue;
                int d = z.Zone.Center.ManhattanTo(p);
                if (d < bestD) { bestD = d; best = z; }
            }
            return best;
        }

        int startIdx = 0;
        if (mainRoad && edgeStarts.Count >= 2)
        {
            var a = edgeStarts[0];
            var b = edgeStarts[1];
            OutdoorTools.Path(ctx, a.Inner, p => p == b.Inner, b.Inner, Surface.Gravel, 2, wander: 1.5);
            startIdx = 2;
        }
        else if (edgeStarts.Count >= 1)
        {
            var a = edgeStarts[0];
            var z = ctx.FindZone(a.Ex.ZoneId) ?? NearestZone(a.Inner);
            OutdoorTools.Path(ctx, a.Inner, p => ctx.T(p).Zone == z.Index, z.Zone.Center, a.Ex.Kind == "road" ? Surface.Gravel : pathSurface, a.Ex.Kind == "road" ? 2 : 1, toZone: z.Index);
            startIdx = 1;
        }
        bool anyPath = false;
        for (int i = 0; i < ctx.PathCell.Length && !anyPath; i++) anyPath = ctx.PathCell[i];
        // Every zone joins the network at the nearest path (or the nearest other zone when there is no path yet).
        var joined = new List<ZonePlan>();
        foreach (var z in ctx.Zones)
        {
            if (z.Cells.Count == 0) continue;
            bool touches = false;
            foreach (var c in z.Cells)
            {
                foreach (var d in GridPos.Orthogonal)
                    if (ctx.In(c + d) && ctx.PathCell[ctx.I(c + d)]) { touches = true; break; }
                if (touches) break;
            }
            if (touches) { joined.Add(z); continue; }
            var from = GenContext.Centroid(z.Cells);
            if (!anyPath && joined.Count == 0) { joined.Add(z); continue; }
            Func<GridPos, bool> goal = p =>
            {
                int i = ctx.I(p);
                if (ctx.PathCell[i] && ctx.Map.Tiles[i].Zone < 0) return true;
                int zi = ctx.Map.Tiles[i].Zone;
                return zi >= 0 && zi != z.Index && joined.Exists(j => j.Index == zi);
            };
            OutdoorTools.Path(ctx, from, goal, null, pathSurface, 1, fromZone: z.Index);
            joined.Add(z);
            anyPath = true;
        }
        for (int n = startIdx; n < edgeStarts.Count; n++)
        {
            var (ex, inner) = edgeStarts[n];
            if (ctx.FindZone(ex.ZoneId) is { } z && z.Cells.Count > 0)
                OutdoorTools.Path(ctx, inner, p => ctx.T(p).Zone == z.Index, z.Zone.Center, pathSurface, ex.Kind == "road" ? 2 : 1, toZone: z.Index);
            else
                OutdoorTools.Path(ctx, inner, p => p != inner && (ctx.PathCell[ctx.I(p)] && ctx.EdgeDistance(p) > 2 || ctx.T(p).Zone >= 0), null, pathSurface, ex.Kind == "road" ? 2 : 1);
        }
        // One extra trail makes a loop.
        if (ctx.Zones.Count >= 3 && rng.Chance(0.7))
        {
            var a = rng.Pick(ctx.Zones);
            var b = NearestZone(a.Zone.Center, a);
            if (a.Cells.Count > 0 && b != a)
                OutdoorTools.Path(ctx, GenContext.Centroid(a.Cells), p => ctx.T(p).Zone == b.Index, b.Zone.Center, pathSurface, 1, a.Index, b.Index, wander: 5);
        }
        foreach (var ex in interiorExits)
        {
            var z = ctx.FindZone(ex.ZoneId) ?? (ex == firstExit ? ctx.Zones[0] : rng.Pick(ctx.Zones));
            ExitTools.AddInteriorExit(ctx, ex, z);
        }
        if (ctx.Arrival == null && ctx.Map.Exits.Count > 0 && ctx.Map.Exits[0].Cells.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];

        // ---------------------------------------------------------------- water
        if (banks != null) Landmarks.FallenBridge(ctx, banks);
        bool river = ctx.HasFeature("river") && banks == null;
        bool stream = banks == null && ctx.HasFeature("stream") || banks == null && (ctx.HasFeature("bridge") || ctx.HasFeature("ford")) && !river && lakeSide == null;
        if (banks == null && OutdoorTools.HasGorge(ctx) && lakeSide == null) { OutdoorTools.Gorge(ctx); stream = ctx.HasFeature("stream"); }
        if (fall is { } f) Landmarks.RunOff(ctx, f, banks);
        if (river) OutdoorTools.Watercourse(ctx, true);
        if (stream) OutdoorTools.Watercourse(ctx, false);
        if (ctx.HasFeature("pond") && !OutdoorTools.Pond(ctx, rng.Range(2, Math.Max(2, Math.Min(W, H) / 8))))
            ctx.Report.Warn("No room for the pond.");
        if (ctx.HasFeature("pools")) for (int n = 0; n < 3; n++) OutdoorTools.Pond(ctx, rng.Range(1, 2));
        if (swamp || ctx.HasFeature("flooded"))
        {
            double threshold = swamp ? 0.56 : 0.6;
            for (int i = 0; i < ctx.Map.Tiles.Length; i++)
            {
                var p = ctx.P(i);
                if (!OutdoorTools.Open(ctx, p)) continue;
                double m = ctx.Noise2.At(p.X + 150, p.Y + 40, 5);
                if (m > threshold) OutdoorTools.Wet(ctx, p, m > threshold + 0.14);
                else if (swamp && m > threshold - 0.06) ctx.T(p).Surface = Surface.Mud;
            }
        }
        if (lakeSide != null && ctx.HasFeature("harbour")) Landmarks.Harbour(ctx, lakeSide);
        OutdoorTools.Crossings(ctx, ctx.HasFeature("bridge") && !ctx.HasFeature("ford"));

        // ---------------------------------------------------------------- border, cliff, palisade, vegetation
        OutdoorTools.BorderThicket(ctx, 1.2, 2.4);
        if (ctx.HasFeature("quarry")) Landmarks.Quarry(ctx);
        else if (ctx.HasFeature("cliff") && fall == null) Cliff(ctx);
        if (ctx.HasFeature("palisade"))
        {
            var z = central != null && plans.TryGetValue(central, out var cp) ? cp : ctx.Zones.OrderByDescending(q => q.Cells.Count).First();
            OutdoorTools.Palisade(ctx, new Rect(z.Zone.X, z.Zone.Y, z.Zone.W, z.Zone.H));
            z.Zone.Tags.Add("palisade");
        }
        double density = ctx.Kind.Param("tree_density", 0.4);
        double low = 0.66 - density * 0.3;
        OutdoorTools.ScatterTrees(ctx, low, low + 0.11, thickets: true);
        OutdoorTools.DressWater(ctx);

        ctx.ConnectComponents(p =>
        {
            ref Tile t = ref ctx.T(p);
            bool cliff = t.Elevation > 0;
            ctx.SetFloor(p, t.Kind == TileKind.Chasm ? Surface.Bridge : ctx.Kind.Floor);
            if (cliff) t.Elevation = 1;
        }, p =>
        {
            ref Tile t = ref ctx.T(p);
            t.Kind = TileKind.Wall;
            t.Surface = Surface.Leaves;
            t.Flags = TileFlags.None;
            t.Zone = -1;
        });
        ctx.RefreshZones();
    }

    /// <summary>A raised plateau in one corner, edged by a rock face; paths and zones crossing the edge become ramps.</summary>
    private static void Cliff(GenContext ctx)
    {
        var rng = ctx.Rng;
        int W = ctx.W, H = ctx.H;
        bool gx = rng.Chance(0.5), gy = rng.Chance(0.5);
        var plateau = new bool[W * H];
        for (int i = 0; i < plateau.Length; i++)
        {
            var p = ctx.P(i);
            double g = ((gx ? p.X : W - 1 - p.X) / (double)W + (gy ? p.Y : H - 1 - p.Y) / (double)H) / 2;
            double v = g * 0.9 + ctx.Noise.At(p.X + 100, p.Y + 100, 12, 1) * 0.35;
            plateau[i] = v > 0.74;
        }
        for (int i = 0; i < plateau.Length; i++)
        {
            if (!plateau[i]) continue;
            var p = ctx.P(i);
            ref Tile t = ref ctx.Map.Tiles[i];
            bool edge = false;
            foreach (var d in GridPos.Orthogonal)
            {
                var n = p + d;
                if (ctx.In(n) && !plateau[ctx.I(n)]) { edge = true; break; }
            }
            if (!edge) { t.Elevation = 2; continue; }
            if (t.Kind == TileKind.Floor && t.Zone < 0 && !ctx.PathCell[i] && !ctx.Keep[i] && !ctx.Blocked[i] && (ctx.Layers[i] & GenContext.LayerGround) == 0 && ctx.EdgeDistance(p) >= 1)
            {
                t.Kind = TileKind.Wall;
                t.Surface = Surface.Rock;
                t.Flags = TileFlags.None;
                t.Elevation = 2;
            }
            else t.Elevation = 1; // ramp
        }
    }
}
