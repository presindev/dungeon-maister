using System;
using Godot;

namespace DmGame.UI;

public enum FrameStyle
{
    /// <summary>Night-blue HUD glass with a brass hairline and corner brackets.</summary>
    Glass,
    /// <summary>The same glass without ornaments, for small or nested surfaces.</summary>
    GlassPlain,
    /// <summary>Parchment sheet with ink rules, for documents and cards (use Ink label styles inside).</summary>
    Parchment,
    /// <summary>Dark recessed well (slots, lists inside a panel).</summary>
    Inset,
    /// <summary>Almost invisible gradient backing for text over the 3D world.</summary>
    Veil,
}

/// <summary>
/// The panel frame of the game: a PanelContainer whose border, sheen, grain and corner ornaments are drawn
/// procedurally, so it is crisp at any size and needs no 9-slice texture.
/// </summary>
public partial class Frame : PanelContainer
{
    FrameStyle _style = FrameStyle.Glass;
    Color? _accent;
    int _padH = UiTheme.S4, _padV = UiTheme.S3;
    static ImageTexture? _grain;

    public FrameStyle Style { get => _style; set { _style = value; Apply(); } }
    /// <summary>Optional border/ornament colour override (e.g. blood for danger, verdigris for success).</summary>
    public Color? Accent { get => _accent; set { _accent = value; Apply(); } }
    public bool Shadow { get; set; } = true;

    public Frame() { Apply(); }
    public Frame(FrameStyle style, int padH = UiTheme.S4, int padV = UiTheme.S3, bool shadow = true)
    {
        _style = style; _padH = padH; _padV = padV; Shadow = shadow;
        Apply();
    }

    public void SetPadding(int h, int v) { _padH = h; _padV = v; Apply(); }

    void Apply()
    {
        StyleBoxFlat s;
        switch (_style)
        {
            case FrameStyle.Parchment:
                s = UiTheme.Box(UiTheme.Parchment, (_accent ?? UiTheme.InkSoft).A(0.9f), 1, 2, _padH, _padV);
                if (Shadow) s.WithShadow(22, 0.6f, 8);
                break;
            case FrameStyle.Inset:
                s = UiTheme.Box(UiTheme.Night0.A(0.72f), (_accent ?? UiTheme.BrassDeep).A(0.9f), 1, UiTheme.Radius, _padH, _padV);
                break;
            case FrameStyle.Veil:
                s = UiTheme.Box(Colors.Transparent, null, 0, 0, _padH, _padV);
                break;
            case FrameStyle.GlassPlain:
                s = UiTheme.Box(UiTheme.Night1.A(0.9f), (_accent ?? UiTheme.BrassDim).A(0.6f), 1, UiTheme.Radius, _padH, _padV);
                if (Shadow) s.WithShadow(12, 0.4f, 4);
                break;
            default:
                s = UiTheme.Box(UiTheme.Night1.A(0.93f), (_accent ?? UiTheme.BrassDim).A(0.75f), 1, UiTheme.Radius, _padH, _padV);
                if (Shadow) s.WithShadow(20, 0.5f, 6);
                break;
        }
        AddThemeStyleboxOverride("panel", s);
        QueueRedraw();
    }

