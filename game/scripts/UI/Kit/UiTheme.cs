using System.Collections.Generic;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Design tokens (colours, fonts, sizes, spacing) and the code-built Godot <see cref="Theme"/> shared by every
/// widget. Palette: deep night blue for the HUD glass, parchment and ink for documents and cards, brass for
/// structure and emphasis. Design resolution is 1600×900; the project stretches canvas items, so sizes here are
/// design pixels.
/// </summary>
public static class UiTheme
{
    // ── Palette ────────────────────────────────────────────────────────────────────────────────────────────
    public static readonly Color Night0 = new("#090c12");
    public static readonly Color Night1 = new("#0f141e");
    public static readonly Color Night2 = new("#171e2c");
    public static readonly Color Night3 = new("#232d40");
    public static readonly Color Night4 = new("#33405a");
    public static readonly Color Ink = new("#1d1710");
    public static readonly Color InkSoft = new("#4a3d2c");
    public static readonly Color InkFaint = new("#857457");
    public static readonly Color Parchment = new("#eadfc6");
    public static readonly Color ParchmentWarm = new("#dccba6");
    public static readonly Color ParchmentDeep = new("#c4ae84");
    public static readonly Color Text = new("#ece3cf");
    public static readonly Color TextDim = new("#b3a88f");
    public static readonly Color TextFaint = new("#7c755f");
    public static readonly Color Brass = new("#c8a45c");
    public static readonly Color BrassBright = new("#f2d58e");
    public static readonly Color BrassDim = new("#86703f");
    public static readonly Color BrassDeep = new("#463a22");
    public static readonly Color Blood = new("#b8443b");
    public static readonly Color BloodDeep = new("#5e1f1c");
    public static readonly Color Ember = new("#e58a45");
    public static readonly Color Verdigris = new("#62ab8f");
    public static readonly Color Azure = new("#6ea8dc");
    public static readonly Color Violet = new("#a086d6");
    public static readonly Color Steel = new("#8fa3bd");
    public static readonly Color Success = new("#7cc29a");
    public static readonly Color Failure = new("#d0584c");
    public static readonly Color Crit = new("#ffd977");

    /// <summary>Colour per SRD damage type (floating text, tooltips, log).</summary>
    public static Color DamageColor(string type) => type switch
    {
        "fire" => new Color("#f08a3c"), "cold" => new Color("#8fd3f0"), "lightning" => new Color("#f4e36a"),
        "thunder" => new Color("#b9a6e8"), "acid" => new Color("#a8d84e"), "poison" => new Color("#6fbf5a"),
        "necrotic" => new Color("#9d7cc4"), "radiant" => new Color("#ffe9a3"), "psychic" => new Color("#e58ac6"),
        "force" => new Color("#c7a3f5"), "healing" => Success,
        _ => new Color("#e6dcc8"), // slashing, piercing, bludgeoning
    };

    /// <summary>Colour for an attitude word (hostile → blood, friendly → verdigris…).</summary>
    public static Color AttitudeColor(string attitude) => attitude switch
    {
        "hostile" => Blood, "friendly" => Verdigris, "party" => Brass, "ally" => Verdigris, _ => Steel,
    };

    static readonly Color[] VoicePalette =
    {
        new("#e0b072"), new("#8fc4d8"), new("#d49a9a"), new("#a9cf8f"), new("#c5a6e0"), new("#e3cf7a"), new("#7fc9b4"), new("#e09c6a"),
    };

    /// <summary>A stable "voice colour" for a speaker id, used for names in narration and speech bubbles.</summary>
    public static Color VoiceColor(string speakerId)
    {
        uint h = 2166136261;
        foreach (char c in speakerId) h = (h ^ c) * 16777619;
        return VoicePalette[h % (uint)VoicePalette.Length];
    }

    // ── Spacing ────────────────────────────────────────────────────────────────────────────────────────────
    public const int S1 = 4, S2 = 8, S3 = 12, S4 = 16, S5 = 24, S6 = 32, S7 = 48;
    public const int Radius = 3;

    // ── Fonts ──────────────────────────────────────────────────────────────────────────────────────────────
    public const int SizeDisplay = 64, SizeH1 = 34, SizeH2 = 24, SizeH3 = 18, SizeBody = 17, SizeNarration = 21, SizeSmall = 14, SizeCaps = 12, SizeTiny = 11;

