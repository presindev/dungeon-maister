using System;
using Godot;
using static DmGame.Actors.Vfx.VfxInstance;

namespace DmGame.Actors.Vfx;

/// <summary>Druidic magic: the change of shape, grasping vines, and what stays in the world once called (sphere, beam, storm, spirit pack).</summary>
public static partial class VfxLibrary
{
    static readonly Color LeafC = new(0.35f, 0.85f, 0.25f), BarkC = new(0.16f, 0.1f, 0.05f);

    /// <summary>Leaves and light close round somebody; at the impact moment the body inside is another.</summary>
    private static void Shapeshift(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? LeafC;
        Anchor(fx, p, p.Target);
        float s = c.S;
        for (int k = 0; k < 2; k++)
            fx.Emit(new P
            {
                Tex = VfxTextures.Shard, Add = false, Energy = 1.1f, Local = true, Amount = 80, Life = 1.05f, Explosive = 0.25f, Shape = 2, Radius = 1.0f * s, RingHeight = 1.7f * s, RingInner = 0.7f * s,
                Dir = Up, Spread = 30f, Vel = 0.8f, Tangential = 7f, Radial = -2.4f, Size = 0.36f, SizeVar = 0.5f, Spin = 260f, Turbulence = 0.4f, Ramp = InOutRamp,
                Color = k == 0 ? new Color(0.2f, 0.42f, 0.1f) : new Color(0.55f, 0.45f, 0.12f),
            }, Up * 0.95f * s);
        fx.Emit(new P { Tex = VfxTextures.Star, Local = true, Amount = 24, Life = 0.9f, Explosive = 0.3f, Shape = 2, Radius = 0.9f * s, RingHeight = 1.2f, Dir = Up, Spread = 20f, Vel = 1.6f, Tangential = 5f, Size = 0.1f, Color = col, Energy = 4f, Ramp = InOutRamp }, Up * 0.6f * s);
        var ring = fx.Ground(MakeRingMaterial(col, 0.9f, 0.8f, 0.05f, runes: 0.5f, spin: 2f), 2.6f * s, Up * 0.04f);
        fx.Track(0f, impact + 0.5f, u => { Set(ring, "alpha", InOut(u)); if (u >= 1f) ring.QueueFree(); });
        fx.At(impact - 0.08f, () =>
        {
            StarPop(fx, fx.GlobalPosition + Up * 0.9f * s, col.Lerp(Colors.White, 0.3f), 2.6f * s, 0.35f, 1.3f, VfxTextures.Dot);
            RingPulse(fx, fx.GlobalPosition, col, 4f * s, 0.5f, 0.15f, 0.92f, 1.3f);
        });
        fx.Flash(Up * 1.0f, col, 4f, 5f, impact + 0.5f);
        fx.Life = impact + 1.2f;
    }

