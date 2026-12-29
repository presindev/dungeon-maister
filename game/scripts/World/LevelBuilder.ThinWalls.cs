using System;
using System.Collections.Generic;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;

namespace DmGame.World;

// Interior partition walls. The map gives a wall a whole grid cell; themes with wall.thickness > 0 draw it as a
// slab of that thickness on the cell's centre lines (a post plus an arm towards every neighbouring wall or door
// cell), with the floor continued underneath up to the slab. Collision and sight still follow the map cells.
public sealed partial class LevelBuilder
{
    private bool[]? _liveWall;
    private HashSet<int>? _doorCells;

    /// <summary>Wall thickness in metres when this level draws thin walls, else 0.</summary>
    private float ThinWall => _theme.Family == "built" && _theme.Wall.Thickness > 0.05f ? Mathf.Min(_theme.Wall.Thickness, S) : 0f;

    /// <summary>Distance from a wall cell's centre to its visible face.</summary>
    private float WallHalf => ThinWall > 0 ? ThinWall * 0.5f : S * 0.5f;

    private void ClassifyThinWalls()
    {
        _liveWall = new bool[W * H];
        _doorCells = new HashSet<int>();
        foreach (var o in _map.Objects)
            if (o.Tags.Contains("door"))
                foreach (var c in o.Cells()) if (_map.InBounds(c)) _doorCells.Add(_map.Index(c));
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!IsWall(x, y)) continue;
                bool open = false;
                for (int dy = -1; dy <= 1 && !open; dy++)
                    for (int dx = -1; dx <= 1; dx++) if (IsOpen(x + dx, y + dy)) { open = true; break; }
                _liveWall[y * W + x] = open;
            }
    }

    private bool LiveWall(int x, int y) => In(x, y) && _liveWall![y * W + x];
    private bool WallArm(int x, int y, int d)
    {
        int nx = x + GridPos.Orthogonal[d].X, ny = y + GridPos.Orthogonal[d].Y;
        return LiveWall(nx, ny) || (In(nx, ny) && _doorCells!.Contains(ny * W + nx));
    }

    private void BuildThinWalls()
    {
        var art = _theme.Wall;
        float half = ThinWall * 0.5f, c0 = S * 0.5f - half, c1 = S * 0.5f + half;
        var side = new MeshBuilder { UseCustom = true };
        var top = new MeshBuilder { UseCustom = true };
        var timber = new MeshBuilder { UseCustom = true };
        bool framed = art.Timber, hull = art.Style == "hull";
        bool any = false;
        var capShade = Shade(0.1f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!LiveWall(x, y)) continue;
                any = true;
                var cs = ToColor(WallSides(x, y));
                float h = art.Height + (R(x, y, 13) - 0.5f) * 0.02f;
                float ox = x * S, oz = y * S;
                bool aN = WallArm(x, y, 0), aE = WallArm(x, y, 1), aS = WallArm(x, y, 2), aW = WallArm(x, y, 3);
                float low = 0f;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + GridPos.Orthogonal[d].X, ny = y + GridPos.Orthogonal[d].Y;
                    if (IsOpen(nx, ny)) low = Mathf.Min(low, _view.CellY![ny * W + nx]);
                }
                if (low < -3f) low = -3f;
                // rectangles: centre post, then one arm per connected side
                void Box(float x0, float z0, float x1, float z1, bool fN, bool fE, bool fS, bool fW)
                {
                    int t0 = top.AddRaw(new Vector3(ox + x0, h, oz + z0), Vector3.Up, capShade, cs), t1 = top.AddRaw(new Vector3(ox + x1, h, oz + z0), Vector3.Up, capShade, cs);
                    int t2 = top.AddRaw(new Vector3(ox + x1, h, oz + z1), Vector3.Up, capShade, cs), t3 = top.AddRaw(new Vector3(ox + x0, h, oz + z1), Vector3.Up, capShade, cs);
                    top.Tri(t0, t1, t2); top.Tri(t0, t2, t3);
                    if (fN) Face(new Vector3(ox + x1, 0, oz + z0), new Vector3(ox + x0, 0, oz + z0), new Vector3(0, 0, -1));
                    if (fS) Face(new Vector3(ox + x0, 0, oz + z1), new Vector3(ox + x1, 0, oz + z1), new Vector3(0, 0, 1));
                    if (fE) Face(new Vector3(ox + x1, 0, oz + z1), new Vector3(ox + x1, 0, oz + z0), new Vector3(1, 0, 0));
                    if (fW) Face(new Vector3(ox + x0, 0, oz + z0), new Vector3(ox + x0, 0, oz + z1), new Vector3(-1, 0, 0));
                }
                void Face(Vector3 a, Vector3 b, Vector3 n)
                {
                    // rows: floor, skirting top, wainscot line, top
                    float[] ys = { low, 0.16f, 0.17f, 1.05f, h };
                    float[] sh = { 0.42f, 0.5f, 0.86f, 0.97f, 1f };
                    float[] outv = { 0.035f, 0.035f, 0f, 0f, 0f };
                    var ra = new int[ys.Length]; var rb = new int[ys.Length];
                    for (int r = 0; r < ys.Length; r++)
                    {
                        ra[r] = side.AddRaw(a + n * outv[r] + Vector3.Up * ys[r], n, Shade(sh[r]), cs);
                        rb[r] = side.AddRaw(b + n * outv[r] + Vector3.Up * ys[r], n, Shade(sh[r]), cs);
                    }
                    for (int r = 0; r < ys.Length - 1; r++)
                    {
                        var geo = (side.V[rb[r]] - side.V[ra[r]]).Cross(side.V[rb[r + 1]] - side.V[ra[r]]);
                        if (geo.Dot(n) > 0) { side.Tri(ra[r], rb[r + 1], rb[r]); side.Tri(ra[r], ra[r + 1], rb[r + 1]); }
                        else { side.Tri(ra[r], rb[r], rb[r + 1]); side.Tri(ra[r], rb[r + 1], ra[r + 1]); }
                    }
                }
                // timber frame on the plaster: posts at the ends of each face, a dado rail and a top plate
                void Plank(Vector3 a, Vector3 b, Vector3 n, float y0, float y1, float o)
                {
                    var c = Shade(1f);
                    int i0 = timber.AddRaw(a + n * o + Vector3.Up * y0, n, Shade(0.8f), cs), i1 = timber.AddRaw(b + n * o + Vector3.Up * y0, n, Shade(0.8f), cs);
                    int i2 = timber.AddRaw(b + n * o + Vector3.Up * y1, n, c, cs), i3 = timber.AddRaw(a + n * o + Vector3.Up * y1, n, c, cs);
                    var geo = (timber.V[i1] - timber.V[i0]).Cross(timber.V[i2] - timber.V[i0]);
                    if (geo.Dot(n) > 0) { timber.Tri(i0, i2, i1); timber.Tri(i0, i3, i2); } else { timber.Tri(i0, i1, i2); timber.Tri(i0, i2, i3); }
                    // top edge so the plank has thickness when seen from above
                    var up = Vector3.Up;
                    int j0 = timber.AddRaw(a + Vector3.Up * y1, up, c, cs), j1 = timber.AddRaw(b + Vector3.Up * y1, up, c, cs);
                    int j2 = timber.AddRaw(b + n * o + Vector3.Up * y1, up, c, cs), j3 = timber.AddRaw(a + n * o + Vector3.Up * y1, up, c, cs);
                    var g2 = (timber.V[j1] - timber.V[j0]).Cross(timber.V[j2] - timber.V[j0]);
                    if (g2.Dot(up) > 0) { timber.Tri(j0, j2, j1); timber.Tri(j0, j3, j2); } else { timber.Tri(j0, j1, j2); timber.Tri(j0, j2, j3); }
                }
                void Frame(Vector3 a, Vector3 b, Vector3 n)
                {
                    if (!framed) return;
                    var along = (b - a).Normalized(); float len = (b - a).Length();
                    if (hull)
                    {
                        Plank(a, b, n, h - 0.22f, h, 0.1f);                 // beam shelf
                        Plank(a, b, n, 1.2f, 1.34f, 0.05f);                 // stringer
                        Plank(a, b, n, 0.0f, 0.2f, 0.07f);                  // ceiling plank at the foot
                        int ribs = Mathf.Max(1, Mathf.RoundToInt(len / 1.0f));
                        if (len < 0.45f) ribs = 0;
                        for (int k = 0; k < ribs; k++)
                        {
                            var m = a + along * (len * (k + 0.5f) / ribs);
                            Plank(m - along * 0.085f, m + along * 0.085f, n, 0.0f, h - 0.22f, 0.12f);
                            // the rib has sides too, so it reads as a timber from a raking view
                            Plank(m - along * 0.085f + n * 0.12f, m - along * 0.085f, -along, 0.0f, h - 0.22f, 0.0f);
                            Plank(m + along * 0.085f, m + along * 0.085f + n * 0.12f, along, 0.0f, h - 0.22f, 0.0f);
                        }
                        return;
                    }
                    Plank(a, b, n, h - 0.2f, h, 0.04f);
                    Plank(a, b, n, 1.02f, 1.13f, 0.03f);
                    if (len > 0.9f || Hash.F(x * 7 + (int)(a.X * 3), y * 5 + (int)(a.Z * 3), _seed ^ 0xF4u) < 0.5f)
                    {
                        Plank(a, a + along * 0.07f, n, 0.17f, h - 0.2f, 0.035f);
                        Plank(b - along * 0.07f, b, n, 0.17f, h - 0.2f, 0.035f);
                    }
                }
                void FBox(float x0, float z0, float x1, float z1, bool fN, bool fE, bool fS, bool fW)
                {
                    if (fN) Frame(new Vector3(ox + x1, 0, oz + z0), new Vector3(ox + x0, 0, oz + z0), new Vector3(0, 0, -1));
                    if (fS) Frame(new Vector3(ox + x0, 0, oz + z1), new Vector3(ox + x1, 0, oz + z1), new Vector3(0, 0, 1));
                    if (fE) Frame(new Vector3(ox + x1, 0, oz + z1), new Vector3(ox + x1, 0, oz + z0), new Vector3(1, 0, 0));
                    if (fW) Frame(new Vector3(ox + x0, 0, oz + z0), new Vector3(ox + x0, 0, oz + z1), new Vector3(-1, 0, 0));
                }
                // long faces as one run per side so posts land on cell boundaries
                if (aE && aW) { FBox(0, c0, S, c1, !aN, false, !aS, false); }
                else if (aN && aS) { FBox(c0, 0, c1, S, false, !aE, false, !aW); }
                else
                {
                    FBox(c0, c0, c1, c1, !aN, !aE, !aS, !aW);
                    if (aN) FBox(c0, 0, c1, c0, false, true, false, true);
                    if (aS) FBox(c0, c1, c1, S, false, true, false, true);
                    if (aW) FBox(0, c0, c0, c1, true, false, true, false);
                    if (aE) FBox(c1, c0, S, c1, true, false, true, false);
                }
                Box(c0, c0, c1, c1, !aN, !aE, !aS, !aW);
                if (aN) Box(c0, 0, c1, c0, false, true, false, true);
                if (aS) Box(c0, c1, c1, S, false, true, false, true);
                if (aW) Box(0, c0, c0, c1, true, false, true, false);
                if (aE) Box(c1, c0, S, c1, true, false, true, false);
            }
        if (!any) return;
        var mesh = new ArrayMesh();
        var mat = SurfaceMaterial(art, cut: true);
        side.Commit(mesh, mat);
        top.Commit(mesh, mat);
        if (!timber.IsEmpty)
            timber.Commit(mesh, SurfaceMaterial(new SurfaceArt { A = "planks_dark", Scale = 1.8f, Tint = art.TimberTint ?? "#7a5c44", Macro = 0.15f }, cut: true));
        AddMesh("Walls", mesh);
    }

    /// <summary>Floor continued under thin wall cells, one quarter cell at a time, wherever that quarter touches open floor.</summary>
    private void AddFloorUnderThinWalls(Func<string, MeshBuilder> B)
    {
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!LiveWall(x, y)) continue;
                for (int qy = 0; qy < 2; qy++)
                    for (int qx = 0; qx < 2; qx++)
                    {
                        int dx = qx == 0 ? -1 : 1, dy = qy == 0 ? -1 : 1;
                        (int X, int Y)[] cand = { (x + dx, y), (x, y + dy), (x + dx, y + dy) };
                        int fx = -1, fy = -1;
                        foreach (var c in cand)
                            if (In(c.X, c.Y) && T(c.X, c.Y).Kind == TileKind.Floor && T(c.X, c.Y).Surface != Surface.Bridge) { fx = c.X; fy = c.Y; break; }
                        if (fx < 0) continue;
                        var t = T(fx, fy);
                        string sname = SurfaceName(t.Surface);
                        if (SoftSurfaces.Contains(t.Surface)) sname = HardNear(fx, fy) ?? sname;
                        var b = B(sname);
                        float cy = _view.CellY![fy * W + fx];
                        float x0 = (x + qx * 0.5f) * S, z0 = (y + qy * 0.5f) * S, x1 = x0 + S * 0.5f, z1 = z0 + S * 0.5f;
                        // darker towards the wall line: baked contact shadow
                        float Sh(float vx, float vz)
                        {
                            float d = Mathf.Min(Mathf.Abs(vx - (x + 0.5f) * S), Mathf.Abs(vz - (y + 0.5f) * S));
                            return Mathf.Lerp(0.55f, 0.92f, Mathf.Clamp(d / (S * 0.5f), 0f, 1f));
                        }
                        int i0 = b.AddRaw(new Vector3(x0, cy, z0), Vector3.Up, Shade(Sh(x0, z0)), default);
                        int i1 = b.AddRaw(new Vector3(x1, cy, z0), Vector3.Up, Shade(Sh(x1, z0)), default);
                        int i2 = b.AddRaw(new Vector3(x1, cy, z1), Vector3.Up, Shade(Sh(x1, z1)), default);
                        int i3 = b.AddRaw(new Vector3(x0, cy, z1), Vector3.Up, Shade(Sh(x0, z1)), default);
                        b.Tri(i0, i1, i2); b.Tri(i0, i2, i3);
                    }
            }
    }
}
