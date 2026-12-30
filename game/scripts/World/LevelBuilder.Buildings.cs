using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using DmGame.Render;
using Godot;

namespace DmGame.World;

// Village buildings (outdoor family): roofed zones become houses with Medieval Village MegaKit facades on the
// outer cell boundary, thick plastered inner walls that take part in the cutaway, a floor from the tile surface
// and a procedural tiled gable roof that fades away when the party is inside.
public sealed partial class LevelBuilder
{
    private const float WallH = 3.12f;
    private static readonly Dictionary<string, StandardMaterial3D> KitMats = new();
    /// <summary>Weathered clay, over a texture that is itself a saturated red: terracotta, brown, umber, greyed.</summary>
    private static readonly Color[] RoofTints = { new(0.66f, 0.86f, 0.8f), new(0.52f, 0.92f, 0.88f), new(0.42f, 0.9f, 0.95f), new(0.5f, 1f, 1f), new(0.6f, 0.78f, 0.68f) };

    private static Texture2D? _oldTiles;

    /// <summary>The kit paints the moss between its tiles neon green; here it becomes a dull olive, the clay is left alone.</summary>
    private static Texture2D DullMoss(Texture2D src)
    {
        var img = src.GetImage();
        if (img == null) return src;
        if (img.IsCompressed() && img.Decompress() != Error.Ok) return src;
        img.ClearMipmaps();
        img.Convert(Image.Format.Rgba8);
        var px = img.GetData();
        for (int i = 0; i + 3 < px.Length; i += 4)
        {
            int r = px[i], g = px[i + 1], b = px[i + 2];
            int excess = g - Math.Max(r, b);
            if (excess <= 0) continue;
            float k = Mathf.Clamp(excess / 40f, 0f, 1f);
            float lum = 0.35f * g + 0.45f * r + 0.2f * b;
            px[i] = (byte)Mathf.Lerp(r, lum * 1.0f, k); px[i + 1] = (byte)Mathf.Lerp(g, lum * 0.92f, k); px[i + 2] = (byte)Mathf.Lerp(b, lum * 0.5f, k);
        }
        var done = Image.CreateFromData(img.GetWidth(), img.GetHeight(), false, Image.Format.Rgba8, px);
        done.GenerateMipmaps();
        return ImageTexture.CreateFromImage(done);
    }

    private static StandardMaterial3D KitMaterial(string tex, float uv, Color tint, float rough = 1f)
    {
        string key = $"{tex}:{uv}:{tint}";
        if (KitMats.TryGetValue(key, out var m)) return m;
        string dir = "res://assets/kits/quaternius/village/";
        Texture2D? L(string n) => ResourceLoader.Exists(dir + n) ? GD.Load<Texture2D>(dir + n) : null;
        m = new StandardMaterial3D
        {
            AlbedoTexture = L($"T_{tex}_BaseColor.png"), AlbedoColor = tint, Roughness = rough,
            Uv1Scale = new Vector3(uv, uv, uv), TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
        };
        if (tex == "RoundTiles" && m.AlbedoTexture is { } tiles) m.AlbedoTexture = _oldTiles ??= DullMoss(tiles);
        var nrm = L($"T_{tex}_Normal.png");
        if (nrm != null) { m.NormalEnabled = true; m.NormalTexture = nrm; m.NormalScale = 1.2f; }
        var r = L($"T_{tex}_Roughness.png");
        if (r != null) { m.RoughnessTexture = r; m.RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Green; }
        KitMats[key] = m;
        return m;
    }

    private static void OQuad(MeshBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 n, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3)
    {
        int i0 = b.Add(p0, n, u0), i1 = b.Add(p1, n, u1), i2 = b.Add(p2, n, u2), i3 = b.Add(p3, n, u3);
        var geo = (p1 - p0).Cross(p2 - p0);
        if (geo.Dot(n) > 0) { b.Tri(i0, i2, i1); b.Tri(i0, i3, i2); } else { b.Tri(i0, i1, i2); b.Tri(i0, i2, i3); }
    }

    private static void OTri(MeshBuilder b, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 n, float uv)
    {
        Vector2 U(Vector3 p) => new((Mathf.Abs(n.X) > 0.5f ? p.Z : p.X) * uv, -p.Y * uv);
        int i0 = b.Add(p0, n, U(p0)), i1 = b.Add(p1, n, U(p1)), i2 = b.Add(p2, n, U(p2));
        var geo = (p1 - p0).Cross(p2 - p0);
        if (geo.Dot(n) > 0) b.Tri(i0, i2, i1); else b.Tri(i0, i1, i2);
    }