    static readonly Dictionary<string, Font> FontCache = new();
    static FontFile? _cinzel, _cinzelDeco, _garamond, _garamondIt, _alegreya, _alegreyaIt;

    static FontFile LoadFont(string file)
    {
        string path = "res://assets/fonts/" + file;
        FontFile? f = ResourceLoader.Exists(path) ? GD.Load<FontFile>(path) : null;
        if (f == null)
        {
            f = new FontFile();
            f.LoadDynamicFont(path);
        }
        f.Antialiasing = TextServer.FontAntialiasing.Gray;
        f.Hinting = TextServer.Hinting.Light;
        f.SubpixelPositioning = TextServer.SubpixelPositioning.Auto;
        f.GenerateMipmaps = false;
        return f;
    }

    static Font Variation(string key, FontFile baseFont, int weight, int tracking = 0)
    {
        if (FontCache.TryGetValue(key, out var hit)) return hit;
        var fv = new FontVariation { BaseFont = baseFont, SpacingGlyph = tracking };
        if (weight > 0)
        {
            long tag = TextServerManager.GetPrimaryInterface().NameToTag("wght");
            fv.VariationOpentype = new Godot.Collections.Dictionary { { tag, weight } };
        }
        FontCache[key] = fv;
        return fv;
    }

    /// <summary>Cinzel: titles and small-caps labels. <paramref name="tracking"/> adds letter spacing in px.</summary>
    public static Font Display(int weight = 600, int tracking = 0) => Variation($"cz{weight}/{tracking}", _cinzel ??= LoadFont("Cinzel-Variable.ttf"), weight, tracking);
    /// <summary>Cinzel Decorative: the logo and rare flourishes only.</summary>
    public static Font Deco(int tracking = 0) => Variation($"cd/{tracking}", _cinzelDeco ??= LoadFont("CinzelDecorative-Bold.ttf"), 0, tracking);
    /// <summary>EB Garamond: narration and long reading text.</summary>
    public static Font Narration(int weight = 500) => Variation($"gm{weight}", _garamond ??= LoadFont("EBGaramond-Variable.ttf"), weight);
    public static Font NarrationItalic(int weight = 500) => Variation($"gi{weight}", _garamondIt ??= LoadFont("EBGaramond-Italic-Variable.ttf"), weight);
    /// <summary>Alegreya: sturdy UI body text and numbers.</summary>
    public static Font Body(int weight = 500) => Variation($"al{weight}", _alegreya ??= LoadFont("Alegreya-Variable.ttf"), weight);
    public static Font BodyItalic(int weight = 500) => Variation($"ai{weight}", _alegreyaIt ??= LoadFont("Alegreya-Italic-Variable.ttf"), weight);

    // ── StyleBoxes ─────────────────────────────────────────────────────────────────────────────────────────
    public static StyleBoxFlat Box(Color bg, Color? border = null, int borderWidth = 1, int radius = Radius, int padH = S3, int padV = S2)
    {
        var s = new StyleBoxFlat { BgColor = bg, AntiAliasing = true };
        s.SetCornerRadiusAll(radius);
        if (border is { } b) { s.BorderColor = b; s.SetBorderWidthAll(borderWidth); }
        s.ContentMarginLeft = s.ContentMarginRight = padH;
        s.ContentMarginTop = s.ContentMarginBottom = padV;
        return s;
    }

    public static StyleBoxFlat WithShadow(this StyleBoxFlat s, int size = 18, float alpha = 0.55f, int offsetY = 6)
    {
        s.ShadowColor = new Color(0, 0, 0, alpha);
        s.ShadowSize = size;
        s.ShadowOffset = new Vector2(0, offsetY);
        return s;
    }

    public static StyleBoxEmpty Empty(int padH = 0, int padV = 0) => new()
    {
        ContentMarginLeft = padH, ContentMarginRight = padH, ContentMarginTop = padV, ContentMarginBottom = padV,
    };

    public static Color A(this Color c, float alpha) => new(c.R, c.G, c.B, alpha);

    // ── Theme ──────────────────────────────────────────────────────────────────────────────────────────────
    static Theme? _theme;
    public static Theme Theme => _theme ??= Build();

