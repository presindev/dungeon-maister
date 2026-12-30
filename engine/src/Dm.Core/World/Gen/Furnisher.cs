using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Common passes run after a layout: party and occupant spawn points, props by zone purpose and placement
/// rule, feature dressing, lights, location-wide clutter, ambient spawns, surface patches, cosmetic variants
/// and ambience. Blocking props never land on reserved cells and never split the walkable area.
/// </summary>
internal static class Furnisher
{
    public static void Furnish(GenContext ctx, bool props = true)
    {
        PartySpawns(ctx);
        OccupantSpawns(ctx);
        if (props)
        {
            foreach (var zone in ctx.Zones) ZoneProps(ctx, zone);
            FeatureDressing(ctx);
            Lights(ctx);
            Scatter(ctx);
        }
        AmbientSpawns(ctx);
        Finish(ctx);
    }

    // ------------------------------------------------------------------ spawns

    private static bool FreeStanding(GenContext ctx, GridPos p)
    {
        if (!ctx.In(p)) return false;
        int i = ctx.I(p);
        return ctx.Map.Tiles[i].Kind == TileKind.Floor && !ctx.Blocked[i] && !ctx.DoorCell[i]
               && (ctx.Layers[i] & GenContext.LayerGround) == 0 && !ctx.SpawnAt(p);
    }

    private static bool InTheOpen(GenContext ctx, GridPos p)
    {
        for (int dy = -2; dy <= 2; dy++)
            for (int dx = -2; dx <= 2; dx++)
            {
                var q = new GridPos(p.X + dx, p.Y + dy);
                if (!ctx.In(q)) return false;
                if (ctx.KindAt(q) is TileKind.Wall or TileKind.Void) return false;
            }
        return true;
    }

    private static void PartySpawns(GenContext ctx)
    {
        var exitCells = new HashSet<GridPos>();
        foreach (var e in ctx.Map.Exits) foreach (var c in e.Cells) exitCells.Add(c);
        GridPos start = ctx.Arrival ?? (ctx.Zones.Count > 0 && ctx.Zones[0].Cells.Count > 0 ? ctx.Zones[0].Cells[0] : new GridPos(ctx.W / 2, ctx.H / 2));
        // Breadth-first from the arrival point.
        var orderCells = new List<GridPos>();
        var seen = new bool[ctx.W * ctx.H];
        var queue = new Queue<GridPos>();
        if (ctx.Passable(start)) { queue.Enqueue(start); seen[ctx.I(start)] = true; }
        while (queue.Count > 0 && orderCells.Count < 400)
        {
            var p = queue.Dequeue();
            orderCells.Add(p);
            foreach (var d in GridPos.Orthogonal)
            {
                var n = p + d;
                if (!ctx.Passable(n) || seen[ctx.I(n)]) continue;
                seen[ctx.I(n)] = true;
                queue.Enqueue(n);
            }
        }
        var chosen = new List<GridPos>();
        bool wantZone = !ctx.Outdoors;
        for (int pass = 0; pass < 3 && chosen.Count < 4; pass++)
        {
            // Once someone has a spot, the rest gather round it.
            IEnumerable<GridPos> candidates = pass > 0 && chosen.Count > 0
                ? orderCells.Select((c, k) => (c, k)).OrderBy(t => t.c.DistanceTo(chosen[0])).ThenBy(t => t.k).Select(t => t.c).ToList()
                : orderCells;
            foreach (var p in candidates)
            {
                if (chosen.Count >= 4) break;
                if (chosen.Contains(p) || !FreeStanding(ctx, p)) continue;
                if (pass < 2 && exitCells.Contains(p)) continue;
                if (pass == 0 && wantZone && (ctx.T(p).Zone < 0 || orderCells.IndexOf(p) > 60)) continue;
                // Outdoors the party steps clear of the gap in the border thicket, so its first look takes in the place.
                if (pass == 0 && ctx.Outdoors && (!InTheOpen(ctx, p) || p.DistanceTo(start) > 7)) continue;
                if (pass == 0 && chosen.Count > 0 && p.DistanceTo(chosen[0]) > 3) continue;
                chosen.Add(p);
            }
        }
        foreach (var p in chosen)
            ctx.AddSpawn(p, "party", ctx.ZoneOf(p)?.Request.Id);
        // Elbow room: keep the cells around the party clear of blocking props.
        foreach (var p in chosen)
            foreach (var d in GridPos.Neighbours8)
                if (ctx.Passable(p + d)) ctx.MarkKeep(p + d);
    }

    private static void OccupantSpawns(GenContext ctx)
    {
        foreach (var zone in ctx.Zones)
        {
            if (zone.Request.Occupants.Count == 0) continue;
            string tag = zone.Request.Purpose.SpawnTag;
            var free = zone.Cells.Where(c => FreeStanding(ctx, c)).ToList();
            var centre = zone.Cells.Count > 0 ? GenContext.Centroid(zone.Cells) : new GridPos(ctx.W / 2, ctx.H / 2);
            var mine = new List<GridPos>();
            foreach (string occupant in zone.Request.Occupants)
            {
                GridPos? pick = null;
                if (free.Count > 0)
                {
                    // Farthest-point sampling keeps occupants from clumping; the first stands near the middle.
                    double best = double.MinValue;
                    foreach (var c in free)
                    {
                        double score;
                        if (mine.Count == 0) score = -c.DistanceTo(centre) - (ctx.Keep[ctx.I(c)] ? 2 : 0);
                        else
                        {
                            int nearest = int.MaxValue;
                            foreach (var m in mine) nearest = Math.Min(nearest, c.DistanceTo(m));
                            score = Math.Min(nearest, 3) - (ctx.Keep[ctx.I(c)] ? 0.5 : 0) - c.DistanceTo(centre) * 0.05;
                        }
                        score += ctx.Rng.NextDouble() * 0.5;
                        if (score > best) { best = score; pick = c; }
                    }
                    free.Remove(pick!.Value);
                }
                else
                {
                    pick = NearestFree(ctx, centre);
                    if (pick != null) ctx.Report.Warn($"Zone '{zone.Request.Id}' is too crowded: '{occupant}' was placed just outside it.");
                }
                if (pick == null) throw new LayoutFailedException($"No free cell for occupant '{occupant}'.");
                mine.Add(pick.Value);
                ctx.AddSpawn(pick.Value, tag, zone.Request.Id, occupant);
            }
        }
    }