    static ImageTexture Grain()
    {
        if (_grain != null) return _grain;
        const int n = 192;
        var noise = new FastNoiseLite { Seed = 7, Frequency = 0.035f, FractalOctaves = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth };
        var fine = new FastNoiseLite { Seed = 11, Frequency = 0.45f, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex };
        var img = Image.CreateEmpty(n, n, false, Image.Format.Rgba8);
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            // seamless by blending the four wrapped samples
            float fx = x / (float)n, fy = y / (float)n;
            float S(FastNoiseLite f, float ox, float oy) => f.GetNoise2D(x + ox, y + oy);
            float v = Mathf.Lerp(Mathf.Lerp(S(noise, 0, 0), S(noise, -n, 0), fx), Mathf.Lerp(S(noise, 0, -n), S(noise, -n, -n), fx), fy);
            float g = Mathf.Lerp(Mathf.Lerp(S(fine, 0, 0), S(fine, -n, 0), fx), Mathf.Lerp(S(fine, 0, -n), S(fine, -n, -n), fx), fy);
            float a = Mathf.Clamp(0.5f + v * 1.4f + g * 0.25f, 0, 1);
            img.SetPixel(x, y, new Color(0.36f, 0.26f, 0.12f, a * 0.15f));
        }
        return _grain = ImageTexture.CreateFromImage(img);
    }

    void Gradient(Rect2 r, Color top, Color bottom, bool horizontal = false)
    {
        var pts = new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) };
        var cols = horizontal ? new[] { top, bottom, bottom, top } : new[] { top, top, bottom, bottom };
        DrawPolygon(pts, cols);
    }

    public override void _Draw()
    {
        var size = Size;
        if (size.X < 8 || size.Y < 8) return;
        var full = new Rect2(Vector2.Zero, size);
        switch (_style)
        {
            case FrameStyle.Glass:
            {
                var brass = _accent ?? UiTheme.Brass;
                Gradient(new Rect2(1, 1, size.X - 2, Mathf.Min(56, size.Y - 2)), Colors.White.A(0.045f), Colors.White.A(0f));
                DrawRect(full.Grow(-4), brass.A(0.16f), false, 1f);
                float L = Mathf.Min(16, Mathf.Min(size.X, size.Y) * 0.25f);
                var c = (_accent ?? UiTheme.BrassBright).A(0.95f);
                void Corner(Vector2 p, Vector2 dx, Vector2 dy)
                {
                    DrawLine(p, p + dx * L, c, 2f);
                    DrawLine(p, p + dy * L, c, 2f);
                    var d = p + (dx + dy) * 7f;
                    DrawColoredPolygon(new[] { d - dx * 2.5f, d - dy * 2.5f, d + dx * 2.5f, d + dy * 2.5f }, c.A(0.8f));
                }
                Corner(new Vector2(1, 1), Vector2.Right, Vector2.Down);
                Corner(new Vector2(size.X - 1, 1), Vector2.Left, Vector2.Down);
                Corner(new Vector2(1, size.Y - 1), Vector2.Right, Vector2.Up);
                Corner(new Vector2(size.X - 1, size.Y - 1), Vector2.Left, Vector2.Up);
                break;
            }
            case FrameStyle.GlassPlain:
                Gradient(new Rect2(1, 1, size.X - 2, Mathf.Min(28, size.Y - 2)), Colors.White.A(0.04f), Colors.White.A(0f));
                break;
            case FrameStyle.Parchment:
            {
                DrawTextureRect(Grain(), full.Grow(-1), true);
                float e = Mathf.Min(46, Mathf.Min(size.X, size.Y) * 0.3f);
                var dark = new Color(0.45f, 0.33f, 0.16f, 0.34f);
                var none = dark.A(0);
                Gradient(new Rect2(1, 1, size.X - 2, e), dark, none);
                Gradient(new Rect2(1, size.Y - 1 - e, size.X - 2, e), none, dark);
                Gradient(new Rect2(1, 1, e, size.Y - 2), dark, none, true);
                Gradient(new Rect2(size.X - 1 - e, 1, e, size.Y - 2), none, dark, true);
                var ink = (_accent ?? UiTheme.InkSoft);
                DrawRect(full.Grow(-5), ink.A(0.55f), false, 1f);
                DrawRect(full.Grow(-8), ink.A(0.22f), false, 1f);
                foreach (var p in new[] { new Vector2(5, 5), new Vector2(size.X - 5, 5), new Vector2(5, size.Y - 5), new Vector2(size.X - 5, size.Y - 5) })
                    DrawColoredPolygon(new[] { p + new Vector2(-3.5f, 0), p + new Vector2(0, -3.5f), p + new Vector2(3.5f, 0), p + new Vector2(0, 3.5f) }, ink);
                break;
            }
            case FrameStyle.Veil:
            {
                float w = size.X;
                Gradient(new Rect2(0, 0, w * 0.75f, size.Y), UiTheme.Night0.A(0.78f), UiTheme.Night0.A(0.62f), true);
                Gradient(new Rect2(w * 0.75f, 0, w * 0.25f, size.Y), UiTheme.Night0.A(0.62f), UiTheme.Night0.A(0f), true);
                break;
            }
        }
    }
}

