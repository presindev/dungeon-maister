using System;
using System.Collections.Generic;
using Godot;
using static DmGame.Actors.Vfx.VfxInstance;

namespace DmGame.Actors.Vfx;

public static partial class VfxLibrary
{
    private static readonly Color FireC = new(1f, 0.45f, 0.1f);
    private static readonly Color FrostC = new(0.5f, 0.82f, 1f);
    private static readonly Color RadiantC = new(1f, 0.86f, 0.5f);
    private static readonly Color ArcaneC = new(0.55f, 0.42f, 1f);
    private static readonly Color HealC = new(0.4f, 1f, 0.5f);
    private static readonly Color GoldC = new(1f, 0.78f, 0.3f);
    private static readonly Color WardC = new(0.35f, 0.6f, 1f);
    private static readonly Color MistC = new(0.55f, 0.95f, 0.9f);
    private static readonly Vector3 Up = Vector3.Up;

    private static float EaseOut(float u) => 1f - (1f - u) * (1f - u);
    private static float InOut(float u, float a = 0.15f, float b = 0.6f) => Mathf.Clamp(u / a, 0f, 1f) * Mathf.Clamp((1f - u) / (1f - b), 0f, 1f);
    private static void Set(MeshInstance3D m, string name, Variant v) { if (GodotObject.IsInstanceValid(m) && m.MaterialOverride is ShaderMaterial sm) sm.SetShaderParameter(name, v); }

    /// <summary>Anchors the effect on Follow (or the given point) so child positions are local to the actor.</summary>
    private static void Anchor(VfxInstance fx, VfxParams p, Vector3 at)
    {
        fx.GlobalPosition = p.Follow != null && GodotObject.IsInstanceValid(p.Follow) ? p.Follow.GlobalPosition : at;
        fx.Follow = p.Follow;
    }

    // ------------------------------------------------------------------ shared pieces

    private static void StarPop(VfxInstance fx, Vector3 pos, Color col, float size, float dur = 0.22f, float energy = 8f, Texture2D? tex = null, Node3D? parent = null)
    {
        var g = fx.Glow(tex ?? VfxTextures.Star, col, energy, size, pos, parent);
        fx.Tween(dur, u =>
        {
            if (!GodotObject.IsInstanceValid(g)) return;
            g.Scale = Vector3.One * Mathf.Lerp(0.35f, 1.2f, EaseOut(u));
            SetGlow(g, col, energy, 1f - u * u);
            if (u >= 1f) g.QueueFree();
        });
    }

    private static void Sparks(VfxInstance fx, Vector3 pos, Color col, Vector3 dir, float spread, int amount = 22, float vel = 7f, float size = 0.05f, float life = 0.4f, float gravity = -9f)
        => fx.Emit(new P { Tex = VfxTextures.Spark, Amount = amount, Life = life, Align = true, Size = size, Stretch = 6f, Vel = vel, VelVar = 0.7f, Dir = dir, Spread = spread, Gravity = new Vector3(0, gravity, 0), Color = col, Energy = 7f, Ramp = FadeRamp, ScaleCurve = Shrink }, pos);

    private static void SmokePuff(VfxInstance fx, Vector3 pos, Color col, float size, int amount = 10, float life = 0.8f, float vel = 1.2f, float radius = 0.1f)
        => fx.Emit(new P { Tex = VfxTextures.Smoke, Add = false, Energy = 1f, Amount = amount, Life = life, Size = size, ScaleCurve = Grow, Color = col, Ramp = InOutRamp, Vel = vel, Spread = 180f, Damping = 1.5f, Shape = 1, Radius = radius, Spin = 40f }, pos);

    private static MeshInstance3D RingPulse(VfxInstance fx, Vector3 pos, Color col, float size, float dur, float r0 = 0.1f, float r1 = 0.92f, float energy = 4f, float fill = 0f, float delay = 0f, float width = 0.1f)
    {
        var ring = fx.Ground(MakeRingMaterial(col, energy, r0, width, fill: fill), size, pos + Up * 0.04f);
        Set(ring, "alpha", 0f);
        fx.Tween(dur, u =>
        {
            Set(ring, "radius", Mathf.Lerp(r0, r1, EaseOut(u)));
            Set(ring, "width", Mathf.Lerp(width, width * 0.35f, u));
            Set(ring, "alpha", (1f - u) * Mathf.Clamp(u * 12f, 0f, 1f));
            if (u >= 1f && GodotObject.IsInstanceValid(ring)) ring.QueueFree();
        }, delay);
        return ring;
    }

    private static void FireImpact(VfxInstance fx, Vector3 pos, Color col, float s, Vector3 back)
    {
        StarPop(fx, pos, new Color(1f, 0.85f, 0.6f), 1.6f * s, 0.2f, 9f);
        StarPop(fx, pos, col, 1.3f * s, 0.35f, 5f, VfxTextures.FireBurst);
        Sparks(fx, pos, col.Lerp(Colors.White, 0.3f), (back + Up).Normalized(), 75f, 26, 6f * s);
        fx.Emit(new P { Tex = VfxTextures.Flame, Amount = 14, Life = 0.45f, Size = 0.7f * s, ScaleCurve = Pop, Ramp = FireRamp(col), Energy = 4f, Vel = 1.6f, Spread = 180f, Damping = 2f }, pos);
        SmokePuff(fx, pos, new Color(0.1f, 0.09f, 0.09f, 0.45f), 0.9f * s, 8, 1.0f, 0.8f);
        fx.Flash(pos, col, 7f, 6f * s, 0.45f);
    }

