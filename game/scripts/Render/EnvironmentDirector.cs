using System;
using Dm.Core.World;
using Godot;
using DmGame.World;

namespace DmGame.Render;

/// <summary>
/// Owns the WorldEnvironment, the sun/moon and the weather. <see cref="Apply"/> turns a location's
/// <see cref="Ambience"/> (time of day, weather, base light, mood, fog) plus a <see cref="QualityPreset"/> into
/// sky, tonemapping (ACES by default), exposure, bloom, SSAO/SSIL/SDFGI/SSR, volumetric fog, soft shadows and a
/// per-mood colour grade. Safe to call again at any time (time passes, weather changes, quality switch).
/// </summary>
public partial class EnvironmentDirector : Node3D
{
    public WorldEnvironment World { get; private set; } = null!;
    public DirectionalLight3D Sun { get; private set; } = null!;
    /// <summary>Faint cool light from the opposite side: readable shadows indoors, moon rim at night.</summary>
    public DirectionalLight3D Fill { get; private set; } = null!;
    public Godot.Environment Env => World.Environment;
    /// <summary>ACES (default, as the owner asked) or AgX; kept as a setting for comparison.</summary>
    public Godot.Environment.ToneMapper ToneMapper { get; set; } = Godot.Environment.ToneMapper.Aces;
    public Ambience? Current { get; private set; }
    public QualityPreset Quality { get; private set; } = QualityPreset.High;

    private GpuParticles3D? _rain, _snow;
    private ShaderMaterial? _rainMat;
    /// <summary>The building the player looks into, in world units (x, z): it does not rain in there.</summary>
    public static Rect2 Indoors { get; set; }
    private static readonly System.Collections.Generic.Dictionary<string, Texture2D> Skies = new();

    public EnvironmentDirector()
    {
        Name = "EnvironmentDirector";
        World = new WorldEnvironment { Name = "WorldEnvironment", Environment = new Godot.Environment() };
        AddChild(World);
        Sun = new DirectionalLight3D { Name = "Sun", ShadowEnabled = true };
        AddChild(Sun);
        Fill = new DirectionalLight3D { Name = "Fill", ShadowEnabled = false, LightSpecular = 0.2f };
        AddChild(Fill);
    }

    private struct Look
    {
        public string Sky; public float SkyEnergy; public float SkyRotation;
        public Color SunColor; public float SunEnergy; public float SunPitch; public float SunYaw;
        public Color FillColor; public float FillEnergy;
        public Color AmbientColor; public float AmbientEnergy; public float AmbientSky;
        public Color FogColor; public float FogDensity; public float Exposure;
        public Color Background;
    }

    /// <summary>A roofed place above ground (temple, house, tavern, tower) while there is light outside.</summary>
    public static bool Daylit(Ambience a) => !a.Outdoors && a.TimeOfDay != "night" && a.BaseLight != "dark" && a.SoundBed is "temple" or "interior" or "tavern" or "wind";

