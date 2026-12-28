using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Rooms-and-corridors family (dungeon, crypt, temple, sewer, mine; also the skeleton of ruins): packed rooms of
/// varied shapes, a spanning tree plus loop connections, routed corridors that merge with each other, doors,
/// dead-end alcoves, and the entrance → goal ordering (far zones are placed far from the arrival room).
/// </summary>
internal static class RoomsLayout
{
    private sealed class Room
    {
        public ZoneRequest Req = null!;
        public Rect R;
        public bool[] Mask = Array.Empty<bool>();
        public string Shape = "rect";
        public List<Door> Doors = new();
        public ZonePlan? Plan;
        public bool Restricted => Req.HasTag("secret") || Req.HasTag("locked") || Req.HasTag("hidden");
        public bool Has(GridPos p) => R.Contains(p) && Mask[(p.Y - R.Y) * R.W + (p.X - R.X)];
    }

    private sealed class Door
    {
        public List<GridPos> Cells = new();
        public GridPos Out;
        public bool HorizontalWall;
        public bool Open;
    }

    public static void Build(GenContext ctx, int width, int height)
    {
        var rng = ctx.Rng;
        bool ruin = ctx.Family == "ruin";
        bool rough = ctx.Kind.Param("rough") > 0;
        bool winding = ctx.Kind.Param("winding") > 0;
        bool wet = ctx.Kind.Param("wet_corridors") > 0;
        bool wideAll = ctx.Kind.Param("wide_corridors") > 0;
        Surface corridorFloor = ctx.Kind.Floor;
        Surface wallSurface = ctx.Kind.Floor == Surface.Rock ? Surface.Rock : Surface.Stone;
        ctx.CreateMap(width, height, TileKind.Wall, wallSurface);
        int W = width, H = height;

        var firstExit = ctx.Spec.Exits.Count > 0 ? ctx.Spec.Exits[0] : null;
        ctx.ArrivalSide = firstExit != null && firstExit.Side != "" ? firstExit.Side : rng.Pick(new[] { "n", "e", "s", "w" });

        // ---------------------------------------------------------------- order and place rooms
        var entranceReq = ctx.Requests.Find(r => firstExit?.ZoneId != null && r.Id == firstExit.ZoneId)
                          ?? ctx.Requests.Find(r => r.Purpose.Key == "entrance" && !r.HasTag("secret") && !r.HasTag("locked") && !r.HasTag("hidden"))
                          ?? ctx.Requests.Find(r => !r.Far && !r.Filler && !r.HasTag("secret") && !r.HasTag("locked") && !r.HasTag("hidden"))
                          ?? ctx.Requests.Find(r => !r.HasTag("secret") && !r.HasTag("locked") && !r.HasTag("hidden"))
                          ?? ctx.Requests[0];
        var order = new List<ZoneRequest> { entranceReq };
        order.AddRange(ctx.Requests.Where(r => r != entranceReq && r.Far).OrderByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => r != entranceReq && !r.Far && !r.Filler).OrderByDescending(r => r.Area));
        order.AddRange(ctx.Requests.Where(r => r != entranceReq && !r.Far && r.Filler));