    static void ButtonStyle(Theme t, string type, Color bg, Color bgHover, Color bgPressed, Color border, Color borderHover, Color font, Color fontHover, int padH = 18, int padV = 9)
    {
        if (type != "Button" && type != "OptionButton") t.SetTypeVariation(type, "Button");
        t.SetStylebox("normal", type, Box(bg, border, 1, Radius, padH, padV));
        t.SetStylebox("hover", type, Box(bgHover, borderHover, 1, Radius, padH, padV));
        t.SetStylebox("pressed", type, Box(bgPressed, borderHover, 1, Radius, padH, padV));
        t.SetStylebox("disabled", type, Box(bg.A(bg.A * 0.45f), border.A(0.25f), 1, Radius, padH, padV));
        var focus = Box(Colors.Transparent, BrassBright, 2, Radius + 1, padH, padV);
        focus.SetExpandMarginAll(3);
        t.SetStylebox("focus", type, focus);
        t.SetColor("font_color", type, font);
        t.SetColor("font_hover_color", type, fontHover);
        t.SetColor("font_pressed_color", type, fontHover);
        t.SetColor("font_focus_color", type, fontHover);
        t.SetColor("font_hover_pressed_color", type, fontHover);
        t.SetColor("font_disabled_color", type, font.A(0.35f));
        t.SetColor("icon_normal_color", type, font);
        t.SetColor("icon_hover_color", type, fontHover);
        t.SetColor("icon_pressed_color", type, fontHover);
        t.SetColor("icon_disabled_color", type, font.A(0.35f));
        t.SetFont("font", type, Display(600, 1));
        t.SetFontSize("font_size", type, 14);
        t.SetConstant("h_separation", type, 8);
    }

    static void LabelStyle(Theme t, string type, Font font, int size, Color color, int lineSpacing = 0)
    {
        t.SetTypeVariation(type, "Label");
        t.SetFont("font", type, font);
        t.SetFontSize("font_size", type, size);
        t.SetColor("font_color", type, color);
        if (lineSpacing != 0) t.SetConstant("line_spacing", type, lineSpacing);
    }

