using System;
using System.Linq;
using System.Collections.Generic;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

/// <summary>
/// Turns a semantic <see cref="LocationMap"/> into a 3D scene using a <see cref="ThemeKit"/>.
/// Deterministic: cosmetic variation comes only from <c>map.CosmeticSeed</c>, cell coordinates and tile variants.
/// The map is never modified. One grid cell (5 ft) is 2.0 m; X is east, Z is south.
/// </summary>
public sealed partial class LevelBuilder
{
    public const float S = LevelView.Cell;

    private readonly LocationMap _map;
    private readonly ThemeKit _theme;
    private readonly QualityPreset _q;
    private readonly LevelView _view;
    private readonly uint _seed;
    private readonly int W, H;
    private ImageTexture? _waterMap;
    private readonly bool[] _building;      // wall or roofed cell that belongs to a building (outdoor family)
    private readonly bool[] _overWater, _overChasm;

    /// <summary>Builds the level. The returned node is a <see cref="LevelView"/>; add it to the tree.</summary>
    public static LevelView Build(LocationMap map, ThemeKit? theme = null, QualityPreset? quality = null)
    {
        theme ??= ThemeKit.For(map.Theme, map.Kind);
        quality ??= QualityPreset.High;
        var b = new LevelBuilder(map, theme, quality);
        b.Run();
        b._view.Builder = b;
        if (OS.GetEnvironment("DM_VIEW_DUMP") is { Length: > 0 } dumpDir)
        {
            // Development aid: keep the map as built, so the lab can rebuild this exact level (DM_LAB_MAP).
            try { System.IO.Directory.CreateDirectory(dumpDir); System.IO.File.WriteAllText(System.IO.Path.Combine(dumpDir, map.Id.Replace(':', '_') + ".json"), Dm.Core.Common.Json.Serialize(map)); }
            catch (Exception e) { GD.PushWarning("LevelBuilder: map dump failed: " + e.Message); }
        }
        if (OS.GetEnvironment("DM_VIEW_DEBUG") == "1")
        {
            foreach (var e in map.Exits) if (e.Cells.Count > 0) GD.Print($"LevelBuilder: exit {e.Id} at {e.Cells[0].X},{e.Cells[0].Y} suggested yaw {b._view.SuggestCameraYaw(e.Cells[0])}");
            GD.Print($"LevelBuilder: ambience light={map.Ambience.BaseLight} time={map.Ambience.TimeOfDay} mood={map.Ambience.Mood}; {b._view.Lights.Count} lights");
            foreach (var l in b._view.Lights) { var o = map.FindObject(l.ObjectId ?? ""); GD.Print($"LevelBuilder: light {l.ObjectId} {o?.Kind} at {o?.Pos.X},{o?.Pos.Y} energy {l.Energy:0.00} range {l.Light.OmniRange:0.0}"); }
            foreach (var sp in map.Spawns) if (sp.Tag == "party") { GD.Print($"LevelBuilder: party spawn {sp.Pos.X},{sp.Pos.Y} suggested yaw {b._view.SuggestCameraYaw(sp.Pos)}"); break; }
        }
        return b._view;
    }

    private LevelBuilder(LocationMap map, ThemeKit theme, QualityPreset q)
    {
        _map = map; _theme = theme; _q = q;
        W = map.Width; H = map.Height;
        _seed = Hash.Seed(map.CosmeticSeed) ^ Hash.Str(map.Id);
        _view = new LevelView { Name = "Level_" + map.Id, Map = map, Theme = theme, Quality = q, Family = theme.Family };
        _building = new bool[W * H];
        _overWater = new bool[W * H];
        _overChasm = new bool[W * H];
    }

    // ------------------------------------------------------------------ helpers

    private bool In(int x, int y) => x >= 0 && y >= 0 && x < W && y < H;
    private Tile T(int x, int y) => In(x, y) ? _map.Tiles[y * W + x] : default;
    private TileKind K(int x, int y) => In(x, y) ? _map.Tiles[y * W + x].Kind : TileKind.Void;
    private bool IsWall(int x, int y) => K(x, y) == TileKind.Wall;
    private bool IsSolid(int x, int y) => K(x, y) is TileKind.Wall or TileKind.Void;
    private bool IsOpen(int x, int y) => K(x, y) is TileKind.Floor or TileKind.ShallowWater or TileKind.DeepWater or TileKind.Chasm;
    private bool IsWater(int x, int y) => K(x, y) is TileKind.ShallowWater or TileKind.DeepWater;
    private float R(int x, int y, uint salt) => Hash.F(x, y, _seed ^ salt);
    private float R(uint a, uint salt) => Hash.F(a * 2654435761u ^ _seed ^ (salt * 0x9E3779B9u));

