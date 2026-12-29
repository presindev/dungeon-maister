using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Interior family: one floor of a single building (tavern, house, shop, manor, tower) surrounded by void.
/// The footprint (rectangle, L or round) is partitioned into rooms sized in proportion to the requested zones;
/// doors prefer to open from public rooms into private ones; the outer wall gets street doors and windows.
/// </summary>
internal static class InteriorLayout
{
    private const int Margin = 3;

    public static void Build(GenContext ctx, int attempt)
    {
        var rng = ctx.Rng;
        var requests = ctx.Requests;
        if (requests.Count == 0) throw new LayoutFailedException("No zones.");
        double factor = ctx.Spec.Size switch { "small" => 0.8, "large" => 1.25, _ => 1.0 };
        factor *= 1 + 0.15 * attempt; // later attempts get more elbow room
        bool round = ctx.Kind.Param("round") > 0 && attempt < 3;
        // The room a building exists for (common room, hall, dining room, shop floor) takes the lion's share of the
        // floor, so it has space for its hearth, its tables and the people in it.
        double Share(ZoneRequest r) => r.Area * (r.Purpose.Key is "tavern_common_room" or "hall" or "dining_room" or "shop_floor" or "throne_room" or "bath" ? 1.8 : 1.0);
        double area = 0;
        foreach (var r in requests) area += Share(r);
        area *= factor;
        int n = requests.Count;
        int cols = (int)Math.Ceiling(Math.Sqrt(n));
        double aspect = 1.1 + rng.NextDouble() * 0.6;
        int bw, bh;
        if (round)
        {
            bw = bh = Math.Clamp((int)Math.Round(Math.Sqrt(area * 1.35)) + cols, 9, 40);
        }
        else
        {
            bw = (int)Math.Round(Math.Sqrt(area * aspect)) + cols - 1;
            bh = (int)Math.Round(area / Math.Max(1.0, Math.Sqrt(area * aspect))) + cols - 1;
            if (rng.Chance(0.25)) (bw, bh) = (bh, bw);
            bw = Math.Clamp(bw, 5, 70);
            bh = Math.Clamp(bh, 5, 56);
        }
        string theme = ctx.Spec.Theme ?? ctx.Kind.Theme;
        Surface wall = theme.Contains("stone") || theme.Contains("tower") ? Surface.Stone : Surface.WoodPlanks;
        int W = bw + 2 + 2 * Margin, H = bh + 2 + 2 * Margin;
        ctx.CreateMap(W, H, TileKind.Void, Surface.None);
        var inner = new Rect(Margin + 1, Margin + 1, bw, bh);
        var outer = inner.Grow(1);

        var firstExit = ctx.Spec.Exits.Count > 0 ? ctx.Spec.Exits[0] : null;
        ctx.ArrivalSide = firstExit != null && firstExit.Side != "" ? firstExit.Side : rng.Pick(new[] { "n", "e", "s", "w" });

        // ---------------------------------------------------------------- partition
        var leaf = new int[W * H];
        Array.Fill(leaf, -1);
        var isWall = new bool[W * H];
        foreach (var c in outer.Cells()) isWall[ctx.I(c)] = !inner.Contains(c);

        void Split(Rect rect, List<int> group)
        {
            if (group.Count == 1)
            {
                foreach (var c in rect.Cells()) leaf[ctx.I(c)] = group[0];
                return;
            }
            // Balanced two-way partition of the requested areas.
            var sorted = group.OrderByDescending(g => Share(requests[g]) + rng.NextDouble()).ToList();
            var a = new List<int>();
            var b = new List<int>();
            double sa = 0, sb = 0;
            foreach (int g in sorted)
            {
                if (sa <= sb) { a.Add(g); sa += Share(requests[g]); }
                else { b.Add(g); sb += Share(requests[g]); }
            }
            if (rng.Chance(0.5)) { (a, b) = (b, a); (sa, sb) = (sb, sa); }
            bool vertical = rect.W > rect.H || (rect.W == rect.H && rng.Chance(0.5));
            int len = vertical ? rect.W : rect.H;
            if (len < 7)
            {
                vertical = !vertical;
                len = vertical ? rect.W : rect.H;
                if (len < 7) throw new LayoutFailedException("Building too small for its rooms.");
            }
            int minA = 3 + (a.Count > 1 ? 1 : 0), minB = 3 + (b.Count > 1 ? 1 : 0);
            int pos = (int)Math.Round((len - 1) * sa / (sa + sb));
            pos = Math.Clamp(pos, minA, len - 1 - minB);
            if (pos < 3 || len - 1 - pos < 3) throw new LayoutFailedException("Building too small for its rooms.");
            Rect ra, rb;
            if (vertical)
            {
                ra = new Rect(rect.X, rect.Y, pos, rect.H);
                rb = new Rect(rect.X + pos + 1, rect.Y, rect.W - pos - 1, rect.H);
                for (int y = rect.Y; y < rect.Bottom; y++) isWall[ctx.I(new GridPos(rect.X + pos, y))] = true;
            }
            else
            {
                ra = new Rect(rect.X, rect.Y, rect.W, pos);
                rb = new Rect(rect.X, rect.Y + pos + 1, rect.W, rect.H - pos - 1);
                for (int x = rect.X; x < rect.Right; x++) isWall[ctx.I(new GridPos(x, rect.Y + pos))] = true;
            }
            Split(ra, a);
            Split(rb, b);
        }
        Split(inner, Enumerable.Range(0, n).ToList());

        // ---------------------------------------------------------------- footprint mask
        var inside = new bool[W * H];
        foreach (var c in outer.Cells()) inside[ctx.I(c)] = true;
        if (round)
        {
            double cx = outer.X + outer.W / 2.0, cy = outer.Y + outer.H / 2.0, rr = outer.W / 2.0;
            foreach (var c in outer.Cells())
            {
                double dx = c.X + 0.5 - cx, dy = c.Y + 0.5 - cy;
                if (dx * dx + dy * dy > rr * rr) inside[ctx.I(c)] = false;
            }
        }
        else if (attempt < 3 && n >= 3 && Math.Min(bw, bh) >= 9 && rng.Chance(0.4))
        {
            // L-shaped footprint: cut one corner block.
            int cw = rng.Range(bw / 4, bw / 2), ch = rng.Range(bh / 4, bh / 2);
            int corner = rng.Next(4);
            foreach (var c in outer.Cells())
            {
                bool inX = corner is 0 or 3 ? c.X < outer.X + cw : c.X >= outer.Right - cw;
                bool inY = corner is 0 or 1 ? c.Y < outer.Y + ch : c.Y >= outer.Bottom - ch;
                if (inX && inY) inside[ctx.I(c)] = false;
            }
        }
        foreach (var c in outer.Cells())
        {
            int i = ctx.I(c);
            if (!inside[i]) continue;
            bool boundary = false;
            foreach (var d in GridPos.Neighbours8)
            {
                var q = c + d;
                if (!ctx.In(q) || !inside[ctx.I(q)]) { boundary = true; break; }
            }
            if (boundary || isWall[i]) ctx.SetWall(c, wall);
        }

        // ---------------------------------------------------------------- rooms → zones
        var cellsOf = new List<GridPos>[n];
        for (int k = 0; k < n; k++) cellsOf[k] = new List<GridPos>();
        foreach (var c in inner.Cells())
        {
            int i = ctx.I(c);
            if (!inside[i] || ctx.Map.Tiles[i].Kind == TileKind.Wall || leaf[i] < 0) continue;
            cellsOf[leaf[i]].Add(c);
        }
        // One-cell-wide slivers left by the footprint mask become solid masonry: every room cell must sit in a 2x2 block.
        for (int k = 0; k < n; k++)
        {
            var set = new HashSet<GridPos>(cellsOf[k]);
            bool InBlock(GridPos c)
            {
                foreach (var o in new[] { new GridPos(0, 0), new GridPos(-1, 0), new GridPos(0, -1), new GridPos(-1, -1) })
                {
                    var b = c + o;
                    if (set.Contains(b) && set.Contains(new GridPos(b.X + 1, b.Y)) && set.Contains(new GridPos(b.X, b.Y + 1)) && set.Contains(new GridPos(b.X + 1, b.Y + 1))) return true;
                }
                return false;
            }
            var thin = cellsOf[k].Where(c => !InBlock(c)).ToList();
            foreach (var c in thin) { ctx.SetWall(c, wall); leaf[ctx.I(c)] = -1; }
            if (thin.Count > 0) cellsOf[k] = cellsOf[k].Where(InBlock).ToList();
        }
        var plans = new ZonePlan[n];
        for (int k = 0; k < n; k++)
        {
            if (cellsOf[k].Count < 6) throw new LayoutFailedException($"Room for '{requests[k].Id}' was clipped away.");
            // Keep only the largest connected part (a mask can split a room).
            var part = LargestPart(ctx, cellsOf[k]);
            if (part.Count < 6) throw new LayoutFailedException($"Room for '{requests[k].Id}' was clipped away.");
            foreach (var c in cellsOf[k])
                if (!part.Contains(c)) { ctx.SetWall(c, wall); leaf[ctx.I(c)] = -1; }
            foreach (var c in part) ctx.SetFloor(c, requests[k].Purpose.Floor, TileFlags.Roofed);
            plans[k] = ctx.AddZone(requests[k], cellsOf[k].Where(part.Contains), enclosed: true);
        }

        // ---------------------------------------------------------------- interior doors
        var candidates = new Dictionary<(int, int), List<(GridPos Cell, bool HorizontalWall)>>();
        foreach (var c in outer.Cells())
        {
            int i = ctx.I(c);
            if (ctx.Map.Tiles[i].Kind != TileKind.Wall) continue;
            foreach (bool horizontalWall in new[] { true, false })
            {
                var p1 = horizontalWall ? new GridPos(c.X, c.Y - 1) : new GridPos(c.X - 1, c.Y);
                var p2 = horizontalWall ? new GridPos(c.X, c.Y + 1) : new GridPos(c.X + 1, c.Y);
                if (!ctx.In(p1) || !ctx.In(p2)) continue;
                int z1 = ctx.T(p1).Kind == TileKind.Floor ? ctx.T(p1).Zone : -1, z2 = ctx.T(p2).Kind == TileKind.Floor ? ctx.T(p2).Zone : -1;
                if (z1 < 0 || z2 < 0 || z1 == z2) continue;
                // Not at the end of a wall run (keeps doors off corners).
                var s1 = horizontalWall ? new GridPos(c.X - 1, c.Y) : new GridPos(c.X, c.Y - 1);
                var s2 = horizontalWall ? new GridPos(c.X + 1, c.Y) : new GridPos(c.X, c.Y + 1);
                if (ctx.KindAt(s1) != TileKind.Wall || ctx.KindAt(s2) != TileKind.Wall) continue;
                var key = (Math.Min(z1, z2), Math.Max(z1, z2));
                if (!candidates.TryGetValue(key, out var list)) candidates[key] = list = new();
                list.Add((c, horizontalWall));
            }
        }
        int root = 0;
        int bestPublic = int.MaxValue;
        for (int k = 0; k < n; k++)
        {
            int score = Privacy(requests[k]) * 1000 - plans[k].Cells.Count;
            if (requests[k].HasTag("locked") || requests[k].HasTag("secret") || requests[k].HasTag("hidden")) score += 50000;
            if (firstExit?.ZoneId == requests[k].Id) score -= 100000;
            if (score < bestPublic) { bestPublic = score; root = k; }
        }
        var connected = new HashSet<int> { plans[root].Index };
        var doorPairs = new List<(int A, int B)>();
        var keys = candidates.Keys.OrderBy(k => k.Item1).ThenBy(k => k.Item2).ToList();
        while (connected.Count < n)
        {
            (int, int)? pick = null;
            double bestW = double.MaxValue;
            foreach (var key in keys)
            {
                bool a = connected.Contains(key.Item1), b = connected.Contains(key.Item2);
                if (a == b) continue;
                int from = a ? key.Item1 : key.Item2, to = a ? key.Item2 : key.Item1;
                var fromReq = ctx.Zones[from].Request;
                var toReq = ctx.Zones[to].Request;
                if ((fromReq.HasTag("secret") || fromReq.HasTag("locked")) && from != plans[root].Index) continue;
                double w = Privacy(fromReq) * 3 + rng.NextDouble() * 2 - Math.Min(candidates[key].Count, 4) * 0.2;
                if (w < bestW) { bestW = w; pick = key; }
            }
            if (pick == null)
            {
                // Remaining rooms only touch locked/secret rooms (or nothing): this partition would gate them by accident.
                throw new LayoutFailedException("A room would only be reachable through a locked or secret room.");
            }
            doorPairs.Add(pick.Value);
            connected.Add(pick.Value.Item1);
            connected.Add(pick.Value.Item2);
        }
        foreach (var key in keys)
        {
            if (doorPairs.Contains(key)) continue;
            var ra = ctx.Zones[key.Item1].Request;
            var rb = ctx.Zones[key.Item2].Request;
            if (ra.HasTag("secret") || ra.HasTag("locked") || rb.HasTag("secret") || rb.HasTag("locked")) continue;
            if (Privacy(ra) + Privacy(rb) <= 4 && rng.Chance(0.3)) doorPairs.Add(key);
        }
        foreach (var key in doorPairs)
        {
            var list = candidates[key];
            var (cell, horizontalWall) = list[list.Count / 2 + rng.Range(-(list.Count - 1) / 4, (list.Count - 1) / 4)];
            var ra = ctx.Zones[key.Item1].Request;
            var rb = ctx.Zones[key.Item2].Request;
            var special = Privacy(ra) >= Privacy(rb) ? ra : rb;
            bool locked = ra.HasTag("locked") || rb.HasTag("locked");
            bool secret = ra.HasTag("secret") || rb.HasTag("secret") || ra.HasTag("hidden") || rb.HasTag("hidden");
            ctx.SetFloor(cell, special.Purpose.Floor, TileFlags.Roofed);
            string kind = special.Purpose.Door is { } dk && dk != "double_door" ? dk : "door";
            bool open = !locked && !secret && Privacy(ra) + Privacy(rb) == 0 && rng.Chance(0.5);
            if (open || ctx.AddDoor(cell, kind, horizontalWall, locked, secret) == null)
            {
                ctx.DoorCell[ctx.I(cell)] = true;
                ctx.MarkKeepAround(cell);
            }
        }

        // ---------------------------------------------------------------- street doors
        var usedCells = new List<GridPos>();
        for (int e = 0; e < ctx.Spec.Exits.Count; e++)
        {
            var ex = ctx.Spec.Exits[e];
            ZonePlan? target = ctx.FindZone(ex.ZoneId) ?? (e == 0 ? plans[root] : null);
            if (ex.Side == "")
            {
                target ??= PickStairsRoom(ctx, plans, ex, rng);
                ExitTools.AddInteriorExit(ctx, ex, target);
                continue;
            }
            var inward = ExitTools.Inward(ex.Side);
            var options = new List<(GridPos Cell, int Zone)>();
            // Straight wall runs first; on round or clipped footprints accept a stepped wall, then any side.
            foreach (int relax in new[] { 0, 1, 2 })
            {
                foreach (var dir in relax < 2 ? new[] { inward } : GridPos.Orthogonal)
                    foreach (var c in outer.Cells())
                    {
                        if (ctx.T(c).Kind != TileKind.Wall) continue;
                        var behind = c + dir;
                        var front = c - dir;
                        if (!ctx.In(behind) || !ctx.In(front)) continue;
                        if (ctx.T(behind).Kind != TileKind.Floor || ctx.T(behind).Zone < 0 || ctx.T(front).Kind != TileKind.Void) continue;
                        var side = new GridPos(dir.Y, dir.X);
                        if (relax == 0 && (ctx.KindAt(c + side) != TileKind.Wall || ctx.KindAt(c - side) != TileKind.Wall)) continue;
                        if (ctx.DoorCell[ctx.I(behind)] || usedCells.Exists(u => u.DistanceTo(c) < 3)) continue;
                        options.Add((c, ctx.T(behind).Zone));
                    }
                if (options.Count > 0)
                {
                    if (relax == 2) ctx.Report.Warn($"Exit '{ex.Id}' could not face side '{ex.Side}'; it was placed on another wall.");
                    break;
                }
            }
            if (options.Count == 0) throw new LayoutFailedException($"No outer wall on side '{ex.Side}' for exit '{ex.Id}'.");
            var preferred = target != null ? options.Where(o => o.Zone == target.Index).ToList() : new();
            if (preferred.Count == 0 && target == null)
                preferred = options.Where(o => Privacy(ctx.Zones[o.Zone].Request) == 0).ToList();
            if (preferred.Count == 0)
                preferred = options.Where(o => !ctx.Zones[o.Zone].Request.HasTag("locked") && !ctx.Zones[o.Zone].Request.HasTag("secret") && !ctx.Zones[o.Zone].Request.HasTag("hidden")).ToList();
            if (preferred.Count == 0) preferred = options;
            var chosen = preferred[preferred.Count / 2 + rng.Range(-(preferred.Count - 1) / 3, (preferred.Count - 1) / 3)].Cell;
            usedCells.Add(chosen);
            // The chosen wall may face another way than requested (relaxed search): find its real inward direction.
            foreach (var dir in new[] { inward }.Concat(GridPos.Orthogonal))
                if (ctx.In(chosen + dir) && ctx.In(chosen - dir) && ctx.T(chosen + dir).Kind == TileKind.Floor && ctx.T(chosen + dir).Zone >= 0 && ctx.T(chosen - dir).Kind == TileKind.Void) { inward = dir; break; }
            ctx.SetFloor(chosen, ctx.Zones[ctx.T(chosen + inward).Zone].Request.Purpose.Floor, TileFlags.Roofed);
            string kind = ex.Kind is "door" or "double_door" or "gate" or "portcullis" or "iron_door" ? (ex.Kind == "double_door" ? "door" : ex.Kind) : "door";
            var door = ctx.AddDoor(chosen, kind, inward.Y != 0, ex.Locked);
            if (door != null) ExitTools.Mark(door, ex);
            else { ctx.DoorCell[ctx.I(chosen)] = true; ctx.MarkKeepAround(chosen); }
            // Doorstep outside.
            var step = chosen - inward;
            var lateral = new GridPos(inward.Y, inward.X);
            var cells = new List<GridPos>();
            foreach (var s in new[] { step, step + lateral, step - lateral })
            {
                if (!ctx.In(s) || ctx.T(s).Kind != TileKind.Void) continue;
                ctx.SetFloor(s, Surface.Cobble);
                ctx.PathCell[ctx.I(s)] = true;
                cells.Add(s);
            }
            ExitTools.AddPlainExit(ctx, ex, cells);
        }
        if (ctx.Map.Exits.Count > 0 && ctx.Map.Exits[0].Cells.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];

        // ---------------------------------------------------------------- windows
        var window = ctx.Catalog.FindObjectKind("window");
        if (window != null)
        {
            int run = rng.Next(3);
            foreach (var c in outer.Cells())
            {
                if (ctx.T(c).Kind != TileKind.Wall) continue;
                foreach (var d in GridPos.Orthogonal)
                {
                    var behind = c + d;
                    var front = c - d;
                    if (!ctx.In(behind) || !ctx.In(front)) continue;
                    if (ctx.T(behind).Kind != TileKind.Floor || ctx.T(behind).Zone < 0 || ctx.T(front).Kind != TileKind.Void) continue;
                    if (ctx.Zones[ctx.T(behind).Zone].Request.Purpose.Key is "cellar" or "vault" or "treasury" or "cell_block") break;
                    if (usedCells.Exists(u => u.DistanceTo(c) < 2)) break;
                    if (++run % 3 != 0) break;
                    if (ctx.CanPlace(window, c, 0)) ctx.PlaceUnchecked(window, c, d.Y != 0 ? 0 : 1);
                    break;
                }
            }
        }

        foreach (var plan in plans)
            if (plan.Request.Purpose.Shapes.Contains("pool")) SinkPool(ctx, plan);
        if (ctx.HasFeature("collapsed_section")) TerrainFeatures.Collapsed(ctx, wall);
        ctx.ConnectComponents(p => ctx.SetFloor(p, ctx.Kind.Floor, TileFlags.Roofed), p => ctx.SetWall(p, wall));
        ctx.RefreshZones();
    }

