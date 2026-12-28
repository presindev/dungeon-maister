using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace DmGame.Actors.Vfx;

/// <summary>Procedural sprite textures (white on transparent) plus the few CC0 sprites the effects use.</summary>
public static class VfxTextures
{
    private static readonly Dictionary<string, Texture2D> Cache = new();

    public static Texture2D Dot => Proc("dot", 128, (x, y) => { float r = MathF.Sqrt(x * x + y * y); return MathF.Pow(Mathf.Clamp(1f - r, 0f, 1f), 2.2f); });
    public static Texture2D Spark => Proc("spark", 64, (x, y) => Mathf.Clamp(1f - MathF.Abs(x) * 5f, 0f, 1f) * MathF.Pow(Mathf.Clamp(1f - MathF.Abs(y), 0f, 1f), 1.5f));
    public static Texture2D Star => Proc("star", 128, (x, y) =>
    {
        float ax = MathF.Abs(x), ay = MathF.Abs(y), r = MathF.Sqrt(x * x + y * y);
        float cross = Mathf.Clamp(1f - ax * ay * 60f, 0f, 1f) * MathF.Pow(Mathf.Clamp(1f - r, 0f, 1f), 1.5f);
        return Mathf.Clamp(cross + MathF.Pow(Mathf.Clamp(1f - r * 2.2f, 0f, 1f), 2f), 0f, 1f);
    });
    public static Texture2D Shard => Proc("shard", 64, (x, y) => Mathf.Clamp((1f - (MathF.Abs(x) * 2.6f + MathF.Abs(y))) * 4f, 0f, 1f));
    public static Texture2D RingSoft => Proc("ring", 128, (x, y) => { float r = MathF.Sqrt(x * x + y * y); return MathF.Pow(Mathf.Clamp(1f - MathF.Abs(r - 0.8f) * 7f, 0f, 1f), 1.5f); });
    public static Texture2D Smoke => File("smoke_04");
    public static Texture2D Smoke2 => File("smoke_07");
    public static Texture2D Flame => File("flame_01");
    public static Texture2D FireBurst => File("fire_01");

    private static Texture2D File(string name)
    {
        if (Cache.TryGetValue(name, out var t)) return t;
        var path = $"res://assets/kits/characters/vfx/{name}.png";
        Texture2D? tex = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        return Cache[name] = tex ?? Dot;
    }

    private static Texture2D Proc(string name, int size, Func<float, float, float> alpha)
    {
        if (Cache.TryGetValue(name, out var t)) return t;
        var img = Image.CreateEmpty(size, size, true, Image.Format.Rgba8);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float fx = (x + 0.5f) / size * 2f - 1f, fy = (y + 0.5f) / size * 2f - 1f;
                img.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp(alpha(fx, fy), 0f, 1f)));
            }
        img.GenerateMipmaps();
        return Cache[name] = ImageTexture.CreateFromImage(img);
    }
}

/// <summary>Particle emitter description; see <see cref="VfxInstance.Emit"/>.</summary>
public sealed class P
{
    public Texture2D? Tex;
    public int Amount = 24;
    public float Life = 0.6f;
    public bool OneShot = true;
    public float Explosive = 1f;
    public Color Color = Colors.White;
    public Gradient? Ramp;
    public float Energy = 3f;
    public float Size = 0.2f, SizeVar = 0.5f;
    public Curve? ScaleCurve;
    public Vector3 Dir = Vector3.Up;
    public float Spread = 180f;
    public float Vel = 2f, VelVar = 0.5f;
    public Vector3 Gravity = Vector3.Zero;
    public float Damping;
    public int Shape;                    // 0 point, 1 sphere, 2 ring, 3 box
    public float Radius = 0.1f, RingHeight = 0.02f, RingInner = -1f;
    public Vector3 Box = Vector3.One * 0.1f;
    public bool Add = true;
    public bool Align;                   // stretch along velocity
    public float Stretch = 4f;
    public bool Local;
    public bool RandomAngle = true;
    public float Spin;
    public float Radial, Tangential;
    public float Turbulence;
    public float Flat;                   // 0 sphere spread … 1 flat disc
    public float Aabb = 14f;

    /// <summary>For trail emitters riding a projectile: throws particles backwards a random part of one frame's travel so the trail is continuous instead of beaded.</summary>
    public P Smear(float speed)
    {
        Dir = new Vector3(0, 0, 1); Spread = 4f;
        Vel = speed * 0.75f; VelVar = 1f; Damping = 17f * speed;
        return this;
    }
}