        var rooms = new List<Room>();
        Room? entrance = null;
        foreach (var req in order)
        {
            int w = Math.Min(req.W, W - 5), h = Math.Min(req.H, H - 5);
            Rect? placed = null;
            while (placed == null)
            {
                double bestScore = double.MinValue;
                // Random sampling first; if nothing fits, an exhaustive scan (tight maps have few legal spots).
                int spanX = W - 3 - w, spanY = H - 3 - h;
                int scan = spanX >= 0 && spanY >= 0 ? (spanX + 1) * (spanY + 1) : 0;
                for (int t = 0; t < 60 + scan; t++)
                {
                    if (W - 2 - w < 2 || H - 2 - h < 2) break;
                    if (t >= 60 && placed != null) break;
                    var r = t < 60
                        ? new Rect(rng.Range(2, W - 2 - w), rng.Range(2, H - 2 - h), w, h)
                        : new Rect(2 + (t - 60) % (spanX + 1), 2 + (t - 60) / (spanX + 1), w, h);
                    bool ok = true;
                    foreach (var o in rooms)
                        if (o.R.Grow(3).Overlaps(r)) { ok = false; break; }
                    if (!ok) continue;
                    double score;
                    if (entrance == null)
                        score = -SideDistance(r, ctx.ArrivalSide, W, H) * 4 + rng.NextDouble() * 3;
                    else if (req.Far)
                        score = r.Center.ManhattanTo(entrance.R.Center) + rng.NextDouble() * 4;
                    else
                    {
                        // Mild pull towards existing rooms keeps the complex coherent without making it a grid.
                        int nearest = int.MaxValue;
                        foreach (var o in rooms) nearest = Math.Min(nearest, r.Center.ManhattanTo(o.R.Center));
                        score = -nearest * 0.15 + rng.NextDouble() * 6;
                        // Ordinary rooms stay nearer the entrance than the goal rooms.
                        int farLimit = int.MaxValue;
                        foreach (var o in rooms) if (o.Req.Far) farLimit = Math.Min(farLimit, o.R.Center.ManhattanTo(entrance.R.Center));
                        if (farLimit != int.MaxValue) score -= Math.Max(0, r.Center.ManhattanTo(entrance.R.Center) - farLimit + 4) * 1.5;
                    }
                    if (score > bestScore) { bestScore = score; placed = r; }
                }
                if (placed != null) break;
                if (w <= 3 && h <= 3) break;
                if (w >= h && w > 3) w--; else if (h > 3) h--; else w--;
            }
            if (placed == null)
            {
                if (req.Filler) continue;
                throw new LayoutFailedException($"No space for zone '{req.Id}'.");
            }
            if (!req.Filler && (placed.Value.W < req.W || placed.Value.H < req.H))
                ctx.Report.Warn($"Zone '{req.Id}' was shrunk to {placed.Value.W}x{placed.Value.H} to fit.");
            var room = new Room { Req = req, R = placed.Value };
            rooms.Add(room);
            entrance ??= room;
        }
        if (rooms.Count == 1 && ctx.Requests.Count == 1)
        {
            // A lone room is legal; nothing to connect.
        }

        // ---------------------------------------------------------------- shapes
        foreach (var room in rooms)
        {
            room.Shape = ChooseShape(ctx, room, rough);
            room.Mask = ShapeMask(room.Shape, room.R.W, room.R.H, rng);
        }

        var ring = new bool[W * H];   // room interiors and their wall ring: corridors stay out
        var owner = new int[W * H];
        Array.Fill(owner, -1);
        for (int k = 0; k < rooms.Count; k++)
            foreach (var c in rooms[k].R.Grow(1).Cells())
                if (ctx.In(c)) { ring[ctx.I(c)] = true; if (rooms[k].R.Contains(c)) owner[ctx.I(c)] = k; }

        // Carve room floors and register zones (rooms keep the order of placement; zone index = order of spec where possible).
        foreach (var req in ctx.Requests)
        {
            var room = rooms.Find(r => r.Req == req);
            if (room == null) continue;
            Surface floor = RoomFloor(ctx, req);
            var cells = new List<GridPos>();
            foreach (var c in room.R.Cells())
                if (room.Has(c)) { ctx.SetFloor(c, floor); cells.Add(c); }
            room.Plan = ctx.AddZone(req, cells, enclosed: true);
            if (room.Shape == "pool") CarveBasin(ctx, room.R);
        }

        bool Eligible(GridPos p) => ctx.Interior(p) && !ring[ctx.I(p)];
        var corridor = new bool[W * H];
        var lane2 = new bool[W * H];

