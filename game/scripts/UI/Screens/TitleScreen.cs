using System;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>The wordmark: "Dungeon" over "mAIster", the AI lit like an ember. Drawn, not laid out, so it scales cleanly.</summary>
public partial class LogoMark : Control
{
    public float Scale1 { get; }
    public LogoMark(float scale = 1f)
    {
        Scale1 = scale;
        CustomMinimumSize = new Vector2(520, 176) * scale;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var deco = UiTheme.Deco(2);
        int s1 = (int)(46 * Scale1), s2 = (int)(96 * Scale1);
        float y1 = deco.GetAscent(s1);
        DrawString(deco, new Vector2(4 * Scale1, y1 + 2), "Dungeon", HorizontalAlignment.Left, -1, s1, Colors.Black.A(0.5f));
        DrawString(deco, new Vector2(4 * Scale1, y1), "Dungeon", HorizontalAlignment.Left, -1, s1, UiTheme.Brass);
        float y2 = y1 + 14 * Scale1 + deco.GetAscent(s2) * 0.86f;
        float x = 0;
        void Part(string t, Color c, bool glow)
        {
            var pos = new Vector2(x, y2);
            if (glow)
            {
                DrawStringOutline(deco, pos, t, HorizontalAlignment.Left, -1, s2, (int)(26 * Scale1), UiTheme.Ember.A(0.07f));
                DrawStringOutline(deco, pos, t, HorizontalAlignment.Left, -1, s2, (int)(12 * Scale1), UiTheme.Ember.A(0.14f));
            }
            DrawString(deco, pos + new Vector2(0, 3), t, HorizontalAlignment.Left, -1, s2, Colors.Black.A(0.55f));
            DrawString(deco, pos, t, HorizontalAlignment.Left, -1, s2, c);
            x += deco.GetStringSize(t, HorizontalAlignment.Left, -1, s2).X;
        }
        Part("m", UiTheme.Text, false);
        Part("AI", new Color("#ffcf8a"), true);
        Part("ster", UiTheme.Text, false);
    }
}

/// <summary>
/// Title screen: wordmark and menu in a column on the left, the 3D backdrop free on the right.
/// </summary>
public partial class TitleScreen : Control
{
    public event Action? ContinueRequested, NewRequested, LoadRequested, SettingsRequested, QuitRequested;

    VBoxContainer _menu = null!;
    Label _version = null!;
    HBoxContainer _status = null!;
    TitleVm? _vm;

    public TitleScreen()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.LeftVeil));
        var col = UiKit.VBox(0);
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.LeftWide);
        col.OffsetLeft = 112; col.OffsetTop = 118; col.OffsetBottom = -70; col.OffsetRight = 112 + 560;
        AddChild(col);
        col.AddChild(new LogoMark());
        var rule = new Divider(UiTheme.BrassDim) { CustomMinimumSize = new Vector2(430, 11), SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        col.AddChild(UiKit.Spacer(6, false));
        col.AddChild(rule);
        col.AddChild(UiKit.Spacer(6, false));
        var tag = UiKit.Label(Loc.T("shell.title.tagline"), TextStyle.Narration, UiTheme.TextDim);
        tag.AddThemeFontOverride("font", UiTheme.NarrationItalic());
        col.AddChild(tag);
        col.AddChild(UiKit.Spacer(54, false));
        _menu = UiKit.VBox(4);
        _menu.CustomMinimumSize = new Vector2(430, 0);
        _menu.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        col.AddChild(_menu);

        _version = UiKit.Label("", TextStyle.Small, UiTheme.TextFaint);
        _version.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomLeft);
        _version.OffsetLeft = 116; _version.OffsetTop = -54; _version.OffsetBottom = -30; _version.OffsetRight = 700;
        _version.GrowVertical = GrowDirection.Begin;
        AddChild(_version);

        _status = UiKit.HBox(8);
        _status.SetAnchorsAndOffsetsPreset(LayoutPreset.BottomRight);
        _status.GrowHorizontal = GrowDirection.Begin; _status.GrowVertical = GrowDirection.Begin;
        _status.OffsetRight = -40; _status.OffsetBottom = -30;
        AddChild(_status);
        if (_vm != null) Fill();
        Motion.FadeIn(col, Motion.Slow);
    }

    public void SetModel(TitleVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    void Fill()
    {
        var vm = _vm!;
        foreach (var old in _menu.GetChildren()) { _menu.RemoveChild(old); old.QueueFree(); }
        ShellMenuButton? first = null;
        void Item(string key, Action? fire, string sub = "", bool enabled = true)
        {
            var b = new ShellMenuButton(Loc.T(key), sub) { Disabled = !enabled };
            b.Pressed += () => fire?.Invoke();
            _menu.AddChild(b);
            if (first == null && enabled) first = b;
        }
        if (vm.Continue is { } c) Item("shell.title.continue", () => ContinueRequested?.Invoke(), $"{c.Title}  ·  {c.Location}  ·  {c.When}");
        Item("shell.title.new", () => NewRequested?.Invoke());
        Item("shell.title.load", () => LoadRequested?.Invoke(), "", vm.HasSaves);
        Item("shell.title.settings", () => SettingsRequested?.Invoke());
        Item("shell.title.quit", () => QuitRequested?.Invoke());
        Shell.FocusSoon(first);

        _version.Text = Loc.T("shell.title.version", vm.Version);
        foreach (var ch in _status.GetChildren()) { _status.RemoveChild(ch); ch.QueueFree(); }
        var (col, label) = Shell.ModelStatus(vm.Model.State);
        var pill = new PanelContainer();
        pill.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night0.A(0.72f), col.A(0.55f), 1, 14, 14, 6));
        var row = UiKit.HBox(8, UiKit.Icon("dot", 12, col), UiKit.Caps(Loc.T("shell.model.title"), UiTheme.TextDim, true), UiKit.Label(label, TextStyle.Small, UiTheme.Text));
        pill.AddChild(row);
        UiKit.Tip(pill, new Tip(label, UiKit.Esc(vm.Model.Detail != "" ? vm.Model.Detail : Loc.T("shell.model.explain." + vm.Model.State)), Loc.T("shell.model.title")));
        _status.AddChild(pill);
    }
}