    /// <summary>
    /// A sunken basin in the middle of a room, with dry floor all the way round: the cells at least two steps from any
    /// wall, trimmed to a rectangle so it reads as built. Waist-deep at the rim, deep in the middle when it is wide enough.
    /// </summary>
    private static void SinkPool(GenContext ctx, ZonePlan plan)
    {
        var room = new HashSet<GridPos>(plan.Cells);
        bool Dry(GridPos c, int walk)
        {
            for (int dy = -walk; dy <= walk; dy++)
                for (int dx = -walk; dx <= walk; dx++)
                    if (!room.Contains(new GridPos(c.X + dx, c.Y + dy))) return false;
            return true;
        }
        foreach (int walk in new[] { 2, 1 })
        {
            Rect? best = null;
            foreach (var c in plan.Cells.OrderBy(c => c.Y).ThenBy(c => c.X))
            {
                int maxW = int.MaxValue;
                for (int h = 1; Dry(new GridPos(c.X, c.Y + h - 1), walk); h++)
                {
                    int w = 0;
                    while (w < maxW && Dry(new GridPos(c.X + w, c.Y + h - 1), walk)) w++;
                    maxW = Math.Min(maxW, w);
                    if (maxW >= 3 && h >= 3 && (best is not { } b || maxW * h > b.W * b.H)) best = new Rect(c.X, c.Y, maxW, h);
                }
            }
            if (best is not { } pool) continue;
            // A pool is built to a size people bathe in: a long hall gets two with a walkway between, never a lake.
            const int MaxLong = 7, MaxShort = 5;
            bool wide = pool.W >= pool.H;
            int len = wide ? pool.W : pool.H, across = Math.Min(wide ? pool.H : pool.W, MaxShort);
            int count = len >= 2 * 4 + 2 ? 2 : 1;
            int each = Math.Min((len - 2 * (count - 1)) / count, MaxLong);
            int used = each * count + 2 * (count - 1), start = (len - used) / 2, side = ((wide ? pool.H : pool.W) - across) / 2;
            for (int n = 0; n < count; n++)
            {
                int a = start + n * (each + 2);
                var basin = wide ? new Rect(pool.X + a, pool.Y + side, each, across) : new Rect(pool.X + side, pool.Y + a, across, each);
                foreach (var c in basin.Cells())
                    ctx.SetWater(c, deep: across >= 4 && basin.Grow(-1).Contains(c));
            }
            return;
        }
        ctx.Report.Warn($"The pool of '{plan.Request.Id}' did not fit its room.");
    }

