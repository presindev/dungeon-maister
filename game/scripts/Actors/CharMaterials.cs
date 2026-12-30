using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>Shared shader/material helpers for everything character-like. Materials are cached by key so
/// actors with the same palette share them; per-actor state travels in instance shader parameters.</summary>
public static class CharMaterials
{
    public const string SurfaceShaderPath = "res://shaders/character_surface.gdshader";
    public const string GhostShaderPath = "res://shaders/character_ghost.gdshader";
    static Shader? _surface, _ghost;
    static readonly Dictionary<string, ShaderMaterial> Cache = new();

    public const string SceneRimParam = "actor_scene_rim";
    static bool _globals;
    static Color _sceneRim = new(0.62f, 0.72f, 0.95f, 0.5f);

    /// <summary>Scene rim light for every actor: rgb colour, alpha strength. Default is a faint cool edge.</summary>
    public static Color SceneRim
    {
        get => _sceneRim;
        set { _sceneRim = value; EnsureGlobals(); RenderingServer.GlobalShaderParameterSet(SceneRimParam, value); }
    }

    /// <summary>Registers the global shader parameters the character shaders read (must precede shader load).</summary>
    public static void EnsureGlobals()
    {
        if (_globals) return;
        _globals = true;
        // (GlobalShaderParameterGetList is editor-only and logs an error in the game; the project setting says the same.)
        bool has = ProjectSettings.HasSetting("shader_globals/" + SceneRimParam);
        if (!has) RenderingServer.GlobalShaderParameterAdd(SceneRimParam, RenderingServer.GlobalShaderParameterType.Color, _sceneRim);
    }

    public static Shader Surface { get { EnsureGlobals(); return _surface ??= GD.Load<Shader>(SurfaceShaderPath); } }

    /// <summary>Material for <see cref="Sculpt"/> meshes: vertex-painted, optional fur streaks or worn bone.</summary>
    public static ShaderMaterial Painted(float roughness = 0.8f, float fuzz = 0f, float fur = 0f, float boneWear = 0f, float glow = 3f, float grime = 0f, float furScale = 60f)
    {
        string key = $"paint|{roughness:0.00}|{fuzz:0.00}|{fur:0.00}|{boneWear:0.00}|{glow:0.0}|{grime:0.00}|{furScale:0.0}";
        return Cached(key, () =>
        {
            var m = NewSurface();
            m.SetShaderParameter("vertex_paint", true);
            m.SetShaderParameter("roughness", roughness);
            m.SetShaderParameter("fuzz", fuzz);
            m.SetShaderParameter("fur", fur);
            m.SetShaderParameter("fur_scale", furScale);
            m.SetShaderParameter("bone_wear", boneWear);
            m.SetShaderParameter("paint_glow", glow);
            m.SetShaderParameter("grime", grime);
            return m;
        });
    }
    public static Shader Ghost => _ghost ??= GD.Load<Shader>(GhostShaderPath);

    public static ShaderMaterial Cached(string key, System.Func<ShaderMaterial> make)
    {
        if (Cache.TryGetValue(key, out var m) && GodotObject.IsInstanceValid(m)) return m;
        m = make();
        Cache[key] = m;
        return m;
    }

    public static ShaderMaterial NewSurface() => new() { Shader = Surface };

    /// <summary>Plain coloured surface (procedural add-ons, flat-colour legacy models).</summary>
    public static ShaderMaterial Flat(Color c, float roughness = 0.8f, float metallic = 0f, float fuzz = 0f, Color? emission = null, float emissionEnergy = 0f)
    {
        string key = $"flat|{c.ToHtml()}|{roughness:0.00}|{metallic:0.00}|{fuzz:0.00}|{emission?.ToHtml()}|{emissionEnergy:0.00}";
        return Cached(key, () =>
        {
            var m = NewSurface();
            m.SetShaderParameter("base_color", c);
            m.SetShaderParameter("roughness", roughness);
            m.SetShaderParameter("metallic", metallic);
            m.SetShaderParameter("fuzz", fuzz);
            if (emission.HasValue) { m.SetShaderParameter("emission_color", emission.Value); m.SetShaderParameter("emission_energy", emissionEnergy); }
            return m;
        });
    }