    private static Node3D MakeArrow()
    {
        var root = new Node3D();
        var wood = new StandardMaterial3D { AlbedoColor = new Color(0.45f, 0.3f, 0.18f), Roughness = 0.8f };
        var steel = new StandardMaterial3D { AlbedoColor = new Color(0.7f, 0.72f, 0.75f), Metallic = 0.9f, Roughness = 0.35f };
        var feather = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.82f, 0.75f), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var rot = new Vector3(-MathF.PI / 2f, 0, 0);
        root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.011f, BottomRadius = 0.011f, Height = 0.76f, RadialSegments = 6, Rings = 1 }, MaterialOverride = wood, Rotation = rot });
        root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.028f, Height = 0.1f, RadialSegments = 6, Rings = 1 }, MaterialOverride = steel, Rotation = rot, Position = new Vector3(0, 0, -0.43f) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.07f, 0.003f, 0.15f) }, MaterialOverride = feather, Position = new Vector3(0, 0, 0.3f) });
        root.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.003f, 0.07f, 0.15f) }, MaterialOverride = feather, Position = new Vector3(0, 0, 0.3f) });
        return root;
    }

    private static MeshInstance3D Beam(VfxInstance fx, Vector3 a, Vector3 b, float radius, ShaderMaterial m, Node3D? parent = null)
    {
        var d = b - a;
        float len = MathF.Max(0.01f, d.Length());
        var y = d / len;
        var x = (MathF.Abs(y.Y) > 0.95f ? Vector3.Right : Up).Cross(y).Normalized();
        var z = x.Cross(y);
        var mi = fx.MeshNode(new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 1f, RadialSegments = 20, Rings = 1, CapTop = false, CapBottom = false }, m, (a + b) * 0.5f, parent);
        mi.Basis = new Basis(x * radius, y * len, z * radius);
        return mi;
    }

    /// <summary>Glowing streak behind a projectile carrier (which looks down -Z).</summary>
    private static void Tail(VfxInstance fx, Node3D proj, float length, float radius, Color col, float energy = 5f)
        => Beam(fx, Vector3.Zero, new Vector3(0, 0, length), radius, Mat("beam", ("color", col), ("core", Colors.White.Lerp(col, 0.3f)), ("energy", energy), ("alpha", 1f), ("scroll", -6f), ("noise_scale", 3f), ("sharp", 1.5f), ("fade_start", 0.03f), ("fade_end", 0.97f)), proj);

    // ------------------------------------------------------------------ weapons

    private static void MeleeSlash(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(1f, 0.93f, 0.78f);
        var m = Mat("slash", ("color", col), ("energy", 8f), ("progress", 0f), ("alpha", 1f));
        float size = 2.7f * c.S;
        var q = fx.MeshNode(new QuadMesh { Size = new Vector2(size, size) }, m, c.O + Up * (p.OriginHeight * 0.92f) + c.Dir * 0.35f);
        var side = c.Right.Rotated(c.Dir, Mathf.DegToRad(-16f));
        q.Basis = new Basis(c.Dir, side, c.Dir.Cross(side));
        // Upright band on the same arc, so the swing still reads when the camera is in the plane of the quad.
        float wallHalf = 0.16f * c.S;
        var wm = Mat("slash", ("color", col), ("energy", 8f), ("progress", 0f), ("alpha", 1f), ("wall", true), ("wall_half", wallHalf));
        var wall = fx.MeshNode(new CylinderMesh { TopRadius = size * 0.39f, BottomRadius = size * 0.39f, Height = wallHalf * 2f, RadialSegments = 40, Rings = 1, CapTop = false, CapBottom = false }, wm, q.Position);
        var n = c.Dir.Cross(side);
        wall.Basis = new Basis(c.Dir, n, c.Dir.Cross(n));
        fx.Track(0f, 0.3f, u =>
        {
            float a = 1f - Mathf.Clamp((u - 0.55f) / 0.45f, 0f, 1f);
            Set(q, "progress", EaseOut(u)); Set(q, "alpha", a);
            Set(wall, "progress", EaseOut(u)); Set(wall, "alpha", a);
        });
        fx.At(impact, () => Sparks(fx, c.O + Up * p.OriginHeight * 0.9f + c.Dir * 1.1f * c.S, col, (c.Dir - c.Right * 0.6f + Up * 0.4f).Normalized(), 35f, 8, 5f, 0.035f, 0.25f));
        fx.Life = 0.9f;
    }

    private static void HitSparks(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(1f, 0.8f, 0.45f);
        StarPop(fx, c.Hit, Colors.White.Lerp(col, 0.4f), 1.3f * c.S, 0.16f, 9f);
        Sparks(fx, c.Hit, col, (Up - c.Dir * 0.7f).Normalized(), 70f, 24, 7f * c.S);
        fx.Flash(c.Hit, col, 4f, 4f, 0.2f);
        fx.Life = 1f;
    }

    private static void ImpactPuff(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.82f, 0.8f, 0.74f, 0.55f);
        SmokePuff(fx, c.Hit, col, 1.1f * c.S, 14, 0.75f, 2.0f, 0.15f);
        fx.Emit(new P { Tex = VfxTextures.Shard, Add = false, Energy = 1f, Amount = 10, Life = 0.5f, Size = 0.07f, Vel = 3.5f, Dir = (Up - c.Dir).Normalized(), Spread = 70f, Gravity = new Vector3(0, -9f, 0), Color = new Color(col.R, col.G, col.B, 0.9f), Ramp = FadeRamp, Spin = 300f }, c.Hit);
        StarPop(fx, c.Hit, new Color(1f, 1f, 1f), 0.7f * c.S, 0.12f, 3f, VfxTextures.Dot);
        fx.Life = 1.2f;
    }

    private static void Arrow(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        float lift = c.Dist * 0.03f;
        Vector3 Path(float u) => c.Hand.Lerp(c.Hit, u) + Up * MathF.Sin(u * MathF.PI) * lift;
        var proj = fx.Projectile(c.Hand, c.Hit, 0f, impact, Path, () =>
        {
            var stuck = fx.Put(MakeArrow(), c.Hit - c.Dir * 0.25f);
            stuck.Basis = Basis.LookingAt(c.Dir + Up * -0.05f, Up);
            fx.Tween(0.12f, u => { if (GodotObject.IsInstanceValid(stuck)) stuck.Rotation += new Vector3(MathF.Sin(u * 30f) * 0.02f * (1f - u), 0, 0); });
            fx.After(0.9f, () => stuck.QueueFree());
            SmokePuff(fx, c.Hit, new Color(0.85f, 0.82f, 0.75f, 0.4f), 0.45f, 6, 0.5f, 0.9f);
            Sparks(fx, c.Hit, new Color(1f, 0.9f, 0.7f), (Up - c.Dir).Normalized(), 60f, 8, 4f, 0.03f, 0.25f);
        });
        proj.AddChild(MakeArrow());
        Tail(fx, proj, 1.4f, 0.025f, p.Color ?? new Color(0.9f, 0.95f, 1f), 2f);
        fx.Emit(new P { Amount = 36, Life = 0.22f, OneShot = false, Explosive = 0f, Size = 0.07f, Vel = 0f, Color = p.Color ?? new Color(1f, 1f, 1f, 0.55f), Energy = 1.6f, ScaleCurve = Shrink }, Vector3.Zero, proj);
        fx.Life = impact + 1.3f;
    }

    // ------------------------------------------------------------------ attack spells

    private static void FireBolt(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? FireC;
        var proj = fx.Projectile(c.Hand, c.Hit, 0f, impact, null, () => FireImpact(fx, c.Hit, col, c.S, -c.Dir));
        fx.Glow(VfxTextures.Dot, col, 7f, 0.75f * c.S, Vector3.Zero, proj);
        fx.Glow(VfxTextures.Dot, new Color(1f, 0.95f, 0.8f), 10f, 0.3f * c.S, Vector3.Zero, proj);
        fx.Emit(new P { Tex = VfxTextures.Flame, Amount = 48, Life = 0.38f, OneShot = false, Explosive = 0f, Ramp = FireRamp(col), Energy = 4f, Size = 0.5f * c.S, ScaleCurve = Shrink }.Smear(20f * p.Speed), Vector3.Zero, proj);
        fx.Emit(new P { Amount = 26, Life = 0.6f, OneShot = false, Explosive = 0f, Color = col, Energy = 7f, Size = 0.06f, Vel = 1.4f, Gravity = new Vector3(0, -3f, 0), Ramp = FadeRamp }, Vector3.Zero, proj);
        fx.Lamp(Vector3.Zero, col, 3f, 5f, proj);
        Tail(fx, proj, 1.8f * c.S, 0.15f * c.S, col, 5f);
        StarPop(fx, c.Hand, col, 0.9f * c.S, 0.15f, 6f);
        fx.Life = impact + 1.7f;
    }

    /// <summary>One jagged stroke of energy between two points: thin straight pieces with a wandering line, and side forks. It lives a tenth of a second.</summary>
    private static void Fork(VfxInstance fx, Vector3 from, Vector3 to, float radius, Color col, float at, float life, float wander, int forks = 2)
    {
        fx.At(at, () =>
        {
            float dist = from.DistanceTo(to);
            var dir = (to - from).Normalized();
            var side = dir.Cross(Mathf.Abs(dir.Y) < 0.95f ? Up : Vector3.Right).Normalized();
            var over = side.Cross(dir).Normalized();
            int n = Mathf.Clamp((int)(dist / 0.55f), 4, 16);
            var pieces = new List<MeshInstance3D>();
            Vector3 Off(float k) => side * ((float)GD.RandRange(-1.0, 1.0) * wander * k) + over * ((float)GD.RandRange(-1.0, 1.0) * wander * k);
            void Piece(Vector3 a, Vector3 b, float r, float e) =>
                pieces.Add(Beam(fx, a, b, r, Mat("beam", ("color", col), ("core", col.Lerp(Colors.White, 0.55f)), ("energy", e), ("alpha", 1f), ("scroll", 5f), ("noise_scale", 0.6f), ("sharp", 2.2f), ("fade_start", 0.01f), ("fade_end", 0.01f))));
            var p = from;
            for (int i = 1; i <= n; i++)
            {
                float u = i / (float)n;
                var next = i == n ? to : from.Lerp(to, u) + Off(Mathf.Sin(u * Mathf.Pi) * 0.7f + 0.3f);
                Piece(p, next, radius, 4.5f);
                if (forks > 0 && i > 1 && i < n && GD.Randf() < forks / (float)n * 2f) Piece(next, next + dir * dist * 0.08f + Off(3.2f), radius * 0.55f, 3f);
                p = next;
            }
            fx.Tween(life, u =>
            {
                foreach (var m in pieces) if (GodotObject.IsInstanceValid(m)) { if (u >= 1f) m.QueueFree(); else Set(m, "alpha", 1f - u * u); }
            });
        });
    }

    /// <summary>Eldritch Blast: violet force that leaps from the hand in jagged strokes, with a sick green light where it lands.</summary>
    private static void EldritchBlast(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.58f, 0.2f, 1f);
        var sick = new Color(0.3f, 0.95f, 0.55f);
        for (int i = 0; i < 5; i++) Fork(fx, c.Hand, c.Hit, 0.075f * c.S, i % 3 == 1 ? sick : col, i * 0.07f, 0.13f, 0.2f);
        StarPop(fx, c.Hand, col, 0.9f, 0.3f, 5f);
        fx.Flash(c.Hand, col, 3f, 4f, 0.4f);
        fx.At(impact, () =>
        {
            StarPop(fx, c.Hit, col, 1.5f * c.S, 0.3f, 6f);
            StarPop(fx, c.Hit, sick, 1.1f * c.S, 0.4f, 1.6f, VfxTextures.RingSoft);
            Sparks(fx, c.Hit, col.Lerp(Colors.White, 0.3f), -c.Dir, 70f, 26, 6f, 0.04f, 0.45f, -3f);
            fx.Flash(c.Hit, col, 6f, 6f, 0.45f);
        });
        fx.Life = impact + 1.4f;
    }

    /// <summary>Lightning: the same stroke in blue-white, straight and hard.</summary>
    private static void Lightning(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.45f, 0.7f, 1f);
        for (int i = 0; i < 4; i++) Fork(fx, c.Hand, c.Hit, 0.1f * c.S, col, i * 0.06f, 0.14f, 0.26f, 3);
        StarPop(fx, c.Hand, col, 1.2f, 0.2f, 7f);
        fx.At(impact, () =>
        {
            StarPop(fx, c.Hit, col.Lerp(Colors.White, 0.4f), 1.9f * c.S, 0.25f, 8f);
            Sparks(fx, c.Hit, col.Lerp(Colors.White, 0.5f), Up, 120f, 34, 7f, 0.04f, 0.5f, -5f);
            fx.Flash(c.Hit, col, 11f, 9f, 0.4f);
        });
        fx.Life = impact + 1.4f;
    }

    /// <summary>Green fire closes over whoever dared to strike.</summary>
    private static void HellishRebuke(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.4f, 1f, 0.25f);
        StarPop(fx, c.Hand, col, 0.9f, 0.2f, 6f);
        fx.At(impact, () => FireImpact(fx, c.Hit, col, c.S * 1.5f, Up));
        fx.Life = impact + 1.7f;
    }

    private static void MagicMissile(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? ArcaneC;
        StarPop(fx, c.Hand, col, 1.0f, 0.2f, 6f);
        for (int i = 0; i < 3; i++)
        {
            int k = i;
            var side = c.Right * (k - 1) * (1.2f + c.Dist * 0.08f) + Up * (0.7f + 0.45f * (k % 2));
            Vector3 p0 = c.Hand, p3 = c.Hit + c.Right * (k - 1) * 0.12f;
            Vector3 p1 = p0 + c.Dir * c.Dist * 0.25f + side, p2 = p3 - c.Dir * c.Dist * 0.3f + side * 0.5f;
            Vector3 Path(float u)
            {
                float v = 1f - u;
                return p0 * (v * v * v) + p1 * (3f * v * v * u) + p2 * (3f * v * u * u) + p3 * (u * u * u);
            }
            var proj = fx.Projectile(p0, p3, k * 0.11f, impact, Path, () =>
            {
                StarPop(fx, p3, col.Lerp(Colors.White, 0.5f), 1.1f * c.S, 0.2f, 8f);
                Sparks(fx, p3, col.Lerp(Colors.White, 0.3f), Up, 180f, 10, 3.5f, 0.035f, 0.3f, -2f);
                fx.Flash(p3, col, 3f, 4f, 0.25f);
            });
            fx.Glow(VfxTextures.Star, col, 8f, 0.6f * c.S, Vector3.Zero, proj);
            fx.Glow(VfxTextures.Dot, Colors.White, 9f, 0.18f * c.S, Vector3.Zero, proj);
            Tail(fx, proj, 1.1f, 0.07f * c.S, col, 6f);
            fx.Emit(new P { Amount = 64, Life = 0.45f, OneShot = false, Explosive = 0f, Size = 0.17f * c.S, Color = col, Energy = 5f, ScaleCurve = Shrink, Ramp = FadeRamp }.Smear(c.Dist / impact * 1.2f), Vector3.Zero, proj);
            fx.Emit(new P { Tex = VfxTextures.Star, Amount = 12, Life = 0.5f, OneShot = false, Explosive = 0f, Size = 0.14f, Vel = 0.7f, Color = col.Lerp(Colors.White, 0.5f), Energy = 5f, Ramp = FadeRamp }, Vector3.Zero, proj);
        }
        fx.Life = impact + 0.22f + 1.7f;
    }

    private static void RayOfFrost(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? FrostC;
        var core = Beam(fx, c.Hand, c.Hit, 0.07f * c.S, Mat("beam", ("color", col), ("core", Colors.White), ("energy", 6f), ("alpha", 0f), ("scroll", 7f), ("noise_scale", c.Dist * 1.2f), ("sharp", 1.6f), ("fade_start", 0.02f), ("fade_end", 0.02f)));
        var halo = Beam(fx, c.Hand, c.Hit, 0.2f * c.S, Mat("beam", ("color", col), ("core", col), ("energy", 2.5f), ("alpha", 0f), ("scroll", 4f), ("noise_scale", c.Dist * 0.8f), ("sharp", 2.5f), ("fade_start", 0.05f), ("fade_end", 0.05f)));
        fx.Track(0f, 0.85f, u =>
        {
            float a = Mathf.Clamp(u / 0.1f, 0f, 1f) * Mathf.Clamp((1f - u) / 0.35f, 0f, 1f);
            Set(core, "alpha", a); Set(halo, "alpha", a * 0.8f);
            if (u >= 1f) { core.QueueFree(); halo.QueueFree(); }
        });
        var mid = fx.Put(new Node3D(), (c.Hand + c.Hit) * 0.5f);
        mid.Basis = core.Basis.Orthonormalized();
        var shards = fx.Emit(new P { Tex = VfxTextures.Shard, Amount = 50, Life = 0.5f, OneShot = false, Explosive = 0f, Local = true, Shape = 3, Box = new Vector3(0.1f, c.Dist * 0.5f, 0.1f), Vel = 0.7f, Size = 0.13f, Color = col.Lerp(Colors.White, 0.4f), Energy = 5f, Ramp = FadeRamp, Gravity = new Vector3(0, -1f, 0), Spin = 200f }, Vector3.Zero, mid);
        fx.At(0.6f, () => shards.Emitting = false);
        StarPop(fx, c.Hand, col, 0.9f, 0.3f, 7f);
        fx.At(impact, () =>
        {
            StarPop(fx, c.Hit, Colors.White.Lerp(col, 0.3f), 1.6f * c.S, 0.5f, 8f);
            fx.Emit(new P { Tex = VfxTextures.Shard, Amount = 26, Life = 0.6f, Explosive = 0.6f, Align = true, Stretch = 3f, Size = 0.09f, Vel = 4.5f, VelVar = 0.7f, Dir = (Up - c.Dir * 0.5f).Normalized(), Spread = 85f, Gravity = new Vector3(0, -6f, 0), Color = Colors.White.Lerp(col, 0.5f), Energy = 6f, Ramp = FadeRamp }, c.Hit);
            fx.Emit(new P { Tex = VfxTextures.Smoke2, Amount = 12, Life = 1.2f, Explosive = 0.5f, Size = 1.0f * c.S, ScaleCurve = Grow, Color = new Color(col.R, col.G, col.B, 0.35f), Energy = 0.9f, Ramp = InOutRamp, Vel = 0.7f, Shape = 1, Radius = 0.3f }, c.Hit - Up * 0.3f);
            var ice = fx.Ground(MakeRingMaterial(col, 2.5f, 0.75f, 0.12f, fill: 0.5f, segments: 9f), 2.2f * c.S, p.Target + Up * 0.04f);
            fx.Tween(1.3f, u => { Set(ice, "alpha", InOut(u, 0.1f, 0.5f)); if (u >= 1f) ice.QueueFree(); });
            fx.Flash(c.Hit, col, 6f, 6f, 0.7f);
        });
        fx.Life = 2.2f;
    }

    private static void SacredFlame(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? RadiantC;
        float h = 5f, r = 0.55f * c.S;
        var warn = fx.Ground(MakeRingMaterial(col, 3f, 0.8f, 0.07f, runes: 0.7f, fill: 0.15f, spin: 2f), 2.2f * c.S, p.Target + Up * 0.04f);
        fx.Track(0f, 1.3f, u => { Set(warn, "alpha", InOut(u, 0.12f, 0.6f)); if (u >= 1f) warn.QueueFree(); });
        var m = Mat("beam", ("color", col), ("core", new Color(1f, 1f, 0.92f)), ("energy", 6f), ("alpha", 0f), ("scroll", -5f), ("noise_scale", 5f), ("sharp", 1.3f), ("fade_start", 0.02f), ("fade_end", 0.75f));
        var colm = Beam(fx, p.Target, p.Target + Up * h, r, m);
        var b0 = colm.Basis;
        fx.Track(impact - 0.25f, 1.15f, u =>
        {
            float w = u < 0.22f ? Mathf.Lerp(0.1f, 1.25f, u / 0.22f) : Mathf.Lerp(1.25f, 0.5f, (u - 0.22f) / 0.78f);
            colm.Basis = new Basis(b0.X * w, b0.Y, b0.Z * w);
            Set(colm, "alpha", Mathf.Clamp(u / 0.12f, 0f, 1f) * Mathf.Clamp((1f - u) / 0.6f, 0f, 1f));
            if (u >= 1f) colm.QueueFree();
        });
        fx.At(impact, () =>
        {
            RingPulse(fx, p.Target, col, 3.6f * c.S, 0.5f, 0.15f, 0.9f, 5f, 0.2f);
            StarPop(fx, c.Chest, new Color(1f, 0.97f, 0.85f), 2.2f * c.S, 0.3f, 8f);
            fx.Emit(new P { Tex = VfxTextures.Flame, Amount = 30, Life = 0.7f, Explosive = 0.7f, Shape = 2, Radius = 0.45f * c.S, RingInner = 0f, Dir = Up, Spread = 12f, Vel = 3.2f, Size = 0.6f * c.S, ScaleCurve = Shrink, Ramp = FireRamp(col), Energy = 4f }, p.Target + Up * 0.1f);
            fx.Emit(new P { Tex = VfxTextures.Star, Amount = 24, Life = 1.1f, Explosive = 0.7f, Shape = 2, Radius = 0.5f * c.S, RingInner = 0f, Dir = Up, Spread = 20f, Vel = 2.4f, Size = 0.13f, Color = col.Lerp(Colors.White, 0.4f), Energy = 6f, Ramp = FadeRamp }, p.Target + Up * 0.3f);
            fx.Flash(c.Chest + Up * 0.5f, col, 9f, 7f, 0.8f);
        });
        fx.Life = 2f;
    }

    private static void GuidingBolt(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? RadiantC;
        var white = new Color(1f, 0.98f, 0.9f);
        var proj = fx.Projectile(c.Hand, c.Hit, 0f, impact, null, () =>
        {
            StarPop(fx, c.Hit, white, 3.0f * c.S, 0.35f, 10f);
            StarPop(fx, c.Hit, col, 2.4f * c.S, 0.5f, 5f, VfxTextures.RingSoft);
            Sparks(fx, c.Hit, col.Lerp(Colors.White, 0.4f), Up, 180f, 34, 6f, 0.045f, 0.5f, -1.5f);
            fx.Flash(c.Hit, col, 9f, 7f, 0.6f);
            // The target keeps glittering: the "next attack has advantage" tell.
            fx.Emit(new P { Tex = VfxTextures.Star, Amount = 18, Life = 1.3f, Explosive = 0f, Shape = 1, Radius = 0.55f, Vel = 0.25f, Size = 0.16f, Color = white, Energy = 6f, Ramp = InOutRamp }, c.Hit);
            var halo = fx.Glow(VfxTextures.Dot, col, 2.5f, 2.2f * c.S, c.Hit);
            fx.Tween(1.4f, u => { SetGlow(halo, col, 2.5f, (1f - u) * 0.6f); if (u >= 1f && GodotObject.IsInstanceValid(halo)) halo.QueueFree(); });
        });
        fx.Glow(VfxTextures.Star, white, 10f, 1.1f * c.S, Vector3.Zero, proj);
        fx.Glow(VfxTextures.Dot, col, 6f, 0.7f * c.S, Vector3.Zero, proj);
        fx.Emit(new P { Amount = 90, Life = 0.5f, OneShot = false, Explosive = 0f, Size = 0.26f * c.S, Color = col, Energy = 5f, ScaleCurve = Shrink, Ramp = FadeRamp }.Smear(28f * p.Speed), Vector3.Zero, proj);
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 22, Life = 0.7f, OneShot = false, Explosive = 0f, Size = 0.13f, Vel = 0.9f, Color = white, Energy = 6f, Ramp = FadeRamp }, Vector3.Zero, proj);
        fx.Lamp(Vector3.Zero, col, 4f, 6f, proj);
        Tail(fx, proj, 2.6f, 0.13f * c.S, col, 6f);
        StarPop(fx, c.Hand, white, 1.2f, 0.18f, 8f);
        fx.Life = impact + 1.9f;
    }

    private static void BurningHands(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? FireC;
        float reach = 6f * c.S, life = 0.55f;
        var dir = (c.Dir + Up * 0.04f).Normalized();
        var flames = fx.Emit(new P { Tex = VfxTextures.Flame, Amount = 150, Life = life, OneShot = false, Explosive = 0f, Dir = dir, Spread = 22f, Vel = reach / life * 1.55f, VelVar = 0.35f, Damping = reach * 2.2f, Size = 1.5f * c.S, ScaleCurve = Grow, Ramp = FireRamp(col), Energy = 3.2f, Gravity = new Vector3(0, 1.5f, 0) }, c.Hand);
        var bursts = fx.Emit(new P { Tex = VfxTextures.FireBurst, Amount = 40, Life = life, OneShot = false, Explosive = 0f, Dir = dir, Spread = 20f, Vel = reach / life * 1.5f, VelVar = 0.3f, Damping = reach * 2.2f, Size = 1.9f * c.S, ScaleCurve = Grow, Ramp = FireRamp(col), Energy = 2.5f }, c.Hand);
        var embers = fx.Emit(new P { Tex = VfxTextures.Spark, Align = true, Amount = 50, Life = 0.7f, OneShot = false, Explosive = 0f, Dir = dir, Spread = 26f, Vel = reach * 1.6f, VelVar = 0.5f, Damping = 6f, Size = 0.04f, Color = new Color(1f, 0.75f, 0.35f), Energy = 8f, Ramp = FadeRamp, Gravity = new Vector3(0, -2f, 0) }, c.Hand);
        fx.At(0.75f, () => { flames.Emitting = false; bursts.Emitting = false; embers.Emitting = false; });
        fx.Flash(c.Hand + c.Dir * reach * 0.45f + Up * 0.3f, col, 12f, reach * 1.6f, 1.3f);
        fx.At(0.85f, () => fx.Emit(new P { Tex = VfxTextures.Smoke, Add = false, Energy = 1f, Amount = 16, Life = 1.3f, Explosive = 0.4f, Shape = 3, Box = new Vector3(reach * 0.2f, 0.3f, reach * 0.2f), Vel = 0.9f, Dir = Up, Spread = 30f, Size = 1.6f * c.S, ScaleCurve = Grow, Color = new Color(0.1f, 0.09f, 0.09f, 0.4f), Ramp = InOutRamp }, c.Hand + c.Dir * reach * 0.6f));
        fx.Life = 2.4f;
    }

    private static void Thunderwave(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.65f, 0.8f, 1f);
        float r = 4.5f * c.S;
        var center = c.O + Up * 1.0f;
        fx.At(impact, () =>
        {
            RingPulse(fx, c.O, Colors.White.Lerp(col, 0.4f), r * 2.2f, 0.5f, 0.06f, 0.93f, 4f, 0f, 0f, 0.09f);
            RingPulse(fx, c.O, col, r * 2.2f, 0.6f, 0.04f, 0.9f, 2.5f, 0.03f, 0.1f, 0.12f);
            var shell = fx.MeshNode(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 32, Rings = 16 }, Mat("shell", ("color", col), ("energy", 4f), ("alpha", 1f), ("hex_strength", 0f), ("fresnel_power", 3.5f), ("base", 0f)), center);
            fx.Tween(0.45f, u =>
            {
                if (!GodotObject.IsInstanceValid(shell)) return;
                shell.Scale = Vector3.One * Mathf.Lerp(0.4f, r, EaseOut(u));
                Set(shell, "alpha", 1f - u);
                if (u >= 1f) shell.QueueFree();
            });
            StarPop(fx, center, Colors.White, 3.5f * c.S, 0.18f, 9f);
            fx.Emit(new P { Tex = VfxTextures.Spark, Align = true, Stretch = 9f, Amount = 60, Life = 0.4f, Dir = Vector3.Forward, Spread = 180f, Flat = 0.92f, Vel = r / 0.3f, VelVar = 0.3f, Damping = r * 3f, Size = 0.07f, Color = Colors.White.Lerp(col, 0.5f), Energy = 8f, Ramp = FadeRamp }, center - Up * 0.4f);
            fx.Emit(new P { Tex = VfxTextures.Smoke, Add = false, Energy = 1f, Amount = 36, Life = 0.9f, Shape = 2, Radius = 0.8f, Dir = Vector3.Forward, Spread = 180f, Flat = 1f, Vel = r / 0.45f, VelVar = 0.25f, Damping = r * 2.8f, Size = 1.3f * c.S, ScaleCurve = Grow, Color = new Color(0.75f, 0.76f, 0.8f, 0.4f), Ramp = InOutRamp }, c.O + Up * 0.25f);
            fx.Flash(center, col, 12f, r * 2.2f, 0.45f);
            p.CameraShake?.Invoke(0.6f);
        });
        StarPop(fx, c.Hand, col, 0.8f, impact + 0.05f, 6f);
        fx.Life = 1.8f;
    }

    private static void Fireball(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? FireC;
        float r = 5f * c.S;
        var center = p.Target + Up * 1.0f;
        var proj = fx.Projectile(c.Hand, center, 0f, impact, u => c.Hand.Lerp(center, u) + Up * MathF.Sin(u * MathF.PI) * c.Dist * 0.06f, () =>
        {
            var ball = fx.MeshNode(new SphereMesh { Radius = 1f, Height = 2f, RadialSegments = 48, Rings = 24 }, Mat("fire", ("tint", col), ("energy", 2.2f), ("progress", 0f)), center);
            fx.Tween(0.95f, u =>
            {
                if (!GodotObject.IsInstanceValid(ball)) return;
                ball.Scale = Vector3.One * Mathf.Lerp(0.15f * r, 0.8f * r, 1f - MathF.Pow(1f - u, 4f));
                Set(ball, "progress", u * u * 0.4f + u * 0.6f);
                if (u >= 1f) ball.QueueFree();
            });
            StarPop(fx, center, new Color(1f, 0.9f, 0.7f), r * 0.9f, 0.14f, 2.5f, VfxTextures.Dot);
            fx.Emit(new P { Tex = VfxTextures.FireBurst, Amount = 40, Life = 0.95f, Explosive = 0.96f, Shape = 1, Radius = r * 0.2f, Vel = r * 2.6f, VelVar = 0.6f, Damping = r * 3.2f, Size = r * 0.6f, ScaleCurve = Grow, Ramp = FireRamp(col, 0.3f), Energy = 1.3f, Gravity = new Vector3(0, 1.5f, 0) }, center);
            fx.Emit(new P { Tex = VfxTextures.Flame, Amount = 36, Life = 0.8f, Explosive = 0.92f, Shape = 1, Radius = r * 0.3f, Vel = r * 2.2f, VelVar = 0.5f, Damping = r * 3f, Size = r * 0.42f, ScaleCurve = Pop, Ramp = FireRamp(col, 0.3f), Energy = 1.5f, Gravity = new Vector3(0, 2.5f, 0) }, center);
            RingPulse(fx, p.Target, new Color(1f, 0.75f, 0.4f), r * 2.6f, 0.45f, 0.05f, 0.95f, 4f, 0.1f, 0f, 0.1f);
            var scorch = fx.Ground(MakeRingMaterial(col, 2.5f, 0.75f, 0.3f, fill: 0.7f), r * 1.9f, p.Target + Up * 0.03f);
            fx.Tween(2.6f, u => { Set(scorch, "alpha", (1f - u) * (1f - u) * 0.8f); if (u >= 1f && GodotObject.IsInstanceValid(scorch)) scorch.QueueFree(); });
            fx.Emit(new P { Amount = 90, Life = 2.6f, Explosive = 0.93f, Shape = 1, Radius = r * 0.3f, Dir = Up, Spread = 75f, Vel = r * 1.5f, VelVar = 0.7f, Damping = 1.2f, Gravity = new Vector3(0, -3.5f, 0), Size = 0.11f, Color = new Color(1f, 0.6f, 0.2f), Energy = 9f, Ramp = FadeRamp, Turbulence = 0.3f }, center);
            Sparks(fx, center, new Color(1f, 0.8f, 0.5f), Up, 180f, 50, r * 3f, 0.06f, 0.5f, -3f);
            fx.After(0.3f, () => fx.Emit(new P { Tex = VfxTextures.Smoke, Add = false, Energy = 1f, Amount = 26, Life = 2.3f, Explosive = 0.7f, Shape = 1, Radius = r * 0.45f, Dir = Up, Spread = 50f, Vel = 1.6f, Size = r * 0.75f, ScaleCurve = Grow, Color = new Color(0.09f, 0.08f, 0.08f, 0.5f), Ramp = InOutRamp, Spin = 25f }, center));
            fx.Flash(center + Up * 0.5f, new Color(1f, 0.6f, 0.25f), 32f, r * 3.2f, 1.0f);
            p.CameraShake?.Invoke(1f);
        });
        fx.Glow(VfxTextures.Dot, col, 10f, 0.45f, Vector3.Zero, proj);
        fx.Glow(VfxTextures.Dot, Colors.White, 12f, 0.16f, Vector3.Zero, proj);
        fx.Emit(new P { Amount = 70, Life = 0.3f, OneShot = false, Explosive = 0f, Size = 0.16f, Color = col, Energy = 6f, ScaleCurve = Shrink }.Smear(26f * p.Speed), Vector3.Zero, proj);
        fx.Lamp(Vector3.Zero, col, 2.5f, 5f, proj);
        Tail(fx, proj, 1.8f, 0.09f, col, 6f);
        StarPop(fx, c.Hand, col, 1.1f, 0.2f, 7f);
        fx.Life = impact + 3.4f;
    }

    // ------------------------------------------------------------------ healing and wards

    private static void CureWounds(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? HealC;
        Anchor(fx, p, p.Target);
        var rotor = fx.Put(new Node3D(), Vector3.Zero);
        var ramp = G((0f, col), (0.5f, col.Lerp(GoldC, 0.6f)), (1f, new Color(GoldC.R, GoldC.G, GoldC.B, 0f)));
        var ems = new GpuParticles3D[3];
        for (int i = 0; i < 3; i++)
        {
            float a = i * MathF.Tau / 3f;
            ems[i] = fx.Emit(new P { Amount = 70, Life = 0.75f, OneShot = false, Explosive = 0f, Size = 0.12f * c.S, Vel = 0.05f, Ramp = ramp, Energy = 3.5f, ScaleCurve = Shrink }, new Vector3(MathF.Cos(a) * 0.6f * c.S, 0.1f, MathF.Sin(a) * 0.6f * c.S), rotor);
        }
        fx.Track(0f, 1.15f, u =>
        {
            rotor.Rotation = new Vector3(0, u * 9f, 0);
            foreach (var e in ems) e.Position = new Vector3(e.Position.X, Mathf.Lerp(0.1f, 2.0f * c.S, u), e.Position.Z);
            if (u >= 1f) foreach (var e in ems) e.Emitting = false;
        });
        var ring = fx.Ground(MakeRingMaterial(col, 2.5f, 0.8f, 0.06f, runes: 0.6f, fill: 0.12f, spin: 1.5f), 2.0f * c.S, Up * 0.04f);
        fx.Track(0f, 1.7f, u => { Set(ring, "alpha", InOut(u)); if (u >= 1f) ring.QueueFree(); });
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 26, Life = 1.2f, Explosive = 0.2f, Local = true, Shape = 3, Box = new Vector3(0.4f, 0.8f, 0.4f) * c.S, Dir = Up, Spread = 15f, Vel = 0.8f, Size = 0.16f, Color = GoldC.Lerp(Colors.White, 0.3f), Energy = 6f, Ramp = InOutRamp }, Up * 0.9f);
        fx.At(impact, () => StarPop(fx, Up * p.TargetHeight, col.Lerp(Colors.White, 0.4f), 1.5f * c.S, 0.5f, 2f, VfxTextures.Dot));
        var lamp = fx.Lamp(Up * 1.1f, col, 0f, 4.5f);
        fx.Track(0f, 1.8f, u => { lamp.LightEnergy = 3.5f * InOut(u); });
        fx.Life = 2.4f;
    }

    private static void HealingWord(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(1f, 0.85f, 0.45f);
        for (int i = 0; i < 5; i++)
        {
            var off = c.Right * ((i - 2) * 0.5f) + Up * (0.5f + 0.25f * (i % 2));
            float t0 = i * 0.025f, dur = impact - t0;
            var proj = fx.Projectile(c.Hand, c.Chest, t0, dur, u => c.Hand.Lerp(c.Chest, u) + off * MathF.Sin(u * MathF.PI));
            fx.Glow(VfxTextures.Dot, col, 7f, 0.22f, Vector3.Zero, proj);
            fx.Emit(new P { Amount = 30, Life = 0.35f, OneShot = false, Explosive = 0f, Size = 0.11f, Color = col, Energy = 5f, ScaleCurve = Shrink }.Smear(c.Dist / MathF.Max(0.05f, impact)), Vector3.Zero, proj);
        }
        fx.At(impact, () =>
        {
            StarPop(fx, c.Chest, col, 2.6f * c.S, 0.55f, 5f, VfxTextures.RingSoft);
            StarPop(fx, c.Chest, Colors.White.Lerp(col, 0.3f), 1.4f * c.S, 0.3f, 7f);
            fx.Emit(new P { Tex = VfxTextures.Star, Amount = 22, Life = 1.0f, Explosive = 0.8f, Shape = 1, Radius = 0.35f, Dir = Up, Spread = 40f, Vel = 1.9f, Damping = 1f, Size = 0.17f, Color = col.Lerp(HealC, 0.35f), Energy = 6f, Ramp = FadeRamp }, c.Chest);
            fx.Flash(c.Chest, col, 4f, 4.5f, 0.7f);
        });
        fx.Life = impact + 1.4f;
    }

    private static void Bless(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? GoldC;
        Anchor(fx, p, p.Target);
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 22, Life = 1.7f, OneShot = false, Explosive = 0f, Local = true, Shape = 2, Radius = 0.6f * c.S, RingHeight = 1.5f, Dir = Up, Spread = 10f, Vel = 0.3f, Tangential = 1.2f, Size = 0.13f, Color = col.Lerp(Colors.White, 0.25f), Energy = 6f, Ramp = InOutRamp }, Up * 1.0f);
        var halo = fx.Ground(MakeRingMaterial(col, 5f, 0.8f, 0.13f), 0.62f * c.S, Up * (2.05f * c.S));
        var ground = fx.Ground(MakeRingMaterial(col, 2.5f, 0.85f, 0.05f, runes: 0.6f, spin: 0.6f), 1.9f * c.S, Up * 0.04f);
        var lamp = fx.Lamp(Up * 1.6f, col, 0f, 3.5f);
        fx.Loop(t =>
        {
            float a = fx.Intro;
            Set(halo, "alpha", a * (0.85f + 0.15f * MathF.Sin(t * 3f)));
            Set(ground, "alpha", a * 0.6f);
            lamp.LightEnergy = 0.9f * a;
        });
        StarPop(fx, Up * 2.05f, Colors.White.Lerp(col, 0.4f), 1.5f, 0.35f, 8f);
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 20, Life = 0.9f, Explosive = 0.8f, Local = true, Shape = 2, Radius = 0.3f, Dir = Vector3.Down, Spread = 25f, Vel = 1.6f, Size = 0.15f, Color = col, Energy = 6f, Ramp = FadeRamp }, Up * 2.1f);
    }

    private static void ShieldOfFaith(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(1f, 0.85f, 0.5f);
        Anchor(fx, p, p.Target);
        var rotor = fx.Put(new Node3D(), Up * 1.1f);
        var plates = new MeshInstance3D[3];
        for (int i = 0; i < 3; i++)
        {
            float a = i * MathF.Tau / 3f;
            var m = Mat("glyph", ("color", col), ("energy", 4.5f), ("alpha", 0f), ("glyph", 3), ("billboard", false));
            plates[i] = fx.MeshNode(new QuadMesh { Size = new Vector2(0.62f, 0.72f) * c.S }, m, new Vector3(MathF.Sin(a), 0, MathF.Cos(a)) * 0.8f * c.S, rotor);
            plates[i].Rotation = new Vector3(0, a, 0);
        }
        var shell = fx.MeshNode(new CapsuleMesh { Radius = 0.62f * c.S, Height = 2.15f * c.S }, MakeShellMaterial(col, 2.5f, 0f, 7f, 0.25f), Up * 1.0f * c.S);
        var lamp = fx.Lamp(Up * 1.2f, col, 0f, 3.5f);
        fx.Loop(t =>
        {
            float a = fx.Intro;
            rotor.Rotation = new Vector3(0, t * 1.3f, 0);
            rotor.Position = Up * (1.1f + 0.05f * MathF.Sin(t * 2f));
            foreach (var pl in plates) Set(pl, "alpha", a * (0.8f + 0.2f * MathF.Sin(t * 4f)));
            Set(shell, "alpha", a * 0.3f);
            lamp.LightEnergy = 0.7f * a;
        });
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 10, Life = 1.4f, OneShot = false, Explosive = 0f, Local = true, Shape = 2, Radius = 0.8f * c.S, RingHeight = 0.8f, Vel = 0.15f, Size = 0.1f, Color = col, Energy = 5f, Ramp = InOutRamp }, Up * 1.1f);
        StarPop(fx, Up * 1.2f, Colors.White.Lerp(col, 0.5f), 1.8f, 0.3f, 2.5f, VfxTextures.RingSoft);
    }

    private static void MageArmor(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.5f, 0.45f, 1f);
        Anchor(fx, p, p.Target);
        var shell = fx.MeshNode(new CapsuleMesh { Radius = 0.52f * c.S, Height = 2.05f * c.S, RadialSegments = 32, Rings = 12 }, Mat("shell", ("color", col), ("energy", 4f), ("alpha", 1f), ("hex_scale", 8f), ("hex_strength", 0.9f), ("sweep", 0f), ("pulse", -1f), ("base", 0.0f)), Up * 1.02f * c.S);
        var circle = fx.Ground(MakeRingMaterial(col, 3.5f, 0.82f, 0.06f, runes: 1f, spin: 1.5f), 2.0f * c.S, Up * 0.04f);
        fx.Track(0f, 1.2f, u => { Set(circle, "alpha", InOut(u, 0.15f, 0.5f)); if (u >= 1f) circle.QueueFree(); });
        fx.Loop(t =>
        {
            float intro = Mathf.Clamp(t / 0.7f, 0f, 1f);
            Set(shell, "sweep", intro * 1.2f);
            float settle = Mathf.Lerp(1f, 0.42f, Mathf.Clamp((t - 0.7f) / 0.8f, 0f, 1f));
            Set(shell, "alpha", settle * fx.Fade);
            float cyc = t < 0.7f ? intro : (t % 2.4f) / 0.9f;
            Set(shell, "pulse", cyc <= 1f ? cyc : -1f);
        });
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 18, Life = 0.8f, Explosive = 0.3f, Local = true, Shape = 2, Radius = 0.55f * c.S, RingHeight = 0.2f, Dir = Up, Spread = 5f, Vel = 2.4f, Size = 0.12f, Color = col.Lerp(Colors.White, 0.4f), Energy = 6f, Ramp = FadeRamp }, Up * 0.2f);
        fx.Flash(Up * 1.0f, col, 3.5f, 4f, 0.9f);
    }

    private static void Shield(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? WardC;
        Anchor(fx, p, p.Target);
        var shell = fx.MeshNode(new SphereMesh { Radius = 1.15f * c.S, Height = 2.3f * c.S, RadialSegments = 40, Rings = 20 }, Mat("shell", ("color", col), ("energy", 6f), ("alpha", 0f), ("hex_scale", 10f), ("hex_strength", 1.3f), ("fresnel_power", 2f), ("base", 0.02f)), Up * 1.0f * c.S);
        fx.Track(0f, 1.15f, u =>
        {
            shell.Scale = Vector3.One * (u < 0.08f ? Mathf.Lerp(0.8f, 1.06f, u / 0.08f) : Mathf.Lerp(1.06f, 1f, Mathf.Clamp((u - 0.08f) / 0.1f, 0f, 1f)));
            Set(shell, "alpha", Mathf.Clamp(u / 0.05f, 0f, 1f) * Mathf.Clamp((1f - u) / 0.55f, 0f, 1f));
            Set(shell, "pulse", u < 0.45f ? u / 0.45f : -1f);
            if (u >= 1f) shell.QueueFree();
        });
        // The blocked blow: sparks where the attack (from Origin) meets the ward.
        var hit = Up * 1.1f + (c.Dist > 0.2f && p.Origin != p.Target ? -c.Dir * 1.1f * c.S : Vector3.Zero);
        fx.At(impact, () =>
        {
            StarPop(fx, hit, Colors.White.Lerp(col, 0.3f), 1.5f * c.S, 0.2f, 9f);
            fx.Emit(new P { Tex = VfxTextures.Spark, Align = true, Local = true, Amount = 20, Life = 0.35f, Dir = Up, Spread = 180f, Vel = 5f, Size = 0.04f, Color = Colors.White.Lerp(col, 0.5f), Energy = 7f, Ramp = FadeRamp }, hit);
        });
        fx.Flash(Up * 1.2f, col, 5f, 5f, 0.6f);
        fx.Life = 1.5f;
    }

    private static void MistBurst(VfxInstance fx, Vector3 at, Color col, float s, bool arrive)
    {
        fx.Emit(new P { Tex = VfxTextures.Smoke2, Amount = 18, Life = 0.9f, Explosive = 0.85f, Shape = 3, Box = new Vector3(0.3f, 0.8f, 0.3f) * s, Vel = arrive ? 1.8f : 0.9f, Damping = 1.8f, Size = 1.3f * s, ScaleCurve = Grow, Color = new Color(col.R, col.G, col.B, 0.55f), Energy = 1.1f, Ramp = InOutRamp, Spin = 60f }, at + Up * 0.9f * s);
        fx.Emit(new P { Tex = VfxTextures.Spark, Align = true, Stretch = 10f, Amount = 34, Life = 0.5f, Explosive = 0.7f, Shape = 3, Box = new Vector3(0.35f, 0.8f, 0.35f) * s, Dir = Up, Spread = 4f, Vel = arrive ? 3f : 5.5f, Size = 0.045f, Color = Colors.White.Lerp(col, 0.6f), Energy = 7f, Ramp = FadeRamp }, at + Up * 0.9f * s);
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = 16, Life = 0.9f, Explosive = 0.7f, Shape = 1, Radius = 0.6f * s, Vel = 0.6f, Size = 0.14f, Color = col.Lerp(Colors.White, 0.4f), Energy = 6f, Ramp = InOutRamp }, at + Up * 1.0f * s);
        if (arrive) RingPulse(fx, at, col, 3.2f * s, 0.45f, 0.1f, 0.9f, 5f);
        else RingPulse(fx, at, col, 3.2f * s, 0.3f, 0.9f, 0.08f, 5f);
        StarPop(fx, at + Up * 1.0f * s, Colors.White.Lerp(col, 0.4f), (arrive ? 2.2f : 1.5f) * s, 0.22f, 8f);
        fx.Flash(at + Up * 1.0f, col, 5f, 5f, 0.5f);
    }

    private static void MistyStep(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? MistC;
        MistBurst(fx, p.Origin, col, c.S, false);
        if (p.Origin.DistanceTo(p.Target) > 0.05f)
        {
            // A fast silver thread hints at the direction of travel.
            var proj = fx.Projectile(c.O + Up * 1f, c.T + Up * 1f, 0.1f, impact - 0.1f);
            fx.Emit(new P { Amount = 40, Life = 0.3f, OneShot = false, Explosive = 0f, Size = 0.12f, Vel = 0.05f, Color = col, Energy = 4f, ScaleCurve = Shrink }, Vector3.Zero, proj);
            fx.At(impact, () => MistBurst(fx, p.Target, col, c.S, true));
        }
        fx.Life = impact + 1.6f;
    }

    // ------------------------------------------------------------------ control and status

    private static void Sleep(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.55f, 0.45f, 1f);
        Anchor(fx, p, p.Target);
        float r = 1.2f * c.S;
        fx.Emit(new P { Tex = VfxTextures.Smoke, Amount = 18, Life = 2.0f, Explosive = 0.3f, Local = true, Shape = 2, Radius = r, RingInner = 0f, RingHeight = 0.3f, Vel = 0.25f, Size = 1.5f * MathF.Sqrt(c.S), ScaleCurve = Grow, Color = new Color(col.R, col.G, col.B, 0.3f), Energy = 0.9f, Ramp = InOutRamp, Spin = 20f }, Up * 0.35f);
        fx.Emit(new P { Tex = VfxTextures.Star, Amount = (int)(22 * c.S), Life = 1.9f, Explosive = 0.2f, Local = true, Shape = 1, Radius = r * 0.8f, Dir = Vector3.Down, Spread = 25f, Vel = 0.3f, Size = 0.13f, Color = col.Lerp(Colors.White, 0.5f), Energy = 6f, Ramp = InOutRamp }, Up * 1.5f);
        var moon = fx.MeshNode(new QuadMesh { Size = new Vector2(0.75f, 0.75f) }, Mat("glyph", ("color", col.Lerp(Colors.White, 0.35f)), ("energy", 2.6f), ("alpha", 0f), ("glyph", 0)), Up * 2.4f);
        var s1 = fx.MeshNode(new QuadMesh { Size = new Vector2(0.26f, 0.26f) }, Mat("glyph", ("color", Colors.White), ("energy", 5f), ("alpha", 0f), ("glyph", 1)), new Vector3(0.38f, 2.62f, 0));
        var s2 = fx.MeshNode(new QuadMesh { Size = new Vector2(0.17f, 0.17f) }, Mat("glyph", ("color", Colors.White), ("energy", 5f), ("alpha", 0f), ("glyph", 1)), new Vector3(0.48f, 2.3f, 0));
        fx.Track(0.1f, 2.3f, u =>
        {
            float a = InOut(u, 0.15f, 0.7f);
            moon.Position = Up * (2.3f + 0.25f * u);
            Set(moon, "alpha", a);
            Set(s1, "alpha", a * (0.6f + 0.4f * MathF.Sin(u * 20f)));
            Set(s2, "alpha", a * (0.6f + 0.4f * MathF.Cos(u * 17f)));
        });
        var ring = fx.Ground(MakeRingMaterial(col, 2.5f, 0.85f, 0.05f, fill: 0.2f, segments: 14f, spin: -0.8f), r * 2.3f, Up * 0.04f);
        fx.Track(0f, 2.2f, u => Set(ring, "alpha", InOut(u) * 0.8f));
        var lamp = fx.Lamp(Up * 1.4f, col, 0f, 4f);
        fx.Track(0f, 2.2f, u => lamp.LightEnergy = 1.6f * InOut(u));
        fx.Life = 2.7f;
    }

    private static void HoldPerson(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.95f, 0.45f, 1f);
        Anchor(fx, p, p.Target);
        var bands = new MeshInstance3D[3];
        float[] ys = { 0.45f, 1.0f, 1.5f };
        for (int i = 0; i < 3; i++)
            bands[i] = fx.Ground(MakeRingMaterial(col, 5f, 0.8f, 0.085f, segments: 9f, spin: (i % 2 == 0 ? 1.6f : -1.6f)), 1.45f * c.S, Up * ys[i] * c.S);
        var lockGlyph = fx.MeshNode(new QuadMesh { Size = new Vector2(0.42f, 0.42f) }, Mat("glyph", ("color", col.Lerp(Colors.White, 0.3f)), ("energy", 5f), ("alpha", 0f), ("glyph", 2)), Up * 2.35f * c.S);
        var lamp = fx.Lamp(Up * 1.0f, col, 0f, 3.5f);
        fx.Loop(t =>
        {
            float snap = Mathf.Clamp(t / impact, 0f, 1f);
            float sc = Mathf.Lerp(2.2f, 1f, EaseOut(snap)) * (1f + 0.025f * MathF.Sin(t * 6f));
            for (int i = 0; i < 3; i++)
            {
                bands[i].Scale = new Vector3(sc, 1f, sc);
                Set(bands[i], "alpha", fx.Fade * snap);
            }
            Set(lockGlyph, "alpha", fx.Intro * (0.8f + 0.2f * MathF.Sin(t * 3f)));
            lamp.LightEnergy = 1.0f * fx.Intro;
        });
        fx.At(impact, () =>
        {
            StarPop(fx, Up * 1.0f, Colors.White.Lerp(col, 0.5f), 1.9f * c.S, 0.25f, 2.5f, VfxTextures.RingSoft);
            fx.Emit(new P { Tex = VfxTextures.Spark, Align = true, Local = true, Amount = 24, Life = 0.35f, Shape = 2, Radius = 0.58f * c.S, RingHeight = 1.2f, Dir = Vector3.Forward, Spread = 180f, Flat = 1f, Vel = 2.5f, Size = 0.035f, Color = col.Lerp(Colors.White, 0.4f), Energy = 7f, Ramp = FadeRamp }, Up * 1.0f);
        });
    }

    private static Node3D MakeSpectralSword(ShaderMaterial m)
    {
        var root = new Node3D();
        void Part(Mesh mesh, Vector3 pos) => root.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = m, Position = pos, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        Part(new BoxMesh { Size = new Vector3(0.1f, 0.85f, 0.02f) }, new Vector3(0, 0.56f, 0));
        Part(new PrismMesh { Size = new Vector3(0.1f, 0.18f, 0.02f) }, new Vector3(0, 1.075f, 0));
        Part(new BoxMesh { Size = new Vector3(0.38f, 0.05f, 0.06f) }, new Vector3(0, 0.11f, 0));
        Part(new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 0.2f, RadialSegments = 8 }, new Vector3(0, -0.01f, 0));
        Part(new SphereMesh { Radius = 0.045f, Height = 0.09f, RadialSegments = 10, Rings = 6 }, new Vector3(0, -0.14f, 0));
        return root;
    }

    private static void SpiritualWeapon(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.4f, 0.85f, 1f);
        Anchor(fx, p, p.Target);
        var m = Mat("ghost", ("color", col), ("rim", new Color(1f, 0.95f, 0.75f)), ("energy", 4.5f), ("alpha", 0f));
        var pivot = fx.Put(new Node3D(), Up * 1.7f);
        var sword = MakeSpectralSword(m);
        pivot.AddChild(sword);
        sword.Scale = Vector3.One * 1.6f * c.S;
        sword.Rotation = new Vector3(MathF.PI + 0.3f, 0, 0);   // point down, slightly tilted
        sword.Position = Up * 0.95f * c.S;
        var halo = fx.Glow(VfxTextures.Dot, col, 1.6f, 2.0f * c.S, Up * 0.2f, pivot);
        var lamp = fx.Lamp(Vector3.Zero, col, 0f, 4f, pivot);
        fx.Emit(new P { Amount = 16, Life = 1.0f, OneShot = false, Explosive = 0f, Local = true, Shape = 3, Box = new Vector3(0.12f, 0.6f, 0.12f) * c.S, Dir = Vector3.Down, Spread = 20f, Vel = 0.4f, Size = 0.09f, Color = col.Lerp(Colors.White, 0.3f), Energy = 5f, Ramp = InOutRamp }, Up * 0.2f, pivot);
        fx.Loop(t =>
        {
            float a = fx.Intro;
            pivot.Position = Up * (1.7f + 0.12f * MathF.Sin(t * 2f)) * c.S;
            pivot.Rotation = new Vector3(0, t * 1.1f, 0);
            pivot.Scale = Vector3.One * Mathf.Lerp(0.3f, 1f, EaseOut(Mathf.Clamp(t / impact, 0f, 1f)));
            m.SetShaderParameter("alpha", a);
            SetGlow(halo, col, 1.0f, 0.3f * a);
            lamp.LightEnergy = 1.4f * a;
        });
        StarPop(fx, Up * 1.9f, Colors.White.Lerp(col, 0.4f), 2.4f * c.S, 0.35f, 8f);
        var ring = fx.Ground(MakeRingMaterial(col, 3f, 0.8f, 0.06f, runes: 0.8f, spin: 1.2f), 1.8f * c.S, Up * 0.04f);
        fx.Track(0f, 1.3f, u => { Set(ring, "alpha", InOut(u)); if (u >= 1f) ring.QueueFree(); });
    }

    private static void Streaks(VfxInstance fx, Color col, float s, bool up)
    {
        fx.Emit(new P { Tex = VfxTextures.Spark, Align = true, Stretch = 10f, Local = true, Amount = 26, Life = 0.7f, Explosive = 0.35f, Shape = 2, Radius = 0.6f * s, RingHeight = 0.3f, Dir = up ? Up : Vector3.Down, Spread = 3f, Vel = 3.3f, VelVar = 0.4f, Size = 0.05f, Color = col.Lerp(Colors.White, 0.3f), Energy = 7f, Ramp = InOutRamp }, Up * (up ? 0.1f : 2.4f * s));
        var ring = fx.Ground(MakeRingMaterial(col, 5f, 0.8f, 0.09f), 1.5f * s, Vector3.Zero);
        fx.Track(0.05f, 0.9f, u =>
        {
            float y = up ? Mathf.Lerp(0.05f, 2.1f * s, EaseOut(u)) : Mathf.Lerp(2.2f * s, 0.05f, u * u);
            ring.Position = Up * y;
            ring.Scale = Vector3.One * (up ? Mathf.Lerp(1.1f, 0.6f, u) : Mathf.Lerp(0.6f, 1.15f, u));
            Set(ring, "alpha", InOut(u, 0.1f, 0.6f));
            if (u >= 1f) ring.QueueFree();
        });
    }

    private static void Buff(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.45f, 0.8f, 1f);
        Anchor(fx, p, p.Target);
        Streaks(fx, col, c.S, true);
        var g = RingPulse(fx, fx.GlobalPosition, col, 2.6f * c.S, 0.6f, 0.2f, 0.9f, 4f, 0.25f);
        g.TopLevel = true; g.GlobalPosition = fx.GlobalPosition + Up * 0.04f;
        fx.Emit(new P { Tex = VfxTextures.Star, Local = true, Amount = 14, Life = 1.0f, Explosive = 0.3f, Shape = 3, Box = new Vector3(0.4f, 0.8f, 0.4f) * c.S, Dir = Up, Spread = 10f, Vel = 1.2f, Size = 0.14f, Color = col.Lerp(Colors.White, 0.5f), Energy = 6f, Ramp = InOutRamp }, Up * 1.0f);
        fx.Flash(Up * 1.1f, col, 3.5f, 4f, 0.9f);
        fx.Life = 1.6f;
    }

    private static void Debuff(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.7f, 0.2f, 0.95f);
        Anchor(fx, p, p.Target);
        Streaks(fx, col, c.S, false);
        fx.Emit(new P { Tex = VfxTextures.Smoke2, Local = true, Amount = 14, Life = 1.2f, Explosive = 0.3f, Shape = 2, Radius = 0.5f * c.S, RingHeight = 0.6f, Dir = Vector3.Down, Spread = 20f, Vel = 0.7f, Size = 0.9f * c.S, Color = new Color(col.R * 0.8f, col.G * 0.6f, col.B * 0.8f, 0.4f), Energy = 1.2f, Ramp = InOutRamp, Spin = 50f }, Up * 1.5f);
        var ring = fx.Ground(MakeRingMaterial(col, 4f, 0.9f, 0.07f, fill: 0.2f, segments: 7f, spin: -2f), 2.4f * c.S, Up * 0.04f);
        fx.Track(0f, 1.1f, u => { Set(ring, "radius", Mathf.Lerp(0.9f, 0.3f, u)); Set(ring, "alpha", InOut(u)); if (u >= 1f) ring.QueueFree(); });
        fx.Flash(Up * 1.0f, col, 3f, 4f, 0.9f);
        fx.Life = 1.8f;
    }

    private static void UndeadDissolve(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? new Color(0.55f, 1f, 0.45f);
        var box = new Vector3(0.38f, 0.9f, 0.38f) * c.S;
        var mid = p.Target + Up * 0.9f * c.S;
        fx.Emit(new P { Amount = 110, Life = 1.6f, Explosive = 0.25f, Shape = 3, Box = box, Dir = Up, Spread = 25f, Vel = 1.4f, VelVar = 0.6f, Turbulence = 0.7f, Size = 0.1f, Color = col, Energy = 6f, Ramp = InOutRamp, ScaleCurve = Shrink }, mid);
        fx.Emit(new P { Tex = VfxTextures.Shard, Add = false, Energy = 1f, Amount = 70, Life = 1.8f, Explosive = 0.3f, Shape = 3, Box = box, Dir = Up, Spread = 40f, Vel = 1.0f, Gravity = new Vector3(0.4f, 0.6f, 0), Turbulence = 0.5f, Size = 0.08f, Color = new Color(0.3f, 0.32f, 0.28f, 0.95f), Ramp = FadeRamp, Spin = 300f }, mid);
        fx.Emit(new P { Tex = VfxTextures.Smoke, Add = false, Energy = 1f, Amount = 14, Life = 1.7f, Explosive = 0.4f, Shape = 3, Box = box, Dir = Up, Spread = 20f, Vel = 0.7f, Size = 1.1f * c.S, ScaleCurve = Grow, Color = new Color(0.16f, 0.2f, 0.15f, 0.45f), Ramp = InOutRamp, Spin = 30f }, mid);
        var ring = fx.Ground(MakeRingMaterial(col, 3f, 0.7f, 0.2f, fill: 0.5f), 2.2f * c.S, p.Target + Up * 0.04f);
        fx.Track(0f, 2f, u => { Set(ring, "alpha", InOut(u, 0.1f, 0.3f) * 0.8f); Set(ring, "radius", Mathf.Lerp(0.8f, 0.2f, u)); if (u >= 1f) ring.QueueFree(); });
        fx.At(impact, () => StarPop(fx, mid, col, 2.0f * c.S, 0.5f, 4f, VfxTextures.Dot));
        fx.Flash(mid, col, 4f, 4.5f, 1.4f);
        fx.Life = 2.6f;
    }

    private static void LevelUp(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? GoldC;
        Anchor(fx, p, p.Target);
        var colm = Beam(fx, fx.GlobalPosition, fx.GlobalPosition + Up * 6f, 0.75f * c.S, Mat("beam", ("color", col), ("core", new Color(1f, 1f, 0.9f)), ("energy", 5f), ("alpha", 0f), ("scroll", 5f), ("noise_scale", 5f), ("sharp", 1.4f), ("fade_start", 0.02f), ("fade_end", 0.8f)), fx);
        colm.Position = Up * 3f;
        fx.Track(0.1f, 1.9f, u => { Set(colm, "alpha", InOut(u, 0.12f, 0.5f)); if (u >= 1f) colm.QueueFree(); });
        var circle = fx.Ground(MakeRingMaterial(col, 4f, 0.85f, 0.05f, runes: 1f, fill: 0.15f, spin: 1.2f), 3.4f * c.S, Up * 0.04f);
        fx.Track(0f, 2.2f, u => { Set(circle, "alpha", InOut(u, 0.1f, 0.6f)); if (u >= 1f) circle.QueueFree(); });
        for (int i = 0; i < 3; i++)
        {
            var ring = fx.Ground(MakeRingMaterial(Colors.White.Lerp(col, 0.6f), 5f, 0.8f, 0.07f), 2.4f * c.S, Vector3.Zero);
            Set(ring, "alpha", 0f);
            fx.Track(0.2f + i * 0.22f, 1.0f, u =>
            {
                ring.Position = Up * Mathf.Lerp(0.05f, 2.6f, EaseOut(u));
                ring.Scale = Vector3.One * Mathf.Lerp(1f, 0.45f, u);
                Set(ring, "alpha", InOut(u, 0.1f, 0.5f));
                if (u >= 1f) ring.QueueFree();
            });
        }
        fx.At(impact, () =>
        {
            StarPop(fx, Up * 1.3f, new Color(1f, 0.98f, 0.85f), 3.2f * c.S, 0.4f, 9f);
            fx.Emit(new P { Tex = VfxTextures.Star, Local = true, Amount = 44, Life = 1.2f, Dir = Up, Spread = 70f, Vel = 5f, VelVar = 0.6f, Damping = 2f, Gravity = new Vector3(0, -3f, 0), Size = 0.2f, Color = col.Lerp(Colors.White, 0.3f), Energy = 7f, Ramp = FadeRamp }, Up * 1.3f);
        });
        fx.Emit(new P { Tex = VfxTextures.Star, Local = true, Amount = 40, Life = 1.5f, Explosive = 0.1f, Shape = 2, Radius = 1.1f * c.S, RingInner = 0.2f, Dir = Vector3.Down, Spread = 8f, Vel = 1.3f, Size = 0.13f, Color = col.Lerp(Colors.White, 0.5f), Energy = 6f, Ramp = InOutRamp }, Up * 2.9f);
        fx.Flash(Up * 1.5f, col, 10f, 8f, 1.8f);
        fx.Life = 2.8f;
    }

    private static void GenericCast(VfxInstance fx, VfxParams p, Ctx c, float impact)
    {
        var col = p.Color ?? ArcaneC;
        Anchor(fx, p, p.Origin);
        var circle = fx.Ground(MakeRingMaterial(col, 4f, 0.85f, 0.055f, runes: 1f, spin: 1.4f), 2.5f * c.S, Up * 0.04f);
        fx.Track(0f, 1.15f, u => { Set(circle, "alpha", InOut(u, 0.15f, 0.55f)); if (u >= 1f) circle.QueueFree(); });
        fx.Emit(new P { Local = true, Amount = 36, Life = 0.5f, Explosive = 0f, Shape = 2, Radius = 1.0f * c.S, RingHeight = 1.2f, Vel = 0f, Radial = -7f, Size = 0.12f, Color = col.Lerp(Colors.White, 0.3f), Energy = 6f, Ramp = InOutRamp }, Up * 1.0f);
        var hand = Up * p.OriginHeight + c.Dir * 0.45f;
        fx.At(impact, () =>
        {
            StarPop(fx, hand, Colors.White.Lerp(col, 0.4f), 1.6f * c.S, 0.3f, 8f);
            fx.Emit(new P { Tex = VfxTextures.Star, Local = true, Amount = 18, Life = 0.6f, Dir = c.Dir, Spread = 60f, Vel = 3f, Damping = 3f, Size = 0.14f, Color = col.Lerp(Colors.White, 0.4f), Energy = 6f, Ramp = FadeRamp }, hand);
        });
        fx.Flash(Up * 1.2f, col, 4f, 4.5f, 1.0f);
        fx.Life = 1.5f;
    }
}