    public void Apply(Ambience a, QualityPreset q, ThemeKit? theme = null)
    {
        Current = a; Quality = q;
        if (GetViewport() is { } vp) q.ApplyTo(vp);
        var env = World.Environment;
        var envArt = theme?.Env ?? new EnvArt();
        string time = a.TimeOfDay ?? "day", weather = a.Weather ?? "clear", mood = a.Mood ?? "neutral";
        bool overcast = weather is "overcast" or "rain" or "storm" or "fog" or "snow";
        var L = new Look { SkyRotation = 0f, AmbientSky = 1f, Exposure = 1f, Background = MaterialLibrary.ParseColor(envArt.Void, new Color(0.008f, 0.01f, 0.016f)) };

        if (a.Outdoors)
        {
            switch (time)
            {
                case "dawn":
                    L.Sky = overcast ? "overcast_soil_puresky" : "kloppenheim_06_puresky"; L.SkyEnergy = overcast ? 0.55f : 0.75f;
                    L.SunColor = new Color(1f, 0.74f, 0.55f); L.SunEnergy = overcast ? 0.5f : 2.0f; L.SunPitch = -17f; L.SunYaw = 118f;
                    L.FillColor = new Color(0.5f, 0.6f, 0.9f); L.FillEnergy = 0.18f; L.FogColor = new Color(0.85f, 0.72f, 0.66f); break;
                case "dusk":
                    L.Sky = overcast ? "overcast_soil_puresky" : "belfast_sunset_puresky"; L.SkyEnergy = overcast ? 0.4f : 0.7f;
                    L.SunColor = new Color(1f, 0.74f, 0.5f); L.SunEnergy = overcast ? 0.75f : 2.1f; L.SunPitch = -17f; L.SunYaw = -112f;
                    L.FillColor = new Color(0.42f, 0.5f, 0.85f); L.FillEnergy = 0.22f; L.FogColor = new Color(0.82f, 0.7f, 0.6f); break;
                case "night":
                    L.Sky = "rogland_clear_night"; L.SkyEnergy = overcast ? 0.3f : 0.5f;
                    L.SunColor = new Color(0.56f, 0.68f, 1f); L.SunEnergy = overcast ? 0.45f : 1.0f; L.SunPitch = -42f; L.SunYaw = -140f;
                    L.FillColor = new Color(0.3f, 0.42f, 0.8f); L.FillEnergy = 0.1f; L.FogColor = new Color(0.2f, 0.26f, 0.4f); break;
                default:
                    L.Sky = overcast ? "overcast_soil_puresky" : "kloofendal_48d_partly_cloudy_puresky"; L.SkyEnergy = overcast ? 0.7f : 0.6f;
                    L.SunColor = overcast ? new Color(0.9f, 0.93f, 1f) : new Color(1f, 0.95f, 0.86f); L.SunEnergy = overcast ? 0.7f : 1.75f; L.SunPitch = -50f; L.SunYaw = 140f;
                    L.FillColor = new Color(0.6f, 0.72f, 1f); L.FillEnergy = 0.12f; L.FogColor = new Color(0.72f, 0.8f, 0.9f); break;
            }
            if (weather is "rain" or "storm") { L.SkyEnergy *= time == "night" ? 0.7f : 0.6f; L.FogColor = L.FogColor.Lerp(new Color(0.45f, 0.5f, 0.56f), 0.6f); }
            if (weather == "storm") { L.SkyEnergy *= 0.75f; L.SunEnergy *= 0.6f; }
            L.AmbientColor = Colors.White; L.AmbientEnergy = 1f;
            // The play camera looks down through 30 m of this before it meets the ground, so it stays thin: the fog one
            // sees lies low, in the fog volumes and mist over water and obscured tiles (LevelBuilder.BuildFogVolumes).
            L.FogDensity = 0.0008f + (float)a.Fog * 0.0028f + (weather == "fog" ? 0.0022f : weather is "rain" or "storm" or "snow" ? 0.005f : 0f);
            if (a.BaseLight == "dim") { L.SkyEnergy *= 0.75f; L.SunEnergy *= 0.75f; }
            if (a.BaseLight == "dark" && time != "night") { L.SkyEnergy *= 0.5f; L.SunEnergy *= 0.5f; }
        }
        else
        {
            // Underground / interior: no sky. A cool fill keeps the scene readable; torches do the lighting.
            float baseE = a.BaseLight switch { "bright" => 2.4f, "dim" => 1.8f, _ => 1.45f };
            L.Sky = ""; L.SkyEnergy = 0f;
            L.AmbientColor = MaterialLibrary.ParseColor(envArt.Ambient, new Color(0.36f, 0.43f, 0.56f));
            L.AmbientEnergy = envArt.AmbientEnergy * baseE * 3.0f; L.AmbientSky = 0f;
            // A soft shadowed "moon through the void" key so shapes read even away from torches.
            L.SunColor = L.AmbientColor.Lerp(Colors.White, 0.25f); L.SunEnergy = 0.85f * baseE; L.SunPitch = -58f; L.SunYaw = 35f;
            if (Daylit(a))
            {
                // By day a house or a temple above ground has windows: soft daylight fills it and the flames are only accents.
                bool low = time is "dawn" or "dusk";
                var sky = low ? new Color(0.86f, 0.74f, 0.68f) : overcast ? new Color(0.72f, 0.77f, 0.82f) : new Color(0.80f, 0.85f, 0.92f);
                L.AmbientColor = L.AmbientColor.Lerp(sky, 0.75f);
                L.SunColor = low ? new Color(1f, 0.78f, 0.58f) : overcast ? new Color(0.88f, 0.93f, 1f) : new Color(1f, 0.95f, 0.85f);
                L.SunEnergy = overcast ? 1.2f : 1.9f; L.SunPitch = low ? -34f : -52f;
            }
            L.FillColor = L.AmbientColor; L.FillEnergy = 0.16f * baseE;
            L.FogColor = MaterialLibrary.ParseColor(envArt.FogColor, new Color(0.5f, 0.56f, 0.66f));
            L.FogDensity = (0.006f + (float)a.Fog * 0.06f) * envArt.FogDensity;
        }
        L.Exposure *= envArt.Exposure;

        // ---- sky / background / ambient
        if (L.Sky != "")
        {
            if (!Skies.TryGetValue(L.Sky, out var tex)) Skies[L.Sky] = tex = GD.Load<Texture2D>($"res://assets/kits/sky/{L.Sky}.hdr");
            var pm = new PanoramaSkyMaterial { Panorama = tex, Filter = true, EnergyMultiplier = 1f };
            env.Sky = new Sky { SkyMaterial = pm, RadianceSize = Sky.RadianceSizeEnum.Size256, ProcessMode = Sky.ProcessModeEnum.Quality };
            env.BackgroundMode = Godot.Environment.BGMode.Sky;
            env.BackgroundEnergyMultiplier = L.SkyEnergy;
            env.SkyRotation = new Vector3(0, Mathf.DegToRad(L.SkyRotation), 0);
            env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            env.AmbientLightSkyContribution = 1f;
            env.AmbientLightEnergy = 1f;
            env.ReflectedLightSource = Godot.Environment.ReflectionSource.Sky;
        }
        else
        {
            env.Sky = null;
            env.BackgroundMode = Godot.Environment.BGMode.Color;
            env.BackgroundColor = L.Background;
            env.BackgroundEnergyMultiplier = 1f;
            env.AmbientLightSource = Godot.Environment.AmbientSource.Color;
            env.AmbientLightColor = L.AmbientColor;
            env.AmbientLightEnergy = L.AmbientEnergy;
            env.AmbientLightSkyContribution = 0f;
            env.ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled;
        }

        // ---- sun / moon
        Sun.RotationDegrees = new Vector3(L.SunPitch, L.SunYaw, 0);
        Sun.LightColor = L.SunColor; Sun.LightEnergy = L.SunEnergy;
        Sun.Visible = L.SunEnergy > 0.001f;
        // Water throws the sun straight into a lens that faces it: a glint outdoors, never a white-out; under a roof the
        // key light only shapes the walls and has no business shining on anything.
        Sun.LightSpecular = !a.Outdoors ? 0.04f : weather is "rain" or "storm" ? 0f : overcast ? 0.25f : 0.5f;
        Sun.ShadowEnabled = true;
        Sun.DirectionalShadowMode = q.DirectionalMode;
        Sun.DirectionalShadowMaxDistance = q.DirectionalMaxDistance;
        Sun.DirectionalShadowBlendSplits = q.DirectionalMode != DirectionalLight3D.ShadowMode.Orthogonal;
        Sun.LightAngularDistance = overcast || !a.Outdoors ? q.SunAngularSize * 3.5f : q.SunAngularSize;
        Sun.ShadowBlur = q.ShadowBlur * (overcast ? 2.2f : 1f);
        Sun.ShadowBias = 0.06f; Sun.ShadowNormalBias = 1.6f;
        Sun.ShadowOpacity = overcast ? 0.75f : 1f;
        Sun.LightVolumetricFogEnergy = a.Outdoors ? (time is "dawn" or "dusk" ? 1.3f : 1.0f) : 0.6f;
        Sun.SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly;
        Fill.RotationDegrees = new Vector3(-35f, L.SunYaw + 165f, 0);
        Fill.LightColor = L.FillColor; Fill.LightEnergy = L.FillEnergy; Fill.Visible = L.FillEnergy > 0.001f;
        Fill.LightVolumetricFogEnergy = 0f;

        // ---- tonemap, exposure, glow
        env.TonemapMode = ToneMapper;
        env.TonemapWhite = 6f;
        env.TonemapExposure = L.Exposure * (a.Outdoors && time != "night" ? 1f + 0.3f * Mathf.Clamp((float)a.Fog, 0f, 1f) : 1f);   // fog scatters light: soft, not dark
        env.GlowEnabled = q.Glow;
        env.GlowIntensity = 0.75f; env.GlowStrength = 1.0f; env.GlowBloom = 0.02f;
        env.GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Screen;
        env.GlowHdrThreshold = 1.0f; env.GlowHdrScale = 2.0f; env.GlowHdrLuminanceCap = 14f;
        env.SetGlowLevel(1, 0.2f); env.SetGlowLevel(2, 0.7f); env.SetGlowLevel(3, 1f); env.SetGlowLevel(4, 0.8f); env.SetGlowLevel(5, 0.6f); env.SetGlowLevel(6, 0.25f);

        // ---- AO / GI / reflections
        env.SsaoEnabled = q.Ssao; env.SsaoRadius = 1.3f; env.SsaoIntensity = 2.1f; env.SsaoPower = 1.6f; env.SsaoDetail = 0.5f; env.SsaoLightAffect = 0.12f;
        env.SsilEnabled = q.Ssil; env.SsilRadius = 4.5f; env.SsilIntensity = 1.0f;
        env.SdfgiEnabled = q.Sdfgi; env.SdfgiCascades = 4; env.SdfgiMinCellSize = 0.25f; env.SdfgiUseOcclusion = true; env.SdfgiEnergy = 1f;
        // Shiny floors, wet streets, ice. Dry open ground has nothing to mirror, and open water has its own true mirror.
        env.SsrEnabled = q.Ssr && (!a.Outdoors || weather is "rain" or "storm" || theme?.Water.Frozen == true); env.SsrMaxSteps = q.SsrSteps; env.SsrFadeIn = 0.15f; env.SsrFadeOut = 2f; env.SsrDepthTolerance = 0.3f;

        // ---- fog
        env.VolumetricFogEnabled = q.VolumetricFog;
        env.VolumetricFogDensity = L.FogDensity;
        env.VolumetricFogAlbedo = L.FogColor;
        env.VolumetricFogEmission = a.Outdoors ? Colors.Black : L.FogColor * 0.02f;
        env.VolumetricFogEmissionEnergy = 1f;
        env.VolumetricFogAnisotropy = 0.55f;
        env.VolumetricFogLength = 90f;
        env.VolumetricFogDetailSpread = 1.6f;
        env.VolumetricFogAmbientInject = a.Outdoors ? 0.25f : 0.6f;
        env.VolumetricFogSkyAffect = a.Outdoors ? Mathf.Clamp(L.FogDensity * 18f, 0.05f, 0.9f) : 0f;
        env.VolumetricFogTemporalReprojectionEnabled = true;
        env.VolumetricFogGIInject = 0.6f;
        // Cheap fog: always on outdoors for aerial perspective; the only fog on Low.
        env.FogEnabled = a.Outdoors || !q.VolumetricFog;
        env.FogMode = Godot.Environment.FogModeEnum.Exponential;
        env.FogLightColor = L.FogColor * (time == "night" ? 0.5f : 1f);
        env.FogLightEnergy = a.Outdoors ? (time == "night" ? 0.25f : time is "dusk" or "dawn" ? 0.55f : 0.9f) : 0.2f;
        env.FogDensity = a.Outdoors ? (q.VolumetricFog ? 0.0012f + L.FogDensity * 0.25f : 0.003f + L.FogDensity * 0.6f) : L.FogDensity * 0.5f;
        env.FogSkyAffect = a.Outdoors ? Mathf.Clamp(0.15f + L.FogDensity * 14f, 0f, 0.95f) : 0f;
        env.FogAerialPerspective = a.Outdoors ? 0.5f : 0f;
        env.FogSunScatter = 0.15f;
        env.FogHeight = 3f; env.FogHeightDensity = a.Outdoors ? 0.006f + (float)a.Fog * 0.012f : 0f;
        if (a.Outdoors && weather == "fog")
        {
            // A foggy day must be one: people near the party stay clear, the far side of the place is a shape, the rest is gone.
            env.FogDensity += 0.0085f; env.FogHeight = 1.8f; env.FogHeightDensity = 0.06f; env.FogSkyAffect = 0.97f; env.FogAerialPerspective = 0.15f;
        }

        ApplyGrade(env, mood, a);
        bool winter = theme?.Winter == true && a.Outdoors;
        if (winter)
        {
            // cold air: a touch less saturation, blue in the shadows, a low breath of ground fog
            env.AdjustmentSaturation *= 0.9f;
            env.FogHeight = 1.6f; env.FogHeightDensity = Mathf.Max(env.FogHeightDensity, 0.035f);
            env.FogLightColor = env.FogLightColor.Lerp(new Color(0.78f, 0.84f, 0.92f), 0.5f);
            // snow fills the frame: by day keep the whites below clipping; by night it is the snow that makes the
            // place readable (moonlight on a white field), so the night is lifted instead
            env.TonemapExposure *= time == "night" ? 1.9f : 0.8f;
        }
        ApplyWeather(winter && weather is "overcast" or "fog" or "clear" ? "flurry" : weather, q);
    }

