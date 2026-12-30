using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;

namespace DmGame.World;

/// <summary>
/// Winter set dressing: where the snow has been trodden (paths between the places people use, rings round fires
/// and tents, sledge ruts), drifts banked against things, and extra barges frozen in along the shore. All of it
/// is cosmetic and derived from the map; nothing here blocks a cell the rules call walkable.
/// </summary>
public sealed partial class LevelBuilder
{
    private const int TreadP = 8;                      // tread map pixels per cell (0.25 m)
    private ImageTexture? _treadMap;
    private static readonly HashSet<string> QuietZones = new(StringComparer.Ordinal)
        { "clearing", "pool", "grove", "meadow", "field", "pond", "glade", "thicket", "wilds", "lake", "marsh", "reed_bed" };
    private static readonly HashSet<string> GatheringKinds = new(StringComparer.Ordinal)
    {
        "campfire", "fire_pit", "bonfire", "tent", "pavilion", "well", "notice_board", "bench", "stall", "water_trough", "hitching_post",
        "bedroll", "cart", "wagon", "supply_pile", "woodpile", "door", "gate", "signpost", "lamp_post", "boat", "cauldron", "barrel", "crate",
    };

    private bool SnowOnGround => !(_theme.Family == "cave") && _map.Ambience.Outdoors && _theme.Terrain.Snow > 0.01f;

    /// <summary>R8, <see cref="TreadP"/> px per cell: 0 untouched snow … 1 worn through to the ground.</summary>
    private ImageTexture BuildTreadMap()
    {
        int w = W * TreadP, h = H * TreadP;
        var a = new float[w * h];
        void Disc(float cx, float cy, float r, float v)
        {
            int x0 = Math.Max(0, (int)(cx - r)), x1 = Math.Min(w - 1, (int)(cx + r) + 1), y0 = Math.Max(0, (int)(cy - r)), y1 = Math.Min(h - 1, (int)(cy + r) + 1);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / Mathf.Max(r, 0.01f);
                    if (d < 1f) a[y * w + x] = Mathf.Max(a[y * w + x], v * (1f - d * d * d));
                }
        }
        void Line(Vector2 p, Vector2 q, float r, float v)
        {
            int n = Math.Max(1, (int)(p.DistanceTo(q) / Mathf.Max(r * 0.5f, 0.4f)));
            for (int k = 0; k <= n; k++) { var c = p.Lerp(q, (float)k / n); Disc(c.X, c.Y, r, v); }
        }
        Vector2 Px(GridPos c) => new((c.X + 0.5f) * TreadP, (c.Y + 0.5f) * TreadP);

