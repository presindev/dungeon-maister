using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.UI;

/// <summary>Material of the d20.</summary>
public enum DiceSkin { Bone, Brass, Gem }

/// <summary>What a settled die is marked as.</summary>
public enum DieMark { None, Kept, Dropped, Crit, Fumble }

/// <summary>
/// A transparent 3D stage showing one or two d20s, displayed as a texture (rendered at 2× for crisp edges).
/// The throw is a deterministic animation, not a simulation: the die travels in decaying bounces while
/// rolling about the axis its travel implies plus a decaying tumble, and both rotations are defined as
/// "what is still to come", so at the end the orientation is exactly <see cref="D20Geometry.RestOrientation"/>
/// for the requested number. The UI never decides a result; it lands on the number it is given.
/// </summary>
public partial class DiceTray : TextureRect
{
    sealed class Die
    {
        public Node3D Node = null!;
        public MeshInstance3D Body = null!, Shadow = null!, Ring = null!;
        public ShaderMaterial Mat = null!, ShadowMat = null!, RingMat = null!;
        public int Number;
        public Quaternion Target;
        public Vector3 Rest, Dir, TumbleAxis;
        public float Distance, Delay, Duration, Tumble, Scale = 1f;
        public int BouncesHeard;
    }

    static readonly float[] Knots = { 0f, 0.27f, 0.50f, 0.67f, 0.80f, 0.90f, 1f };
    static readonly float[] Heights = { 2.3f, 1.25f, 0.6f, 0.26f, 0.09f, 0f };
    static Texture2D? _atlasCached;

    readonly List<Die> _dice = new();
    readonly bool _dropIn;
    readonly float _viewHeight;
    SubViewport _vp = null!;
    Camera3D _cam = null!;
    Node3D _root = null!;
    SubViewport? _atlasVp;
    int _atlasFrames;
    float _time;
    bool _rolling;
    DiceSkin _skin = DiceSkin.Bone;

    /// <summary>Fired when a die hits the table (index, bounce number from 0): the hook for "dice.land".</summary>
    public event Action<int, int>? Bounced;
    /// <summary>Fired once when every die has come to rest.</summary>
    public event Action? Settled;

    public DiceSkin Skin { get => _skin; set { _skin = value; foreach (var d in _dice) ApplySkin(d.Mat, value); } }
    /// <summary>Freeze the animation clock (the lab uses this for mid-tumble shots).</summary>
    public bool Paused { get; set; }
    public bool IsRolling => _rolling;
    public int Count => _dice.Count;