/// <summary>Health-style bar: value, optional temporary layer, optional segment ticks and centred text; value changes glide.</summary>
public partial class Bar : Control
{
    float _value = 1, _max = 1, _temp, _shown = 1, _ghost = 1;
    public Color Fill { get; set; } = UiTheme.Blood;
    public Color TempFill { get; set; } = UiTheme.Steel;
    public Color Back { get; set; } = UiTheme.Night0.A(0.92f);
    public Color Border { get; set; } = UiTheme.BrassDeep;
    /// <summary>Draw tick marks every this many units (0 = none).</summary>
    public float TickEvery { get; set; }
    /// <summary>Centred caption; null shows nothing. Use "{0}/{1}" style text you format yourself.</summary>
    public string? Caption { get; set; }
    public int CaptionSize { get; set; } = 12;

    public Bar() { CustomMinimumSize = new Vector2(40, 8); MouseFilter = MouseFilterEnum.Ignore; }

    public void Set(float value, float max, float temp = 0, bool animate = true)
    {
        _value = Mathf.Clamp(value, 0, Mathf.Max(max, 0.0001f)); _max = Mathf.Max(max, 0.0001f); _temp = Mathf.Max(0, temp);
        if (!animate || Motion.Reduced || !IsInsideTree()) { _shown = _ghost = _value; }
        SetProcess(true);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        _shown = Mathf.MoveToward(_shown, _value, Mathf.Max(_max * 0.9f, Mathf.Abs(_shown - _value) * 6f) * d);
        _ghost = _ghost < _shown ? _shown : Mathf.MoveToward(_ghost, _shown, _max * 0.35f * d);
        QueueRedraw();
        if (Mathf.IsEqualApprox(_shown, _value) && Mathf.IsEqualApprox(_ghost, _shown)) SetProcess(false);
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        DrawRect(r, Back);
        var inner = r.Grow(-1);
        float total = Mathf.Max(_max, _shown + _temp);
        float w = inner.Size.X;
        if (_ghost > _shown) DrawRect(new Rect2(inner.Position, new Vector2(w * _ghost / total, inner.Size.Y)), Colors.White.A(0.55f));
        var fr = new Rect2(inner.Position, new Vector2(w * _shown / total, inner.Size.Y));
        if (fr.Size.X > 0.5f)
        {
            DrawRect(fr, Fill);
            DrawRect(new Rect2(fr.Position, new Vector2(fr.Size.X, Mathf.Max(1, fr.Size.Y * 0.38f))), Colors.White.A(0.16f));
            DrawRect(new Rect2(fr.Position + new Vector2(0, fr.Size.Y * 0.72f), new Vector2(fr.Size.X, fr.Size.Y * 0.28f)), Colors.Black.A(0.2f));
        }
        if (_temp > 0)
        {
            var tr = new Rect2(inner.Position + new Vector2(fr.Size.X, 0), new Vector2(w * _temp / total, inner.Size.Y));
            DrawRect(tr, TempFill);
            DrawRect(new Rect2(tr.Position, new Vector2(tr.Size.X, Mathf.Max(1, tr.Size.Y * 0.38f))), Colors.White.A(0.22f));
        }
        if (TickEvery > 0)
            for (float v = TickEvery; v < total - 0.01f; v += TickEvery)
                DrawRect(new Rect2(inner.Position.X + w * v / total, inner.Position.Y, 1, inner.Size.Y), Colors.Black.A(0.45f));
        DrawRect(r, Border, false, 1f);
        if (!string.IsNullOrEmpty(Caption))
        {
            var font = UiTheme.Body(700);
            var ts = font.GetStringSize(Caption, HorizontalAlignment.Left, -1, CaptionSize);
            var pos = new Vector2((Size.X - ts.X) / 2f, (Size.Y - ts.Y) / 2f + font.GetAscent(CaptionSize));
            DrawStringOutline(font, pos, Caption, HorizontalAlignment.Left, -1, CaptionSize, 3, Colors.Black.A(0.7f));
            DrawString(font, pos, Caption, HorizontalAlignment.Left, -1, CaptionSize, UiTheme.Text);
        }
    }
}