/// <summary>One playing effect: owns its nodes, a tiny timeline (events, tracks, loops) and frees itself.</summary>
public partial class VfxInstance : Node3D
{
    private readonly List<(float At, Action Act)> _events = new();
    private readonly List<(float Start, float Dur, Action<float> Fn)> _tracks = new();
    private readonly List<Action<float>> _loops = new();
    internal readonly TaskCompletionSource<bool> Done = new();
    private static readonly Dictionary<string, Shader> Shaders = new();
    private static readonly Dictionary<(ulong, bool, int, bool, int), StandardMaterial3D> DrawMats = new();

    public float Elapsed;
    public float Life = 2f;
    public bool Persistent;
    public float FadeOut = 0.7f;
    /// <summary>1 while running, falls to 0 after Stop(); multiplied with Intro for aura alphas.</summary>
    public float Fade = 1f;
    public Node3D? Follow;
    private bool _stopping;
    private float _stopAt;

    public float Intro => Mathf.Clamp(Elapsed / 0.45f, 0f, 1f) * Fade;

    public override void _Process(double delta)
    {
        Elapsed += MathF.Min((float)delta, 0.05f);   // a frame hitch must not skip a short effect
        if (Follow != null)
        {
            if (IsInstanceValid(Follow) && Follow.IsInsideTree()) GlobalPosition = Follow.GlobalPosition;
            else Follow = null;
        }
        for (int i = _events.Count - 1; i >= 0; i--)
            if (_events[i].At <= Elapsed) { var a = _events[i].Act; _events.RemoveAt(i); Safe(a); }
        for (int i = _tracks.Count - 1; i >= 0; i--)
        {
            var (start, dur, fn) = _tracks[i];
            float u = (Elapsed - start) / dur;
            if (u < 0f) continue;
            if (u >= 1f) { _tracks.RemoveAt(i); Safe(() => fn(1f)); }
            else Safe(() => fn(u));
        }
        if (_stopping) Fade = Mathf.Max(0f, 1f - (Elapsed - _stopAt) / FadeOut);
        foreach (var l in _loops) Safe(() => l(Elapsed));
        if (!_stopping && Elapsed >= Life) { if (Persistent) Stop(); else QueueFree(); }
        if (_stopping && Elapsed - _stopAt > FadeOut + 1.2f) QueueFree();
    }

    public override void _ExitTree() => Done.TrySetResult(true);

    public void Stop()
    {
        if (_stopping) return;
        _stopping = true;
        _stopAt = Elapsed;
        StopEmitters(this);
    }

    private static void StopEmitters(Node n)
    {
        foreach (var c in n.GetChildren())
        {
            if (c is GpuParticles3D g) g.Emitting = false;
            StopEmitters(c);
        }
    }

    private static void Safe(Action a)
    {
        try { a(); } catch (Exception e) { GD.PushError($"vfx: {e.Message}"); }
    }

    // ---- timeline ----
    /// <summary>Run at an absolute effect time (seconds since Play).</summary>
    public void At(float t, Action a) => _events.Add((t, a));
    /// <summary>Run dt seconds from now (use inside callbacks).</summary>
    public void After(float dt, Action a) => _events.Add((Elapsed + dt, a));
    /// <summary>fn(u) with u 0→1 between absolute times start and start+dur; always ends with fn(1).</summary>
    public void Track(float start, float dur, Action<float> fn) => _tracks.Add((start, MathF.Max(dur, 0.0001f), fn));
    /// <summary>Like Track but starting now (+delay).</summary>
    public void Tween(float dur, Action<float> fn, float delay = 0f) => Track(Elapsed + delay, dur, fn);
    public void Loop(Action<float> fn) => _loops.Add(fn);

    // ---- nodes ----
    public T Put<T>(T node, Vector3 pos, Node3D? parent = null) where T : Node3D
    {
        (parent ?? this).AddChild(node);
        node.Position = pos;
        return node;
    }

    public static Shader LoadShader(string name)
    {
        if (!Shaders.TryGetValue(name, out var s)) Shaders[name] = s = GD.Load<Shader>($"res://shaders/character_vfx_{name}.gdshader");
        return s;
    }

    public static ShaderMaterial Mat(string shader, params (string Name, Variant Value)[] ps)
    {
        var m = new ShaderMaterial { Shader = LoadShader(shader) };
        foreach (var (n, v) in ps) m.SetShaderParameter(n, v);
        return m;
    }

