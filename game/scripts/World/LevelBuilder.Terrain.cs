using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

public sealed partial class LevelBuilder
{
    private int _margin;
    private float[]? _rockMask;         // fine-vertex rock amount (heightfield families)
    private int[]? _openDist;           // per cell: steps to the nearest open cell (cave darkness)
    private bool[]? _occupied;

    private Tile TC(int x, int y) => _map.Tiles[Math.Clamp(y, 0, H - 1) * W + Math.Clamp(x, 0, W - 1)];
    private bool OutdoorWater(int x, int y)
    {
        int cx = Math.Clamp(x, 0, W - 1), cy = Math.Clamp(y, 0, H - 1);
        return WaterLike(cx, cy);
    }
    private float[]? _outcrop;

    /// <summary>
    /// Outdoors, 1 for rock that belongs to a real cliff and less for a small outcrop (a handful of rock cells): a
    /// two-cell "cliff" three metres tall reads as a black tower next to the party, so small clusters stay knee-to-
    /// chest high and get boulders on top (<see cref="OutcropBoulders"/>). Still impassable: that is the map's call.
    /// </summary>
    private float OutcropScale(int x, int y)
    {
        if (_outcrop == null)
        {
            _outcrop = new float[W * H];
            Array.Fill(_outcrop, 1f);
            var seen = new bool[W * H];
            var stack = new Stack<int>(); var comp = new List<int>();
            for (int i = 0; i < W * H; i++)
            {
                if (seen[i] || !RockCell(i % W, i / W)) continue;
                comp.Clear(); stack.Push(i); seen[i] = true;
                while (stack.Count > 0)
                {
                    int c = stack.Pop(); comp.Add(c);
                    int cx = c % W, cy = c / W;
                    for (int d = 0; d < 4; d++)
                    {
                        int nx = cx + Dirs[d].X, ny = cy + Dirs[d].Y;
                        if (!In(nx, ny) || seen[ny * W + nx] || !RockCell(nx, ny)) continue;
                        seen[ny * W + nx] = true; stack.Push(ny * W + nx);
                    }
                }
                if (comp.Count > 9) continue;
                float sc = Mathf.Lerp(0.3f, 0.6f, (comp.Count - 1) / 8f);
                foreach (int c in comp) _outcrop[c] = sc;
            }
        }
        return In(x, y) ? _outcrop[y * W + x] : 1f;
    }
    /// <summary>Elevation of the ground nearest to a cell of a drop.</summary>
    private int BankElevation(int x, int y)
    {
        int best = T(x, y).Elevation, bestD = int.MaxValue;
        for (int dy = -4; dy <= 4; dy++)
            for (int dx = -4; dx <= 4; dx++)
                if (dx * dx + dy * dy < bestD && In(x + dx, y + dy) && T(x + dx, y + dy).Walkable && !ChasmLike(x + dx, y + dy) && !WaterLike(x + dx, y + dy)) { bestD = dx * dx + dy * dy; best = T(x + dx, y + dy).Elevation; }
        return best;
    }
    private bool RockCell(int x, int y) { var t = T(x, y); return t.Kind == TileKind.Wall && (t.Flags & TileFlags.Ledge) == 0 && !_building[y * W + x] && t.Surface is Surface.Rock or Surface.None; }

