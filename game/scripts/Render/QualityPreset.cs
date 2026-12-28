using Godot;

namespace DmGame.Render;

/// <summary>
/// One column of the quality table (see docs/research/tech-stack.md §3.15, corrected by measurement in game/README.md).
/// <see cref="ApplyTo"/> sets the viewport- and server-level knobs; <see cref="EnvironmentDirector"/> and
/// <c>LevelBuilder</c> read the rest when they build lights, water and particles. Switchable at runtime.
/// </summary>
public sealed class QualityPreset
{
    public string Name = "High";
    // Resolution / AA
    public Viewport.Scaling3DModeEnum ScalingMode = Viewport.Scaling3DModeEnum.Bilinear;
    public float Scale = 1f;
    public Viewport.Msaa Msaa = Viewport.Msaa.Disabled;
    public Viewport.ScreenSpaceAAEnum ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Smaa;
    public bool Taa;
    // Shadows
    public int DirectionalShadowSize = 4096;
    public DirectionalLight3D.ShadowMode DirectionalMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
    public float DirectionalMaxDistance = 70f;
    public RenderingServer.ShadowQuality SoftShadowQuality = RenderingServer.ShadowQuality.SoftMedium;
    /// <summary>Sun angular size in degrees; &gt; 0 turns on PCSS contact-hardening penumbrae.</summary>
    public float SunAngularSize = 0.8f;
    public float ShadowBlur = 1f;
    public int PositionalAtlasSize = 4096;
    /// <summary>How many torch/omni lights nearest the focus point cast shadows.</summary>
    public int ShadowedLights = 8;
    /// <summary>Omni light source size (PCSS for torches); 0 = off.</summary>
    public float OmniLightSize = 0.12f;
    // Ambient occlusion and GI
    public bool Ssao = true;
    public RenderingServer.EnvironmentSsaoQuality SsaoQuality = RenderingServer.EnvironmentSsaoQuality.Medium;
    public bool Ssil = true;
    public bool Sdfgi;
    // Reflections
    public bool Ssr = true;
    public int SsrSteps = 28;
    public bool PlanarReflection = true;
    public float PlanarScale = 0.4f;
    // Fog
    public bool VolumetricFog = true;
    public int FogVolumeSize = 64;
    public int FogVolumeDepth = 64;
    public bool FogVolumes = true;
    // Post
    public bool Glow = true;
    public bool GlowBicubic = true;
    public RenderingServer.SubSurfaceScatteringQuality Sss = RenderingServer.SubSurfaceScatteringQuality.Medium;
    public bool DepthOfField = true;
    // Content
    public bool Caustics = true;
    public float ParticleRatio = 1f;
    /// <summary>Multiplier on cosmetic scatter (grass tufts, pebbles, backdrop trees).</summary>
    public float ScatterDensity = 1f;
    /// <summary>Distance in metres beyond which grass, flowers and pebbles are not drawn.</summary>
    public float ScatterDistance = 75f;
    /// <summary>Terrain subdivisions per cell (4 = 0.5 m).</summary>
    public int TerrainResolution = 4;

    public static QualityPreset High => new();

    public static QualityPreset Medium => new()
    {
        Name = "Medium",
        ScalingMode = Viewport.Scaling3DModeEnum.MetalfxSpatial, Scale = 0.77f,
        ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Smaa,
        DirectionalShadowSize = 2048, DirectionalMode = DirectionalLight3D.ShadowMode.Parallel2Splits, DirectionalMaxDistance = 70f,
        SoftShadowQuality = RenderingServer.ShadowQuality.SoftLow, SunAngularSize = 0f, ShadowBlur = 1.5f,
        PositionalAtlasSize = 2048, ShadowedLights = 4, OmniLightSize = 0f,
        SsaoQuality = RenderingServer.EnvironmentSsaoQuality.Low, Ssil = false, Sdfgi = false,
        Ssr = false, PlanarReflection = false,
        FogVolumeSize = 48, FogVolumeDepth = 48,
        Sss = RenderingServer.SubSurfaceScatteringQuality.Low, DepthOfField = false,
        ParticleRatio = 0.6f, ScatterDensity = 0.7f,
    };

    public static QualityPreset Low => new()
    {
        Name = "Low",
        ScalingMode = Viewport.Scaling3DModeEnum.Bilinear, Scale = 0.6f,
        ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa,
        DirectionalShadowSize = 2048, DirectionalMode = DirectionalLight3D.ShadowMode.Orthogonal, DirectionalMaxDistance = 50f,
        SoftShadowQuality = RenderingServer.ShadowQuality.SoftVeryLow, SunAngularSize = 0f, ShadowBlur = 1f,
        PositionalAtlasSize = 1024, ShadowedLights = 2, OmniLightSize = 0f,
        Ssao = false, Ssil = false, Sdfgi = false, Ssr = false, PlanarReflection = false,
        VolumetricFog = false, FogVolumes = false,
        GlowBicubic = false, Sss = RenderingServer.SubSurfaceScatteringQuality.Disabled, DepthOfField = false,
        Caustics = true, ParticleRatio = 0.3f, ScatterDensity = 0.4f, TerrainResolution = 2,
    };

    public static QualityPreset ByName(string? name) => (name ?? "").ToLowerInvariant() switch
    {
        "low" => Low, "medium" or "med" => Medium, _ => High,
    };

    /// <summary>Applies the viewport/server-level settings. Call again after changing presets at runtime.</summary>
    public void ApplyTo(Viewport vp)
    {
        vp.UseDebanding = true;
        vp.Scaling3DMode = ScalingMode;
        vp.Scaling3DScale = Scale;
        vp.Msaa3D = Msaa;
        vp.ScreenSpaceAA = ScreenSpaceAA;
        vp.UseTaa = Taa;
        vp.UseDebanding = true;
        vp.PositionalShadowAtlasSize = PositionalAtlasSize;
        vp.PositionalShadowAtlas16Bits = true;
        RenderingServer.DirectionalShadowAtlasSetSize(DirectionalShadowSize, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(SoftShadowQuality);
        RenderingServer.PositionalSoftShadowFilterSetQuality(SoftShadowQuality);
        RenderingServer.EnvironmentSetSsaoQuality(SsaoQuality, true, 0.5f, 2, 50f, 300f);
        RenderingServer.EnvironmentSetSsilQuality(RenderingServer.EnvironmentSsilQuality.Medium, true, 0.5f, 4, 50f, 300f);
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(FogVolumeSize, FogVolumeDepth);
        RenderingServer.EnvironmentSetVolumetricFogFilterActive(true);
        RenderingServer.EnvironmentGlowSetUseBicubicUpscale(GlowBicubic);
        RenderingServer.SubSurfaceScatteringSetQuality(Sss);
        RenderingServer.GISetUseHalfResolution(true);
    }
}