    private void BuildBuildings()
    {
        var comp = new int[W * H];
        int count = 0;
        var stack = new Stack<(int, int)>();
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!_building[y * W + x] || comp[y * W + x] != 0) continue;
                count++;
                var cells = new List<(int X, int Y)>();
                comp[y * W + x] = count; stack.Push((x, y));
                while (stack.Count > 0)
                {
                    var (cx, cy) = stack.Pop();
                    cells.Add((cx, cy));
                    for (int d = 0; d < 4; d++)
                    {
                        var o = GridPos.Orthogonal[d];
                        int nx = cx + o.X, ny = cy + o.Y;
                        if (In(nx, ny) && _building[ny * W + nx] && comp[ny * W + nx] == 0) { comp[ny * W + nx] = count; stack.Push((nx, ny)); }
                    }
                }
                BuildBuilding(count, cells, comp);
            }
    }

    private void BuildBuilding(int id, List<(int X, int Y)> cells, int[] comp)
    {
        bool Mine(int x, int y) => In(x, y) && comp[y * W + x] == id;
        bool Inside(int x, int y) => Mine(x, y) && K(x, y) != TileKind.Wall;
        bool WallCell(int x, int y) => Mine(x, y) && K(x, y) == TileKind.Wall;
        if (!cells.Any(c => Inside(c.X, c.Y))) return;

        int minX = cells.Min(c => c.X), maxX = cells.Max(c => c.X), minY = cells.Min(c => c.Y), maxY = cells.Max(c => c.Y);
        float y0 = cells.Max(c => _view.GroundHeight((c.X + 0.5f) * S, (c.Y + 0.5f) * S));
        uint bs = Hash.U(minX, minY, _seed ^ 0xB11D);
        var root = new Node3D { Name = $"Building{id}" };
        _view.AddChild(root);
        var bv = new LevelView.BuildingView { Cells = new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1), Zone = -1 };
        foreach (var c in cells)
        {
            if (!Inside(c.X, c.Y)) continue;
            int z = T(c.X, c.Y).Zone;
            if (bv.Zone < 0) bv.Zone = z;
            if (z >= 0) _view.Buildings.TryAdd(z, bv);
        }

        // ---- floors
        var floors = new Dictionary<string, MeshBuilder>();
        foreach (var c in cells)
        {
            if (!Inside(c.X, c.Y)) continue;
            string sn = SurfaceName(T(c.X, c.Y).Surface);
            if (!floors.TryGetValue(sn, out var fb)) floors[sn] = fb = new MeshBuilder { UseCustom = true };
            float fy = y0 + 0.05f;
            int a = fb.AddRaw(new Vector3(c.X * S, fy, c.Y * S), Vector3.Up, Shade(1f), default);
            int b2 = fb.AddRaw(new Vector3((c.X + 1) * S, fy, c.Y * S), Vector3.Up, Shade(1f), default);
            int c2 = fb.AddRaw(new Vector3((c.X + 1) * S, fy, (c.Y + 1) * S), Vector3.Up, Shade(1f), default);
            int d2 = fb.AddRaw(new Vector3(c.X * S, fy, (c.Y + 1) * S), Vector3.Up, Shade(1f), default);
            fb.Tri(a, b2, c2); fb.Tri(a, c2, d2);
        }
        var floorMesh = new ArrayMesh();
        foreach (var (sn, fb) in floors) fb.Commit(floorMesh, SurfaceMaterial(_theme.SurfaceFor(sn), cut: false));
        if (floorMesh.GetSurfaceCount() > 0) AddMesh("Floor", floorMesh, castShadow: false, parent: root);

        // ---- thick inner walls (cutaway by building)
        var sides = new Dictionary<(int, int), Vector4>();
        foreach (var c in cells)
        {
            if (!WallCell(c.X, c.Y)) continue;
            var v = new float[4];
            for (int d = 0; d < 4; d++) { var o = GridPos.Orthogonal[d]; if (Inside(c.X + o.X, c.Y + o.Y)) v[d] = 1f; }
            sides[(c.X, c.Y)] = new Vector4(v[0], v[1], v[2], v[3]);
        }
        foreach (var k in sides.Keys.ToList())
        {
            if (sides[k] != Vector4.Zero) continue;
            var s = Vector4.Zero;
            for (int d = 0; d < 4; d++)
            {
                var o = GridPos.Orthogonal[d];
                if (sides.TryGetValue((k.Item1 + o.X, k.Item2 + o.Y), out var n) ) s = new Vector4(Mathf.Max(s.X, n.X), Mathf.Max(s.Y, n.Y), Mathf.Max(s.Z, n.Z), Mathf.Max(s.W, n.W));
            }
            sides[k] = s;
        }
        var wb = new MeshBuilder { UseCustom = true };
        const float outerInset = 0.33f;
        foreach (var c in cells)
        {
            if (!WallCell(c.X, c.Y)) continue;
            var cs = ToColor(sides[(c.X, c.Y)]);
            // rectangle of the block, pulled in on the outer sides so that the kit facade sits in front of it
            float x0 = c.X * S, x1 = (c.X + 1) * S, z0 = c.Y * S, z1 = (c.Y + 1) * S;
            if (!Mine(c.X - 1, c.Y)) x0 += outerInset;
            if (!Mine(c.X + 1, c.Y)) x1 -= outerInset;
            if (!Mine(c.X, c.Y - 1)) z0 += outerInset;
            if (!Mine(c.X, c.Y + 1)) z1 -= outerInset;
            float yb = y0 - 0.3f, yt = y0 + WallH - 0.02f;
            var cap = Shade(0.06f);
            int t0 = wb.AddRaw(new Vector3(x0, yt, z0), Vector3.Up, cap, cs), t1 = wb.AddRaw(new Vector3(x1, yt, z0), Vector3.Up, cap, cs);
            int t2 = wb.AddRaw(new Vector3(x1, yt, z1), Vector3.Up, cap, cs), t3 = wb.AddRaw(new Vector3(x0, yt, z1), Vector3.Up, cap, cs);
            wb.Tri(t0, t1, t2); wb.Tri(t0, t2, t3);
            for (int d = 0; d < 4; d++)
            {
                var o = GridPos.Orthogonal[d];
                int nx = c.X + o.X, ny = c.Y + o.Y;
                if (WallCell(nx, ny) && sides[(nx, ny)] == sides[(c.X, c.Y)]) continue;
                bool interior = Inside(nx, ny);
                Vector3 pa, pb;
                if (o.Y < 0) { pa = new Vector3(x0, 0, z0); pb = new Vector3(x1, 0, z0); }
                else if (o.Y > 0) { pa = new Vector3(x1, 0, z1); pb = new Vector3(x0, 0, z1); }
                else if (o.X > 0) { pa = new Vector3(x1, 0, z0); pb = new Vector3(x1, 0, z1); }
                else { pa = new Vector3(x0, 0, z1); pb = new Vector3(x0, 0, z0); }
                var n = new Vector3(o.X, 0, o.Y);
                var col = Shade(interior ? 1f : 0.6f);
                var low = Shade(interior ? 0.8f : 0.5f);
                int i0 = wb.AddRaw(pa + Vector3.Up * yb, n, low, cs), i1 = wb.AddRaw(pb + Vector3.Up * yb, n, low, cs);
                int i2 = wb.AddRaw(pb + Vector3.Up * yt, n, col, cs), i3 = wb.AddRaw(pa + Vector3.Up * yt, n, col, cs);
                var geo = (wb.V[i1] - wb.V[i0]).Cross(wb.V[i2] - wb.V[i0]);
                if (geo.Dot(n) > 0) { wb.Tri(i0, i2, i1); wb.Tri(i0, i3, i2); } else { wb.Tri(i0, i1, i2); wb.Tri(i0, i2, i3); }
            }
        }
        var innerMat = SurfaceMaterial(_theme.Building.Inner, cut: true);
        bv.InnerWall = innerMat;
        var wallMesh = new ArrayMesh();
        wb.Commit(wallMesh, innerMat);
        if (wallMesh.GetSurfaceCount() > 0) AddMesh("InnerWalls", wallMesh, parent: root);

        // ---- kit facades on the outer boundary
        bool brick = _theme.Building.Facade == "brick" || (_theme.Building.Facade == "mixed" && Hash.F(bs ^ 3) < 0.35f);
        string fam = brick ? "UnevenBrick" : "Plaster";
        string time = _map.Ambience.TimeOfDay;
        float glow = time == "night" ? 3.2f : time is "dusk" or "dawn" ? 1.8f : _map.Ambience.Weather == "storm" ? 1.5f : _map.Ambience.Weather is "rain" or "fog" ? 0.9f : 0f;   // lamps are lit on a dark day too
        var windowObjs = new Dictionary<(int, int), MapObject>();
        foreach (var o in _map.Objects)
            if (o.Kind is "window" or "arrow_slit" or "stained_glass" && Mine(o.Pos.X, o.Pos.Y)) { windowObjs[(o.Pos.X, o.Pos.Y)] = o; _buildingHandled.Add(o.Id); }
        var paneLit = new StandardMaterial3D
        {
            AlbedoColor = new Color(0.05f, 0.04f, 0.03f), Roughness = 0.3f, EmissionEnabled = glow > 0, Emission = new Color(1f, 0.66f, 0.3f), EmissionEnergyMultiplier = glow,
        };
        var paneDark = new StandardMaterial3D { AlbedoColor = new Color(0.035f, 0.045f, 0.06f), Roughness = 0.15f, MetallicSpecular = 0.8f };
        var facade = new Node3D { Name = "Facade" };
        root.AddChild(facade);
        void Module(string scene, Vector3 pos, float yaw, Vector2 normal, Material? glass = null)
        {
            var ps = KitScene("village/" + scene);
            if (ps == null) return;
            var n = ps.Instantiate<Node3D>();
            n.Position = pos; n.Rotation = new Vector3(0, yaw, 0);
            facade.AddChild(n);
            var list = new List<GeometryInstance3D>();
            LevelView.CollectGeometry(n, list);
            foreach (var g in list)
            {
                g.GIMode = GeometryInstance3D.GIModeEnum.Static; bv.Facade.Add((g, normal));
                if (glass != null && g is MeshInstance3D mi && mi.Mesh != null)
                    for (int si = 0; si < mi.Mesh.GetSurfaceCount(); si++)
                        if ((mi.Mesh.SurfaceGetMaterial(si)?.ResourceName ?? "").Contains("Glass")) mi.SetSurfaceOverrideMaterial(si, glass);
            }
        }
        int lights = 0;
        foreach (var c in cells)
        {
            for (int d = 0; d < 4; d++)
            {
                var o = GridPos.Orthogonal[d];
                if (Mine(c.X + o.X, c.Y + o.Y)) continue;
                var nrm = new Vector2(o.X, o.Y);
                var pos = new Vector3((c.X + 0.5f + o.X * 0.5f) * S, y0 - 0.04f, (c.Y + 0.5f + o.Y * 0.5f) * S);
                float yaw = Mathf.Atan2(o.X, o.Y);
                uint h = Hash.U(c.X * 4 + d, c.Y, bs);
                if (!WallCell(c.X, c.Y))
                {
                    Module($"Wall_{fam}_Door_Flat", pos, yaw, nrm);
                    continue;
                }
                if (windowObjs.ContainsKey((c.X, c.Y)))
                {
                    Module($"Wall_{fam}_Window_Wide_Flat", pos, yaw, nrm);
                    bool lit = glow > 0 && Hash.F(h ^ 9) < 0.8f;
                    Module("Window_Wide_Flat1", pos, yaw, nrm, lit ? paneLit : paneDark);
                    if (Hash.F(h ^ 5) < 0.6f) Module("WindowShutters_Wide_Flat_Open", pos, yaw, nrm);
                    var pane = new MeshInstance3D
                    {
                        Mesh = new QuadMesh { Size = new Vector2(1.5f, 1.5f) }, MaterialOverride = lit ? paneLit : paneDark,
                        Position = pos + new Vector3(o.X, 0, o.Y) * -0.29f + Vector3.Up * 1.75f, Rotation = new Vector3(0, yaw, 0),
                        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    };
                    facade.AddChild(pane);
                    bv.Facade.Add((pane, nrm));
                    if (lit && lights < 6)
                    {
                        lights++;
                        facade.AddChild(new OmniLight3D
                        {
                            LightColor = new Color(1f, 0.68f, 0.36f), LightEnergy = glow * 0.55f, OmniRange = 6f, OmniAttenuation = 1.4f, ShadowEnabled = false,
                            LightSpecular = 0.2f, LightVolumetricFogEnergy = 1.5f, Position = pos + new Vector3(o.X, 0, o.Y) * 0.9f + Vector3.Up * 1.7f,
                        });
                    }
                    continue;
                }
                float r = Hash.F(h);
                Module(brick ? $"Wall_UnevenBrick_Straight" : r < 0.62f ? "Wall_Plaster_Straight" : r < 0.72f ? "Wall_Plaster_WoodGrid" : "Wall_Plaster_Straight_Base", pos, yaw, nrm);
            }
        }
        // corner posts where the outline turns outward
        for (int gy = minY; gy <= maxY + 1; gy++)
            for (int gx = minX; gx <= maxX + 1; gx++)
            {
                int n = 0; Vector2 dir = Vector2.Zero;
                for (int dy = -1; dy <= 0; dy++)
                    for (int dx = -1; dx <= 0; dx++)
                        if (Mine(gx + dx, gy + dy)) { n++; dir -= new Vector2(dx + 0.5f, dy + 0.5f); }
                if (n != 1) continue;
                Module("Corner_ExteriorWide_Wood", new Vector3(gx * S, y0 - 0.04f, gy * S), 0, dir.Normalized());
            }

        // ---- roof
        if (!_theme.Building.Roofs) return;
        var roofRoot = new Node3D { Name = "Roof" };
        root.AddChild(roofRoot);
        const float ov = 0.6f;
        float rx0 = minX * S - ov, rx1 = (maxX + 1) * S + ov, rz0 = minY * S - ov, rz1 = (maxY + 1) * S + ov;
        bool alongX = (rx1 - rx0) >= (rz1 - rz0);
        float span = alongX ? rz1 - rz0 : rx1 - rx0, len = alongX ? rx1 - rx0 : rz1 - rz0;
        float half = span * 0.5f, rise = Mathf.Min(half * 0.85f, 3.6f + half * 0.12f);
        float eave = y0 + WallH - 0.12f - ov * rise / half, ridge = eave + rise;
        float slopeLen = Mathf.Sqrt(half * half + rise * rise);
        // local frame: u along the ridge (0..len), v across (−half..half)
        Vector3 P(float u, float v, float y) => alongX ? new Vector3(rx0 + u, y, (rz0 + rz1) * 0.5f + v) : new Vector3((rx0 + rx1) * 0.5f + v, y, rz0 + u);
        Vector3 Dir(float u, float v, float y) => alongX ? new Vector3(u, y, v) : new Vector3(v, y, u);
        var tiles = new MeshBuilder();
        var under = new MeshBuilder();
        const float th = 0.16f, uvs = 0.42f;
        for (int sgn = -1; sgn <= 1; sgn += 2)
        {
            var n = Dir(0, sgn * rise, half).Normalized();
            Vector3 a = P(0, sgn * half, eave), b = P(len, sgn * half, eave), c = P(len, 0, ridge), d = P(0, 0, ridge);
            OQuad(tiles, a + n * th, b + n * th, c + n * th, d + n * th, n, new Vector2(0, slopeLen * uvs), new Vector2(len * uvs, slopeLen * uvs), new Vector2(len * uvs, 0), new Vector2(0, 0));
            OQuad(under, a, b, c, d, -n, default, new Vector2(len * 0.5f, 0), new Vector2(len * 0.5f, slopeLen * 0.5f), new Vector2(0, slopeLen * 0.5f));
            // eave fascia and verge edges
            var outN = Dir(0, sgn, 0);
            OQuad(under, a, b, b + n * th, a + n * th, outN, default, default, default, default);
            OQuad(under, a, d, d + n * th, a + n * th, Dir(-1, 0, 0), default, default, default, default);
            OQuad(under, b, c, c + n * th, b + n * th, Dir(1, 0, 0), default, default, default, default);
        }
        // gable walls on the wall line
        var gable = new MeshBuilder();
        float gin = ov + 0.02f, gy0 = y0 + WallH - 0.05f, gHalf = half - ov;
        float gTop = eave + rise * (1f - gin / half) + 0.02f;
        foreach (float u in new[] { gin, len - gin })
        {
            var n = Dir(u < len * 0.5f ? -1 : 1, 0, 0);
            float eaveAtWall = eave + rise * (ov / half);
            OTri(gable, P(u, -gHalf, eaveAtWall), P(u, gHalf, eaveAtWall), P(u, 0, ridge - 0.02f), n, 0.4f);
            OQuad(gable, P(u, -gHalf, gy0), P(u, gHalf, gy0), P(u, gHalf, eaveAtWall), P(u, -gHalf, eaveAtWall), n, default, default, default, default);
        }
        var roofMesh = new ArrayMesh();
        // The kit's tiles are one loud red. Old roofs are not: each house gets its own weathering of the clay.
        Color tileTint = RoofTints[(int)(Hash.F(bs ^ 21) * RoofTints.Length) % RoofTints.Length];
        if (_theme.Building.Snow > 0.01f)
        {
            // snow lies on the slopes; a strip of tiles shows at the eaves where it has slid off
            var snowMat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.8f, 0.83f, 0.88f), AlbedoTexture = MaterialLibrary.Pbr("snow").Albedo, Roughness = 0.82f,
                NormalEnabled = true, NormalTexture = MaterialLibrary.Pbr("snow").Normal, NormalScale = 0.7f, Uv1Scale = new Vector3(0.5f, 0.5f, 0.5f),
                BacklightEnabled = true, Backlight = new Color(0.1f, 0.16f, 0.28f),
            };
            var snowB = new MeshBuilder();
            float keep = 0.16f + 0.1f * Hash.F(bs ^ 41);   // fraction of the slope left bare at the eave
            for (int sgn = -1; sgn <= 1; sgn += 2)
            {
                // A settled sheet, not a slab: it swells and thins, its lower edge is ragged, and in places a
                // length of it has slid off and left the tiles showing higher up.
                var n = Dir(0, sgn * rise, half).Normalized();
                uint ss = bs ^ (sgn < 0 ? 0x51u : 0x52u);
                int nu = Mathf.Clamp((int)(len / 0.3f), 8, 80);
                const int nv = 9;
                float Wave(float u, float f, uint salt)
                {
                    float x = u * f; int i = Mathf.FloorToInt(x); float t = x - i; t = t * t * (3f - 2f * t);
                    return Mathf.Lerp(Hash.F(Hash.U(i, 7, ss ^ salt)), Hash.F(Hash.U(i + 1, 7, ss ^ salt)), t);
                }
                float slideAt = len * (0.15f + 0.7f * Hash.F(ss ^ 3)), slideW = 0.7f + 0.9f * Hash.F(ss ^ 4), slideUp = 0.2f + 0.3f * Hash.F(ss ^ 5);
                float Edge(float u)
                {
                    float e = keep * 0.5f + 0.13f * Wave(u, 0.8f, 11) + 0.05f * Wave(u, 2.7f, 12);
                    float k = 1f - Mathf.SmoothStep(slideW * 0.7f, slideW, Mathf.Abs(u - slideAt));
                    return Mathf.Min(0.8f, e + slideUp * k);
                }
                Vector3 At(int iu, int iv)
                {
                    float u = Mathf.Lerp(0.05f, len - 0.05f, iu / (float)nu), e = Edge(u);
                    float t = iv / (float)nv, up = Mathf.Lerp(e, 1f, t);           // 0 at the eave, 1 at the ridge
                    float thick = 0.05f + 0.1f * Mathf.Sqrt(Mathf.Min(1f, t * 3f)) * (0.55f + 0.9f * Wave(u + up * 3.1f, 1.1f, 21)) * (0.7f + 0.6f * Wave(up * slopeLen + u * 0.6f, 1.4f, 22));
                    if (iv == 0) thick = -0.01f;                                   // the edge meets the tiles
                    if (iv == nv) thick = 0.12f;                                   // both slopes meet on the ridge
                    return P(u, sgn * half * (1f - up), eave + rise * up) + n * (th + thick);
                }
                var ids = new int[(nu + 1) * (nv + 1)];
                for (int iu = 0; iu <= nu; iu++)
                    for (int iv = 0; iv <= nv; iv++)
                    {
                        var du = At(Math.Min(iu + 1, nu), iv) - At(Math.Max(iu - 1, 0), iv);
                        var dv = At(iu, Math.Min(iv + 1, nv)) - At(iu, Math.Max(iv - 1, 0));
                        var vn = du.Cross(dv).Normalized();
                        if (vn.Dot(n) < 0) vn = -vn;
                        var p = At(iu, iv);
                        ids[iu * (nv + 1) + iv] = snowB.AddRaw(p, vn, Colors.White, default, new Vector2(iu / (float)nu * len, iv / (float)nv * slopeLen));
                    }
                // Godot's front faces wind clockwise seen from outside
                bool flip = (At(1, 1) - At(0, 1)).Cross(At(0, 2) - At(0, 1)).Dot(n) > 0;
                for (int iu = 0; iu < nu; iu++)
                    for (int iv = 0; iv < nv; iv++)
                    {
                        int i0 = ids[iu * (nv + 1) + iv], i1 = ids[(iu + 1) * (nv + 1) + iv], i2 = ids[(iu + 1) * (nv + 1) + iv + 1], i3 = ids[iu * (nv + 1) + iv + 1];
                        if (flip) { snowB.Tri(i0, i2, i1); snowB.Tri(i0, i3, i2); }
                        else { snowB.Tri(i0, i1, i2); snowB.Tri(i0, i2, i3); }
                    }
            }
            snowB.Commit(roofMesh, snowMat);
            tileTint = new Color(0.5f, 0.45f, 0.46f);
        }
        tiles.Commit(roofMesh, KitMaterial("RoundTiles", 1f, tileTint));
        under.Commit(roofMesh, MaterialLibrary.Prop("wood_dark"));
        gable.Commit(roofMesh, KitMaterial("Plaster", 1f, new Color(0.95f, 0.92f, 0.86f)));
        // timber: ridge beam, bargeboards, king posts
        var timber = new MeshBuilder();
        timber.Beam(P(-0.15f, 0, ridge + th + 0.02f), P(len + 0.15f, 0, ridge + th + 0.02f), 0.13f, 0.13f, 6);
        foreach (float u in new[] { 0.02f, len - 0.02f })
            for (int sgn = -1; sgn <= 1; sgn += 2)
                timber.Beam(P(u, sgn * (half + 0.05f), eave + 0.05f), P(u, 0, ridge + 0.08f), 0.1f, 0.1f, 4);
        foreach (float u in new[] { gin - 0.03f, len - gin + 0.03f })
        {
            timber.Beam(P(u, 0, gy0), P(u, 0, ridge - 0.1f), 0.09f, 0.09f, 4);
            timber.Beam(P(u, -gHalf, gy0 + 0.06f), P(u, gHalf, gy0 + 0.06f), 0.1f, 0.1f, 4);
            float eaveAtWall2 = eave + rise * (ov / half);
            for (float v = 2f; v < gHalf - 0.3f; v += 2f)
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    float top = eaveAtWall2 + (ridge - eaveAtWall2) * (1f - v / gHalf) - 0.08f;
                    timber.Beam(P(u, sgn * v, gy0), P(u, sgn * v, top), 0.075f, 0.075f, 4);
                    timber.Beam(P(u, sgn * v, gy0 + 0.1f), P(u, sgn * (v - 2f), Mathf.Min(gy0 + 1.6f, eaveAtWall2 + (ridge - eaveAtWall2) * (1f - (v - 2f) / gHalf) - 0.1f)), 0.06f, 0.06f, 4);
                }
        }
        timber.Commit(roofMesh, MaterialLibrary.Prop("wood_dark"));
        var roofMi = AddMesh("RoofMesh", roofMesh, parent: roofRoot);
        // chimney
        if (len > 7f)
        {
            float cu = len * (Hash.F(bs ^ 31) < 0.5f ? 0.25f : 0.72f), cv = half * 0.45f * (Hash.F(bs ^ 32) < 0.5f ? -1 : 1);
            var ch = KitScene("village/Prop_Chimney")?.Instantiate<Node3D>();
            if (ch != null)
            {
                float ySurf = ridge - rise * Mathf.Abs(cv) / half;
                ch.Position = P(cu, cv, ySurf - 1.3f); ch.Scale = Vector3.One * 1.25f;
                roofRoot.AddChild(ch);
                if (glow > 0 || _map.Ambience.Weather is "snow" or "clear")
                {
                    var smoke = Fx.Mist(new Vector3(0.35f, 1.4f, 0.35f), new Color(0.6f, 0.6f, 0.62f), _q, 6, Hash.F(bs ^ 33) * 10f);
                    smoke.Position = ch.Position + Vector3.Up * 5.2f;
                    roofRoot.AddChild(smoke);
                    bv.Smoke = smoke;
                }
            }
        }
        LevelView.CollectGeometry(roofRoot, bv.Roof);
    }
}
