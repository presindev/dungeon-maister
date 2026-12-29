using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The hint under a hovered object: default verb with its key, the object's name, and a reminder that there is
/// more (the radial, or simply typing).
/// </summary>
public partial class InteractPrompt : PanelContainer, IWorldAnchored
{
    public string TargetId { get; private set; } = "";
    readonly HBoxContainer _row;

    public InteractPrompt()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Theme;
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night0.A(0.9f), UiTheme.BrassDim.A(0.8f), 1, 14, 12, 5).WithShadow(8, 0.4f, 2));
        _row = UiKit.HBox(8);
        AddChild(_row);
    }

    public void SetModel(InteractableVm vm)
    {
        TargetId = vm.Id;
        foreach (var c in _row.GetChildren()) { _row.RemoveChild(c); c.QueueFree(); }
        VerbVm? def = null;
        foreach (var v in vm.Verbs) if (v.Id == vm.DefaultVerbId) def = v;
        def ??= vm.Verbs.Count > 0 ? vm.Verbs[0] : null;
        if (def != null)
        {
            _row.AddChild(UiKit.Icon(def.Icon, 16, UiTheme.BrassBright));
            var verb = UiKit.Label(def.Label.ToUpperInvariant(), TextStyle.Caps, UiTheme.BrassBright);
            _row.AddChild(verb);
        }
        var name = UiKit.Label(vm.Name, TextStyle.Small, UiTheme.Text);
        name.AddThemeFontSizeOverride("font_size", 15);
        _row.AddChild(name);
        if (vm.Verbs.Count > 1)
        {
            _row.AddChild(UiKit.Label("·", TextStyle.Small, UiTheme.BrassDim));
            _row.AddChild(MouseGlyph());
            var more = UiKit.Label(Loc.T("world.prompt.more"), TextStyle.Tiny, UiTheme.TextFaint);
            _row.AddChild(more);
        }
        ResetSize();
    }

    static Control MouseGlyph() => new RightClickGlyph();

    public void PlaceAt(Vector2 point, Vector2 screen)
    {
        var size = GetCombinedMinimumSize();
        Size = size;
        var p = new Vector2(point.X - size.X / 2f, point.Y + 14);
        p.X = Mathf.Clamp(p.X, 6, Mathf.Max(6, screen.X - size.X - 6));
        p.Y = Mathf.Clamp(p.Y, 6, Mathf.Max(6, screen.Y - size.Y - 6));
        Position = p.Round();
    }

    partial class RightClickGlyph : Control
    {
        public RightClickGlyph() { CustomMinimumSize = new Vector2(11, 16); MouseFilter = MouseFilterEnum.Ignore; SizeFlagsVertical = SizeFlags.ShrinkCenter; }
        public override void _Draw()
        {
            var sb = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = UiTheme.TextFaint, AntiAliasing = true };
            sb.SetBorderWidthAll(1); sb.SetCornerRadiusAll(5);
            DrawStyleBox(sb, new Rect2(0.5f, 1, 10, 14));
            DrawRect(new Rect2(5.5f, 2, 4, 5), UiTheme.BrassBright);
        }
    }
}

/// <summary>
/// Context radial for a clicked object or creature: the object's own verbs on an arc (icons, labels, number keys)
/// and, always, a last entry "…or describe what you do" that hands the target to the composer. Keys: 1–9 choose,
/// Enter describes, Esc or a click elsewhere dismisses.
/// </summary>
public partial class ContextRadial : Control, IWorldAnchored
{
    /// <summary>(targetId, verbId)</summary>
    public event Action<string, string>? VerbChosen;
    public event Action<string>? DescribeRequested;
    public event Action? Dismissed;

    public InteractableVm Model { get; }
    readonly Control _hub;
    readonly List<RadialVerb> _verbs = new();
    readonly Button _describe;
    readonly Control _title;
    readonly float Radius;

    public ContextRadial(InteractableVm vm)
    {
        Model = vm;
        Theme = UiTheme.Theme;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop; // a click anywhere else dismisses
        _hub = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_hub);
        Radius = vm.Verbs.Count >= 6 ? 116 : 102;
        _hub.AddChild(new RadialBackdrop(Radius));