    static Theme Build()
    {
        var t = new Theme { DefaultFont = Body(), DefaultFontSize = SizeBody };

        // Labels
        t.SetColor("font_color", "Label", Text);
        t.SetConstant("line_spacing", "Label", 2);
        LabelStyle(t, "LabelDisplay", Deco(2), SizeDisplay, BrassBright);
        LabelStyle(t, "LabelH1", Display(600, 2), SizeH1, Text);
        LabelStyle(t, "LabelH2", Display(600, 1), SizeH2, Text);
        LabelStyle(t, "LabelH3", Display(600, 1), SizeH3, Text);
        LabelStyle(t, "LabelCaps", Display(700, 2), SizeCaps, Brass);
        LabelStyle(t, "LabelCapsDim", Display(600, 2), SizeCaps, TextDim);
        LabelStyle(t, "LabelBody", Body(), SizeBody, Text);
        LabelStyle(t, "LabelDim", Body(), SizeBody, TextDim);
        LabelStyle(t, "LabelSmall", Body(), SizeSmall, TextDim);
        LabelStyle(t, "LabelTiny", Body(600), SizeTiny, TextDim);
        LabelStyle(t, "LabelNarration", Narration(), SizeNarration, Text, 3);
        LabelStyle(t, "LabelNumber", Display(700), 22, Text);
        LabelStyle(t, "LabelInk", Body(), SizeBody, Ink);
        LabelStyle(t, "LabelInkDim", Body(), SizeSmall, InkSoft);
        LabelStyle(t, "LabelInkCaps", Display(700, 2), SizeCaps, InkSoft);
        LabelStyle(t, "LabelInkH2", Display(700, 1), SizeH2, Ink);
        LabelStyle(t, "LabelInkH3", Display(700, 1), SizeH3, Ink);
        LabelStyle(t, "LabelInkNarration", NarrationItalic(), SizeNarration, Ink, 2);

        // Buttons
        ButtonStyle(t, "Button", Night3.A(0.92f), Night4, Night2, BrassDim.A(0.8f), Brass, Text, BrassBright);
        ButtonStyle(t, "ButtonPrimary", new Color("#8a6a2c"), new Color("#a8833a"), new Color("#6f5522"), Brass, BrassBright, new Color("#fff3d6"), Colors.White, 22, 10);
        ButtonStyle(t, "ButtonGhost", Colors.Transparent, Night4.A(0.6f), Night2.A(0.8f), Colors.Transparent, BrassDim, TextDim, BrassBright, 12, 7);
        ButtonStyle(t, "ButtonDanger", BloodDeep.A(0.9f), new Color("#7d2a26"), new Color("#4a1816"), Blood.A(0.8f), new Color("#e0736a"), new Color("#f3d2cc"), Colors.White);
        ButtonStyle(t, "ButtonInk", Ink.A(0.06f), Ink.A(0.14f), Ink.A(0.2f), InkSoft.A(0.7f), Ink, Ink, Ink, 18, 9);
        ButtonStyle(t, "ButtonInkPrimary", Ink.A(0.92f), new Color("#3a2c1c"), Ink, Ink, BrassDim, Parchment, BrassBright, 22, 10);
        ButtonStyle(t, "ButtonMenu", Colors.Transparent, Brass.A(0.10f), Brass.A(0.18f), Colors.Transparent, Colors.Transparent, Text, BrassBright, 20, 10);
        t.SetFont("font", "ButtonMenu", Display(600, 3));
        t.SetFontSize("font_size", "ButtonMenu", 20);
        ButtonStyle(t, "ButtonTab", Colors.Transparent, Night4.A(0.5f), Brass.A(0.16f), Colors.Transparent, Colors.Transparent, TextDim, BrassBright, 14, 8);
        t.SetStylebox("pressed", "ButtonTab", TabUnderline(Brass.A(0.12f), Brass));
        t.SetFontSize("font_size", "ButtonTab", 13);

        // Panels
        t.SetStylebox("panel", "PanelContainer", Box(Night1.A(0.9f), BrassDim.A(0.55f), 1, Radius, S4, S3));
        t.SetStylebox("panel", "Panel", Box(Night1.A(0.9f), BrassDim.A(0.55f)));

        // Text input
        foreach (var type in new[] { "LineEdit", "TextEdit" })
        {
            t.SetStylebox("normal", type, Box(Night0.A(0.85f), BrassDim.A(0.6f), 1, Radius, 12, 8));
            t.SetStylebox("focus", type, Box(Night0.A(0.95f), Brass, 1, Radius, 12, 8));
            t.SetStylebox("read_only", type, Box(Night0.A(0.5f), BrassDim.A(0.3f), 1, Radius, 12, 8));
            t.SetColor("font_color", type, Text);
            t.SetColor("font_placeholder_color", type, TextFaint);
            t.SetColor("caret_color", type, BrassBright);
            t.SetColor("selection_color", type, Brass.A(0.35f));
            t.SetFont("font", type, Body());
            t.SetFontSize("font_size", type, SizeBody);
        }
        t.SetConstant("line_spacing", "TextEdit", 3);

        // Tooltip (engine fallback; the game uses TooltipLayer)
        t.SetStylebox("panel", "TooltipPanel", Box(Night0.A(0.97f), BrassDim, 1, Radius, 10, 6).WithShadow(10, 0.5f, 3));
        t.SetColor("font_color", "TooltipLabel", Text);
        t.SetFont("font", "TooltipLabel", Body());
        t.SetFontSize("font_size", "TooltipLabel", SizeSmall);

        // Scrollbars: a thin brass thread
        foreach (var type in new[] { "VScrollBar", "HScrollBar" })
        {
            bool v = type[0] == 'V';
            var track = new StyleBoxFlat { BgColor = Colors.White.A(0.04f) };
            track.SetCornerRadiusAll(3);
            if (v) { track.ContentMarginLeft = 3; track.ContentMarginRight = 3; } else { track.ContentMarginTop = 3; track.ContentMarginBottom = 3; }
            t.SetStylebox("scroll", type, track);
            t.SetStylebox("scroll_focus", type, track);
            StyleBoxFlat Grab(Color c) { var g = new StyleBoxFlat { BgColor = c }; g.SetCornerRadiusAll(3); return g; }
            t.SetStylebox("grabber", type, Grab(BrassDim.A(0.8f)));
            t.SetStylebox("grabber_highlight", type, Grab(Brass));
            t.SetStylebox("grabber_pressed", type, Grab(BrassBright));
        }
        t.SetStylebox("panel", "ScrollContainer", new StyleBoxEmpty());

        // Tabs
        t.SetStylebox("panel", "TabContainer", Box(Night1.A(0.9f), BrassDim.A(0.55f), 1, Radius, S4, S3));
        t.SetStylebox("tab_selected", "TabContainer", TabUnderline(Brass.A(0.12f), Brass));
        t.SetStylebox("tab_unselected", "TabContainer", TabUnderline(Colors.Transparent, Colors.Transparent));
        t.SetStylebox("tab_hovered", "TabContainer", TabUnderline(Night4.A(0.5f), BrassDim));
        t.SetStylebox("tab_focus", "TabContainer", new StyleBoxEmpty());
        t.SetFont("font", "TabContainer", Display(600, 1));
        t.SetFontSize("font_size", "TabContainer", 13);
        t.SetColor("font_selected_color", "TabContainer", BrassBright);
        t.SetColor("font_unselected_color", "TabContainer", TextDim);
        t.SetColor("font_hovered_color", "TabContainer", Text);

        // Progress bar
        var pbBg = Box(Night0.A(0.9f), BrassDeep, 1, 2, 0, 0);
        var pbFill = Box(Blood, null, 0, 2, 0, 0);
        t.SetStylebox("background", "ProgressBar", pbBg);
        t.SetStylebox("fill", "ProgressBar", pbFill);
        t.SetFont("font", "ProgressBar", Body(700));
        t.SetFontSize("font_size", "ProgressBar", 12);
        t.SetColor("font_color", "ProgressBar", Text);

        // Sliders
        var slider = new StyleBoxFlat { BgColor = Night0.A(0.9f), BorderColor = BrassDeep, ContentMarginTop = 3, ContentMarginBottom = 3 };
        slider.SetBorderWidthAll(1); slider.SetCornerRadiusAll(3);
        var area = new StyleBoxFlat { BgColor = BrassDim }; area.SetCornerRadiusAll(3);
        var areaHi = new StyleBoxFlat { BgColor = Brass }; areaHi.SetCornerRadiusAll(3);
        t.SetStylebox("slider", "HSlider", slider);
        t.SetStylebox("grabber_area", "HSlider", area);
        t.SetStylebox("grabber_area_highlight", "HSlider", areaHi);
        t.SetIcon("grabber", "HSlider", Knob(BrassBright, 16));
        t.SetIcon("grabber_highlight", "HSlider", Knob(Colors.White, 16));
        t.SetIcon("grabber_disabled", "HSlider", Knob(TextFaint, 16));

        // Check boxes / toggles
        foreach (var type in new[] { "CheckBox", "CheckButton" })
        {
            t.SetStylebox("normal", type, Empty(4, 4));
            t.SetStylebox("hover", type, Empty(4, 4));
            t.SetStylebox("pressed", type, Empty(4, 4));
            t.SetStylebox("hover_pressed", type, Empty(4, 4));
            t.SetStylebox("disabled", type, Empty(4, 4));
            var focus = Box(Colors.Transparent, BrassBright, 1, Radius, 4, 4);
            t.SetStylebox("focus", type, focus);
            t.SetColor("font_color", type, Text);
            t.SetColor("font_hover_color", type, BrassBright);
            t.SetColor("font_pressed_color", type, Text);
            t.SetColor("font_hover_pressed_color", type, BrassBright);
            t.SetFont("font", type, Body());
            t.SetFontSize("font_size", type, SizeBody);
            t.SetConstant("h_separation", type, 10);
        }
        t.SetIcon("checked", "CheckBox", CheckIcon(true));
        t.SetIcon("unchecked", "CheckBox", CheckIcon(false));
        t.SetIcon("checked", "CheckButton", ToggleIcon(true));
        t.SetIcon("unchecked", "CheckButton", ToggleIcon(false));

        // Option button and popups
        ButtonStyle(t, "OptionButton", Night0.A(0.85f), Night3, Night2, BrassDim.A(0.6f), Brass, Text, BrassBright, 12, 7);
        t.SetFont("font", "OptionButton", Body());
        t.SetFontSize("font_size", "OptionButton", SizeBody);
        t.SetStylebox("panel", "PopupMenu", Box(Night1.A(0.98f), BrassDim, 1, Radius, 6, 6).WithShadow(14, 0.5f, 4));
        t.SetStylebox("hover", "PopupMenu", Box(Brass.A(0.18f), null, 0, 2, 8, 4));
        t.SetColor("font_color", "PopupMenu", Text);
        t.SetColor("font_hover_color", "PopupMenu", BrassBright);
        t.SetFont("font", "PopupMenu", Body());
        t.SetFontSize("font_size", "PopupMenu", SizeBody);
        t.SetConstant("v_separation", "PopupMenu", 8);

        // Rich text
        t.SetFont("normal_font", "RichTextLabel", Body());
        t.SetFont("bold_font", "RichTextLabel", Body(800));
        t.SetFont("italics_font", "RichTextLabel", BodyItalic());
        t.SetFont("bold_italics_font", "RichTextLabel", BodyItalic(800));
        t.SetFontSize("normal_font_size", "RichTextLabel", SizeBody);
        t.SetFontSize("bold_font_size", "RichTextLabel", SizeBody);
        t.SetFontSize("italics_font_size", "RichTextLabel", SizeBody);
        t.SetFontSize("bold_italics_font_size", "RichTextLabel", SizeBody);
        t.SetColor("default_color", "RichTextLabel", Text);
        t.SetConstant("line_separation", "RichTextLabel", 3);
        t.SetStylebox("normal", "RichTextLabel", new StyleBoxEmpty());
        t.SetStylebox("focus", "RichTextLabel", new StyleBoxEmpty());

        // Separators
        var sep = new StyleBoxLine { Color = BrassDim.A(0.45f), Thickness = 1 };
        t.SetStylebox("separator", "HSeparator", sep);
        t.SetStylebox("separator", "VSeparator", new StyleBoxLine { Color = BrassDim.A(0.45f), Thickness = 1, Vertical = true });
        t.SetConstant("separation", "HSeparator", 12);
        t.SetConstant("separation", "VSeparator", 12);

        t.SetConstant("separation", "VBoxContainer", S2);
        t.SetConstant("separation", "HBoxContainer", S2);
        t.SetConstant("h_separation", "GridContainer", S2);
        t.SetConstant("v_separation", "GridContainer", S2);
        return t;
    }

