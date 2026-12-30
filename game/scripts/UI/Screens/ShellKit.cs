using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.UI;

public enum ShadeMode
{
    /// <summary>Dark on the left, clear on the right: a menu column beside the 3D backdrop.</summary>
    LeftVeil,
    /// <summary>Even dim with darker edges: modal screens.</summary>
    Vignette,
    /// <summary>Near-black table with a soft pool of light in the middle.</summary>
    Table,
    /// <summary>Dark with a blood-tinted edge: death.</summary>
    Blood,
}

/// <summary>Full-rect gradient shading drawn between the 3D backdrop and a shell screen.</summary>
public partial class ShellShade : Control
{
    public ShadeMode Mode { get; set; }
    public float Strength { get; set; } = 1f;

    public ShellShade() { SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); MouseFilter = MouseFilterEnum.Stop; }
    public ShellShade(ShadeMode mode, float strength = 1f) : this() { Mode = mode; Strength = strength; }

    void Grad(Rect2 r, Color a, Color b, bool horizontal)
    {
        var pts = new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) };
        DrawPolygon(pts, horizontal ? new[] { a, b, b, a } : new[] { a, a, b, b });
    }

    public override void _Draw()
    {
        var s = Size;
        var n = UiTheme.Night0;
        switch (Mode)
        {
            case ShadeMode.LeftVeil:
                Grad(new Rect2(0, 0, s.X * 0.36f, s.Y), n.A(0.94f * Strength), n.A(0.78f * Strength), true);
                Grad(new Rect2(s.X * 0.36f, 0, s.X * 0.30f, s.Y), n.A(0.78f * Strength), n.A(0f), true);
                Grad(new Rect2(0, s.Y * 0.72f, s.X, s.Y * 0.28f), n.A(0), n.A(0.8f * Strength), false);
                Grad(new Rect2(0, 0, s.X, s.Y * 0.16f), n.A(0.55f * Strength), n.A(0), false);
                break;
            case ShadeMode.Vignette:
            case ShadeMode.Blood:
            case ShadeMode.Table:
            {
                float baseA = Mode == ShadeMode.Table ? 0.86f : Mode == ShadeMode.Blood ? 0.8f : 0.66f;
                DrawRect(new Rect2(Vector2.Zero, s), n.A(baseA * Strength));
                var edge = Mode == ShadeMode.Blood ? new Color(0.16f, 0.015f, 0.015f) : new Color(0, 0, 0);
                float e = Mode == ShadeMode.Blood ? 0.62f : 0.6f;
                Grad(new Rect2(0, 0, s.X, s.Y * 0.3f), edge.A(e), edge.A(0), false);
                Grad(new Rect2(0, s.Y * 0.7f, s.X, s.Y * 0.3f), edge.A(0), edge.A(e), false);
                Grad(new Rect2(0, 0, s.X * 0.22f, s.Y), edge.A(e), edge.A(0), true);
                Grad(new Rect2(s.X * 0.78f, 0, s.X * 0.22f, s.Y), edge.A(0), edge.A(e), true);
                if (Mode == ShadeMode.Table)
                {
                    // warm pool of candle light
                    var c = new Vector2(s.X * 0.42f, s.Y * 0.52f);
                    const int seg = 48;
                    var pts = new Vector2[seg]; var cols = new Color[seg];
                    for (int i = 0; i < seg; i++)
                    {
                        float a = Mathf.Tau * i / seg;
                        pts[i] = c + new Vector2(Mathf.Cos(a) * s.X * 0.5f, Mathf.Sin(a) * s.Y * 0.55f);
                        cols[i] = new Color(0.55f, 0.36f, 0.16f, 0f);
                    }
                    // fan by hand: centre lit, rim clear
                    for (int i = 0; i < seg; i++)
                        DrawPolygon(new[] { c, pts[i], pts[(i + 1) % seg] }, new[] { new Color(0.55f, 0.36f, 0.16f, 0.17f), cols[i], cols[i] });
                }
                break;
            }
        }
    }
}

/// <summary>Large left-aligned menu entry with a brass lozenge that appears on hover/focus, and an optional sub-line.</summary>
public partial class ShellMenuButton : Button
{
    public string SubLine { get; set; } = "";
    public bool Centered { get; set; }

