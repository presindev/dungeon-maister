using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using DmGame.Render;

namespace DmGame.World;

/// <summary>A PBR texture set from <c>assets/kits/pbr/&lt;key&gt;</c>: albedo, OpenGL normal, ORM (R AO, G roughness, B height).</summary>
public sealed record PbrSet(string Key, Texture2D Albedo, Texture2D Normal, Texture2D Orm);

/// <summary>
/// Loads PBR sets and shaders and hands out materials. Prop materials are cached and shared; level surface
/// materials are created per level because they carry per-level parameters (water map, cutaway).
/// </summary>
public static class MaterialLibrary
{
    private static readonly Dictionary<string, PbrSet> Sets = new();
    private static readonly Dictionary<string, Shader> Shaders = new();
    private static readonly Dictionary<string, Material> Props = new();

    public static PbrSet Pbr(string key)
    {
        if (Sets.TryGetValue(key, out var s)) return s;
        string dir = $"res://assets/kits/pbr/{key}/";
        if (!ResourceLoader.Exists(dir + "albedo.jpg"))
        {
            GD.PushWarning($"MaterialLibrary: unknown PBR set '{key}', using 'rock'.");
            s = key == "rock" ? throw new InvalidOperationException("PBR set 'rock' is missing") : Pbr("rock");
        }
        else s = new PbrSet(key, GD.Load<Texture2D>(dir + "albedo.jpg"), GD.Load<Texture2D>(dir + "normal.jpg"), GD.Load<Texture2D>(dir + "orm.jpg"));
        Sets[key] = s;
        return s;
    }

    public static Shader Shader(string name)
    {
        if (Shaders.TryGetValue(name, out var s)) return s;
        s = GD.Load<Shader>($"res://shaders/{name}.gdshader");
        Shaders[name] = s;
        return s;
    }