    /// <summary>Hanging cloth from <c>SkinnedCloth</c> (UV in metres, UV2 = fall and fold): threads, wear, shaded folds, a dirty hem.</summary>
    public static ShaderMaterial Woven(Color c, float roughness, float fuzz, float weave) => Cached($"woven|{c.ToHtml()}|{roughness:0.00}|{fuzz:0.00}|{weave:0.00}", () =>
    {
        var m = NewSurface();
        m.SetShaderParameter("base_color", c);
        m.SetShaderParameter("roughness", roughness);
        m.SetShaderParameter("fuzz", fuzz);
        m.SetShaderParameter("cloth_weave", weave);
        return m;
    });

    /// <summary>Copies textures and factors of an imported glTF material into a character surface material.</summary>
    public static ShaderMaterial FromStandard(Material? src, string keyExtra = "", System.Action<ShaderMaterial>? tweak = null)
    {
        string key = $"std|{src?.GetInstanceId()}|{keyExtra}";
        return Cached(key, () =>
        {
            var m = NewSurface();
            if (src is BaseMaterial3D b)
            {
                if (b.AlbedoTexture != null) m.SetShaderParameter("albedo_tex", b.AlbedoTexture);
                m.SetShaderParameter("base_color", b.AlbedoColor);
                if (b.NormalEnabled && b.NormalTexture != null) m.SetShaderParameter("normal_tex", b.NormalTexture);
                m.SetShaderParameter("roughness", b.Roughness);
                m.SetShaderParameter("metallic", b.Metallic);
                if (b.RoughnessTexture != null)
                {
                    m.SetShaderParameter("orm_tex", b.RoughnessTexture);
                    m.SetShaderParameter("orm_mode", b.MetallicTexture != null && b.Metallic > 0.01f ? 1 : 2);
                }
                if (b.EmissionEnabled) { m.SetShaderParameter("emission_color", b.Emission); m.SetShaderParameter("emission_energy", b.EmissionEnergyMultiplier); }
            }
            tweak?.Invoke(m);
            return m;
        });
    }

    public static ShaderMaterial GhostMaterial(Color body, Color edge, float alpha = 0.55f, float energy = 2.5f, Texture2D? albedo = null, float textureMix = 0f, float wobble = 0f)
    {
        string key = $"ghost|{body.ToHtml()}|{edge.ToHtml()}|{alpha:0.00}|{energy:0.00}|{albedo?.GetInstanceId()}|{textureMix:0.00}|{wobble:0.000}";
        return Cached(key, () =>
        {
            var m = new ShaderMaterial { Shader = Ghost };
            m.SetShaderParameter("body_color", body);
            m.SetShaderParameter("edge_color", edge);
            m.SetShaderParameter("body_alpha", alpha);
            m.SetShaderParameter("edge_energy", energy);
            m.SetShaderParameter("texture_mix", textureMix);
            m.SetShaderParameter("wobble", wobble);
            if (albedo != null) m.SetShaderParameter("albedo_tex", albedo);
            return m;
        });
    }

    /// <summary>A ghost twin of any surface material (keeps the albedo texture) — used for invisibility/stealth.</summary>
    public static ShaderMaterial GhostTwin(Material? src, Color edge, float alpha, float textureMix)
    {
        Texture2D? tex = null;
        if (src is ShaderMaterial sm) tex = sm.GetShaderParameter("albedo_tex").As<Texture2D>();
        else if (src is BaseMaterial3D b) tex = b.AlbedoTexture;
        return GhostMaterial(new Color(0.05f, 0.06f, 0.09f), edge, alpha, 1.6f, tex, textureMix);
    }

    public static void ForEachMesh(Node root, System.Action<MeshInstance3D> f)
    {
        if (root is MeshInstance3D mi) f(mi);
        foreach (var c in root.GetChildren()) ForEachMesh(c, f);
    }

    /// <summary>Replaces every surface material under <paramref name="root"/> with a character surface material.</summary>
    public static void ConvertAll(Node root, string keyExtra = "", System.Action<ShaderMaterial, Material?>? tweak = null)
    {
        ForEachMesh(root, mi =>
        {
            if (mi.Mesh == null) return;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var src = mi.GetActiveMaterial(s);
                if (src is ShaderMaterial) continue;
                mi.SetSurfaceOverrideMaterial(s, FromStandard(src, keyExtra, tweak == null ? null : m => tweak(m, src)));
            }
        });
    }
}
