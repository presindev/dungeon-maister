using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Village family: a road network between the exits, a square at its heart, building plots along the roads
/// (walled, roofed rooms with a door facing the street and windows), fenced yards and fields, trees at the edges.
/// </summary>
internal static class VillageLayout
{
    private static readonly HashSet<string> Fenced = new() { "garden", "farmyard", "graveyard", "stable" };
    private static readonly HashSet<string> Squares = new() { "well_square", "market" };

    public static void Build(GenContext ctx, int width, int height)
    {
        var rng = ctx.Rng;
        ctx.CreateMap(width, height, TileKind.Floor, Surface.Grass);
        int W = width, H = height;
        string theme = ctx.Spec.Theme ?? ctx.Kind.Theme;
        Surface wall = theme.Contains("stone") ? Surface.Stone : Surface.WoodPlanks;
        Surface road = theme.Contains("frontier") || theme.Contains("fishing") ? Surface.Dirt : Surface.Cobble;

        var firstExit = ctx.Spec.Exits.Count > 0 ? ctx.Spec.Exits[0] : null;
        ctx.ArrivalSide = firstExit != null && firstExit.Side != "" ? firstExit.Side : rng.Pick(new[] { "n", "e", "s", "w" });
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            if (ctx.Noise2.At(p.X + 80, p.Y + 80, 6) > 0.63) ctx.Map.Tiles[i].Surface = Surface.TallGrass;
        }

        // ---------------------------------------------------------------- water first, so plots avoid it
        var banks = Landmarks.TwoBanks(ctx) ? Landmarks.River(ctx, null) : null;
        bool river = ctx.HasFeature("river") && banks == null;
        if (river) OutdoorTools.Watercourse(ctx, true);
        if (banks == null && (ctx.HasFeature("stream") || ctx.HasFeature("bridge") && !river)) OutdoorTools.Watercourse(ctx, false);
        string? shore = ctx.HasFeature("lake_shore") || ctx.HasFeature("harbour") ? Landmarks.Shore(ctx, 0.14, 3, banks) : null;

        // ---------------------------------------------------------------- roads
        var takenExits = new List<GridPos>();
        var starts = new List<(ExitSpec Ex, GridPos Inner)>();
        var interiorExits = new List<ExitSpec>();
        foreach (var ex in ctx.Spec.Exits)
        {
            if (ex.Side == "") { interiorExits.Add(ex); continue; }
            starts.Add((ex, OutdoorTools.OpenEdgeExit(ctx, ex, takenExits, road, 2)));
        }
        GridPos centre = new(W / 2 + rng.Range(-2, 2), H / 2 + rng.Range(-2, 2));
        if (shore != null)   // the middle of the land, not of the map, and room for the waterfront
        {
            int inland = ctx.HasFeature("harbour") ? 5 : 2;
            centre += shore switch { "n" => new GridPos(0, inland), "s" => new GridPos(0, -inland), "w" => new GridPos(inland, 0), _ => new GridPos(-inland, 0) };
            centre = new GridPos(Math.Clamp(centre.X, 7, W - 8), Math.Clamp(centre.Y, 7, H - 8));
        }
        // With a river through the village its middle is the middle of the near bank; what is told to be over there has its own.
        if (banks != null) centre = MidBank(false);
        GridPos MidBank(bool far)
        {
            bool low = far == banks!.FarIsLow;
            int across = banks.Horizontal ? H : W, over = low ? (banks.Row - banks.Half) / 2 : (banks.Row + banks.Half + across) / 2;
            return banks.At(Math.Clamp(banks.Cross + rng.Range(-3, 3), 7, (banks.Horizontal ? W : H) - 8), over);
        }
        if (starts.Count >= 2)
        {
            // Main street through (or near) the centre.
            OutdoorTools.Path(ctx, starts[0].Inner, p => p.DistanceTo(centre) <= 1, centre, road, 2, wander: 1.2);
            OutdoorTools.Path(ctx, starts[1].Inner, p => ctx.PathCell[ctx.I(p)] && p.DistanceTo(starts[1].Inner) > 3, centre, road, 2, wander: 1.2);
            for (int n = 2; n < starts.Count; n++)
            {
                var s = starts[n].Inner;
                OutdoorTools.Path(ctx, s, p => ctx.PathCell[ctx.I(p)] && p.DistanceTo(s) > 3, centre, road, 2, wander: 1.2);
            }
        }
        else
        {
            GridPos from = starts.Count == 1 ? starts[0].Inner : new GridPos(4, H / 2);
            GridPos far = ctx.ArrivalSide switch
            {
                "n" => new GridPos(centre.X + rng.Range(-4, 4), H - 6),
                "s" => new GridPos(centre.X + rng.Range(-4, 4), 5),
                "w" => new GridPos(W - 6, centre.Y + rng.Range(-3, 3)),
                _ => new GridPos(5, centre.Y + rng.Range(-3, 3)),
            };
            OutdoorTools.Path(ctx, from, p => p.DistanceTo(centre) <= 1, centre, road, 2, wander: 1.2);
            OutdoorTools.Path(ctx, centre, p => p.DistanceTo(far) <= 1, far, road, 2, wander: 1.2);
        }
        // A side lane gives more frontage on bigger maps.
        if (W >= 32)
        {
            bool mainHorizontal = ctx.ArrivalSide is "w" or "e";
            GridPos a = mainHorizontal ? new GridPos(centre.X + rng.Range(-6, 6), 5) : new GridPos(5, centre.Y + rng.Range(-5, 5));
            GridPos b = mainHorizontal ? new GridPos(centre.X + rng.Range(-6, 6), H - 6) : new GridPos(W - 6, centre.Y + rng.Range(-5, 5));
            foreach (var end in rng.Chance(0.6) ? new[] { a, b } : new[] { rng.Chance(0.5) ? a : b })
            {
                if (ctx.KindAt(end) is TileKind.ShallowWater or TileKind.DeepWater) continue;   // a lane ends on dry land
                    OutdoorTools.Path(ctx, end, p => ctx.PathCell[ctx.I(p)] && p.DistanceTo(end) > 3, centre, Surface.Dirt, 1, wander: 1.5);
            }
        }
        if (banks != null) Landmarks.FallenBridge(ctx, banks);
        OutdoorTools.Crossings(ctx, true);
        if (ctx.Map.Exits.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];

