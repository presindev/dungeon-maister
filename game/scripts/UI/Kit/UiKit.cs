using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace DmGame.UI;

/// <summary>Label styles; each maps to a theme type variation defined in <see cref="UiTheme"/>.</summary>
public enum TextStyle
{
    Body, Dim, Small, Tiny, Caps, CapsDim, H1, H2, H3, Display, Narration, Number,
    Ink, InkDim, InkCaps, InkH2, InkH3, InkNarration,
}

public enum ButtonStyle { Normal, Primary, Ghost, Danger, Ink, InkPrimary, Menu, Tab }

/// <summary>Content of a rich tooltip, attached to any control with <see cref="UiKit.Tip(Control, Tip)"/>.</summary>
/// <param name="Title">Heading (item, action or rule name).</param>
/// <param name="Body">BBCode body: rules text, breakdowns.</param>
/// <param name="Subtitle">Small caps line under the title ("Level 1 evocation", "Action · 60 ft").</param>
/// <param name="Footer">Dim last line: an SRD citation, or the reason an action is unavailable.</param>
/// <param name="Icon">Optional icon id.</param>
/// <param name="Warn">Render the footer as a warning (disabled-with-reason).</param>
public sealed record Tip(string Title, string Body = "", string Subtitle = "", string Footer = "", string Icon = "", bool Warn = false);

/// <summary>Services the widgets need from the host, set once at start-up (the lab sets mock ones).</summary>
public static class UiServices
{
    /// <summary>Resolves a view model's portrait key to a texture; null → the widget draws an initial.</summary>
    public static Func<string, Texture2D?> Portrait { get; set; } = _ => null;
    /// <summary>Called by widgets at audio-worthy moments ("ui.click", "dice.land", "check.success"…). The audio layer subscribes.</summary>
    public static event Action<string>? Sound;
    public static void PlaySound(string id) => Sound?.Invoke(id);
}

/// <summary>Small factories so widget code reads like a layout, plus tooltip attachment.</summary>
public static class UiKit
{
    static readonly string[] LabelTypes =
    {
        "LabelBody", "LabelDim", "LabelSmall", "LabelTiny", "LabelCaps", "LabelCapsDim", "LabelH1", "LabelH2", "LabelH3", "LabelDisplay", "LabelNarration", "LabelNumber",
        "LabelInk", "LabelInkDim", "LabelInkCaps", "LabelInkH2", "LabelInkH3", "LabelInkNarration",
    };
    static readonly string[] ButtonTypes = { "Button", "ButtonPrimary", "ButtonGhost", "ButtonDanger", "ButtonInk", "ButtonInkPrimary", "ButtonMenu", "ButtonTab" };

    public static Label Label(string text, TextStyle style = TextStyle.Body, Color? color = null, bool wrap = false)
    {
        var l = new Label { Text = text, ThemeTypeVariation = LabelTypes[(int)style], MouseFilter = Control.MouseFilterEnum.Ignore };
        if (color is { } c) l.AddThemeColorOverride("font_color", c);
        if (wrap) { l.AutowrapMode = TextServer.AutowrapMode.WordSmart; l.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; }
        return l;
    }

    /// <summary>Small-caps label; the text is upper-cased (Cinzel draws lower case as small capitals).</summary>
    public static Label Caps(string text, Color? color = null, bool dim = false) => Label(text.ToUpperInvariant(), dim ? TextStyle.CapsDim : TextStyle.Caps, color);

    /// <summary>BBCode text that wraps and grows to fit its content.</summary>
    public static RichTextLabel Rich(string bbcode, int size = UiTheme.SizeBody, Color? color = null, bool narration = false)
    {
        var r = new RichTextLabel { BbcodeEnabled = true, FitContent = true, ScrollActive = false, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore, SelectionEnabled = false };
        if (narration)
        {
            r.AddThemeFontOverride("normal_font", UiTheme.Narration());
            r.AddThemeFontOverride("italics_font", UiTheme.NarrationItalic());
            r.AddThemeFontOverride("bold_font", UiTheme.Narration(700));
            r.AddThemeFontOverride("bold_italics_font", UiTheme.NarrationItalic(700));
        }
        foreach (var n in new[] { "normal_font_size", "bold_font_size", "italics_font_size", "bold_italics_font_size" }) r.AddThemeFontSizeOverride(n, size);
        if (color is { } c) r.AddThemeColorOverride("default_color", c);
        r.Text = bbcode;
        return r;
    }