    /// <summary>Boulders heaped on the small outcrops so they read as rock, not as a bump in the lawn.</summary>
    private void OutcropBoulders()
    {
        if (_theme.Family != "outdoor" || _outcrop == null) return;
        var mb = new MeshBuilder(); int n = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (_outcrop[y * W + x] >= 1f || !RockCell(x, y)) continue;
                uint hs = Hash.U(x, y, _seed ^ 0x0C7Au);
                int count = 2 + (int)(Hash.F(hs) * 2.2f);
                for (int k = 0; k < count && n < 160; k++, n++)
                {
                    uint hk = Hash.U(hs + (uint)k * 977u);
                    float px = (x + 0.2f + 0.6f * Hash.F(hk ^ 1u)) * S, pz = (y + 0.2f + 0.6f * Hash.F(hk ^ 2u)) * S;
                    float r = Mathf.Lerp(0.45f, 1.0f, Hash.F(hk ^ 3u)) * (k == 0 ? 1.25f : 0.8f);
                    float gy = _view.GroundHeight(px, pz);
                    mb.Push(new Transform3D(new Basis(Vector3.Up, Hash.F(hk ^ 4u) * Mathf.Tau), new Vector3(px, gy - r * 0.3f, pz)));
                    mb.Rock(Vector3.Zero, new Vector3(r, r * Mathf.Lerp(0.6f, 0.95f, Hash.F(hk ^ 5u)), r * Mathf.Lerp(0.7f, 1.0f, Hash.F(hk ^ 6u))), hk, 0.3f, 6, 9);
                    mb.Pop();
                }
            }
        if (n == 0) return;
        AddMesh("Outcrops", mb.ToMesh(MaterialLibrary.Prop(_theme.Winter ? "rock" : "rock_mossy")));
        if (_theme.Winter)
        {
            // snow caps: a flattened white lump on each cell's biggest boulder
            var snow = new MeshBuilder();
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    if (_outcrop[y * W + x] >= 1f || !RockCell(x, y)) continue;
                    uint hk = Hash.U(Hash.U(x, y, _seed ^ 0x0C7Au));
                    float px = (x + 0.2f + 0.6f * Hash.F(hk ^ 1u)) * S, pz = (y + 0.2f + 0.6f * Hash.F(hk ^ 2u)) * S;
                    float r = Mathf.Lerp(0.45f, 1.0f, Hash.F(hk ^ 3u)) * 1.25f;
                    float gy = _view.GroundHeight(px, pz);
                    snow.Rock(new Vector3(px, gy + r * 0.38f, pz), new Vector3(r * 0.8f, r * 0.3f, r * 0.75f), hk ^ 9u, 0.14f, 9, 18, smooth: true);
                }
            AddMesh("OutcropSnow", snow.ToMesh(DriftMaterial()), castShadow: false);
        }
    }

    private bool IsThicket(int x, int y) => In(x, y) && K(x, y) == TileKind.Wall && T(x, y).Surface == Surface.Leaves;
    private bool IsRockWall(int x, int y, bool cave)
    {
        if (cave) return !In(x, y) || IsSolid(x, y);
        var t = TC(x, y);
        if (!In(x, y)) return t.Kind == TileKind.Wall && t.Surface == Surface.Rock;
        if (t.Kind == TileKind.Void) return true;
        return t.Kind == TileKind.Wall && !_building[y * W + x] && (t.Surface is Surface.Rock or Surface.None);
    }

    /// <summary>Outdoor wall cell drawn as masonry (ruin walls, palisades): not a building, rock or thicket.</summary>
    private bool IsMasonryWall(int x, int y)
    {
        if (!IsWall(x, y)) return false;
        if (_theme.Family != "outdoor") return true;
        return !_building[y * W + x] && !IsThicket(x, y) && !IsRockWall(x, y, false);
    }

    private void ComputeOpenDistance()
    {
        _openDist = new int[W * H];
        var q = new Queue<int>();
        for (int i = 0; i < W * H; i++)
        {
            int x = i % W, y = i / W;
            if (IsOpen(x, y)) { _openDist[i] = 0; q.Enqueue(i); } else _openDist[i] = 99;
        }
        while (q.Count > 0)
        {
            int i = q.Dequeue(); int x = i % W, y = i / W;
            foreach (var d in GridPos.Neighbours8)
            {
                int nx = x + d.X, ny = y + d.Y;
                if (!In(nx, ny)) continue;
                int j = ny * W + nx;
                if (_openDist[j] > _openDist[i] + 1) { _openDist[j] = _openDist[i] + 1; q.Enqueue(j); }
            }
        }
    }

    private int OpenDist(int x, int y)
    {
        if (In(x, y)) return _openDist![y * W + x];
        int cx = Math.Clamp(x, 0, W - 1), cy = Math.Clamp(y, 0, H - 1);
        return _openDist![cy * W + cx] + Math.Max(Math.Abs(x - cx), Math.Abs(y - cy));
    }

    private Dictionary<(int, int), string>? _roadBeyond;

    /// <summary>The road or path that leaves by a way out carries on, winding a little, over the cosmetic ground outside the map.</summary>
    private string? RoadBeyond(int x, int y)
    {
        if (_roadBeyond == null)
        {
            _roadBeyond = new();
            int reach = Math.Max(2, _theme.Terrain.Margin);
            foreach (var e in _map.Exits)
            {
                if (e.Hidden) continue;
                foreach (var c in e.Cells)
                {
                    var (dx, dy) = c.X <= 0 ? (-1, 0) : c.X >= W - 1 ? (1, 0) : c.Y <= 0 ? (0, -1) : c.Y >= H - 1 ? (0, 1) : (0, 0);
                    if ((dx, dy) == (0, 0) || T(c.X, c.Y).Kind != TileKind.Floor) continue;
                    var s = T(c.X, c.Y).Surface;
                    if (s is Surface.None or Surface.Grass or Surface.TallGrass or Surface.Bridge or Surface.Leaves or Surface.Moss) continue;
                    float phase = Hash.F(e.Cells[0].X, e.Cells[0].Y, _seed ^ 0xD7) * Mathf.Tau;
                    for (int k = 1; k <= reach; k++)
                    {
                        int bend = Mathf.RoundToInt((Mathf.Sin(phase + k * 0.42f) - Mathf.Sin(phase)) * Mathf.Min(k * 0.35f, 2.2f));
                        _roadBeyond.TryAdd((c.X + dx * k + Math.Abs(dy) * bend, c.Y + dy * k + Math.Abs(dx) * bend), s.ToString());
                    }
                }
            }
        }
        return _roadBeyond.GetValueOrDefault((x, y));
    }

    private void BuildHeightfield(bool cave)
    {
        int R = Math.Max(2, _q.TerrainResolution);
        int M = cave ? 3 : Math.Max(2, _theme.Terrain.Margin);
        _margin = M;
        int qw = (W + 2 * M) * R, qd = (H + 2 * M) * R;
        int fw = qw + 1, fd = qd + 1;
        float step = S / R;
        ComputeOpenDistance();

        // ---- splat layers: the most used surfaces get the four slots
        var counts = new Dictionary<string, int>();
        string marginSurface = _theme.Terrain.MarginSurface;
        string NameOf(int x, int y)
        {
            if (!In(x, y)) return cave ? "default" : RoadBeyond(x, y) ?? marginSurface;
            var t = T(x, y);
            if (t.Kind == TileKind.Wall) return IsThicket(x, y) ? "Leaves" : _building[y * W + x] ? "Dirt" : cave ? "default" : marginSurface;
            if (t.Surface == Surface.Bridge) return WaterLike(x, y) ? "Mud" : "Dirt";
            if (t.Surface == Surface.None) return "default";
            if (!cave && (t.Flags & TileFlags.Roofed) != 0) return "Dirt";
            return t.Surface.ToString();
        }
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                string n = NameOf(x, y);
                counts[n] = counts.GetValueOrDefault(n) + 1;
            }
        if (!cave) counts[marginSurface] = counts.GetValueOrDefault(marginSurface) + W * H / 3;
        var layers = counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(4).Select(kv => kv.Key).ToList();
        while (layers.Count < 4) layers.Add(layers[0]);
        var layerArt = layers.Select(n => _theme.SurfaceFor(n)).ToList();
        int LayerOf(string name)
        {
            int i = layers.IndexOf(name);
            if (i >= 0) return i;
            // Closest by texture set, else the dominant layer.
            var a = _theme.SurfaceFor(name);
            for (int k = 0; k < 4; k++) if (layerArt[k].A == a.A) return k;
            return 0;
        }

        // ---- per fine quad: target height, rock, layer, shade, cut sides
        var hq = new float[qw * qd]; var rockq = new float[qw * qd]; var shadeq = new float[qw * qd];
        var flatq = new float[qw * qd];
        var wq = new float[4][]; for (int k = 0; k < 4; k++) wq[k] = new float[qw * qd];
        var sq = new Vector4[qw * qd];
        float elevStep = cave ? 0.75f : 1.5f;
        float[]? chasmq = null;
        for (int j = 0; j < qd; j++)
            for (int i = 0; i < qw; i++)
            {
                int cx = FloorDiv(i, R) - M, cy = FloorDiv(j, R) - M;
                int q = j * qw + i;
                bool inMap = In(cx, cy);
                var t = TC(cx, cy);
                bool rock = IsRockWall(cx, cy, cave);
                float h = t.Elevation * elevStep;
                int ccx = Math.Clamp(cx, 0, W - 1), ccy = Math.Clamp(cy, 0, H - 1);
                if (WaterLike(ccx, ccy)) h += BedDepth(ccx, ccy);
                else if (ChasmLike(ccx, ccy)) { h = BankElevation(ccx, ccy) * elevStep; (chasmq ??= new float[qw * qd])[q] = 1f; }
                if (!inMap && !cave)
                {
                    // Hills grow with distance outside the map; river valleys stay open.
                    float outside = Mathf.Max(Mathf.Max(-cx, cx - (W - 1)), Mathf.Max(-cy, cy - (H - 1)));
                    float wx = (i + 0.5f) * step, wz = (j + 0.5f) * step;
                    float hill = Hash.Fbm2(wx * 0.035f + 11.3f, wz * 0.035f + 4.7f, _seed, 4);
                    float grow = Mathf.SmoothStep(0.5f, 9f, outside);
                    if (OpenShore(ccx, ccy)) h -= 7f * Mathf.SmoothStep(0.5f, 9f, outside);   // the bed falls away: no seam where it ends
                    if (!WaterLike(ccx, ccy) && !ChasmLike(ccx, ccy)) h += _theme.Terrain.Relief * grow * (hill * 1.6f - 0.25f);
                }
                hq[q] = h;
                rockq[q] = rock ? (cave ? 1f : (t.Flags & TileFlags.Ledge) != 0 ? 0f : OutcropScale(ccx, ccy)) : 0f;
                flatq[q] = inMap && (_building[cy * W + cx] || (t.Kind == TileKind.Wall && !rock && !IsThicket(cx, cy))) ? 1f : 0f;
                if (cave)
                {
                    int d = OpenDist(cx, cy);
                    shadeq[q] = d <= 1 ? 1f : d == 2 ? 0.5f : d == 3 ? 0.12f : 0f;
                    if (inMap && IsSolid(cx, cy)) sq[q] = WallSides(cx, cy);
                }
                else shadeq[q] = 1f;
                // splat: look up the surface at a noise-jittered position so cell edges do not show
                float jx = (Hash.Noise2(i * 0.31f, j * 0.31f, _seed ^ 0xA1) - 0.5f) * R * 0.9f;
                float jy = (Hash.Noise2(i * 0.31f + 40f, j * 0.31f + 17f, _seed ^ 0xA2) - 0.5f) * R * 0.9f;
                int sx = FloorDiv(Mathf.RoundToInt(i + jx), R) - M, sy = FloorDiv(Mathf.RoundToInt(j + jy), R) - M;
                wq[LayerOf(NameOf(sx, sy))][q] = 1f;
            }

        // ---- to vertices (average of adjacent quads) and blur
        var h0 = QuadsToVerts(hq, qw, qd); var rockv = QuadsToVerts(rockq, qw, qd); var shadev = QuadsToVerts(shadeq, qw, qd);
        var flatv = QuadsToVerts(flatq, qw, qd);
        var wv = new float[4][]; for (int k = 0; k < 4; k++) { wv[k] = QuadsToVerts(wq[k], qw, qd); BoxBlur(wv[k], fw, fd, Math.Max(1, R / 4)); }
        BoxBlur(h0, fw, fd, Math.Max(1, R / 2)); BoxBlur(h0, fw, fd, 1);
        if (!cave && Array.Exists(_map.Tiles, t => (t.Flags & TileFlags.Ledge) != 0))
        {
            // Cut steps: near a ledge the slope between two levels is pushed together into a face with a level foot and brink.
            const float tall = 3f;
            var near = new float[qw * qd];
            for (int q = 0; q < near.Length; q++)
            {
                int cx = q % qw / R - M, cy = q / qw / R - M;
                if (In(cx, cy) && (T(cx, cy).Flags & TileFlags.Ledge) != 0) near[q] = 1f;
            }
            var close = QuadsToVerts(near, qw, qd);
            BoxBlur(close, fw, fd, R / 2); BoxBlur(close, fw, fd, R / 2);
            for (int v = 0; v < h0.Length; v++)
            {
                float k = Mathf.SmoothStep(0.06f, 0.24f, close[v]);
                if (k <= 0) continue;
                float wx = v % fw * step, wz = v / fw * step, f = h0[v] / tall, lv = Mathf.Floor(f), part = f - lv;
                float rag = (Hash.Fbm2(wx * 0.7f, wz * 0.7f, _seed ^ 0xD5, 3) - 0.5f) * 0.3f;
                h0[v] = Mathf.Lerp(h0[v], (lv + Mathf.SmoothStep(0.36f, 0.6f, part + rag * (1f - Mathf.Abs(part * 2f - 1f)))) * tall, k);
            }
        }
        if (chasmq != null)
        {
            // The outline of a drop is its own smooth, slightly ragged line; the ground beside it keeps its height to the brink.
            var cut = QuadsToVerts(chasmq, qw, qd);
            BoxBlur(cut, fw, fd, Math.Max(1, R / 2)); BoxBlur(cut, fw, fd, Math.Max(1, R / 4));
            for (int j = 0; j < fd; j++)
                for (int i = 0; i < fw; i++)
                {
                    int v = j * fw + i;
                    if (cut[v] < 0.2f) continue;
                    float rag = (Hash.Fbm2((i * step - M * S) * 0.8f, (j * step - M * S) * 0.8f, _seed ^ 0xC4, 3) - 0.5f) * 0.22f;
                    h0[v] = Mathf.Lerp(h0[v], -11f, Mathf.SmoothStep(0.46f, 0.92f, cut[v] + rag * Mathf.SmoothStep(0.2f, 0.5f, cut[v])));
                }
        }
        BoxBlur(rockv, fw, fd, Math.Max(1, R / 4));
        if (cave) BoxBlur(shadev, fw, fd, 1);
        float wallH = cave ? _theme.Wall.Height + 1.2f : 3.4f;
        var hgt = new float[fw * fd];
        for (int j = 0; j < fd; j++)
            for (int i = 0; i < fw; i++)
            {
                int v = j * fw + i;
                float wx = i * step - M * S, wz = j * step - M * S;
                float rk = rockv[v];
                float rise = Mathf.SmoothStep(0.25f, 0.85f, rk) * wallH * (0.72f + 0.6f * Hash.Fbm2(wx * 0.21f, wz * 0.21f, _seed ^ 0xB1, 3));
                rise += rk * (Hash.Fbm2(wx * 0.9f, wz * 0.9f, _seed ^ 0xB2, 2) - 0.5f) * 0.7f;
                float micro = (Hash.Fbm2(wx * 0.33f, wz * 0.33f, _seed ^ 0xB3, 3) - 0.5f) * (cave ? 0.1f : 0.16f)
                            + (Hash.Fbm2(wx * 1.3f, wz * 1.3f, _seed ^ 0xB4, 2) - 0.5f) * 0.05f;
                hgt[v] = h0[v] + rise - FallBed(wx, wz) + micro * (1f - Mathf.Clamp(flatv[v] * 1.5f, 0f, 1f));
            }
        _rockMask = rockv;
        _view.FineH = hgt; _view.FineW = fw; _view.FineD = fd; _view.FineRes = R; _view.FineMargin = M;
        _view.CellY = new float[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) _view.CellY[y * W + x] = _view.GroundHeight((x + 0.5f) * S, (y + 0.5f) * S);
        if (OS.GetEnvironment("DM_LAB_STATS") == "1")
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                    if (T(x, y).Walkable && !WaterLike(x, y) && T(x, y).Surface != Surface.Bridge && _view.CellY[y * W + x] < T(x, y).Elevation * elevStep - 0.5f)
                        GD.Print($"low cell {x},{y}: {_view.CellY[y * W + x]:0.0} for elevation {T(x, y).Elevation}");

        // ---- mesh
        int vcount = fw * fd;
        var verts = new Vector3[vcount]; var norms = new Vector3[vcount]; var cols = new Color[vcount];
        var uvs = new Vector2[vcount]; var custom = new float[vcount * 4];
        for (int j = 0; j < fd; j++)
            for (int i = 0; i < fw; i++)
            {
                int v = j * fw + i;
                verts[v] = new Vector3(i * step - M * S, hgt[v], j * step - M * S);
                float hl = hgt[j * fw + Math.Max(i - 1, 0)], hr = hgt[j * fw + Math.Min(i + 1, fw - 1)];
                float hu = hgt[Math.Max(j - 1, 0) * fw + i], hd = hgt[Math.Min(j + 1, fd - 1) * fw + i];
                norms[v] = new Vector3(-(hr - hl) / (2 * step), 1f, -(hd - hu) / (2 * step)).Normalized();
                float sum = wv[0][v] + wv[1][v] + wv[2][v] + wv[3][v];
                cols[v] = sum > 0.0001f ? new Color(wv[0][v] / sum, wv[1][v] / sum, wv[2][v] / sum, wv[3][v] / sum) : new Color(1, 0, 0, 0);
                uvs[v] = new Vector2(shadev[v], rockv[v]);
                var sides = Vector4.Zero;
                for (int dj = -1; dj <= 0; dj++)
                    for (int di = -1; di <= 0; di++)
                    {
                        int qi = i + di, qj = j + dj;
                        if (qi < 0 || qj < 0 || qi >= qw || qj >= qd) continue;
                        var s = sq[qj * qw + qi];
                        sides = new Vector4(Mathf.Max(sides.X, s.X), Mathf.Max(sides.Y, s.Y), Mathf.Max(sides.Z, s.Z), Mathf.Max(sides.W, s.W));
                    }
                custom[v * 4] = sides.X; custom[v * 4 + 1] = sides.Y; custom[v * 4 + 2] = sides.Z; custom[v * 4 + 3] = sides.W;
            }
        var idx = new List<int>(qw * qd * 6);
        for (int j = 0; j < qd; j++)
            for (int i = 0; i < qw; i++)
            {
                if (cave && shadeq[j * qw + i] <= 0f)
                {
                    int cx = FloorDiv(i, R) - M, cy = FloorDiv(j, R) - M;
                    if (OpenDist(cx, cy) >= 5) continue;
                }
                int a = j * fw + i, b = a + 1, c = a + fw + 1, d = a + fw;
                // split along the flatter diagonal
                if (Mathf.Abs(hgt[a] - hgt[c]) <= Mathf.Abs(hgt[b] - hgt[d])) { idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(a); idx.Add(c); idx.Add(d); }
                else { idx.Add(a); idx.Add(b); idx.Add(d); idx.Add(b); idx.Add(c); idx.Add(d); }
            }
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Custom0] = custom;
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays,
            flags: (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift));

        var mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("terrain") };
        mat.SetShaderParameter("rain", RainOn);
        var scales = new float[4]; var wets = new float[4];
        for (int k = 0; k < 4; k++)
        {
            var set = MaterialLibrary.Pbr(layerArt[k].A);
            mat.SetShaderParameter($"albedo_{k}", set.Albedo);
            mat.SetShaderParameter($"normal_{k}", set.Normal);
            mat.SetShaderParameter($"orm_{k}", set.Orm);
            mat.SetShaderParameter($"tint_{k}", MaterialLibrary.ParseColor(layerArt[k].Tint, Colors.White));
            scales[k] = 1f / Mathf.Max(layerArt[k].Scale, 0.1f); wets[k] = layerArt[k].Wet;
        }
        var cliff = cave ? (SurfaceArt)_theme.Wall : _theme.Terrain.Cliff;
        var cset = MaterialLibrary.Pbr(cliff.A);
        mat.SetShaderParameter("albedo_c", cset.Albedo);
        mat.SetShaderParameter("normal_c", cset.Normal);
        mat.SetShaderParameter("orm_c", cset.Orm);
        mat.SetShaderParameter("tint_c", MaterialLibrary.ParseColor(cliff.Tint, Colors.White));
        mat.SetShaderParameter("scale_c", 1f / Mathf.Max(cliff.Scale, 0.1f));
        mat.SetShaderParameter("scales", new Vector4(scales[0], scales[1], scales[2], scales[3]));
        if (_map.Ambience.Outdoors && _map.Ambience.Weather is "rain" or "storm") for (int wi = 0; wi < 4; wi++) wets[wi] = Mathf.Max(wets[wi], 0.6f);
        mat.SetShaderParameter("wets", new Vector4(wets[0], wets[1], wets[2], wets[3]));
        mat.SetShaderParameter("noise_tex", ProcTextures.Noise);
        mat.SetShaderParameter("macro_var", layerArt[0].Macro);
        mat.SetShaderParameter("cave_floor", cave ? 1f : 0f);
        mat.SetShaderParameter("cliff_start", cave ? 0.86f : 0.74f);
        if (!cave && _theme.Terrain.Snow > 0.01f)
        {
            var snow = MaterialLibrary.Pbr("snow");
            mat.SetShaderParameter("snow", _theme.Terrain.Snow);
            mat.SetShaderParameter("albedo_s", snow.Albedo);
            mat.SetShaderParameter("normal_s", snow.Normal);
            mat.SetShaderParameter("orm_s", snow.Orm);
            mat.SetShaderParameter("scale_s", 1f / 5f);
            mat.SetShaderParameter("snow_tint", new Color(0.74f, 0.76f, 0.8f));
            _treadMap = BuildTreadMap();
            mat.SetShaderParameter("tread_map", _treadMap);
            mat.SetShaderParameter("tread_on", 1f);
            // trodden ground (paths, roads, yards) carries thinner, greyer, packed snow
            var cover = new float[4];
            for (int k = 0; k < 4; k++)
                cover[k] = layers[k] is "Dirt" or "Gravel" or "Cobble" or "Mud" or "Flagstone" or "Stone" or "WoodPlanks" ? 0.42f : layers[k] is "Leaves" ? 0.8f : 1f;
            mat.SetShaderParameter("snow_cover", new Vector4(cover[0], cover[1], cover[2], cover[3]));
            // fires keep a bare, wet ring around them
            var melt = new List<Vector4>();
            foreach (var o in _map.Objects)
            {
                if (melt.Count >= 8) break;
                if (o.Kind is "campfire" or "fire_pit" or "bonfire" or "brazier" or "forge" && IsLit(o))
                    melt.Add(new Vector4((o.Pos.X + 0.5f) * S, (o.Pos.Y + 0.5f) * S, o.Kind == "brazier" ? 1.4f : 2.6f, 0f));
            }
            while (melt.Count < 8) melt.Add(new Vector4(0, 0, 0.1f, 0));
            mat.SetShaderParameter("melt", melt.ToArray());
            mat.SetShaderParameter("melt_count", Math.Min(8, _map.Objects.Count(o => o.Kind is "campfire" or "fire_pit" or "bonfire" or "brazier" or "forge" && IsLit(o))));
        }
        _view.WaterAwareMaterials.Add(mat);
        if (cave) _view.CutMaterials.Add(mat);
        mesh.SurfaceSetMaterial(0, mat);
        AddMesh(cave ? "Cave" : "Terrain", mesh, castShadow: true);
        AddGroundCollision(mesh);
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    private static float[] QuadsToVerts(float[] q, int qw, int qd)
    {
        int fw = qw + 1, fd = qd + 1;
        var v = new float[fw * fd];
        for (int j = 0; j < fd; j++)
            for (int i = 0; i < fw; i++)
            {
                float sum = 0; int n = 0;
                for (int dj = -1; dj <= 0; dj++)
                    for (int di = -1; di <= 0; di++)
                    {
                        int qi = i + di, qj = j + dj;
                        if (qi < 0 || qj < 0 || qi >= qw || qj >= qd) continue;
                        sum += q[qj * qw + qi]; n++;
                    }
                v[j * fw + i] = sum / n;
            }
        return v;
    }

    private float RockAt(float x, float z)
    {
        if (_rockMask == null || _view.FineH == null) return 0f;
        int i = Mathf.Clamp(Mathf.RoundToInt((x / S + _margin) * _view.FineRes), 0, _view.FineW - 1);
        int j = Mathf.Clamp(Mathf.RoundToInt((z / S + _margin) * _view.FineRes), 0, _view.FineD - 1);
        return _rockMask[j * _view.FineW + i];
    }

    // ------------------------------------------------------------------ cosmetic scatter (MultiMesh)

    private List<(Vector2 P, float R)>? _waysIn;

    /// <summary>True within a few metres of an exit or a party spawn, and beside the path cells leading from them.</summary>
    private bool NearWayIn(float x, float z)
    {
        if (_waysIn == null)
        {
            _waysIn = new List<(Vector2, float)>();
            foreach (var e in _map.Exits) foreach (var c in e.Cells) _waysIn.Add((new Vector2((c.X + 0.5f) * S, (c.Y + 0.5f) * S), 5.5f * S));
            foreach (var sp in _map.Spawns) if (sp.Tag == "party") _waysIn.Add((new Vector2((sp.Pos.X + 0.5f) * S, (sp.Pos.Y + 0.5f) * S), 4.5f * S));
            // every walkable cell on the outer ring of the map is a corridor through the border: keep its sides open too
            for (int y = 0; y < H; y++)
                for (int x2 = 0; x2 < W; x2++)
                {
                    if (K(x2, y) != TileKind.Floor) continue;
                    int edge = Math.Min(Math.Min(x2, W - 1 - x2), Math.Min(y, H - 1 - y));
                    if (edge <= 4) _waysIn.Add((new Vector2((x2 + 0.5f) * S, (y + 0.5f) * S), 1.9f * S));
                }
        }
        var p = new Vector2(x, z);
        foreach (var (c, r) in _waysIn) if (c.DistanceSquaredTo(p) < r * r) return true;
        return false;
    }

    private sealed class ScatterBatch
    {
        public Mesh Mesh = null!;
        public readonly List<Transform3D> Xf = new();
        public bool Shadow;
        public float MinY;
        public float Height;
    }

    private static readonly Dictionary<string, (Mesh Mesh, Aabb Box)> ScatterMeshCache = new();

    private static (Mesh Mesh, Aabb Box)? ScatterMesh(string scene, bool foliage, string? tint)
    {
        string key = scene + "|" + foliage + "|" + tint + "|" + FoliageSnow + PlantsKey;
        if (ScatterMeshCache.TryGetValue(key, out var c)) return c;
        var ps = KitScene(scene);
        if (ps == null) return null;
        var inst = ps.Instantiate<Node3D>();
        MeshInstance3D? mi = inst as MeshInstance3D ?? FindMesh(inst);
        if (mi?.Mesh == null) { inst.Free(); return null; }
        var mesh = (Mesh)mi.Mesh.Duplicate();
        var box = mesh.GetAabb();
        Color? tc = tint != null ? MaterialLibrary.ParseColor(tint, Colors.White) : null;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            if (mesh.SurfaceGetMaterial(i) is not BaseMaterial3D src) continue;
            bool grassLike = box.Size.Y < 1.6f;
            if (foliage && (grassLike || IsFoliageMaterial(src)))
                mesh.SurfaceSetMaterial(i, FoliageMaterial(src, 1f / Mathf.Max(box.Size.Y, 0.3f), grassLike ? 0.1f : 0.16f, tc));
            else if (box.Size.Y > 2.5f) mesh.SurfaceSetMaterial(i, TrunkMaterial(src, tc));
            else if (tc != null)
            {
                var d = (BaseMaterial3D)src.Duplicate(); d.AlbedoColor = src.AlbedoColor * tc.Value; mesh.SurfaceSetMaterial(i, d);
            }
        }
        inst.Free();
        c = (mesh, box);
        ScatterMeshCache[key] = c;
        return c;
    }

    private static MeshInstance3D? FindMesh(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is MeshInstance3D mi && mi.Mesh != null) return mi;
            var r = FindMesh(c);
            if (r != null) return r;
        }
        return null;
    }

    private void BuildScatter()
    {
        if (_view.FineH == null) return;
        _occupied = new bool[W * H];
        foreach (var o in _map.Objects)
            foreach (var c in o.Cells())
                if (_map.InBounds(c) && (o.BlocksMove || o.Tags.Contains("door"))) _occupied[_map.Index(c)] = true;
        foreach (var ex in _map.Exits) foreach (var c in ex.Cells) if (_map.InBounds(c)) _occupied[_map.Index(c)] = true;

        var root = new Node3D { Name = "Scatter" };
        _view.AddChild(root);
        int M = _margin, artIndex = 0;
        foreach (var art in _theme.Terrain.Scatter)
        {
            artIndex++;
            float density = art.Density * _q.ScatterDensity;
            if (density <= 0 || art.Scenes.Count == 0) continue;
            var batches = new List<ScatterBatch?>();
            foreach (var sc in art.Scenes)
            {
                var m = ScatterMesh(sc, art.Foliage, art.Tint);
                batches.Add(m == null ? null : new ScatterBatch { Mesh = m.Value.Mesh, Shadow = art.Shadow, MinY = m.Value.Box.Position.Y, Height = m.Value.Box.Size.Y });
            }
            float sp = 1f / Mathf.Sqrt(density);
            uint salt = (uint)(artIndex * 7717);
            int nx = Mathf.CeilToInt((W + 2 * M) * S / sp), nz = Mathf.CeilToInt((H + 2 * M) * S / sp);
            for (int gz = 0; gz < nz; gz++)
                for (int gx = 0; gx < nx; gx++)
                {
                    float px = (gx + R(gx, gz, salt + 1)) * sp - M * S, pz = (gz + R(gx, gz, salt + 2)) * sp - M * S;
                    int cx = Mathf.FloorToInt(px / S), cy = Mathf.FloorToInt(pz / S);
                    bool inMap = In(cx, cy);
                    bool thicket = inMap && IsThicket(cx, cy);
                    bool marginLike = !inMap || thicket;
                    switch (art.Where)
                    {
                        case "playable": if (marginLike) continue; break;
                        case "margin": if (!marginLike) continue; break;
                        case "thicket": if (!thicket) continue; break;
                        case "outside": if (inMap) continue; break;
                    }
                    if (inMap && !thicket)
                    {
                        var t = T(cx, cy);
                        if (t.Kind != TileKind.Floor || _building[cy * W + cx] || _occupied[cy * W + cx] || t.Surface == Surface.Bridge) continue;
                        if (art.On.Count > 0 && !art.On.Contains(t.Surface.ToString())) continue;
                    }
                    else if (!inMap)
                    {
                        if (OutdoorWater(cx, cy) || RoadBeyond(cx, cy) != null) continue;
                        if (art.On.Count > 0 && !art.On.Contains(_theme.Terrain.MarginSurface) && !art.On.Contains("margin")) continue;
                        float outside = Mathf.Max(Mathf.Max(-cx, cx - (W - 1)), Mathf.Max(-cy, cy - (H - 1)));
                        if (outside * S < art.MinDistance) continue;
                    }
                    if (RockAt(px, pz) > 0.2f || _view.OnDeck(px, pz, 0.25f)) continue;
                    float gy = _view.GroundHeight(px, pz);
                    if (_view.HasWater && gy < _view.WaterLevel + 0.06f) continue;
                    float patch = Hash.Fbm2(px * 0.09f + artIndex * 13.7f, pz * 0.09f, _seed ^ salt, 3);
                    if (patch < art.Patchy * 0.62f) continue;
                    int pick = (int)(Hash.U(gx, gz, _seed ^ (salt + 3)) % (uint)batches.Count);
                    var b = batches[pick];
                    if (b == null) continue;
                    float sc = Mathf.Lerp(art.ScaleRange[0], art.ScaleRange[1], R(gx, gz, salt + 4));
                    if (!marginLike) sc *= Mathf.Lerp(0.75f, 1.1f, Mathf.Clamp((patch - art.Patchy * 0.62f) * 4f, 0f, 1f));
                    if (b.Height * sc > 2.5f && NearWayIn(px, pz)) continue;   // no trunks or crowns crowding an exit or the party's first step
                    var basis = new Basis(Vector3.Up, R(gx, gz, salt + 5) * Mathf.Tau).Scaled(Vector3.One * sc);
                    b.Xf.Add(new Transform3D(basis, new Vector3(px, gy - 0.03f, pz)));
                }
            int bi = 0;
            foreach (var b in batches)
            {
                bi++;
                if (b == null || b.Xf.Count == 0) continue;
                if (OS.GetEnvironment("DM_LAB_STATS") == "1") GD.Print($"scatter {artIndex}/{bi}: {b.Xf.Count} x {b.Mesh.GetFaces().Length / 3} tris shadow={b.Shadow}");
                // Split into 16 m chunks so the renderer can cull them; small scatter also stops drawing at a distance.
                const float ChunkM = 16f;
                foreach (var grp in b.Xf.GroupBy(t => (Mathf.FloorToInt(t.Origin.X / ChunkM), Mathf.FloorToInt(t.Origin.Z / ChunkM))))
                {
                    var all = grp.ToList();
                    // Grass far off is seen edge-on and hides itself: every second tuft stops at half the distance.
                    bool thin = !b.Shadow && b.Height < 1.6f && all.Count >= 12;
                    foreach (bool near in thin ? new[] { false, true } : new[] { false })
                    {
                    var list = thin ? all.Where((_, i) => ((i * 7919) >> 3) % 2 == (near ? 0 : 1)).ToList() : all;
                    if (list.Count == 0) continue;
                    var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = b.Mesh, InstanceCount = list.Count };
                    for (int i = 0; i < list.Count; i++) mm.SetInstanceTransform(i, list[i]);
                    var mmi = new MultiMeshInstance3D
                    {
                        Name = $"Scatter{artIndex}_{bi}_{grp.Key.Item1}_{grp.Key.Item2}{(near ? "n" : "")}", Multimesh = mm,
                        CastShadow = b.Shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
                        GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                    };
                    if (!b.Shadow)
                    {
                        mmi.Layers = SmallScatterLayer; // not drawn in the planar reflection
                        mmi.VisibilityRangeEnd = near ? _q.ScatterDistance * 0.5f : _q.ScatterDistance; mmi.VisibilityRangeEndMargin = 8f;
                        mmi.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Disabled;
                    }
                    root.AddChild(mmi);
                    if (b.Shadow && TreeShadowMesh(b.Mesh, b.Mesh.SurfaceGetMaterial, b.Height) is { } solid)
                    {
                        mmi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                        var sm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = solid, InstanceCount = list.Count };
                        for (int i = 0; i < list.Count; i++) sm.SetInstanceTransform(i, list[i]);
                        root.AddChild(new MultiMeshInstance3D
                        {
                            Name = mmi.Name + "_shadow", Multimesh = sm, CastShadow = GeometryInstance3D.ShadowCastingSetting.ShadowsOnly,
                            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
                        });
                    }
                    }
                }
            }
        }
    }

    // ------------------------------------------------------------------ fog volumes and mist

    /// <summary>Render layer of grass, flowers and pebbles (visible to the main camera only).</summary>
    public const uint SmallScatterLayer = 1u << 4;

    private void BuildFogVolumes()
    {
        float fog = (float)_map.Ambience.Fog;
        var coldFog = MaterialLibrary.ParseColor(_theme.Env.FogColor, new Color(0.6f, 0.65f, 0.72f));
        var steam = new Color(0.93f, 0.92f, 0.9f);
        var root = new Node3D { Name = "Fog" };
        _view.AddChild(root);
        // A warm pool steams: white breath over the water of a bath hall, thicker than the mist of a cold cistern.
        var bath = new bool[_map.Zones.Count];
        for (int i = 0; i < bath.Length; i++) bath[i] = _map.Zones[i].Kind == "bath";
        const int B = 4;
        for (int by = 0; by < H; by += B)
            for (int bx = 0; bx < W; bx += B)
            {
                int water = 0, obscured = 0, n = 0, warm = 0;
                for (int y = by; y < Math.Min(by + B, H); y++)
                    for (int x = bx; x < Math.Min(bx + B, W); x++)
                    {
                        n++;
                        if (WaterLike(x, y)) { water++; if (T(x, y).Zone is >= 0 and var z && z < bath.Length && bath[z]) warm++; }
                        if ((T(x, y).Flags & (TileFlags.LightlyObscured | TileFlags.HeavilyObscured)) != 0 && K(x, y) != TileKind.Wall) obscured++;
                    }
                float amount = Mathf.Max(water / (float)n * (0.35f + fog * 1.2f), obscured / (float)n * 1.3f);
                if (warm > 0) amount = Mathf.Max(amount, 0.35f + 0.65f * warm / n);
                // Water that never freezes smokes in the frost.
                bool smokes = _theme.Steams && (_map.Ambience.Outdoors || _theme.Family == "cave") && water > 0;
                if (smokes) { amount = Mathf.Max(amount, 0.35f + 0.65f * water / n); warm = Math.Max(warm, 1); }
                if (amount < 0.12f) continue;
                var fogColor = warm > 0 ? steam : coldFog;
                var centre = new Vector3((bx + B * 0.5f) * S, 0, (by + B * 0.5f) * S);
                float gy = _view.GroundHeight(centre.X, centre.Z);
                float top = obscured > 0 ? (_map.Ambience.Outdoors ? 2.2f : 3.2f) : 1.5f;
                if (_q.FogVolumes && _q.VolumetricFog)
                {
                    var fm = new FogMaterial { Density = (smokes ? 0.03f : _map.Ambience.Outdoors ? 0.014f : 0.06f) * amount * _theme.Env.FogDensity, Albedo = fogColor, EdgeFade = 0.6f, HeightFalloff = 0.0f };
                    root.AddChild(new FogVolume
                    {
                        Shape = RenderingServer.FogVolumeShape.Ellipsoid, Size = new Vector3(B * S * 1.7f, top * 2f, B * S * 1.7f),
                        Position = new Vector3(centre.X, Mathf.Max(gy, _view.WaterLevel) + top * 0.35f, centre.Z), Material = fm,
                    });
                }
                if (smokes)
                {
                    var breath = Fx.WaterSteam(new Vector3(B * S * 0.5f, 0.05f, B * S * 0.5f), Mathf.Clamp(water / (float)n + 0.3f, 0, 1), _q, R(bx, by, 991) * 10f);
                    breath.Position = new Vector3(centre.X, _view.WaterLevel + 0.25f, centre.Z);
                    root.AddChild(breath);
                }
                else if (amount > 0.3f && ((bx / B + by / B) % 2 == 0 || obscured > 0 || warm > 0))
                {
                    var mist = Fx.Mist(new Vector3(B * S * 0.5f, 0.25f, B * S * 0.5f), new Color(fogColor, 0.05f + 0.07f * Mathf.Clamp(amount, 0, 1)), _q, 5, R(bx, by, 991) * 10f);
                    mist.Position = new Vector3(centre.X, Mathf.Max(gy, _view.WaterLevel) + 0.9f, centre.Z);
                    root.AddChild(mist);
                }
            }
    }

}
