using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>Vertical progress rail: numbered steps joined by a line; done steps get a check, the current one glows.</summary>
public partial class StepRail : Control
{
    readonly string[] _labels;
    int _current;
    public int Current { get => _current; set { _current = value; QueueRedraw(); } }
    const float RowH = 64;

    public StepRail(string[] labels)
    {
        _labels = labels;
        CustomMinimumSize = new Vector2(200, RowH * labels.Length);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var caps = UiTheme.Display(700, 2);
        var num = UiTheme.Display(700);
        for (int i = 0; i < _labels.Length; i++)
        {
            var c = new Vector2(18, RowH * i + 18);
            if (i < _labels.Length - 1)
                DrawLine(c + new Vector2(0, 18), c + new Vector2(0, RowH - 18), i < _current ? UiTheme.Brass : UiTheme.BrassDeep, 1.5f);
            bool done = i < _current, cur = i == _current;
            if (cur) for (int g = 3; g >= 1; g--) DrawArc(c, 15 + g * 2, 0, Mathf.Tau, 40, UiTheme.Brass.A(0.12f), 3f, true);
            DrawCircle(c, 15, cur ? new Color("#6f5522") : UiTheme.Night0.A(0.9f), true, -1, true);
            DrawArc(c, 15, 0, Mathf.Tau, 40, cur ? UiTheme.BrassBright : done ? UiTheme.Brass : UiTheme.BrassDeep, 1.5f, true);
            if (done) DrawTextureRect(Icons.Get("check"), new Rect2(c - new Vector2(9, 9), new Vector2(18, 18)), false, UiTheme.BrassBright);
            else
            {
                string s = (i + 1).ToString();
                var ts = num.GetStringSize(s, HorizontalAlignment.Left, -1, 15);
                DrawString(num, new Vector2(c.X - ts.X / 2, c.Y - ts.Y / 2 + num.GetAscent(15)), s, HorizontalAlignment.Left, -1, 15, cur ? Colors.White : UiTheme.TextFaint);
            }
            DrawString(caps, new Vector2(46, c.Y + 5), _labels[i].ToUpperInvariant(), HorizontalAlignment.Left, Size.X - 46, 13, cur ? UiTheme.BrassBright : done ? UiTheme.Text : UiTheme.TextFaint);
        }
    }
}

/// <summary>
/// New campaign flow in three steps: premise (free text or "Surprise me", tone hints, language, length,
/// challenge), protagonist (free description, or guided species/class/background), review. Esc steps back;
/// Ctrl+Enter steps forward. Nothing here is a menu of story choices: the hints only colour the request.
/// </summary>
public partial class NewCampaignFlow : Control
{
    public event Action<NewCampaignRequestVm>? Submitted;
    public event Action? Cancelled;
    /// <summary>Raised when the guided pick changes; answer with <see cref="SetPortraitPreview"/>.</summary>
    public event Action<ProtagonistSpecVm>? PortraitPreviewRequested;

    NewCampaignVm? _vm;
    int _step;
    StepRail _rail = null!;
    readonly Control[] _pages = new Control[3];
    Button _back = null!, _next = null!;
    Label _stepCaption = null!;

    // state
    TextEdit _premise = null!, _description = null!;
    CheckButton _surprise = null!;
    Label _surpriseNote = null!;
    readonly Dictionary<string, Button> _toneChips = new();
    string _language = "en", _length = "", _challenge = "", _mode = "guided", _species = "", _lineage = "", _class = "", _background = "";
    HFlowContainer _lineages = null!;
    string _lineagesOf = "";
    bool _backgroundChosen;
    LineEdit _nameGuided = null!, _nameDescribe = null!;
    Control _describePanel = null!, _guidedPanel = null!;
    Label _speciesPitch = null!, _classPitch = null!, _backgroundPitch = null!, _identity = null!, _classFacts = null!;
    GridContainer _abilities = null!;
    PortraitFrame _portrait = null!;
    VBoxContainer _review = null!;
    Timer _rotate = null!;
    int _example, _nameIndex;
    Texture2D? _previewTex;