/// <summary>A segmented progress clock (Blades-style): <see cref="Segments"/> wedges, <see cref="Filled"/> of them lit.</summary>
public partial class ClockDial : Control
{
    int _segments = 6, _filled;
    float _pulse;
    public Color Fill { get; set; } = UiTheme.Ember;
    public Color Rim { get; set; } = UiTheme.Brass;
    public Color Back { get; set; } = UiTheme.Night0.A(0.9f);
    /// <summary>Colour of unlit wedges (override on parchment).</summary>
    public Color Off { get; set; } = UiTheme.Night3.A(0.9f);
    public int Segments { get => _segments; set { _segments = Math.Max(1, value); QueueRedraw(); } }
    public int Filled { get => _filled; set { _filled = value; QueueRedraw(); } }

    public ClockDial() { CustomMinimumSize = new Vector2(44, 44); MouseFilter = MouseFilterEnum.Pass; }
    public ClockDial(int segments, int filled, float size = 44, Color? fill = null) : this()
    {
        _segments = Math.Max(1, segments); _filled = filled; CustomMinimumSize = new Vector2(size, size);
        if (fill is { } f) Fill = f;
    }

    /// <summary>Change the fill with a brief flare on the newly lit wedge.</summary>
    public void Advance(int filled)
    {
        _filled = filled;
        if (Motion.Reduced || !IsInsideTree()) { QueueRedraw(); return; }
        _pulse = 1;
        var tw = CreateTween();
        tw.TweenMethod(Callable.From<float>(v => { _pulse = v; QueueRedraw(); }), 1f, 0f, 0.9f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    public override void _Draw()
    {
        var c = Size / 2f;
        float r = Mathf.Min(Size.X, Size.Y) / 2f - 1.5f;
        DrawCircle(c, r, Back, true, -1, true);
        float gap = _segments > 1 ? 0.07f : 0f;
        for (int i = 0; i < _segments; i++)
        {
            float a0 = -Mathf.Pi / 2 + Mathf.Tau * i / _segments + gap / 2, a1 = -Mathf.Pi / 2 + Mathf.Tau * (i + 1) / _segments - gap / 2;
            bool on = i < _filled;
            var col = on ? Fill : Off;
            if (on && i == _filled - 1 && _pulse > 0) col = col.Lerp(Colors.White, _pulse * 0.7f);
            const int steps = 10;
            var pts = new Vector2[steps + 2];
            pts[0] = c + new Vector2(Mathf.Cos((a0 + a1) / 2), Mathf.Sin((a0 + a1) / 2)) * r * 0.24f;
            for (int k = 0; k <= steps; k++)
            {
                float a = Mathf.Lerp(a0, a1, k / (float)steps);
                pts[k + 1] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (r - 3f);
            }
            DrawColoredPolygon(pts, col);
        }
        DrawArc(c, r, 0, Mathf.Tau, 48, Rim, 1.5f, true);
        DrawCircle(c, r * 0.13f, Rim, true, -1, true);
    }
}

public enum PortraitShape { Circle, Tile }

/// <summary>
/// A portrait in a brass ring (or a rounded tile). Takes any <see cref="Texture2D"/>; with none it shows the
/// initial of <see cref="FallbackName"/> on a tinted ground, so layouts work before art exists.
/// </summary>
public partial class PortraitFrame : Control
{
    Texture2D? _tex;
    public Texture2D? Texture { get => _tex; set { _tex = value; QueueRedraw(); } }
    public PortraitShape Shape { get; set; } = PortraitShape.Circle;
    public Color Ring { get; set; } = UiTheme.Brass;
    public float RingWidth { get; set; } = 2f;
    /// <summary>Outer glow (current turn, selected). Transparent = none.</summary>
    public Color Glow { get; set; } = Colors.Transparent;
    /// <summary>Desaturated and darkened (dead, absent, not yet met).</summary>
    public bool Dimmed { get; set; }
    public string FallbackName { get; set; } = "";
    public Color FallbackTint { get; set; } = UiTheme.Night3;

    public PortraitFrame() { CustomMinimumSize = new Vector2(64, 64); MouseFilter = MouseFilterEnum.Pass; }
    public PortraitFrame(float size, Texture2D? tex = null, string fallbackName = "", PortraitShape shape = PortraitShape.Circle) : this()
    {
        CustomMinimumSize = new Vector2(size, size); _tex = tex; FallbackName = fallbackName; Shape = shape;
    }

    /// <summary>A face that is still being painted: the frame shows the initial and takes the picture as soon as there is one.</summary>
    public string AwaitKey { get; set; } = "";
    double _nextLook;

    public override void _Ready() => SetProcess(_tex == null && AwaitKey != "");

    public override void _Process(double delta)
    {
        if ((_nextLook -= delta) > 0) return;
        _nextLook = 0.25;
        if (_tex == null && UiServices.Portrait(AwaitKey) is { } painted) Texture = painted;
        if (_tex != null) SetProcess(false);
    }

    public override void _Draw()
    {
        var c = Size / 2f;
        float r = Mathf.Min(Size.X, Size.Y) / 2f - 2f;
        var mod = Dimmed ? new Color(0.45f, 0.45f, 0.5f) : Colors.White;
        if (Shape == PortraitShape.Circle)
        {
            if (Glow.A > 0) for (int i = 4; i >= 1; i--) DrawArc(c, r + i * 1.6f, 0, Mathf.Tau, 64, Glow.A(Glow.A * 0.22f), 3.2f, true);
            // A small frame is a face, a large one a bust.
            float half = Mathf.Lerp(0.33f, 0.5f, Mathf.Clamp((r - 26f) / 30f, 0, 1));
            var look = new Vector2(0.5f, 0.5f).Lerp(new Vector2(0.48f, 0.42f), (0.5f - half) / 0.17f);
            const int n = 56;
            var pts = new Vector2[n]; var uvs = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Tau * i / n;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                pts[i] = c + d * r; uvs[i] = look + d * half;
            }
            if (_tex != null) DrawColoredPolygon(pts, mod, uvs, _tex);
            else { DrawColoredPolygon(pts, FallbackTint.Darkened(Dimmed ? 0.4f : 0f)); DrawInitial(c, r); }
            DrawArc(c, r - 2.5f, 0, Mathf.Tau, 64, Colors.Black.A(0.35f), 3f, true);
            DrawArc(c, r, 0, Mathf.Tau, 64, Ring.Darkened(0.55f), RingWidth + 2.5f, true);
            DrawArc(c, r, 0, Mathf.Tau, 64, Dimmed ? Ring.Darkened(0.3f) : Ring, RingWidth, true);
        }
        else
        {
            var rect = new Rect2(Vector2.Zero, Size).Grow(-1);
            if (Glow.A > 0) for (int i = 3; i >= 1; i--) DrawRect(rect.Grow(i * 1.5f), Glow.A(Glow.A * 0.2f), false, 2.5f);
            if (_tex != null) DrawTextureRect(_tex, rect, false, mod);
            else { DrawRect(rect, FallbackTint.Darkened(Dimmed ? 0.4f : 0f)); DrawInitial(c, r); }
            DrawRect(rect, Colors.Black.A(0.5f), false, 3f);
            DrawRect(rect, Dimmed ? Ring.Darkened(0.3f) : Ring, false, RingWidth);
        }
    }

    void DrawInitial(Vector2 c, float r)
    {
        if (FallbackName.Length == 0) return;
        var font = UiTheme.Display(600);
        int fs = Mathf.Max(10, (int)(r * 0.95f));
        string s = FallbackName[..1].ToUpperInvariant();
        var ts = font.GetStringSize(s, HorizontalAlignment.Left, -1, fs);
        DrawString(font, new Vector2(c.X - ts.X / 2, c.Y - ts.Y / 2 + font.GetAscent(fs)), s, HorizontalAlignment.Left, -1, fs, UiTheme.Text.A(Dimmed ? 0.4f : 0.85f));
    }
}

/// <summary>An ornamental horizontal rule: hairline, fading ends, a small lozenge in the middle.</summary>
public partial class Divider : Control
{
    public Color Color { get; set; } = UiTheme.BrassDim;
    public bool Lozenge { get; set; } = true;
    public Divider() { CustomMinimumSize = new Vector2(24, 11); MouseFilter = MouseFilterEnum.Ignore; SizeFlagsHorizontal = SizeFlags.ExpandFill; }
    public Divider(Color color, bool lozenge = true) : this() { Color = color; Lozenge = lozenge; }

