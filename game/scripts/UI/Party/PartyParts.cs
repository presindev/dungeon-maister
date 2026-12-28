using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>Small shared pieces of the party widgets: colours, names, tooltips, tiles.</summary>
public static class PartyUi
{
    public static Color RarityColor(string rarity) => rarity switch
    {
        "uncommon" => UiTheme.Verdigris, "rare" => UiTheme.Azure, "very_rare" => UiTheme.Violet,
        "legendary" => UiTheme.Ember, "quest" => UiTheme.BrassBright, _ => UiTheme.TextDim,
    };

    /// <summary>"STR" style abbreviation of an ability id.</summary>
    public static string Abbr(string ability) => Loc.T("party.ability." + ability + ".abbr");
    public static string AbilityName(string ability) => Loc.T("party.ability." + ability);

    public static Tip ConditionTip(SheetConditionVm c) => new(c.Name, c.Description, c.Duration, c.Citation, Icons.Has(c.Id) ? c.Id : "info");

    public static Color ConditionColor(string id) => id switch
    {
        "poisoned" => UiTheme.DamageColor("poison"), "burning" => UiTheme.DamageColor("fire"), "blessed" => UiTheme.DamageColor("radiant"),
        "concentration" or "hasted" or "invisible" => UiTheme.Azure, "charmed" => UiTheme.DamageColor("psychic"),
        "frightened" or "cursed" => UiTheme.Violet, _ => UiTheme.Ember,
    };

    /// <summary>A recessed tile with a big value and a small-caps caption (AC, speed, initiative…).</summary>
    public static Frame StatTile(string caption, string value, string icon = "", Tip? tip = null, Color? valueColor = null, float minWidth = 78)
    {
        var f = new Frame(FrameStyle.Inset, 6, 6) { CustomMinimumSize = new Vector2(minWidth, 0) };
        var v = UiKit.VBox(0);
        v.Alignment = BoxContainer.AlignmentMode.Center;
        var top = UiKit.HBox(5);
        top.Alignment = BoxContainer.AlignmentMode.Center;
        if (icon != "") top.AddChild(UiKit.Icon(icon, 15, UiTheme.BrassDim));
        var val = UiKit.Label(value, TextStyle.Number, valueColor);
        val.AddThemeFontSizeOverride("font_size", 21);
        top.AddChild(val);
        v.AddChild(top);
        var cap = UiKit.Caps(caption, null, true);
        cap.HorizontalAlignment = HorizontalAlignment.Center;
        cap.AddThemeFontSizeOverride("font_size", 10);
        v.AddChild(cap);
        f.AddChild(v);
        if (tip != null) UiKit.Tip(f, tip);
        return f;
    }

    /// <summary>Section caption with a hairline running to the right edge.</summary>
    public static HBoxContainer Section(string title, Control? trailing = null, bool ink = false)
    {
        var h = UiKit.HBox(UiTheme.S2);
        h.AddChild(UiKit.Caps(title));
        var line = new Divider(UiTheme.BrassDeep, false) { SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        h.AddChild(line);
        if (trailing != null) h.AddChild(trailing);
        return h;
    }

    /// <summary>Remove and free every child.</summary>
    public static void Clear(Node n)
    {
        foreach (var c in n.GetChildren()) { n.RemoveChild(c); c.QueueFree(); }
    }
}

/// <summary>A small round badge with an icon (inspiration, level up, concentration). Optionally clickable.</summary>
public partial class Badge : Control
{
    public event Action? Pressed;
    public string Icon { get; set; } = "star";
    public Color Fill { get; set; } = UiTheme.Night1;
    public Color Rim { get; set; } = UiTheme.Brass;
    public Color Tint { get; set; } = UiTheme.BrassBright;
    public bool Clickable { get; set; }
    bool _hover;

    public Badge(string icon, float size, Color tint, Color? fill = null, bool clickable = false)
    {
        Icon = icon; Tint = tint; Rim = tint; Clickable = clickable;
        if (fill is { } f) Fill = f;
        CustomMinimumSize = Size = new Vector2(size, size);
        MouseFilter = clickable ? MouseFilterEnum.Stop : MouseFilterEnum.Pass;
        if (clickable) MouseDefaultCursorShape = CursorShape.PointingHand;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        MouseEntered += () => { _hover = true; QueueRedraw(); };
        MouseExited += () => { _hover = false; QueueRedraw(); };
    }

