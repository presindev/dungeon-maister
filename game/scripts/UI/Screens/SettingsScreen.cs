using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Settings: sections on the left, rows on the right. Every control raises <see cref="Changed"/> with a stable
/// key (the SettingsVm property name in snake_case) and the new value (bool, int or string); the host applies and
/// persists. The Dungeon Master section only reports model status: it has no spending controls.
/// </summary>
public partial class SettingsScreen : Control
{
    public event Action<string, object>? Changed;
    public event Action? Closed;

    SettingsVm _vm = new();
    VBoxContainer _tabs = null!, _rows = null!;
    Label _sectionTitle = null!, _sectionHelp = null!;
    string _section = "gameplay";
    readonly Dictionary<string, Button> _tabButtons = new();
    static readonly (string Id, string Icon)[] Sections =
    {
        ("graphics", "eye"), ("audio", "sound"), ("language", "globe"), ("gameplay", "d20"), ("combat", "attack"), ("dm", "quill"),
    };

    public SettingsScreen()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public void SetModel(SettingsVm vm)
    {
        _vm = vm; _section = vm.Section;
        if (IsNodeReady()) { SelectTab(_section); Shell.FocusSoon(_tabButtons.GetValueOrDefault(_section)); }
    }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Vignette, 1.1f));
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new Frame(FrameStyle.Glass, 0, 0) { CustomMinimumSize = new Vector2(1100, 730) };
        center.AddChild(frame);
        var h = UiKit.HBox(0);
        frame.AddChild(h);

        var left = new PanelContainer { CustomMinimumSize = new Vector2(270, 0) };
        var lsb = UiTheme.Box(UiTheme.Night0.A(0.55f), UiTheme.BrassDeep, 0, 0, 22, 28);
        lsb.BorderWidthRight = 1;
        left.AddThemeStyleboxOverride("panel", lsb);
        var lv = UiKit.VBox(UiTheme.S3);
        left.AddChild(lv);
        lv.AddChild(UiKit.Margin(UiKit.Label(Loc.T("shell.settings.title"), TextStyle.H2, UiTheme.BrassBright), 8, 0, 0, 0));
        lv.AddChild(new Divider());
        _tabs = UiKit.VBox(2);
        var group = new ButtonGroup();
        foreach (var (id, icon) in Sections)
        {
            var b = UiKit.Button(Loc.T("shell.settings.section." + id), ButtonStyle.Tab, icon);
            b.ToggleMode = true; b.ButtonGroup = group; b.Alignment = HorizontalAlignment.Left;
            b.AddThemeFontSizeOverride("font_size", 14);
            b.AddThemeConstantOverride("h_separation", 12);
            var sel = new StyleBoxFlat { BgColor = UiTheme.Brass.A(0.14f), BorderColor = UiTheme.BrassBright, BorderWidthLeft = 2, ContentMarginLeft = 14, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10 };
            var norm = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = Colors.Transparent, BorderWidthLeft = 2, ContentMarginLeft = 14, ContentMarginRight = 12, ContentMarginTop = 10, ContentMarginBottom = 10 };
            var hov = (StyleBoxFlat)norm.Duplicate(); hov.BgColor = UiTheme.Night4.A(0.45f);
            b.AddThemeStyleboxOverride("pressed", sel); b.AddThemeStyleboxOverride("hover_pressed", sel);
            b.AddThemeStyleboxOverride("normal", norm); b.AddThemeStyleboxOverride("hover", hov);
            b.Pressed += () => SelectTab(id);
            b.FocusEntered += () => { if (!b.ButtonPressed) { b.ButtonPressed = true; SelectTab(id); } };
            _tabButtons[id] = b;
            _tabs.AddChild(b);
        }
        lv.AddChild(_tabs);
        lv.AddChild(UiKit.Spacer());
        var done = UiKit.Button(Loc.T("shell.common.done"), ButtonStyle.Primary, "check", () => Closed?.Invoke());
        lv.AddChild(done);
        lv.AddChild(UiKit.HBox(6, UiKit.Key("Esc"), UiKit.Label(Loc.T("shell.hint.close"), TextStyle.Small, UiTheme.TextFaint)));
        h.AddChild(left);

        var right = UiKit.VBox(UiTheme.S2);
        _sectionTitle = UiKit.Label("", TextStyle.H1);
        _sectionHelp = UiKit.Label("", TextStyle.Dim, null, true);
        right.AddChild(_sectionTitle); right.AddChild(_sectionHelp);
        right.AddChild(UiKit.Spacer(6, false));
        _rows = UiKit.VBox(0);
        right.AddChild(UiKit.Scroll(_rows));
        h.AddChild(UiKit.Margin(right, 44, 34, 44, 30).Expand(true, true));

        SelectTab(_section);
        Shell.FocusSoon(_tabButtons.GetValueOrDefault(_section));
    }

    void SelectTab(string id)
    {
        if (!_tabButtons.ContainsKey(id)) id = "gameplay";
        _section = id;
        _tabButtons[id].SetPressedNoSignal(true);
        _sectionTitle.Text = Loc.T("shell.settings.section." + id);
        _sectionHelp.Text = Loc.T("shell.settings.help." + id);
        foreach (var c in _rows.GetChildren()) { _rows.RemoveChild(c); c.QueueFree(); }
        var vm = _vm;
        switch (id)
        {
            case "graphics":
                Seg("quality", vm.Quality, "low", "medium", "high", "ultra");
                Slider("resolution_scale", vm.ResolutionScale, 50, 100, "%", 5);
                Toggle("vsync", vm.VSync);
                Toggle("fullscreen", vm.Fullscreen);
                break;
            case "audio":
                Slider("volume_master", vm.VolumeMaster, 0, 100, "", 1);
                Slider("volume_music", vm.VolumeMusic, 0, 100, "", 1);
                Slider("volume_effects", vm.VolumeEffects, 0, 100, "", 1);
                Slider("volume_ambience", vm.VolumeAmbience, 0, 100, "", 1);
                break;
            case "language":
                SegRaw("language", vm.Language, ("en", "English"), ("es", "Español"));
                Note("globe", Loc.T("shell.settings.language_note"));
                break;
            case "gameplay":
                Toggle("auto_roll_low_risk", vm.AutoRollLowRisk);
                Toggle("show_dcs", vm.ShowDcs);
                Seg("dice_skin", vm.DiceSkin, "bone", "brass", "gem");
                Seg("narration_speed", vm.NarrationSpeed, "slow", "normal", "fast", "instant");
                Seg("text_size", vm.TextSize, "small", "normal", "large");
                Toggle("reduced_motion", vm.ReducedMotion);
                break;
            case "combat":
                Toggle("auto_reactions", vm.AutoReactions);
                Toggle("auto_end_turn", vm.AutoEndTurn);
                Toggle("confirm_risky_moves", vm.ConfirmRiskyMoves);
                Seg("enemy_turn_speed", vm.EnemyTurnSpeed, "slow", "normal", "fast");
                break;
            case "dm":
                BuildDm(vm);
                break;
        }
        Motion.FadeIn(_rows, Motion.Fast);
    }

    void Row(string key, Control control)
    {
        var title = UiKit.Label(Loc.T("shell.settings." + key), TextStyle.Body);
        title.AddThemeFontOverride("font", UiTheme.Body(600)); title.AddThemeFontSizeOverride("font_size", 18);
        var text = UiKit.VBox(1, title);
        text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        string dk = "shell.settings." + key + ".desc";
        if (Loc.Has(dk)) text.AddChild(UiKit.Label(Loc.T(dk), TextStyle.Small, UiTheme.TextDim, true));
        control.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var row = UiKit.HBox(UiTheme.S5, text, control);
        _rows.AddChild(UiKit.Margin(row, 0, 13, 6, 13));
        _rows.AddChild(new ColorRect { Color = UiTheme.BrassDeep.A(0.6f), CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore });
    }

    void Seg(string key, string current, params string[] ids)
    {
        var opts = new List<(string, string)>();
        foreach (var o in ids) opts.Add((o, Loc.T($"shell.settings.{key}.{o}")));
        SegRaw(key, current, opts.ToArray());
    }

    void SegRaw(string key, string current, params (string Id, string Label)[] options)
    {
        var seg = new SegmentedChoice(options, current, false, 92);
        seg.Changed += id => Changed?.Invoke(key, id);
        Row(key, seg);
    }

    void Toggle(string key, bool value)
    {
        var t = new CheckButton { ButtonPressed = value, FocusMode = FocusModeEnum.All };
        t.Toggled += on => { UiServices.PlaySound("ui.click"); Changed?.Invoke(key, on); };
        Row(key, t);
    }

    void Slider(string key, int value, int min, int max, string suffix, int step)
    {
        var val = UiKit.Label(value + suffix, TextStyle.Number, UiTheme.BrassBright);
        val.AddThemeFontSizeOverride("font_size", 17);
        val.CustomMinimumSize = new Vector2(58, 0); val.HorizontalAlignment = HorizontalAlignment.Right;
        var s = new HSlider { MinValue = min, MaxValue = max, Step = step, Value = value, CustomMinimumSize = new Vector2(300, 20), SizeFlagsVertical = SizeFlags.ShrinkCenter, FocusMode = FocusModeEnum.All };
        s.ValueChanged += v => { val.Text = (int)v + suffix; Changed?.Invoke(key, (int)v); };
        Row(key, UiKit.HBox(UiTheme.S3, s, val));
    }

    void Note(string icon, string text)
    {
        _rows.AddChild(UiKit.Margin(UiKit.HBox(UiTheme.S3, UiKit.Icon(icon, 18, UiTheme.TextFaint), UiKit.Label(text, TextStyle.Small, UiTheme.TextDim, true)), 0, 16, 0, 0));
    }

    void BuildDm(SettingsVm vm)
    {
        var (col, label) = Shell.ModelStatus(vm.Model.State);
        var card = new Frame(FrameStyle.Inset, 24, 20) { Accent = col };
        var cv = UiKit.VBox(UiTheme.S2);
        card.AddChild(cv);
        var big = UiKit.Label(label, TextStyle.H2, col.Lerp(UiTheme.Text, 0.35f));
        cv.AddChild(UiKit.HBox(UiTheme.S3, new StatusLamp(col), UiKit.VBox(0, UiKit.Caps(Loc.T("shell.settings.dm.now"), null, true), big)));
        var explain = UiKit.Label(vm.Model.Detail != "" ? vm.Model.Detail : Loc.T("shell.model.explain." + vm.Model.State), TextStyle.Narration, UiTheme.Text, true);
        explain.AddThemeFontSizeOverride("font_size", 19);
        cv.AddChild(explain);
        _rows.AddChild(card);
        _rows.AddChild(UiKit.Spacer(18, false));
        _rows.AddChild(Shell.Section(Loc.T("shell.settings.dm.states")));
        _rows.AddChild(UiKit.Spacer(6, false));
        foreach (var state in new[] { "available", "resting", "local" })
        {
            var (c, l) = Shell.ModelStatus(state);
            bool cur = state == vm.Model.State;
            var name = UiKit.Label(l, TextStyle.Body, cur ? UiTheme.Text : UiTheme.TextDim);
            name.AddThemeFontOverride("font", UiTheme.Body(700)); name.CustomMinimumSize = new Vector2(190, 0);
            string model = state == "local" ? vm.LocalModelName : state == "available" ? vm.ModelName : "";
            var desc = UiKit.Label(Loc.T("shell.model.explain." + state) + (model != "" ? "  (" + model + ")" : ""), TextStyle.Small, cur ? UiTheme.TextDim : UiTheme.TextFaint, true);
            var dot = UiKit.Icon(cur ? "dot" : "ring", 20, c.A(cur ? 1f : 0.6f));
            dot.SizeFlagsVertical = SizeFlags.ShrinkBegin; name.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            _rows.AddChild(UiKit.Margin(UiKit.HBox(UiTheme.S3, dot, name, desc), 4, 7, 0, 7));
        }
        _rows.AddChild(UiKit.Spacer(10, false));
        Note("info", Loc.T("shell.settings.dm.no_spend"));
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Shell.IsBack(e)) { GetViewport().SetInputAsHandled(); Closed?.Invoke(); }
    }
}

/// <summary>A softly breathing status lamp (model status). Calm, not a spinner.</summary>
public partial class StatusLamp : Control
{
    readonly Color _c; float _t;
    public StatusLamp(Color c) { _c = c; CustomMinimumSize = new Vector2(44, 44); MouseFilter = MouseFilterEnum.Ignore; SizeFlagsVertical = SizeFlags.ShrinkCenter; }
    public override void _Process(double delta) { if (Motion.Reduced) return; _t += (float)delta; QueueRedraw(); }
    public override void _Draw()
    {
        var c = Size / 2f;
        float p = Motion.Reduced ? 0.6f : 0.5f + 0.5f * Mathf.Sin(_t * 1.6f);
        for (int i = 4; i >= 1; i--) DrawCircle(c, 9 + i * 3.2f, _c.A(0.05f + 0.05f * p), true, -1, true);
        DrawCircle(c, 9, _c, true, -1, true);
        DrawCircle(c + new Vector2(-2.5f, -2.5f), 3, Colors.White.A(0.45f), true, -1, true);
        DrawArc(c, 13, 0, Mathf.Tau, 40, UiTheme.BrassDim, 1.2f, true);
    }
}