    public static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try { return new Color(hex); } catch { return fallback; }
    }

    /// <summary>A level surface material (floors, walls, cave rock) on <c>surface.gdshader</c>.</summary>
    public static ShaderMaterial Surface(SurfaceArt art)
    {
        var m = new ShaderMaterial { Shader = Shader("surface") };
        var a = Pbr(art.A);
        m.SetShaderParameter("albedo_a", a.Albedo);
        m.SetShaderParameter("normal_a", a.Normal);
        m.SetShaderParameter("orm_a", a.Orm);
        var b = Pbr(string.IsNullOrEmpty(art.B) ? art.A : art.B!);
        m.SetShaderParameter("albedo_b", b.Albedo);
        m.SetShaderParameter("normal_b", b.Normal);
        m.SetShaderParameter("orm_b", b.Orm);
        m.SetShaderParameter("noise_tex", ProcTextures.Noise);
        m.SetShaderParameter("scale_a", 1f / Mathf.Max(art.Scale, 0.1f));
        m.SetShaderParameter("scale_b", 1f / Mathf.Max(art.BScale, 0.1f));
        m.SetShaderParameter("tint_a", ParseColor(art.Tint, Colors.White));
        m.SetShaderParameter("tint_b", ParseColor(art.BTint, Colors.White));
        m.SetShaderParameter("normal_strength", art.Normal);
        m.SetShaderParameter("rough_mul", art.Rough);
        m.SetShaderParameter("blend_amount", string.IsNullOrEmpty(art.B) ? 0f : art.Blend);
        m.SetShaderParameter("blend_scale", art.BlendScale);
        m.SetShaderParameter("blend_up", art.BlendUp);
        m.SetShaderParameter("blend_low", art.BlendLow);
        m.SetShaderParameter("wet", art.Wet);
        m.SetShaderParameter("macro_var", art.Macro);
        if (art.Glow > 0)
        {
            m.SetShaderParameter("emission_tint", ParseColor(art.GlowTint, Colors.White));
            m.SetShaderParameter("emission_energy", art.Glow);
        }
        return m;
    }

    // key -> (pbr set, tint, metres per tile, roughness multiplier, metallic)
    private static readonly Dictionary<string, (string Set, string Tint, float Tile, float Rough, float Metal)> PropDefs = new()
    {
        ["snow"] = ("snow", "#ccd2dc", 2.0f, 0.85f, 0f),
        ["stone"] = ("blocks", "#b9b4ac", 2.2f, 1f, 0f),
        ["stone_dark"] = ("rock", "#8d8c92", 2.0f, 1f, 0f),
        ["stone_smooth"] = ("sandstone_tiles", "#a9a59d", 3.0f, 0.9f, 0f),
        ["marble"] = ("plaster", "#e2ddd2", 2.5f, 0.45f, 0f),
        ["rock"] = ("rock", "#c8c3bb", 2.5f, 1f, 0f),
        ["rock_mossy"] = ("rock_strata", "#a2a58f", 2.5f, 1f, 0f),
        ["menhir"] = ("rock_blue", "#fff6e6", 1.8f, 1f, 0f),
        ["rock_wet"] = ("rock_face", "#a09a94", 2.2f, 0.6f, 0f),
        ["brick"] = ("red_brick", "#b09a8c", 1.6f, 1f, 0f),
        ["wood"] = ("wood", "#a98d6c", 1.6f, 1f, 0f),
        ["wood_dark"] = ("planks_dark", "#8a7a6a", 1.6f, 0.95f, 0f),
        ["wood_old"] = ("planks_old", "#a39683", 1.8f, 1f, 0f),
        ["planks"] = ("planks", "#b59873", 1.6f, 0.95f, 0f),
        ["bark"] = ("bark", "#8c7960", 1.2f, 1f, 0f),
        ["iron"] = ("metal", "#5a5b60", 1.2f, 0.75f, 0.85f),
        ["iron_dark"] = ("metal", "#34353a", 1.2f, 0.8f, 0.8f),
        ["rust"] = ("metal", "#8a5a3c", 1.0f, 1f, 0.5f),
        ["gold"] = ("metal", "#ffc65a", 1.2f, 0.45f, 1f),
        ["bone"] = ("plaster", "#d9cfb4", 1.5f, 0.75f, 0f),
        ["plaster"] = ("plaster", "#d8cdb8", 2.5f, 1f, 0f),
        ["thatch"] = ("thatch", "#c2a66a", 2.2f, 1f, 0f),
        ["slate"] = ("roof_slate", "#8f9199", 2.5f, 1f, 0f),
        ["canvas"] = ("fabric", "#cdbf9f", 0.6f, 1f, 0f),
        ["cloth_red"] = ("fabric", "#8e2a24", 0.5f, 1f, 0f),
        ["cloth_blue"] = ("fabric", "#2f4a7c", 0.5f, 1f, 0f),
        ["cloth_green"] = ("fabric", "#3f6a3a", 0.5f, 1f, 0f),
        ["cloth_purple"] = ("fabric", "#5a2f6e", 0.5f, 1f, 0f),
        ["cloth_dark"] = ("fabric", "#3a332e", 0.5f, 1f, 0f),
        ["fur"] = ("fabric", "#7a6248", 0.3f, 1f, 0f),
        ["leather"] = ("fabric", "#6a4630", 0.4f, 0.8f, 0f),
        ["straw"] = ("thatch", "#d8c070", 1.2f, 1f, 0f),
        ["dirt"] = ("dirt", "#8a7458", 2f, 1f, 0f),
        ["moss"] = ("moss", "#7c8f55", 1.5f, 1f, 0f),
        ["ash"] = ("dirt_dark", "#4a4744", 1.5f, 1f, 0f),
        ["coal"] = ("rock_dark", "#2c2a2a", 0.8f, 0.9f, 0f),
    };

    /// <summary>
    /// A shared prop material. Keys: a name from the table above, <c>glow:#rrggbb:energy</c>, <c>crystal:#rrggbb</c>,
    /// <c>wax</c>, <c>glass</c>, or <c>tint:&lt;name&gt;:#rrggbb</c> to recolour a base.
    /// </summary>
    public static Material Prop(string key)
    {
        if (Props.TryGetValue(key, out var cached)) return cached;
        Material mat;
        var parts = key.Split(':');
        if (parts[0] == "glow")
        {
            var c = ParseColor(parts.Length > 1 ? parts[1] : null, Colors.White);
            float e = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 3f;
            mat = new StandardMaterial3D { AlbedoColor = c * 0.6f, EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = e, Roughness = 0.5f };
        }
        else if (parts[0] == "crystal")
        {
            var c = ParseColor(parts.Length > 1 ? parts[1] : null, new Color(0.5f, 0.8f, 1f));
            float e = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 1.6f;
            mat = new StandardMaterial3D
            {
                AlbedoColor = c * 0.55f, Roughness = 0.12f, Metallic = 0.0f, MetallicSpecular = 0.9f,
                EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = e,
                RimEnabled = true, Rim = 0.9f, RimTint = 0.4f,
                SubsurfScatterEnabled = true, SubsurfScatterStrength = 0.6f,
                SubsurfScatterTransmittanceEnabled = true, SubsurfScatterTransmittanceColor = c, SubsurfScatterTransmittanceDepth = 0.6f,
            };
        }
        else if (parts[0] == "wax")
        {
            mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(0.93f, 0.88f, 0.74f), Roughness = 0.45f,
                SubsurfScatterEnabled = true, SubsurfScatterStrength = 0.9f,
                SubsurfScatterTransmittanceEnabled = true, SubsurfScatterTransmittanceColor = new Color(1f, 0.6f, 0.3f),
                SubsurfScatterTransmittanceDepth = 0.25f, SubsurfScatterTransmittanceBoost = 0.4f,
                EmissionEnabled = true, Emission = new Color(1f, 0.55f, 0.2f), EmissionEnergyMultiplier = 0.12f,
            };
        }
        else if (parts[0] == "shroom")
        {
            var c = ParseColor(parts.Length > 1 ? parts[1] : null, new Color(0.3f, 1f, 0.8f));
            float e = parts.Length > 2 ? float.Parse(parts[2], CultureInfo.InvariantCulture) : 2.2f;
            mat = new StandardMaterial3D
            {
                AlbedoColor = c * 0.3f, Roughness = 0.55f,
                SubsurfScatterEnabled = true, SubsurfScatterStrength = 0.8f,
                SubsurfScatterTransmittanceEnabled = true, SubsurfScatterTransmittanceColor = c, SubsurfScatterTransmittanceDepth = 0.4f,
                EmissionEnabled = true, Emission = c, EmissionEnergyMultiplier = e,
                RimEnabled = true, Rim = 0.6f, RimTint = 0.7f,
            };
        }
        else if (parts[0] == "glass")
        {
            var c = ParseColor(parts.Length > 1 ? parts[1] : null, new Color(0.7f, 0.85f, 0.9f));
            mat = new StandardMaterial3D
            {
                AlbedoColor = new Color(c.R, c.G, c.B, 0.35f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                Roughness = 0.08f, MetallicSpecular = 0.8f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            };
        }
        else if (parts[0] == "grain" && parts.Length >= 3)
        {
            // timber whose grain follows the mesh's own UV (V along the piece) and not the axes of the world
            var b = (StandardMaterial3D)Prop(parts[1]).Duplicate();
            b.AlbedoColor = ParseColor(parts[2], Colors.White);
            b.Uv1Triplanar = false; b.Uv1WorldTriplanar = false; b.Uv1Scale = Vector3.One; b.NormalEnabled = false; b.AOEnabled = false;
            mat = b;
        }
        else if (parts[0] == "tint" && parts.Length >= 3)
        {
            var b = (StandardMaterial3D)Prop(parts[1]).Duplicate();
            b.AlbedoColor = ParseColor(parts[2], Colors.White);
            mat = b;
        }
        else
        {
            if (!PropDefs.TryGetValue(parts[0], out var def)) def = PropDefs["stone"];
            var set = Pbr(def.Set);
            float s = 1f / def.Tile;
            mat = new StandardMaterial3D
            {
                AlbedoTexture = set.Albedo, AlbedoColor = ParseColor(def.Tint, Colors.White),
                NormalEnabled = true, NormalTexture = set.Normal, NormalScale = 0.9f,
                OrmTexture = null,
                RoughnessTexture = set.Orm, RoughnessTextureChannel = BaseMaterial3D.TextureChannel.Green, Roughness = def.Rough,
                AOEnabled = true, AOTexture = set.Orm, AOTextureChannel = BaseMaterial3D.TextureChannel.Red, AOLightAffect = 0.3f,
                Metallic = def.Metal, MetallicSpecular = 0.5f,
                Uv1Triplanar = true, Uv1WorldTriplanar = false, Uv1Scale = new Vector3(s, s, s), Uv1TriplanarSharpness = 4f,
                TextureFilter = BaseMaterial3D.TextureFilterEnum.LinearWithMipmapsAnisotropic,
                VertexColorUseAsAlbedo = true,
            };
        }
        Props[key] = mat;
        return mat;
    }
}