    public override void _GuiInput(InputEvent e)
    {
        if (Clickable && e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
        {
            AcceptEvent();
            UiServices.PlaySound("ui.click");
            Pressed?.Invoke();
        }
    }

    public override void _Draw()
    {
        var c = Size / 2f;
        float r = Mathf.Min(Size.X, Size.Y) / 2f - 1f;
        DrawCircle(c + new Vector2(0, 1.5f), r, Colors.Black.A(0.45f), true, -1, true);
        DrawCircle(c, r, _hover && Clickable ? Fill.Lightened(0.15f) : Fill, true, -1, true);
        DrawArc(c, r, 0, Mathf.Tau, 32, Rim, 1.4f, true);
        float s = r * 1.3f;
        DrawTextureRect(Icons.Get(Icon), new Rect2(c - new Vector2(s, s) / 2f, new Vector2(s, s)), false, _hover && Clickable ? Colors.White : Tint);
    }
}

/// <summary>Proficiency mark: empty ring, filled dot (proficient) or dot in a ring (expertise).</summary>
public partial class ProfDot : Control
{
    readonly int _level;
    readonly Color _color;
    public ProfDot(int level, Color? color = null, float size = 12)
    {
        _level = level; _color = color ?? UiTheme.Brass;
        CustomMinimumSize = new Vector2(size + 4, size);
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    public override void _Draw()
    {
        var c = Size / 2f;
        float r = Mathf.Min(Size.X, Size.Y) / 2f - 1.5f;
        if (_level <= 0) { DrawArc(c, r - 1, 0, Mathf.Tau, 20, UiTheme.Night4, 1.2f, true); return; }
        if (_level >= 2)
        {
            DrawArc(c, r + 0.5f, 0, Mathf.Tau, 24, UiTheme.BrassBright, 1.2f, true);
            DrawCircle(c, r - 2.2f, UiTheme.BrassBright, true, -1, true);
        }
        else DrawCircle(c, r - 1f, _color, true, -1, true);
    }
}

/// <summary>
/// Shared chrome of the big character windows (sheet, inventory): a glass frame with a header (portrait, name,
/// line, trailing controls, close button) and a content area. Esc closes.
/// </summary>
public partial class CharacterWindow : Control
{
    public event Action? CloseRequested;
    protected Frame FrameBox = null!;
    protected HBoxContainer HeaderRow = null!;
    protected VBoxContainer TitleBox = null!;
    protected HBoxContainer HeaderTrailing = null!;
    protected VBoxContainer Body = null!;
    protected PortraitFrame Portrait = null!;
    protected Label NameLabel = null!, LineLabel = null!;

    public CharacterWindow()
    {
        CustomMinimumSize = new Vector2(900, 760);
        Size = CustomMinimumSize;
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.None;
        Theme = UiTheme.Theme;
        FrameBox = new Frame(FrameStyle.Glass, 22, 18);
        FrameBox.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(FrameBox);
        var root = UiKit.VBox(UiTheme.S3);
        FrameBox.AddChild(root);
        HeaderRow = UiKit.HBox(UiTheme.S4);
        root.AddChild(HeaderRow);
        Portrait = new PortraitFrame(84) { Ring = UiTheme.Brass, RingWidth = 2.5f, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        HeaderRow.AddChild(Portrait);
        TitleBox = UiKit.VBox(3).Expand();
        TitleBox.Alignment = BoxContainer.AlignmentMode.Center;
        NameLabel = UiKit.Label("", TextStyle.H1);
        NameLabel.AddThemeFontSizeOverride("font_size", 30);
        LineLabel = UiKit.Label("", TextStyle.Caps);
        TitleBox.AddChild(NameLabel);
        TitleBox.AddChild(LineLabel);
        HeaderRow.AddChild(TitleBox);
        HeaderTrailing = UiKit.HBox(UiTheme.S1);
        HeaderTrailing.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        HeaderRow.AddChild(HeaderTrailing);
        var close = UiKit.IconButton("close", 32, ButtonStyle.Ghost, () => RequestClose(), new Tip(Loc.T("party.close"), "", "Esc"));
        HeaderTrailing.AddChild(close);
        root.AddChild(new Divider());
        Body = UiKit.VBox(UiTheme.S3).Expand(true, true);
        root.AddChild(Body);
    }

    /// <summary>Insert a header button before the close button.</summary>
    protected Button AddHeaderButton(string icon, Tip tip, Action onPressed)
    {
        var b = UiKit.IconButton(icon, 32, ButtonStyle.Ghost, onPressed, tip);
        HeaderTrailing.AddChild(b);
        HeaderTrailing.MoveChild(b, HeaderTrailing.GetChildCount() - 2);
        return b;
    }

    protected void RequestClose()
    {
        UiServices.PlaySound("ui.close");
        OnClosed();
        CloseRequested?.Invoke();
    }

    protected virtual void OnClosed() { }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (IsVisibleInTree() && e is InputEventKey { Pressed: true, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            RequestClose();
        }
    }

    /// <summary>Slide/fade in (call after the panel is positioned).</summary>
    public void PlayOpen()
    {
        UiServices.PlaySound("ui.open");
        Motion.SlideIn(this, new Vector2(-24, 0), Motion.Normal);
    }
}

/// <summary>A row of tab buttons with one selected; raises <see cref="Selected"/> with the tab id.</summary>
public partial class TabStrip : HBoxContainer
{
    public event Action<string>? Selected;
    readonly Dictionary<string, Button> _buttons = new();
    readonly ButtonGroup _group = new();
    public string Current { get; private set; } = "";

    public TabStrip() { AddThemeConstantOverride("separation", 0); }

    public Button AddTab(string id, string label, string icon = "", Tip? tip = null)
    {
        var b = UiKit.Button(label, ButtonStyle.Tab, icon);
        b.ToggleMode = true;
        b.ButtonGroup = _group;
        b.Pressed += () => { if (Current != id) { Current = id; Selected?.Invoke(id); } };
        if (tip != null) UiKit.Tip(b, tip);
        AddChild(b);
        _buttons[id] = b;
        if (Current == "") { Current = id; b.ButtonPressed = true; }
        return b;
    }

    public void Select(string id, bool notify = true)
    {
        if (!_buttons.TryGetValue(id, out var b)) return;
        b.ButtonPressed = true;
        if (Current == id) return;
        Current = id;
        if (notify) Selected?.Invoke(id);
    }
}
