using Godot;

namespace DmGame.Render;

/// <summary>Factories for the particle effects the level uses: fire, embers, smoke, magic motes, mist, weather.</summary>
public static class Fx
{
    private static Shader? _add, _mix;
    private static Shader Add => _add ??= GD.Load<Shader>("res://shaders/particle_add.gdshader");
    private static Shader Mix => _mix ??= GD.Load<Shader>("res://shaders/particle_mix.gdshader");

    public static ShaderMaterial SpriteMaterial(Texture2D tex, bool additive, float energy, float soft = 0.3f)
    {
        var m = new ShaderMaterial { Shader = additive ? Add : Mix };
        m.SetShaderParameter("tex", tex);
        m.SetShaderParameter("energy", energy);
        m.SetShaderParameter("soft", soft);
        return m;
    }

    private static GradientTexture1D Ramp(params (float T, Color C)[] stops)
    {
        var g = new Gradient();
        var offs = new float[stops.Length]; var cols = new Color[stops.Length];
        for (int i = 0; i < stops.Length; i++) { offs[i] = stops[i].T; cols[i] = stops[i].C; }
        g.Offsets = offs; g.Colors = cols;
        return new GradientTexture1D { Gradient = g, Width = 64 };
    }

    private static CurveTexture ScaleCurve(params (float T, float V)[] pts)
    {
        var c = new Curve();
        foreach (var (t, v) in pts) c.AddPoint(new Vector2(t, v));
        return new CurveTexture { Curve = c, Width = 32 };
    }