    public static TextureRect Icon(string id, float size = 20, Color? color = null)
    {
        return new TextureRect
        {
            Texture = Icons.Get(id), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(size, size), SelfModulate = color ?? UiTheme.Text, TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps,
            MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter,
        };
    }

    public static Button Button(string text, ButtonStyle style = ButtonStyle.Normal, string icon = "", Action? onPressed = null)
    {
        var b = new Button { Text = text, ThemeTypeVariation = style == ButtonStyle.Normal ? "" : ButtonTypes[(int)style], FocusMode = Control.FocusModeEnum.All, MouseDefaultCursorShape = Control.CursorShape.PointingHand };
        if (icon != "") { b.Icon = Icons.Get(icon); b.AddThemeConstantOverride("icon_max_width", 18); }
        if (onPressed != null) b.Pressed += onPressed;
        b.Pressed += () => UiServices.PlaySound("ui.click");
        b.MouseEntered += () => { if (!b.Disabled) UiServices.PlaySound("ui.hover"); };
        return b;
    }

    /// <summary>Square icon-only button (toolbar, close).</summary>
    public static Button IconButton(string icon, float size = 34, ButtonStyle style = ButtonStyle.Ghost, Action? onPressed = null, Tip? tip = null)
    {
        var b = Button("", style, "", onPressed);
        b.CustomMinimumSize = new Vector2(size, size);
        b.Icon = Icons.Get(icon);
        b.IconAlignment = HorizontalAlignment.Center;
        b.AddThemeConstantOverride("icon_max_width", (int)(size * 0.58f));
        foreach (var s in new[] { "normal", "hover", "pressed", "disabled" })
        {
            var sb = (StyleBoxFlat)b.GetThemeStylebox(s, style == ButtonStyle.Normal ? "Button" : ButtonTypes[(int)style]).Duplicate();
            sb.ContentMarginLeft = sb.ContentMarginRight = sb.ContentMarginTop = sb.ContentMarginBottom = 4;
            b.AddThemeStyleboxOverride(s, sb);
        }
        if (tip != null) Tip(b, tip);
        return b;
    }

    /// <summary>Pill with optional icon: conditions, tags, addressee, key facts.</summary>
    public static PanelContainer Chip(string text, string icon = "", Color? color = null, bool filled = false, bool ink = false)
    {
        var col = color ?? (ink ? UiTheme.InkSoft : UiTheme.Brass);
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        var sb = UiTheme.Box(filled ? col.A(0.22f) : (ink ? UiTheme.Ink.A(0.05f) : UiTheme.Night0.A(0.6f)), col.A(0.75f), 1, 10, 9, 2);
        p.AddThemeStyleboxOverride("panel", sb);
        var h = HBox(5);
        if (icon != "") h.AddChild(Icon(icon, 13, col));
        if (text != "")
        {
            var l = Label(text.ToUpperInvariant(), TextStyle.Caps, ink ? UiTheme.Ink : col.Lerp(UiTheme.Text, 0.35f));
            l.AddThemeFontSizeOverride("font_size", 11);
            h.AddChild(l);
        }
        p.AddChild(h);
        return p;
    }

    /// <summary>A keycap hint such as "Esc" or "Tab".</summary>
    public static PanelContainer Key(string key)
    {
        var p = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        var sb = UiTheme.Box(UiTheme.Night3.A(0.9f), UiTheme.TextFaint, 1, 3, 6, 0);
        sb.BorderWidthBottom = 2;
        p.AddThemeStyleboxOverride("panel", sb);
        var l = Label(key, TextStyle.Tiny, UiTheme.Text);
        l.AddThemeFontOverride("font", UiTheme.Display(700, 1));
        p.AddChild(l);
        return p;
    }

    public static VBoxContainer VBox(int separation = UiTheme.S2, params Control[] children)
    {
        var v = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        v.AddThemeConstantOverride("separation", separation);
        foreach (var c in children) v.AddChild(c);
        return v;
    }

