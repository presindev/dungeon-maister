using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

/// <summary>
/// The built 3D level: root of everything <see cref="LevelBuilder"/> generates for one <see cref="LocationMap"/>.
/// Owns the per-frame presentation logic that belongs to the level itself: wall cutaway towards the camera,
/// torch flicker and the shadow budget, roof fading for buildings, and grid/world queries.
/// It never changes the map; game code calls the public methods to reflect state changes.
/// </summary>
public partial class LevelView : Node3D
{
    public const float Cell = 2.0f;

    public LocationMap Map { get; internal set; } = null!;
    public ThemeKit Theme { get; internal set; } = null!;
    public QualityPreset Quality { get; internal set; } = null!;
    /// <summary>"built", "cave" or "outdoor".</summary>
    public string Family { get; internal set; } = "built";
    /// <summary>World Y of the water surface (same for the whole level).</summary>
    public float WaterLevel { get; internal set; } = -0.2f;
    public bool HasWater { get; internal set; }
    /// <summary>World-space rectangle covered by the map: x, z, width, depth.</summary>
    public Rect2 MapRect => new(0, 0, Map.Width * Cell, Map.Height * Cell);

    // ---- height data (filled by the builder)
    internal float[] CellY = Array.Empty<float>();          // built family: floor height per cell
    internal float[]? FineH;                                  // heightfield families
    internal int FineW, FineD, FineRes, FineMargin;

    // ---- runtime lists
    internal readonly List<ShaderMaterial> CutMaterials = new();
    internal readonly List<ShaderMaterial> WaterAwareMaterials = new();
    internal readonly List<CutProp> CutProps = new();
    /// <summary>The tall posts at the ways out, by their foot: ghosted while one stands in front of the party, who arrive right behind it.</summary>
    internal readonly List<(MeshInstance3D Mesh, Vector3 Foot)> Signposts = new();
    internal readonly List<LevelLight> Lights = new();
    internal readonly Dictionary<int, BuildingView> Buildings = new();
    internal readonly Dictionary<string, Node3D> ObjectNodes = new();
    internal ShaderMaterial? WaterMaterial;
    internal MeshInstance3D? WaterMesh;

    /// <summary>Walls between the camera and the floor are lowered when true (default for indoor levels).</summary>
    public bool Cutaway { get; set; } = true;
    public float CutHeight { get; set; } = 0.9f;
    /// <summary>Metres round <see cref="Focus"/> within which walls are lowered; 0 lowers every wall that faces away. Ruins out of doors keep the rest of their walls.</summary>
    public float CutRadius { get; set; }
    /// <summary>The point lights nearest to this position get the shadow budget. Defaults to the camera's ground target.</summary>
    public Vector3? Focus { get; set; }
    public IReadOnlyList<LevelLight> LevelLights => Lights;

    private float _cutBlend = 1f;
    private double _lightTimer;
    private float _time;
    private Vector2 _camDir = new(0, -1);

    internal sealed class CutProp
    {
        public Node3D Node = null!;
        public Vector4 Sides;       // N, E, S, W: floor on that side of the supporting wall
        public float BaseY;
        public bool Fade;           // fade instead of lowering
        public bool Hide;           // with Fade: vanish completely when the wall is cut (windows, wall decor) instead of ghosting
        public float CutScale = 1f;
        public List<GeometryInstance3D>? Geo;
    }

    /// <summary>A light the level owns (torch, brazier, magic glow…).</summary>
    public sealed class LevelLight
    {
        public string ObjectId = "";
        public OmniLight3D Light = null!;
        public Node3D? Fx;
        public float Energy;
        public bool Flicker;
        public float Phase;
        public Vector3 BasePos;
        public bool Lit = true;
        public bool WantsShadow = true;
    }

    internal sealed class BuildingView
    {
        public int Zone;
        public Rect2I Cells;
        public readonly List<GeometryInstance3D> Roof = new();
        public readonly List<(GeometryInstance3D Geo, Vector2 Normal)> Facade = new();
        public ShaderMaterial? InnerWall;
        public float Open;          // 0 closed … 1 roof hidden
        public bool TargetOpen;
        public GpuParticles3D? Smoke;   // from the chimney: gone with the roof
        public OmniLight3D? Lamp;   // what lights the room once the roof is off
        public float Ghost;         // 0 solid … 1 see-through because somebody stands behind it
        public bool Applied, FacadeDirty;
    }