    private static GridPos? NearestFree(GenContext ctx, GridPos from)
    {
        GridPos? best = null;
        int bestD = int.MaxValue;
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            if (!FreeStanding(ctx, p)) continue;
            int d = p.DistanceTo(from);
            if (d < bestD) { bestD = d; best = p; }
        }
        return best;
    }

    private static void AmbientSpawns(GenContext ctx)
    {
        var rng = ctx.Rng;
        foreach (var zone in ctx.Zones)
        {
            int n = zone.Request.Purpose.AmbientSpawns;
            if (n > 0 && zone.Cells.Count >= 80) n++;
            if (n == 0) continue;
            string tag = zone.Request.Purpose.SpawnTag switch { "npc" => "ambient", "boss" => "monster", var t => t };
            var free = zone.Cells.Where(c => FreeStanding(ctx, c) && !ctx.Keep[ctx.I(c)]).ToList();
            for (int k = 0; k < n && free.Count > 0; k++)
            {
                var p = free[rng.Next(free.Count)];
                free.RemoveAll(c => c.DistanceTo(p) <= 1);
                ctx.AddSpawn(p, tag, zone.Request.Id);
            }
            if (zone.Request.Far)
            {
                var loot = zone.Cells.Where(c => FreeStanding(ctx, c)).ToList();
                if (loot.Count > 0) ctx.AddSpawn(rng.Pick(loot), "loot", zone.Request.Id);
            }
        }
        // Wandering encounters away from zones.
        var open = new List<GridPos>();
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            var p = ctx.P(i);
            if (ctx.Map.Tiles[i].Zone < 0 && FreeStanding(ctx, p) && !ctx.Keep[i] && (ctx.Arrival is not { } a || a.DistanceTo(p) > 8)) open.Add(p);
        }
        int wanderers = Math.Min(4, open.Count / 150);
        for (int k = 0; k < wanderers && open.Count > 0; k++)
        {
            var p = open[rng.Next(open.Count)];
            open.RemoveAll(c => c.DistanceTo(p) <= 6);
            ctx.AddSpawn(p, "monster", null);
        }
    }

    // ------------------------------------------------------------------ props

    private readonly record struct Spot(GridPos Pos, int Rot);

    private static bool Boundary(GenContext ctx, ZonePlan zone, GridPos p)
    {
        if (zone.Enclosed) return ctx.IsSolid(p);
        return !ctx.In(p) || ctx.T(p).Zone != zone.Index || !ctx.T(p).Walkable;
    }

    /// <summary>All positions where the object's back is against a wall (or the zone edge outdoors).</summary>
    private static List<Spot> AgainstWall(GenContext ctx, ZonePlan zone, ObjectKindDef def, bool cornerOnly = false)
    {
        var spots = new List<Spot>();
        foreach (var c in zone.Cells)
        {
            for (int rot = 0; rot < 4; rot++)
            {
                bool swap = (rot & 1) == 1;
                int w = swap ? def.H : def.W, h = swap ? def.W : def.H;
                bool ok = true;
                // Back side: rot 0 faces south (wall to the north), 1 faces west (wall east), 2 faces north (wall south), 3 faces east (wall west).
                for (int k = 0; k < (swap ? h : w) && ok; k++)
                {
                    GridPos back = rot switch
                    {
                        0 => new GridPos(c.X + k, c.Y - 1),
                        2 => new GridPos(c.X + k, c.Y + h),
                        1 => new GridPos(c.X + w, c.Y + k),
                        _ => new GridPos(c.X - 1, c.Y + k),
                    };
                    if (!Boundary(ctx, zone, back) || (ctx.In(back) && ctx.DoorCell[ctx.I(back)])) ok = false;
                }
                if (!ok) continue;
                if (cornerOnly)
                {
                    GridPos s1 = swap ? new GridPos(c.X, c.Y - 1) : new GridPos(c.X - 1, c.Y);
                    GridPos s2 = swap ? new GridPos(c.X, c.Y + h) : new GridPos(c.X + w, c.Y);
                    if (!Boundary(ctx, zone, s1) && !Boundary(ctx, zone, s2)) continue;
                }
                if (ctx.CanPlace(def, c, rot, zone)) spots.Add(new Spot(c, rot));
            }
        }
        return spots;
    }

    private static List<Spot> Anywhere(GenContext ctx, ZonePlan zone, ObjectKindDef def)
    {
        var spots = new List<Spot>();
        foreach (var c in zone.Cells)
        {
            if (ctx.CanPlace(def, c, 0, zone)) spots.Add(new Spot(c, 0));
            if (def.W != def.H && ctx.CanPlace(def, c, 1, zone)) spots.Add(new Spot(c, 1));
        }
        return spots;
    }

    private static GridPos FootCentre(ObjectKindDef def, Spot s)
    {
        bool swap = (s.Rot & 1) == 1;
        return new GridPos(s.Pos.X + ((swap ? def.H : def.W) - 1) / 2, s.Pos.Y + ((swap ? def.W : def.H) - 1) / 2);
    }

    private static int WallDistance(GenContext ctx, ZonePlan zone, GridPos p)
    {
        for (int r = 1; r <= 3; r++)
            foreach (var d in GridPos.Neighbours8)
                if (Boundary(ctx, zone, new GridPos(p.X + d.X * r, p.Y + d.Y * r))) return r;
        return 4;
    }

    /// <summary>Places up to <paramref name="count"/> objects of a kind in a zone following a placement rule. Returns how many were placed.</summary>
    public static int PlaceByRule(GenContext ctx, ZonePlan zone, string kind, int count, string? rule = null)
    {
        var def = ctx.Catalog.FindObjectKind(kind);
        if (def == null || count <= 0 || zone.Cells.Count == 0) return 0;
        rule ??= def.Place;
        // Boats and rafts belong on the water: moored along the nearest shore when the map has any within reach.
        if (def.Tags.Contains("vehicle") && def.Tags.Contains("water"))
        {
            var mid = GenContext.Centroid(zone.Cells);
            int moored = 0;
            while (moored < count && MoorOnWater(ctx, zone, def, mid)) moored++;
            if (moored >= count) return moored;
            return moored + PlaceByRuleCore(ctx, zone, kind, count - moored, rule);
        }
        return PlaceByRuleCore(ctx, zone, kind, count, rule);
    }

    /// <summary>Moors one floating object on water cells that touch land, as near the zone as possible (at most 14 cells away).</summary>
    private static bool MoorOnWater(GenContext ctx, ZonePlan zone, ObjectKindDef def, GridPos centre)
    {
        static bool Water(GenContext c, GridPos p) => c.In(p) && c.Map.Tiles[c.I(p)].Kind is TileKind.ShallowWater or TileKind.DeepWater;
        (GridPos Pos, int Rot, int Score)? best = null;
        var map = ctx.Map;
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                for (int rot = 0; rot < (def.W != def.H ? 2 : 1); rot++)
                {
                    var pos = new GridPos(x, y);
                    int dist = pos.DistanceTo(centre);
                    if (dist > 14) continue;
                    bool ok = true, walkable = false; int shore = 0;
                    foreach (var c in GenContext.Footprint(def, pos, rot))
                    {
                        if (!Water(ctx, c) || ctx.DoorCell[ctx.I(c)]) { ok = false; break; }
                        if (map.Tiles[ctx.I(c)].Walkable) walkable = true;
                        foreach (var d in GridPos.Orthogonal)
                        {
                            var n = c + d;
                            if (ctx.In(n) && map.Tiles[ctx.I(n)].Walkable && !Water(ctx, n)) shore++;
                        }
                    }
                    if (!ok || shore == 0) continue;
                    // Walkable shallows go through the usual checks (no stacking, no cutting the map in two).
                    if (walkable ? !ctx.CanPlace(def, pos, rot) : ctx.Occupied(def, pos, rot)) continue;
                    int score = dist * 4 - shore;
                    if (best == null || score < best.Value.Score) best = (pos, rot, score);
                }
        if (best == null) return false;
        ctx.PlaceUnchecked(def, best.Value.Pos, best.Value.Rot, zone);
        return true;
    }

    private static int PlaceByRuleCore(GenContext ctx, ZonePlan zone, string kind, int count, string rule)
    {
        var def = ctx.Catalog.FindObjectKind(kind)!;
        var rng = ctx.Rng;
        int placed = 0;
        var centre = GenContext.Centroid(zone.Cells);

        MapObject? Put(Spot s)
        {
            var o = ctx.TryPlace(kind, s.Pos, s.Rot, zone);
            if (o != null) placed++;
            return o;
        }

        if (rule.StartsWith("near:", StringComparison.Ordinal))
        {
            string anchorKind = rule[5..];
            var anchors = new List<GridPos>();
            var upright = new HashSet<GridPos>();   // anchor cells of long furniture that runs north-south
            foreach (var o in ctx.Map.Objects)
                if (o.Kind == anchorKind)
                    foreach (var c in o.Cells())
                        if (ctx.In(c) && ctx.T(c).Zone == zone.Index) { anchors.Add(c); if ((o.Rot & 1) == 1) upright.Add(c); }
            // Benches line the long sides of a long table, never its ends and never a step away.
            bool flank = kind == "bench" && anchorKind == "long_table";
            if (anchors.Count == 0) return PlaceByRule(ctx, zone, kind, count, def.Place.StartsWith("near:", StringComparison.Ordinal) ? "scattered" : def.Place == rule ? "scattered" : def.Place);
            if (def.BlocksMove && def.Place == "against_wall" && zone.Enclosed)
            {
                // Kegs by the bar: against the wall, as close to the anchor as the room allows.
                for (int n = 0; n < count; n++)
                {
                    var spots = AgainstWall(ctx, zone, def);
                    if (spots.Count == 0) break;
                    int bestD = int.MaxValue;
                    int Near(Spot s) { int d = int.MaxValue; var fc = FootCentre(def, s); foreach (var a in anchors) d = Math.Min(d, a.DistanceTo(fc)); return d; }
                    foreach (var s in spots) bestD = Math.Min(bestD, Near(s));
                    spots = spots.FindAll(s => Near(s) == bestD);
                    Put(rng.Pick(spots));
                }
                return placed;
            }
            // Seats gather round their table: orthogonal neighbours first, and the anchor with the fewest
            // companions so far gets the next one, so every table ends up with chairs instead of one crowd.
            var served = new Dictionary<GridPos, int>();
            for (int n = 0; n < count; n++)
            {
                List<Spot> best = new();
                foreach (int reach in new[] { 1, 2 })
                {
                    int bestRank = int.MaxValue;
                    foreach (var s in Anywhere(ctx, zone, def))
                    {
                        var fc = FootCentre(def, s);
                        int nearest = int.MaxValue; GridPos near = default;
                        foreach (var a in anchors) { int d = a.DistanceTo(fc); if (d < nearest) { nearest = d; near = a; } }
                        if (nearest != reach) continue;
                        if (flank)
                        {
                            if (reach != 1) continue;
                            bool beside = false;
                            foreach (var a in anchors)
                                if (upright.Contains(a) ? a.Y == fc.Y && Math.Abs(a.X - fc.X) == 1 : a.X == fc.X && Math.Abs(a.Y - fc.Y) == 1) { beside = true; near = a; break; }
                            if (!beside) continue;
                        }
                        bool ortho = near.X == fc.X || near.Y == fc.Y;
                        int rank = served.GetValueOrDefault(near) * 2 + (ortho ? 0 : 1);
                        if (rank < bestRank) { bestRank = rank; best.Clear(); }
                        if (rank == bestRank) best.Add(s);
                    }
                    if (best.Count > 0) break;
                }
                if (best.Count == 0) break;
                var pick = rng.Pick(best);
                if (Put(pick) != null)
                {
                    var pc = FootCentre(def, pick);
                    int nd = int.MaxValue; GridPos na = default;
                    foreach (var a in anchors) { int d = a.DistanceTo(pc); if (d < nd) { nd = d; na = a; } }
                    served[na] = served.GetValueOrDefault(na) + 1;
                }
            }
            return placed;
        }

        switch (rule)
        {
            case "doorway":
                return 0;
            case "in_wall":
            {
                var spots = new List<Spot>();
                foreach (var c in zone.Cells)
                    foreach (var d in GridPos.Orthogonal)
                    {
                        var w = c + d;
                        if (ctx.KindAt(w) != TileKind.Wall || !ctx.In(w) || ctx.DoorCell[ctx.I(w)]) continue;
                        var side = new GridPos(d.Y, d.X);
                        if (ctx.KindAt(w + side) != TileKind.Wall || ctx.KindAt(w - side) != TileKind.Wall) continue;
                        if (ctx.CanPlace(def, w, 0)) spots.Add(new Spot(w, d.Y != 0 ? 0 : 1));
                    }
                for (int n = 0; n < count && spots.Count > 0; n++)
                {
                    var s = spots[rng.Next(spots.Count)];
                    spots.RemoveAll(q => q.Pos.DistanceTo(s.Pos) <= 1);
                    if (ctx.CanPlace(def, s.Pos, 0)) { ctx.PlaceUnchecked(def, s.Pos, s.Rot, zone); placed++; }
                }
                return placed;
            }
            case "on_wall":
            {
                for (int n = 0; n < count; n++)
                {
                    var spots = AgainstWall(ctx, zone, def);
                    spots.RemoveAll(s =>
                    {
                        foreach (var o in ctx.Map.Objects)
                            if (o.Kind == kind && o.Pos.DistanceTo(s.Pos) <= 2) return true;
                        return false;
                    });
                    if (spots.Count == 0)
                    {
                        if (!zone.Enclosed) return placed + PlaceByRule(ctx, zone, kind, count - n, "scattered");
                        break;
                    }
                    Put(rng.Pick(spots));
                }
                return placed;
            }
            case "against_wall":
            case "corner":
            {
                for (int n = 0; n < count; n++)
                {
                    var spots = AgainstWall(ctx, zone, def, cornerOnly: rule == "corner");
                    if (spots.Count == 0 && rule == "corner") spots = AgainstWall(ctx, zone, def);
                    if (spots.Count == 0) spots = Anywhere(ctx, zone, def);
                    if (spots.Count == 0) break;
                    if (kind == "fireplace" && zone.Enclosed)
                    {
                        // A hearth is the room's focal point: the middle of a wall, not a corner.
                        int bestD = int.MaxValue;
                        foreach (var s in spots) bestD = Math.Min(bestD, Dist2(FootCentre(def, s), centre));
                        spots = spots.FindAll(s => Dist2(FootCentre(def, s), centre) == bestD);
                    }
                    Put(rng.Pick(spots));
                }
                return placed;
            }
            case "center":
            {
                // Long furniture lies along the room, and several of a kind stand apart (room for seats between them).
                int along = def.W == def.H ? -1 : (zone.Zone.W >= zone.Zone.H) == (def.W > def.H) ? 0 : 1;
                for (int n = 0; n < count; n++)
                {
                    var spots = Anywhere(ctx, zone, def);
                    if (def.BlocksMove && def.W * def.H > 1)
                    {
                        var apart = spots.FindAll(s =>
                        {
                            if (along >= 0 && (s.Rot & 1) != along) return false;
                            bool swap = (s.Rot & 1) == 1;
                            int w = swap ? def.H : def.W, h = swap ? def.W : def.H;
                            foreach (var o in ctx.Map.Objects)
                            {
                                if (o.Kind != kind || ctx.T(o.Pos).Zone != zone.Index) continue;
                                bool oswap = (o.Rot & 1) == 1;
                                int ow = oswap ? o.H : o.W, oh = oswap ? o.W : o.H;
                                int gx = Math.Max(Math.Max(o.Pos.X - (s.Pos.X + w - 1), s.Pos.X - (o.Pos.X + ow - 1)), 0);
                                int gy = Math.Max(Math.Max(o.Pos.Y - (s.Pos.Y + h - 1), s.Pos.Y - (o.Pos.Y + oh - 1)), 0);
                                if (Math.Max(gx, gy) <= 2) return false;
                            }
                            return true;
                        });
                        if (apart.Count > 0) spots = apart;
                        else if (n > 0) break;
                    }
                    if (spots.Count == 0) break;
                    spots.Sort((a, b) =>
                    {
                        int da = Dist2(FootCentre(def, a), centre), db = Dist2(FootCentre(def, b), centre);
                        if (da != db) return da.CompareTo(db);
                        if (a.Pos.Y != b.Pos.Y) return a.Pos.Y.CompareTo(b.Pos.Y);
                        if (a.Pos.X != b.Pos.X) return a.Pos.X.CompareTo(b.Pos.X);
                        return a.Rot.CompareTo(b.Rot);
                    });
                    Put(spots[rng.Next(Math.Min(2, spots.Count))]);
                }
                return placed;
            }
            case "ring":
            {
                var spots = Anywhere(ctx, zone, def);
                double radius = Math.Max(2, Math.Min(zone.Zone.W, zone.Zone.H) / 2.0 - 1 - (Math.Max(def.W, def.H) - 1));
                double a0 = rng.NextDouble();
                for (int n = 0; n < count; n++)
                {
                    var (ux, uy) = GenContext.Circle(a0 + n / (double)count);
                    var target = new GridPos((int)Math.Round(centre.X + ux * radius), (int)Math.Round(centre.Y + uy * radius));
                    Spot? best = null;
                    int bestD = 10;
                    foreach (var s in spots)
                    {
                        int d = Dist2(FootCentre(def, s), target);
                        if (d < bestD && ctx.CanPlace(def, s.Pos, s.Rot, zone)) { bestD = d; best = s; }
                    }
                    if (best != null) Put(best.Value);
                }
                if (placed < count) placed += PlaceByRuleScattered(ctx, zone, def, count - placed);
                return placed;
            }
            case "line":
            {
                // Evenly along the longer way of the zone, on whichever parallel leaves them straightest.
                bool wide = zone.Zone.W >= zone.Zone.H;
                int length = wide ? zone.Zone.W : zone.Zone.H, breadth = wide ? zone.Zone.H : zone.Zone.W;
                var spots = Anywhere(ctx, zone, def);
                List<GridPos> Along(int across) => Enumerable.Range(0, count).Select(n => (int)Math.Floor((n + 0.5) * length / count))
                    .Select(t => wide ? new GridPos(zone.Zone.X + t, zone.Zone.Y + across) : new GridPos(zone.Zone.X + across, zone.Zone.Y + t)).ToList();
                var line = Enumerable.Range(0, breadth).Select(Along)
                    .OrderBy(cells => cells.Sum(t => spots.Count == 0 ? 16 : Math.Min(16, spots.Min(s => Dist2(FootCentre(def, s), t))))).FirstOrDefault() ?? new();
                foreach (var target in line)
                {
                    Spot? best = null;
                    int bestD = 10;
                    foreach (var s in spots)
                    {
                        int d = Dist2(FootCentre(def, s), target);
                        if (d < bestD && ctx.CanPlace(def, s.Pos, s.Rot, zone)) { bestD = d; best = s; }
                    }
                    if (best != null) Put(best.Value);
                }
                if (placed < count) placed += PlaceByRuleScattered(ctx, zone, def, count - placed);
                return placed;
            }
            case "rows":
            {
                int stepX = def.BlocksMove ? def.W + 1 : 1, stepY = def.H + 1;
                int ox = rng.Next(stepX), oy = rng.Next(stepY);
                var spots = new List<Spot>();
                foreach (var c in zone.Cells)
                {
                    if ((c.X - zone.Zone.X + ox) % stepX != 0 || (c.Y - zone.Zone.Y + oy) % stepY != 0) continue;
                    if (def.BlocksMove && WallDistance(ctx, zone, c) < 2) continue;
                    spots.Add(new Spot(c, 0));
                }
                spots.Sort((a, b) => a.Pos.Y != b.Pos.Y ? a.Pos.Y.CompareTo(b.Pos.Y) : a.Pos.X.CompareTo(b.Pos.X));
                int startAt = spots.Count > count ? rng.Next(spots.Count - count + 1) : 0;
                for (int k = 0; k < spots.Count && placed < count; k++)
                {
                    var s = spots[(startAt + k) % spots.Count];
                    if (ctx.CanPlace(def, s.Pos, s.Rot, zone)) Put(s);
                }
                if (placed < Math.Min(count, 2)) placed += PlaceByRuleScattered(ctx, zone, def, Math.Min(count, 2) - placed);
                return placed;
            }
            case "symmetric":
            {
                bool mirrorX = zone.Zone.W >= zone.Zone.H;
                var inset = new List<GridPos>();
                foreach (var c in zone.Cells)
                    if (WallDistance(ctx, zone, c) == 2) inset.Add(c);
                int pairs = count / 2;
                for (int n = 0, tries = 0; n < pairs && tries < 40 && inset.Count > 0; tries++)
                {
                    var a = inset[rng.Next(inset.Count)];
                    var b = mirrorX ? new GridPos(2 * zone.Zone.X + zone.Zone.W - 1 - a.X, a.Y) : new GridPos(a.X, 2 * zone.Zone.Y + zone.Zone.H - 1 - a.Y);
                    if (a == b || a.DistanceTo(b) < 2 || !inset.Contains(b)) continue;
                    bool crowded = false;
                    foreach (var o in ctx.Map.Objects)
                        if (o.Kind == kind && (o.Pos.DistanceTo(a) <= 1 || o.Pos.DistanceTo(b) <= 1)) crowded = true;
                    if (crowded || !ctx.CanPlace(def, a, 0, zone)) continue;
                    var first = ctx.TryPlace(kind, a, 0, zone);
                    if (first == null) continue;
                    if (ctx.TryPlace(kind, b, 0, zone) == null)
                    {
                        // Undo the lone half so the pair stays symmetric.
                        ctx.Map.Objects.Remove(first);
                        foreach (var c in first.Cells()) { ctx.Blocked[ctx.I(c)] = false; ctx.Layers[ctx.I(c)] &= (byte)~GenContext.LayerOf(def); }
                        continue;
                    }
                    placed += 2;
                    n++;
                }
                if (placed < count) placed += PlaceByRule(ctx, zone, kind, count - placed, def.BlocksMove ? "against_wall" : "scattered");
                return placed;
            }
            default:
                return PlaceByRuleScattered(ctx, zone, def, count);
        }
    }

    private static int PlaceByRuleScattered(GenContext ctx, ZonePlan zone, ObjectKindDef def, int count)
    {
        int placed = 0;
        for (int n = 0; n < count; n++)
        {
            var spots = Anywhere(ctx, zone, def);
            if (def.Tags.Contains("wet")) spots.RemoveAll(s => ctx.T(s.Pos).Kind == TileKind.Floor && HasWater(ctx, zone));
            if (spots.Count == 0) break;
            var s2 = ctx.Rng.Pick(spots);
            if (ctx.TryPlace(def.Key, s2.Pos, s2.Rot, zone) != null) placed++;
        }
        return placed;
    }

    private static bool HasWater(GenContext ctx, ZonePlan zone)
    {
        foreach (var c in zone.Cells) if (ctx.T(c).Kind == TileKind.ShallowWater) return true;
        return false;
    }

    private static int Dist2(GridPos a, GridPos b) => (a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y);

    /// <summary>
    /// A story that asks for "a long table", "a bunk" or "a bench" in a room means the room is furnished with them,
    /// not that it holds exactly one: indoors, things that come in groups are multiplied by the room's size, and
    /// benches go to the long tables when the room has any.
    /// </summary>
    private static (int Count, string? Rule) RequestedGroup(GenContext ctx, ZonePlan zone, string kind, int area)
    {
        if (!zone.Enclosed) return (1, null);
        switch (kind)
        {
            case "long_table": return (Math.Clamp(1 + area / 45, 1, 3), null);
            case "round_table": case "table": return (Math.Clamp(1 + area / 60, 1, 3), null);
            case "bunk_bed": case "bed": case "cot": case "bedroll": return (Math.Clamp(area / 6, 1, 8), null);
            case "crate": case "barrel": case "sack": return (Math.Clamp(1 + area / 40, 1, 3), null);
            case "bench": case "chair": case "stool":
            {
                foreach (string table in new[] { "long_table", "round_table", "table" })
                {
                    int cells = 0;
                    foreach (var o in ctx.Map.Objects)
                        if (o.Kind == table && ctx.T(o.Pos).Zone == zone.Index) cells += o.W * o.H;
                    if (cells > 0) return (Math.Clamp(table == "long_table" && kind == "bench" ? cells * 2 : cells * 3, 2, 18), "near:" + table);
                }
                return (1, null);
            }
            default: return (1, null);
        }
    }

    private const int MostTold = 14;

    /// <summary>Writing the story tells of goes on a real wall, one that looks towards the player if there is any. No wall, no writing.</summary>
    private static void CutLetters(GenContext ctx, ZonePlan zone)
    {
        if (ctx.Catalog.FindObjectKind("inscription") is not { } def) return;
        // The part of a cave a zone covers may lie clear of the rock: then the nearest wall serves.
        var spots = new List<Spot>();
        for (int reach = 0; reach <= 6 && spots.Count == 0; reach += 3)
            for (int y = 0; y < ctx.Map.Height; y++)
                for (int x = 0; x < ctx.Map.Width; x++)
                {
                    var c = new GridPos(x, y);
                    if (!ctx.T(c).Walkable || !zone.Cells.Any(z => z.DistanceTo(c) <= reach)) continue;
                    for (int rot = 0; rot < 4; rot++)
                    {
                        var back = rot switch { 0 => new GridPos(x, y - 1), 2 => new GridPos(x, y + 1), 1 => new GridPos(x + 1, y), _ => new GridPos(x - 1, y) };
                        if (ctx.In(back) && ctx.IsSolid(back) && !ctx.DoorCell[ctx.I(back)] && ctx.CanPlace(def, c, rot)) spots.Add(new Spot(c, rot));
                    }
                }
        if (spots.Count == 0) { ctx.Report.Warn($"Zone '{zone.Request.Id}' tells of carved writing; it has no wall for it."); return; }
        var facing = spots.Where(s => s.Rot == 0).ToList();
        if (facing.Count == 0) facing = spots.Where(s => s.Rot != 2).ToList();
        // As long a stretch as there is, up to three panels side by side.
        if (facing.Count == 0) facing = spots;
        List<Spot> Run(Spot s)
        {
            var run = new List<Spot> { s };
            for (int k = 1; k < 3; k++)
            {
                var next = new Spot(s.Rot is 0 or 2 ? new GridPos(s.Pos.X + k, s.Pos.Y) : new GridPos(s.Pos.X, s.Pos.Y + k), s.Rot);
                if (!facing.Contains(next)) break;
                run.Add(next);
            }
            return run;
        }
        var runs = facing.Select(Run).ToList();
        int longest = runs.Max(r => r.Count);
        foreach (var at in ctx.Rng.Pick(runs.Where(r => r.Count == longest).ToList())) ctx.TryPlace(def.Key, at.Pos, at.Rot);
    }

    private static void ZoneProps(GenContext ctx, ZonePlan zone)
    {
        var rng = ctx.Rng;
        var purpose = zone.Request.Purpose;
        int area = zone.Cells.Count;
        if (area == 0) return;
        bool hasPillars = ctx.Map.Objects.Exists(o => o.Kind == "pillar" && ctx.T(o.Pos).Zone == zone.Index);
        // Story-requested props first: they have priority for space.
        var counted = new HashSet<string>(StringComparer.Ordinal);
        foreach (string kind in zone.Request.Props)
        {
            var (want, groupRule) = RequestedGroup(ctx, zone, kind, area);
            // The story says how many there are: that many, as far as the ground holds them.
            if (ctx.Catalog.FindObjectKind(kind) is { } sort && ToldCounts.Read(zone.Request.Description, kind) is { } told && counted.Add(kind))
            {
                int room = Math.Max(1, area / (sort.W * sort.H * (sort.BlocksMove ? 5 : 3)));
                want = Math.Min(told.Count, Math.Min(room, MostTold));
                bool line = told.InLine || kind == "standing_stone" && zone.Request.HasTag("boundary");
                if (line && !zone.Enclosed) groupRule = "line";
                if (want < told.Count) ctx.Report.Warn($"Zone '{zone.Request.Id}' tells of {told.Count} '{kind}'; there is room for {want}.");
            }
            int got = PlaceByRule(ctx, zone, kind, want, groupRule);
            if (got == 0 && ctx.Catalog.FindObjectKind(kind) is { } def)
            {
                got = PlaceByRuleScattered(ctx, zone, def, 1);
                if (got == 0) ctx.Report.Warn($"Could not place requested prop '{kind}' in zone '{zone.Request.Id}'.");
            }
        }
        if (ToldCounts.Writing(zone.Request.Description) && !ctx.Map.Objects.Exists(o => o.Kind == "inscription" && ctx.T(o.Pos).Zone == zone.Index)) CutLetters(ctx, zone);
        foreach (var rule in purpose.Props)
        {
            if (counted.Contains(rule.Kind)) continue;
            if (rule.Kind == "pillar" && hasPillars) continue;
            // A place has one well and one notice board; the purpose's own list does not add another to one already standing.
            if (rule.Kind is "well" or "fountain" or "notice_board" && ctx.Map.Objects.Exists(o => o.Kind == rule.Kind)) continue;
            // A camp sits round one fire: the one the story asked for is it.
            if (rule.Kind is "campfire" or "bonfire" && ctx.Map.Objects.Exists(o => o.Kind == rule.Kind && ctx.T(o.Pos).Zone == zone.Index)) continue;
            int n = rng.Range(rule.Min, rule.Max);
            // Small rooms take fewer optional props; the minimum is honoured where physically possible.
            int cap = Math.Max(rule.Min, area / 6);
            n = Math.Min(n, Math.Max(cap, 1));
            // Big rooms take proportionally more of the things that come in groups (tables and their seats,
            // crates, beds in rows), so a large common room is not a bare hall with four chairs.
            if (area > 70 && rule.Max >= 2 && (rule.Place is null or "scattered" or "rows" or "against_wall" || rule.Place.StartsWith("near:", StringComparison.Ordinal)))
                n = Math.Min(n * 3, (int)Math.Round(n * (area / 70.0)));
            if (n <= 0) continue;
            PlaceByRule(ctx, zone, rule.Kind, n, rule.Place);
        }
    }

    // ------------------------------------------------------------------ features, lights, clutter

    private static readonly Dictionary<string, (string Kind, double Per1000)[]> FeatureScatter = new()
    {
        ["overgrown"] = new[] { ("vines", 14.0), ("roots", 10.0), ("fern", 12.0), ("mushroom_cluster", 5.0), ("bush", 4.0) },
        ["mushrooms"] = new[] { ("mushroom_cluster", 16.0), ("glow_mushrooms", 9.0), ("giant_mushroom", 3.0) },
        ["crystals"] = new[] { ("crystal", 9.0), ("glow_crystal", 6.0) },
        ["webs"] = new[] { ("cobweb", 22.0), ("web_cocoon", 5.0) },
        ["bones"] = new[] { ("bones", 16.0), ("skull_pile", 3.0), ("skeleton_remains", 3.0) },
        ["rubble"] = new[] { ("rubble", 18.0), ("debris", 6.0) },
        ["boulders"] = new[] { ("boulder", 8.0), ("rock", 10.0) },
        ["fallen_trees"] = new[] { ("log", 10.0), ("stump", 6.0) },
        ["wildflowers"] = new[] { ("flowers", 30.0) },
        ["statues"] = new[] { ("statue", 3.0), ("broken_statue", 1.5) },
    };

    private static void FeatureDressing(GenContext ctx)
    {
        var rng = ctx.Rng;
        foreach (string feature in ctx.Spec.Features)
            if (FeatureScatter.TryGetValue(feature, out var rules))
                foreach (var (kind, per) in rules) ScatterKind(ctx, kind, per);

        if (ctx.HasFeature("campfire") && !ctx.Map.Objects.Exists(o => o.Kind == "campfire"))
        {
            var zone = ctx.Zones.Find(z => z.Request.Purpose.Key is "clearing" or "cavern" or "ruined_room" && z.Cells.Count >= 12)
                       ?? ctx.Zones.OrderByDescending(z => z.Cells.Count).FirstOrDefault();
            if (zone != null && PlaceByRule(ctx, zone, "campfire", 1, "center") > 0)
            {
                PlaceByRule(ctx, zone, "log", 2, "near:campfire");
                PlaceByRule(ctx, zone, "bedroll", rng.Range(1, 3), "near:campfire");
            }
        }
        if (ctx.HasFeature("well") && !ctx.Map.Objects.Exists(o => o.Kind == "well"))
        {
            var zone = ctx.Zones.Find(z => z.Request.Purpose.Key is "kitchen" or "cellar" or "clearing" or "garden" or "farmyard")
                       ?? ctx.Zones.OrderByDescending(z => z.Cells.Count).FirstOrDefault();
            if (zone != null && PlaceByRule(ctx, zone, "well", 1, "center") == 0) ctx.Report.Warn("No room for the well.");
        }
        if (ctx.HasFeature("pillars"))
            foreach (var zone in ctx.Zones)
                if (zone.Enclosed && zone.Cells.Count >= 40 && !ctx.Map.Objects.Exists(o => o.Kind == "pillar" && ctx.T(o.Pos).Zone == zone.Index))
                    PlaceByRule(ctx, zone, "pillar", 4, "symmetric");
        if (ctx.HasFeature("statues"))
            foreach (var zone in ctx.Zones.OrderByDescending(z => z.Cells.Count).Take(2))
                PlaceByRule(ctx, zone, "statue", 2, "symmetric");
        if (ctx.HasFeature("traps"))
        {
            int traps = 2 + ctx.W * ctx.H / 500;
            string[] kinds = { "pressure_plate", "trap_spikes", "tripwire", "pit_trap", "rune_trap" };
            var cells = new List<GridPos>();
            for (int i = 0; i < ctx.Map.Tiles.Length; i++)
            {
                var p = ctx.P(i);
                if (ctx.Map.Tiles[i].Kind == TileKind.Floor && !ctx.DoorCell[i] && !ctx.SpawnAt(p) && (ctx.Layers[i] & GenContext.LayerGround) == 0
                    && (ctx.Arrival is not { } a || a.DistanceTo(p) > 6)) cells.Add(p);
            }
            for (int n = 0; n < traps && cells.Count > 0; n++)
            {
                var p = cells[rng.Next(cells.Count)];
                var o = ctx.TryPlace(rng.Pick(kinds), p, 0, null, allowKeep: true);
                if (o == null) continue;
                o.SetFlag("hidden", true);
                o.SetFlag("armed", true);
                o.State["dc"] = "13";
                if (!o.Tags.Contains("trapped")) o.Tags.Add("trapped");
            }
        }
        if (ctx.HasFeature("overgrown"))
        {
            for (int i = 0; i < ctx.Map.Tiles.Length; i++)
            {
                ref Tile t = ref ctx.Map.Tiles[i];
                var p = ctx.P(i);
                if (t.Kind != TileKind.Floor || ctx.Noise2.At(p.X + 9, p.Y + 77, 5) < 0.52) continue;
                if (t.Surface is Surface.Stone or Surface.Flagstone or Surface.Cobble or Surface.Rock) t.Surface = Surface.Moss;
                else if (t.Surface == Surface.Grass) t.Surface = Surface.TallGrass;
            }
        }
        if (ctx.HasFeature("fog_bank") || ctx.HasFeature("thick_fog"))
        {
            bool all = ctx.HasFeature("thick_fog");
            for (int i = 0; i < ctx.Map.Tiles.Length; i++)
            {
                var p = ctx.P(i);
                if (ctx.Map.Tiles[i].Kind is TileKind.Wall or TileKind.Void) continue;
                if (all || ctx.Noise.At(p.X + 400, p.Y + 3, 9) > 0.58) ctx.Map.Tiles[i].Flags |= TileFlags.LightlyObscured;
            }
        }
    }

    private static bool IsLight(MapObject o) => o.LightRadius > 0 && !(o.State.TryGetValue("lit", out var v) && v == "false");

    private static void Lights(GenContext ctx)
    {
        if (ctx.Outdoors || ctx.Family == "cave") return;
        var rng = ctx.Rng;
        var torch = ctx.Catalog.FindObjectKind("torch_wall");
        if (torch == null) return;
        string mood = ctx.Spec.Mood;
        double zoneChance = mood is "abandoned" or "desolate" or "eerie" or "oppressive" ? 0.55 : 0.9;
        foreach (var zone in ctx.Zones)
        {
            if (!zone.Enclosed || zone.Cells.Count == 0) continue;
            bool lit = false;
            foreach (var o in ctx.Map.Objects)
                if (IsLight(o) && ctx.In(o.Pos) && ctx.T(o.Pos).Zone == zone.Index && (o.LightRadius >= 15 || zone.Cells.Count <= 12)) { lit = true; break; }   // a candle does not light a room
            if (zone.Request.HasTag("dark"))
            {
                foreach (var o in ctx.Map.Objects)
                    if (o.LightRadius > 0 && ctx.In(o.Pos) && ctx.T(o.Pos).Zone == zone.Index) o.SetFlag("lit", false);
                continue;
            }
            if (lit && !zone.Request.HasTag("lit")) continue;
            if (!zone.Request.HasTag("lit") && !rng.Chance(zoneChance)) continue;
            PlaceByRule(ctx, zone, "torch_wall", 1 + zone.Cells.Count / 45, "on_wall");
        }
        // Corridors: a torch every few cells where there is wall to hang it on.
        var lights = new List<GridPos>();
        foreach (var o in ctx.Map.Objects) if (IsLight(o)) lights.Add(o.Pos);
        int spacing = mood is "abandoned" or "desolate" ? 11 : 7;
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            if (!ctx.PathCell[i] || ctx.Map.Tiles[i].Kind != TileKind.Floor || ctx.Map.Tiles[i].Zone >= 0 || ctx.DoorCell[i]) continue;
            if ((ctx.Map.Tiles[i].Flags & TileFlags.Roofed) != 0 && false) continue;
            var p = ctx.P(i);
            if (ctx.Map.Tiles[i].Surface == Surface.Cobble && ctx.Family == "interior") continue; // doorstep outside
            int rot = -1;
            if (ctx.IsSolid(new GridPos(p.X, p.Y - 1))) rot = 0;
            else if (ctx.IsSolid(new GridPos(p.X + 1, p.Y))) rot = 1;
            else if (ctx.IsSolid(new GridPos(p.X, p.Y + 1))) rot = 2;
            else if (ctx.IsSolid(new GridPos(p.X - 1, p.Y))) rot = 3;
            if (rot < 0) continue;
            bool near = false;
            foreach (var l in lights) if (l.DistanceTo(p) < spacing) { near = true; break; }
            if (near || !ctx.CanPlace(torch, p, rot)) continue;
            ctx.PlaceUnchecked(torch, p, rot);
            lights.Add(p);
        }
    }

    private static void Scatter(GenContext ctx)
    {
        foreach (var rule in ctx.Kind.Scatter) ScatterKind(ctx, rule.Kind, rule.Per1000);
    }

    private static void ScatterKind(GenContext ctx, string kind, double per1000)
    {
        var def = ctx.Catalog.FindObjectKind(kind);
        if (def == null || per1000 <= 0) return;
        var rng = ctx.Rng;
        bool wallMounted = def.Tags.Contains("wall_mounted");
        bool needsWall = wallMounted || (!ctx.Outdoors && def.Place is "against_wall" or "corner");
        bool wet = def.Tags.Contains("wet");
        var cells = new List<GridPos>();
        int openCount = 0;
        for (int i = 0; i < ctx.Map.Tiles.Length; i++)
        {
            ref Tile t = ref ctx.Map.Tiles[i];
            if (!t.Walkable) continue;
            openCount++;
            if (ctx.DoorCell[i]) continue;
            var p = ctx.P(i);
            bool water = t.Kind != TileKind.Floor;
            if (water != wet && !(wet && kind == "reeds")) { if (water || wet) continue; }
            if (t.Kind == TileKind.DeepWater) continue;
            if (ctx.Outdoors)
            {
                if ((t.Flags & TileFlags.Roofed) != 0 || ctx.PathCell[i]) continue;
                if (t.Zone >= 0 && def.BlocksMove) continue;
            }
            else if (def.BlocksMove && t.Zone < 0 && (ctx.Family != "cave" || ctx.PathCell[i])) continue;
            if (needsWall)
            {
                bool wall = false;
                foreach (var d in GridPos.Orthogonal) if (ctx.IsSolid(p + d) && !(ctx.In(p + d) && ctx.DoorCell[ctx.I(p + d)])) { wall = true; break; }
                if (!wall) continue;
            }
            cells.Add(p);
        }
        if (cells.Count == 0) return;
        int count = (int)Math.Round(openCount * per1000 / 1000.0 * (0.7 + rng.NextDouble() * 0.6));
        for (int n = 0, tries = 0; n < count && tries < count * 6 + 10; tries++)
        {
            var p = cells[rng.Next(cells.Count)];
            int rot = 0;
            if (needsWall)
            {
                if (ctx.IsSolid(new GridPos(p.X, p.Y - 1))) rot = 0;
                else if (ctx.IsSolid(new GridPos(p.X + 1, p.Y))) rot = 1;
                else if (ctx.IsSolid(new GridPos(p.X, p.Y + 1))) rot = 2;
                else rot = 3;
                if (def.W != def.H) rot = rng.Next(2);
            }
            else if (def.W != def.H) rot = rng.Next(2);
            if (wallMounted)
            {
                bool crowded = false;
                foreach (var o in ctx.Map.Objects) if (o.Kind == kind && o.Pos.DistanceTo(p) <= 2) { crowded = true; break; }
                if (crowded) continue;
            }
            if (ctx.TryPlace(kind, p, rot) != null) n++;
        }
    }

    // ------------------------------------------------------------------ finish

    private static void Finish(GenContext ctx)
    {
        var rng = ctx.Rng;
        var map = ctx.Map;
        bool indoor = !ctx.Outdoors;
        // Somebody sweeps a temple in use; a sunken or defiled one is left to the damp.
        bool kept = ctx.Spec.Kind == "temple" && (ctx.Spec.Theme is null or "" or "marble_temple" or "sun_temple");
        for (int i = 0; i < map.Tiles.Length; i++)
        {
            ref Tile t = ref map.Tiles[i];
            if (indoor && t.Kind != TileKind.Void && t.Kind != TileKind.Wall && !(ctx.Family == "interior" && t.Zone < 0 && t.Surface == Surface.Cobble && ctx.PathCell[i]))
                t.Flags |= TileFlags.Roofed;
            // Subtle wear on plain masonry so large floors are not uniform.
            if (indoor && !kept && ctx.Family is "rooms" or "cave" && t.Kind == TileKind.Floor && t.Surface is Surface.Stone or Surface.Flagstone or Surface.Rock)
            {
                var p = ctx.P(i);
                if (ctx.Noise2.At(p.X + 500, p.Y + 500, 4) > 0.7) t.Surface = Surface.Moss;
            }
            if (t.Kind == TileKind.Void) t.Zone = -1;
            t.Variant = (byte)rng.Next(256);
        }
        map.CosmeticSeed = ((ulong)rng.NextUInt() << 32) | rng.NextUInt();

        var spec = ctx.Spec;
        var amb = map.Ambience;
        amb.Outdoors = ctx.Outdoors;
        amb.TimeOfDay = spec.TimeOfDay;
        amb.Weather = spec.Weather;
        amb.Mood = spec.Mood;
        amb.SoundBed = ctx.Kind.SoundBed;
        amb.BaseLight = Daylight.BaseLight(ctx.Outdoors, ctx.Kind.BaseLight, spec.TimeOfDay, spec.Weather);
        double fog = ctx.Kind.Fog;
        if (spec.Weather == "fog" && ctx.Outdoors) fog += 0.4;   // the fog stays outside
        if (ctx.HasFeature("fog_bank")) fog += 0.2;
        if (ctx.HasFeature("thick_fog")) fog += 0.5;
        amb.Fog = Math.Round(Math.Min(1, fog), 2);

        foreach (var plan in ctx.Zones) ctx.UpdateBounds(plan);
    }
}