        var name = UiKit.Label(vm.Name, TextStyle.H3, UiTheme.BrassBright);
        name.AddThemeFontSizeOverride("font_size", 15);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var kind = UiKit.Caps(vm.Kind.Replace('_', ' '), null, true);
        kind.HorizontalAlignment = HorizontalAlignment.Center;
        kind.AddThemeFontSizeOverride("font_size", 10);
        var tv = UiKit.VBox(0, name, kind);
        var tp = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        tp.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night0.A(0.92f), UiTheme.BrassDim.A(0.7f), 1, 4, 14, 6));
        tp.AddChild(tv);
        _title = tp;
        _hub.AddChild(tp);

        _describe = UiKit.Button(Loc.T("world.describe"), ButtonStyle.Normal, "quill", () => DescribeRequested?.Invoke(vm.Id));
        _describe.AddThemeFontOverride("font", UiTheme.BodyItalic(600));
        _describe.AddThemeFontSizeOverride("font_size", 16);
        var sb = UiTheme.Box(UiTheme.Night0.A(0.94f), UiTheme.Brass.A(0.9f), 1, 18, 16, 7).WithShadow(10, 0.45f, 3);
        _describe.AddThemeStyleboxOverride("normal", sb);
        var sbh = (StyleBoxFlat)sb.Duplicate(); sbh.BgColor = UiTheme.Night3; sbh.BorderColor = UiTheme.BrassBright;
        _describe.AddThemeStyleboxOverride("hover", sbh);
        _describe.AddThemeStyleboxOverride("pressed", sbh);
        _describe.AddThemeColorOverride("font_color", UiTheme.BrassBright);
        _describe.AddThemeColorOverride("icon_normal_color", UiTheme.BrassBright);
        UiKit.Tip(_describe, new Tip(Loc.T("world.describe"), "", "Enter"));
        _hub.AddChild(_describe);
        int n = vm.Verbs.Count;
        float span = n <= 1 ? 0 : Mathf.Min(Mathf.DegToRad(164), Mathf.DegToRad(41) * (n - 1));
        float step = n <= 1 ? 0 : span / (n - 1);
        float start = -Mathf.Pi / 2 - span / 2f;
        for (int i = 0; i < n; i++)
        {
            var v = vm.Verbs[i];
            float a = start + step * i;
            var rv = new RadialVerb(v, i + 1);
            rv.Target = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Radius;
            var verb = v;
            rv.Chosen += () => { UiServices.PlaySound("ui.click"); VerbChosen?.Invoke(vm.Id, verb.Id); };
            _verbs.Add(rv);
        }

        foreach (var rv in _verbs) _hub.AddChild(rv);
        var enter = UiKit.Key("Enter");
        _describe.AddChild(enter);
        enter.SetAnchorsAndOffsetsPreset(LayoutPreset.CenterRight, LayoutPresetMode.Minsize);
        enter.Position += new Vector2(54, 0);
    }

    public override void _Ready()
    {
        UiServices.PlaySound("radial.open");
        var ts = _title.GetCombinedMinimumSize();
        _title.Size = ts;
        _title.Position = new Vector2(-ts.X / 2f, 30);
        var ds = _describe.GetCombinedMinimumSize();
        _describe.Size = ds;
        _describe.Position = new Vector2(-ds.X / 2f, 30 + ts.Y + 10);
        for (int i = 0; i < _verbs.Count; i++)
        {
            var v = _verbs[i];
            v.Position = v.Target - v.Size / 2f;
            if (Motion.Reduced) continue;
            v.Position = -v.Size / 2f;
            v.Modulate = v.Modulate with { A = 0 };
            var tw = v.CreateTween().SetParallel();
            float delay = 0.025f * i;
            tw.TweenProperty(v, "position", v.Target - v.Size / 2f, 0.26f).SetDelay(delay).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            tw.TweenProperty(v, "modulate:a", 1f, 0.16f).SetDelay(delay);
        }
        Motion.FadeIn(_title, Motion.Fast);
        Motion.FadeIn(_describe, Motion.Normal, 0.08f);
    }

    public void PlaceAt(Vector2 point, Vector2 screen)
    {
        point.X = Mathf.Clamp(point.X, Radius + 60, Mathf.Max(Radius + 60, screen.X - Radius - 60));
        float top = Radius + 44 + SpeechBubble.Insets.Y;   // clear of the dock and the clock
        point.Y = Mathf.Clamp(point.Y, top, Mathf.Max(top, screen.Y - 150 - SpeechBubble.Insets.W * 0.4f));
        _hub.Position = point.Round();
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true }) { AcceptEvent(); Dismissed?.Invoke(); }
    }

    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree() || e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        if (k.Keycode == Key.Escape) { GetViewport().SetInputAsHandled(); Dismissed?.Invoke(); }
        else if (k.Keycode is Key.Enter or Key.KpEnter) { GetViewport().SetInputAsHandled(); DescribeRequested?.Invoke(Model.Id); }
        else if (k.Keycode >= Key.Key1 && k.Keycode <= Key.Key9)
        {
            int i = (int)(k.Keycode - Key.Key1);
            if (i < Model.Verbs.Count && Model.Verbs[i].DisabledReason == "")
            {
                GetViewport().SetInputAsHandled();
                VerbChosen?.Invoke(Model.Id, Model.Verbs[i].Id);
            }
        }
    }

    partial class RadialBackdrop : Control
    {
        readonly float _r;
        public RadialBackdrop(float r) { _r = r; MouseFilter = MouseFilterEnum.Ignore; }
        public override void _Draw()
        {
            var c = new Vector2(0, 14);
            for (int i = 6; i >= 1; i--) DrawCircle(c, _r + 40 + i * 6, UiTheme.Night0.A(0.06f), true, -1, true);
            DrawCircle(c, _r + 40, UiTheme.Night0.A(0.4f), true, -1, true);
            DrawArc(Vector2.Zero, _r, Mathf.Pi * 1.03f, Mathf.Pi * 1.97f, 48, UiTheme.BrassDim.A(0.5f), 1f, true);
            DrawArc(Vector2.Zero, 13, 0, Mathf.Tau, 28, UiTheme.BrassBright.A(0.9f), 1.5f, true);
            DrawArc(Vector2.Zero, 17, 0, Mathf.Tau, 28, UiTheme.Brass.A(0.3f), 1f, true);
            DrawLine(new Vector2(0, 17), new Vector2(0, 30), UiTheme.BrassDim.A(0.7f), 1f);
        }
    }
}