    // ------------------------------------------------------------------ grid <-> world

    public Vector3 CellToWorld(GridPos p)
    {
        float x = (p.X + 0.5f) * Cell, z = (p.Y + 0.5f) * Cell;
        return new Vector3(x, StandHeight(x, z), z);
    }

    public GridPos WorldToCell(Vector3 world) => new(Mathf.FloorToInt(world.X / Cell), Mathf.FloorToInt(world.Z / Cell));

    /// <summary>Ground height (floor, terrain or water bed) under a world position.</summary>
    public float HeightAt(Vector3 world) => GroundHeight(world.X, world.Z);

    /// <summary>Height a character's feet should be at: the ground, or just under the surface when swimming in deep water.</summary>
    public float StandHeight(float x, float z)
    {
        float g = GroundHeight(x, z);
        if (!HasWater) return g;
        return Mathf.Max(g, WaterLevel - 1.15f);
    }

    public float GroundHeight(float x, float z)
    {
        foreach (var d in Decks) if (d.HeightAt(x, z) is { } y) return Mathf.Max(y, Terrain(x, z));
        return Terrain(x, z);
    }

    /// <summary>A bridge deck: a sloped rectangle, centre and half sizes in metres, height at its two ends.</summary>
    public readonly record struct DeckSpan(Vector2 Centre, bool AlongX, float HalfLength, float HalfWidth, float YStart, float YEnd)
    {
        public float? HeightAt(float x, float z)
        {
            float u = AlongX ? x - Centre.X : z - Centre.Y, v = AlongX ? z - Centre.Y : x - Centre.X;
            return Mathf.Abs(u) <= HalfLength && Mathf.Abs(v) <= HalfWidth ? Mathf.Lerp(YStart, YEnd, (u + HalfLength) / (2f * HalfLength)) : null;
        }
    }
    public List<DeckSpan> Decks { get; } = new();

    /// <summary>Is there a bridge deck over this spot, or within <paramref name="margin"/> metres of it?</summary>
    public bool OnDeck(float x, float z, float margin = 0)
    {
        foreach (var d in Decks) if ((d with { HalfLength = d.HalfLength + margin, HalfWidth = d.HalfWidth + margin }).HeightAt(x, z) != null) return true;
        return false;
    }