    public NewCampaignFlow()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public void SetModel(NewCampaignVm vm)
    {
        _vm = vm;
        if (IsNodeReady()) Rebuild();
    }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Vignette, 1.15f));
        _rotate = new Timer { WaitTime = 5.5, Autostart = true };
        _rotate.Timeout += RotateExamples;
        AddChild(_rotate);
        if (_vm != null) Rebuild();
    }

    Control? _rootFrame;

    void Rebuild()
    {
        var vm = _vm!;
        _rootFrame?.QueueFree();
        var d = vm.Defaults;
        _language = d.Language; _length = d.Length; _challenge = d.Challenge; _mode = d.ProtagonistMode;
        _species = d.Species; _class = d.Class; _background = d.Background;

        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        _rootFrame = center;
        var frame = new Frame(FrameStyle.Glass, 0, 0) { CustomMinimumSize = new Vector2(1260, 800) };
        center.AddChild(frame);
        var h = UiKit.HBox(0);
        frame.AddChild(h);

        // rail
        var railBox = UiKit.VBox(UiTheme.S4);
        railBox.AddChild(UiKit.Caps(Loc.T("shell.new.caption")));
        var railTitle = UiKit.Label(Loc.T("shell.new.title"), TextStyle.H2, UiTheme.BrassBright, true);
        railBox.AddChild(railTitle);
        railBox.AddChild(new Divider());
        railBox.AddChild(UiKit.Spacer(4, false));
        _rail = new StepRail(new[] { Loc.T("shell.new.step.premise"), Loc.T("shell.new.step.protagonist"), Loc.T("shell.new.step.review") });
        railBox.AddChild(_rail);
        railBox.AddChild(UiKit.Spacer());
        var note = UiKit.Label(Loc.T("shell.new.rail_note"), TextStyle.Small, UiTheme.TextFaint, true);
        railBox.AddChild(note);
        var railPanel = new PanelContainer { CustomMinimumSize = new Vector2(280, 0) };
        var rsb = UiTheme.Box(UiTheme.Night0.A(0.55f), UiTheme.BrassDeep, 0, 0, 30, 30);
        rsb.BorderWidthRight = 1;
        railPanel.AddThemeStyleboxOverride("panel", rsb);
        railPanel.AddChild(railBox);
        h.AddChild(railPanel);

        // content
        var content = UiKit.VBox(UiTheme.S4);
        h.AddChild(UiKit.Margin(content, 40, 32, 40, 26).Expand(true, true));
        _stepCaption = UiKit.Caps("");
        content.AddChild(_stepCaption);
        var pages = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        content.AddChild(pages);
        _pages[0] = BuildPremise(vm); _pages[1] = BuildProtagonist(vm); _pages[2] = BuildReview();
        foreach (var p in _pages) { p.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); pages.AddChild(p); }

        content.AddChild(new Divider(UiTheme.BrassDeep, false));
        var cancel = UiKit.Button(Loc.T("shell.common.cancel"), ButtonStyle.Ghost, "", () => Cancelled?.Invoke());
        _back = UiKit.Button(Loc.T("shell.common.back"), ButtonStyle.Normal, "chevron_left", () => GoToStep(_step - 1));
        _next = UiKit.Button("", ButtonStyle.Primary, "", () => { if (_step == 2) Submit(); else GoToStep(_step + 1); });
        _next.IconAlignment = HorizontalAlignment.Right;
        var hint = UiKit.HBox(6, UiKit.Key("Ctrl"), UiKit.Key("Enter"), UiKit.Label(Loc.T("shell.hint.next"), TextStyle.Small, UiTheme.TextFaint));
        content.AddChild(UiKit.HBox(UiTheme.S3, cancel, UiKit.Spacer(), hint, UiKit.Spacer(8, false), _back, _next));

        RotateExamples();
        RefreshGuided();
        GoToStep(_step, false);
    }

    // ── Step 1: premise ────────────────────────────────────────────────────────────────────────────────────
    Control BuildPremise(NewCampaignVm vm)
    {
        var d = vm.Defaults;
        var v = UiKit.VBox(UiTheme.S3);
        v.AddChild(UiKit.Label(Loc.T("shell.new.premise.question"), TextStyle.H1));
        v.AddChild(UiKit.Label(Loc.T("shell.new.premise.help"), TextStyle.Dim, null, true));
        _premise = new TextEdit { Text = d.Premise, CustomMinimumSize = new Vector2(0, 150), WrapMode = TextEdit.LineWrappingMode.Boundary, SizeFlagsHorizontal = SizeFlags.ExpandFill, ContextMenuEnabled = false };
        _premise.AddThemeFontOverride("font", UiTheme.Narration());
        _premise.AddThemeFontSizeOverride("font_size", 21);
        _premise.AddThemeColorOverride("font_placeholder_color", UiTheme.TextFaint);
        v.AddChild(_premise);

        _surprise = new CheckButton { Text = Loc.T("shell.new.premise.surprise"), ButtonPressed = d.SurpriseMe, FocusMode = FocusModeEnum.All };
        _surprise.AddThemeFontOverride("font", UiTheme.Display(600, 1));
        _surprise.AddThemeFontSizeOverride("font_size", 15);
        _surpriseNote = UiKit.Label(Loc.T("shell.new.premise.surprise_note"), TextStyle.Small, UiTheme.TextDim);
        _surprise.Toggled += on => { ApplySurprise(); UiServices.PlaySound("ui.click"); };
        v.AddChild(UiKit.HBox(UiTheme.S3, UiKit.Icon("d20", 22, UiTheme.Brass), _surprise, _surpriseNote));
        v.AddChild(UiKit.Spacer(4, false));

        v.AddChild(Shell.Section(Loc.T("shell.new.premise.tone")));
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 8); flow.AddThemeConstantOverride("v_separation", 8);
        _toneChips.Clear();
        foreach (var t in vm.Tones)
        {
            var chip = Shell.ToggleChip(t.Name, d.Tones.Contains(t.Id), t.Icon == "dot" ? "" : t.Icon);
            if (t.Pitch != "") UiKit.Tip(chip, new Tip(t.Name, UiKit.Esc(t.Pitch)));
            _toneChips[t.Id] = chip;
            flow.AddChild(chip);
        }
        v.AddChild(flow);
        v.AddChild(UiKit.Label(Loc.T("shell.new.premise.tone_note"), TextStyle.Small, UiTheme.TextFaint));
        v.AddChild(UiKit.Spacer(4, false));

        var prefs = UiKit.HBox(UiTheme.S6);
        Control Pref(string caption, SegmentedChoice seg) => UiKit.VBox(8, UiKit.Caps(caption), seg);
        var lang = new SegmentedChoice(new[] { ("en", "English"), ("es", "Español") }, _language);
        lang.Changed += id => _language = id;
        var len = new SegmentedChoice(vm.Lengths.Select(o => (o.Id, o.Name)), _length);
        len.Changed += id => _length = id;
        var ch = new SegmentedChoice(vm.Challenges.Select(o => (o.Id, o.Name)), _challenge);
        ch.Changed += id => _challenge = id;
        foreach (var o in vm.Lengths) if (o.Pitch != "" && len.ButtonOf(o.Id) is { } b) UiKit.Tip(b, new Tip(o.Name, UiKit.Esc(o.Pitch)));
        foreach (var o in vm.Challenges) if (o.Pitch != "" && ch.ButtonOf(o.Id) is { } b) UiKit.Tip(b, new Tip(o.Name, UiKit.Esc(o.Pitch)));
        prefs.AddChild(Pref(Loc.T("shell.new.premise.language"), lang));
        prefs.AddChild(Pref(Loc.T("shell.new.premise.length"), len));
        prefs.AddChild(Pref(Loc.T("shell.new.premise.challenge"), ch));
        v.AddChild(prefs);
        ApplySurprise();
        return v;
    }

    void ApplySurprise()
    {
        bool on = _surprise.ButtonPressed;
        _premise.Editable = !on;
        _premise.Modulate = on ? new Color(1, 1, 1, 0.45f) : Colors.White;
        _surpriseNote.AddThemeColorOverride("font_color", on ? UiTheme.BrassBright : UiTheme.TextDim);
    }

    // ── Step 2: protagonist ────────────────────────────────────────────────────────────────────────────────
    Control BuildProtagonist(NewCampaignVm vm)
    {
        var d = vm.Defaults;
        var v = UiKit.VBox(UiTheme.S3);
        v.AddChild(UiKit.Label(Loc.T("shell.new.hero.question"), TextStyle.H1));
        var mode = new SegmentedChoice(new[] { ("describe", Loc.T("shell.new.hero.mode_describe")), ("guided", Loc.T("shell.new.hero.mode_guided")) }, _mode, false, 230);
        mode.Changed += id => { _mode = id; _describePanel.Visible = id == "describe"; _guidedPanel.Visible = id == "guided"; };
        v.AddChild(mode);
        v.AddChild(UiKit.Spacer(2, false));

        // describe
        var dv = UiKit.VBox(UiTheme.S3);
        dv.AddChild(UiKit.Label(Loc.T("shell.new.hero.describe_help"), TextStyle.Dim, null, true));
        _description = new TextEdit { Text = d.Description, CustomMinimumSize = new Vector2(0, 220), WrapMode = TextEdit.LineWrappingMode.Boundary, ContextMenuEnabled = false };
        _description.AddThemeFontOverride("font", UiTheme.Narration());
        _description.AddThemeFontSizeOverride("font_size", 21);
        dv.AddChild(_description);
        _nameDescribe = new LineEdit { Text = d.Name, PlaceholderText = Loc.T("shell.new.hero.name_placeholder"), CustomMinimumSize = new Vector2(320, 0) };
        _nameDescribe.TextChanged += t => { if (_nameGuided.Text != t) _nameGuided.Text = t; };
        dv.AddChild(UiKit.HBox(UiTheme.S3, UiKit.Caps(Loc.T("shell.new.hero.name")), _nameDescribe, UiKit.Label(Loc.T("shell.new.hero.name_optional"), TextStyle.Small, UiTheme.TextFaint)));
        dv.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Icon("info", 16, UiTheme.TextFaint), UiKit.Label(Loc.T("shell.new.hero.describe_note"), TextStyle.Small, UiTheme.TextFaint, true)));
        _describePanel = dv;
        v.AddChild(dv);

        // guided
        var gh = UiKit.HBox(UiTheme.S5);
        var rows = UiKit.VBox(6);
        rows.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Label Row(string caption, IReadOnlyList<OptionVm> options, string selected, Action<string> pick, bool icons, Dictionary<string, Button>? cards = null)
        {
            rows.AddChild(Shell.Section(caption));
            var group = new ButtonGroup();
            // five to a line: the lists grow, the panel does not
            var hb = new GridContainer { Columns = 5, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            hb.AddThemeConstantOverride("h_separation", 6); hb.AddThemeConstantOverride("v_separation", 6);
            foreach (var o in options)
            {
                var card = Shell.OptionChip(o.Name, icons ? o.Icon : "", group, o.Id == selected);
                card.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                card.Pressed += () => { UiServices.PlaySound("ui.click"); pick(o.Id); };
                hb.AddChild(card);
                cards?.Add(o.Id, card);
            }
            rows.AddChild(hb);
            var pitch = UiKit.Label("", TextStyle.Body, UiTheme.TextDim, true);
            pitch.AddThemeFontOverride("font", UiTheme.BodyItalic());
            pitch.CustomMinimumSize = new Vector2(0, 26);
            rows.AddChild(pitch);
            return pitch;
        }
        var backgrounds = new Dictionary<string, Button>();
        _speciesPitch = Row(Loc.T("shell.new.hero.species"), vm.Species, _species, id => { _species = id; _lineage = ""; RefreshGuided(); }, false);
        _lineages = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _lineages.AddThemeConstantOverride("h_separation", 6); _lineages.AddThemeConstantOverride("v_separation", 6);
        rows.AddChild(_lineages);
        _classPitch = Row(Loc.T("shell.new.hero.class"), vm.Classes, _class, id => { _class = id;
            // the background that suits the class, until the player chooses one
            if (!_backgroundChosen && vm.AbilitiesByClass.TryGetValue(id, out var ab) && backgrounds.TryGetValue(ab.Background, out var suits)) { _background = ab.Background; suits.ButtonPressed = true; }
            RefreshGuided();
        }, true);
        _backgroundPitch = Row(Loc.T("shell.new.hero.background"), vm.Backgrounds, _background, id => { _background = id; _backgroundChosen = true; RefreshGuided(); }, false, backgrounds);
        gh.AddChild(rows);

        var side = new Frame(FrameStyle.Inset, 18, 16) { CustomMinimumSize = new Vector2(268, 0) };
        var sv = UiKit.VBox(UiTheme.S2);
        side.AddChild(sv);
        _portrait = new PortraitFrame(132, _previewTex, "?") { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, RingWidth = 2.5f, Glow = UiTheme.Brass.A(0.6f) };
        sv.AddChild(_portrait);
        _identity = UiKit.Label("", TextStyle.H3, UiTheme.BrassBright); _identity.HorizontalAlignment = HorizontalAlignment.Center;
        _identity.AddThemeFontSizeOverride("font_size", 14);
        sv.AddChild(_identity);
        _nameGuided = new LineEdit { Text = d.Name, PlaceholderText = Loc.T("shell.new.hero.name_placeholder"), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _nameGuided.TextChanged += t => { if (_nameDescribe.Text != t) _nameDescribe.Text = t; };
        var suggest = UiKit.IconButton("d20", 36, ButtonStyle.Normal, SuggestName, new Tip(Loc.T("shell.new.hero.suggest"), UiKit.Esc(Loc.T("shell.new.hero.suggest_tip"))));
        sv.AddChild(UiKit.HBox(6, _nameGuided, suggest));
        sv.AddChild(UiKit.Spacer(2, false));
        sv.AddChild(UiKit.Caps(Loc.T("shell.new.hero.abilities"), null, true));
        _abilities = new GridContainer { Columns = 3 };
        _abilities.AddThemeConstantOverride("h_separation", 6); _abilities.AddThemeConstantOverride("v_separation", 6);
        sv.AddChild(_abilities);
        _classFacts = UiKit.Label("", TextStyle.Small, UiTheme.TextDim, true);
        sv.AddChild(_classFacts);
        gh.AddChild(side);
        _guidedPanel = gh;
        v.AddChild(gh);

        _describePanel.Visible = _mode == "describe"; _guidedPanel.Visible = _mode == "guided";
        return v;
    }

    void SuggestName()
    {
        var names = _vm?.NameSuggestions;
        if (names == null || names.Count == 0) return;
        _nameGuided.Text = names[_nameIndex++ % names.Count];
        _nameDescribe.Text = _nameGuided.Text;
        Motion.Pop(_nameGuided, 1.04f, Motion.Normal);
        RefreshGuided(false);
    }

    /// <summary>The kinds within a species (a dragonborn's dragon, a goliath's giant), as small chips under the species row.</summary>
    void FillLineages(OptionVm? species)
    {
        _lineagesOf = _species;
        foreach (var c in _lineages.GetChildren()) { _lineages.RemoveChild(c); c.QueueFree(); }
        var kinds = species?.Variants;
        _lineages.Visible = kinds is { Count: > 0 };
        if (kinds is not { Count: > 0 }) { _lineage = ""; return; }
        if (kinds.All(k => k.Id != _lineage)) _lineage = kinds[0].Id;
        var group = new ButtonGroup();
        foreach (var k in kinds)
        {
            var chip = Shell.OptionChip(k.Name, "", group, k.Id == _lineage, 26);
            chip.Pressed += () => { UiServices.PlaySound("ui.click"); _lineage = k.Id; RefreshGuided(); };
            _lineages.AddChild(chip);
        }
    }

    void RefreshGuided(bool requestPortrait = true)
    {
        var vm = _vm;
        if (vm == null || _abilities == null) return;
        OptionVm? Find(IReadOnlyList<OptionVm> list, string id) => list.FirstOrDefault(o => o.Id == id);
        var sp = Find(vm.Species, _species); var cl = Find(vm.Classes, _class); var bg = Find(vm.Backgrounds, _background);
        if (_lineagesOf != _species) FillLineages(sp);
        var lin = sp?.Variants?.FirstOrDefault(o => o.Id == _lineage);
        _speciesPitch.Text = sp == null ? "" : lin != null ? lin.Pitch : sp.Pitch + (sp.Detail != "" ? "  ·  " + sp.Detail : "");
        _classPitch.Text = cl == null ? "" : cl.Pitch;
        _backgroundPitch.Text = bg == null ? "" : bg.Pitch + (bg.Detail != "" ? "  ·  " + bg.Detail : "");
        _identity.Text = (Loc.Language == "es" ? $"{cl?.Name} {sp?.Name}" : $"{sp?.Name} {cl?.Name}").Trim().ToUpperInvariant() + (bg != null ? "\n" + bg.Name.ToUpperInvariant() : "");
        foreach (var c in _abilities.GetChildren()) { _abilities.RemoveChild(c); c.QueueFree(); }
        if (vm.AbilitiesByClass.TryGetValue(_class, out var ab))
        {
            string[] names = { "str", "dex", "con", "int", "wis", "cha" };
            int best = ab.Scores.Max();
            for (int i = 0; i < 6 && i < ab.Scores.Count; i++)
            {
                int score = ab.Scores[i], mod = (int)Math.Floor((score - 10) / 2.0);
                bool top = score == best;
                var box = new PanelContainer { CustomMinimumSize = new Vector2(72, 0) };
                box.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night2.A(0.9f), top ? UiTheme.Brass : UiTheme.BrassDeep, 1, 3, 4, 4));
                var cap = UiKit.Caps(Loc.T("shell.ability." + names[i]), top ? UiTheme.BrassBright : UiTheme.TextDim); cap.HorizontalAlignment = HorizontalAlignment.Center;
                cap.AddThemeFontSizeOverride("font_size", 10);
                var val = UiKit.Label(UiKit.Signed(mod), TextStyle.Number, top ? UiTheme.BrassBright : UiTheme.Text); val.HorizontalAlignment = HorizontalAlignment.Center;
                val.AddThemeFontSizeOverride("font_size", 19);
                var sc = UiKit.Label(score.ToString(), TextStyle.Tiny, UiTheme.TextFaint); sc.HorizontalAlignment = HorizontalAlignment.Center;
                box.AddChild(UiKit.VBox(-3, cap, val, sc));
                _abilities.AddChild(box);
            }
            _classFacts.Text = Loc.T("shell.new.hero.class_facts", ab.HitDie, ab.Saves);
        }
        if (requestPortrait) PortraitPreviewRequested?.Invoke(new ProtagonistSpecVm(_species, _class, _background, _nameGuided.Text, _lineage));
    }

    /// <summary>Show a rendered portrait for the current guided pick (null → placeholder initial).</summary>
    public void SetPortraitPreview(Texture2D? texture)
    {
        _previewTex = texture;
        if (_portrait != null) { _portrait.Texture = texture; Motion.FadeIn(_portrait, Motion.Normal); }
    }

    // ── Step 3: review ─────────────────────────────────────────────────────────────────────────────────────
    Control BuildReview()
    {
        var v = UiKit.VBox(UiTheme.S3);
        v.AddChild(UiKit.Label(Loc.T("shell.new.review.title"), TextStyle.H1));
        v.AddChild(UiKit.Label(Loc.T("shell.new.review.help"), TextStyle.Dim, null, true));
        var parch = new Frame(FrameStyle.Parchment, 34, 26) { SizeFlagsVertical = SizeFlags.ExpandFill };
        _review = UiKit.VBox(UiTheme.S3);
        parch.AddChild(_review);
        v.AddChild(parch);
        return v;
    }

    void FillReview()
    {
        var vm = _vm!; var r = CurrentRequest;
        foreach (var c in _review.GetChildren()) { _review.RemoveChild(c); c.QueueFree(); }
        _review.AddChild(Shell.Section(Loc.T("shell.new.review.story"), true));
        string premise = r.SurpriseMe || r.Premise.Trim() == "" ? Loc.T("shell.new.review.surprise") : "“" + r.Premise.Trim() + "”";
        var pl = UiKit.Label(premise, TextStyle.InkNarration, null, true);
        pl.MaxLinesVisible = 4; pl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _review.AddChild(pl);
        var chips = new HFlowContainer();
        chips.AddThemeConstantOverride("h_separation", 6); chips.AddThemeConstantOverride("v_separation", 6);
        foreach (var t in r.Tones) chips.AddChild(UiKit.Chip(vm.Tones.FirstOrDefault(o => o.Id == t)?.Name ?? t, "", null, true, true));
        chips.AddChild(UiKit.Chip(r.Language == "es" ? "Español" : "English", "globe", null, false, true));
        chips.AddChild(UiKit.Chip(vm.Lengths.FirstOrDefault(o => o.Id == r.Length)?.Name ?? r.Length, "clock", null, false, true));
        chips.AddChild(UiKit.Chip(vm.Challenges.FirstOrDefault(o => o.Id == r.Challenge)?.Name ?? r.Challenge, "danger", null, false, true));
        _review.AddChild(chips);
        _review.AddChild(UiKit.Spacer(4, false));
        _review.AddChild(Shell.Section(Loc.T("shell.new.review.hero"), true));
        var hero = UiKit.HBox(UiTheme.S4);
        string name = r.Name.Trim() == "" ? Loc.T("shell.new.review.unnamed") : r.Name.Trim();
        hero.AddChild(new PortraitFrame(84, r.ProtagonistMode == "guided" ? _previewTex : null, name) { Ring = UiTheme.InkSoft, FallbackTint = UiTheme.ParchmentDeep.Darkened(0.35f) });
        var hv = UiKit.VBox(2);
        hv.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        hv.AddChild(UiKit.Label(name, TextStyle.InkH2));
        if (r.ProtagonistMode == "guided")
        {
            string N(IReadOnlyList<OptionVm> l, string id) => l.FirstOrDefault(o => o.Id == id)?.Name ?? id;
            hv.AddChild(UiKit.Label($"{N(vm.Species, r.Species)} {N(vm.Classes, r.Class)}  ·  {N(vm.Backgrounds, r.Background)}  ·  {Loc.T("shell.new.review.level1")}".ToUpperInvariant(), TextStyle.InkCaps));
            hv.AddChild(UiKit.Label(vm.Classes.FirstOrDefault(o => o.Id == r.Class)?.Pitch ?? "", TextStyle.Ink, null, true));
        }
        else
        {
            var dl = UiKit.Label(r.Description.Trim() == "" ? Loc.T("shell.new.review.no_description") : "“" + r.Description.Trim() + "”", TextStyle.InkNarration, null, true);
            dl.AddThemeFontSizeOverride("font_size", 18); dl.MaxLinesVisible = 3; dl.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            hv.AddChild(dl);
        }
        hero.AddChild(hv);
        _review.AddChild(hero);
        _review.AddChild(UiKit.Spacer());
        _review.AddChild(new Divider(UiTheme.InkFaint));
        var seal = UiKit.HBox(UiTheme.S3, UiKit.Icon("sealed", 22, UiTheme.InkSoft), UiKit.Label(Loc.T("shell.new.review.sealed_note"), TextStyle.InkDim, null, true));
        _review.AddChild(seal);
        _review.AddChild(UiKit.HBox(UiTheme.S3, UiKit.Icon("clock", 22, UiTheme.InkSoft), UiKit.Label(Loc.T("shell.new.review.time_note"), TextStyle.InkDim, null, true)));
    }

    // ── Flow ───────────────────────────────────────────────────────────────────────────────────────────────
    public int Step => _step;

    public NewCampaignRequestVm CurrentRequest => new(
        _premise.Text, _surprise.ButtonPressed, _language, _toneChips.Where(kv => kv.Value.ButtonPressed).Select(kv => kv.Key).ToList(), _length, _challenge,
        _mode, _description.Text, _species, _class, _background, _nameGuided.Text, _lineage);

    public void GoToStep(int step, bool animate = true)
    {
        if (step < 0) { Cancelled?.Invoke(); return; }
        _step = Math.Clamp(step, 0, 2);
        if (_rail == null) return;
        _rail.Current = _step;
        for (int i = 0; i < 3; i++) _pages[i].Visible = i == _step;
        if (_step == 2) FillReview();
        if (animate) Motion.FadeIn(_pages[_step], Motion.Normal);
        _stepCaption.Text = Loc.T("shell.new.step_of", _step + 1, 3).ToUpperInvariant();
        _back.Visible = _step > 0;
        _next.Text = Loc.T(_step == 2 ? "shell.new.forge" : "shell.common.next");
        _next.Icon = Icons.Get(_step == 2 ? "ember" : "chevron_right");
        _next.AddThemeConstantOverride("icon_max_width", 18);
        Control focus = _step switch { 0 => _premise.Editable ? _premise : _surprise, 1 => _mode == "describe" ? _description : _nameGuided, _ => _next };
        Shell.FocusSoon(focus);
    }

    void Submit()
    {
        UiServices.PlaySound("ui.confirm");
        Submitted?.Invoke(CurrentRequest);
    }

    void RotateExamples()
    {
        var vm = _vm;
        if (vm == null || _premise == null) return;
        if (vm.PremiseExamples.Count > 0) _premise.PlaceholderText = vm.PremiseExamples[_example % vm.PremiseExamples.Count];
        if (vm.ProtagonistExamples.Count > 0) _description.PlaceholderText = vm.ProtagonistExamples[_example % vm.ProtagonistExamples.Count];
        _example++;
    }

    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree()) return;
        if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode is Key.Enter or Key.KpEnter && (k.CtrlPressed || k.MetaPressed))
            {
                GetViewport().SetInputAsHandled();
                if (_step == 2) Submit(); else GoToStep(_step + 1);
            }
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Shell.IsBack(e)) { GetViewport().SetInputAsHandled(); GoToStep(_step - 1); }
    }
}