    /// <summary>Thorny stems out of the ground, curling over whoever stands there.</summary>
    private static void Vines(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        bool spell = p.Color is null;
        float reach = 2.6f * c.S;
        var stem = new StandardMaterial3D { AlbedoColor = new Color(0.24f, 0.36f, 0.11f), Roughness = 0.8f };
        var leaf = new StandardMaterial3D { AlbedoColor = new Color(0.36f, 0.6f, 0.15f), Roughness = 0.7f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        int n = 34;
        for (int i = 0; i < n; i++)
        {
            float ang = i * 2.399f, r = reach * MathF.Sqrt((i + 0.5f) / n);
            var foot = fx.Put(new Node3D(), p.Target + new Vector3(MathF.Cos(ang) * r, 0, MathF.Sin(ang) * r));
            foot.Rotation = new Vector3(0, ang * 1.7f, 0);
            float h = Mathf.Lerp(0.9f, 1.5f, (i * 37 % 11) / 10f), curl = Mathf.Lerp(0.5f, 1.3f, (i * 53 % 13) / 12f);
            const int seg = 7;
            var at = Vector3.Zero;
            for (int k = 0; k < seg; k++)
            {
                float bend = curl * (k + 1) / seg * 1.9f;
                var next = at + new Vector3(MathF.Sin(bend) * 1f, MathF.Cos(bend), 0.25f * MathF.Sin(k * 1.4f)) * h / seg;
                float thick = Mathf.Lerp(0.075f, 0.016f, k / (float)seg);
                var d = next - at;
                var m = fx.MeshNode(new CylinderMesh { BottomRadius = thick, TopRadius = thick * 0.8f, Height = d.Length() * 1.15f, RadialSegments = 6, Rings = 1 }, stem, (at + next) * 0.5f, foot);
                var y = d.Normalized(); var x = y.Cross(Vector3.Back).Normalized();
                m.Basis = new Basis(x, y, x.Cross(y));
                if (k is 2 or 4 or 6)
                {
                    var l = fx.MeshNode(new PrismMesh { Size = new Vector3(0.16f, 0.27f, 0.008f) }, leaf, next + new Vector3(0, 0.03f, 0.05f * (k - 4)), foot);
                    l.Rotation = new Vector3(k * 0.9f, k * 2.1f, 0.7f);
                }
                at = next;
            }
            float delay = r / reach * 0.25f, hold = spell ? 2.2f : 0.9f;
            foot.Scale = Vector3.One * 0.001f;
            fx.Track(delay, impact + hold + 0.5f, u =>
            {
                float grow = EaseOut(Mathf.Clamp(u * 4f, 0f, 1f)) * Mathf.Clamp((1f - u) * 6f, 0f, 1f);
                foot.Scale = new Vector3(0.5f + 0.5f * grow, grow, 0.5f + 0.5f * grow) + Vector3.One * 0.001f;
            });
        }
        SmokePuff(fx, p.Target + Up * 0.15f, new Color(0.25f, 0.18f, 0.1f, 0.4f), 1.1f * c.S, 14, 0.9f, 1.6f, reach * 0.5f);
        var ring = fx.Ground(MakeRingMaterial(LeafC, 0.6f, 0.88f, 0.04f, runes: 0.35f, fill: 0.05f), reach * 2.2f, p.Target + Up * 0.04f);
        fx.Track(0f, 1.4f, u => { Set(ring, "alpha", InOut(u)); if (u >= 1f) ring.QueueFree(); });
        if (!spell)
            fx.Emit(new P { Tex = VfxTextures.Star, Amount = 40, Life = 1.3f, Explosive = 0.4f, Shape = 2, Radius = reach * 0.9f, RingInner = 0f, Dir = Up, Spread = 15f, Vel = 1.3f, Size = 0.14f, Color = p.Color!.Value, Energy = 4f, Ramp = InOutRamp }, p.Target + Up * 0.3f);
        fx.Life = impact + 3.4f;
    }

    /// <summary>A rolling ball of fire that keeps burning where it is sent.</summary>
    private static void FlamingSphere(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(1f, 0.42f, 0.1f);
        Anchor(fx, p, p.Target);
        var pivot = fx.Put(new Node3D(), Up * 0.62f);
        var m = Mat("fire", ("tint", col), ("energy", 1.0f), ("progress", 0.25f));
        var ball = fx.MeshNode(new SphereMesh { Radius = 0.62f, Height = 1.24f, RadialSegments = 48, Rings = 24 }, m, Vector3.Zero, pivot);
        fx.MeshNode(new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 32, Rings = 16 }, new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.03f, 0.01f), Roughness = 1f, EmissionEnabled = true, Emission = new Color(0.9f, 0.2f, 0.03f), EmissionEnergyMultiplier = 0.7f }, Vector3.Zero, ball);
        fx.Emit(new P { Tex = VfxTextures.Flame, Amount = 26, Life = 0.7f, OneShot = false, Explosive = 0f, Shape = 1, Radius = 0.45f, Dir = Up, Spread = 25f, Vel = 1.5f, Size = 0.6f, ScaleCurve = Pop, Ramp = FireRamp(col), Energy = 2f }, Vector3.Zero, pivot);
        fx.Emit(new P { Tex = VfxTextures.Spark, Amount = 14, Life = 1.1f, OneShot = false, Explosive = 0f, Shape = 1, Radius = 0.4f, Dir = Up, Spread = 40f, Vel = 1.6f, Size = 0.035f, Color = new Color(1f, 0.6f, 0.2f), Energy = 5f, Ramp = FadeRamp, Turbulence = 0.5f }, Up * 0.3f, pivot);
        var lamp = fx.Lamp(Up * 0.5f, col, 0f, 8f, pivot);
        Vector3 last = fx.GlobalPosition;
        fx.Loop(t =>
        {
            float a = fx.Intro;
            pivot.Scale = Vector3.One * Mathf.Max(0.01f, EaseOut(a)) * c.S;
            var step = fx.GlobalPosition - last; last = fx.GlobalPosition;
            if (step.LengthSquared() > 1e-6f) ball.Rotate(new Vector3(step.Z, 0, -step.X).Normalized(), step.Length() / 0.62f);
            Set(ball, "progress", Mathf.Lerp(0.9f, 0.28f, a));
            lamp.LightEnergy = (2.4f + 0.35f * MathF.Sin(t * 17f) + 0.25f * MathF.Sin(t * 29f)) * a;
        });
    }

    /// <summary>A shaft of moonlight.</summary>
    private static void Moonbeam(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.62f, 0.78f, 1f);
        Anchor(fx, p, p.Target);
        float r = 1.9f * c.S, h = 9f;
        var outer = Beam(fx, Vector3.Zero, Up * h, r, Mat("beam", ("color", col), ("core", col), ("energy", 0.55f), ("alpha", 0f), ("scroll", -0.35f), ("noise_scale", 1.6f), ("sharp", 0.8f), ("fade_start", 0.01f), ("fade_end", 0.5f)));
        var inner = Beam(fx, Vector3.Zero, Up * h, r * 0.62f, Mat("beam", ("color", col), ("core", Colors.White), ("energy", 0.5f), ("alpha", 0f), ("scroll", -0.6f), ("noise_scale", 2.4f), ("sharp", 1.2f), ("fade_start", 0.01f), ("fade_end", 0.6f)));
        var pool = fx.Ground(MakeRingMaterial(col, 1.1f, 0.88f, 0.05f, runes: 0.35f, fill: 0.32f, spin: 0.25f), r * 2.25f, Up * 0.05f);
        fx.Emit(new P { Tex = VfxTextures.Star, Local = true, Amount = 26, Life = 3.2f, OneShot = false, Explosive = 0f, Shape = 2, Radius = r * 0.85f, RingInner = 0f, RingHeight = 4f, Dir = Vector3.Down, Spread = 15f, Vel = 0.35f, Size = 0.07f, Color = col.Lerp(Colors.White, 0.5f), Energy = 2.5f, Ramp = InOutRamp }, Up * 2.4f);
        var lamp = fx.Lamp(Up * 2.6f, col, 0f, 6.5f);
        fx.Loop(t =>
        {
            float a = fx.Intro * (0.92f + 0.08f * MathF.Sin(t * 1.3f));
            Set(outer, "alpha", 0.42f * a); Set(inner, "alpha", 0.36f * a); Set(pool, "alpha", 0.75f * a);
            lamp.LightEnergy = 2.2f * a;
        });
    }

    /// <summary>A lid of cloud over the place, lit from within now and then.</summary>
    private static void StormCloud(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        Anchor(fx, p, p.Target);
        const float high = 6.2f;
        foreach (var (amount, size, shade, box) in new[] { (22, 3.4f, 0.10f, 2.6f), (16, 2.4f, 0.2f, 1.9f) })
            fx.Emit(new P { Tex = VfxTextures.Smoke2, Add = false, Energy = 1f, Local = true, Amount = amount, Life = 5f, OneShot = false, Explosive = 0f, Shape = 3, Box = new Vector3(box, 0.35f, box) * c.S, Vel = 0.25f, Dir = Vector3.Right, Spread = 180f, Flat = 1f, Tangential = 0.15f,
                Size = size * c.S, SizeVar = 0.4f, Color = new Color(shade, shade * 1.06f, shade * 1.25f, 0.55f), Ramp = InOutRamp, Spin = 12f }, Up * high);
        var col = new Color(0.55f, 0.72f, 1f);
        var glow = fx.Glow(VfxTextures.Dot, col, 1.4f, 5f * c.S, Up * (high - 0.1f));
        var lamp = fx.Lamp(Up * (high - 1.2f), col, 0f, 10f);
        fx.Loop(t =>
        {
            float f = MathF.Max(0f, MathF.Sin(t * 2.1f) * MathF.Sin(t * 5.3f + 1f) * MathF.Sin(t * 13f) - 0.25f) * 1.6f * fx.Intro;
            SetGlow(glow, col, 1.4f, f * 0.6f);
            lamp.LightEnergy = 5f * f;
        });
    }

    /// <summary>One bolt out of the sky.</summary>
    private static void LightningStrike(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.5f, 0.7f, 1f);
        var foot = p.Target + Up * 0.05f;
        for (int i = 0; i < 3; i++) Fork(fx, p.Target + new Vector3(0.7f - i * 0.6f, 6.4f, 0.3f * i), foot, 0.075f * c.S, col, i * 0.07f, 0.22f, 0.32f, 2);
        fx.At(impact, () =>
        {
            StarPop(fx, foot + Up * 0.4f, col.Lerp(Colors.White, 0.5f), 2.6f * c.S, 0.25f, 5f);
            RingPulse(fx, p.Target, col, 5f * c.S, 0.45f, 0.1f, 0.92f, 3f);
            Sparks(fx, foot, col.Lerp(Colors.White, 0.5f), Up, 100f, 40, 8f, 0.045f, 0.55f, -9f);
            SmokePuff(fx, foot + Up * 0.1f, new Color(0.1f, 0.1f, 0.12f, 0.45f), 1.2f, 10, 1.1f, 1.4f, 0.5f);
            fx.Flash(foot + Up * 1.2f, col, 12f, 12f, 0.45f);
            p.CameraShake?.Invoke(0.35f);
        });
        fx.Life = impact + 1.6f;
    }

    /// <summary>Three wolves made of moonlight, running their circle.</summary>
    private static void SpiritPack(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        Anchor(fx, p, p.Target);
        var col = p.Color ?? new Color(0.5f, 0.9f, 0.75f);
        const float r = 1.55f;
        var pack = new ActorView[3];
        for (int i = 0; i < pack.Length; i++)
        {
            var w = pack[i] = new ActorView { Name = "Spirit" + i, TopLevel = true };
            fx.AddChild(w);
            w.ConfigureKind("wolf", (ulong)(7 + i), "Spirit");
            Spectral(w, col);
            w.SnapTo(fx.GlobalPosition + Around(i * MathF.Tau / 3f, r));
        }
        fx.Emit(new P { Tex = VfxTextures.Dot, Amount = 26, Life = 1.4f, OneShot = false, Explosive = 0f, Shape = 2, Radius = r, RingInner = r * 0.6f, Dir = Up, Spread = 20f, Vel = 0.5f, Tangential = 1.5f, Size = 0.1f, Color = col, Energy = 2f, Ramp = InOutRamp }, Up * 0.2f);
        var lamp = fx.Lamp(Up * 0.9f, col, 0f, 5f);
        fx.Loop(t =>
        {
            float a = fx.Intro;
            lamp.LightEnergy = 1.2f * a;
            for (int i = 0; i < pack.Length; i++)
            {
                var w = pack[i];
                if (!GodotObject.IsInstanceValid(w)) continue;
                w.Visible = a > 0.05f;
                if (w.IsMoving) continue;
                // a quarter of the circle at a time, so that the ring follows wherever the pack is sent
                var from = w.GlobalPosition - fx.GlobalPosition;
                float at = MathF.Atan2(from.Z, from.X);
                var path = new Vector3[7];
                path[0] = w.GlobalPosition;
                for (int k = 1; k < 7; k++) path[k] = fx.GlobalPosition + Around(at + k * MathF.PI / 12f, r);
                _ = w.MoveAlong(path);
            }
        });
        // alpha-mixed and not additive: a spirit has to show on snow as well as in a cellar
        static void Spectral(Node n, Color col)
        {
            foreach (var child in n.GetChildren()) Spectral(child, col);
            if (n is not MeshInstance3D mi) return;
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            mi.MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(col.R * 0.04f, col.G * 0.13f, col.B * 0.15f, 0.88f), Transparency = BaseMaterial3D.TransparencyEnum.AlphaDepthPrePass, Roughness = 0.6f,
                EmissionEnabled = true, Emission = col, EmissionEnergyMultiplier = 0.1f, RimEnabled = true, Rim = 1f, RimTint = 0.2f,
            };
        }
        static Vector3 Around(float ang, float r) => new(MathF.Cos(ang) * r, 0, MathF.Sin(ang) * r);
    }
}