/// <summary>Pause menu: compact column over a dimmed world. Esc resumes.</summary>
public partial class PauseMenu : Control
{
    public event Action? ResumeRequested, SaveRequested, LoadRequested, JournalRequested, SettingsRequested, QuitToTitleRequested;
    PauseVm? _vm;
    VBoxContainer _box = null!;

    public PauseMenu()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Vignette, 0.9f));
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new Frame(FrameStyle.Glass, 30, 26) { CustomMinimumSize = new Vector2(400, 0) };
        center.AddChild(frame);
        _box = UiKit.VBox(4);
        frame.AddChild(_box);
        if (_vm != null) Fill();
        Motion.FadeIn(this, Motion.Fast);
    }

    public void SetModel(PauseVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    void Fill()
    {
        var vm = _vm!;
        foreach (var c in _box.GetChildren()) { _box.RemoveChild(c); c.QueueFree(); }
        var caps = UiKit.Caps(Loc.T("shell.pause.title"), UiTheme.Brass); caps.HorizontalAlignment = HorizontalAlignment.Center;
        var title = UiKit.Label(vm.Title, TextStyle.H2, UiTheme.BrassBright, true); title.HorizontalAlignment = HorizontalAlignment.Center;
        var where = UiKit.Label($"{vm.Location}  ·  {vm.When}", TextStyle.Small, UiTheme.TextDim, true); where.HorizontalAlignment = HorizontalAlignment.Center;
        _box.AddChild(caps); _box.AddChild(title); _box.AddChild(where);
        _box.AddChild(UiKit.Spacer(6, false));
        _box.AddChild(new Divider());
        _box.AddChild(UiKit.Spacer(6, false));
        ShellMenuButton? first = null;
        void Item(string key, Action? fire, string sub = "", bool enabled = true)
        {
            var b = new ShellMenuButton(Loc.T(key), sub, true, 18) { Disabled = !enabled };
            b.Pressed += () => fire?.Invoke();
            _box.AddChild(b);
            first ??= b;
        }
        Item("shell.pause.resume", () => ResumeRequested?.Invoke());
        Item("shell.pause.save", () => SaveRequested?.Invoke(), vm.CanSave ? "" : Loc.T("shell.pause.cannot_save"), vm.CanSave);
        Item("shell.pause.load", () => LoadRequested?.Invoke());
        Item("shell.pause.journal", () => JournalRequested?.Invoke());
        Item("shell.pause.settings", () => SettingsRequested?.Invoke());
        Item("shell.pause.quit", () => QuitToTitleRequested?.Invoke());
        _box.AddChild(UiKit.Spacer(6, false));
        _box.AddChild(new Divider(UiTheme.BrassDeep, false));
        var saved = UiKit.Label(Loc.T("shell.pause.last_saved", vm.LastSaved), TextStyle.Small, UiTheme.TextFaint); saved.HorizontalAlignment = HorizontalAlignment.Center;
        _box.AddChild(saved);
        Shell.FocusSoon(first);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Shell.IsBack(e)) { GetViewport().SetInputAsHandled(); ResumeRequested?.Invoke(); }
    }
}