        // ---------------------------------------------------------------- connection graph
        var edges = new List<(int A, int B, bool Wide)>();
        var open = Enumerable.Range(0, rooms.Count).Where(i => !rooms[i].Restricted).ToList();
        if (open.Count == 0) open = Enumerable.Range(0, rooms.Count).ToList();
        var inTree = new List<int> { open[0] };
        var rest = open.Skip(1).ToList();
        while (rest.Count > 0)
        {
            int bestA = -1, bestB = -1, bestD = int.MaxValue;
            foreach (int a in inTree)
                foreach (int b in rest)
                {
                    int d = RectGap(rooms[a].R, rooms[b].R);
                    if (d < bestD) { bestD = d; bestA = a; bestB = b; }
                }
            edges.Add((bestA, bestB, false));
            inTree.Add(bestB);
            rest.Remove(bestB);
        }
        // Loops: connect some near neighbours that the tree left apart.
        int extra = Math.Max(1, open.Count / 3);
        var pairs = new List<(int A, int B, int D)>();
        for (int i = 0; i < open.Count; i++)
            for (int j = i + 1; j < open.Count; j++)
            {
                int a = open[i], b = open[j];
                if (edges.Exists(e => (e.A == a && e.B == b) || (e.A == b && e.B == a))) continue;
                pairs.Add((a, b, RectGap(rooms[a].R, rooms[b].R)));
            }
        pairs.Sort((x, y) => x.D != y.D ? x.D.CompareTo(y.D) : x.A != y.A ? x.A.CompareTo(y.A) : x.B.CompareTo(y.B));
        foreach (var pr in pairs)
        {
            if (extra <= 0) break;
            if (pr.D > Math.Max(W, H) / 2) break;
            if (!rng.Chance(0.55)) continue;
            edges.Add((pr.A, pr.B, false));
            extra--;
        }
        // Restricted rooms (locked / secret) hang off the nearest open room by a single door.
        for (int i = 0; i < rooms.Count; i++)
        {
            if (open.Contains(i)) continue;
            int best = -1, bestD = int.MaxValue;
            foreach (int a in open)
            {
                int d = RectGap(rooms[a].R, rooms[i].R);
                if (d < bestD) { bestD = d; best = a; }
            }
            if (best >= 0) edges.Add((best, i, false));
        }