/// <summary>One verb of the radial: a round icon button with its label and number key.</summary>
public partial class RadialVerb : Control
{
    public event Action? Chosen;
    public Vector2 Target { get; set; }
    readonly VerbVm _vm;
    readonly int _number;
    public string VerbId => _vm.Id;
    public string VerbLabel => _vm.Label;
    bool _hover;
    const float D = 50;

    public RadialVerb(VerbVm vm, int number)
    {
        _vm = vm; _number = number;
        Size = new Vector2(D, D);
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = vm.DisabledReason == "" ? CursorShape.PointingHand : CursorShape.Arrow;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        MouseEntered += () => { _hover = true; QueueRedraw(); if (_vm.DisabledReason == "") UiServices.PlaySound("ui.hover"); };
        MouseExited += () => { _hover = false; QueueRedraw(); };
        if (vm.DisabledReason != "") UiKit.Tip(this, new Tip(vm.Label, "", "", vm.DisabledReason, vm.Icon, true));
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            if (_vm.DisabledReason == "") Chosen?.Invoke();
        }
    }

    public override void _Draw()
    {
        bool off = _vm.DisabledReason != "";
        var c = Size / 2f;
        float r = D / 2f - 1;
        bool hot = _hover && !off;
        DrawCircle(c + new Vector2(0, 3), r + 2, Colors.Black.A(0.35f), true, -1, true);
        DrawCircle(c, r, hot ? UiTheme.Night3 : UiTheme.Night1.A(0.97f), true, -1, true);
        DrawArc(c, r, 0, Mathf.Tau, 48, off ? UiTheme.BrassDeep : hot ? UiTheme.BrassBright : UiTheme.Brass, hot ? 2f : 1.3f, true);
        DrawArc(c, r - 3.5f, 0, Mathf.Tau, 48, UiTheme.Brass.A(off ? 0.08f : 0.22f), 1f, true);
        var ic = off ? UiTheme.TextFaint.A(0.6f) : hot ? UiTheme.BrassBright : UiTheme.Text;
        DrawTextureRect(Icons.Get(_vm.Icon), new Rect2(c - new Vector2(12, 12), new Vector2(24, 24)), false, ic);
        // label under the button
        var f = UiTheme.Display(700, 1);
        string label = _vm.Label.ToUpperInvariant();
        var ts = f.GetStringSize(label, HorizontalAlignment.Left, -1, 10);
        var lp = new Vector2(c.X - ts.X / 2f, D + 3 + f.GetAscent(10));
        DrawStringOutline(f, lp, label, HorizontalAlignment.Left, -1, 10, 5, Colors.Black.A(0.85f));
        DrawString(f, lp, label, HorizontalAlignment.Left, -1, 10, off ? UiTheme.TextFaint : hot ? UiTheme.BrassBright : UiTheme.Text);
        // number key
        string key = _vm.Hotkey != "" ? _vm.Hotkey : _number.ToString();
        var kc = new Vector2(D - 6, 7);
        DrawCircle(kc, 8, UiTheme.Night0, true, -1, true);
        DrawArc(kc, 8, 0, Mathf.Tau, 20, UiTheme.BrassDim, 1f, true);
        var ks = f.GetStringSize(key, HorizontalAlignment.Left, -1, 10);
        DrawString(f, new Vector2(kc.X - ks.X / 2f, kc.Y - f.GetHeight(10) / 2f + f.GetAscent(10)), key, HorizontalAlignment.Left, -1, 10, UiTheme.TextDim);
    }
}