        // 1. Roads and yards the map itself calls bare ground, and the zones people live in.
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var t = _map.Tiles[y * W + x];
                if (t.Kind != TileKind.Floor) continue;
                float v = t.Surface is Surface.Dirt or Surface.Gravel or Surface.Cobble or Surface.Mud or Surface.Flagstone ? 0.55f : 0f;
                if (t.Zone >= 0 && t.Zone < _map.Zones.Count && !QuietZones.Contains(_map.Zones[t.Zone].Kind)) v = Mathf.Max(v, 0.2f + 0.25f * Hash.F(x, y, _seed ^ 0x7E));
                if (v > 0) Disc((x + 0.5f) * TreadP, (y + 0.5f) * TreadP, TreadP * 0.75f, v);
            }

        // 2. Footpaths: from every used zone to its nearest neighbour and to the nearest way out.
        var targets = new List<GridPos>();
        var used = _map.Zones.Where(z => !QuietZones.Contains(z.Kind)).Select(z => z.Center).Where(c => In(c.X, c.Y)).ToList();
        foreach (var e in _map.Exits) if (e.Cells.Count > 0) targets.Add(e.Cells[e.Cells.Count / 2]);
        foreach (var sp in _map.Spawns) if (sp.Tag == "party") { targets.Add(sp.Pos); break; }
        var routes = new List<(GridPos From, GridPos To)>();
        for (int i = 0; i < used.Count; i++)
        {
            GridPos? best = null; int bd = int.MaxValue;
            for (int j = 0; j < used.Count; j++) { if (j == i) continue; int d = used[i].DistanceTo(used[j]); if (d < bd && (j > i || d > 0)) { bd = d; best = used[j]; } }
            if (best != null) routes.Add((used[i], best.Value));
        }
        foreach (var tg in targets)
        {
            if (used.Count == 0) break;
            routes.Add((tg, used.OrderBy(u => u.DistanceTo(tg)).First()));
        }
        int rk = 0;
        foreach (var (from, to) in routes.Take(14))
        {
            var path = WalkPath(from, to);
            if (path == null || path.Count < 2) continue;
            // loosen the staircase the grid search makes, and let the path wander a little
            var pts = path.Where((_, k) => k % 2 == 0 || k == path.Count - 1).Select(Px).ToList();
            for (int k = 1; k < pts.Count - 1; k++)
                pts[k] = (pts[k - 1] + pts[k] * 2 + pts[k + 1]) / 4 + new Vector2(Hash.F(k, rk, _seed ^ 0x91) - 0.5f, Hash.F(k, rk, _seed ^ 0x92) - 0.5f) * TreadP * 0.5f;
            for (int k = 1; k < pts.Count; k++) Line(pts[k - 1], pts[k], TreadP * (0.55f + 0.2f * Hash.F(k, rk, _seed ^ 0x93)), 0.72f);
            rk++;
        }

        // 3. Where people stand about: fires, tent mouths, the well, doors; and what sledges leave behind them.
        foreach (var o in _map.Objects)
        {
            if (!GatheringKinds.Contains(o.Kind) || o.Flag("hidden")) continue;
            bool swap = (o.Rot & 1) == 1;
            float fw = swap ? o.H : o.W, fh = swap ? o.W : o.H;
            var c = new Vector2((o.Pos.X + fw * 0.5f) * TreadP, (o.Pos.Y + fh * 0.5f) * TreadP);
            float r = o.Kind switch { "campfire" or "fire_pit" or "bonfire" => 2.2f, "well" or "tent" or "pavilion" => 1.6f, "door" or "gate" => 1.3f, _ => 1.0f } * TreadP * (0.5f + Mathf.Max(fw, fh) * 0.25f);
            Disc(c.X, c.Y, r, o.Kind is "barrel" or "crate" or "lamp_post" ? 0.45f : 0.7f);
            if (o.Kind is "cart" or "wagon" or "supply_pile")
            {
                // two runner tracks trailing off behind, curving a little
                uint os = Hash.Str(o.Id) ^ _seed;
                float yaw = -Mathf.Pi / 2 * o.Rot + (o.Kind == "wagon" ? Mathf.Pi / 2 : 0f);
                var dir = new Vector2(-Mathf.Cos(yaw), Mathf.Sin(yaw));
                float len = (5f + 6f * Hash.F(os ^ 0x31)) * TreadP * 0.5f, bend = (Hash.F(os ^ 0x32) - 0.5f) * 0.5f, half = (o.Kind == "wagon" ? 0.65f : 0.5f) * TreadP * 0.5f;
                Vector2 p = c, d = dir;
                for (float s = 0; s < len; s += 2f)
                {
                    var nx = new Vector2(-d.Y, d.X);
                    float fade = 1f - s / len;
                    Disc(p.X + nx.X * half, p.Y + nx.Y * half, 0.75f, 0.95f * (0.4f + 0.6f * fade));
                    Disc(p.X - nx.X * half, p.Y - nx.Y * half, 0.75f, 0.95f * (0.4f + 0.6f * fade));
                    d = d.Rotated(bend * 2f / len); p += d * 2f;
                }
            }
        }
        foreach (var sp in _map.Spawns) if (sp.Tag is "party" or "npc" or "ambient") Disc((sp.Pos.X + 0.5f) * TreadP, (sp.Pos.Y + 0.5f) * TreadP, TreadP * 0.9f, 0.5f);

        // Nothing treads on water, walls or the forest beyond the map.
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (K(x / TreadP, y / TreadP) != TileKind.Floor) a[y * w + x] *= 0.25f;
        var soft = (float[])a.Clone();
        BoxBlur(soft, w, h, 2);
        var data = new byte[w * h];
        for (int i = 0; i < w * h; i++) data[i] = (byte)(Mathf.Clamp(Mathf.Max(a[i] * 0.6f, soft[i]), 0, 1) * 255);
        var img = Image.CreateFromData(w, h, false, Image.Format.R8, data);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>Shortest walk over floor cells (8 directions), or null.</summary>
    private List<GridPos>? WalkPath(GridPos from, GridPos to)
    {
        if (!In(from.X, from.Y) || !In(to.X, to.Y)) return null;
        var prev = new int[W * H]; Array.Fill(prev, -2);
        var q = new Queue<GridPos>();
        q.Enqueue(from); prev[from.Y * W + from.X] = -1;
        bool Ok(GridPos p) => In(p.X, p.Y) && K(p.X, p.Y) is TileKind.Floor or TileKind.ShallowWater;
        while (q.Count > 0)
        {
            var p = q.Dequeue();
            if (p.X == to.X && p.Y == to.Y) break;
            foreach (var d in GridPos.Neighbours8)
            {
                var n = new GridPos(p.X + d.X, p.Y + d.Y);
                if (!Ok(n) && !(n.X == to.X && n.Y == to.Y && In(n.X, n.Y))) continue;
                if (prev[n.Y * W + n.X] != -2) continue;
                if (d.X != 0 && d.Y != 0 && (!Ok(new GridPos(p.X + d.X, p.Y)) || !Ok(new GridPos(p.X, p.Y + d.Y)))) continue;
                prev[n.Y * W + n.X] = p.Y * W + p.X;
                q.Enqueue(n);
            }
        }
        if (prev[to.Y * W + to.X] == -2) return null;
        var path = new List<GridPos>();
        for (int i = to.Y * W + to.X; i >= 0; i = prev[i]) path.Add(new GridPos(i % W, i / W));
        path.Reverse();
        return path;
    }

    /// <summary>Drifts against whatever stands in the wind, and the rest of the barges locked in the ice.</summary>
    private void WinterDressing()
    {
        if (!SnowOnGround || _objectRoot == null) return;
        var snow = new MeshBuilder();
        var wind = new Vector2(0.8f, 0.6f).Normalized();   // the snow comes from the same quarter the foliage leans away from
        int n = 0;
        foreach (var o in _map.Objects)
        {
            if (n >= 220) break;
            if (!o.BlocksMove || o.Flag("hidden") || o.Tags.Contains("in_wall") || o.Tags.Contains("door")) continue;
            if (o.Kind is "campfire" or "fire_pit" or "bonfire" or "brazier" or "boat" or "tent" or "pavilion" or "well" or "bridge") continue;
            if (!In(o.Pos.X, o.Pos.Y) || K(o.Pos.X, o.Pos.Y) != TileKind.Floor) continue;
            if ((_map.Tiles[o.Pos.Y * W + o.Pos.X].Flags & TileFlags.Roofed) != 0) continue;
            bool swap = (o.Rot & 1) == 1;
            float fw = (swap ? o.H : o.W) * S, fh = (swap ? o.W : o.H) * S;
            float cx = o.Pos.X * S + fw * 0.5f, cz = o.Pos.Y * S + fh * 0.5f;
            if (_view.OnDeck(cx, cz, 1.2f)) continue;
            uint os = Hash.Str(o.Id) ^ _seed ^ 0xD81F;
            bool tree = o.Kind.StartsWith("tree", StringComparison.Ordinal) || o.Kind is "dead_tree" or "stump";
            float reach = tree ? 0.55f : Mathf.Min(fw, fh) * 0.36f;
            // the lee side collects the long drift; a low skirt goes all the way round
            float px = cx + wind.X * reach, pz = cz + wind.Y * reach;
            float len = (tree ? 0.9f : 0.7f) + 0.5f * Hash.F(os ^ 1), wid = (tree ? 0.5f : Mathf.Max(fw, fh) * 0.32f) * (0.8f + 0.4f * Hash.F(os ^ 2));
            float yaw = Mathf.Atan2(wind.X, wind.Y) + (Hash.F(os ^ 3) - 0.5f) * 0.5f;
            var along = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw));
            Mound(snow, new Vector2(px, pz) + along * len * 0.35f, along, len * 1.35f, wid * 1.45f, 0.14f + 0.12f * Hash.F(os ^ 4), os);
            if (!tree) Mound(snow, new Vector2(cx, cz), new Vector2(0, 1), fh * 0.5f + 0.45f, fw * 0.5f + 0.45f, 0.11f, os ^ 9);
            n++;
        }
        if (snow.V.Count > 0)
        {
            var mi = AddMesh("SnowDrifts", snow.ToMesh(DriftMaterial()), castShadow: false);
            mi.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        }
        if (_theme.Water.Frozen && _map.Objects.Any(o => o.Kind is "boat" or "raft" or "dock_post")) MoreBarges();
    }

    /// <summary>Drift snow in the tone of the snowy ground (the prop snow is whiter and shows as a pasted patch).</summary>
    private static StandardMaterial3D DriftMaterial() => new()
    {
        AlbedoColor = new Color(0.74f, 0.77f, 0.84f), AlbedoTexture = MaterialLibrary.Pbr("snow").Albedo, Roughness = 0.85f,
        NormalEnabled = true, NormalTexture = MaterialLibrary.Pbr("snow").Normal, NormalScale = 0.8f,
        BacklightEnabled = true, Backlight = new Color(0.08f, 0.13f, 0.22f),
    };

    /// <summary>
    /// A low heap of snow that runs out into the ground: height falls to nothing at a ragged rim with no visible edge.
    /// <paramref name="along"/> is the long axis, <paramref name="a"/> and <paramref name="b"/> the half lengths.
    /// </summary>
    private void Mound(MeshBuilder mb, Vector2 c, Vector2 along, float a, float b, float h, uint seed)
    {
        const int Rings = 6, Seg = 20;
        var side = new Vector2(along.Y, -along.X);
        float highest = _view.Terrain(c.X, c.Y) + 0.35f;   // against a rock face it lies at the foot, it does not climb
        Vector3 At(int r, int s)
        {
            float t = r / (float)Rings, ang = s * Mathf.Tau / Seg;
            float rag = 0.82f + 0.3f * Hash.Noise2(Mathf.Cos(ang) * 1.6f + 9f, Mathf.Sin(ang) * 1.6f + 9f, seed);
            var q = c + (along * (Mathf.Cos(ang) * a) + side * (Mathf.Sin(ang) * b)) * (t * rag);
            float f = 1f - t * t; f *= f;
            float y = h * f * (0.8f + 0.4f * Hash.Noise2(q.X * 2.3f, q.Y * 2.3f, seed ^ 77u));
            return new Vector3(q.X, Mathf.Min(_view.Terrain(q.X, q.Y), highest) + y - 0.03f * t * t, q.Y);
        }
        var ids = new int[(Rings + 1) * Seg];
        for (int r = 0; r <= Rings; r++)
            for (int s = 0; s < Seg; s++)
            {
                var p = At(r, s);
                var vn = Vector3.Up;
                if (r > 0)
                {
                    vn = (At(r, (s + 1) % Seg) - At(r, (s + Seg - 1) % Seg)).Cross(At(Math.Min(r + 1, Rings), s) - At(r - 1, s)).Normalized();
                    if (vn.Y < 0) vn = -vn;
                }
                ids[r * Seg + s] = mb.AddRaw(p, vn, Colors.White, default, new Vector2(p.X, p.Z) * 0.5f);
            }
        void Face(int i, int j, int k)
        {
            // front faces wind clockwise seen from above
            if ((mb.V[j] - mb.V[i]).Cross(mb.V[k] - mb.V[i]).Y > 0) mb.Tri(i, k, j); else mb.Tri(i, j, k);
        }
        for (int r = 0; r < Rings; r++)
            for (int s = 0; s < Seg; s++)
            {
                int i0 = ids[r * Seg + s], i1 = ids[r * Seg + (s + 1) % Seg], o0 = ids[(r + 1) * Seg + s], o1 = ids[(r + 1) * Seg + (s + 1) % Seg];
                Face(i0, o0, o1);
                if (r > 0) Face(i0, o1, i1);
            }
    }

    /// <summary>
    /// A moorings has more than the one boat the rules track: up to five more hulls lie frozen in along the bank,
    /// on deep-water cells only (never walkable), clear of every object.
    /// </summary>
    private void MoreBarges()
    {
        var taken = new HashSet<(int, int)>();
        foreach (var o in _map.Objects) foreach (var c in o.Cells()) taken.Add((c.X, c.Y));
        bool Deep(int x, int y) => K(x, y) == TileKind.DeepWater && !taken.Contains((x, y));
        bool Land(int x, int y) => K(x, y) == TileKind.Floor;
        var boats = _map.Objects.Where(o => o.Kind == "boat").Select(o => o.Pos).ToList();
        var spots = new List<(int X, int Y, bool AlongX, int Score)>();
        for (int y = 1; y < H - 1; y++)
            for (int x = 1; x < W - 1; x++)
                foreach (bool alongX in new[] { true, false })
                {
                    // hull footprint: 4 cells long, 2 wide (a berth's worth), all deep water
                    bool ok = true; int shore = 0;
                    for (int a = 0; a < 4 && ok; a++)
                        for (int b = 0; b < 2 && ok; b++)
                        {
                            int cx = alongX ? x + a : x + b, cy = alongX ? y + b : y + a;
                            if (!Deep(cx, cy)) { ok = false; break; }
                            for (int r = 1; r <= 3; r++)
                                foreach (var d in GridPos.Orthogonal)
                                    if (Land(cx + d.X * r, cy + d.Y * r)) { shore += 4 - r; goto next; }
                            next:;
                        }
                    if (!ok || shore < 6) continue;
                    int near = boats.Count == 0 ? 0 : boats.Min(bp => Math.Abs(bp.X - x) + Math.Abs(bp.Y - y));
                    spots.Add((x, y, alongX, shore * 3 - near));
                }
        var placed = new List<(int X, int Y)>();
        var root = new Node3D { Name = "FrozenBarges" };
        _objectRoot.AddChild(root);
        foreach (var s in spots.OrderByDescending(s => s.Score).ThenBy(s => s.Y).ThenBy(s => s.X))
        {
            if (placed.Count >= 5) break;
            if (placed.Any(p => Math.Abs(p.X - s.X) < (s.AlongX ? 5 : 3) && Math.Abs(p.Y - s.Y) < (s.AlongX ? 3 : 5))) continue;
            placed.Add((s.X, s.Y));
            uint bs = Hash.U(s.X, s.Y, _seed ^ 0xBA26);
            var pb = new PropBuilder(bs, 2 * S, 4 * S, _q);
            ProcProps.Build("barge", pb);
            var node = pb.Finish("Barge");
            float cx = (s.X + (s.AlongX ? 2f : 1f)) * S, cz = (s.Y + (s.AlongX ? 1f : 2f)) * S;
            node.Position = new Vector3(cx, _view.WaterLevel + 0.01f, cz);
            node.Rotation = new Vector3(0, (s.AlongX ? Mathf.Pi / 2 : 0f) + (Hash.F(bs ^ 5) < 0.5f ? Mathf.Pi : 0f) + (Hash.F(bs ^ 6) - 0.5f) * 0.16f, 0);
            node.Scale = Vector3.One * (1.0f + 0.15f * Hash.F(bs ^ 7));
            root.AddChild(node);
        }
    }
}