        // ---------------------------------------------------------------- square
        var taken = new List<Rect>();
        var plans = new Dictionary<ZoneRequest, ZonePlan>();
        var squareReq = ctx.Requests.Find(r => Squares.Contains(r.Purpose.Key));
        GridPos hub = centre;
        if (squareReq != null)
        {
            int w = Math.Min(squareReq.W, W - 10), h = Math.Min(squareReq.H, H - 10);
            var middle = banks != null && banks.Far.Contains(squareReq) ? MidBank(true) : centre;
            var r = new Rect(Math.Clamp(middle.X - w / 2, 4, W - 4 - w), Math.Clamp(middle.Y - h / 2, 4, H - 4 - h), w, h);
            var cells = new List<GridPos>();
            foreach (var c in r.Cells())
            {
                ref Tile t = ref ctx.T(c);
                if (t.Kind != TileKind.Floor || banks != null && banks.OnFar(c) != banks.Far.Contains(squareReq)) continue;
                if (t.Surface != Surface.Bridge) t.Surface = squareReq.Purpose.Floor;
                cells.Add(c);
            }
            if (cells.Count >= 9)
            {
                plans[squareReq] = ctx.AddZone(squareReq, cells, enclosed: false);
                taken.Add(r);
                hub = r.Center;
            }
        }