    /// <summary>0 = public room you may walk through, higher = more private.</summary>
    private static int Privacy(ZoneRequest r) => r.Purpose.Key switch
    {
        "tavern_common_room" or "hall" or "entrance" or "shop_floor" or "corridor" or "room" or "house" or "dining_room" or "throne_room" or "bath" => 0,
        "kitchen" or "storage" or "workshop" or "cellar" or "smithy" or "library" or "shrine" or "guard_post" or "barracks" or "stable" => 2,
        _ => 5,
    };

    private static ZonePlan PickStairsRoom(GenContext ctx, ZonePlan[] plans, ExitSpec ex, Rng rng)
    {
        string[] prefer = ex.Kind is "stairs_down" or "trapdoor" ? new[] { "cellar", "kitchen", "storage", "hall" } : new[] { "hall", "tavern_common_room", "entrance", "corridor" };
        foreach (string key in prefer)
            foreach (var p in plans)
                if (p.Request.Purpose.Key == key && !ctx.Map.Exits.Exists(e => e.Cells.Count > 0 && ctx.ZoneOf(e.Cells[0]) == p)) return p;
        return plans[rng.Next(plans.Length)];
    }

    private static HashSet<GridPos> LargestPart(GenContext ctx, List<GridPos> cells)
    {
        var all = new HashSet<GridPos>(cells);
        var seen = new HashSet<GridPos>();
        HashSet<GridPos> best = new();
        foreach (var start in cells)
        {
            if (seen.Contains(start)) continue;
            var part = new HashSet<GridPos>();
            var stack = new Stack<GridPos>();
            stack.Push(start);
            seen.Add(start);
            while (stack.Count > 0)
            {
                var p = stack.Pop();
                part.Add(p);
                foreach (var d in GridPos.Orthogonal)
                {
                    var q = p + d;
                    if (all.Contains(q) && seen.Add(q)) stack.Push(q);
                }
            }
            if (part.Count > best.Count) best = part;
        }
        return best;
    }
}