    private void Run()
    {
        ClassifyCells();
        SetPlants();
        LightEnergyScale = DmGame.Render.EnvironmentDirector.Daylit(_map.Ambience) ? 0.5f : 1f;   // flames pale beside daylight
        _view.HasWater = Array.Exists(_map.Tiles, t => t.Kind is TileKind.ShallowWater or TileKind.DeepWater);
        _view.WaterLevel = _theme.Family == "built" ? -0.24f : _theme.Water.Frozen ? -0.1f : -0.16f;
        _view.CausticStrength = (_theme.Water.Frozen ? 0f : 1f) * _theme.Water.Caustics * (_map.Ambience.Outdoors && _map.Ambience.TimeOfDay == "night" ? 0.35f : 1f);
        _bathZone = _map.Zones.Select(z => z.Kind == "bath").ToArray();
        _waterMap = BuildWaterMap();

        switch (_theme.Family)
        {
            case "cave":
                BuildHeightfield(cave: true);
                break;
            case "outdoor":
                BuildHeightfield(cave: false);
                BuildMasonry(onlyNonBuilding: true);
                BuildBuildings();
                break;
            default:
                BuildBuiltFloors();
                BuildMasonry(onlyNonBuilding: false);
                break;
        }
        BuildWater();
        BuildBridges();
        BuildFalls();
        string skip = OS.GetEnvironment("DM_LAB_SKIP"); // lab profiling aid: comma list of objects,scatter
        if (!skip.Contains("objects")) { PlaceObjects(); if (!skip.Contains("dressing")) { DressInterior(); OutcropBoulders(); WinterDressing(); BuildWaysOut(); } }
        if (!skip.Contains("scatter")) BuildScatter();
        BuildFogVolumes();
        foreach (var m in _view.CutMaterials) m.SetShaderParameter("cut_amount", 1f);
        foreach (var m in _view.WaterAwareMaterials)
        {
            m.SetShaderParameter("water_map", _waterMap);
            m.SetShaderParameter("map_rect", new Vector4(0, 0, W * S, H * S));
            m.SetShaderParameter("water_level", _view.WaterLevel);
            m.SetShaderParameter("caustics", _view.HasWater && _q.Caustics ? _view.CausticStrength : 0f);
            m.SetShaderParameter("caustic_color", MaterialLibrary.ParseColor(_theme.Water.CausticColor, new Color(0.6f, 0.85f, 1f)));
        }
        _view.CutRadius = _theme.Family == "outdoor" && _theme.Terrain.WallAs == "ruin" ? 7f : 0f;
        _view.Cutaway = _theme.Family != "outdoor" || _view.CutRadius > 0;
    }