    public ShellMenuButton(string text, string subLine = "", bool centered = false, int fontSize = 21)
    {
        Text = text.ToUpperInvariant(); SubLine = subLine; Centered = centered;
        ThemeTypeVariation = "ButtonMenu";
        Alignment = centered ? HorizontalAlignment.Center : HorizontalAlignment.Left;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        AddThemeFontSizeOverride("font_size", fontSize);
        var pad = centered ? 26 : 34;
        foreach (var st in new[] { "normal", "hover", "pressed", "disabled", "focus" })
        {
            var sb = new StyleBoxFlat { BgColor = Colors.Transparent };
            if (st is "hover" or "pressed") sb.BgColor = UiTheme.Brass.A(st == "hover" ? 0.07f : 0.14f);
            if (st == "focus") { sb.BgColor = UiTheme.Brass.A(0.09f); sb.BorderColor = UiTheme.Brass.A(0.55f); sb.BorderWidthBottom = 1; }
            sb.ContentMarginLeft = pad; sb.ContentMarginRight = centered ? pad : 20;
            sb.ContentMarginTop = 9; sb.ContentMarginBottom = subLine != "" ? 27 : 9;
            AddThemeStyleboxOverride(st, sb);
        }
        Pressed += () => UiServices.PlaySound("ui.confirm");
        MouseEntered += () => { if (!Disabled) { UiServices.PlaySound("ui.hover"); QueueRedraw(); } };
        MouseExited += QueueRedraw;
        FocusEntered += () => { UiServices.PlaySound("ui.hover"); QueueRedraw(); };
        FocusExited += QueueRedraw;
    }

    public override void _Draw()
    {
        bool hot = !Disabled && (HasFocus() || IsHovered());
        if (hot)
        {
            float y = (Size.Y - (SubLine != "" ? 18 : 0)) / 2f;
            void Loz(float x) => DrawColoredPolygon(new[] { new Vector2(x - 5, y), new Vector2(x, y - 5), new Vector2(x + 5, y), new Vector2(x, y + 5) }, UiTheme.BrassBright);
            Loz(15);
            if (Centered) Loz(Size.X - 15);
        }
        if (SubLine != "")
        {
            var font = UiTheme.BodyItalic();
            const int fs = 15;
            float w = font.GetStringSize(SubLine, HorizontalAlignment.Left, -1, fs).X;
            float x = Centered ? (Size.X - w) / 2f : 34;
            DrawString(font, new Vector2(x, Size.Y - 10), SubLine, HorizontalAlignment.Left, Size.X - x - 8, fs, (Disabled ? UiTheme.TextFaint : UiTheme.TextDim).A(hot ? 1f : 0.85f));
        }
    }
}

/// <summary>A row of mutually exclusive options joined like a segmented control.</summary>
public partial class SegmentedChoice : HBoxContainer
{
    public event Action<string>? Changed;
    readonly Dictionary<string, Button> _buttons = new();
    readonly ButtonGroup _group = new();
    public string Selected { get; private set; } = "";

    public SegmentedChoice(IEnumerable<(string Id, string Label)> options, string selected, bool ink = false, int minWidth = 0)
    {
        AddThemeConstantOverride("separation", -1);
        var list = new List<(string Id, string Label)>(options);
        for (int i = 0; i < list.Count; i++)
        {
            var (id, label) = list[i];
            var b = new Button { Text = label.ToUpperInvariant(), ToggleMode = true, ButtonGroup = _group, FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand };
            if (minWidth > 0) b.CustomMinimumSize = new Vector2(minWidth, 0);
            b.AddThemeFontSizeOverride("font_size", 12);
            int rl = i == 0 ? 3 : 0, rr = i == list.Count - 1 ? 3 : 0;
            StyleBoxFlat Sb(Color bg, Color border)
            {
                var s = new StyleBoxFlat { BgColor = bg, BorderColor = border, AntiAliasing = true };
                s.SetBorderWidthAll(1);
                s.CornerRadiusTopLeft = s.CornerRadiusBottomLeft = rl; s.CornerRadiusTopRight = s.CornerRadiusBottomRight = rr;
                s.ContentMarginLeft = s.ContentMarginRight = 14; s.ContentMarginTop = s.ContentMarginBottom = 7;
                return s;
            }
            if (ink)
            {
                b.AddThemeStyleboxOverride("normal", Sb(UiTheme.Ink.A(0.04f), UiTheme.InkSoft.A(0.6f)));
                b.AddThemeStyleboxOverride("hover", Sb(UiTheme.Ink.A(0.12f), UiTheme.InkSoft));
                b.AddThemeStyleboxOverride("pressed", Sb(UiTheme.Ink.A(0.9f), UiTheme.Ink));
                b.AddThemeStyleboxOverride("hover_pressed", Sb(UiTheme.Ink.A(0.9f), UiTheme.Ink));
                b.AddThemeColorOverride("font_color", UiTheme.InkSoft); b.AddThemeColorOverride("font_hover_color", UiTheme.Ink);
                b.AddThemeColorOverride("font_pressed_color", UiTheme.Parchment); b.AddThemeColorOverride("font_hover_pressed_color", UiTheme.Parchment);
            }
            else
            {
                b.AddThemeStyleboxOverride("normal", Sb(UiTheme.Night0.A(0.7f), UiTheme.BrassDim.A(0.7f)));
                b.AddThemeStyleboxOverride("hover", Sb(UiTheme.Night3, UiTheme.BrassDim));
                b.AddThemeStyleboxOverride("pressed", Sb(new Color("#6f5522"), UiTheme.Brass));
                b.AddThemeStyleboxOverride("hover_pressed", Sb(new Color("#8a6a2c"), UiTheme.BrassBright));
                b.AddThemeColorOverride("font_color", UiTheme.TextDim);
                b.AddThemeColorOverride("font_pressed_color", new Color("#fff3d6")); b.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
            }
            if (id == selected) { b.ButtonPressed = true; Selected = id; }
            b.Pressed += () => { if (Selected == id) return; Selected = id; UiServices.PlaySound("ui.click"); Changed?.Invoke(id); };
            _buttons[id] = b;
            AddChild(b);
        }
    }