    public override void _Draw()
    {
        float y = Mathf.Floor(Size.Y / 2f) + 0.5f, w = Size.X, m = w / 2f;
        float gap = Lozenge ? 9 : 0;
        var clear = Color.A(0);
        // width -1 = one device pixel at any window scale, so the hairline never drops out
        DrawPolylineColors(new[] { new Vector2(0, y), new Vector2(w * 0.22f, y), new Vector2(m - gap, y) }, new[] { clear, Color, Color }, -1f);
        DrawPolylineColors(new[] { new Vector2(m + gap, y), new Vector2(w * 0.78f, y), new Vector2(w, y) }, new[] { Color, Color, clear }, -1f);
        if (Lozenge)
        {
            DrawColoredPolygon(new[] { new Vector2(m - 4, y), new Vector2(m, y - 4), new Vector2(m + 4, y), new Vector2(m, y + 4) }, Color);
        }
    }
}

public enum PipShape { Circle, Diamond, Bar }

/// <summary>A row of pips: spell slots, limited uses, death saves, action economy.</summary>
public partial class Pips : Control
{
    int _count = 3, _filled = 3;
    public int Count { get => _count; set { _count = value; Fit(); } }
    public int Filled { get => _filled; set { _filled = value; QueueRedraw(); } }
    public PipShape Shape { get; set; } = PipShape.Diamond;
    public Color On { get; set; } = UiTheme.BrassBright;
    public Color Off { get; set; } = UiTheme.Night4;
    public float PipSize { get; set; } = 10;
    public float Gap { get; set; } = 4;