    /// <summary>Colour grade per mood through the Environment adjustments (post-tonemap).</summary>
    private static void ApplyGrade(Godot.Environment env, string mood, Ambience a)
    {
        float b = 1f, c = 1.03f, s = 1.05f; Color tintShadow = new(0.5f, 0.5f, 0.5f), tintHigh = new(0.5f, 0.5f, 0.5f);
        switch (mood)
        {
            case "eerie": b = 1.0f; c = 1.04f; s = 0.84f; tintShadow = new Color(0.44f, 0.52f, 0.56f); tintHigh = new Color(0.5f, 0.54f, 0.5f); break;
            case "warm": b = 1.03f; c = 1.05f; s = 1.14f; tintShadow = new Color(0.53f, 0.49f, 0.46f); tintHigh = new Color(0.55f, 0.51f, 0.45f); break;
            case "sacred": b = 1.05f; c = 1.02f; s = 0.96f; tintShadow = new Color(0.48f, 0.5f, 0.56f); tintHigh = new Color(0.56f, 0.54f, 0.47f); break;
            case "oppressive": b = 0.98f; c = 1.06f; s = 0.86f; tintShadow = new Color(0.47f, 0.49f, 0.53f); tintHigh = new Color(0.53f, 0.5f, 0.46f); break;
            case "festive": b = 1.05f; c = 1.06f; s = 1.25f; tintHigh = new Color(0.54f, 0.51f, 0.47f); break;
            case "desolate": b = 1.0f; c = 1.04f; s = 0.7f; tintShadow = new Color(0.48f, 0.5f, 0.53f); break;
        }
        env.AdjustmentEnabled = true;
        env.AdjustmentBrightness = b; env.AdjustmentContrast = c; env.AdjustmentSaturation = s;
        env.AdjustmentColorCorrection = GradeLut(tintShadow, tintHigh);
    }