    public void Select(string id) { if (_buttons.TryGetValue(id, out var b)) { b.ButtonPressed = true; Selected = id; } }
    public Button? ButtonOf(string id) => _buttons.GetValueOrDefault(id);
}

/// <summary>Helpers shared by the shell screens: toggle chips, option cards, section captions, focus plumbing.</summary>
public static class Shell
{
    static StyleBoxFlat Pill(Color bg, Color border, int radius, int padH, int padV)
    {
        var s = UiTheme.Box(bg, border, 1, radius, padH, padV);
        return s;
    }

    /// <summary>Toggle pill (tone hints).</summary>
    public static Button ToggleChip(string text, bool on, string icon = "")
    {
        var b = new Button { Text = text.ToUpperInvariant(), ToggleMode = true, ButtonPressed = on, FocusMode = Control.FocusModeEnum.All, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        if (icon != "") { b.Icon = Icons.Get(icon); b.AddThemeConstantOverride("icon_max_width", 14); }
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeStyleboxOverride("normal", Pill(UiTheme.Night0.A(0.6f), UiTheme.BrassDim.A(0.6f), 14, 14, 6));
        b.AddThemeStyleboxOverride("hover", Pill(UiTheme.Night3, UiTheme.Brass.A(0.8f), 14, 14, 6));
        b.AddThemeStyleboxOverride("pressed", Pill(UiTheme.Brass.A(0.26f), UiTheme.BrassBright, 14, 14, 6));
        b.AddThemeStyleboxOverride("hover_pressed", Pill(UiTheme.Brass.A(0.34f), UiTheme.BrassBright, 14, 14, 6));
        b.AddThemeColorOverride("font_color", UiTheme.TextDim);
        b.AddThemeColorOverride("font_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("font_hover_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("icon_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("icon_hover_pressed_color", UiTheme.BrassBright);
        b.Toggled += _ => UiServices.PlaySound("ui.click");
        return b;
    }

    /// <summary>Toggle card with an icon above its name (species, class, background picks).</summary>
    public static Button OptionCard(string name, string icon, ButtonGroup group, bool on, float width = 104, float height = 78)
    {
        var b = new Button
        {
            Text = name.ToUpperInvariant(), ToggleMode = true, ButtonGroup = group, ButtonPressed = on, CustomMinimumSize = new Vector2(width, height),
            FocusMode = Control.FocusModeEnum.All, MouseDefaultCursorShape = Control.CursorShape.PointingHand,
            Icon = Icons.Get(icon), IconAlignment = HorizontalAlignment.Center, VerticalIconAlignment = VerticalAlignment.Top, ExpandIcon = false,
        };
        b.AddThemeConstantOverride("icon_max_width", 28);
        b.AddThemeConstantOverride("h_separation", 4);
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeStyleboxOverride("normal", Pill(UiTheme.Night0.A(0.55f), UiTheme.BrassDeep, 3, 8, 10));
        b.AddThemeStyleboxOverride("hover", Pill(UiTheme.Night3.A(0.9f), UiTheme.BrassDim, 3, 8, 10));
        var sel = Pill(new Color("#3a2e16").A(0.95f), UiTheme.BrassBright, 3, 8, 10);
        sel.ShadowColor = UiTheme.Brass.A(0.28f); sel.ShadowSize = 8;
        b.AddThemeStyleboxOverride("pressed", sel);
        b.AddThemeStyleboxOverride("hover_pressed", sel);
        b.AddThemeColorOverride("font_color", UiTheme.TextDim);
        b.AddThemeColorOverride("icon_normal_color", UiTheme.TextDim);
        b.AddThemeColorOverride("font_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("font_hover_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("icon_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("icon_hover_pressed_color", UiTheme.BrassBright);
        return b;
    }

    /// <summary>The same pick on one line, with a small icon beside the name or none: for long lists.</summary>
    public static Button OptionChip(string name, string icon, ButtonGroup group, bool on, float height = 38)
    {
        var b = OptionCard(name, icon, group, on, 0, height);
        b.IconAlignment = HorizontalAlignment.Left; b.VerticalIconAlignment = VerticalAlignment.Center;
        b.AddThemeConstantOverride("icon_max_width", 17);
        b.AddThemeFontSizeOverride("font_size", 11);
        foreach (string state in new[] { "normal", "hover", "pressed", "hover_pressed" })
            if (b.GetThemeStylebox(state) is StyleBoxFlat box) { box.ContentMarginTop = box.ContentMarginBottom = 3; box.ContentMarginLeft = box.ContentMarginRight = 8; }
        if (icon.Length == 0) b.Icon = null;
        return b;
    }

    /// <summary>Caps caption followed by a hairline that fills the row.</summary>
    public static HBoxContainer Section(string title, bool ink = false)
    {
        var l = UiKit.Label(title.ToUpperInvariant(), ink ? TextStyle.InkCaps : TextStyle.Caps);
        var line = new ColorRect { Color = (ink ? UiTheme.InkFaint : UiTheme.BrassDim).A(0.45f), CustomMinimumSize = new Vector2(0, 1), SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, MouseFilter = Control.MouseFilterEnum.Ignore };
        return UiKit.HBox(UiTheme.S3, l, line);
    }

    public static void FocusSoon(Control? c) { if (c != null) c.CallDeferred(Control.MethodName.GrabFocus); }

    /// <summary>True when the event is Esc pressed (not echo).</summary>
    public static bool IsBack(InputEvent e) => e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape };

    /// <summary>Model status → (dot colour, localised short label).</summary>
    public static (Color Color, string Label) ModelStatus(string state) => state switch
    {
        "available" => (UiTheme.Success, Loc.T("shell.model.available")),
        "resting" => (UiTheme.Ember, Loc.T("shell.model.resting")),
        _ => (UiTheme.Steel, Loc.T("shell.model.local")),
    };

    public static Color ThemeTint(string theme) => theme switch
    {
        "frost" => new Color("#5d8fb8"), "ember" => new Color("#c2683a"), "moss" => new Color("#5f9a6c"), "violet" => new Color("#8a6fc0"),
        "blood" => new Color("#a8433c"), "sand" => new Color("#c4a25e"), _ => UiTheme.Steel,
    };
}

/// <summary>Slow rising embers: the ambient "something is being forged" animation. Never a spinner.</summary>
public partial class EmberField : Control
{
    struct P { public Vector2 Pos; public float Speed, Phase, Size, Life; }
    readonly P[] _p;
    readonly RandomNumberGenerator _rng = new() { Seed = 77 };
    float _t;
    public Color Tint { get; set; } = new Color(1f, 0.62f, 0.25f);

    public EmberField(int count = 46)
    {
        _p = new P[count];
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Ready()
    {
        for (int i = 0; i < _p.Length; i++) _p[i] = Spawn(true);
        if (Motion.Reduced) SetProcess(false);
    }

    P Spawn(bool anywhere) => new()
    {
        Pos = new Vector2(_rng.Randf() * Mathf.Max(Size.X, 1600), anywhere ? _rng.Randf() * Mathf.Max(Size.Y, 900) : Mathf.Max(Size.Y, 900) + 10),
        Speed = 12 + _rng.Randf() * 26, Phase = _rng.Randf() * 6.28f, Size = 0.8f + _rng.Randf() * 1.8f, Life = _rng.Randf(),
    };

    public override void _Process(double delta)
    {
        float d = (float)delta; _t += d;
        for (int i = 0; i < _p.Length; i++)
        {
            ref var p = ref _p[i];
            p.Pos.Y -= p.Speed * d;
            p.Pos.X += Mathf.Sin(_t * 0.7f + p.Phase) * 9f * d;
            if (p.Pos.Y < -10) p = Spawn(false);
        }
        QueueRedraw();
    }

    public override void _Draw()
    {
        float h = Mathf.Max(Size.Y, 1);
        foreach (var p in _p)
        {
            float fade = Mathf.Clamp(p.Pos.Y / h, 0, 1);
            float tw = 0.55f + 0.45f * Mathf.Sin(_t * 2.2f + p.Phase * 3f);
            float a = fade * fade * tw * 0.7f;
            DrawCircle(p.Pos, p.Size * 3f, Tint.A(a * 0.12f));
            DrawCircle(p.Pos, p.Size, Tint.Lerp(Colors.White, 0.3f).A(a), true, -1, true);
        }
    }
}