    /// <summary>Flat ground quad (faces +Y) with a shader material.</summary>
    public MeshInstance3D Ground(ShaderMaterial m, float size, Vector3 pos, Node3D? parent = null)
        => Put(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(size, size), Orientation = PlaneMesh.OrientationEnum.Y }, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 4f }, pos, parent);

    public MeshInstance3D MeshNode(Mesh mesh, Material m, Vector3 pos, Node3D? parent = null)
        => Put(new MeshInstance3D { Mesh = mesh, MaterialOverride = m, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 4f }, pos, parent);

    /// <summary>Camera-facing additive glow sprite. Animate with <see cref="SetGlow"/>.</summary>
    public MeshInstance3D Glow(Texture2D tex, Color c, float energy, float size, Vector3 pos, Node3D? parent = null)
        => MeshNode(new QuadMesh { Size = new Vector2(size, size) }, VfxLibrary.MakeGlowQuadMaterial(c, energy, tex), pos, parent);

    public static void SetGlow(MeshInstance3D mi, Color c, float energy, float alpha)
    {
        if (IsInstanceValid(mi) && mi.MaterialOverride is StandardMaterial3D m) m.AlbedoColor = new Color(c.R * energy, c.G * energy, c.B * energy, alpha);
    }

    /// <summary>Light that ramps up fast and decays; frees itself.</summary>
    public OmniLight3D Flash(Vector3 pos, Color c, float energy, float range, float dur, float delay = 0f, Node3D? parent = null)
    {
        var l = Put(new OmniLight3D { LightColor = c, LightEnergy = 0f, OmniRange = range, OmniAttenuation = 1.3f, ShadowEnabled = false }, pos, parent);
        float start = Elapsed + delay;
        Track(start, dur, u =>
        {
            if (!IsInstanceValid(l)) return;
            float k = u < 0.12f ? u / 0.12f : 1f - (u - 0.12f) / 0.88f;
            l.LightEnergy = energy * k * k;
            if (u >= 1f) l.QueueFree();
        });
        return l;
    }

    /// <summary>Steady light for auras; multiply by Intro in a Loop.</summary>
    public OmniLight3D Lamp(Vector3 pos, Color c, float energy, float range, Node3D? parent = null)
        => Put(new OmniLight3D { LightColor = c, LightEnergy = energy, OmniRange = range, OmniAttenuation = 1.3f, ShadowEnabled = false }, pos, parent);

    public GpuParticles3D Emit(P s, Vector3 pos, Node3D? parent = null)
    {
        var pm = new ParticleProcessMaterial
        {
            Direction = s.Dir, Spread = s.Spread,
            InitialVelocityMin = s.Vel * (1f - s.VelVar), InitialVelocityMax = s.Vel,
            Gravity = s.Gravity, Flatness = s.Flat,
            ScaleMin = s.Size * (1f - s.SizeVar), ScaleMax = s.Size,
            Color = s.Color,
            DampingMin = s.Damping, DampingMax = s.Damping,
            RadialAccelMin = s.Radial, RadialAccelMax = s.Radial,
            TangentialAccelMin = s.Tangential, TangentialAccelMax = s.Tangential,
        };
        if (s.RandomAngle && !s.Align) { pm.AngleMin = -180f; pm.AngleMax = 180f; }
        if (s.Spin != 0f) { pm.AngularVelocityMin = -s.Spin; pm.AngularVelocityMax = s.Spin; }
        if (s.Ramp != null) pm.ColorRamp = new GradientTexture1D { Gradient = s.Ramp };
        if (s.ScaleCurve != null) pm.ScaleCurve = new CurveTexture { Curve = s.ScaleCurve };
        switch (s.Shape)
        {
            case 1: pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere; pm.EmissionSphereRadius = s.Radius; break;
            case 2:
                pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Ring;
                pm.EmissionRingAxis = Vector3.Up; pm.EmissionRingRadius = s.Radius;
                pm.EmissionRingInnerRadius = s.RingInner >= 0 ? s.RingInner : s.Radius * 0.9f; pm.EmissionRingHeight = s.RingHeight;
                break;
            case 3: pm.EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box; pm.EmissionBoxExtents = s.Box; break;
        }
        if (s.Turbulence > 0f) { pm.TurbulenceEnabled = true; pm.TurbulenceNoiseStrength = s.Turbulence; pm.TurbulenceNoiseScale = 2.5f; }

        var tex = s.Tex ?? VfxTextures.Dot;
        int eKey = (int)MathF.Round(s.Energy * 10f), stKey = (int)MathF.Round(s.Stretch * 10f);
        var key = (tex.GetInstanceId(), s.Add, eKey, s.Align, stKey);
        if (!DrawMats.TryGetValue(key, out var dm))
        {
            dm = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                BlendMode = s.Add ? BaseMaterial3D.BlendModeEnum.Add : BaseMaterial3D.BlendModeEnum.Mix,
                VertexColorUseAsAlbedo = true,
                AlbedoTexture = tex,
                AlbedoColor = new Color(s.Energy, s.Energy, s.Energy, 1f),
                BillboardMode = s.Align ? BaseMaterial3D.BillboardModeEnum.Disabled : BaseMaterial3D.BillboardModeEnum.Particles,
                BillboardKeepScale = true,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                DisableReceiveShadows = true,
            };
            DrawMats[key] = dm;
        }
        var g = new GpuParticles3D
        {
            Amount = Math.Max(1, s.Amount), Lifetime = s.Life, OneShot = s.OneShot, Explosiveness = s.Explosive,
            ProcessMaterial = pm,
            DrawPass1 = new QuadMesh { Size = s.Align ? new Vector2(1f, s.Stretch) : Vector2.One, Material = dm },
            LocalCoords = s.Local, FixedFps = 60,
            VisibilityAabb = new Aabb(-s.Aabb * Vector3.One, 2f * s.Aabb * Vector3.One),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            TransformAlign = s.Align ? GpuParticles3D.TransformAlignEnum.ZBillboardYToVelocity : GpuParticles3D.TransformAlignEnum.Disabled,
            Randomness = 0.3f,
        };
        Put(g, pos, parent);
        g.Emitting = true;
        return g;
    }

    /// <summary>Carrier node that flies from → to between start and start+dur. When it lands, emitters stop, sprites/lights vanish and the node frees itself.</summary>
    public Node3D Projectile(Vector3 from, Vector3 to, float start, float dur, Func<float, Vector3>? path = null, Action? onArrive = null)
    {
        var n = Put(new Node3D(), from);
        n.Visible = start <= 0f;
        Func<float, Vector3> f = path ?? (u => from.Lerp(to, u));
        Track(start, dur, u =>
        {
            if (!IsInstanceValid(n)) return;
            n.Visible = true;
            var pos = f(u);
            var ahead = f(MathF.Min(1f, u + 0.02f)) - f(MathF.Max(0f, u - 0.02f));
            n.Position = pos;
            if (ahead.LengthSquared() > 1e-8f)
            {
                var d = ahead.Normalized();
                n.Basis = Basis.LookingAt(d, MathF.Abs(d.Y) > 0.98f ? Vector3.Right : Vector3.Up);
            }
            if (u >= 1f)
            {
                foreach (var c in n.GetChildren())
                {
                    if (c is GpuParticles3D g) g.Emitting = false;
                    else c.QueueFree();
                }
                var timer = GetTree().CreateTimer(1.6);
                timer.Timeout += () => { if (IsInstanceValid(n)) n.QueueFree(); };
                if (onArrive != null) Safe(onArrive);
            }
        });
        return n;
    }

    // ---- shared gradients / curves ----
    public static Gradient G(params (float Offset, Color Color)[] pts)
    {
        var o = new float[pts.Length];
        var c = new Color[pts.Length];
        for (int i = 0; i < pts.Length; i++) { o[i] = pts[i].Offset; c[i] = pts[i].Color; }
        return new Gradient { Offsets = o, Colors = c };
    }

    public static Gradient FadeRamp => G((0f, Colors.White), (0.55f, Colors.White), (1f, new Color(1, 1, 1, 0)));
    public static Gradient InOutRamp => G((0f, new Color(1, 1, 1, 0)), (0.18f, Colors.White), (0.65f, Colors.White), (1f, new Color(1, 1, 1, 0)));
    /// <summary>Fire colour over life; hot 1 = starts white-yellow, 0 = starts at the base colour (use low values for big additive stacks).</summary>
    public static Gradient FireRamp(Color c, float hot = 1f) => G((0f, new Color(1f, 0.95f, 0.75f, 0f)), (0.1f, c.Lerp(new Color(1f, 0.9f, 0.6f, 1f), hot)), (0.4f, c), (0.75f, new Color(c.R * 0.7f, c.G * 0.35f, c.B * 0.3f, 0.6f)), (1f, new Color(0.15f, 0.05f, 0.03f, 0f)));

    public static Curve C(params (float X, float Y)[] pts)
    {
        var c = new Curve();
        foreach (var (x, y) in pts) c.AddPoint(new Vector2(x, y));
        return c;
    }

    public static Curve Shrink => C((0f, 1f), (1f, 0f));
    public static Curve Grow => C((0f, 0.35f), (1f, 1f));
    public static Curve Pop => C((0f, 0.2f), (0.2f, 1f), (1f, 0.1f));
}

/// <summary>Returned by <see cref="VfxLibrary.Play"/>.</summary>
public sealed class VfxHandle
{
    private readonly VfxInstance? _fx;
    /// <summary>Completes when the effect has freed all its nodes.</summary>
    public Task Finished { get; }
    /// <summary>Seconds from Play to the impact moment (when OnImpact fires).</summary>
    public float ImpactTime { get; }
    public Node3D? Node => _fx != null && GodotObject.IsInstanceValid(_fx) ? _fx : null;

    internal VfxHandle(VfxInstance? fx, float impact)
    {
        _fx = fx;
        ImpactTime = impact;
        Finished = fx?.Done.Task ?? Task.CompletedTask;
    }

    /// <summary>Fades out a persistent effect (safe to call twice or after it ended).</summary>
    public void Stop()
    {
        if (_fx != null && GodotObject.IsInstanceValid(_fx)) _fx.Stop();
    }
}