    public Pips() { MouseFilter = MouseFilterEnum.Ignore; Fit(); }
    public Pips(int count, int filled, PipShape shape = PipShape.Diamond, Color? on = null, float size = 10) : this()
    {
        _count = count; _filled = filled; Shape = shape; PipSize = size;
        if (on is { } c) On = c;
        Fit();
    }

    void Fit()
    {
        float w = Shape == PipShape.Bar ? PipSize * 1.8f : PipSize;
        CustomMinimumSize = new Vector2(Math.Max(0, _count) * (w + Gap) - Gap, PipSize);
        QueueRedraw();
    }

    public override void _Draw()
    {
        float w = Shape == PipShape.Bar ? PipSize * 1.8f : PipSize;
        float y = Size.Y / 2f, h = PipSize / 2f;
        for (int i = 0; i < _count; i++)
        {
            var c = new Vector2(i * (w + Gap) + w / 2f, y);
            var col = i < _filled ? On : Off;
            switch (Shape)
            {
                case PipShape.Circle:
                    DrawCircle(c, h - 0.5f, col, true, -1, true);
                    DrawArc(c, h - 0.5f, 0, Mathf.Tau, 20, Colors.Black.A(0.5f), 1f, true);
                    break;
                case PipShape.Bar:
                    DrawRect(new Rect2(c.X - w / 2, y - h * 0.5f, w, h), col);
                    DrawRect(new Rect2(c.X - w / 2, y - h * 0.5f, w, h), Colors.Black.A(0.5f), false, 1f);
                    break;
                default:
                    var pts = new[] { c + new Vector2(-h, 0), c + new Vector2(0, -h), c + new Vector2(h, 0), c + new Vector2(0, h) };
                    DrawColoredPolygon(pts, col);
                    DrawPolyline(new[] { pts[0], pts[1], pts[2], pts[3], pts[0] }, Colors.Black.A(0.5f), 1f, true);
                    break;
            }
        }
    }
}
