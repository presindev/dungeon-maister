using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>Small looping visuals for conditions, built on demand under an actor. Ids are lower-case SRD condition
/// names plus a few spell states: poisoned, frightened, stunned, invisible, restrained, blessed, burning, charmed,
/// paralyzed, petrified, sleeping (unconscious), hasted, cursed, concentrating, blinded.</summary>
public static class ActorConditions
{
    public static readonly string[] Known = { "poisoned", "frightened", "stunned", "invisible", "restrained", "blessed", "burning", "charmed", "paralyzed", "petrified", "sleeping", "hasted", "cursed", "concentrating", "blinded" };

    static Texture2D? _dot, _star;
    static readonly Dictionary<string, StandardMaterial3D> Mats = new();

    static Texture2D Dot()
    {
        if (_dot != null) return _dot;
        var g = new Gradient { Colors = new[] { new Color(1, 1, 1, 1), new Color(1, 1, 1, 0.35f), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 0.45f, 1f } };
        _dot = new GradientTexture2D { Gradient = g, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 64, Height = 64 };
        return _dot;
    }

    static Texture2D Star()
    {
        if (_star != null) return _star;
        var img = Image.CreateEmpty(64, 64, false, Image.Format.Rgba8);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float dx = (x - 31.5f) / 32f, dy = (y - 31.5f) / 32f;
                float r = Mathf.Sqrt(dx * dx + dy * dy), a = Mathf.Atan2(dy, dx);
                float edge = 0.42f + 0.38f * Mathf.Pow(Mathf.Abs(Mathf.Cos(a * 2.5f)), 3f);
                float v = Mathf.Clamp((edge - r) * 6f, 0, 1);
                img.SetPixel(x, y, new Color(1, 1, 1, v));
            }
        _star = ImageTexture.CreateFromImage(img);
        return _star;
    }

    static StandardMaterial3D Glow(Color c, float energy, bool star = false, bool additive = true)
    {
        string key = $"{c.ToHtml()}|{energy:0.0}|{star}|{additive}";
        if (Mats.TryGetValue(key, out var m)) return m;
        m = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = additive ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
            AlbedoTexture = star ? Star() : Dot(), AlbedoColor = new Color(c.R * energy, c.G * energy, c.B * energy, c.A),
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true, VertexColorUseAsAlbedo = true,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled, DisableReceiveShadows = true,
        };
        Mats[key] = m;
        return m;
    }

    static GpuParticles3D Motes(Color c, float energy, int amount, float life, float radius, float height, Vector3 gravity, float size, float speed = 0.2f, bool star = false, bool additive = true, float baseY = 0.1f)
    {
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(radius, height * 0.5f, radius),
            Direction = Vector3.Up, Spread = 40, InitialVelocityMin = speed * 0.5f, InitialVelocityMax = speed, Gravity = gravity,
            ScaleMin = 0.6f, ScaleMax = 1.2f, AngleMin = 0, AngleMax = 360,
        };
        var alpha = new Gradient { Colors = new[] { new Color(1, 1, 1, 0), new Color(1, 1, 1, 1), new Color(1, 1, 1, 0) }, Offsets = new[] { 0f, 0.25f, 1f } };
        pm.ColorRamp = new GradientTexture1D { Gradient = alpha };
        return new GpuParticles3D
        {
            Amount = amount, Lifetime = life, ProcessMaterial = pm, Position = new Vector3(0, baseY + height * 0.5f, 0), Preprocess = life,
            DrawPass1 = new QuadMesh { Size = Vector2.One * size, Material = Glow(c, energy, star, additive) },
            VisibilityAabb = new Aabb(new Vector3(-3, -3, -3), new Vector3(6, 6, 6)), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>What a condition does besides its node: overlay tint (rgb + amount), rim, special flags.</summary>
    public readonly record struct Effect(Node3D? Node, Color Overlay, bool Shiver, bool Ghost, bool Freeze);

    public static Effect Build(string id, float height, float radius)
    {
        var root = new Node3D { Name = "Cond_" + id };
        float h = height;
        switch (id)
        {
            case "poisoned":
                root.AddChild(Motes(new Color(0.45f, 1f, 0.25f), 1.6f, 14, 1.6f, radius * 0.55f, h * 0.7f, new Vector3(0, 0.5f, 0), 0.09f));
                root.AddChild(Motes(new Color(0.2f, 0.5f, 0.1f, 0.5f), 1f, 6, 2.2f, radius * 0.5f, h * 0.4f, new Vector3(0, 0.3f, 0), 0.32f, 0.1f, false, false, h * 0.4f));
                return new Effect(root, new Color(0.3f, 0.85f, 0.2f, 0.22f), false, false, false);
            case "frightened":
                root.AddChild(Motes(new Color(0.55f, 0.6f, 1f), 1.4f, 8, 0.7f, radius * 0.3f, 0.1f, new Vector3(0, -2.5f, 0), 0.05f, 0.9f, false, true, h * 0.95f));
                return new Effect(root, new Color(0.6f, 0.7f, 1f, 0.16f), true, false, false);
            case "stunned":
            {
                var spin = new Spinner { Name = "Stars", Position = new Vector3(0, h + 0.22f, 0), Speed = 3.2f };
                for (int i = 0; i < 4; i++)
                {
                    float a = i * Mathf.Tau / 4f;
                    spin.AddChild(new MeshInstance3D
                    {
                        Mesh = new QuadMesh { Size = Vector2.One * 0.17f }, Position = new Vector3(Mathf.Cos(a), 0.03f * (i % 2), Mathf.Sin(a)) * Mathf.Max(0.22f, radius * 0.5f),
                        MaterialOverride = StarBillboard(new Color(1f, 0.9f, 0.3f), 2.6f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                    });
                }
                root.AddChild(spin);
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
            }
            case "invisible":
                return new Effect(null, new Color(0, 0, 0, 0), false, true, false);
            case "restrained":
            {
                var bark = CharMaterials.Flat(new Color("4a3320"), 0.9f);
                var leaf = CharMaterials.Flat(new Color("3f6a2a"), 0.8f);
                var rng = new LookRng(91);
                for (int i = 0; i < 7; i++)
                {
                    float a = i * Mathf.Tau / 7f + rng.Range(-0.2f, 0.2f);
                    float r = radius * rng.Range(0.75f, 1.05f);
                    float len = h * rng.Range(0.38f, 0.62f);
                    // roots curl up and inwards around the legs
                    var seg = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.045f, Height = len, RadialSegments = 6 }, MaterialOverride = bark };
                    var outward = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
                    seg.Position = outward * r * 0.8f + new Vector3(0, len * 0.42f, 0);
                    seg.Rotation = new Vector3(0, -a, 0);
                    seg.RotateObjectLocal(Vector3.Back, 0.5f + rng.Range(0, 0.25f));
                    root.AddChild(seg);
                    if (i % 2 == 0) root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.05f, Height = 0.04f, RadialSegments = 6, Rings = 3 }, MaterialOverride = leaf, Position = outward * r * 0.55f + new Vector3(0, len * 0.8f, 0) });
                }
                root.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = radius * 0.5f, OuterRadius = radius * 0.5f + 0.045f, Rings = 16, RingSegments = 6 }, MaterialOverride = bark, Position = new Vector3(0, h * 0.3f, 0), RotationDegrees = new Vector3(12, 0, 8) });
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
            }
            case "blessed":
                root.AddChild(Motes(new Color(1f, 0.85f, 0.4f), 2.4f, 16, 1.8f, radius * 0.7f, h * 0.9f, new Vector3(0, 0.35f, 0), 0.06f, 0.15f, true));
                return new Effect(root, new Color(1f, 0.85f, 0.4f, 0.08f), false, false, false);
            case "burning":
                root.AddChild(Motes(new Color(1f, 0.45f, 0.08f), 3.2f, 36, 0.7f, radius * 0.45f, h * 0.6f, new Vector3(0, 2.6f, 0), 0.26f, 0.5f));
                root.AddChild(Motes(new Color(1f, 0.85f, 0.3f), 4f, 12, 0.9f, radius * 0.5f, h * 0.6f, new Vector3(0, 3.2f, 0), 0.04f, 1.2f));
                root.AddChild(new Flicker { LightColor = new Color(1f, 0.5f, 0.15f), OmniRange = 4f, Position = new Vector3(0, h * 0.6f, 0), BaseEnergy = 2.2f, ShadowEnabled = false });
                return new Effect(root, new Color(1f, 0.4f, 0.1f, 0.2f), false, false, false);
            case "charmed":
                root.AddChild(Motes(new Color(1f, 0.4f, 0.75f), 2.2f, 8, 1.6f, radius * 0.4f, 0.2f, new Vector3(0, 0.4f, 0), 0.11f, 0.2f, true, true, h + 0.05f));
                return new Effect(root, new Color(1f, 0.4f, 0.7f, 0.08f), false, false, false);
            case "paralyzed":
                root.AddChild(Motes(new Color(0.6f, 0.8f, 1f), 3f, 10, 0.35f, radius * 0.6f, h * 0.8f, Vector3.Zero, 0.07f, 0.05f, true));
                return new Effect(root, new Color(0.6f, 0.8f, 1f, 0.18f), false, false, true);
            case "petrified":
                return new Effect(null, new Color(0.5f, 0.5f, 0.5f, 0.95f), false, false, true);
            case "sleeping":
                root.AddChild(Motes(new Color(0.7f, 0.8f, 1f), 1.8f, 4, 2.4f, 0.06f, 0.1f, new Vector3(0.12f, 0.35f, 0), 0.14f, 0.12f, true, true, h * 0.5f + 0.3f));
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
            case "hasted":
                root.AddChild(Motes(new Color(1f, 0.95f, 0.5f), 2.6f, 18, 0.5f, radius * 0.6f, 0.12f, new Vector3(0, 2.2f, 0), 0.05f, 0.6f, false, true, 0.05f));
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
            case "cursed":
                root.AddChild(Motes(new Color(0.6f, 0.2f, 0.9f), 2f, 12, 1.8f, radius * 0.6f, h * 0.8f, new Vector3(0, -0.25f, 0), 0.1f, 0.1f));
                return new Effect(root, new Color(0.45f, 0.15f, 0.7f, 0.16f), false, false, false);
            case "concentrating":
            {
                var spin = new Spinner { Position = new Vector3(0, 0.06f, 0), Speed = 0.9f };
                spin.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = radius * 0.92f, OuterRadius = radius * 0.92f + 0.022f, Rings = 40, RingSegments = 4 }, MaterialOverride = CharMaterials.Flat(new Color(0.3f, 0.6f, 1f), 0.5f, 0, 0, new Color(0.35f, 0.65f, 1f), 3f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                root.AddChild(spin);
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
            }
            case "blinded":
                root.AddChild(Motes(new Color(0.02f, 0.02f, 0.03f, 0.85f), 1f, 6, 1.2f, 0.07f, 0.03f, Vector3.Zero, 0.22f, 0.02f, false, false, h * 0.91f));
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
            default:
                root.AddChild(Motes(new Color(0.8f, 0.8f, 0.9f), 1.5f, 8, 1.5f, radius * 0.5f, h * 0.8f, new Vector3(0, 0.2f, 0), 0.06f));
                return new Effect(root, new Color(0, 0, 0, 0), false, false, false);
        }
    }

    static StandardMaterial3D StarBillboard(Color c, float energy) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        AlbedoTexture = Star(), AlbedoColor = new Color(c.R * energy, c.G * energy, c.B * energy), BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true,
    };
}

public partial class Spinner : Node3D
{
    public float Speed = 2f;
    public override void _Process(double delta) => RotateY(Speed * (float)delta);
}

public partial class Flicker : OmniLight3D
{
    public float BaseEnergy = 2f;
    double _t;
    public override void _Process(double delta)
    {
        _t += delta;
        LightEnergy = BaseEnergy * (0.8f + 0.2f * Mathf.Sin((float)_t * 17f) * Mathf.Sin((float)_t * 7.3f + 1f));
    }
}