    static StyleBoxFlat TabUnderline(Color bg, Color line)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = line, BorderWidthBottom = 2 };
        s.ContentMarginLeft = s.ContentMarginRight = 14;
        s.ContentMarginTop = 8; s.ContentMarginBottom = 8;
        return s;
    }

    static ImageTexture Knob(Color c, int size)
    {
        int px = size * 2;
        var img = Image.CreateEmpty(px, px, false, Image.Format.Rgba8);
        float r = px / 2f - 1;
        for (int y = 0; y < px; y++)
        for (int x = 0; x < px; x++)
        {
            float d = new Vector2(x + 0.5f - px / 2f, y + 0.5f - px / 2f).Length();
            float a = Mathf.Clamp(r - d, 0, 1);
            var col = d > r - 3 ? BrassDeep : c;
            img.SetPixel(x, y, new Color(col.R, col.G, col.B, a));
        }
        img.Resize(size, size, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(img);
    }

    static Texture2D CheckIcon(bool on)
    {
        string mark = on ? "<path d='M6 12.5l4 4 8-9' stroke='#f2d58e' stroke-width='2.4' fill='none' stroke-linecap='round' stroke-linejoin='round'/>" : "";
        return Icons.FromSvg($"<svg xmlns='http://www.w3.org/2000/svg' width='24' height='24' viewBox='0 0 24 24'><rect x='3' y='3' width='18' height='18' rx='2.5' fill='#090c12' stroke='#86703f' stroke-width='1.4'/>{mark}</svg>", 2f, 0.5f);
    }

    static Texture2D ToggleIcon(bool on)
    {
        string body = on
            ? "<rect x='1' y='5' width='38' height='14' rx='7' fill='#86703f' stroke='#c8a45c' stroke-width='1.2'/><circle cx='31' cy='12' r='8.5' fill='#f2d58e' stroke='#463a22' stroke-width='1.2'/>"
            : "<rect x='1' y='5' width='38' height='14' rx='7' fill='#090c12' stroke='#86703f' stroke-width='1.2'/><circle cx='9' cy='12' r='8.5' fill='#7c755f' stroke='#232d40' stroke-width='1.2'/>";
        return Icons.FromSvg($"<svg xmlns='http://www.w3.org/2000/svg' width='40' height='24' viewBox='0 0 40 24'>{body}</svg>", 2f, 0.5f);
    }
}