    public static HBoxContainer HBox(int separation = UiTheme.S2, params Control[] children)
    {
        var h = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        h.AddThemeConstantOverride("separation", separation);
        foreach (var c in children) h.AddChild(c);
        return h;
    }

    public static MarginContainer Margin(Control child, int left, int top, int right, int bottom)
    {
        var m = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        m.AddThemeConstantOverride("margin_left", left); m.AddThemeConstantOverride("margin_top", top);
        m.AddThemeConstantOverride("margin_right", right); m.AddThemeConstantOverride("margin_bottom", bottom);
        m.AddChild(child);
        return m;
    }

    public static MarginContainer Margin(Control child, int all) => Margin(child, all, all, all, all);

    /// <summary>Flexible gap for box containers.</summary>
    public static Control Spacer(float minSize = 0, bool expand = true)
    {
        var c = new Control { CustomMinimumSize = new Vector2(minSize, minSize), MouseFilter = Control.MouseFilterEnum.Ignore };
        if (expand) { c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; c.SizeFlagsVertical = Control.SizeFlags.ExpandFill; }
        return c;
    }

    public static ScrollContainer Scroll(Control content, bool horizontal = false)
    {
        var s = new ScrollContainer
        {
            HorizontalScrollMode = horizontal ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.Disabled,
            VerticalScrollMode = horizontal ? ScrollContainer.ScrollMode.Disabled : ScrollContainer.ScrollMode.Auto,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        s.AddChild(content);
        return s;
    }

    /// <summary>Full-rect dimmer behind modal content. Click-through is blocked.</summary>
    public static ColorRect Scrim(float alpha = 0.6f)
    {
        var r = new ColorRect { Color = UiTheme.Night0.A(alpha), MouseFilter = Control.MouseFilterEnum.Stop };
        r.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return r;
    }

    /// <summary>Header row for panels: icon, small-caps title, flexible gap, optional trailing controls.</summary>
    public static HBoxContainer Header(string title, string icon = "", params Control[] trailing)
    {
        var h = HBox(UiTheme.S2);
        if (icon != "") h.AddChild(Icon(icon, 18, UiTheme.Brass));
        var l = Label(title.ToUpperInvariant(), TextStyle.H3, UiTheme.BrassBright);
        h.AddChild(l);
        h.AddChild(Spacer());
        foreach (var t in trailing) h.AddChild(t);
        return h;
    }

    public static T Expand<T>(this T c, bool h = true, bool v = false) where T : Control
    {
        if (h) c.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        if (v) c.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        return c;
    }

    public static T MinSize<T>(this T c, float w, float h) where T : Control { c.CustomMinimumSize = new Vector2(w, h); return c; }

    /// <summary>Anchor a control to a preset with pixel margins from that edge/corner.</summary>
    public static T Anchor<T>(this T c, Control.LayoutPreset preset, int margin = 0) where T : Control
    {
        c.SetAnchorsAndOffsetsPreset(preset, Control.LayoutPresetMode.Minsize, margin);
        return c;
    }

    public static string Hex(Color c) => "#" + c.ToHtml(false);
    /// <summary>BBCode colour span.</summary>
    public static string Col(string text, Color c) => $"[color={Hex(c)}]{text}[/color]";
    /// <summary>Escape text that comes from the game or the model before putting it in BBCode.</summary>
    public static string Esc(string text) => text.Replace("[", "[lb]");
    public static string Signed(int n) => n >= 0 ? "+" + n : "−" + (-n);

    // ── Tooltips ───────────────────────────────────────────────────────────────────────────────────────────
    static readonly ConditionalWeakTable<Control, Tip> Tips = new();

    /// <summary>Attach (or replace, or with null remove) the rich tooltip of a control. Shown by <see cref="TooltipLayer"/>.</summary>
    public static T Tip<T>(T control, Tip? tip) where T : Control
    {
        Tips.Remove(control);
        if (tip != null)
        {
            Tips.Add(control, tip);
            if (control.MouseFilter == Control.MouseFilterEnum.Ignore) control.MouseFilter = Control.MouseFilterEnum.Pass;
        }
        return control;
    }

    public static Tip? TipOf(Control? control)
    {
        for (Node? n = control; n is Control c; n = n.GetParent())
            if (Tips.TryGetValue(c, out var tip)) return tip;
        return null;
    }
}