/// <summary>
/// Hover card for a creature: name, kind, attitude word, a health band word (never hit points), condition icons
/// and what the party has actually learned about it.
/// </summary>
public partial class CreatureHoverTip : PanelContainer, IWorldAnchored
{
    public string CreatureId { get; private set; } = "";
    readonly VBoxContainer _box;
    static readonly Color[] BandColors = { new("#8a8a8a"), new("#d0584c"), new("#e58a45"), new("#d9b54a"), new("#7cc29a") };

    public CreatureHoverTip()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Theme;
        AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night0.A(0.95f), UiTheme.BrassDim.A(0.8f), 1, UiTheme.Radius, 14, 10).WithShadow(14, 0.5f, 4));
        _box = UiKit.VBox(6);
        AddChild(_box);
    }

    public void SetModel(CreatureTipVm vm)
    {
        CreatureId = vm.Id;
        foreach (var c in _box.GetChildren()) { _box.RemoveChild(c); c.QueueFree(); }
        var att = UiTheme.AttitudeColor(vm.Attitude);
        var name = UiKit.Label(vm.Name, TextStyle.H3, UiTheme.BrassBright);
        name.AddThemeFontSizeOverride("font_size", 16);
        _box.AddChild(UiKit.HBox(10, name, UiKit.Spacer(8), UiKit.Chip(vm.AttitudeWord, "", att, true)));
        _box.AddChild(UiKit.Caps(vm.Kind.Replace('_', ' '), null, true));
        if (vm.HpBand >= 0)
        {
            var col = BandColors[Mathf.Clamp(vm.HpBand, 0, 4)];
            var pips = new Pips(4, vm.HpBand, PipShape.Bar, col, 9) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            var word = UiKit.Label(vm.HpWord, TextStyle.Small, col);
            word.AddThemeFontOverride("font", UiTheme.BodyItalic(600));
            word.AddThemeFontSizeOverride("font_size", 15);
            _box.AddChild(UiKit.HBox(10, UiKit.Icon("heart", 15, col), pips, word));
        }
        if (vm.Conditions.Count > 0)
        {
            var flow = new HFlowContainer { CustomMinimumSize = new Vector2(230, 0), MouseFilter = MouseFilterEnum.Ignore };
            flow.AddThemeConstantOverride("h_separation", 6); flow.AddThemeConstantOverride("v_separation", 5);
            foreach (var c in vm.Conditions) flow.AddChild(UiKit.Chip(c.Name, c.Id, UiTheme.Ember));
            _box.AddChild(flow);
        }
        if (vm.Known.Count > 0)
        {
            _box.AddChild(new Divider(UiTheme.BrassDeep, false));
            var k = UiKit.Caps(Loc.T("world.tip.knows"), UiTheme.TextFaint, true);
            k.AddThemeFontSizeOverride("font_size", 10);
            _box.AddChild(k);
            foreach (var fact in vm.Known)
            {
                var l = UiKit.Label("·  " + fact, TextStyle.Small, UiTheme.TextDim, true);
                l.CustomMinimumSize = new Vector2(230, 0);
                _box.AddChild(l);
            }
        }
        ResetSize();
    }

    public void PlaceAt(Vector2 point, Vector2 screen)
    {
        var size = GetCombinedMinimumSize();
        Size = size;
        var p = new Vector2(point.X + 46, point.Y - size.Y * 0.35f);
        if (p.X + size.X > screen.X - 8) p.X = point.X - 46 - size.X;
        p.X = Mathf.Clamp(p.X, 8, Mathf.Max(8, screen.X - size.X - 8));
        p.Y = Mathf.Clamp(p.Y, 8, Mathf.Max(8, screen.Y - size.Y - 8));
        Position = p.Round();
    }
}
