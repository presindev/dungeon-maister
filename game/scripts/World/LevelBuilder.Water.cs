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
    /// <summary>Render layer for water surfaces (excluded from the planar reflection pass).</summary>
    public const uint WaterLayer = 1u << 1;

    private void BuildWater()
    {
        if (!_view.HasWater) return;
        var b = new MeshBuilder();
        float y = _view.WaterLevel;
        var done = new bool[W * H];
        for (int cy = 0; cy < H; cy++)
            for (int cx = 0; cx < W; cx++)
            {
                if (!WaterLike(cx, cy)) continue;
                // Cover the cell and its neighbours so the surface runs under sloped banks.
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = cx + dx, yy = cy + dy;
                        if (!In(x, yy) || done[yy * W + x]) continue;
                        done[yy * W + x] = true;
                        int i0 = b.AddRaw(new Vector3(x * S, y, yy * S), Vector3.Up, Colors.White, default);
                        int i1 = b.AddRaw(new Vector3((x + 1) * S, y, yy * S), Vector3.Up, Colors.White, default);
                        int i2 = b.AddRaw(new Vector3((x + 1) * S, y, (yy + 1) * S), Vector3.Up, Colors.White, default);
                        int i3 = b.AddRaw(new Vector3(x * S, y, (yy + 1) * S), Vector3.Up, Colors.White, default);
                        b.Tri(i0, i1, i2); b.Tri(i0, i2, i3);
                    }
            }
        if (_theme.Family == "outdoor") OpenWater(b, y);
        if (b.IsEmpty) return;
        bool bath = Array.Exists(_bathZone, z => z);
        var art = bath ? new WaterArt { Shallow = "#58c2b0", Deep = "#1f7f80", Clarity = 4.5f, FoamAmount = 0.05f, Wave = 0.45f, Flow = new[] { 0.03f, 0.02f }, Murk = 0.03f } : _theme.Water;
        if (bath) BuildCoping();
        if (art.Frozen)
        {
            var ice = new ShaderMaterial { Shader = MaterialLibrary.Shader("ice") };
            ice.SetShaderParameter("noise_tex", ProcTextures.Noise);
            ice.SetShaderParameter("water_map", _waterMap);
            ice.SetShaderParameter("map_rect", new Vector4(0, 0, W * S, H * S));
            ice.SetShaderParameter("shallow_color", MaterialLibrary.ParseColor(art.Shallow, new Color(0.67f, 0.73f, 0.75f)));
            ice.SetShaderParameter("deep_color", MaterialLibrary.ParseColor(art.Deep, new Color(0.11f, 0.17f, 0.2f)));
            if (_theme.Family != "outdoor") { ice.SetShaderParameter("snow_color", new Color(0.42f, 0.52f, 0.6f)); ice.SetShaderParameter("snow_drift", 0.2f); }   // no sky light underground
            var ice_mi = AddMesh("Ice", b.ToMesh(ice), castShadow: false);
            ice_mi.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
            _view.WaterMesh = ice_mi;
            return;
        }
        var mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("water") };
        mat.SetShaderParameter("ripple_tex", ProcTextures.WaterNormal);
        mat.SetShaderParameter("noise_tex", ProcTextures.Noise);
        mat.SetShaderParameter("shallow_color", MaterialLibrary.ParseColor(art.Shallow, new Color(0.25f, 0.56f, 0.54f)));
        mat.SetShaderParameter("deep_color", MaterialLibrary.ParseColor(art.Deep, new Color(0.05f, 0.18f, 0.24f)));
        mat.SetShaderParameter("foam_color", MaterialLibrary.ParseColor(art.Foam, Colors.White));
        mat.SetShaderParameter("clarity", art.Clarity);
        mat.SetShaderParameter("murk", art.Murk);
        mat.SetShaderParameter("foam_amount", art.FoamAmount);
        mat.SetShaderParameter("wave", art.Wave);
        mat.SetShaderParameter("flow", new Vector2(art.Flow.Length > 0 ? art.Flow[0] : 0.1f, art.Flow.Length > 1 ? art.Flow[1] : 0.04f));
        mat.SetShaderParameter("rain", RainOn);
        mat.RenderPriority = -5; // before particles and overlays
        var mi = AddMesh("Water", b.ToMesh(mat), castShadow: false);
        mi.Layers = WaterLayer;
        mi.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        _view.WaterMaterial = mat;
        _view.WaterMesh = mi;
        _view.SetupReflection();
    }

    /// <summary>A lake or the sea at the map's edge, not a river running out: wet for a good way to one side or the other.</summary>
    private bool OpenShore(int x, int y)
    {
        if (!WaterLike(x, y)) return false;
        bool sideways = x == 0 || x == W - 1; int run = 1;
        int side = sideways ? H : W;
        foreach (int s in new[] { -1, 1 })
            for (int k = 1; k < side; k++) { if (!WaterLike(sideways ? x : x + s * k, sideways ? y + s * k : y)) break; run++; }
        return run >= side * 0.6f;
    }

    /// <summary>
    /// Outside the map the bed goes on under the hills, so the surface must too: a river runs on between its banks and
    /// a lake or the sea to where the haze takes it. Strips, one per wet edge cell: nobody walks there.
    /// </summary>
    private void OpenWater(MeshBuilder b, float y)
    {
        void Sheet(float x0, float z0, float x1, float z1)
        {
            int i0 = b.AddRaw(new Vector3(x0, y, z0), Vector3.Up, Colors.White, default), i1 = b.AddRaw(new Vector3(x1, y, z0), Vector3.Up, Colors.White, default);
            int i2 = b.AddRaw(new Vector3(x1, y, z1), Vector3.Up, Colors.White, default), i3 = b.AddRaw(new Vector3(x0, y, z1), Vector3.Up, Colors.White, default);
            b.Tri(i0, i1, i2); b.Tri(i0, i2, i3);
        }
        float reach = _margin * S, ex = W * S, ez = H * S;
        void Edge(int n, Func<int, bool> wet, Action<float, float, float> strip)
        {
            bool Near(int k) => wet(k) || k > 0 && wet(k - 1) || k < n - 1 && wet(k + 1);   // as inside: under the sloped banks too
            int run = 0;
            for (int k = 0; k <= n; k++)
            {
                if (k < n && Near(k)) { run++; continue; }
                if (run > 0) strip((k - run) * S, k * S, run >= n * 0.6f ? 260f : reach);
                run = 0;
            }
        }
        Edge(W, k => WaterLike(k, 0), (a, c, far) => Sheet(a, -far, c, 0));
        Edge(W, k => WaterLike(k, H - 1), (a, c, far) => Sheet(a, ez, c, ez + far));
        Edge(H, k => WaterLike(0, k), (a, c, far) => Sheet(-far, a, 0, c));
        Edge(H, k => WaterLike(W - 1, k), (a, c, far) => Sheet(ex, a, ex + far, c));
        // corners of open water
        foreach (var (cx, cy) in new[] { (0, 0), (W - 1, 0), (0, H - 1), (W - 1, H - 1) })
        {
            if (!WaterLike(cx, cy)) continue;
            const float far = 260f;
            Sheet(cx == 0 ? -far : ex, cy == 0 ? -far : ez, cx == 0 ? 0 : ex + far, cy == 0 ? 0 : ez + far);
        }
        // The land stands out into open water as a cape: past the hills beside it the water goes on, or the sky would
        // show under the horizon there.
        float past = reach - 0.5f; const float wide = 260f;
        bool Open(bool alongX, int line)
        {
            int n = alongX ? W : H, wetCells = 0;
            for (int k = 0; k < n; k++) if (alongX ? WaterLike(k, line) : WaterLike(line, k)) wetCells++;
            return wetCells >= n * 0.6f;
        }
        bool west = Open(false, 0), east = Open(false, W - 1), north = Open(true, 0), south = Open(true, H - 1);
        if (west || east)
        {
            float x0 = west && !WaterLike(0, 0) ? -wide : 0, x1 = east && !WaterLike(W - 1, 0) ? ex + wide : ex;
            if (!north) Sheet(x0, -wide, x1, -past);
            x0 = west && !WaterLike(0, H - 1) ? -wide : 0; x1 = east && !WaterLike(W - 1, H - 1) ? ex + wide : ex;
            if (!south) Sheet(x0, ez + past, x1, ez + wide);
        }
        if (north || south)
        {
            float z0 = north && !WaterLike(0, 0) ? -wide : 0, z1 = south && !WaterLike(0, H - 1) ? ez + wide : ez;
            if (!west) Sheet(-wide, z0, -past, z1);
            z0 = north && !WaterLike(W - 1, 0) ? -wide : 0; z1 = south && !WaterLike(W - 1, H - 1) ? ez + wide : ez;
            if (!east) Sheet(ex + past, z0, ex + wide, z1);
        }
    }

    /// <summary>A rounded stone rim round every bath pool: it hides the bare cut of the floor and tells the eye that someone built this.</summary>
    private void BuildCoping()
    {
        const float wide = 0.34f, high = 0.1f;
        var boxes = new List<Transform3D>();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!InBath(x, y) || !WaterLike(x, y)) continue;
                foreach (var o in GridPos.Orthogonal)
                {
                    if (WaterLike(x + o.X, y + o.Y) || !In(x + o.X, y + o.Y)) continue;
                    var edge = new Vector3((x + 0.5f + o.X * 0.5f) * S, high * 0.5f - 0.03f, (y + 0.5f + o.Y * 0.5f) * S) + new Vector3(o.X, 0, o.Y) * (wide * 0.5f - 0.1f);
                    float run = S + 0.02f;   // corners are closed by the neighbours below
                    boxes.Add(new Transform3D(Basis.FromScale(o.X != 0 ? new Vector3(wide, high, run) : new Vector3(run, high, wide)), edge));
                    // the outer corner, where two rims meet
                    foreach (var q in GridPos.Orthogonal)
                    {
                        if (q.X * o.X + q.Y * o.Y != 0 || WaterLike(x + q.X, y + q.Y) || o.X == 0) continue;
                        var corner = new Vector3((x + 0.5f + (o.X + q.X) * 0.5f) * S, high * 0.5f - 0.03f, (y + 0.5f + (o.Y + q.Y) * 0.5f) * S) + new Vector3(o.X + q.X, 0, o.Y + q.Y) * (wide * 0.5f - 0.1f);
                        boxes.Add(new Transform3D(Basis.FromScale(new Vector3(wide, high + 0.02f, wide)), corner));
                    }
                }
            }
        if (boxes.Count == 0) return;
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = Vector3.One }, InstanceCount = boxes.Count };
        for (int i = 0; i < boxes.Count; i++) mm.SetInstanceTransform(i, boxes[i]);
        var pbr = MaterialLibrary.Pbr("sandstone_tiles");
        var stone = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.8f, 0.79f, 0.74f), AlbedoTexture = pbr.Albedo, NormalEnabled = true, NormalTexture = pbr.Normal, Roughness = 0.5f,
            Uv1Triplanar = true, Uv1WorldTriplanar = true, Uv1Scale = Vector3.One * 0.45f,
        };
        _view.AddChild(new MultiMeshInstance3D { Name = "Coping", Multimesh = mm, MaterialOverride = stone });
    }

    // ------------------------------------------------------------------ bridges (Surface.Bridge tiles)

    /// <summary>
    /// One structure per crossing: a deck from bank to bank in a single plane, on two long beams, with posts and rails;
    /// over a chasm it is braced against the rock, over water it stands on piles. The view learns where the decks are,
    /// so people and markers stand on them and not on whatever is underneath.
    /// </summary>
    private void BuildBridges()
    {
        var planks = new MeshBuilder(); var beams = new MeshBuilder();
        var seen = new bool[W * H];
        for (int y0 = 0; y0 < H; y0++)
            for (int x0 = 0; x0 < W; x0++)
            {
                if (seen[y0 * W + x0] || T(x0, y0).Surface != Surface.Bridge || !T(x0, y0).Walkable) continue;
                var cells = new List<(int X, int Y)> { (x0, y0) };
                seen[y0 * W + x0] = true;
                for (int i = 0; i < cells.Count; i++)
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int ax = cells[i].X + dx, ay = cells[i].Y + dy;
                        if (!In(ax, ay) || seen[ay * W + ax] || T(ax, ay).Surface != Surface.Bridge || !T(ax, ay).Walkable) continue;
                        seen[ay * W + ax] = true; cells.Add((ax, ay));
                    }
                int ax0 = cells.Min(c => c.X), ax1 = cells.Max(c => c.X), ay0 = cells.Min(c => c.Y), ay1 = cells.Max(c => c.Y);
                int spanX = ax1 - ax0 + 1, spanY = ay1 - ay0 + 1;
                if (cells.Count >= spanX * spanY * 0.6f && Mathf.Min(spanX, spanY) <= 4) Crossing(cells, ax0, ay0, ax1, ay1, planks, beams);
                else foreach (var c in cells) Crossing(new List<(int, int)> { c }, c.X, c.Y, c.X, c.Y, planks, beams);   // a winding walkway: board by board
            }
        if (planks.IsEmpty) return;
        var mesh = new ArrayMesh();
        planks.Commit(mesh, MaterialLibrary.Prop("wood_old"));
        beams.Commit(mesh, MaterialLibrary.Prop("wood_dark"));
        AddMesh("Bridges", mesh);
    }

    private void Crossing(List<(int X, int Y)> cells, int x0, int y0, int x1, int y1, MeshBuilder planks, MeshBuilder beams)
    {
        bool Deck(int ax, int ay) => In(ax, ay) && T(ax, ay).Surface == Surface.Bridge;
        bool Land(int ax, int ay) => K(ax, ay) == TileKind.Floor && T(ax, ay).Surface != Surface.Bridge;
        int ew = 0, ns = 0;
        for (int y = y0; y <= y1; y++) { if (Land(x0 - 1, y) || Deck(x0 - 1, y)) ew++; if (Land(x1 + 1, y) || Deck(x1 + 1, y)) ew++; }
        for (int x = x0; x <= x1; x++) { if (Land(x, y0 - 1) || Deck(x, y0 - 1)) ns++; if (Land(x, y1 + 1) || Deck(x, y1 + 1)) ns++; }
        float fx = ew / (2f * (y1 - y0 + 1)), fy = ns / (2f * (x1 - x0 + 1));   // how much of each pair of ends meets land
        bool alongX = Mathf.Abs(fx - fy) > 0.05f ? fx > fy : x1 - x0 >= y1 - y0;
        bool chasm = cells.Exists(c => _overChasm[c.Y * W + c.X]), single = cells.Count == 1;
        bool built = _view.FineH == null;

        // local frame: +X along the bridge from its first end, Z across, Y = 0 at the deck's mid height
        float len = (alongX ? x1 - x0 + 1 : y1 - y0 + 1) * S, wide = (alongX ? y1 - y0 + 1 : x1 - x0 + 1) * S * 0.92f;
        var mid = new Vector3((x0 + x1 + 1) * 0.5f * S, 0, (y0 + y1 + 1) * 0.5f * S);
        var dir = alongX ? Vector3.Right : Vector3.Back;
        float reach = built ? 0.05f : single ? 0f : chasm ? S * 0.95f : S * 0.45f;   // the drawn bank is rounder than the grid: rest well onto it
        float half = len * 0.5f + reach;
        // a pier meets land at one end only: it stays level over the water
        bool Ashore(int side)
        {
            for (int y = y0; alongX && y <= y1; y++) if (Land(side < 0 ? x0 - 1 : x1 + 1, y)) return true;
            for (int x = x0; !alongX && x <= x1; x++) if (Land(x, side < 0 ? y0 - 1 : y1 + 1)) return true;
            return false;
        }
        float Bank(float side)
        {
            float best = float.MinValue;
            for (float d = 0.2f; d <= 1.3f; d += 0.35f) { var p = mid + dir * side * (half + d * S * 0.5f); best = Mathf.Max(best, _view.GroundHeight(p.X, p.Z)); }
            return best;
        }
        float a, b;
        if (single && !Land(x0 - 1, y0) && !Land(x0 + 1, y0) && !Land(x0, y0 - 1) && !Land(x0, y0 + 1)) a = b = DeckHeight(x0, y0);
        else { a = Bank(-1); b = Bank(1); float level = DeckHeight((x0 + x1) / 2, (y0 + y1) / 2) - 0.14f; if (a < level - 2.5f) a = b; if (b < level - 2.5f) b = a; if (a < level - 2.5f) a = b = level; if (!chasm && !single) { if (!Ashore(-1)) a = b; else if (!Ashore(1)) b = a; } a += 0.1f; b += 0.1f; }
        // a stump of a bridge that is down: it sags towards the water and ends in the air
        bool broken = _map.Objects.Exists(o => o.Kind == "broken_bridge" && cells.Exists(c => Mathf.Abs(c.X - o.Pos.X) <= 4 && Mathf.Abs(c.Y - o.Pos.Y) <= 4));
        int gone = !broken ? 0 : Ashore(-1) ? 1 : -1;   // the end that is gone
        if (gone > 0) b = a - 0.45f; else if (gone < 0) a = b - 0.45f;
        _view.Decks.Add(new LevelView.DeckSpan(new Vector2(mid.X, mid.Z), alongX, half, wide * 0.5f + 0.2f, a + 0.04f, b + 0.04f));

        float pitch = Mathf.Atan2(b - a, half * 2f);
        var basis = (alongX ? Basis.Identity : new Basis(Vector3.Up, -Mathf.Pi / 2f)) * new Basis(Vector3.Back, pitch);
        var xf = new Transform3D(basis, mid + Vector3.Up * ((a + b) * 0.5f));
        planks.Push(xf); beams.Push(xf);
        int n = Mathf.Max(4, Mathf.RoundToInt(half * 2f / 0.27f));
        for (int i = 0; i < n; i++)
        {
            float px = -half + (i + 0.5f) * half * 2f / n;
            if (gone != 0 && px * gone > half * 0.35f && R(x0 * 31 + i, y0, 75) < 0.4f) continue;
            planks.Tint = Shade(0.8f + 0.34f * R(x0 * 31 + i, y0, 72));
            planks.Box(new Vector3(px, (R(x0 * 31 + i, y0, 71) - 0.5f) * 0.03f, (R(x0 * 31 + i, y0, 74) - 0.5f) * 0.07f), new Vector3(half * 2f / n - 0.022f, 0.075f, wide + (R(x0 * 31 + i, y0, 73) - 0.5f) * 0.14f), 0.012f);
        }
        beams.Tint = Shade(0.78f);
        foreach (int sgn in new[] { -1, 1 })
        {
            float z = sgn * wide * 0.39f;
            beams.Box(new Vector3(0, -0.17f, z), new Vector3(half * 2f, 0.24f, 0.2f), 0.025f);
            // rails, unless there is more deck or ground beside it
            bool open = false;
            foreach (var c in cells)
            {
                bool rim = alongX ? c.Y == (sgn < 0 == (xf.Basis * Vector3.Back).Z > 0 ? y0 : y1) : c.X == (sgn < 0 == (xf.Basis * Vector3.Back).X > 0 ? x0 : x1);
                int ox = alongX ? c.X : c.X + ((xf.Basis * Vector3.Back).X * sgn > 0 ? 1 : -1), oy = alongX ? c.Y + ((xf.Basis * Vector3.Back).Z * sgn > 0 ? 1 : -1) : c.Y;
                if (rim && !Deck(ox, oy) && !Land(ox, oy)) open = true;
            }
            if (open)
            {
                float rz = sgn * wide * 0.475f;
                if (gone != 0)
                {
                    // two posts by the bank, and a rail that breaks off
                    foreach (float at in new[] { -0.86f, -0.1f })
                        beams.Beam(new Vector3(gone * half * at, -0.2f, rz), new Vector3(gone * half * (at + 0.03f), at < -0.5f ? 1.05f : 0.8f, rz + sgn * (at < -0.5f ? 0.02f : 0.16f)), 0.08f, 0.065f, 6);
                    beams.Beam(new Vector3(-gone * half * 0.9f, 0.88f, rz), new Vector3(gone * half * (0.05f + 0.3f * R(x0, y0 + sgn, 76)), 0.5f, rz + sgn * 0.2f), 0.05f, 0.03f, 6);
                    continue;
                }
                int posts = Mathf.Max(2, Mathf.RoundToInt(half * 2f / 1.7f) + 1);
                for (int i = 0; i < posts; i++)
                {
                    float px = Mathf.Lerp(-half + 0.12f, half - 0.12f, i / (float)(posts - 1));
                    bool end = i == 0 || i == posts - 1;
                    beams.Box(new Vector3(px, end ? 0.42f : 0.36f, rz), new Vector3(end ? 0.17f : 0.11f, end ? 1.36f : 1.16f, end ? 0.17f : 0.11f), 0.018f);
                }
                beams.Box(new Vector3(0, 0.9f, rz), new Vector3(half * 2f - 0.2f, 0.09f, 0.075f), 0.012f);
                beams.Box(new Vector3(0, 0.5f, rz), new Vector3(half * 2f - 0.2f, 0.07f, 0.05f), 0.01f);
            }
            if (chasm && !single)
                foreach (int e in new[] { -1, 1 })
                {
                    // struts from the rock face up to the thirds of the span, tied across
                    beams.Beam(new Vector3(e * (half - reach * 0.55f), -3.3f, z), new Vector3(e * half * 0.3f, -0.24f, z), 0.13f, 0.11f, 7);
                    if (sgn > 0) beams.Beam(new Vector3(e * half * 0.52f, -1.35f, -z), new Vector3(e * half * 0.52f, -1.35f, z), 0.08f, 0.08f, 6);
                }
            else if (!chasm && cells.Exists(c => _overWater[c.Y * W + c.X]))
                for (float px = -half + reach + S * 0.5f; px < half - reach; px += S * 2f) beams.Cylinder(new Vector3(px, -2.6f, z), 0.11f, 0.1f, 2.5f, 8, false, false);
        }
        planks.Pop(); beams.Pop();
    }

    /// <summary>Height of a bridge deck: level with the nearest bank, a little above the ground.</summary>
    private float DeckHeight(int x, int y)
    {
        float best = 0; bool found = false;
        for (int r = 1; r <= 6 && !found; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int ax = x + dx, ay = y + dy;
                    if (K(ax, ay) != TileKind.Floor || T(ax, ay).Surface == Surface.Bridge) continue;
                    float h = _view.FineH != null ? _view.GroundHeight((ax + 0.5f) * S, (ay + 0.5f) * S) : _view.CellY[ay * W + ax];
                    if (!found || h > best) best = h;
                    found = true;
                }
        return best + 0.14f;
    }
}