    private void ClassifyCells()
    {
        // Bridges span water or a chasm: find what is underneath by looking along the bridge run.
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (T(x, y).Surface != Surface.Bridge) continue;
                bool water = false, chasm = false;
                for (int r = 1; r <= 3 && !water && !chasm; r++)
                    for (int dy = -r; dy <= r; dy++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (IsWater(x + dx, y + dy)) water = true;
                            else if (K(x + dx, y + dy) == TileKind.Chasm) chasm = true;
                        }
                _overWater[y * W + x] = water;
                _overChasm[y * W + x] = !water && chasm;
            }
        if (_theme.Family != "outdoor") return;
        // Buildings: roofed floor cells and the wall cells around them.
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var t = T(x, y);
                if (t.Kind == TileKind.Floor && (t.Flags & TileFlags.Roofed) != 0) _building[y * W + x] = true;
                else if (t.Kind == TileKind.Wall)
                {
                    for (int dy = -1; dy <= 1 && !_building[y * W + x]; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            var n = T(x + dx, y + dy);
                            if (In(x + dx, y + dy) && n.Kind == TileKind.Floor && (n.Flags & TileFlags.Roofed) != 0) { _building[y * W + x] = true; break; }
                        }
                }
            }
    }

    /// <summary>Is this cell rendered as water (water tile, or a bridge over water)?</summary>
    private bool WaterLike(int x, int y) => IsWater(x, y) || (In(x, y) && _overWater[y * W + x]);
    private bool ChasmLike(int x, int y) => K(x, y) == TileKind.Chasm || (In(x, y) && _overChasm[y * W + x]);

    private float BedDepth(int x, int y)
    {
        var k = K(x, y);
        if (k == TileKind.DeepWater) return -1.55f;
        if (k == TileKind.ShallowWater) return -0.6f;
        return -1.1f; // under a bridge
    }

    /// <summary>R = water presence (blurred, 4 px per cell), G = deep water.</summary>
    private ImageTexture BuildWaterMap()
    {
        const int P = 4;
        int w = W * P, h = H * P;
        var a = new float[w * h];
        var deep = new float[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int cx = x / P, cy = y / P;
                if (WaterLike(cx, cy)) a[y * w + x] = 1f;
                if (K(cx, cy) == TileKind.DeepWater) deep[y * w + x] = 1f;
            }
        BoxBlur(a, w, h, 3); BoxBlur(a, w, h, 2);
        BoxBlur(deep, w, h, 3);
        var data = new byte[w * h * 3];
        for (int i = 0; i < w * h; i++)
        {
            data[i * 3] = (byte)(Mathf.Clamp(a[i], 0, 1) * 255);
            data[i * 3 + 1] = (byte)(Mathf.Clamp(deep[i], 0, 1) * 255);
        }
        return ImageTexture.CreateFromImage(Image.CreateFromData(w, h, false, Image.Format.Rgb8, data));
    }

    internal static void BoxBlur(float[] a, int w, int h, int r)
    {
        if (r <= 0) return;
        var tmp = new float[a.Length];
        float inv = 1f / (2 * r + 1);
        for (int y = 0; y < h; y++)
        {
            float sum = 0;
            for (int k = -r; k <= r; k++) sum += a[y * w + Math.Clamp(k, 0, w - 1)];
            for (int x = 0; x < w; x++)
            {
                tmp[y * w + x] = sum * inv;
                sum += a[y * w + Math.Min(x + r + 1, w - 1)] - a[y * w + Math.Max(x - r, 0)];
            }
        }
        for (int x = 0; x < w; x++)
        {
            float sum = 0;
            for (int k = -r; k <= r; k++) sum += tmp[Math.Clamp(k, 0, h - 1) * w + x];
            for (int y = 0; y < h; y++)
            {
                a[y * w + x] = sum * inv;
                sum += tmp[Math.Min(y + r + 1, h - 1) * w + x] - tmp[Math.Max(y - r, 0) * w + x];
            }
        }
    }

    private MeshInstance3D AddMesh(string name, ArrayMesh mesh, bool castShadow = true, Node3D? parent = null)
    {
        var mi = new MeshInstance3D
        {
            Name = name, Mesh = mesh,
            CastShadow = castShadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            GIMode = GeometryInstance3D.GIModeEnum.Static,
        };
        (parent ?? _view).AddChild(mi);
        return mi;
    }

    /// <summary>How thick the drops fall on puddles and open water (0 none; the share of cells hit in each beat).</summary>
    private float RainOn => !_map.Ambience.Outdoors ? 0f : _map.Ambience.Weather switch { "rain" => 0.55f, "storm" => 0.9f, _ => 0f };

    private ShaderMaterial SurfaceMaterial(SurfaceArt art, bool cut)
    {
        var m = MaterialLibrary.Surface(art);
        if (_map.Ambience.Outdoors && _map.Ambience.Weather is "rain" or "storm") m.SetShaderParameter("wet", Mathf.Max(art.Wet, 0.65f));
        m.SetShaderParameter("rain", RainOn);
        _view.WaterAwareMaterials.Add(m);
        if (cut) _view.CutMaterials.Add(m);
        return m;
    }

    private void AddGroundCollision(ArrayMesh mesh)
    {
        if (mesh.GetSurfaceCount() == 0) return;
        var body = new StaticBody3D { Name = "GroundBody", CollisionLayer = 1, CollisionMask = 0 };
        body.AddChild(new CollisionShape3D { Shape = mesh.CreateTrimeshShape() });
        _view.AddChild(body);
    }

    // ------------------------------------------------------------------ built family: floors

    private float BuiltCellY(int x, int y)
    {
        var t = T(x, y);
        float e = t.Elevation * 0.75f;
        if (WaterLike(x, y)) return e + BedDepth(x, y);
        if (ChasmLike(x, y)) return -14f;
        return e;
    }

    private void BuildBuiltFloors()
    {
        if (ThinWall > 0) ClassifyThinWalls();
        _view.CellY = new float[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++) _view.CellY[y * W + x] = BuiltCellY(x, y);

        // Soft surfaces (moss, dirt, mud…) inside masonry are drawn as noise-edged overlays on top of the
        // dominant paved floor, so their borders are organic instead of following the grid.
        string? hardBase = null;
        {
            var counts = new Dictionary<Surface, int>();
            for (int i = 0; i < W * H; i++)
            {
                var tt = _map.Tiles[i];
                if (tt.Kind == TileKind.Floor && !SoftSurfaces.Contains(tt.Surface) && tt.Surface != Surface.Bridge)
                    counts[tt.Surface] = counts.GetValueOrDefault(tt.Surface) + 1;
            }
            if (counts.Count > 0) hardBase = SurfaceName(counts.OrderByDescending(kv => kv.Value).ThenBy(kv => (int)kv.Key).First().Key);
        }
        var parts = new Dictionary<string, MeshBuilder>();
        MeshBuilder B(string surface)
        {
            if (!parts.TryGetValue(surface, out var b)) parts[surface] = b = new MeshBuilder();
            return b;
        }
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var t = T(x, y);
                if (!t.Walkable) continue;
                if (ChasmLike(x, y)) continue;
                float cy = _view.CellY[y * W + x];
                bool bridge = t.Surface == Surface.Bridge;
                string sname = bridge || WaterLike(x, y) ? ChannelSurface(x, y) : InBath(x, y) ? "bath:floor" : SurfaceName(t.Surface);
                if (hardBase != null && !bridge && !WaterLike(x, y) && SoftSurfaces.Contains(t.Surface)) sname = HardNear(x, y) ?? hardBase;
                var b = B(sname);
                float Ao(int gx, int gy)
                {
                    // grid vertex (gx, gy) touches cells (gx-1..gx, gy-1..gy)
                    int walls = 0;
                    for (int dy = -1; dy <= 0; dy++) for (int dx = -1; dx <= 0; dx++) if (IsSolid(gx + dx, gy + dy)) walls++;
                    return walls == 0 ? 1f : walls == 1 ? 0.78f : 0.6f;
                }
                Vector3 P(int gx, int gy) => new(gx * S, cy, gy * S);
                int i0 = b.AddRaw(P(x, y), Vector3.Up, Shade(Ao(x, y)), default);
                int i1 = b.AddRaw(P(x + 1, y), Vector3.Up, Shade(Ao(x + 1, y)), default);
                int i2 = b.AddRaw(P(x + 1, y + 1), Vector3.Up, Shade(Ao(x + 1, y + 1)), default);
                int i3 = b.AddRaw(P(x, y + 1), Vector3.Up, Shade(Ao(x, y + 1)), default);
                b.Tri(i0, i1, i2); b.Tri(i0, i2, i3);
            }
        var overlays = new Dictionary<Surface, MeshBuilder>();
        if (hardBase != null)
        {
            bool Dry(int cx, int cy) => In(cx, cy) && T(cx, cy).Kind == TileKind.Floor && T(cx, cy).Surface != Surface.Bridge;
            foreach (var soft in SoftSurfaces)
            {
                float Wt(int gx, int gy)
                {
                    int open = 0, hit = 0;
                    for (int dy = -1; dy <= 0; dy++)
                        for (int dx = -1; dx <= 0; dx++)
                            if (Dry(gx + dx, gy + dy)) { open++; if (T(gx + dx, gy + dy).Surface == soft) hit++; }
                    return open == 0 ? 0f : (float)hit / open;
                }
                MeshBuilder? ob = null;
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        if (!Dry(x, y)) continue;
                        float w0 = Wt(x, y), w1 = Wt(x + 1, y), w2 = Wt(x + 1, y + 1), w3 = Wt(x, y + 1);
                        if (w0 + w1 + w2 + w3 <= 0f) continue;
                        ob ??= overlays[soft] = new MeshBuilder();
                        bool own = T(x, y).Surface == soft;
                        float wc = own ? 1f : (w0 + w1 + w2 + w3) * 0.25f * 0.7f;
                        float cy = _view.CellY[y * W + x] + 0.012f;
                        Color C(float w) => new(1f, 1f, 1f, w);
                        int i0 = ob.AddRaw(new Vector3(x * S, cy, y * S), Vector3.Up, C(w0), default);
                        int i1 = ob.AddRaw(new Vector3((x + 1) * S, cy, y * S), Vector3.Up, C(w1), default);
                        int i2 = ob.AddRaw(new Vector3((x + 1) * S, cy, (y + 1) * S), Vector3.Up, C(w2), default);
                        int i3 = ob.AddRaw(new Vector3(x * S, cy, (y + 1) * S), Vector3.Up, C(w3), default);
                        int ic = ob.AddRaw(new Vector3((x + 0.5f) * S, cy, (y + 0.5f) * S), Vector3.Up, C(wc), default);
                        ob.Tri(i0, i1, ic); ob.Tri(i1, i2, ic); ob.Tri(i2, i3, ic); ob.Tri(i3, i0, ic);
                    }
            }
        }
        // Risers: vertical faces where a neighbour is lower (steps, channel sides, chasm edges).
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var t = T(x, y);
                if (!t.Walkable || ChasmLike(x, y)) continue;
                float cy = _view.CellY[y * W + x];
                string sname = WaterLike(x, y) ? ChannelSurface(x, y) : SurfaceName(t.Surface == Surface.Bridge ? Surface.Stone : t.Surface);
                for (int d = 0; d < 4; d++)
                {
                    var o = GridPos.Orthogonal[d];
                    int nx = x + o.X, ny = y + o.Y;
                    if (!IsOpen(nx, ny)) continue;
                    float nyy = _view.CellY[ny * W + nx];
                    if (nyy >= cy - 0.01f) continue;
                    AddRiser(B(sname), x, y, d, cy, nyy, nyy < -8f);
                }
            }
        if (ThinWall > 0) AddFloorUnderThinWalls(B);
        var mesh = new ArrayMesh();
        foreach (var (sname, b) in parts)
            b.Commit(mesh, SurfaceMaterial(_theme.SurfaceFor(sname), cut: false));
        if (mesh.GetSurfaceCount() > 0)
        {
            AddMesh("Floors", mesh, castShadow: true);
            AddGroundCollision(mesh);
        }
        if (overlays.Count > 0)
        {
            var om = new ArrayMesh();
            foreach (var (soft, ob) in overlays)
            {
                var mat = SurfaceMaterial(_theme.SurfaceFor(SurfaceName(soft)), cut: false);
                mat.Shader = MaterialLibrary.Shader("surface_overlay");
                ob.Commit(om, mat);
            }
            AddMesh("FloorOverlays", om, castShadow: false);
        }
    }

    private static Color Shade(float v) => new(v, v, v, 1f);

    /// <summary>The paved surface closest to a soft-surface cell (what lies "under" the moss or dirt).</summary>
    private string? HardNear(int x, int y)
    {
        for (int r = 1; r <= 5; r++)
        {
            var counts = new Dictionary<Surface, int>();
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r || !In(x + dx, y + dy)) continue;
                    var t = T(x + dx, y + dy);
                    if (t.Kind == TileKind.Floor && !SoftSurfaces.Contains(t.Surface) && t.Surface != Surface.Bridge)
                        counts[t.Surface] = counts.GetValueOrDefault(t.Surface) + 1;
                }
            if (counts.Count > 0) return SurfaceName(counts.OrderByDescending(kv => kv.Value).ThenBy(kv => (int)kv.Key).First().Key);
        }
        return null;
    }

    private static readonly HashSet<Surface> SoftSurfaces = new()
    {
        Surface.Moss, Surface.Dirt, Surface.Mud, Surface.Sand, Surface.Gravel, Surface.Leaves, Surface.Ash, Surface.Grass, Surface.TallGrass, Surface.Snow,
    };

    private bool[] _bathZone = Array.Empty<bool>();
    private bool InBath(int x, int y) => In(x, y) && T(x, y).Zone is >= 0 and var z && z < _bathZone.Length && _bathZone[z];

    private string SurfaceName(Surface s) => s == Surface.None ? "default" : s.ToString();

    /// <summary>Surface used for the bed and sides of a water channel: the most common neighbouring dry floor.</summary>
    private string ChannelSurface(int x, int y)
    {
        if (InBath(x, y)) return "bath:bed";
        for (int r = 1; r <= 4; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    var t = T(x + dx, y + dy);
                    if (t.Kind == TileKind.Floor && t.Surface != Surface.Bridge && t.Surface != Surface.None) return "channel:" + t.Surface;
                }
        return "channel:default";
    }

    private void AddRiser(MeshBuilder b, int x, int y, int dir, float top, float bottom, bool fadeToBlack)
    {
        // dir: 0 N, 1 E, 2 S, 3 W. The face sits on the shared edge and looks towards the lower neighbour.
        Vector3 a, c, n;
        switch (dir)
        {
            case 0: a = new Vector3((x + 1) * S, 0, y * S); c = new Vector3(x * S, 0, y * S); n = new Vector3(0, 0, -1); break;
            case 1: a = new Vector3((x + 1) * S, 0, (y + 1) * S); c = new Vector3((x + 1) * S, 0, y * S); n = new Vector3(1, 0, 0); break;
            case 2: a = new Vector3(x * S, 0, (y + 1) * S); c = new Vector3((x + 1) * S, 0, (y + 1) * S); n = new Vector3(0, 0, 1); break;
            default: a = new Vector3(x * S, 0, y * S); c = new Vector3(x * S, 0, (y + 1) * S); n = new Vector3(-1, 0, 0); break;
        }
        float bot = fadeToBlack ? top - 9f : bottom;
        var cTop = Shade(0.85f); var cBot = fadeToBlack ? Shade(0f) : Shade(0.5f);
        int i0 = b.AddRaw(a + Vector3.Up * top, n, cTop, default);
        int i1 = b.AddRaw(c + Vector3.Up * top, n, cTop, default);
        int i2 = b.AddRaw(c + Vector3.Up * bot, n, cBot, default);
        int i3 = b.AddRaw(a + Vector3.Up * bot, n, cBot, default);
        var geo = (b.V[i1] - b.V[i0]).Cross(b.V[i2] - b.V[i0]);
        if (geo.Dot(n) > 0) { b.Tri(i0, i2, i1); b.Tri(i0, i3, i2); } else { b.Tri(i0, i1, i2); b.Tri(i0, i2, i3); }
    }

    // ------------------------------------------------------------------ masonry walls (dungeon, crypt, interiors, ruins)

    /// <summary>"Is there open floor N/E/S/W of this wall cell" with falloff, used by the cutaway.</summary>
    private Vector4 WallSides(int x, int y)
    {
        var v = new float[4];
        for (int d = 0; d < 4; d++)
        {
            var o = GridPos.Orthogonal[d];
            for (int k = 1; k <= 3; k++)
            {
                int nx = x + o.X * k, ny = y + o.Y * k;
                if (!In(nx, ny)) break;
                if (IsOpen(nx, ny)) { v[d] = k == 1 ? 1f : k == 2 ? 0.8f : 0.45f; break; }
                if (K(nx, ny) == TileKind.Void) break;
            }
        }
        return new Vector4(v[0], v[1], v[2], v[3]);
    }

    private Vector4 VertexSides(int gx, int gy, Func<int, int, bool> isWallHere)
    {
        var s = Vector4.Zero;
        for (int dy = -1; dy <= 0; dy++)
            for (int dx = -1; dx <= 0; dx++)
            {
                if (!isWallHere(gx + dx, gy + dy)) continue;
                var c = WallSides(gx + dx, gy + dy);
                s = new Vector4(Mathf.Max(s.X, c.X), Mathf.Max(s.Y, c.Y), Mathf.Max(s.Z, c.Z), Mathf.Max(s.W, c.W));
            }
        return s;
    }

    private static Color ToColor(Vector4 v) => new(v.X, v.Y, v.Z, v.W);

    /// <summary>
    /// Extrudes wall cells into chamfered masonry with a base course. In outdoor themes this handles ruins
    /// (ragged tops); buildings are done by <see cref="BuildBuildings"/>.
    /// </summary>
    private void BuildMasonry(bool onlyNonBuilding)
    {
        var art = _theme.Wall;
        bool outdoor = _theme.Family == "outdoor";
        if (ThinWall > 0) { BuildThinWalls(); return; }
        bool Mine(int x, int y) => IsMasonryWall(x, y);
        var side = new MeshBuilder { UseCustom = true };
        var top = new MeshBuilder { UseCustom = true };
        bool any = false;
        float baseY(float wx, float wz) => outdoor ? _view.GroundHeight(wx, wz) - 0.25f : 0f;

        Vector3 GV(int gx, int gy)
        {
            float j = art.Jitter;
            bool edge = false;
            for (int dy = -1; dy <= 0; dy++) for (int dx = -1; dx <= 0; dx++) if (!Mine(gx + dx, gy + dy)) edge = true;
            if (!edge) j = 0;
            return new Vector3(gx * S + (R(gx, gy, 11) - 0.5f) * 2 * j, 0, gy * S + (R(gx, gy, 12) - 0.5f) * 2 * j);
        }
        float GH(int gx, int gy)
        {
            float h = art.Height + (R(gx, gy, 13) - 0.5f) * art.Jitter * 3f;
            if (art.Ruin > 0)
            {
                float n = Hash.Fbm2(gx * 0.37f + 3.1f, gy * 0.37f + 7.7f, _seed, 3);
                float broken = Mathf.SmoothStep(0.25f, 0.8f, n + (R(gx, gy, 14) - 0.5f) * 0.5f);
                h = Mathf.Lerp(art.Height, art.Height * (0.22f + 0.5f * R(gx / 2, gy / 2, 15)), art.Ruin * (1f - broken * 0.9f));
                h = Mathf.Max(0.7f, Mathf.Round(h / 0.65f) * 0.65f) + (R(gx, gy, 16) - 0.5f) * 0.12f;
            }
            return h;
        }
        Vector3 Inset(int gx, int gy)
        {
            var v = Vector2.Zero; int n = 0;
            for (int dy = -1; dy <= 0; dy++)
                for (int dx = -1; dx <= 0; dx++)
                    if (Mine(gx + dx, gy + dy)) { v += new Vector2(dx + 0.5f, dy + 0.5f); n++; }
            if (n == 0 || n == 4 || v.LengthSquared() < 0.01f) return Vector3.Zero;
            float k = n == 2 ? 1f : 1.4142f;
            v = v.Normalized() * art.Bevel * k;
            return new Vector3(v.X, 0, v.Y);
        }

        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!Mine(x, y)) continue;
                any = true;
                // corners: 0 = NW, 1 = NE, 2 = SE, 3 = SW
                var g = new (int X, int Y)[] { (x, y), (x + 1, y), (x + 1, y + 1), (x, y + 1) };
                var p = new Vector3[4]; var hgt = new float[4]; var ins = new Vector3[4]; var cs = new Color[4]; var by = new float[4];
                // Cutaway is decided per wall cell (crisp steps instead of ramps); faces between wall cells that
                // cut differently are generated below so a lowered cell never opens a hole in its neighbour.
                var mySides = outdoor ? Vector4.Zero : WallSides(x, y);
                var cellSides = ToColor(mySides);
                for (int i = 0; i < 4; i++)
                {
                    p[i] = GV(g[i].X, g[i].Y); hgt[i] = GH(g[i].X, g[i].Y); ins[i] = Inset(g[i].X, g[i].Y);
                    cs[i] = cellSides;
                    by[i] = baseY(p[i].X, p[i].Z);
                }
                // top cap (dark: reads as the cut section from above)
                var capShade = Shade(outdoor ? 0.55f : _theme.Id.StartsWith("interior") ? 0.2f : 0.07f);
                int t0 = top.AddRaw(p[0] + ins[0] + Vector3.Up * (by[0] + hgt[0]), Vector3.Up, capShade, cs[0]);
                int t1 = top.AddRaw(p[1] + ins[1] + Vector3.Up * (by[1] + hgt[1]), Vector3.Up, capShade, cs[1]);
                int t2 = top.AddRaw(p[2] + ins[2] + Vector3.Up * (by[2] + hgt[2]), Vector3.Up, capShade, cs[2]);
                int t3 = top.AddRaw(p[3] + ins[3] + Vector3.Up * (by[3] + hgt[3]), Vector3.Up, capShade, cs[3]);
                top.Tri(t0, t1, t2); top.Tri(t0, t2, t3);

                for (int d = 0; d < 4; d++)
                {
                    var o = GridPos.Orthogonal[d];
                    int nx = x + o.X, ny = y + o.Y;
                    bool inner = Mine(nx, ny);
                    if (inner && (outdoor || WallSides(nx, ny) == mySides)) continue;
                    // edge corners for this side, ordered so that the face looks outward
                    int ia = d switch { 0 => 1, 1 => 2, 2 => 3, _ => 0 };
                    int ib = d switch { 0 => 0, 1 => 1, 2 => 2, _ => 3 };
                    var n = new Vector3(o.X, 0, o.Y);
                    float low = 0f;
                    if (!outdoor && IsOpen(nx, ny)) low = Mathf.Min(0f, _view.CellY[ny * W + nx]);
                    if (low < -8f) low = -9f;
                    bool faceVoid = !IsOpen(nx, ny);
                    float shadeK = inner ? 0.75f : faceVoid ? 0.35f : 1f;
                    float[] rows = { low, 0.9f, -1f, -2f }; // -1: top minus bevel, -2: inset top
                    var ra = new int[4]; var rb = new int[4];
                    for (int r = 0; r < 4; r++)
                    {
                        float ya, yb; Vector3 pa = p[ia], pb = p[ib]; Vector3 nn = n; float shade;
                        if (r == 0) { ya = by[ia] + rows[0]; yb = by[ib] + rows[0]; shade = low < -8f ? 0f : 0.5f; }
                        else if (r == 1) { ya = by[ia] + Mathf.Min(0.9f, hgt[ia] * 0.5f); yb = by[ib] + Mathf.Min(0.9f, hgt[ib] * 0.5f); shade = 0.95f; }
                        else if (r == 2) { ya = by[ia] + hgt[ia] - art.Bevel; yb = by[ib] + hgt[ib] - art.Bevel; shade = 1f; }
                        else
                        {
                            ya = by[ia] + hgt[ia]; yb = by[ib] + hgt[ib]; if (!inner) { pa += ins[ia]; pb += ins[ib]; } shade = 0.8f;
                            nn = (n + Vector3.Up).Normalized();
                        }
                        ra[r] = side.AddRaw(new Vector3(pa.X, ya, pa.Z), nn, Shade(shade * shadeK), cs[ia]);
                        rb[r] = side.AddRaw(new Vector3(pb.X, yb, pb.Z), nn, Shade(shade * shadeK), cs[ib]);
                    }
                    for (int r = 0; r < 3; r++)
                    {
                        // a(r), b(r), b(r+1), a(r+1) — outward-facing
                        var geo = (side.V[rb[r]] - side.V[ra[r]]).Cross(side.V[rb[r + 1]] - side.V[ra[r]]);
                        if (geo.Dot(n) > 0) { side.Tri(ra[r], rb[r + 1], rb[r]); side.Tri(ra[r], ra[r + 1], rb[r + 1]); }
                        else { side.Tri(ra[r], rb[r], rb[r + 1]); side.Tri(ra[r], rb[r + 1], ra[r + 1]); }
                    }
                    // base course
                    if (art.Trim && !faceVoid && low > -0.01f)
                    {
                        float tOut = 0.07f, tH = 0.32f, ext = 0.07f;
                        var along = (p[ib] - p[ia]).Normalized();
                        Vector3 A = p[ia] - along * ext, Bp = p[ib] + along * ext;
                        var c0 = Shade(0.55f); var c1 = Shade(0.9f);
                        int q0 = side.AddRaw(A + n * tOut + Vector3.Up * by[ia], n, c0, default);
                        int q1 = side.AddRaw(Bp + n * tOut + Vector3.Up * by[ib], n, c0, default);
                        int q2 = side.AddRaw(Bp + n * tOut + Vector3.Up * (by[ib] + tH), n, c1, default);
                        int q3 = side.AddRaw(A + n * tOut + Vector3.Up * (by[ia] + tH), n, c1, default);
                        var up = (n * 0.6f + Vector3.Up).Normalized();
                        int q4 = side.AddRaw(Bp + n * tOut + Vector3.Up * (by[ib] + tH), up, c1, default);
                        int q5 = side.AddRaw(A + n * tOut + Vector3.Up * (by[ia] + tH), up, c1, default);
                        int q6 = side.AddRaw(Bp - n * 0.02f + Vector3.Up * (by[ib] + tH + 0.06f), up, c1, default);
                        int q7 = side.AddRaw(A - n * 0.02f + Vector3.Up * (by[ia] + tH + 0.06f), up, c1, default);
                        var geo = (side.V[q1] - side.V[q0]).Cross(side.V[q2] - side.V[q0]);
                        if (geo.Dot(n) > 0) { side.Tri(q0, q2, q1); side.Tri(q0, q3, q2); side.Tri(q5, q6, q4); side.Tri(q5, q7, q6); }
                        else { side.Tri(q0, q1, q2); side.Tri(q0, q2, q3); side.Tri(q5, q4, q6); side.Tri(q5, q6, q7); }
                    }
                }
            }
        if (!any) return;
        var mesh = new ArrayMesh();
        var mat = SurfaceMaterial(art, cut: !outdoor || _theme.Terrain.WallAs == "ruin");
        side.Commit(mesh, mat);
        top.Commit(mesh, mat);
        AddMesh("Walls", mesh);
    }
}
