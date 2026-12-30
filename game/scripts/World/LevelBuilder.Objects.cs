using System;
using System.Collections.Generic;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

public sealed partial class LevelBuilder
{
    private static readonly Dictionary<string, PackedScene?> SceneCache = new();
    private static readonly Dictionary<string, Aabb> AabbCache = new();
    private static readonly Dictionary<string, ShaderMaterial> FoliageCache = new();
    private static readonly Dictionary<string, Material> TintCache = new();
    private Node3D _objectRoot = null!;

    public static PackedScene? KitScene(string path)
    {
        if (SceneCache.TryGetValue(path, out var s)) return s;
        string full = $"res://assets/kits/quaternius/{path}.gltf";
        s = ResourceLoader.Exists(full) ? GD.Load<PackedScene>(full) : null;
        if (s == null) GD.PushWarning($"LevelBuilder: kit scene not found: {full}");
        SceneCache[path] = s;
        return s;
    }

    private static void MergeAabb(Node n, Transform3D xf, ref Aabb box, ref bool any)
    {
        if (n is Node3D n3) xf *= n3.Transform;
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            var a = xf * mi.Mesh.GetAabb();
            box = any ? box.Merge(a) : a;
            any = true;
        }
        foreach (var c in n.GetChildren()) MergeAabb(c, xf, ref box, ref any);
    }

    /// <summary>Local-space bounds of a kit scene (cached).</summary>
    public static Aabb KitBounds(string path, Node3D instance)
    {
        if (AabbCache.TryGetValue(path, out var a)) return a;
        var box = new Aabb(); bool any = false;
        foreach (var c in instance.GetChildren()) MergeAabb(c, Transform3D.Identity, ref box, ref any);
        if (instance is MeshInstance3D mi && mi.Mesh != null) { var b = mi.Mesh.GetAabb(); box = any ? box.Merge(b) : b; }
        AabbCache[path] = box;
        return box;
    }

    private static bool IsFoliageMaterial(Material m)
    {
        string n = (m.ResourceName ?? "").ToLowerInvariant();
        return n.Contains("lea") || n.Contains("grass") || n.Contains("flower") || n.Contains("clover") || n.Contains("plant")
            || n.Contains("fern") || n.Contains("petal") || n.Contains("bush") || n.Contains("vine") || n.Contains("pine");
    }

    /// <summary>
    /// Materials that dissolve between the camera and the party (shaders including occlude.gdshaderinc). They are
    /// cached across levels, so the list is static; <see cref="LevelView"/> feeds them every frame.
    /// </summary>
    public static readonly List<ShaderMaterial> OccludeMaterials = new();

    /// <summary>Snow lying on foliage and branches built from now on (0 none … 1 winter). Set by <see cref="Build"/> from the theme.</summary>
    public static float FoliageSnow;
    /// <summary>Leaf and bark colours of the level being built (see <see cref="LookArt"/>).</summary>
    public static LookArt Plants = new();
    private static string PlantsKey => "|" + Plants.Leaf + Plants.LeafB + Plants.PaleBark + Plants.Needles + Plants.Grass + (Plants.Bark is { Length: 3 } b ? $"{b[0]},{b[1]},{b[2]}" : "");

    private void SetPlants()
    {
        FoliageSnow = _map.Ambience.Outdoors ? Mathf.Clamp(_theme.Terrain.Snow, 0f, 1f) : 0f;
        Plants = FoliageSnow > 0.01f ? new LookArt() : _theme.Look;
    }

    private static readonly Dictionary<string, ShaderMaterial> TrunkCache = new();

    /// <summary>Bark of trees and tall bare wood: the kit material's look, plus occlusion dissolve and snow.</summary>
    public static ShaderMaterial TrunkMaterial(BaseMaterial3D src, Color? tint = null)
    {
        string key = src.GetInstanceId() + "|" + (tint?.ToRgba32() ?? 0) + "|" + FoliageSnow + PlantsKey;
        if (TrunkCache.TryGetValue(key, out var m)) return m;
        m = new ShaderMaterial { Shader = MaterialLibrary.Shader("trunk") };
        if (src.AlbedoTexture != null) m.SetShaderParameter("albedo_tex", src.AlbedoTexture);
        // frost greys the bark: without the lift, bare winter trees read as black silhouettes against the snow
        var bark = (tint ?? Colors.White) * src.AlbedoColor;
        if (FoliageSnow > 0.01f) bark = new Color(bark.R * 1.9f + 0.03f, bark.G * 1.9f + 0.03f, bark.B * 2.0f + 0.04f);
        if (Plants.PaleBark != null && src.AlbedoTexture?.ResourcePath.Contains("Bark_NormalTree") == true)
        {
            m.SetShaderParameter("pale", 1f);
            m.SetShaderParameter("pale_color", MaterialLibrary.ParseColor(Plants.PaleBark, Colors.White));
        }
        if (Plants.Bark is { Length: 3 } k) bark = new Color(bark.R * k[0], bark.G * k[1], bark.B * k[2]);
        m.SetShaderParameter("tint", new Vector3(bark.R, bark.G, bark.B));
        m.SetShaderParameter("use_vertex_color", src.VertexColorUseAsAlbedo ? 1f : 0f);
        m.SetShaderParameter("roughness", src.Roughness);
        if (src.NormalEnabled && src.NormalTexture != null) { m.SetShaderParameter("normal_tex", src.NormalTexture); m.SetShaderParameter("normal_scale", src.NormalScale); }
        m.SetShaderParameter("snow", FoliageSnow);
        TrunkCache[key] = m;
        OccludeMaterials.Add(m);
        return m;
    }

    /// <summary>The wind/translucency material standing in for an imported kit leaf material.</summary>
    public static ShaderMaterial FoliageMaterial(BaseMaterial3D src, float swayScale, float strength, Color? tint = null)
    {
        string key = $"{src.GetInstanceId()}|{swayScale:0.000}|{strength}|{tint?.ToRgba32() ?? 0}|{FoliageSnow}{PlantsKey}";
        if (FoliageCache.TryGetValue(key, out var m)) return m;
        m = new ShaderMaterial { Shader = MaterialLibrary.Shader("foliage") };
        m.SetShaderParameter("snow", FoliageSnow * (strength < 0.13f || (src.ResourceName ?? "").Contains("rass", StringComparison.OrdinalIgnoreCase) ? 0.1f : 1f));
        OccludeMaterials.Add(m);
        m.SetShaderParameter("albedo_tex", src.AlbedoTexture);
        m.SetShaderParameter("tint", (tint ?? Colors.White) * src.AlbedoColor);
        // the kit paints its twisted trees crimson; here they are willows and marsh trees
        if (src.AlbedoTexture?.ResourcePath.Contains("Leaves_TwistedTree", StringComparison.Ordinal) == true) m.SetShaderParameter("recolor", 1f);
        string leafTex = src.AlbedoTexture?.ResourcePath ?? "";
        if (Plants.Needles != null && leafTex.Contains("Pine")) m.SetShaderParameter("tint", (tint ?? Colors.White) * src.AlbedoColor * MaterialLibrary.ParseColor(Plants.Needles, Colors.White));
        if (Plants.Grass != null && leafTex.EndsWith("/Grass.png", StringComparison.Ordinal))
        {
            var blade = MaterialLibrary.ParseColor(Plants.Grass, Colors.White);
            m.SetShaderParameter("tint", Colors.White);
            m.SetShaderParameter("recolor", 1f);
            m.SetShaderParameter("leaf_color", blade);
            m.SetShaderParameter("leaf_color_b", blade.Darkened(0.18f));
            m.SetShaderParameter("backlight", blade);
        }
        if (Plants.Leaf != null && (leafTex.Contains("Leaves_NormalTree") || leafTex.Contains("Leaves_TwistedTree")))
        {
            var leaf = MaterialLibrary.ParseColor(Plants.Leaf, Colors.White);
            var other = MaterialLibrary.ParseColor(Plants.LeafB, leaf);
            m.SetShaderParameter("recolor", 1f);
            m.SetShaderParameter("leaf_color", leaf);
            m.SetShaderParameter("leaf_color_b", other);
            m.SetShaderParameter("backlight", leaf.Lerp(other, 0.5f));
        }
        m.SetShaderParameter("use_vertex_color", src.VertexColorUseAsAlbedo ? 1f : 0f);
        m.SetShaderParameter("alpha_cut", src.Transparency == BaseMaterial3D.TransparencyEnum.Disabled ? 0.0f : 0.42f);
        m.SetShaderParameter("sway_scale", swayScale);
        m.SetShaderParameter("wind_strength", strength);
        FoliageCache[key] = m;
        return m;
    }

    private static void ApplyFoliage(Node n, float height, Color? tint, bool grassLike)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                if (mi.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D src) continue;
                if (!grassLike && !IsFoliageMaterial(src))
                {
                    if (height > 2.5f) mi.SetSurfaceOverrideMaterial(i, TrunkMaterial(src, tint));
                    continue;
                }
                mi.SetSurfaceOverrideMaterial(i, FoliageMaterial(src, 1f / Mathf.Max(height, 0.3f), grassLike ? 0.1f : 0.16f, tint));
            }
        }
        foreach (var c in n.GetChildren()) ApplyFoliage(c, height, tint, grassLike);
    }

    private static void ApplyTrunk(Node n, Color? tint)
    {
        if (n is MeshInstance3D mi && mi.Mesh != null)
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
                if (mi.Mesh.SurfaceGetMaterial(i) is BaseMaterial3D src) mi.SetSurfaceOverrideMaterial(i, TrunkMaterial(src, tint));
        foreach (var c in n.GetChildren()) ApplyTrunk(c, tint);
    }

    private static void ApplyTint(Node n, string tintHex)
    {
        var tint = MaterialLibrary.ParseColor(tintHex, Colors.White);
        if (n is MeshInstance3D mi && mi.Mesh != null)
        {
            for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++)
            {
                if (mi.Mesh.SurfaceGetMaterial(i) is not BaseMaterial3D src) continue;
                string key = src.GetInstanceId() + tintHex;
                if (!TintCache.TryGetValue(key, out var m))
                {
                    var d = (BaseMaterial3D)src.Duplicate();
                    d.AlbedoColor = src.AlbedoColor * tint;
                    TintCache[key] = m = d;
                }
                mi.SetSurfaceOverrideMaterial(i, m);
            }
        }
        foreach (var c in n.GetChildren()) ApplyTint(c, tintHex);
    }

    /// <summary>Per-instance fade-out when the camera is nearer than <paramref name="begin"/> metres (to the object's centre).</summary>
    public static void FadeNearCamera(Node n, float begin, float margin)
    {
        if (n is GeometryInstance3D g && n is not GpuParticles3D && g.GetAabb().Size.Y > 2.5f)
        {
            g.VisibilityRangeBegin = begin + margin; g.VisibilityRangeBeginMargin = margin;
            g.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }
        foreach (var c in n.GetChildren()) FadeNearCamera(c, begin, margin);
    }

    private static void SetShadows(Node n, bool on)
    {
        if (n is GeometryInstance3D g && n is not GpuParticles3D)
            g.CastShadow = on ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        foreach (var c in n.GetChildren()) SetShadows(c, on);
    }

    private static bool IsLit(MapObject o) => o.LightRadius > 0 && !(o.State.TryGetValue("lit", out var v) && v == "false");

    // ------------------------------------------------------------------ placement

    private void PlaceObjects()
    {
        _objectRoot = new Node3D { Name = "Objects" };
        _view.AddChild(_objectRoot);
        bool stats = OS.GetEnvironment("DM_LAB_STATS") == "1";
        var tris = new Dictionary<string, int>();
        foreach (var o in _map.Objects)
        {
            if (_buildingHandled.Contains(o.Id)) continue;
            if (o.Flag("hidden") && o.Kind != "secret_door") continue;
            var art = _theme.ObjectFor(o.Kind);
            if (art == null)
            {
                GD.Print($"LevelBuilder: no art for object kind '{o.Kind}', using the generic prop.");
                art = new ObjectArt { Proc = "generic" };
            }
            int before = stats ? CountTris(_objectRoot) : 0;
            try { PlaceObject(o, art); }
            catch (Exception e) { GD.PushError($"LevelBuilder: object {o.Id} ({o.Kind}) failed: {e.Message}"); }
            if (stats) { int d = CountTris(_objectRoot) - before; tris[o.Kind] = tris.GetValueOrDefault(o.Kind) + d; }
        }
        if (stats) foreach (var kv in tris) GD.Print($"objtris {kv.Key} {kv.Value}");
    }

    /// <summary>
    /// Places one more object in a level that is already built (a revealed secret door, a dropped chest) without
    /// rebuilding anything else. The builder stays alive on its view for this; tiles must not have changed.
    /// </summary>
    internal Node3D? PlaceLater(MapObject o)
    {
        if (_objectRoot == null || !GodotObject.IsInstanceValid(_objectRoot)) return null;
        if (o.Flag("hidden") && o.Kind != "secret_door") return null;
        var art = _theme.ObjectFor(o.Kind) ?? new ObjectArt { Proc = "generic" };
        SetPlants();
        try { PlaceObject(o, art); }
        catch (Exception e) { GD.PushError($"LevelBuilder: object {o.Id} ({o.Kind}) failed: {e.Message}"); }
        return _view.ObjectNodes.GetValueOrDefault(o.Id);
    }

    private static int CountTris(Node n)
    {
        int t = 0;
        if (n is MeshInstance3D mi && mi.Mesh != null) t += mi.Mesh.GetFaces().Length / 3;
        foreach (var c in n.GetChildren()) t += CountTris(c);
        return t;
    }

    private readonly HashSet<string> _buildingHandled = new();
    private static readonly GridPos[] Dirs = GridPos.Orthogonal; // N, E, S, W

    /// <summary>Yaw (radians) so that a model's +Z front points away from a wall lying in direction <paramref name="dir"/>.</summary>
    private static float YawFacingAwayFrom(int dir) => dir switch { 0 => 0f, 1 => -Mathf.Pi / 2, 2 => Mathf.Pi, _ => Mathf.Pi / 2 };

    private void PlaceObject(MapObject o, ObjectArt art)
    {
        uint os = Hash.Str(o.Id) ^ _seed;
        if (art.Variants is { Count: > 0 }) art = PickVariant(art, os);
        bool swap = (o.Rot & 1) == 1;
        int fw = swap ? o.H : o.W, fh = swap ? o.W : o.H;
        float cx = (o.Pos.X + fw * 0.5f) * S, cz = (o.Pos.Y + fh * 0.5f) * S;
        float yaw = -Mathf.Pi / 2 * o.Rot + Mathf.DegToRad(art.Rot);
        yaw += art.RandomRot switch
        {
            "any" => Hash.F(os ^ 0x51) * Mathf.Tau,
            "quarter" => Mathf.Pi / 2 * (int)(Hash.F(os ^ 0x52) * 4),
            "small" => (Hash.F(os ^ 0x53) - 0.5f) * 0.42f,
            _ => 0f,
        };
        if (art.Jitter > 0)
        {
            cx += (Hash.F(os ^ 0x61) - 0.5f) * 2 * art.Jitter; cz += (Hash.F(os ^ 0x62) - 0.5f) * 2 * art.Jitter;
        }
        if (o.Kind is "bedroll" or "rug" or "blanket" && !WaterLike(o.Pos.X, o.Pos.Y))
        {
            // Longer than its cell or square on the water's edge, which the drawing rounds off: a step up the bank keeps it dry.
            var ashore = Vector2.Zero;
            for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) if ((dx | dy) != 0 && WaterLike(o.Pos.X + dx, o.Pos.Y + dy)) ashore -= new Vector2(dx, dy).Normalized();
            if (ashore.LengthSquared() > 0.05f) { ashore = ashore.Normalized() * 0.5f; cx += ashore.X; cz += ashore.Y; }
        }
        var holder = new Node3D { Name = $"{o.Kind}_{o.Id}" };
        holder.SetMeta("object_id", o.Id);
        holder.SetMeta("object_kind", o.Kind);
        if (o.Kind is "flowers" or "tall_grass" or "fern" or "herb_patch" or "bush" or "bramble" && _view.OnDeck(cx, cz, 0.3f)) return;   // nothing grows out of a bridge
        float gy = _view.GroundHeight(cx, cz);
        Vector4 cutSides = Vector4.Zero;
        bool cutFade = false;
        float cutScale = 1f;

        switch (art.Mount)
        {
            case "wall":
            {
                int dir = -1;
                for (int k = 0; k < 4 && dir < 0; k++)
                {
                    int d = (o.Rot + k) % 4;
                    if (IsSolid(o.Pos.X + Dirs[d].X, o.Pos.Y + Dirs[d].Y)) dir = d;
                }
                if (dir < 0) { holder.Position = new Vector3(cx, gy, cz); holder.Rotation = new Vector3(0, yaw, 0); break; }
                float wallFace = S - WallHalf - 0.02f;
                holder.Position = new Vector3(cx + Dirs[dir].X * wallFace, gy, cz + Dirs[dir].Y * wallFace);
                holder.Rotation = new Vector3(0, YawFacingAwayFrom(dir) + Mathf.DegToRad(art.Rot), 0);
                int wx = o.Pos.X + Dirs[dir].X, wy = o.Pos.Y + Dirs[dir].Y;
                if (In(wx, wy)) cutSides = WallSides(wx, wy);
                break;
            }
            case "in_wall":
            {
                // The object sits in a wall cell; show it on every side that faces open floor.
                var faces = new List<int>();
                for (int d = 0; d < 4; d++) if (IsOpen(o.Pos.X + Dirs[d].X, o.Pos.Y + Dirs[d].Y)) faces.Add(d);
                if (faces.Count == 0) return;
                holder.Position = new Vector3(cx, gy, cz);
                cutSides = WallSides(o.Pos.X, o.Pos.Y);
                foreach (int d in faces)
                {
                    var face = new Node3D { Name = "Face" + d };
                    face.Position = new Vector3(Dirs[d].X, 0, Dirs[d].Y) * (WallHalf + 0.015f);
                    face.Rotation = new Vector3(0, YawFacingAwayFrom((d + 2) % 4), 0);
                    holder.AddChild(face);
                    BuildVisual(o, art, face, os, null);
                }
                _objectRoot.AddChild(holder);
                _view.ObjectNodes[o.Id] = holder;
                _view.CutProps.Add(new LevelView.CutProp { Node = holder, Sides = cutSides, BaseY = holder.Position.Y, Fade = true, Hide = true });
                return;
            }
            case "water":
                holder.Position = new Vector3(cx, _view.HasWater && WaterLike(o.Pos.X, o.Pos.Y) ? _view.WaterLevel + 0.01f : gy, cz);
                holder.Rotation = new Vector3(0, yaw, 0);
                break;
            case "door":
            {
                holder.Position = new Vector3(cx, Mathf.Max(gy, 0f), cz);
                holder.Rotation = new Vector3(0, yaw, 0);
                for (int d = 0; d < 4; d++)
                {
                    int wx = o.Pos.X + Dirs[d].X, wy = o.Pos.Y + Dirs[d].Y;
                    if (!IsWall(wx, wy)) continue;
                    var s = WallSides(wx, wy);
                    cutSides = new Vector4(Mathf.Max(cutSides.X, s.X), Mathf.Max(cutSides.Y, s.Y), Mathf.Max(cutSides.Z, s.Z), Mathf.Max(cutSides.W, s.W));
                }
                cutFade = true;
                break;
            }
            default:
                holder.Position = new Vector3(cx, gy, cz);
                holder.Rotation = new Vector3(0, yaw, 0);
                break;
        }

        var fires = new List<(Vector3 Pos, float Size, string Fx)>();
        BuildVisual(o, art, holder, os, fires);
        if (o.Flag("broken")) Wreck(o, holder, os);
        _objectRoot.AddChild(holder);
        _view.ObjectNodes[o.Id] = holder;

        bool ruin = _theme.Family == "outdoor" && _theme.Terrain.WallAs == "ruin";   // its walls make way round the party: what hangs on them goes too
        if (cutSides != Vector4.Zero && (ruin || _theme.Family != "outdoor"))
            _view.CutProps.Add(new LevelView.CutProp { Node = holder, Sides = cutSides, BaseY = holder.Position.Y, Fade = cutFade || ruin, Hide = ruin, CutScale = cutScale });

        if (IsLit(o)) AddLight(o, art, holder, fires, os);
        if (art.Mount == "door" && o.Flag("open"))
            if (holder.FindChild("Leaf", true, false) is Node3D leaf) leaf.Rotation = new Vector3(0, Mathf.DegToRad(-105f), 0);
    }

    private static ObjectArt PickVariant(ObjectArt art, uint seed)
    {
        var v = art.Variants![(int)(Hash.U(seed ^ 0x77) % (uint)art.Variants.Count)];
        // Variants inherit placement fields they do not set.
        return new ObjectArt
        {
            Scene = v.Scene, Proc = v.Proc, Arg = v.Arg ?? art.Arg, Scale = v.Scale * art.Scale, ScaleRange = v.ScaleRange ?? art.ScaleRange,
            Offset = v.Offset ?? art.Offset, Rot = v.Rot + art.Rot, RandomRot = v.RandomRot != "none" ? v.RandomRot : art.RandomRot,
            Parts = v.Parts ?? art.Parts, Ground = v.Ground && art.Ground, Mount = v.Mount != "floor" ? v.Mount : art.Mount,
            Fire = v.Fire ?? art.Fire, Fx = v.Fx != "fire" ? v.Fx : art.Fx, Foliage = v.Foliage || art.Foliage, Tint = v.Tint ?? art.Tint,
            Shadow = v.Shadow && art.Shadow, Jitter = Mathf.Max(v.Jitter, art.Jitter),
        };
    }

    /// <summary>Instantiates the art (kit scene or procedural prop, plus parts) under <paramref name="parent"/>.</summary>
    private void BuildVisual(MapObject o, ObjectArt art, Node3D parent, uint os, List<(Vector3, float, string)>? fires, Transform3D? fireXf = null)
    {
        float scale = art.Scale;
        if (art.ScaleRange is { Length: 2 }) scale *= Mathf.Lerp(art.ScaleRange[0], art.ScaleRange[1], Hash.F(os ^ 0x91));
        var offset = art.Offset is { Length: 3 } ? new Vector3(art.Offset[0], art.Offset[1], art.Offset[2]) : Vector3.Zero;
        Node3D? visual = null;
        var fxf = fireXf ?? Transform3D.Identity;
        if (!string.IsNullOrEmpty(art.Scene))
        {
            visual = InstanceKit(art.Scene!, scale, art.Ground, art.Foliage, art.Tint ?? (art.Scene!.StartsWith("props/", StringComparison.Ordinal) && !art.Foliage ? _theme.Env.PropTint : null));
            if (visual != null) visual.Position += offset;
        }
        else if (!string.IsNullOrEmpty(art.Proc))
        {
            var pb = new PropBuilder(os, o.W * S, o.H * S, _q) { Object = o, Arg = art.Arg ?? (o.Kind is "window" or "arrow_slit" && _map.Ambience.TimeOfDay == "night" ? "night" : null), Theme = _theme, Indoor = !_map.Ambience.Outdoors };
            ProcProps.Build(art.Proc!, pb);
            visual = pb.Finish(art.Proc!);
            visual.Scale = Vector3.One * scale;
            visual.Position = offset;
            if (fires != null)
                foreach (var f in pb.Fires) fires.Add((fxf * (offset + f.Pos * scale), f.Size * scale, f.Fx));
        }
        if (visual != null)
        {
            // Tall outdoor things (trees, tents) dissolve when the camera gets close instead of filling the screen.
            if (_theme.Family == "outdoor" && !string.IsNullOrEmpty(art.Scene) && art.Scene!.StartsWith("nature/") && art.Foliage && art.Variants == null)
                FadeNearCamera(visual, 5.5f, 4f);
            if (!art.Shadow || (IsLit(o) && art.Fx != "none")) SetShadows(visual, false);
            parent.AddChild(visual);
        }
        if (art.Fire is { Length: >= 3 } && fires != null)
            fires.Add((fxf * new Vector3(art.Fire[0], art.Fire[1], art.Fire[2]), art.Fire.Length > 3 ? art.Fire[3] : 1f, art.Fx));
        if (art.Parts != null)
        {
            int i = 0;
            foreach (var part in art.Parts)
            {
                var sub = new Node3D { Name = "Part" + i };
                sub.Rotation = new Vector3(0, Mathf.DegToRad(part.Rot) + (part.RandomRot == "any" ? Hash.F(os ^ (uint)(0xA0 + i)) * Mathf.Tau : 0f), 0);
                parent.AddChild(sub);
                var p2 = new ObjectArt
                {
                    Scene = part.Scene, Proc = part.Proc, Arg = part.Arg, Scale = part.Scale, ScaleRange = part.ScaleRange, Offset = part.Offset,
                    Ground = part.Ground, Foliage = part.Foliage, Tint = part.Tint, Shadow = part.Shadow, Fire = part.Fire, Fx = part.Fx,
                };
                BuildVisual(o, p2, sub, os ^ (uint)(i * 7919 + 13), fires, fxf * sub.Transform);
                i++;
            }
        }
    }

    /// <summary>What the story has broken looks it: posts lie on the ground, the rest lies askew. Tents, doors and stone have broken shapes of their own.</summary>
    private static void Wreck(MapObject o, Node3D holder, uint os)
    {
        if (o.Kind.Contains("tent") || o.Kind.Contains("door") || o.Kind.Contains("gate") || o.Kind.Contains("bridge") || o.Kind.Contains("pillar") || o.Kind.Contains("statue") || o.Kind.Contains("window")) return;
        var pivot = new Node3D { Name = "Wreck" };
        foreach (var child in holder.GetChildren()) { holder.RemoveChild(child); pivot.AddChild(child); }
        holder.AddChild(pivot);
        float side = Hash.F(os ^ 0x5eed) < 0.5f ? -1f : 1f;
        bool post = o.Kind is "sign" or "signpost" or "notice_board" or "lamp_post" or "hitching_post" or "ladder" or "banner" or "candelabra" or "torch_stand" or "scarecrow" or "weapon_rack" or "bookshelf" or "wardrobe" or "shelf";
        pivot.Rotation = new Vector3(Mathf.DegToRad(post ? 82f * side : 9f * side), 0, Mathf.DegToRad(post ? 6f : 15f * side));
        pivot.Position = new Vector3(0, post ? 0.12f : -0.1f, 0);
    }

    public static Node3D? InstanceKit(string path, float scale, bool ground, bool foliage, string? tint)
    {
        var ps = KitScene(path);
        if (ps == null) return null;
        var n = ps.Instantiate<Node3D>();
        var box = KitBounds(path, n);
        n.Scale = Vector3.One * scale;
        n.Position = ground ? new Vector3(0, -box.Position.Y * scale, 0) : Vector3.Zero;
        if (foliage) ApplyFoliage(n, box.Size.Y, tint != null ? MaterialLibrary.ParseColor(tint, Colors.White) : null, box.Size.Y < 1.6f);
        else if (box.Size.Y > 2.5f && path.Contains("Tree", StringComparison.Ordinal)) ApplyTrunk(n, tint != null ? MaterialLibrary.ParseColor(tint, Colors.White) : null);
        else if (!string.IsNullOrEmpty(tint)) ApplyTint(n, tint!);
        return n;
    }

    // ------------------------------------------------------------------ lights

    private void AddLight(MapObject o, ObjectArt art, Node3D holder, List<(Vector3 Pos, float Size, string Fx)> fires, uint os)
    {
        string fx = fires.Count > 0 ? fires[0].Fx : art.Fx == "fire" ? "glow" : art.Fx;
        Color color = MaterialLibrary.ParseColor(o.LightColor, fx == "fire" || fx == "candle" ? new Color(1f, 0.6f, 0.28f) : new Color(0.55f, 0.75f, 1f));
        bool fiery = fx is "fire" or "candle";
        bool daylight = _map.Ambience.Outdoors && _map.Ambience.TimeOfDay is "day" or "dawn";
        if (daylight && !fiery && !o.Tags.Contains("magic") && o.Kind is "lamp_post" or "lantern") return; // street lamps are out by day
        // Map light colours for fire are a saturated orange; pull them towards warm white so lit stone keeps its own colour.
        if (fiery) color = color.Lerp(new Color(1f, 0.76f, 0.48f), 0.55f);
        Vector3 centre = new(0, 1.1f, 0);
        float size = 1f;
        if (fires.Count > 0)
        {
            centre = Vector3.Zero; size = 0;
            foreach (var f in fires) { centre += f.Pos; size = Mathf.Max(size, f.Size); }
            centre /= fires.Count;
        }
        float brightM = o.LightRadius / 5f * S;
        bool flame = fx is "fire" or "candle";
        var lightPos = centre + new Vector3(0, flame ? 0.22f * size + 0.1f : 0.7f, art.Mount == "wall" ? 0.16f : 0f);
        var light = new OmniLight3D
        {
            Name = "Light", Position = lightPos, LightColor = color,
            OmniRange = Mathf.Clamp(brightM * 1.75f, 3f, 26f), OmniAttenuation = 1.15f,
            LightEnergy = 1f, LightSpecular = LightEnergyScale < 1f ? 0.2f : _view.HasWater ? 0.3f : 0.7f,   // no white blobs on a daylit floor
            LightSize = _q.OmniLightSize,
            ShadowEnabled = false, ShadowBias = 0.06f, ShadowNormalBias = 1.2f, ShadowBlur = 1.6f,
            LightVolumetricFogEnergy = 2.6f, OmniShadowMode = OmniLight3D.ShadowMode.Cube,
            DistanceFadeEnabled = true, DistanceFadeBegin = 70f, DistanceFadeLength = 20f, DistanceFadeShadow = 45f,
        };
        float energy = (flame ? 2.6f : 2.0f) * Mathf.Clamp(brightM / 8f, 0.45f, 1.8f) * LightEnergyScale * (daylight && flame ? 0.4f : 1f);
        light.LightEnergy = energy;
        holder.AddChild(light);
        var fxRoot = new Node3D { Name = "Fx" };
        holder.AddChild(fxRoot);
        int k = 0;
        foreach (var f in fires)
        {
            Node3D? node = f.Fx switch
            {
                "fire" => Fx.Flame(f.Size, color.Lerp(new Color(1f, 0.55f, 0.2f), 0.5f), _q, Hash.F(os ^ (uint)k) * 10f, smoke: f.Size >= 0.6f, glare: daylight ? 0.24f : 1f),   // by day a fire is orange, not a white hole
               
                "candle" => Fx.Flame(f.Size, color.Lerp(new Color(1f, 0.7f, 0.3f), 0.5f), _q, Hash.F(os ^ (uint)k) * 10f, smoke: false),
                "magic" => Fx.Motes(0.5f * f.Size, 1.4f * f.Size, color, _q, 16, Hash.F(os ^ (uint)k) * 10f),
                _ => null,
            };
            if (node != null) { node.Position = f.Pos; fxRoot.AddChild(node); }
            k++;
        }
        _view.Lights.Add(new LevelView.LevelLight
        {
            ObjectId = o.Id, Light = light, Fx = fxRoot, Energy = energy, Flicker = flame, Phase = Hash.F(os ^ 0xF1) * 100f,
            BasePos = lightPos, WantsShadow = o.LightRadius >= 10 && fx != "candle" && !daylight,
        });
    }

    /// <summary>Global multiplier on torch/omni energy, tuned against the tonemapper.</summary>
    public static float LightEnergyScale = 1f;
}