        // ---------------------------------------------------------------- plots
        int[] roadDist = RoadDistance(ctx);
        // A cottage or two by each way in, so that whoever arrives sees the village and not an empty field.
        var gate = new Dictionary<ZoneRequest, GridPos>();
        if (ctx.Catalog.FindZonePurpose("house") is { } cottage)
        {
            int gn = 1;
            foreach (var (_, inner) in starts.Take(3))
                for (int k = 0; k < 2 && gate.Count < 4; k++)
                {
                    string id = $"gate_cottage_{gn++}";
                    if (ctx.Requests.Exists(r => r.Id == id) || ctx.Spec.Zones.Exists(z => z.Id == id)) continue;
                    var req = new ZoneRequest { Id = id, Name = "Cottage", Description = cottage.Description, Purpose = cottage, Filler = true, W = 3 + (k ^ gn) % 2, H = 3 };
                    ctx.Requests.Add(req);
                    gate[req] = inner;
                }
        }
        var order = new List<ZoneRequest>();
        order.AddRange(ctx.Requests.Where(r => !plans.ContainsKey(r) && !r.Filler).OrderBy(r => shore != null && r.Purpose.Key == "dock" ? 0 : 1).ThenByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => !plans.ContainsKey(r) && r.Filler));
        var buildings = new List<(ZoneRequest Req, Rect Outer)>();
        var yards = new List<(ZoneRequest Req, Rect Area)>();
        foreach (var req in order)
        {
            bool building = req.Purpose.Setting != "outdoor";
            int w = Math.Min(req.W, W - 10), h = Math.Min(req.H, H - 10);
            Rect? site = null;
            int maxRoad = 3;
            bool atWater = shore != null && req.Purpose.Key == "dock";
            if (atWater) maxRoad = 1000;
            while (site == null)
            {
                int ow = building ? w + 2 : w, oh = building ? h + 2 : h;
                if (gate.TryGetValue(req, out var gp))
                {
                    // Gate cottages take the free plot nearest the way in (searched exhaustively: a random probe misses too often).
                    int bestD = int.MaxValue;
                    for (int yy = gp.Y - 9; yy <= gp.Y + 9; yy++)
                        for (int xx = gp.X - 9; xx <= gp.X + 9; xx++)
                        {
                            if (xx < 2 || yy < 2 || xx + ow > W - 2 || yy + oh > H - 2) continue;
                            var r = new Rect(xx, yy, ow, oh);
                            int d = r.Center.DistanceTo(gp);
                            if (d < 3 || d >= bestD) continue;
                            bool ok = true;
                            foreach (var o in taken) if (o.Grow(1).Overlaps(r)) { ok = false; break; }
                            if (!ok) continue;
                            // The cottage may front the road or back onto the tree line; only its own plot must be open ground.
                            foreach (var c in r.Grow(1).Cells())
                            {
                                if (!ctx.In(c)) { ok = false; break; }
                                int i = ctx.I(c);
                                ref Tile t = ref ctx.Map.Tiles[i];
                                if (t.Zone >= 0) { ok = false; break; }
                                if (r.Contains(c) && (t.Kind != TileKind.Floor || ctx.PathCell[i] || ctx.Keep[i])) { ok = false; break; }
                            }
                            if (!ok) continue;
                            bestD = d; site = r;
                        }
                    break;
                }
                bool edgeLover = req.Purpose.Key is "farmyard" or "graveyard";
                site = OutdoorTools.PickSite(ctx, ow, oh, taken, building ? 2 : 2, 3, r =>
                {
                    double s = -Nearest(roadDist, ctx, r) * 2.0;
                    if (atWater) return s * 0.2 - Landmarks.Out(ctx, shore!, r.Center) * 3.0 + rng.NextDouble();
                    if (gate.TryGetValue(req, out var g)) return s - r.Center.ManhattanTo(g) * 1.5 + rng.NextDouble();
                    s += (edgeLover ? 0.25 : -0.25) * r.Center.ManhattanTo(hub);
                    return s + rng.NextDouble() * 3;
                }, r =>
                {
                    foreach (var c in r.Grow(1).Cells())
                    {
                        if (!ctx.In(c)) return false;
                        int i = ctx.I(c);
                        ref Tile t = ref ctx.Map.Tiles[i];
                        if (t.Kind != TileKind.Floor || t.Zone >= 0 || ctx.PathCell[i] || ctx.Keep[i]) return false;
                    }
                    if (banks != null && !req.Filler && banks.OnFar(r.Center) != banks.Far.Contains(req)) return false;
                    int d = Nearest(roadDist, ctx, r);
                    if (gate.TryGetValue(req, out var g) && (r.Center.DistanceTo(g) < 4 || r.Center.DistanceTo(g) > 11)) return false;
                    return d <= maxRoad;
                }, atWater ? 1500 : banks != null ? 300 : 60);
                if (site != null) break;
                if (maxRoad < 100 && (w <= req.Purpose.MinSize[0] || h <= req.Purpose.MinSize[1])) { maxRoad = maxRoad < 8 ? 8 : 1000; w = Math.Min(req.W, W - 10); h = Math.Min(req.H, H - 10); continue; }
                if (w <= 3 && h <= 3) break;
                if (w >= h && w > 3) w--; else if (h > 3) h--; else w--;
            }
            if (site == null)
            {
                if (req.Filler) continue;
                throw new LayoutFailedException($"No plot for zone '{req.Id}'.");
            }
            taken.Add(site.Value);
            if (building) buildings.Add((req, site.Value));
            else yards.Add((req, site.Value));
        }

        // Buildings: walls, roofed floor, zone.
        var doorJobs = new List<(ZoneRequest Req, Rect Outer)>();
        foreach (var req in ctx.Requests)
        {
            int bi = buildings.FindIndex(b => b.Req == req);
            if (bi >= 0)
            {
                var outer = buildings[bi].Outer;
                var cells = new List<GridPos>();
                foreach (var c in outer.Cells())
                {
                    bool edge = c.X == outer.X || c.Y == outer.Y || c.X == outer.Right - 1 || c.Y == outer.Bottom - 1;
                    if (edge) ctx.SetWall(c, wall);
                    else { ctx.SetFloor(c, req.Purpose.Floor, TileFlags.Roofed); cells.Add(c); }
                }
                plans[req] = ctx.AddZone(req, cells, enclosed: true);
                doorJobs.Add((req, outer));
                continue;
            }
            int yi = yards.FindIndex(y => y.Req == req);
            if (yi >= 0)
            {
                var area = yards[yi].Area;
                var cells = area.Cells().Where(c => ctx.T(c).Kind == TileKind.Floor).ToList();
                foreach (var c in cells) ctx.T(c).Surface = req.Purpose.Floor;
                plans[req] = ctx.AddZone(req, cells, enclosed: false);
            }
        }

        // Doors face the street; a footpath links each door to the road.
        foreach (var (req, outer) in doorJobs)
        {
            GridPos? best = null, bestOut = null;
            double bestScore = double.MaxValue;
            bool horizontalWall = false;
            foreach (var c in outer.Cells())
            {
                bool top = c.Y == outer.Y, bottom = c.Y == outer.Bottom - 1, left = c.X == outer.X, right = c.X == outer.Right - 1;
                int edges = (top ? 1 : 0) + (bottom ? 1 : 0) + (left ? 1 : 0) + (right ? 1 : 0);
                if (edges != 1) continue;
                GridPos outward = top ? new(0, -1) : bottom ? new(0, 1) : left ? new(-1, 0) : new(1, 0);
                var o = c + outward;
                if (!ctx.Interior(o) || ctx.T(o).Kind != TileKind.Floor) continue;
                double score = roadDist[ctx.I(o)] + rng.NextDouble() * 1.5;
                if (score < bestScore) { bestScore = score; best = c; bestOut = o; horizontalWall = top || bottom; }
            }
            if (best == null) throw new LayoutFailedException($"Building '{req.Id}' has no place for a door.");
            ctx.SetFloor(best.Value, req.Purpose.Floor, TileFlags.Roofed);
            bool locked = req.HasTag("locked");
            string doorKind = req.Purpose.Door is { } dk && dk != "double_door" && dk != "portcullis" ? dk : "door";
            if (ctx.AddDoor(best.Value, doorKind, horizontalWall, locked, req.HasTag("secret")) == null)
            {
                ctx.DoorCell[ctx.I(best.Value)] = true;
                ctx.MarkKeepAround(best.Value);
            }
            var start = bestOut!.Value;
            ctx.Keep[ctx.I(start)] = true;
            if (!ctx.PathCell[ctx.I(start)])
                OutdoorTools.Path(ctx, start, p => ctx.PathCell[ctx.I(p)] && p != start, null, Surface.Dirt, 1, wander: 0.6);
            // Windows.
            var window = ctx.Catalog.FindObjectKind("window");
            if (window != null)
            {
                int n = 0;
                foreach (var c in outer.Cells())
                {
                    bool top = c.Y == outer.Y, bottom = c.Y == outer.Bottom - 1, left = c.X == outer.X, right = c.X == outer.Right - 1;
                    if ((top ? 1 : 0) + (bottom ? 1 : 0) + (left ? 1 : 0) + (right ? 1 : 0) != 1) continue;
                    if (c.DistanceTo(best.Value) < 2 || ctx.T(c).Kind != TileKind.Wall) continue;
                    int along = top || bottom ? c.X - outer.X : c.Y - outer.Y;
                    if (along % 3 != 2 || !rng.Chance(0.7)) continue;
                    if (ctx.CanPlace(window, c, 0)) { ctx.PlaceUnchecked(window, c, top || bottom ? 0 : 1); n++; }
                }
            }
        }

        // Yards: fences with a gap towards the road.
        var fence = ctx.Catalog.FindObjectKind("fence");
        foreach (var (req, area) in yards)
        {
            if (fence == null || !(Fenced.Contains(req.Purpose.Key) || ctx.HasFeature("fences"))) continue;
            var ringRect = area.Grow(1);
            GridPos? gap = null;
            int gapScore = int.MaxValue;
            foreach (var c in ringRect.Cells())
            {
                bool perimeter = c.X == ringRect.X || c.Y == ringRect.Y || c.X == ringRect.Right - 1 || c.Y == ringRect.Bottom - 1;
                bool corner = (c.X == ringRect.X || c.X == ringRect.Right - 1) && (c.Y == ringRect.Y || c.Y == ringRect.Bottom - 1);
                if (!perimeter || corner || !ctx.Interior(c)) continue;
                if (roadDist[ctx.I(c)] < gapScore) { gapScore = roadDist[ctx.I(c)]; gap = c; }
            }
            foreach (var c in ringRect.Cells())
            {
                bool perimeter = c.X == ringRect.X || c.Y == ringRect.Y || c.X == ringRect.Right - 1 || c.Y == ringRect.Bottom - 1;
                if (!perimeter || !ctx.Interior(c)) continue;
                if (gap != null && c.DistanceTo(gap.Value) <= 0) continue;
                int i = ctx.I(c);
                if (ctx.Map.Tiles[i].Kind != TileKind.Floor || ctx.PathCell[i] || ctx.Keep[i] || ctx.Blocked[i] || ctx.Map.Tiles[i].Zone >= 0) continue;
                ctx.PlaceUnchecked(fence, c, c.Y == ringRect.Y || c.Y == ringRect.Bottom - 1 ? 0 : 1);
            }
            if (gap != null)
            {
                ctx.Keep[ctx.I(gap.Value)] = true;
                var g = gap.Value;
                if (!ctx.PathCell[ctx.I(g)])
                    OutdoorTools.Path(ctx, g, p => ctx.PathCell[ctx.I(p)] && p != g, null, Surface.Dirt, 1, wander: 0.6);
            }
        }

        foreach (var ex in interiorExits)
        {
            var z = ctx.FindZone(ex.ZoneId) ?? (plans.Count > 0 ? ctx.Zones[rng.Next(ctx.Zones.Count)] : null);
            if (z == null) throw new LayoutFailedException("No zone for an interior exit.");
            ExitTools.AddInteriorExit(ctx, ex, z);
        }
        if (ctx.Arrival == null && ctx.Map.Exits.Count > 0 && ctx.Map.Exits[0].Cells.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];
        if (ctx.Zones.Count == 0) throw new LayoutFailedException("No zones could be placed.");

        if (shore != null && ctx.HasFeature("harbour")) Landmarks.Harbour(ctx, shore);
        if (ctx.HasFeature("pond") && !OutdoorTools.Pond(ctx, rng.Range(2, 3))) ctx.Report.Warn("No room for the pond.");
        if (ctx.HasFeature("palisade") && taken.Count > 0)
        {
            int x0 = taken.Min(r => r.X), y0 = taken.Min(r => r.Y), x1 = taken.Max(r => r.Right), y1 = taken.Max(r => r.Bottom);
            var around = new Rect(Math.Max(2, x0 - 2), Math.Max(2, y0 - 2), 0, 0);
            around = new Rect(around.X, around.Y, Math.Min(W - 3, x1 + 2) - around.X, Math.Min(H - 3, y1 + 2) - around.Y);
            OutdoorTools.Palisade(ctx, around);
        }
        OutdoorTools.BorderThicket(ctx, 1.0, 2.0);
        double density = ctx.Kind.Param("tree_density", 0.2);
        double low = 0.68 - density * 0.3;
        OutdoorTools.ScatterTrees(ctx, low, low + 0.14, thickets: false);
        OutdoorTools.DressWater(ctx);

        ctx.ConnectComponents(p => ctx.SetFloor(p, Surface.Grass), p =>
        {
            ref Tile t = ref ctx.T(p);
            t.Kind = TileKind.Wall;
            t.Surface = Surface.Leaves;
            t.Flags = TileFlags.None;
            t.Zone = -1;
        });
        ctx.RefreshZones();
    }

    private static int[] RoadDistance(GenContext ctx)
    {
        var dist = new int[ctx.W * ctx.H];
        Array.Fill(dist, 9999);
        var queue = new Queue<int>();
        for (int i = 0; i < dist.Length; i++)
            if (ctx.PathCell[i]) { dist[i] = 0; queue.Enqueue(i); }
        while (queue.Count > 0)
        {
            int c = queue.Dequeue();
            var p = ctx.P(c);
            foreach (var d in GridPos.Orthogonal)
            {
                var n = p + d;
                if (!ctx.In(n)) continue;
                int ni = ctx.I(n);
                if (dist[ni] <= dist[c] + 1) continue;
                dist[ni] = dist[c] + 1;
                queue.Enqueue(ni);
            }
        }
        return dist;
    }

    private static int Nearest(int[] roadDist, GenContext ctx, Rect r)
    {
        int best = int.MaxValue;
        foreach (var c in r.Cells())
            if (ctx.In(c)) best = Math.Min(best, roadDist[ctx.I(c)]);
        return best;
    }
}