    /// <summary>Height of the ground itself, under any bridge.</summary>
    public float Terrain(float x, float z)
    {
        if (FineH != null)
        {
            float fx = (x / Cell + FineMargin) * FineRes, fz = (z / Cell + FineMargin) * FineRes;
            fx = Mathf.Clamp(fx, 0, FineW - 1.001f); fz = Mathf.Clamp(fz, 0, FineD - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            float a = FineH[iz * FineW + ix], b = FineH[iz * FineW + ix + 1];
            float c = FineH[(iz + 1) * FineW + ix], d = FineH[(iz + 1) * FineW + ix + 1];
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), tz);
        }
        var p = new GridPos(Mathf.FloorToInt(x / Cell), Mathf.FloorToInt(z / Cell));
        return Map.InBounds(p) ? CellY[Map.Index(p)] : 0f;
    }

    public bool IsWaterCell(GridPos p) => Map.InBounds(p) && Map.Tiles[Map.Index(p)].Kind is TileKind.ShallowWater or TileKind.DeepWater;

    /// <summary>World-space bounds of the playable map (for camera clamping).</summary>
    public Aabb PlayableBounds => new(new Vector3(0, -2, 0), new Vector3(Map.Width * Cell, 8, Map.Height * Cell));

    /// <summary>Intersects a screen ray with the ground and returns the cell under the cursor.</summary>
    public bool PickCell(Camera3D cam, Vector2 screenPos, out GridPos cell, out Vector3 hit)
    {
        var from = cam.ProjectRayOrigin(screenPos);
        var dir = cam.ProjectRayNormal(screenPos);
        hit = default; cell = default;
        float t = 0, prevT = 0;
        float prevD = from.Y - GroundHeight(from.X, from.Z);
        for (int i = 0; i < 400; i++)
        {
            t += Mathf.Max(0.25f, Mathf.Abs(prevD) * 0.4f);
            var p = from + dir * t;
            float d = p.Y - GroundHeight(p.X, p.Z);
            if (d <= 0)
            {
                float lo = prevT, hi = t;
                for (int k = 0; k < 12; k++)
                {
                    float mid = (lo + hi) * 0.5f;
                    var q = from + dir * mid;
                    if (q.Y - GroundHeight(q.X, q.Z) > 0) lo = mid; else hi = mid;
                }
                hit = from + dir * hi;
                cell = WorldToCell(hit);
                return Map.InBounds(cell);
            }
            prevT = t; prevD = d;
            if (t > 400) break;
        }
        return false;
    }

    /// <summary>
    /// A camera yaw (degrees, the CameraRig convention: the camera sits at (sin, cos) of it from
    /// the pivot, in grid x/y) that looks from <paramref name="at"/> into the place: toward the zones, objects and
    /// spawn points within about 16 cells, weighted by nearness. At a map edge this turns the lens inward, so an
    /// arrival shows the village or camp instead of the forest beyond the map. Crowns in the way are no reason to
    /// look elsewhere any more: they dissolve (see <see cref="OcclusionFade"/>). Snapped to 5 degrees.
    /// </summary>
    public float SuggestCameraYaw(GridPos at, float fallback = 35f, IEnumerable<GridPos>? people = null)
    {
        var from = new Vector2(at.X + 0.5f, at.Y + 0.5f);
        var sum = Vector2.Zero; float weight = 0;
        void Pull(Vector2 p, float w, float range = 18f)
        {
            var d = p - from; float len = d.Length();
            if (len < 1.5f || len > range) return;
            w *= 1f / (4f + len);
            sum += d / len * w; weight += w;
        }
        foreach (var z in Map.Zones) Pull(new Vector2(z.X + z.W * 0.5f, z.Y + z.H * 0.5f), 6f + Mathf.Sqrt(z.W * z.H));
        foreach (var o in Map.Objects)
            if (!o.Flag("hidden") && !o.Kind.StartsWith("tree", StringComparison.Ordinal) && o.Kind is not ("bush" or "rock" or "boulder" or "stump" or "log" or "reeds" or "lily_pads"))
                Pull(new Vector2(o.Pos.X + 0.5f, o.Pos.Y + 0.5f), o.LightRadius > 0 ? 2f : 1f);
        Pull(new Vector2(Map.Width * 0.5f, Map.Height * 0.5f), 3f);
        // What the place is remembered by, and whoever the scene is with, count for more than its furniture.
        foreach (var o in Map.Objects) if (o.Kind is "waterfall" or "ship" or "broken_bridge" or "ferry" or "bridge" or "crane") Pull(new Vector2(o.Pos.X + o.W * 0.5f, o.Pos.Y + o.H * 0.5f), 34f, 28f);
        foreach (var p in people ?? Enumerable.Empty<GridPos>()) Pull(new Vector2(p.X + 0.5f, p.Y + 0.5f), 9f);
        if (weight <= 0 || sum.Length() < 0.05f * weight) return fallback;
        var look = sum.Normalized();
        float yaw = Mathf.RadToDeg(Mathf.Atan2(-look.X, -look.Y));
        return Mathf.Round(yaw / 5f) * 5f;
    }

    internal LevelBuilder? Builder;

    /// <summary>Number of object lights the level owns.</summary>
    public int LightCount => Lights.Count;

    /// <summary>True when the object has a node in the level.</summary>
    public bool HasObject(string objectId) => ObjectNodes.ContainsKey(objectId);

    /// <summary>
    /// Adds one object to the built level (something revealed or created during play) without a rebuild: its art,
    /// light and wall cutaway behaviour, exactly as a full build would make them. Returns its node, or null when the
    /// object has no visible art (still hidden) or is already there. Costs well under a frame for ordinary props.
    /// </summary>
    public Node3D? AddObject(MapObject o)
    {
        if (Builder == null || ObjectNodes.ContainsKey(o.Id)) return null;
        var n = Builder.PlaceLater(o);
        if (n != null) _lightTimer = 0;
        return n;
    }

    /// <summary>Adds every object of <paramref name="objects"/> that the level does not show yet. Returns how many were added.</summary>
    public int SyncObjects(IEnumerable<MapObject> objects)
    {
        int n = 0;
        foreach (var o in objects)
            if (!ObjectNodes.ContainsKey(o.Id) && AddObject(o) != null) n++;
        return n;
    }

    /// <summary>Removes an object's node, light and cutaway entry (something destroyed or carried off). Returns false when it was not there.</summary>
    public bool RemoveObject(string objectId)
    {
        if (!ObjectNodes.Remove(objectId, out var node)) return false;
        // Dressing (a candle on the table, a rug under it) may hang off the object's node: it goes with it.
        Lights.RemoveAll(l => l.ObjectId == objectId || !IsInstanceValid(l.Light) || l.Light == node || node.IsAncestorOf(l.Light));
        CutProps.RemoveAll(c => c.Node == node || !IsInstanceValid(c.Node) || node.IsAncestorOf(c.Node));
        if (IsInstanceValid(node)) node.QueueFree();
        _lightTimer = 0;
        return true;
    }

    public Node3D? ObjectNode(string objectId) => ObjectNodes.TryGetValue(objectId, out var n) ? n : null;

    // ------------------------------------------------------------------ state reflection

    /// <summary>Turns a light source on or off (torch doused, brazier lit).</summary>
    public void SetObjectLit(string objectId, bool lit)
    {
        foreach (var l in Lights)
            if (l.ObjectId == objectId)
            {
                l.Lit = lit;
                l.Light.Visible = lit;
                if (l.Fx != null) l.Fx.Visible = lit;
            }
    }

    /// <summary>Swings a door open/closed (visual only; the map decides walkability).</summary>
    public void SetDoorOpen(string objectId, bool open)
    {
        if (!ObjectNodes.TryGetValue(objectId, out var n)) return;
        var leaf = n.FindChild("Leaf", true, false) as Node3D;
        if (leaf == null) return;
        var tw = CreateTween();
        tw.TweenProperty(leaf, "rotation:y", open ? Mathf.DegToRad(-105f) : 0f, 0.45f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
    }

    /// <summary>The barred gates of locked ways out, by exit id.</summary>
    internal readonly Dictionary<string, (Node3D Left, Node3D Right)> ExitGates = new();
    private readonly HashSet<string> _openGates = new();

    /// <summary>Swings a way out's gate open when the engine has unlocked it, or shut again.</summary>
    public void SetExitLocked(string exitId, bool locked)
    {
        if (!ExitGates.TryGetValue(exitId, out var g) || (locked ? !_openGates.Remove(exitId) : !_openGates.Add(exitId))) return;
        var tw = CreateTween().SetParallel();
        tw.TweenProperty(g.Left, "rotation:y", locked ? 0f : Mathf.DegToRad(-100f), 0.9f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        tw.TweenProperty(g.Right, "rotation:y", locked ? 0f : Mathf.DegToRad(100f), 0.9f).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
    }

    /// <summary>Hides the roof (and fades camera-side facades) of the building whose zone contains the cell; pass null to close all.</summary>
    public void RevealInteriorAt(GridPos? cell)
    {
        int zone = -1;
        if (cell is { } c && Map.InBounds(c))
        {
            var t = Map.Tiles[Map.Index(c)];
            if ((t.Flags & TileFlags.Roofed) != 0 && t.Zone >= 0) zone = t.Zone;
            else
                // on the threshold: the room behind the door is open to view
                foreach (var d in new[] { new GridPos(0, -1), new GridPos(1, 0), new GridPos(0, 1), new GridPos(-1, 0) })
                {
                    var n = c + d;
                    if (!Map.InBounds(n) || (Map.Tiles[Map.Index(n)].Flags & TileFlags.Roofed) == 0) continue;
                    if (Buildings.TryGetValue(Map.Tiles[Map.Index(n)].Zone, out var b) && b.Cells.HasPoint(new Vector2I(c.X, c.Y))) { zone = b.Zone; break; }
                }
        }
        foreach (var b in Buildings.Values) b.TargetOpen = b.Zone == zone;
    }

    public void SetBuildingOpen(int zoneIndex, bool open)
    {
        if (Buildings.TryGetValue(zoneIndex, out var b)) b.TargetOpen = open;
    }

    public void SetAllBuildingsOpen(bool open)
    {
        foreach (var b in Buildings.Values) b.TargetOpen = open;
    }

    // ------------------------------------------------------------------ per-frame

    public override void _Process(double delta)
    {
        _time += (float)delta;
        var cam = GetViewport()?.GetCamera3D();
        if (cam != null)
        {
            var f = -cam.GlobalTransform.Basis.Z;
            var d = new Vector2(f.X, f.Z);
            if (d.LengthSquared() > 1e-5f) _camDir = d.Normalized();
        }
        _cutBlend = Mathf.MoveToward(_cutBlend, Cutaway ? 1f : 0f, (float)delta * 3f);
        foreach (var m in CutMaterials)
        {
            m.SetShaderParameter("cam_dir", _camDir);
            m.SetShaderParameter("cut_height", CutHeight);
            m.SetShaderParameter("cut_focus", CutRadius > 0 && Focus is { } at ? new Vector4(at.X, at.Y, at.Z, CutRadius) : Vector4.Zero);
        }
        UpdateOcclusion(cam);
        UpdateCutProps();
        UpdateBuildings((float)delta);
        UpdateLights((float)delta, cam);
    }

    /// <summary>Tree crowns, trunks and margin forest dissolve where they stand between the camera and <see cref="Focus"/>. On by default.</summary>
    public bool OcclusionFade { get; set; } = true;

    /// <summary>Clear radius per metre from the lens. Wider in a fight, where everybody around the party matters.</summary>
    public float OcclusionRadius { get; set; } = 0.2f;
    private float _occRadius = 0.2f;

    private void UpdateOcclusion(Camera3D? cam)
    {
        _occRadius = Mathf.MoveToward(_occRadius, OcclusionRadius, (float)GetProcessDeltaTime() * 0.35f);
        bool on = OcclusionFade && cam != null && Focus != null && Map.Ambience.Outdoors;
        if (!on && !_occWasOn) return;
        _occWasOn = on;
        Vector3 c = cam?.GlobalPosition ?? Vector3.Zero, f = Focus ?? Vector3.Zero;
        foreach (var m in LevelBuilder.OccludeMaterials)
        {
            m.SetShaderParameter("occ_on", on ? 1f : 0f);
            if (!on) continue;
            m.SetShaderParameter("occ_cam", c);
            m.SetShaderParameter("occ_focus", f);
            m.SetShaderParameter("occ_radius", _occRadius);
        }
    }
    private bool _occWasOn;

    /// <summary>The same as dm_cut_near in common.gdshaderinc.</summary>
    private float CutNear(Vector3 wp)
    {
        if (CutRadius <= 0 || Focus is not { } f) return 1f;
        var d = new Vector2(wp.X - f.X, wp.Z - f.Z);
        float toward = -d.Dot(_camDir), aside = Mathf.Abs(d.X * _camDir.Y - d.Y * _camDir.X), r = CutRadius;
        return Mathf.SmoothStep(-0.2f, 0.9f, toward) * (1 - Mathf.SmoothStep(r, r + 2.5f, toward)) * (1 - Mathf.SmoothStep(r * 0.55f, r * 0.55f + 2.5f, aside));
    }

    internal static float CutWeight(Vector4 sides, Vector2 cam)
    {
        float w = Mathf.Max(-cam.Y, 0) * sides.X + Mathf.Max(cam.X, 0) * sides.Y + Mathf.Max(cam.Y, 0) * sides.Z + Mathf.Max(-cam.X, 0) * sides.W;
        return Mathf.SmoothStep(0.3f, 0.62f, w);
    }

    private void UpdateCutProps()
    {
        foreach (var (mesh, foot) in Signposts)
        {
            if (!IsInstanceValid(mesh)) continue;
            float hide = 0f;
            if (Focus is { } f)
            {
                var d = new Vector2(foot.X - f.X, foot.Z - f.Z);
                float toward = -d.Dot(_camDir), aside = Mathf.Abs(d.X * _camDir.Y - d.Y * _camDir.X);
                if (toward > 0.1f && toward < 3.5f) hide = 1f - Mathf.SmoothStep(0.7f, 1.2f, aside);
            }
            mesh.Transparency = Mathf.MoveToward(mesh.Transparency, hide * 0.8f, (float)GetProcessDeltaTime() * 4f);
        }
        foreach (var p in CutProps)
        {
            float w = (CutRadius > 0 ? CutNear(p.Node.GlobalPosition) : CutWeight(p.Sides, _camDir)) * _cutBlend * p.CutScale;
            if (p.Fade)
            {
                if (p.Geo == null)
                {
                    p.Geo = new List<GeometryInstance3D>();
                    CollectGeometry(p.Node, p.Geo);
                }
                float tr = p.Hide ? Mathf.SmoothStep(0.05f, 0.6f, w) : w * 0.88f;
                foreach (var g in p.Geo) { g.Transparency = tr; if (p.Hide) g.Visible = tr < 0.985f; }
            }
            else
            {
                float target = Mathf.Min(p.BaseY, CutHeight * 0.62f);
                var pos = p.Node.Position;
                pos.Y = Mathf.Lerp(p.BaseY, target, w);
                p.Node.Position = pos;
            }
        }
    }

    internal static void CollectGeometry(Node n, List<GeometryInstance3D> into)
    {
        if (n is GeometryInstance3D g && n is not GpuParticles3D) into.Add(g);
        foreach (var c in n.GetChildren()) CollectGeometry(c, into);
    }

    /// <summary>People who must not be lost behind a roof, besides <see cref="Focus"/>: whoever stands near the party.</summary>
    public readonly List<Vector3> Watched = new();

    /// <summary>Does this house stand between the camera and the party or somebody near it?</summary>
    private bool HidesSomebody(BuildingView b)
    {
        if (!OcclusionFade || Focus is not { } focus || GetViewport()?.GetCamera3D() is not { } cam) return false;
        // from the wall tops to the ridge, with the overhang of the eaves
        var box = new Aabb(new Vector3((b.Cells.Position.X - 0.4f) * Cell, focus.Y + 2.4f, (b.Cells.Position.Y - 0.4f) * Cell),
            new Vector3((b.Cells.Size.X + 0.8f) * Cell, 3.4f, (b.Cells.Size.Y + 0.8f) * Cell));
        var eye = cam.GlobalPosition;
        if (box.IntersectsSegment(eye, focus + Vector3.Up)) return true;
        foreach (var p in Watched)
            if (box.IntersectsSegment(eye, p + Vector3.Up)) return true;
        return false;
    }

    private void UpdateBuildings(float delta)
    {
        foreach (var b in Buildings.Values)
        {
            float target = b.TargetOpen ? 1f : 0f, ghost = !b.TargetOpen && HidesSomebody(b) ? 1f : 0f;
            if (Mathf.IsEqualApprox(b.Open, target) && Mathf.IsEqualApprox(b.Ghost, ghost) && b.Applied) continue;
            b.Open = Mathf.MoveToward(b.Open, target, delta * 2.5f);
            b.Ghost = Mathf.MoveToward(b.Ghost, ghost, delta * 3f);
            b.Applied = true;
            foreach (var g in b.Roof)
            {
                g.Transparency = Mathf.Max(b.Open, b.Ghost * 0.78f);
                g.Visible = b.Open < 0.995f;
                g.CastShadow = b.Open > 0.5f ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On;
            }
            b.InnerWall?.SetShaderParameter("cut_amount", b.Open);
            if (b.Smoke is { } smoke) smoke.Visible = b.Open < 0.2f && b.Ghost < 0.2f;
            LightRoom(b);
        }
        var open = Buildings.Values.FirstOrDefault(b => b.Open > 0.4f);
        DmGame.Render.EnvironmentDirector.Indoors = open is null ? default
            : new Rect2(open.Cells.Position.X * Cell, open.Cells.Position.Y * Cell, open.Cells.Size.X * Cell, open.Cells.Size.Y * Cell);
        foreach (var b in Buildings.Values)
        {
            if (b.Open <= 0.001f && !b.FacadeDirty) continue;
            b.FacadeDirty = b.Open > 0.001f;
            foreach (var (geo, normal) in b.Facade)
            {
                // Facades whose outside faces the camera are in the way.
                float facing = Mathf.Clamp(-normal.Dot(_camDir) * 1.6f, 0f, 1f);
                geo.Transparency = Mathf.SmoothStep(0.15f, 0.6f, facing) * b.Open * 0.92f;
            }
        }
    }

    /// <summary>A room is lit from inside: hardly noticed on a clear day, a refuge in a storm or at night.</summary>
    private void LightRoom(BuildingView b)
    {
        var a = Map.Ambience;
        if (!a.Outdoors) return;
        float strength = a.TimeOfDay == "night" ? 2.6f : a.TimeOfDay is "dusk" or "dawn" ? 2.2f : a.Weather is "storm" ? 2.8f : a.Weather is "rain" or "snow" or "fog" ? 1.8f : 0.5f;
        if (b.Lamp is null && b.Open > 0)
        {
            float w = b.Cells.Size.X * Cell, h = b.Cells.Size.Y * Cell;
            b.Lamp = new OmniLight3D
            {
                Name = "RoomLamp", LightColor = new Color(1f, 0.76f, 0.5f), OmniRange = Mathf.Max(w, h) * 0.8f, OmniAttenuation = 0.7f, LightSpecular = 0.04f, LightSize = 0.3f,
                ShadowEnabled = true, OmniShadowMode = OmniLight3D.ShadowMode.DualParaboloid, ShadowBias = 0.06f, ShadowNormalBias = 1.2f, ShadowBlur = 2f, LightVolumetricFogEnergy = 0.3f,
                Position = new Vector3((b.Cells.Position.X + b.Cells.Size.X * 0.5f) * Cell, 3f, (b.Cells.Position.Y + b.Cells.Size.Y * 0.5f) * Cell),
            };
            AddChild(b.Lamp);
        }
        if (b.Lamp is null) return;
        b.Lamp.LightEnergy = strength * b.Open; b.Lamp.Visible = b.Open > 0.01f;
    }

    private readonly List<(float Dist, LevelLight L)> _lightSort = new();

    private void UpdateLights(float delta, Camera3D? cam)
    {
        foreach (var l in Lights)
        {
            if (!l.Lit || !l.Flicker) continue;
            float t = _time * 7.3f + l.Phase;
            float n = Hash.Noise2(t, l.Phase * 3.1f) * 0.6f + Hash.Noise2(t * 2.7f, l.Phase + 9f) * 0.4f;
            l.Light.LightEnergy = l.Energy * (0.82f + 0.36f * n);
            float j = 0.035f;
            l.Light.Position = l.BasePos + new Vector3((Hash.Noise2(t * 0.9f, 3.3f + l.Phase) - 0.5f) * j, (n - 0.5f) * j, (Hash.Noise2(t * 0.8f, 7.7f + l.Phase) - 0.5f) * j);
        }
        _lightTimer -= delta;
        if (_lightTimer > 0) return;
        _lightTimer = 0.3;
        Vector3 focus;
        if (Focus is { } fpos) focus = fpos;
        else if (cam != null)
        {
            var o = cam.GlobalPosition; var d = -cam.GlobalTransform.Basis.Z;
            focus = Mathf.Abs(d.Y) > 0.01f ? o + d * (-o.Y / d.Y) : o;
        }
        else return;
        _lightSort.Clear();
        foreach (var l in Lights)
            if (l.Lit && l.WantsShadow) _lightSort.Add((l.Light.GlobalPosition.DistanceSquaredTo(focus), l));
            else l.Light.ShadowEnabled = false;
        _lightSort.Sort((a, b) => a.Dist.CompareTo(b.Dist));
        for (int i = 0; i < _lightSort.Count; i++) _lightSort[i].L.Light.ShadowEnabled = i < (Map.Ambience.Outdoors ? Math.Min(Quality.ShadowedLights, 2) : Quality.ShadowedLights);
    }

    /// <summary>Re-applies quality-dependent settings to things the level owns (after a preset switch).</summary>
    public void ApplyQuality(QualityPreset q)
    {
        Quality = q;
        _lightTimer = 0;
        foreach (var l in Lights) l.Light.LightSize = q.OmniLightSize;
        foreach (var n in FindChildren("*", "GPUParticles3D", true, false))
            if (n is GpuParticles3D p) p.AmountRatio = q.ParticleRatio;
        foreach (var m in WaterAwareMaterials) m.SetShaderParameter("caustics", q.Caustics && HasWater ? CausticStrength : 0f);
        SetupReflection();
    }

    internal float CausticStrength = 1f;
    internal PlanarReflection? Reflection;

    /// <summary>Creates or removes the planar reflection pass according to the current quality preset.</summary>
    internal void SetupReflection()
    {
        if (WaterMaterial == null) return;
        bool want = Quality.PlanarReflection && HasWater;
        if (want && Reflection == null)
        {
            Reflection = new PlanarReflection { Name = "PlanarReflection", PlaneY = WaterLevel, ResolutionScale = Quality.PlanarScale };
            AddChild(Reflection);
            WaterMaterial.SetShaderParameter("reflection_tex", Reflection.Texture);
        }
        else if (!want && Reflection != null)
        {
            Reflection.QueueFree();
            Reflection = null;
        }
        WaterMaterial.SetShaderParameter("reflection_on", want ? 1f : 0f);
    }

    /// <summary>Give the reflection pass a stripped copy of the scene environment (call after EnvironmentDirector.Apply).</summary>
    public void SyncReflectionEnvironment(Godot.Environment? env) => Reflection?.SyncEnvironment(env);
}
