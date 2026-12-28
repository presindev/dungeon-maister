using System;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Scene caption: the brief title card when the party arrives somewhere or time jumps ("THE GREAT HOLD · Day 2,
/// dusk"). Upper third of the screen, draws a brass rule outward from the centre, lingers, fades. Never blocks input.
/// </summary>
public partial class SceneCaption : Control
{
    Label _title = null!, _sub = null!;
    Divider _rule = null!;
    VBoxContainer _box = null!;
    Tween? _tween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        AnchorLeft = 0; AnchorRight = 1; AnchorTop = 0; AnchorBottom = 0;
        OffsetTop = 118; OffsetBottom = 250;
        _box = UiKit.VBox(4);
        _box.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _box.Alignment = BoxContainer.AlignmentMode.Center;
        _title = UiKit.Label("", TextStyle.H1, UiTheme.Text);
        _title.AddThemeFontOverride("font", UiTheme.Display(500, 6));
        _title.AddThemeFontSizeOverride("font_size", 40);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        Shade(_title, 10);
        _rule = new Divider(UiTheme.Brass) { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(420, 11) };
        _sub = UiKit.Label("", TextStyle.Caps, UiTheme.BrassBright);
        _sub.AddThemeFontSizeOverride("font_size", 14);
        _sub.HorizontalAlignment = HorizontalAlignment.Center;
        Shade(_sub, 6);
        _box.AddChild(_title); _box.AddChild(_rule); _box.AddChild(_sub);
        AddChild(_box);
        Modulate = Modulate with { A = 0 };
    }

    static void Shade(Label l, int size)
    {
        l.AddThemeColorOverride("font_shadow_color", Colors.Black.A(0.7f));
        l.AddThemeConstantOverride("shadow_offset_x", 0);
        l.AddThemeConstantOverride("shadow_offset_y", 2);
        l.AddThemeConstantOverride("shadow_outline_size", size);
    }

    /// <summary>Show a caption for <paramref name="hold"/> seconds. A new caption replaces the current one.</summary>
    public void ShowCaption(string title, string subtitle = "", float hold = 3.5f)
    {
        _title.Text = title.ToUpperInvariant();
        _sub.Text = subtitle.ToUpperInvariant();
        _sub.Visible = subtitle != "";
        _tween?.Kill();
        UiServices.PlaySound("scene.caption");
        if (Motion.Reduced) { Modulate = Modulate with { A = 1 }; _rule.CustomMinimumSize = new Vector2(420, 11); }
        else
        {
            Modulate = Modulate with { A = 0 };
            _rule.CustomMinimumSize = new Vector2(40, 11);
        }
        _tween = CreateTween();
        if (!Motion.Reduced)
        {
            _tween.SetParallel();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.7f).SetEase(Tween.EaseType.Out);
            _tween.TweenProperty(_rule, "custom_minimum_size:x", 420f, 1.1f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
            _tween.SetParallel(false);
        }
        _tween.TweenInterval(hold);
        _tween.TweenProperty(this, "modulate:a", 0f, Motion.Reduced ? 0.01f : 1.2f);
    }
}

/// <summary>
/// The top-right dock: where and when the party is, and the doors to the on-demand panels (journal, character,
/// inventory, map, menu). Hotkeys J, C, I, M work only while no text field has focus.
/// </summary>
public partial class MenuDock : Control
{
    public event Action? JournalRequested, CharacterRequested, InventoryRequested, MapRequested, MenuRequested;
    Label _place = null!, _time = null!;
    TextureRect _timeIcon = null!;
    Button _journal = null!;
    Control? _badge;
    bool _showPlace;

    /// <summary>Show the location name above the dock. Off by default: the minimap already carries it.</summary>
    public bool ShowPlace { get => _showPlace; set { _showPlace = value; if (_place != null) _place.Visible = value; } }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        var col = UiKit.VBox(4);
        col.Alignment = BoxContainer.AlignmentMode.Begin;
        AddChild(col);
        var text = UiKit.VBox(0);
        _place = UiKit.Label("", TextStyle.H3, UiTheme.Text);
        _place.HorizontalAlignment = HorizontalAlignment.Right;
        Shade(_place);
        _place.Visible = _showPlace;
        var timeRow = UiKit.HBox(6);
        timeRow.Alignment = BoxContainer.AlignmentMode.End;
        _timeIcon = UiKit.Icon("sun", 13, UiTheme.Brass);
        _time = UiKit.Caps("", UiTheme.Brass);
        Shade(_time);
        timeRow.AddChild(_timeIcon); timeRow.AddChild(_time);
        text.AddChild(_place); text.AddChild(timeRow);
        col.AddChild(text);

        var frame = new Frame(FrameStyle.GlassPlain, 4, 3) { SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        var row = UiKit.HBox(2);
        _journal = Dock("journal", "hud.journal", "J", () => JournalRequested?.Invoke());
        row.AddChild(_journal);
        row.AddChild(Dock("sheet", "hud.character", "C", () => CharacterRequested?.Invoke()));
        row.AddChild(Dock("bag", "hud.inventory", "I", () => InventoryRequested?.Invoke()));
        row.AddChild(Dock("map", "hud.map", "M", () => MapRequested?.Invoke()));
        row.AddChild(Dock("settings", "hud.menu", "Esc", () => MenuRequested?.Invoke()));
        frame.AddChild(row);
        col.AddChild(frame);
        col.Resized += () => CustomMinimumSize = col.GetCombinedMinimumSize();
        CustomMinimumSize = col.GetCombinedMinimumSize();
    }

    static void Shade(Label l)
    {
        l.AddThemeColorOverride("font_shadow_color", Colors.Black.A(0.8f));
        l.AddThemeConstantOverride("shadow_offset_y", 1);
        l.AddThemeConstantOverride("shadow_outline_size", 5);
    }

    static Button Dock(string icon, string key, string hotkey, Action act)
    {
        var b = UiKit.IconButton(icon, 36, ButtonStyle.Ghost, act, new Tip(Loc.T(key), "", "", hotkey));
        b.FocusMode = FocusModeEnum.None;
        return b;
    }

    /// <summary>Location name and in-world time line ("Day 1 · dawn"); <paramref name="night"/> switches the glyph.</summary>
    public void SetWhereWhen(string place, string time, bool night = false)
    {
        _place.Text = place;
        _time.Text = time.ToUpperInvariant();
        _timeIcon.Texture = Icons.Get(night ? "rest" : "sun");
    }

    /// <summary>Mark the journal button (something new was recorded).</summary>
    public void SetJournalBadge(bool on)
    {
        if (on == (_badge != null)) return;
        if (!on) { _badge!.QueueFree(); _badge = null; return; }
        _badge = new Pips(1, 1, PipShape.Circle, UiTheme.Ember, 9) { Position = new Vector2(24, 4) };
        _journal.AddChild(_badge);
        Motion.Pop(_badge, 2f);
    }

    public override void _UnhandledKeyInput(InputEvent ev)
    {
        if (ev is not InputEventKey { Pressed: true, Echo: false } k || k.CtrlPressed || k.MetaPressed || k.AltPressed) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        Action? act = k.Keycode switch
        {
            Key.J => JournalRequested, Key.C => CharacterRequested, Key.I => InventoryRequested, Key.M => MapRequested, _ => null,
        };
        if (act == null) return;
        act.Invoke();
        GetViewport().SetInputAsHandled();
    }
}