    /// <param name="size">Design-pixel size of the stage.</param>
    /// <param name="viewHeight">World units visible top to bottom at the table (a die is 2 across): smaller = closer.</param>
    /// <param name="dropIn">Dice drop in from above instead of rolling in from the right edge (small stages).</param>
    public DiceTray(Vector2 size, float viewHeight = 6.6f, bool dropIn = false)
    {
        _dropIn = dropIn; _viewHeight = viewHeight;
        CustomMinimumSize = size; Size = size;
        ExpandMode = ExpandModeEnum.IgnoreSize;
        StretchMode = StretchModeEnum.Scale;
        MouseFilter = MouseFilterEnum.Ignore;
        TextureFilter = TextureFilterEnum.Linear;
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha };
    }

    public override void _Ready()
    {
        var size = CustomMinimumSize;
        _vp = new SubViewport
        {
            OwnWorld3D = true, TransparentBg = true, Size = new Vector2I((int)(size.X * 2), (int)(size.Y * 2)),
            Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, PositionalShadowAtlasSize = 0,
        };
        AddChild(_vp);
        var sky = new ProceduralSkyMaterial
        {
            SkyTopColor = new Color(0.55f, 0.62f, 0.8f), SkyHorizonColor = new Color(1.0f, 0.82f, 0.6f), SkyCurve = 0.25f,
            GroundBottomColor = new Color(0.05f, 0.05f, 0.07f), GroundHorizonColor = new Color(0.5f, 0.36f, 0.24f), SunAngleMax = 30f, SunCurve = 0.15f,
        };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color(0, 0, 0, 0), Sky = new Sky { SkyMaterial = sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = 0.5f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapWhite = 6f,
        };
        _vp.AddChild(new WorldEnvironment { Environment = env });
        _vp.AddChild(new DirectionalLight3D { LightEnergy = 1.55f, LightColor = new Color(1f, 0.93f, 0.8f), RotationDegrees = new Vector3(-52, 38, 0), ShadowEnabled = false });
        _vp.AddChild(new DirectionalLight3D { LightEnergy = 0.55f, LightColor = new Color(0.6f, 0.72f, 1f), RotationDegrees = new Vector3(-30, -120, 0) });
        _vp.AddChild(new DirectionalLight3D { LightEnergy = 0.9f, LightColor = new Color(1f, 0.75f, 0.5f), RotationDegrees = new Vector3(-12, 170, 0) });
        _cam = new Camera3D { Fov = 26 };
        _vp.AddChild(_cam);
        var look = new Vector3(0, 0.45f, 0.1f);
        float distance = _viewHeight / (2f * Mathf.Tan(Mathf.DegToRad(_cam.Fov) / 2f));
        _cam.LookAtFromPosition(look + new Vector3(0, 0.958f, 0.287f) * distance, look, Vector3.Up);
        _root = new Node3D();
        _vp.AddChild(_root);
        Texture = _vp.GetTexture();

        if (_atlasCached == null)
        {
            _atlasVp = new SubViewport
            {
                Size = new Vector2I(D20AtlasPainter.Cell * D20Geometry.AtlasCols, D20AtlasPainter.Cell * D20Geometry.AtlasRows),
                Disable3D = true, TransparentBg = false, RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            };
            _atlasVp.AddChild(new D20AtlasPainter());
            AddChild(_atlasVp);
        }
        SetProcess(true);
    }

    Texture2D Atlas => _atlasCached ?? (_atlasVp != null ? _atlasVp.GetTexture() : throw new InvalidOperationException("atlas missing"));

    static void ApplySkin(ShaderMaterial m, DiceSkin skin)
    {
        void P(string n, Variant v) => m.SetShaderParameter(n, v);
        switch (skin)
        {
            case DiceSkin.Brass:
                P("body_color", new Color("#c79a48")); P("body_color2", new Color("#7d5a26")); P("numeral_color", new Color("#17110a"));
                P("body_metallic", 1f); P("body_roughness", 0.3f); P("numeral_metallic", 0.2f); P("numeral_roughness", 0.85f);
                P("marble", 0.55f); P("gem", 0f); P("rim_amount", 0f);
                break;
            case DiceSkin.Gem:
                P("body_color", new Color("#6a0f1e")); P("body_color2", new Color("#2c0610")); P("numeral_color", new Color("#f1cf7c"));
                P("body_metallic", 0.15f); P("body_roughness", 0.05f); P("numeral_metallic", 1f); P("numeral_roughness", 0.28f);
                P("marble", 0.35f); P("gem", 1f); P("rim_amount", 0.5f);
                break;
            default:
                P("body_color", new Color("#d6c8a4")); P("body_color2", new Color("#a48c62")); P("numeral_color", new Color("#231709"));
                P("body_metallic", 0f); P("body_roughness", 0.4f); P("numeral_metallic", 0f); P("numeral_roughness", 0.7f);
                P("marble", 0.6f); P("gem", 0f); P("rim_amount", 0.25f);
                break;
        }
    }

    static Shader? _dieShader, _groundShader;

    Die Make()
    {
        _dieShader ??= GD.Load<Shader>("res://shaders/ui_dice.gdshader");
        _groundShader ??= GD.Load<Shader>("res://shaders/ui_dice_ground.gdshader");
        var d = new Die { Node = new Node3D() };
        d.Mat = new ShaderMaterial { Shader = _dieShader };
        d.Mat.SetShaderParameter("atlas", Atlas);
        ApplySkin(d.Mat, _skin);
        d.Body = new MeshInstance3D { Mesh = D20Geometry.Mesh, MaterialOverride = d.Mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        d.Node.AddChild(d.Body);
        d.ShadowMat = new ShaderMaterial { Shader = _groundShader };
        d.ShadowMat.SetShaderParameter("mode", 0);
        d.ShadowMat.SetShaderParameter("color", new Color(0, 0, 0, 0.78f));
        d.Shadow = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(1, 1), Orientation = PlaneMesh.OrientationEnum.Y }, MaterialOverride = d.ShadowMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        d.RingMat = new ShaderMaterial { Shader = _groundShader };
        d.RingMat.SetShaderParameter("mode", 1);
        d.RingMat.SetShaderParameter("strength", 0f);
        d.Ring = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(1, 1), Orientation = PlaneMesh.OrientationEnum.Y }, MaterialOverride = d.RingMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        _root.AddChild(d.Shadow); _root.AddChild(d.Ring); _root.AddChild(d.Node);
        return d;
    }

    void Prepare(IReadOnlyList<int> numbers, ulong seed)
    {
        foreach (var d in _dice) { d.Node.QueueFree(); d.Shadow.QueueFree(); d.Ring.QueueFree(); }
        _dice.Clear();
        var rng = new RandomNumberGenerator { Seed = seed == 0 ? 1 : seed };
        int n = Mathf.Clamp(numbers.Count, 1, 2);
        for (int i = 0; i < n; i++)
        {
            var d = Make();
            d.Number = Mathf.Clamp(numbers[i], 1, 20);
            d.Target = D20Geometry.RestOrientation(d.Number, rng.RandfRange(-0.3f, 0.3f));
            float spread = _dropIn ? 1.25f : 1.55f;
            d.Rest = n == 1 ? new Vector3(0, 0, _dropIn ? 0 : 0.2f) : new Vector3(i == 0 ? -spread : spread, 0, _dropIn ? 0 : (i == 0 ? 0.35f : -0.1f));
            // thrown in from the right, each die on its own lane so they never cross
            d.Dir = new Vector3(-1f, 0, (i == 0 ? 0.16f : -0.12f) + rng.RandfRange(-0.04f, 0.04f)).Normalized();
            // rolled in from beyond the right edge of the stage, or dropped almost straight down
            float halfWidth = _viewHeight * Size.X / Mathf.Max(1f, Size.Y) / 2f;
            d.Distance = _dropIn ? 1.1f + i * 0.3f : halfWidth + 2.2f - d.Rest.X + i * 1.2f;
            d.Delay = i * 0.09f;
            d.Duration = (_dropIn ? 0.95f : 1.25f + d.Distance * 0.035f) + i * 0.14f;
            d.Tumble = rng.RandfRange(7f, 10f) * (rng.Randf() < 0.5f ? -1 : 1);
            d.TumbleAxis = new Vector3(rng.RandfRange(-1, 1), rng.RandfRange(0.3f, 1), rng.RandfRange(-1, 1)).Normalized();
            _dice.Add(d);
        }
    }

    /// <summary>Change the stage size (the overlay stretches it to the screen edge so dice enter from off-screen).</summary>
    public void Resize(Vector2 size)
    {
        if (size.IsEqualApprox(CustomMinimumSize)) return;
        CustomMinimumSize = size; Size = size;
        if (_vp != null) _vp.Size = new Vector2I((int)(size.X * 2), (int)(size.Y * 2));
    }

    /// <summary>
    /// Throw the dice so they land on <paramref name="numbers"/> (one or two values, left to right at rest).
    /// Returns the seconds until the last die is at rest. <paramref name="seed"/> only varies the flight.
    /// </summary>
    public float Roll(IReadOnlyList<int> numbers, ulong seed = 1)
    {
        Prepare(numbers, seed);
        _time = 0; _rolling = true;
        if (Motion.Reduced) { ShowSettled(numbers, seed); return 0f; }
        Pose();
        float total = 0;
        foreach (var d in _dice) total = Mathf.Max(total, d.Delay + d.Duration);
        return total;
    }

    /// <summary>Show the dice already at rest on <paramref name="numbers"/>.</summary>
    public void ShowSettled(IReadOnlyList<int> numbers, ulong seed = 1)
    {
        Prepare(numbers, seed);
        _time = 100f; _rolling = false;
        Pose();
    }

    /// <summary>Jump the animation clock (seconds since the throw); used by the lab with <see cref="Paused"/>.</summary>
    public void Seek(float seconds) { _time = seconds; Pose(); }

    public override void _Process(double delta)
    {
        if (_atlasVp != null && ++_atlasFrames >= 4)
        {
            if (_atlasCached == null)
            {
                var img = _atlasVp.GetTexture().GetImage();
                img.GenerateMipmaps();
                _atlasCached = ImageTexture.CreateFromImage(img);
            }
            foreach (var d in _dice) d.Mat.SetShaderParameter("atlas", _atlasCached);
            _atlasVp.QueueFree(); _atlasVp = null;
        }
        if (!_rolling || Paused) return;
        _time += (float)delta;
        Pose();
        bool done = true;
        for (int i = 0; i < _dice.Count; i++)
        {
            var d = _dice[i];
            float t = (_time - d.Delay) / d.Duration;
            while (d.BouncesHeard < 4 && t >= Knots[d.BouncesHeard + 1]) { Bounced?.Invoke(i, d.BouncesHeard); d.BouncesHeard++; }
            if (t < 1f) done = false;
        }
        if (done) { _rolling = false; Settled?.Invoke(); }
    }

    void Pose()
    {
        foreach (var d in _dice)
        {
            float t = Mathf.Clamp((_time - d.Delay) / d.Duration, 0f, 1f);
            float travelled = 1f - Mathf.Pow(1f - t, 2.4f);
            float remaining = d.Distance * (1f - travelled);
            float h = 0f;
            for (int k = 0; k < Knots.Length - 1; k++)
            {
                if (t > Knots[k + 1]) continue;
                float u = (t - Knots[k]) / (Knots[k + 1] - Knots[k]);
                h = (k == 0 ? Heights[0] * (1f - u * u) : Heights[k] * 4f * u * (1f - u)) * (_dropIn ? 0.5f : 1f);
                break;
            }
            float rollAngle = remaining / 1.15f;
            float tumbleAngle = d.Tumble * Mathf.Pow(1f - t, 2.2f);
            var rollAxis = Vector3.Up.Cross(d.Dir).Normalized();
            var q = new Quaternion(rollAxis, -rollAngle) * new Quaternion(d.TumbleAxis, -tumbleAngle) * d.Target;
            float unsettled = Mathf.Clamp((Mathf.Abs(rollAngle) + Mathf.Abs(tumbleAngle)) / 0.7f, 0f, 1f);
            float y = D20Geometry.InRadius + h + (D20Geometry.CircumRadius - D20Geometry.InRadius) * unsettled * 0.85f;
            var p = d.Rest - d.Dir * remaining;
            d.Node.Position = new Vector3(p.X, y * d.Scale, p.Z);
            d.Node.Quaternion = q.Normalized();
            d.Node.Scale = Vector3.One * d.Scale;
            float lift = y - D20Geometry.InRadius;
            float s = (3.5f + lift * 0.9f) * d.Scale;
            d.Shadow.Position = new Vector3(p.X + lift * 0.25f, 0.01f, p.Z + 0.12f + lift * 0.2f);
            d.Shadow.Scale = new Vector3(s, 1, s);
            d.ShadowMat.SetShaderParameter("strength", 1f / (1f + lift * 0.9f));
            d.Ring.Position = new Vector3(p.X, 0.02f, p.Z);
        }
    }

    /// <summary>Mark a settled die: brass ring for the kept one, dim and shrink the dropped one, gold or red fire for a natural 20 or 1.</summary>
    public void Mark(int index, DieMark mark)
    {
        if (index < 0 || index >= _dice.Count) return;
        var d = _dice[index];
        if (mark == DieMark.None)
        {
            d.Ring.Visible = false;
            d.Mat.SetShaderParameter("numeral_glow", 0f); d.Mat.SetShaderParameter("dim", 0f); d.Mat.SetShaderParameter("top_light", 0f);
            return;
        }
        float dur = Motion.Reduced ? 0.001f : 0.4f;
        var tw = CreateTween().SetParallel();
        void Ring(Color c, float strength, float size)
        {
            d.Ring.Visible = true;
            d.Ring.Scale = new Vector3(size, 1, size);
            d.RingMat.SetShaderParameter("color", c);
            tw.TweenMethod(Callable.From<float>(v => d.RingMat.SetShaderParameter("strength", v)), 0f, strength, dur);
        }
        void Glow(Color c, float amount)
        {
            d.Mat.SetShaderParameter("glow_color", c);
            tw.TweenMethod(Callable.From<float>(v => d.Mat.SetShaderParameter("numeral_glow", v)), 0f, amount, dur * 1.5f);
        }
        void Top() => tw.TweenMethod(Callable.From<float>(v => d.Mat.SetShaderParameter("top_light", v)), 0f, 1f, dur);
        switch (mark)
        {
            case DieMark.Kept:
                Ring(UiTheme.BrassBright.A(0.9f), 1f, 3.5f);
                Top();
                break;
            case DieMark.Crit:
                Top();
                Ring(UiTheme.Crit, 1.25f, 3.9f);
                Glow(new Color(1f, 0.78f, 0.3f), 1f);
                break;
            case DieMark.Fumble:
                Top();
                Ring(new Color(0.9f, 0.16f, 0.12f), 1.15f, 3.8f);
                Glow(new Color(1f, 0.14f, 0.08f), 0.9f);
                break;
            case DieMark.Dropped:
                tw.TweenMethod(Callable.From<float>(v => d.Mat.SetShaderParameter("dim", v)), 0f, 1f, dur);
                tw.TweenMethod(Callable.From<float>(v => { d.Scale = v; Pose(); }), 1f, 0.74f, dur).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
                tw.TweenMethod(Callable.From<float>(v => d.ShadowMat.SetShaderParameter("color", new Color(0, 0, 0, v))), 0.78f, 0.4f, dur);
                break;
        }
    }

    /// <summary>Position of a die in this control's local coordinates (for 2D flourishes drawn around it).</summary>
    public Vector2 DiePoint(int index)
    {
        if (index < 0 || index >= _dice.Count) return Size / 2f;
        var sp = _cam.UnprojectPosition(_dice[index].Node.Position);
        return sp / (Vector2)_vp.Size * Size;
    }
}