    private static GpuParticles3D Particles(string name, int amount, float lifetime, ParticleProcessMaterial pm, Material draw, Vector2 quad, QualityPreset q, float seedPhase)
    {
        var p = new GpuParticles3D
        {
            Name = name, Amount = Mathf.Max(1, amount), Lifetime = lifetime, ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = quad, Material = draw },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            AmountRatio = q.ParticleRatio, Preprocess = lifetime * 2f, FixedFps = 0, Interpolate = true,
            UseFixedSeed = true, Seed = (uint)(Mathf.Abs(seedPhase) * 1000f) + 1u,
            Layers = 1u << 3,
        };
        return p;
    }

    /// <summary>A fire: flame tongues, a hot core glow, embers and thin smoke. <paramref name="size"/> 1 = a torch, 3 = a campfire.</summary>
    public static Node3D Flame(float size, Color tint, QualityPreset q, float phase = 0f, bool smoke = true, float glare = 1f)
    {
        var root = new Node3D { Name = "Flame" };
        float s = Mathf.Max(size, 0.15f);
        Color hot = new Color(1f, 0.92f, 0.62f).Lerp(tint, 0.25f), mid = tint, cool = new Color(tint.R * 0.75f, tint.G * 0.28f, tint.B * 0.12f);

        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.06f * s,
            Direction = Vector3.Up, Spread = 14f, InitialVelocityMin = 0.35f * s, InitialVelocityMax = 0.8f * s,
            Gravity = new Vector3(0, 1.1f * s, 0), ScaleMin = 0.7f, ScaleMax = 1.25f,
            ScaleCurve = ScaleCurve((0f, 0.45f), (0.18f, 1f), (1f, 0.15f)),
            ColorRamp = Ramp((0f, new Color(hot, 0f)), (0.12f, new Color(hot, 1f)), (0.45f, new Color(mid, 0.9f)), (0.8f, new Color(cool, 0.5f)), (1f, new Color(cool, 0f))),
            AngleMin = -25f, AngleMax = 25f, AngularVelocityMin = -40f, AngularVelocityMax = 40f,
            TurbulenceEnabled = true, TurbulenceNoiseStrength = 0.35f * s, TurbulenceNoiseScale = 2.5f, TurbulenceInfluenceMin = 0.05f, TurbulenceInfluenceMax = 0.18f,
        };
        var flames = Particles("Tongues", Mathf.RoundToInt(14 + 6 * s), 0.55f + 0.08f * s, pm, SpriteMaterial(ProcTextures.Sprite("flame_05"), true, 3.2f * glare, 0.15f), new Vector2(0.5f, 0.74f) * s, q, phase);
        root.AddChild(flames);

        var pmCore = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.03f * s,
            Direction = Vector3.Up, Spread = 5f, InitialVelocityMin = 0.1f * s, InitialVelocityMax = 0.25f * s, Gravity = new Vector3(0, 0.4f * s, 0),
            ScaleMin = 0.8f, ScaleMax = 1.1f, ScaleCurve = ScaleCurve((0f, 0.6f), (0.5f, 1f), (1f, 0.5f)),
            ColorRamp = Ramp((0f, new Color(hot, 0f)), (0.3f, new Color(hot, 0.85f)), (1f, new Color(mid, 0f))),
        };
        root.AddChild(Particles("Core", 5, 0.4f, pmCore, SpriteMaterial(ProcTextures.SoftDot, true, 2.6f * glare * glare, 0.2f), new Vector2(0.6f, 0.6f) * s, q, phase + 1));

        var pmEmber = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.1f * s,
            Direction = Vector3.Up, Spread = 35f, InitialVelocityMin = 0.6f * s, InitialVelocityMax = 1.6f * s,
            Gravity = new Vector3(0, 0.5f, 0), ScaleMin = 0.4f, ScaleMax = 1.1f,
            ColorRamp = Ramp((0f, new Color(1f, 0.8f, 0.4f, 1f)), (0.6f, new Color(1f, 0.4f, 0.1f, 0.9f)), (1f, new Color(0.8f, 0.1f, 0.02f, 0f))),
            TurbulenceEnabled = true, TurbulenceNoiseStrength = 1.2f, TurbulenceNoiseScale = 1.4f, TurbulenceInfluenceMin = 0.1f, TurbulenceInfluenceMax = 0.4f,
        };
        root.AddChild(Particles("Embers", Mathf.RoundToInt(5 + 5 * s), 1.4f + 0.3f * s, pmEmber, SpriteMaterial(ProcTextures.SoftDot, true, 6f, 0f), new Vector2(0.035f, 0.035f) * Mathf.Sqrt(s) * 1.3f, q, phase + 2));

        if (smoke && q.ParticleRatio > 0.4f)
        {
            var pmSmoke = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.05f * s,
                Direction = Vector3.Up, Spread = 10f, InitialVelocityMin = 0.35f * s, InitialVelocityMax = 0.6f * s,
                Gravity = new Vector3(0.05f, 0.25f, 0.02f), ScaleMin = 0.8f, ScaleMax = 1.4f,
                ScaleCurve = ScaleCurve((0f, 0.3f), (1f, 1.6f)),
                ColorRamp = Ramp((0f, new Color(0.12f, 0.1f, 0.09f, 0f)), (0.25f, new Color(0.1f, 0.09f, 0.09f, 0.16f)), (1f, new Color(0.08f, 0.08f, 0.09f, 0f))),
                AngleMin = -180f, AngleMax = 180f, AngularVelocityMin = -20f, AngularVelocityMax = 20f,
            };
            var sm = Particles("Smoke", 7, 2.4f, pmSmoke, SpriteMaterial(ProcTextures.Sprite("smoke_04"), false, 1f, 0.4f), new Vector2(0.6f, 0.6f) * s, q, phase + 3);
            sm.Position = new Vector3(0, 0.45f * s, 0);
            root.AddChild(sm);
        }
        return root;
    }

    /// <summary>Slow glowing motes for magical light sources (crystals, circles, portals, mushrooms).</summary>
    public static Node3D Motes(float radius, float height, Color color, QualityPreset q, int amount = 14, float phase = 0f, float energy = 4f)
    {
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(radius, height * 0.5f, radius),
            Direction = Vector3.Up, Spread = 60f, InitialVelocityMin = 0.05f, InitialVelocityMax = 0.22f, Gravity = new Vector3(0, 0.06f, 0),
            ScaleMin = 0.5f, ScaleMax = 1.4f, ScaleCurve = ScaleCurve((0f, 0f), (0.3f, 1f), (1f, 0f)),
            ColorRamp = Ramp((0f, new Color(color, 0f)), (0.3f, new Color(color.Lerp(Colors.White, 0.4f), 1f)), (1f, new Color(color, 0f))),
            TurbulenceEnabled = true, TurbulenceNoiseStrength = 0.4f, TurbulenceNoiseScale = 1.2f, TurbulenceInfluenceMin = 0.2f, TurbulenceInfluenceMax = 0.6f,
        };
        var p = Particles("Motes", amount, 3.2f, pm, SpriteMaterial(ProcTextures.SoftDot, true, energy, 0f), new Vector2(0.07f, 0.07f), q, phase);
        p.Position = new Vector3(0, height * 0.5f, 0);
        var root = new Node3D { Name = "Motes" };
        root.AddChild(p);
        return root;
    }

    /// <summary>Water thrown up where a fall meets its pool: puffs of white that rise, spread and drop back.</summary>
    public static Node3D Spray(float half, QualityPreset q, float phase = 0f)
    {
        var white = new Color(0.94f, 0.98f, 1f);
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(half, 0.05f, 0.25f),
            Direction = new Vector3(0, 1f, 0.45f), Spread = 32f, InitialVelocityMin = 1.2f, InitialVelocityMax = 3.4f, Gravity = new Vector3(0, -5.5f, 0),
            ScaleMin = 0.5f, ScaleMax = 1.3f, ScaleCurve = ScaleCurve((0f, 0.4f), (1f, 1.5f)), AngleMin = -180f, AngleMax = 180f,
            ColorRamp = Ramp((0f, new Color(white, 0f)), (0.15f, new Color(white, 0.5f)), (0.6f, new Color(white, 0.22f)), (1f, new Color(white, 0f))),
        };
        var root = new Node3D { Name = "Spray" };
        root.AddChild(Particles("Puffs", 34, 0.95f, pm, SpriteMaterial(ProcTextures.Sprite("smoke_07"), false, 1f, 0.5f), new Vector2(1.1f, 1.1f), q, phase));
        return root;
    }

    /// <summary>Low drifting mist sheets over water and swampy ground (cheap, complements volumetric fog).</summary>
    public static GpuParticles3D Mist(Vector3 extents, Color color, QualityPreset q, int amount, float phase = 0f)
    {
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = extents,
            Direction = new Vector3(1, 0, 0.3f), Spread = 40f, InitialVelocityMin = 0.08f, InitialVelocityMax = 0.3f, Gravity = Vector3.Zero,
            ScaleMin = 0.7f, ScaleMax = 1.6f, ScaleCurve = ScaleCurve((0f, 0.6f), (1f, 1.3f)),
            ColorRamp = Ramp((0f, new Color(color, 0f)), (0.3f, new Color(color, color.A)), (0.7f, new Color(color, color.A)), (1f, new Color(color, 0f))),
            AngleMin = -180f, AngleMax = 180f, AngularVelocityMin = -4f, AngularVelocityMax = 4f,
        };
        var p = Particles("Mist", amount, 9f, pm, SpriteMaterial(ProcTextures.Sprite("smoke_07"), false, 1f, 1.2f), new Vector2(5.5f, 5.5f), q, phase);
        p.VisibilityAabb = new Aabb(-extents - Vector3.One * 6, extents * 2 + Vector3.One * 12);
        return p;
    }

    /// <summary>Warm water in hard frost: pale wisps that stand up off the surface, lean with the air and thin out at head height.</summary>
    public static GpuParticles3D WaterSteam(Vector3 extents, float thickness, QualityPreset q, float phase = 0f)
    {
        var c = new Color(0.93f, 0.95f, 0.98f);
        float a = 0.5f * thickness;
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = extents,
            Direction = Vector3.Up, Spread = 18f, InitialVelocityMin = 0.18f, InitialVelocityMax = 0.4f, Gravity = new Vector3(0.05f, 0.01f, 0.02f),
            ScaleMin = 0.7f, ScaleMax = 1.4f, ScaleCurve = ScaleCurve((0f, 0.45f), (1f, 1.7f)),
            ColorRamp = Ramp((0f, new Color(c, 0f)), (0.2f, new Color(c, a)), (0.55f, new Color(c, a * 0.6f)), (1f, new Color(c, 0f))),
            AngleMin = -180f, AngleMax = 180f, AngularVelocityMin = -9f, AngularVelocityMax = 9f,
        };
        var p = Particles("WaterSteam", 12, 6f, pm, SpriteMaterial(ProcTextures.Sprite("smoke_07"), false, 1f, 1.2f), new Vector2(4.6f, 4.6f), q, phase);
        p.VisibilityAabb = new Aabb(-extents - Vector3.One * 4, extents * 2 + Vector3.One * 8);
        return p;
    }

    /// <summary>Hearth smoke from a chimney: a thin plume that rises, leans with the air and is gone a few metres up.</summary>
    public static GpuParticles3D ChimneySmoke(QualityPreset q, float phase = 0f)
    {
        var c = new Color(0.82f, 0.83f, 0.86f);
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.12f,
            Direction = Vector3.Up, Spread = 7f, InitialVelocityMin = 0.5f, InitialVelocityMax = 0.8f, Gravity = new Vector3(0.07f, 0.02f, 0.03f),
            ScaleMin = 0.8f, ScaleMax = 1.25f, ScaleCurve = ScaleCurve((0f, 0.35f), (1f, 2.1f)),
            ColorRamp = Ramp((0f, new Color(c, 0f)), (0.12f, new Color(c, 0.75f)), (0.5f, new Color(c, 0.4f)), (1f, new Color(c, 0f))),
            AngleMin = -180f, AngleMax = 180f, AngularVelocityMin = -12f, AngularVelocityMax = 12f,
        };
        var p = Particles("Smoke", 14, 5.5f, pm, SpriteMaterial(ProcTextures.Sprite("smoke_04"), false, 1f, 0.4f), new Vector2(0.9f, 0.9f), q, phase);
        p.VisibilityAabb = new Aabb(new Vector3(-3, -1, -3), new Vector3(7, 9, 7));
        return p;
    }
}