    private static readonly System.Collections.Generic.Dictionary<(Color, Color), GradientTexture1D> Luts = new();

    /// <summary>1D colour-correction ramp: split-toning (shadow tint to highlight tint), 0.5 grey = neutral.</summary>
    private static GradientTexture1D GradeLut(Color shadow, Color high)
    {
        if (Luts.TryGetValue((shadow, high), out var t)) return t;
        var g = new Gradient();
        Color At(float v, Color tint, float amt) => new(
            Mathf.Clamp(v + (tint.R - 0.5f) * amt, 0, 1), Mathf.Clamp(v + (tint.G - 0.5f) * amt, 0, 1), Mathf.Clamp(v + (tint.B - 0.5f) * amt, 0, 1));
        g.Offsets = new[] { 0f, 0.25f, 0.5f, 0.75f, 1f };
        g.Colors = new[] { At(0f, shadow, 0.25f), At(0.25f, shadow, 0.9f), At(0.5f, shadow.Lerp(high, 0.5f), 0.6f), At(0.75f, high, 0.9f), At(1f, high, 0.3f) };
        t = new GradientTexture1D { Gradient = g, Width = 256 };
        Luts[(shadow, high)] = t;
        return t;
    }

    private void ApplyWeather(string weather, QualityPreset q)
    {
        _rain?.QueueFree(); _rain = null; _snow?.QueueFree(); _snow = null;
        if (weather is "rain" or "storm")
        {
            var pm = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(26, 0.5f, 26),
                Direction = new Vector3(0.12f, -1, 0.05f), Spread = 2f, InitialVelocityMin = 17f, InitialVelocityMax = 22f, Gravity = new Vector3(0, -6f, 0),
                ScaleMin = 0.7f, ScaleMax = 1.2f, Color = new Color(0.75f, 0.82f, 0.95f, weather == "storm" ? 0.5f : 0.4f),
            };
            var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/rain.gdshader") };
            mat.SetShaderParameter("streak", ProcTextures.SoftDot);
            _rainMat = mat;
            _rain = new GpuParticles3D
            {
                Name = "Rain", Amount = weather == "storm" ? 5200 : 3400, Lifetime = 1.1f, ProcessMaterial = pm, Preprocess = 1.2f,
                DrawPass1 = new QuadMesh { Size = new Vector2(0.022f, 0.75f), Material = mat },
                VisibilityAabb = new Aabb(new Vector3(-30, -30, -30), new Vector3(60, 40, 60)), AmountRatio = Mathf.Max(q.ParticleRatio, 0.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = 1u << 3, UseFixedSeed = true, Seed = 7,
            };
            AddChild(_rain);
        }
        else if (weather is "snow" or "flurry")
        {
            bool flurry = weather == "flurry";
            var pm = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(26, 0.5f, 26),
                Direction = new Vector3(0.2f, -1, 0.1f), Spread = 12f, InitialVelocityMin = 1.2f, InitialVelocityMax = 2.4f, Gravity = new Vector3(0, -0.4f, 0),
                ScaleMin = 0.5f, ScaleMax = 1.3f, Color = new Color(1, 1, 1, 0.85f),
                TurbulenceEnabled = true, TurbulenceNoiseStrength = 1.4f, TurbulenceNoiseScale = 3f,
            };
            _snow = new GpuParticles3D
            {
                Name = "Snow", Amount = flurry ? 700 : 2600, Lifetime = 9f, ProcessMaterial = pm, Preprocess = 9f,
                DrawPass1 = new QuadMesh { Size = new Vector2(0.07f, 0.07f), Material = Fx.SpriteMaterial(ProcTextures.SoftDot, false, 1.6f, 0f) },
                VisibilityAabb = new Aabb(new Vector3(-30, -30, -30), new Vector3(60, 40, 60)), AmountRatio = Mathf.Max(q.ParticleRatio, 0.4f),
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = 1u << 3, UseFixedSeed = true, Seed = 9,
            };
            AddChild(_snow);
        }
    }

    public override void _Process(double delta)
    {
        // Weather follows the camera's ground target.
        var cam = GetViewport()?.GetCamera3D();
        if (cam == null || (_rain == null && _snow == null)) return;
        var o = cam.GlobalPosition; var d = -cam.GlobalTransform.Basis.Z;
        var focus = Mathf.Abs(d.Y) > 0.05f ? o + d * (-o.Y / d.Y) : o;
        var p = new Vector3(focus.X, 16f, focus.Z);
        if (_rain != null)
        {
            _rain.GlobalPosition = p;
            _rainMat?.SetShaderParameter("dry", new Vector4(Indoors.Position.X, Indoors.Position.Y, Indoors.End.X, Indoors.End.Y));
        }
        if (_snow != null) _snow.GlobalPosition = p;
    }
}