        // ---------------------------------------------------------------- doors and corridors
        Door? MakeDoor(Room room, GridPos toward, bool allowReuse = true)
        {
            Door? best = null;
            double bestScore = double.MaxValue;
            for (int side = 0; side < 4; side++)
            {
                var inward = GridPos.Orthogonal[(side + 2) % 4]; // side 0 = north wall: inward points south
                var along = side % 2 == 0 ? new GridPos(1, 0) : new GridPos(0, 1);
                int len = side % 2 == 0 ? room.R.W : room.R.H;
                for (int k = 0; k < len; k++)
                {
                    GridPos c = side switch
                    {
                        0 => new GridPos(room.R.X + k, room.R.Y - 1),
                        1 => new GridPos(room.R.Right, room.R.Y + k),
                        2 => new GridPos(room.R.X + k, room.R.Bottom),
                        _ => new GridPos(room.R.X - 1, room.R.Y + k),
                    };
                    var inner = c + inward;
                    var outer = c - inward;
                    if (!room.Has(inner) || !ctx.T(inner).Walkable || !Eligible(outer)) continue;
                    bool clash = false;
                    foreach (var d in room.Doors)
                        foreach (var dc in d.Cells)
                            if (dc.DistanceTo(c) <= 1) clash = true;
                    if (clash) continue;
                    double score = outer.ManhattanTo(toward) + rng.NextDouble() * 2.5;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = new Door { Out = outer, HorizontalWall = side % 2 == 0 };
                        best.Cells.Add(c);
                        // Grand rooms get a two-cell doorway when there is space for it.
                        if (room.Req.Purpose.Door == "double_door")
                        {
                            var c2 = c + along;
                            if (room.Has(c2 + inward) && ctx.T(c2 + inward).Walkable && Eligible(c2 - inward) && k + 1 < len) best.Cells.Add(c2);
                        }
                    }
                }
            }
            if (allowReuse)
            {
                foreach (var d in room.Doors)
                {
                    double score = d.Out.ManhattanTo(toward);
                    if (score <= bestScore + 4) { bestScore = score - 4; best = d; }
                }
            }
            if (best == null) return null;
            if (!room.Doors.Contains(best))
            {
                if (room.Restricted && room.Doors.Count >= 1) return room.Doors[0];
                room.Doors.Add(best);
            }
            return best;
        }

        double StepCost(GridPos p)
        {
            if (!Eligible(p)) return -1;
            int i = ctx.I(p);
            double c = corridor[i] ? 1 : 3;
            if (winding) c += ctx.Noise.At(p.X, p.Y, 3, 1) * 4;
            // Hugging room walls looks cramped; prefer a lane that is clear of rings where possible.
            return c;
        }

        void Stamp(List<GridPos> path, bool wide)
        {
            var onPath = new HashSet<GridPos>(path);
            foreach (var p in path)
            {
                int i = ctx.I(p);
                corridor[i] = true;
                lane2[i] = false;
            }
            if (!wide) return;
            foreach (var p in path)
            {
                foreach (var d in new[] { new GridPos(1, 0), new GridPos(0, 1), new GridPos(1, 1) })
                {
                    var q = p + d;
                    if (!Eligible(q) || corridor[ctx.I(q)]) continue;
                    corridor[ctx.I(q)] = true;
                    lane2[ctx.I(q)] = !onPath.Contains(q);
                }
            }
        }

        bool Connect(Room a, Room b, bool wide)
        {
            var da = MakeDoor(a, b.R.Center);
            if (da == null) return false;
            var db = MakeDoor(b, da.Out);
            if (db == null) return false;
            var path = ctx.Route(da.Out, p => p == db.Out, StepCost, winding ? 0 : 1.5, db.Out);
            if (path == null) return false;
            Stamp(path, wide);
            return true;
        }

        foreach (var e in edges)
        {
            bool wide = wideAll || rng.Chance(0.3);
            Connect(rooms[e.A], rooms[e.B], wide);
        }

        // ---------------------------------------------------------------- exits on the map edge
        var usedExitRooms = new HashSet<Room>();
        var pendingInterior = new List<(ExitSpec Spec, Room Room)>();
        var edgeExits = new List<(ExitSpec Spec, GridPos Cell)>();
        for (int n = 0; n < ctx.Spec.Exits.Count; n++)
        {
            var ex = ctx.Spec.Exits[n];
            Room target = rooms.Find(r => ex.ZoneId != null && r.Req.Id == ex.ZoneId)
                          ?? (n == 0 ? entrance! : null)
                          ?? PickExitRoom(rooms, ex, usedExitRooms, entrance!, W, H, rng);
            usedExitRooms.Add(target);
            if (ex.Side == "")
            {
                pendingInterior.Add((ex, target));
                continue;
            }
            // Candidate border cells along the side, nearest to the target room first.
            bool horizontal = ex.Side is "n" or "s";
            int len = horizontal ? W : H;
            int want = horizontal ? target.R.Center.X : target.R.Center.Y;
            want = Math.Clamp(want + rng.Range(-2, 2), 2, len - 3);
            GridPos inward = ex.Side switch { "n" => new(0, 1), "s" => new(0, -1), "w" => new(1, 0), _ => new(-1, 0) };
            GridPos? chosen = null;
            bool direct = false;
            for (int off = 0; off < len && chosen == null; off++)
            {
                foreach (int sgn in new[] { 1, -1 })
                {
                    int k = want + off * sgn;
                    if (k < 2 || k > len - 3) continue;
                    GridPos cell = ex.Side switch
                    {
                        "n" => new GridPos(k, 0), "s" => new GridPos(k, H - 1), "w" => new GridPos(0, k), _ => new GridPos(W - 1, k),
                    };
                    if (edgeExits.Exists(q => q.Cell.DistanceTo(cell) <= 2)) continue;
                    var inner = cell + inward;
                    if (Eligible(inner)) { chosen = cell; break; }
                    if (off > len) break;
                }
            }
            if (chosen == null)
            {
                // Every lane on this side is taken by room walls: open a doorway straight into a room that touches the edge.
                foreach (var room in rooms.OrderBy(r => r == target ? 0 : 1))
                {
                    for (int k = 2; k <= len - 3 && chosen == null; k++)
                    {
                        GridPos cell = ex.Side switch
                        {
                            "n" => new GridPos(k, 0), "s" => new GridPos(k, H - 1), "w" => new GridPos(0, k), _ => new GridPos(W - 1, k),
                        };
                        if (room.Has(cell + inward + inward) && !edgeExits.Exists(q => q.Cell.DistanceTo(cell) <= 2)) { chosen = cell; direct = true; target = room; }
                    }
                    if (chosen != null) break;
                }
            }
            if (chosen == null) throw new LayoutFailedException($"No place for exit '{ex.Id}' on side '{ex.Side}'.");
            var start = chosen.Value + inward;
            if (direct)
            {
                ctx.SetFloor(start, corridorFloor);
                ctx.DoorCell[ctx.I(start)] = true;
                ctx.MarkKeepAround(start);
            }
            else
            {
                var door = MakeDoor(target, start);
                List<GridPos>? path = door == null ? null : ctx.Route(start, p => p == door.Out, StepCost, winding ? 0 : 1.5, door.Out);
                if (path == null)
                {
                    // Fall back to joining any corridor or any room door.
                    path = ctx.Route(start, p => corridor[ctx.I(p)], StepCost, 1.5);
                    if (path == null)
                    {
                        foreach (var room in rooms)
                        {
                            var d2 = MakeDoor(room, start, allowReuse: false);
                            if (d2 == null) continue;
                            path = ctx.Route(start, p => p == d2.Out, StepCost, 1.5, d2.Out);
                            if (path != null) break;
                            room.Doors.Remove(d2);
                        }
                    }
                }
                if (path == null) throw new LayoutFailedException($"Exit '{ex.Id}' could not be connected.");
                Stamp(path, wideAll);
            }
            edgeExits.Add((ex, chosen.Value));
        }

        // ---------------------------------------------------------------- dead-end alcoves
        var corridorCells = new List<GridPos>();
        for (int i = 0; i < corridor.Length; i++) if (corridor[i] && !lane2[i]) corridorCells.Add(ctx.P(i));
        var alcoveEnds = new List<GridPos>();
        int alcoves = corridorCells.Count == 0 ? 0 : rng.Range(1, Math.Max(1, rooms.Count / 3 + 1));
        for (int a = 0, tries = 0; a < alcoves && tries < 80; tries++)
        {
            var from = rng.Pick(corridorCells);
            var dir = rng.Pick(GridPos.Orthogonal);
            int length = rng.Range(2, 4);
            var cells = new List<GridPos>();
            bool ok = true;
            for (int s = 1; s <= length && ok; s++)
            {
                var p = new GridPos(from.X + dir.X * s, from.Y + dir.Y * s);
                if (!Eligible(p) || !ctx.Interior(p, 2) || corridor[ctx.I(p)]) { ok = false; break; }
                // Must be flanked by rock so it reads as a stub, not a widening.
                var side = new GridPos(dir.Y, dir.X);
                if (corridor[ctx.I(p + side)] || corridor[ctx.I(p - side)]) ok = false;
                cells.Add(p);
            }
            if (!ok || cells.Count < 2) continue;
            var beyond = cells[^1] + dir;
            if (ctx.In(beyond) && corridor[ctx.I(beyond)]) continue;
            foreach (var p in cells) corridor[ctx.I(p)] = true;
            alcoveEnds.Add(cells[^1]);
            a++;
        }

        // ---------------------------------------------------------------- commit corridors, doors, exits
        for (int i = 0; i < corridor.Length; i++)
        {
            if (!corridor[i]) continue;
            var p = ctx.P(i);
            ctx.SetFloor(p, corridorFloor);
            ctx.PathCell[i] = true;
            if (wet && lane2[i]) ctx.SetWater(p, false);
        }
        foreach (var room in rooms)
        {
            bool locked = room.Req.HasTag("locked");
            bool secret = room.Req.HasTag("secret") || room.Req.HasTag("hidden");
            foreach (var d in room.Doors)
            {
                foreach (var c in d.Cells) ctx.SetFloor(c, RoomFloor(ctx, room.Req));
                // The corridor cell(s) just outside must exist even for the second cell of a wide doorway.
                foreach (var c in d.Cells)
                {
                    var outward = OutwardOf(room, c);
                    var o = c + outward;
                    if (Eligible(o) && !corridor[ctx.I(o)])
                    {
                        corridor[ctx.I(o)] = true;
                        ctx.SetFloor(o, corridorFloor);
                        ctx.PathCell[ctx.I(o)] = true;
                    }
                }
                string kind = room.Req.Purpose.Door ?? "door";
                bool plain = room.Req.Purpose.Door == null && !locked && !secret;
                if (plain && (ruin ? rng.Chance(0.7) : rng.Chance(0.25)))
                {
                    foreach (var c in d.Cells) { ctx.DoorCell[ctx.I(c)] = true; ctx.MarkKeepAround(c); }
                    d.Open = true;
                    continue;
                }
                if (ctx.AddDoor(d.Cells[0], kind, d.HorizontalWall, locked, secret, d.Cells.Count) == null)
                    foreach (var c in d.Cells) { ctx.DoorCell[ctx.I(c)] = true; ctx.MarkKeepAround(c); }
                else if (d.Cells.Count == 2 && !ctx.DoorCell[ctx.I(d.Cells[1])])
                {
                    // Narrow door kind in a wide doorway: wall the second cell back up.
                    ctx.SetWall(d.Cells[1], wallSurface);
                }
            }
        }
        foreach (var (ex, cell) in edgeExits)
        {
            ctx.SetFloor(cell, corridorFloor);
            ctx.PathCell[ctx.I(cell)] = true;
            ExitTools.AddEdgeExit(ctx, ex, new List<GridPos> { cell });
        }
        foreach (var (ex, room) in pendingInterior)
            ExitTools.AddInteriorExit(ctx, ex, room.Plan!);
        if (ctx.Map.Exits.Count > 0 && ctx.Map.Exits[0].Cells.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];

        // Pillared halls.
        foreach (var room in rooms)
            if (room.Shape == "pillared") PlacePillars(ctx, room.R, room.Plan!);

        // Alcove contents.
        foreach (var end in alcoveEnds)
        {
            string kind = rng.Pick(new[] { "chest", "statue", "urn", "bones", "skeleton_remains", "crate", "shrine_idol", "barrel" });
            if (ctx.Catalog.FindObjectKind(kind) != null) ctx.TryPlace(kind, end, 0, null, allowKeep: true);
        }

        // ---------------------------------------------------------------- features
        if (ctx.HasFeature("chasm")) TerrainFeatures.Chasm(ctx, lava: false);
        if (ctx.HasFeature("lava_fissure")) TerrainFeatures.Chasm(ctx, lava: true);
        if (ctx.HasFeature("underground_stream")) TerrainFeatures.IndoorStream(ctx, carve: false, straight: false);
        if (ctx.HasFeature("water_channel")) TerrainFeatures.IndoorStream(ctx, carve: false, straight: true);
        if (ctx.HasFeature("flooded")) TerrainFeatures.Flooded(ctx, 0.6);
        if (ctx.HasFeature("pools")) TerrainFeatures.Pools(ctx);
        if (ctx.HasFeature("collapsed_section")) TerrainFeatures.Collapsed(ctx, wallSurface);

        ctx.ConnectComponents(p => ctx.SetFloor(p, ctx.KindAt(p) == TileKind.Chasm ? Surface.Bridge : corridorFloor), p => ctx.SetWall(p, wallSurface));
        if (ruin) RuinPass(ctx, wallSurface);
        ctx.RefreshZones();
    }

    private static GridPos OutwardOf(Room room, GridPos doorCell)
    {
        if (doorCell.Y < room.R.Y) return new GridPos(0, -1);
        if (doorCell.Y >= room.R.Bottom) return new GridPos(0, 1);
        if (doorCell.X < room.R.X) return new GridPos(-1, 0);
        return new GridPos(1, 0);
    }

    private static Room PickExitRoom(List<Room> rooms, ExitSpec ex, HashSet<Room> used, Room entrance, int W, int H, Rng rng)
    {
        Room? best = null;
        double bestScore = double.MaxValue;
        foreach (var r in rooms)
        {
            if (r.Restricted) continue;
            double score = ex.Side == "" ? -r.R.Center.ManhattanTo(entrance.R.Center) : SideDistance(r.R, ex.Side, W, H);
            if (used.Contains(r)) score += 12;
            score += rng.NextDouble();
            if (score < bestScore) { bestScore = score; best = r; }
        }
        return best ?? entrance;
    }

    private static int SideDistance(Rect r, string side, int W, int H) => side switch
    {
        "n" => r.Y,
        "s" => H - r.Bottom,
        "w" => r.X,
        _ => W - r.Right,
    };

    private static int RectGap(Rect a, Rect b)
    {
        int dx = Math.Max(0, Math.Max(a.X - b.Right, b.X - a.Right));
        int dy = Math.Max(0, Math.Max(a.Y - b.Bottom, b.Y - a.Bottom));
        return dx + dy;
    }

    private static Surface RoomFloor(GenContext ctx, ZoneRequest req)
    {
        Surface f = req.Purpose.Floor;
        if (ctx.Kind.Floor == Surface.Rock && f is Surface.Stone or Surface.Flagstone) return Surface.Rock;
        return f;
    }

    private static string ChooseShape(GenContext ctx, Room room, bool rough)
    {
        int w = room.R.W, h = room.R.H;
        var options = new List<string>();
        var wanted = room.Req.Purpose.Shapes.Count > 0 ? room.Req.Purpose.Shapes : new List<string> { "rect" };
        foreach (string s in wanted)
        {
            bool ok = s switch
            {
                "rect" => true,
                "chamfered" => Math.Min(w, h) >= 5,
                "circle" => Math.Min(w, h) >= 5 && Math.Abs(w - h) <= 3,
                "cross" => Math.Min(w, h) >= 6,
                "L" => Math.Min(w, h) >= 5,
                "pillared" => Math.Min(w, h) >= 5 && Math.Max(w, h) >= 7,
                "rough" => Math.Min(w, h) >= 4,
                "pool" => Math.Min(w, h) >= 5,
                "blob" => Math.Min(w, h) >= 5,
                _ => false,
            };
            if (ok) options.Add(s);
        }
        if (options.Count == 0) options.Add("rect");
        string shape = ctx.Rng.Pick(options);
        if (rough && shape == "rect" && Math.Min(w, h) >= 4) shape = "rough";
        return shape;
    }

    /// <summary>Row-major mask of the cells of a w×h rectangle that belong to the shape.</summary>
    public static bool[] ShapeMask(string shape, int w, int h, Rng rng)
    {
        var m = new bool[w * h];
        Array.Fill(m, true);
        switch (shape)
        {
            case "chamfered":
            {
                int c = Math.Min(w, h) >= 8 ? 2 : 1;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int dx = Math.Min(x, w - 1 - x), dy = Math.Min(y, h - 1 - y);
                        if (dx + dy < c) m[y * w + x] = false;
                    }
                break;
            }
            case "circle":
            case "blob":
            {
                double cx = w / 2.0, cy = h / 2.0;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        double nx = (x + 0.5 - cx) / cx, ny = (y + 0.5 - cy) / cy;
                        if (nx * nx + ny * ny > 1.05) m[y * w + x] = false;
                    }
                if (shape == "blob") Roughen(m, w, h, rng, 0.2);
                break;
            }
            case "cross":
            {
                int nx = Math.Max(1, w / 4), ny = Math.Max(1, h / 4);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                        if ((x < nx || x >= w - nx) && (y < ny || y >= h - ny)) m[y * w + x] = false;
                break;
            }
            case "L":
            {
                int cw = Math.Max(2, w / 2 - rng.Next(2)), ch = Math.Max(2, h / 2 - rng.Next(2));
                cw = Math.Min(cw, w - 2);
                ch = Math.Min(ch, h - 2);
                int corner = rng.Next(4);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        bool inX = corner is 0 or 3 ? x < cw : x >= w - cw;
                        bool inY = corner is 0 or 1 ? y < ch : y >= h - ch;
                        if (inX && inY) m[y * w + x] = false;
                    }
                break;
            }
            case "rough":
                Roughen(m, w, h, rng, 0.3);
                break;
        }
        return m;
    }

    private static void Roughen(bool[] m, int w, int h, Rng rng, double p)
    {
        var snapshot = (bool[])m.Clone();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!snapshot[y * w + x]) continue;
                bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1
                            || !snapshot[y * w + x - 1] || !snapshot[y * w + x + 1] || !snapshot[(y - 1) * w + x] || !snapshot[(y + 1) * w + x];
                // Keep the middle of each side intact so doors always find floor behind the wall.
                bool mid = (Math.Abs(x - w / 2) <= 1 && (y == 0 || y == h - 1)) || (Math.Abs(y - h / 2) <= 1 && (x == 0 || x == w - 1));
                if (edge && !mid && rng.Chance(p)) m[y * w + x] = false;
            }
    }

    private static void CarveBasin(GenContext ctx, Rect r)
    {
        int inset = Math.Min(r.W, r.H) >= 8 ? 2 : 1;
        for (int y = r.Y + inset; y < r.Bottom - inset; y++)
            for (int x = r.X + inset; x < r.Right - inset; x++)
            {
                var p = new GridPos(x, y);
                if (!ctx.T(p).Walkable) continue;
                bool deep = x > r.X + inset && x < r.Right - inset - 1 && y > r.Y + inset && y < r.Bottom - inset - 1 && Math.Min(r.W, r.H) - 2 * inset >= 4;
                ctx.SetWater(p, deep);
            }
    }

    private static void PlacePillars(GenContext ctx, Rect r, ZonePlan plan)
    {
        bool horizontal = r.W >= r.H;
        int len = horizontal ? r.W : r.H;
        int step = len >= 10 ? 3 : 2;
        int start = 1 + ((len - 3) % step) / 2;
        for (int k = start; k < len - 1; k += step)
        {
            foreach (int row in new[] { 1, (horizontal ? r.H : r.W) - 2 })
            {
                var p = horizontal ? new GridPos(r.X + k, r.Y + row) : new GridPos(r.X + row, r.Y + k);
                ctx.TryPlace("pillar", p, 0, plan);
            }
        }
    }

    /// <summary>
    /// Opens a rooms layout to the sky: rock far from any floor becomes open ground ringed by thickets, wall outlines
    /// crumble into rubble gaps, and vegetation moves in. Only adds walkable ground, so connectivity is preserved.
    /// </summary>
    private static void RuinPass(GenContext ctx, Surface wallSurface)
    {
        var rng = ctx.Rng;
        int W = ctx.W, H = ctx.H;
        // Distance (Chebyshev) from each wall cell to the nearest floor.
        var dist = new int[W * H];
        Array.Fill(dist, int.MaxValue);
        var queue = new Queue<int>();
        for (int i = 0; i < dist.Length; i++)
            if (ctx.Map.Tiles[i].Kind != TileKind.Wall) { dist[i] = 0; queue.Enqueue(i); }
        while (queue.Count > 0)
        {
            int c = queue.Dequeue();
            var p = ctx.P(c);
            foreach (var d in GridPos.Neighbours8)
            {
                var n = p + d;
                if (!ctx.In(n)) continue;
                int ni = ctx.I(n);
                if (dist[ni] <= dist[c] + 1) continue;
                dist[ni] = dist[c] + 1;
                queue.Enqueue(ni);
            }
        }
        for (int i = 0; i < dist.Length; i++)
        {
            var p = ctx.P(i);
            ref Tile t = ref ctx.Map.Tiles[i];
            if (t.Kind != TileKind.Wall) continue;
            int edge = ctx.EdgeDistance(p);
            if (dist[i] >= 2)
            {
                double rim = 1.2 + 2.2 * ctx.Noise.At(p.X, p.Y, 5);
                if (edge < rim) { t.Surface = Surface.Leaves; continue; }       // thicket border
                ctx.SetFloor(p, ctx.Noise2.At(p.X, p.Y, 7) > 0.55 ? Surface.TallGrass : Surface.Grass);
            }
            else if (edge >= 1 && ctx.Noise2.At(p.X, p.Y, 4) > 0.62 && rng.Chance(0.8))
            {
                // A breach in the wall line: loose rubble you can scramble over.
                ctx.SetFloor(p, Surface.Gravel, TileFlags.Difficult);
                var def = ctx.Catalog.FindObjectKind("rubble");
                if (def != null && rng.Chance(0.6) && ctx.CanPlace(def, p, 0)) ctx.PlaceUnchecked(def, p, 0);
            }
        }
        // Edge exits must stay open through the thicket rim: they are floor already. Grass creeps over old floors.
        foreach (var plan in ctx.Zones)
            foreach (var c in plan.Cells)
                if (ctx.Noise.At(c.X + 40, c.Y, 4) > 0.66) ctx.T(c).Surface = rng.Chance(0.5) ? Surface.Grass : Surface.Moss;
        ctx.ConnectComponents(p => ctx.SetFloor(p, Surface.Gravel, TileFlags.Difficult), p => ctx.SetWall(p, wallSurface), pocketSize: 5);
        OutdoorTools.ScatterTrees(ctx, 0.62, 0.8, thickets: false);
    }
}
