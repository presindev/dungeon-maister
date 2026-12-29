using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The campaign ledger: a book-like window with a spine of tabs, a list on the left page and a parchment reading
/// page on the right. Nine tabs (story, threads, clues, people, places, clocks, promises, rulings, rules inspector), all
/// rendered from a <see cref="JournalVm"/>. The panel is 1040×760 and positions nothing itself: the host anchors it
/// (top-centre keeps the composer strip free).
/// Keys (ignored while a text field that is not the journal's own has focus): Esc closes, Ctrl/Cmd+1…9 or
/// Tab/Shift+Tab switch tabs, Up/Down move in the list, Ctrl/Cmd+F jumps to the rules search.
/// </summary>
public partial class JournalPanel : Control
{
    public event Action? Closed;
    public event Action<JournalTab>? TabChanged;
    /// <summary>The player toggled the HUD pin of a thread (the host updates the model).</summary>
    public event Action<string>? ThreadPinned;
    public event Action<string>? PersonSelected;
    /// <summary>Text of the rules search changed; the host may answer with a new model (the panel also filters locally).</summary>
    public event Action<string>? RuleSearchChanged;
    /// <summary>"Ask the DM about this": the host puts the text in the composer as a draft. Not a dialogue choice.</summary>
    public event Action<string>? AskDmAbout;

    static readonly (JournalTab Tab, string Icon)[] TabDefs =
    {
        (JournalTab.Story, "story"), (JournalTab.Threads, "thread"), (JournalTab.Clues, "search"), (JournalTab.People, "people"), (JournalTab.Places, "place"),
        (JournalTab.Clocks, "clock"), (JournalTab.Promises, "promise"), (JournalTab.Rulings, "ruling"), (JournalTab.Rules, "rule"),
    };

    JournalVm? _vm;
    JournalTab _tab = JournalTab.Story;
    readonly Dictionary<JournalTab, string> _selected = new();
    readonly Dictionary<JournalTab, Button> _tabButtons = new();
    readonly List<JournalRow> _rows = new();
    string _ruleQuery = "";

    Label _campaign = null!, _date = null!, _listTitle = null!, _listCount = null!;
    VBoxContainer _list = null!, _detail = null!;
    ScrollContainer _listScroll = null!, _detailScroll = null!;
    LineEdit _search = null!;
    Control _searchRow = null!;

    public JournalTab Tab => _tab;
    public const float PanelWidth = 1040, PanelHeight = 760;

    public JournalPanel()
    {
        CustomMinimumSize = new Vector2(PanelWidth, PanelHeight);
        Size = CustomMinimumSize;
        MouseFilter = MouseFilterEnum.Stop;
        Build();
    }

    // ── Public API ─────────────────────────────────────────────────────────────────────────────────────────
    public void SetModel(JournalVm vm)
    {
        _vm = vm;
        _campaign.Text = vm.CampaignTitle;
        _date.Text = vm.DateLine.ToUpperInvariant();
        if (vm.Rules.Query != "" && _ruleQuery == "") { _ruleQuery = vm.Rules.Query; _search.Text = _ruleQuery; }
        if (vm.Rules.SelectedRef != "" && !_selected.ContainsKey(JournalTab.Rules)) _selected[JournalTab.Rules] = vm.Rules.SelectedRef;
        Refresh();
    }

    /// <summary>Show the panel on a tab (optionally selecting an entry id).</summary>
    public void Open(JournalTab tab, string selectId = "")
    {
        bool wasHidden = !Visible;
        if (selectId != "") _selected[tab] = selectId;
        bool changed = tab != _tab;
        _tab = tab;
        Refresh();
        if (wasHidden) { Motion.FadeIn(this, Motion.Normal); UiServices.PlaySound("journal.open"); }
        else if (changed) UiServices.PlaySound("journal.page");
        if (changed) TabChanged?.Invoke(tab);
    }

    /// <summary>Open the rules inspector on a rule card (from any widget's RuleRequested event).</summary>
    public void ShowRule(string ruleRef)
    {
        _ruleQuery = ""; _search.Text = "";
        Open(JournalTab.Rules, ruleRef);
    }

    public void Close()
    {
        UiServices.PlaySound("journal.close");
        Motion.FadeOut(this, Motion.Fast);
        Closed?.Invoke();
    }

    /// <summary>Select a list entry of the current tab by id.</summary>
    public void Select(string id)
    {
        _selected[_tab] = id;
        foreach (var r in _rows) r.Selected = r.Id == id;
        BuildDetail();
        if (_tab == JournalTab.People) PersonSelected?.Invoke(id);
    }

    /// <summary>Portraits finished rendering: draw the page again with them.</summary>
    public void PortraitsReady() { if (_tab is JournalTab.People or JournalTab.Threads or JournalTab.Promises) Refresh(); }

    public void FocusSearch()
    {
        if (_tab != JournalTab.Rules) Open(JournalTab.Rules);
        _search.GrabFocus();
        _search.SelectAll();
    }

    // ── Construction ───────────────────────────────────────────────────────────────────────────────────────
    void Build()
    {
        var frame = new Frame(FrameStyle.Glass, 22, 16);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(frame);
        var root = UiKit.VBox(UiTheme.S3);
        frame.AddChild(root);

        _campaign = UiKit.Label("", TextStyle.Dim);
        _campaign.AddThemeFontOverride("font", UiTheme.BodyItalic());
        _date = UiKit.Label("", TextStyle.CapsDim);
        var close = UiKit.IconButton("close", 30, ButtonStyle.Ghost, Close, new Tip(Loc.T("journal.close"), "", "Esc"));
        var title = UiKit.Label(Loc.T("journal.title").ToUpperInvariant(), TextStyle.H3, UiTheme.BrassBright);
        var head = UiKit.HBox(UiTheme.S3, UiKit.Icon("journal", 20, UiTheme.Brass), title, Dot(), _campaign, UiKit.Spacer(), _date, UiKit.Key("Esc"), close);
        root.AddChild(head);
        root.AddChild(new Divider());

        var body = UiKit.HBox(14).Expand(true, true);
        root.AddChild(body);

        // spine
        var spine = UiKit.VBox(2).MinSize(172, 0);
        int n = 1;
        foreach (var (tab, icon) in TabDefs)
        {
            var b = SpineButton(Loc.T("journal.tab." + tab.ToString().ToLowerInvariant()), icon, n++);
            var t = tab;
            b.Pressed += () => Open(t);
            _tabButtons[tab] = b;
            spine.AddChild(b);
        }
        spine.AddChild(UiKit.Spacer());
        var hint = UiKit.HBox(6, UiKit.Key("Tab"), UiKit.Label(Loc.T("journal.hint.tabs"), TextStyle.Tiny, UiTheme.TextFaint));
        spine.AddChild(hint);
        body.AddChild(spine);

        // list page
        var listFrame = new Frame(FrameStyle.Inset, 0, 0).MinSize(306, 0);
        var lv = UiKit.VBox(0);
        listFrame.AddChild(lv);
        _listTitle = UiKit.Label("", TextStyle.Caps);
        _listCount = UiKit.Label("", TextStyle.CapsDim);
        lv.AddChild(UiKit.Margin(UiKit.HBox(6, _listTitle, UiKit.Spacer(), _listCount), 14, 11, 14, 8));
        _search = new LineEdit { PlaceholderText = Loc.T("journal.rules.search"), ClearButtonEnabled = true, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _search.AddThemeFontSizeOverride("font_size", 15);
        _search.TextChanged += t => { _ruleQuery = t; RuleSearchChanged?.Invoke(t); BuildList(); BuildDetail(); };
        _search.TextSubmitted += _ => { if (_rows.Count > 0) _rows[0].GrabFocus(); };
        _searchRow = UiKit.Margin(UiKit.HBox(8, UiKit.Icon("search", 16, UiTheme.BrassDim), _search), 12, 0, 12, 8);
        lv.AddChild(_searchRow);
        lv.AddChild(new ColorRect { Color = UiTheme.BrassDeep, CustomMinimumSize = new Vector2(0, 1), MouseFilter = MouseFilterEnum.Ignore });
        _list = UiKit.VBox(0);
        _listScroll = UiKit.Scroll(_list);
        lv.AddChild(_listScroll);
        body.AddChild(listFrame);

        // reading page
        var page = new Frame(FrameStyle.Parchment, 30, 24, false).Expand(true, true);
        _detail = UiKit.VBox(UiTheme.S3);
        _detailScroll = UiKit.Scroll(UiKit.Margin(_detail, 0, 0, 10, 0));
        var bar = _detailScroll.GetVScrollBar();
        StyleBoxFlat Ink(Color c) { var g = new StyleBoxFlat { BgColor = c }; g.SetCornerRadiusAll(3); return g; }
        var track = Ink(UiTheme.Ink.A(0.08f)); track.ContentMarginLeft = 3; track.ContentMarginRight = 3;
        bar.AddThemeStyleboxOverride("scroll", track);
        bar.AddThemeStyleboxOverride("grabber", Ink(UiTheme.InkFaint.A(0.75f)));
        bar.AddThemeStyleboxOverride("grabber_highlight", Ink(UiTheme.InkSoft));
        bar.AddThemeStyleboxOverride("grabber_pressed", Ink(UiTheme.Ink));
        page.AddChild(_detailScroll);
        body.AddChild(page);
    }

    static Control Dot()
    {
        var l = UiKit.Label("·", TextStyle.Dim, UiTheme.BrassDim);
        return l;
    }

    static Button SpineButton(string text, string icon, int number)
    {
        var b = new Button
        {
            Text = text, ToggleMode = true, Icon = Icons.Get(icon), Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None,
            MouseDefaultCursorShape = CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, 40),
        };
        b.AddThemeConstantOverride("icon_max_width", 18);
        b.AddThemeConstantOverride("h_separation", 10);
        b.AddThemeFontOverride("font", UiTheme.Display(600, 1));
        b.AddThemeFontSizeOverride("font_size", 13);
        StyleBoxFlat Box(Color bg, Color edge)
        {
            var s = new StyleBoxFlat { BgColor = bg, BorderColor = edge, BorderWidthLeft = 3, ContentMarginLeft = 12, ContentMarginRight = 8, ContentMarginTop = 8, ContentMarginBottom = 8 };
            s.CornerRadiusTopRight = s.CornerRadiusBottomRight = 3;
            return s;
        }
        b.AddThemeStyleboxOverride("normal", Box(Colors.Transparent, Colors.Transparent));
        b.AddThemeStyleboxOverride("hover", Box(UiTheme.Night4.A(0.45f), UiTheme.BrassDim));
        b.AddThemeStyleboxOverride("pressed", Box(UiTheme.Brass.A(0.16f), UiTheme.BrassBright));
        b.AddThemeStyleboxOverride("hover_pressed", Box(UiTheme.Brass.A(0.2f), UiTheme.BrassBright));
        b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        b.AddThemeColorOverride("font_color", UiTheme.TextDim);
        b.AddThemeColorOverride("font_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("font_hover_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("icon_normal_color", UiTheme.TextDim);
        b.AddThemeColorOverride("icon_pressed_color", UiTheme.BrassBright);
        b.AddThemeColorOverride("icon_hover_pressed_color", UiTheme.BrassBright);
        b.Pressed += () => UiServices.PlaySound("ui.click");
        string mod = OS.GetName() == "macOS" ? "⌘" : "Ctrl+";
        UiKit.Tip(b, new Tip(text, "", mod + number));
        return b;
    }

    void Refresh()
    {
        foreach (var (tab, b) in _tabButtons) b.SetPressedNoSignal(tab == _tab);
        _searchRow.Visible = _tab == JournalTab.Rules;
        BuildList();
        BuildDetail();
    }

    // ── List page ──────────────────────────────────────────────────────────────────────────────────────────
    void BuildList()
    {
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        _rows.Clear();
        _listTitle.Text = Loc.T("journal.tab." + _tab.ToString().ToLowerInvariant()).ToUpperInvariant();
        _listCount.Text = "";
        if (_vm == null) return;
        switch (_tab)
        {
            case JournalTab.Story:
                AddRow(new JournalRow("recap", new TimelineNode(true, true, false), Loc.T("journal.story.recap"), Loc.T("journal.story.recap_sub")));
                for (int i = 0; i < _vm.Story.Scenes.Count; i++)
                {
                    var s = _vm.Story.Scenes[i];
                    AddRow(new JournalRow(s.Id, new TimelineNode(false, false, i == _vm.Story.Scenes.Count - 1), s.Title, Joined(s.When, s.Place)));
                }
                _listCount.Text = _vm.Story.Scenes.Count.ToString();
                break;
            case JournalTab.Threads:
                foreach (var grp in new[] { "open", "question", "resolved", "failed" })
                {
                    var items = _vm.Threads.Where(t => t.Status == grp).OrderByDescending(t => t.Pinned).ToList();
                    if (items.Count == 0) continue;
                    Group(Loc.T("journal.threads." + grp), items.Count);
                    foreach (var t in items)
                    {
                        var (icon, col) = grp switch { "resolved" => ("check", UiTheme.Verdigris), "failed" => ("close", UiTheme.Blood), "question" => ("eye", UiTheme.Steel), _ => ("thread", UiTheme.Brass) };
                        int done = t.Objectives.Count(o => o.State == "done");
                        Control? trail = t.Pinned ? UiKit.Tip(UiKit.Icon("star", 15, UiTheme.BrassBright), new Tip(Loc.T("journal.threads.pinned"))) : null;
                        AddRow(new JournalRow(t.Id, IconBadge(icon, col), t.Title, t.Objectives.Count > 0 && grp == "open" ? Loc.T("journal.threads.progress", done, t.Objectives.Count) : t.GivenBy != "" ? t.GivenBy : Cap(t.Where), trail, grp is "resolved" or "failed"));
                    }
                }
                _listCount.Text = _vm.Threads.Count(t => t.Status is "open" or "question").ToString();
                break;
            case JournalTab.Clues:
                var clues = _vm.Clues ?? Array.Empty<ClueVm>();
                foreach (bool explained in new[] { false, true })
                {
                    var items = clues.Where(c => c.Explained == explained).ToList();
                    if (items.Count == 0) continue;
                    Group(Loc.T(explained ? "journal.clues.explained" : "journal.clues.open"), items.Count);
                    foreach (var c in items)
                        AddRow(new JournalRow(c.Id, IconBadge(explained ? "check" : "search", explained ? UiTheme.Verdigris : UiTheme.Brass), c.Text, c.Where == "" ? c.When : $"{c.Where} · {c.When}", null, explained));
                }
                _listCount.Text = clues.Count.ToString();
                if (clues.Count == 0) _list.AddChild(UiKit.Margin(UiKit.Label(Loc.T("journal.clues.none"), TextStyle.Small, null, true), 14, 14, 14, 14));
                break;
            case JournalTab.People:
                foreach (var grp in new[] { true, false })
                {
                    var items = _vm.People.Where(p => p.Met == grp).ToList();
                    if (items.Count == 0) continue;
                    Group(Loc.T(grp ? "journal.people.met" : "journal.people.heard"), items.Count);
                    foreach (var p in items)
                    {
                        var pf = new PortraitFrame(42, p.Met ? UiServices.Portrait(p.PortraitKey) : null, p.Met ? p.Name : "?") { Ring = p.Met ? UiTheme.AttitudeColor(p.Attitude) : UiTheme.TextFaint, Dimmed = !p.Met, RingWidth = 1.5f };
                        Control? trail = p.Met ? AttitudeWord(p, false) : null;
                        AddRow(new JournalRow(p.Id, pf, p.Name, p.Role, trail, !p.Met));
                    }
                }
                _listCount.Text = _vm.People.Count(p => p.Met).ToString();
                break;
            case JournalTab.Places:
                foreach (var p in _vm.Places)
                {
                    Control? trail = p.Current ? UiKit.Chip(Loc.T("journal.places.here"), "", UiTheme.BrassBright, true) : null;
                    AddRow(new JournalRow(p.Id, IconBadge(p.Visited ? "place" : "eye", p.Current ? UiTheme.BrassBright : p.Visited ? UiTheme.Brass : UiTheme.TextFaint), Cap(p.Name), p.Visited ? p.Kind : Loc.T("journal.places.unvisited"), trail, !p.Visited));
                }
                _listCount.Text = _vm.Places.Count(p => p.Visited).ToString();
                break;
            case JournalTab.Clocks:
                foreach (var c in _vm.Clocks)
                {
                    var dial = new ClockDial(c.Segments, c.Filled, 40, ClockColor(c));
                    AddRow(new JournalRow(c.Id, dial, c.Label, c.Owner, CountLabel($"{c.Filled}/{c.Segments}", ClockColor(c))));
                }
                _listCount.Text = _vm.Clocks.Count.ToString();
                break;
            case JournalTab.Promises:
                foreach (var grp in new[] { "made", "kept", "broken" })
                {
                    var items = _vm.Promises.Where(p => p.Status == grp).ToList();
                    if (items.Count == 0) continue;
                    Group(Loc.T("journal.promises." + grp), items.Count);
                    foreach (var p in items)
                        AddRow(new JournalRow(p.Id, IconBadge(grp == "kept" ? "check" : grp == "broken" ? "close" : "promise", PromiseColor(grp)), p.Text, Loc.T("journal.promises.to", p.To) + (grp == "made" && p.Due != "" ? " · " + p.Due : ""), null, grp != "made"));
                }
                _listCount.Text = _vm.Promises.Count(p => p.Status == "made").ToString();
                break;
            case JournalTab.Rulings:
                foreach (var r in _vm.Rulings)
                    AddRow(new JournalRow(r.Id, IconBadge(r.Kind == "house" ? "ruling" : "rule", r.Kind == "house" ? UiTheme.Violet : UiTheme.Steel), r.Title, r.When, r.Dc > 0 ? CountLabel(Loc.T("journal.dc", r.Dc), UiTheme.TextDim) : null));
                _listCount.Text = _vm.Rulings.Count.ToString();
                break;
            case JournalTab.Rules:
                var hits = FilteredRules();
                foreach (var r in hits) AddRow(new JournalRow(r.Ref, IconBadge(RuleIcon(r.Category), UiTheme.Brass), r.Title, $"{r.Category} · {Loc.T("journal.page", r.Page)}"));
                _listCount.Text = hits.Count.ToString();
                if (hits.Count == 0) _list.AddChild(UiKit.Margin(UiKit.Label(Loc.T("journal.rules.none"), TextStyle.Small, null, true), 14, 14, 14, 14));
                break;
        }
        // keep a valid selection
        if (_rows.Count > 0)
        {
            if (!_selected.TryGetValue(_tab, out var sel) || _rows.All(r => r.Id != sel))
            {
                sel = _tab switch
                {
                    JournalTab.Threads => _vm.Threads.FirstOrDefault(t => t.Pinned)?.Id ?? _rows[0].Id,
                    JournalTab.Places => _vm.Places.FirstOrDefault(p => p.Current)?.Id ?? _rows[0].Id,
                    _ => _rows[0].Id,
                };
                _selected[_tab] = sel;
            }
            foreach (var r in _rows) r.Selected = r.Id == sel;
        }
    }

    List<RuleCardVm> FilteredRules()
    {
        if (_vm == null) return new();
        var q = _ruleQuery.Trim();
        if (q == "") return _vm.Rules.Results.ToList();
        var titled = _vm.Rules.Results.Where(r => r.Title.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        var rest = _vm.Rules.Results.Where(r => !titled.Contains(r) && (r.Category.Contains(q, StringComparison.OrdinalIgnoreCase) || r.Text.Contains(q, StringComparison.OrdinalIgnoreCase)));
        return titled.Concat(rest).ToList();
    }

    void AddRow(JournalRow row)
    {
        row.Pressed += () => { UiServices.PlaySound("ui.click"); Select(row.Id); };
        _rows.Add(row);
        _list.AddChild(row);
    }

    void Group(string title, int count)
    {
        var l = UiKit.Label($"{title.ToUpperInvariant()}  ·  {count}", TextStyle.CapsDim, UiTheme.TextFaint);
        l.AddThemeFontSizeOverride("font_size", 11);
        _list.AddChild(UiKit.Margin(l, 14, 12, 14, 4));
    }

    static Control IconBadge(string icon, Color col)
    {
        var p = new PanelContainer { CustomMinimumSize = new Vector2(34, 34), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        p.AddThemeStyleboxOverride("panel", UiTheme.Box(col.A(0.10f), col.A(0.55f), 1, 17, 0, 0));
        p.AddChild(UiKit.Icon(icon, 18, col));
        return p;
    }

    static Label CountLabel(string text, Color col)
    {
        var l = UiKit.Label(text, TextStyle.Number, col);
        l.AddThemeFontSizeOverride("font_size", 14);
        return l;
    }

    static Control AttitudeWord(PersonVm p, bool ink)
    {
        var col = UiTheme.AttitudeColor(p.Attitude);
        var l = UiKit.Label(p.AttitudeWord.ToUpperInvariant(), TextStyle.Caps, ink ? col.Darkened(0.45f) : col);
        l.AddThemeFontSizeOverride("font_size", 10);
        return l;
    }

    static Color ClockColor(ClockVm c) => c.Danger ? (c.Filled * 2 >= c.Segments ? UiTheme.Blood.Lightened(0.1f) : UiTheme.Ember) : UiTheme.Verdigris;
    static Color PromiseColor(string status) => status switch { "kept" => UiTheme.Verdigris, "broken" => UiTheme.Blood, _ => UiTheme.Brass };
    static string RuleIcon(string category) => category.ToLowerInvariant() switch
    {
        "condition" or "conditions" => "poisoned", "combat" => "attack", "action" or "actions" => "action", "spellcasting" or "spell" => "spell",
        "exploration" => "map", "social" => "influence", "d20 tests" or "checks" => "d20", "resting" => "rest", _ => "rule",
    };
    static string Joined(params string[] parts) => string.Join("  ·  ", parts.Where(p => p != ""));
    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    // ── Reading page ───────────────────────────────────────────────────────────────────────────────────────
    static readonly Color InkGreen = new("#2f6b52"), InkRed = new("#8a2d26"), InkBlue = new("#2f4f7a"), InkViolet = new("#59408a"), InkBrass = new("#7a5a1c");

    void BuildDetail()
    {
        foreach (var c in _detail.GetChildren()) { _detail.RemoveChild(c); c.QueueFree(); }
        _detailScroll.ScrollVertical = 0;
        if (_vm == null) return;
        _selected.TryGetValue(_tab, out var sel);
        sel ??= "";
        switch (_tab)
        {
            case JournalTab.Story: StoryDetail(sel); break;
            case JournalTab.Threads: if (_vm.Threads.FirstOrDefault(t => t.Id == sel) is { } th) ThreadDetail(th); break;
            case JournalTab.Clues: if (_vm.Clues?.FirstOrDefault(t => t.Id == sel) is { } clue) ClueDetail(clue); break;
            case JournalTab.People: if (_vm.People.FirstOrDefault(t => t.Id == sel) is { } pe) PersonDetail(pe); break;
            case JournalTab.Places: if (_vm.Places.FirstOrDefault(t => t.Id == sel) is { } pl) PlaceDetail(pl); break;
            case JournalTab.Clocks: if (_vm.Clocks.FirstOrDefault(t => t.Id == sel) is { } cl) ClockDetail(cl); break;
            case JournalTab.Promises: if (_vm.Promises.FirstOrDefault(t => t.Id == sel) is { } pr) PromiseDetail(pr); break;
            case JournalTab.Rulings: if (_vm.Rulings.FirstOrDefault(t => t.Id == sel) is { } ru) RulingDetail(ru); break;
            case JournalTab.Rules:
                if (FilteredRules().FirstOrDefault(t => t.Ref == sel) is { } card) RuleDetail(card);
                else Add(UiKit.Label(Loc.T("journal.rules.empty"), TextStyle.InkNarration, UiTheme.InkSoft, true));
                break;
        }
        if (!Motion.Reduced && IsInsideTree() && Visible) Motion.FadeIn(_detail, Motion.Fast);
    }

    T Add<T>(T c) where T : Control { _detail.AddChild(c); return c; }
    void Kicker(string text, Color? col = null) => Add(UiKit.Label(text.ToUpperInvariant(), TextStyle.InkCaps, col));
    void Title(string text) => Add(UiKit.Label(text, TextStyle.InkH2, null, true));
    void Rule() => Add(new Divider(UiTheme.InkFaint));
    void Section(string text)
    {
        Add(UiKit.Spacer(4, false));
        var l = UiKit.Label(text.ToUpperInvariant(), TextStyle.InkCaps);
        Add(UiKit.HBox(10, l, new Divider(UiTheme.InkFaint.A(0.7f), false)));
    }
    void Para(string text) => Add(UiKit.Label(text, TextStyle.Ink, null, true));
    void Prose(string text)
    {
        var r = UiKit.Rich(UiKit.Esc(text), 19, UiTheme.Ink, true);
        r.AddThemeConstantOverride("line_separation", 4);
        Add(r);
    }
    void Quote(string text) => Add(UiKit.Label(text, TextStyle.InkNarration, UiTheme.InkSoft, true));

    void Bullet(string text, string source = "", string icon = "", Color? iconColor = null, bool strike = false)
    {
        var mark = icon == "" ? (Control)new InkBullet() : UiKit.Icon(icon, 16, iconColor ?? UiTheme.InkSoft);
        mark.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        if (icon != "") mark.CustomMinimumSize = new Vector2(16, 22);
        var v = UiKit.VBox(0).Expand();
        var l = UiKit.Label(text, TextStyle.Ink, strike ? UiTheme.InkSoft.Lerp(UiTheme.InkFaint, 0.5f) : null, true);
        v.AddChild(l);
        if (source != "")
        {
            var s = UiKit.Label(source, TextStyle.InkDim, UiTheme.InkFaint, true);
            s.AddThemeFontOverride("font", UiTheme.BodyItalic());
            s.AddThemeFontSizeOverride("font_size", 13);
            v.AddChild(s);
        }
        Add(UiKit.HBox(10, mark, v));
    }

    void Field(string label, string value, Color? valueColor = null)
    {
        if (value == "") return;
        var k = UiKit.Label(label.ToUpperInvariant(), TextStyle.InkCaps, UiTheme.InkFaint).MinSize(150, 0);
        k.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        k.AddThemeFontSizeOverride("font_size", 11);
        var v = UiKit.Label(value, TextStyle.Ink, valueColor, true);
        Add(UiKit.HBox(10, k, v));
    }

    void AskDm(string topic)
    {
        Add(UiKit.Spacer(6, false));
        var b = UiKit.Button(Loc.T("journal.ask_dm"), ButtonStyle.Ink, "quill", () => AskDmAbout?.Invoke(topic));
        b.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        b.AddThemeFontSizeOverride("font_size", 12);
        UiKit.Tip(b, new Tip(Loc.T("journal.ask_dm"), Loc.T("journal.ask_dm.tip")));
        Add(b);
    }

    void StoryDetail(string sel)
    {
        var scene = _vm!.Story.Scenes.FirstOrDefault(s => s.Id == sel);
        if (scene == null)
        {
            Kicker(_vm.DateLine);
            Title(Loc.T("journal.story.recap"));
            Rule();
            foreach (var para in _vm.Story.Recap.Split("\n\n", StringSplitOptions.RemoveEmptyEntries)) Prose(para);
            AskDm(Loc.T("journal.ask.recap"));
            return;
        }
        Kicker(Joined(scene.When, scene.Place));
        Title(scene.Title);
        Rule();
        Prose(scene.Summary);
        if (scene.Highlights.Count > 0)
        {
            Section(Loc.T("journal.story.highlights"));
            foreach (var h in scene.Highlights) Bullet(h);
        }
        AskDm(Loc.T("journal.ask.scene", scene.Title));
    }

    void GiverLine(ThreadVm t)
    {
        var giver = UiKit.HBox(12);
        giver.AddChild(new PortraitFrame(44, UiServices.Portrait(t.GiverPortraitKey), t.GivenBy) { Ring = UiTheme.InkSoft, RingWidth = 1.5f });
        var gv = UiKit.VBox(0).Expand();
        gv.AddChild(UiKit.Label(Loc.T("journal.threads.given_by").ToUpperInvariant(), TextStyle.InkCaps, UiTheme.InkFaint));
        gv.AddChild(UiKit.Label(t.Where == "" ? t.GivenBy : $"{t.GivenBy} · {t.Where}", TextStyle.Ink, null, true));
        giver.AddChild(gv);
        Add(giver);
    }

    void ThreadDetail(ThreadVm t)
    {
        var (word, col) = t.Status switch { "resolved" => (Loc.T("journal.threads.one_resolved"), InkGreen), "failed" => (Loc.T("journal.threads.one_failed"), InkRed), "question" => (Loc.T("journal.threads.question"), InkBlue), _ => (Loc.T("journal.threads.one_open"), InkBrass) };
        var chips = UiKit.HBox(8, UiKit.Chip(word, t.Status == "open" ? "thread" : t.Status == "question" ? "eye" : t.Status == "resolved" ? "check" : "close", col, true, true));
        if (t.Pinned) chips.AddChild(UiKit.Chip(Loc.T("journal.threads.pinned"), "star", InkBrass, false, true));
        Add(chips);
        Title(t.Title);
        Rule();
        if (t.Summary != "") Prose(t.Summary);
        if (t.GivenBy == "") Field(Loc.T("journal.threads.where"), Cap(t.Where));
        else GiverLine(t);
        if (t.Notes is { Count: > 0 } notes)
        {
            Section(Loc.T("journal.threads.so_far"));
            foreach (var n in notes) Bullet(n.Text, n.Source);
        }
        if (t.Objectives.Count > 0) Section(Loc.T("journal.threads.objectives"));
        foreach (var o in t.Objectives)
        {
            var (icon, c) = o.State switch { "done" => ("check", InkGreen), "failed" => ("close", InkRed), _ => ("ring", UiTheme.InkSoft) };
            Bullet(o.Text + (o.Optional ? "  " + Loc.T("journal.threads.optional") : ""), "", icon, c, o.State != "open");
        }
        if (t.Outcome != "") { Section(Loc.T("journal.threads.outcome")); Quote(t.Outcome); }
        Add(UiKit.Spacer(6, false));
        var buttons = UiKit.HBox(10);
        if (t.Status == "open" && ThreadPinned is not null)   // no button where nobody listens
        {
            var pin = UiKit.Button(Loc.T(t.Pinned ? "journal.threads.unpin" : "journal.threads.pin"), t.Pinned ? ButtonStyle.Ink : ButtonStyle.InkPrimary, "star", () => ThreadPinned?.Invoke(t.Id));
            pin.AddThemeFontSizeOverride("font_size", 12);
            buttons.AddChild(pin);
        }
        var ask = UiKit.Button(Loc.T("journal.ask_dm"), ButtonStyle.Ink, "quill", () => AskDmAbout?.Invoke(Loc.T("journal.ask.thread", t.Title)));
        ask.AddThemeFontSizeOverride("font_size", 12);
        buttons.AddChild(ask);
        Add(buttons);
    }

    void PersonDetail(PersonVm p)
    {
        var attCol = UiTheme.AttitudeColor(p.Attitude);
        var head = UiKit.HBox(18);
        head.AddChild(new PortraitFrame(108, p.Met ? UiServices.Portrait(p.PortraitKey) : null, p.Met ? p.Name : "?") { Ring = p.Met ? attCol.Darkened(0.25f) : UiTheme.InkFaint, RingWidth = 2.5f, Dimmed = !p.Met, FallbackTint = UiTheme.InkSoft });
        var hv = UiKit.VBox(6).Expand();
        hv.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hv.AddChild(UiKit.Label(p.Role.ToUpperInvariant(), TextStyle.InkCaps));
        hv.AddChild(UiKit.Label(p.Name, TextStyle.InkH2, null, true));
        var chips = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("h_separation", 8); chips.AddThemeConstantOverride("v_separation", 6);
        if (p.Met) chips.AddChild(UiKit.Chip(p.AttitudeWord, "", attCol.Darkened(0.4f), true, true));
        else chips.AddChild(UiKit.Chip(Loc.T("journal.people.not_met"), "hide", UiTheme.InkSoft, false, true));
        if (p.Faction != "") chips.AddChild(UiKit.Tip(UiKit.Chip(Short(p.Faction, 26), "faction", UiTheme.InkSoft, false, true), new Tip(p.Faction, "", Loc.T("journal.people.faction"))));
        hv.AddChild(chips);
        head.AddChild(hv);
        Add(head);
        Rule();
        if (p.OneLine != "") Para(p.OneLine);
        if (p.VoiceLine != "")
        {
            var well = new Frame(FrameStyle.Inset, 16, 12);
            var sb = UiTheme.Box(UiTheme.Night1.A(0.94f), UiTheme.Ink, 1, 3, 16, 12);
            well.AddThemeStyleboxOverride("panel", sb);
            var voice = UiTheme.VoiceColor(p.Id);
            var q = UiKit.Rich($"[color={UiKit.Hex(voice.Darkened(0.25f))}]“[/color][i]{UiKit.Esc(p.VoiceLine)}[/i][color={UiKit.Hex(voice.Darkened(0.25f))}]”[/color]", 18, voice, true);
            var who = UiKit.Label($"— {p.Name}", TextStyle.Small, UiTheme.TextFaint);
            who.HorizontalAlignment = HorizontalAlignment.Right;
            well.AddChild(UiKit.VBox(2, q, who));
            Add(well);
        }
        if (p.Facts.Count > 0)
        {
            Section(Loc.T(p.Met ? "journal.people.known" : "journal.people.heard_facts"));
            foreach (var f in p.Facts) Bullet(f.Text, f.Source);
        }
        if (p.LastSeen != "") { Add(UiKit.Spacer(2, false)); Field(Loc.T("journal.people.last_seen"), p.LastSeen); }
        AskDm(Loc.T("journal.ask.person", p.Name));
    }

    void PlaceDetail(PlaceVm p)
    {
        var chips = UiKit.HBox(8, UiKit.Label(p.Kind.ToUpperInvariant(), TextStyle.InkCaps));
        if (p.Current) chips.AddChild(UiKit.Chip(Loc.T("journal.places.here"), "place", InkBrass, true, true));
        else if (!p.Visited) chips.AddChild(UiKit.Chip(Loc.T("journal.places.unvisited"), "eye", UiTheme.InkSoft, false, true));
        Add(chips);
        Title(Cap(p.Name));
        Rule();
        Prose(p.Summary);
        if (p.Connections.Count > 0)
        {
            Section(Loc.T("journal.places.ways"));
            foreach (var c in p.Connections)
            {
                var b = UiKit.Button(Cap(c.Name), ButtonStyle.Ink, "chevron_right", () => Select(c.PlaceId));
                b.AddThemeFontSizeOverride("font_size", 12);
                b.Alignment = HorizontalAlignment.Left;
                b.CustomMinimumSize = new Vector2(190, 0);
                var via = UiKit.Label(c.Via, TextStyle.InkDim, null, true);
                via.AddThemeFontOverride("font", UiTheme.BodyItalic());
                via.SizeFlagsVertical = SizeFlags.ShrinkCenter;
                Add(UiKit.HBox(12, b, via));
            }
        }
        if (p.Notes.Count > 0)
        {
            Section(Loc.T("journal.places.notes"));
            foreach (var n in p.Notes) Bullet(n);
        }
        AskDm(Loc.T("journal.ask.place", p.Name));
    }

    void ClockDetail(ClockVm c)
    {
        var col = ClockColor(c);
        var head = UiKit.HBox(22);
        var dial = new ClockDial(c.Segments, c.Filled, 132, col.Darkened(0.12f)) { Rim = UiTheme.Ink, Back = UiTheme.Ink.A(0.92f) };
        head.AddChild(dial);
        var hv = UiKit.VBox(4).Expand();
        hv.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        hv.AddChild(UiKit.Label(Loc.T(c.Danger ? "journal.clocks.danger" : "journal.clocks.progress").ToUpperInvariant(), TextStyle.InkCaps, c.Danger ? InkRed : InkGreen));
        hv.AddChild(UiKit.Label(c.Label, TextStyle.InkH2, null, true));
        var num = UiKit.Label(Loc.T("journal.clocks.count", c.Filled, c.Segments), TextStyle.InkH3, UiTheme.InkSoft);
        hv.AddChild(num);
        if (c.Owner != "") hv.AddChild(UiKit.Label(c.Owner, TextStyle.InkDim, null, true));
        head.AddChild(hv);
        Add(head);
        Rule();
        if (c.LastPortent != "") { Kicker(Loc.T("journal.clocks.last_portent")); Quote(c.LastPortent); }
        if (c.History is { Count: > 0 })
        {
            Section(Loc.T("journal.clocks.history"));
            for (int i = 0; i < c.History.Count; i++) Bullet(c.History[i], "", "", null, false);
        }
        if (c.KnownConsequence != "") { Section(Loc.T("journal.clocks.if_full")); Para(c.KnownConsequence); }
        AskDm(Loc.T("journal.ask.clock", c.Label));
    }

    void ClueDetail(ClueVm c)
    {
        Kicker(c.Where == "" ? c.When : $"{c.When}  ·  {c.Where}");
        Add(UiKit.Label("“" + c.Text + "”", TextStyle.InkNarration, UiTheme.Ink, true));
        Rule();
        Para(Loc.T(c.Explained ? "journal.clues.explained_note" : "journal.clues.open_note"));
        AskDm(Loc.T("journal.ask.clue", c.Text.Length > 90 ? c.Text[..90] + "…" : c.Text));
    }

    void PromiseDetail(PromiseVm p)
    {
        var col = p.Status switch { "kept" => InkGreen, "broken" => InkRed, _ => InkBrass };
        Add(UiKit.HBox(8, UiKit.Chip(Loc.T("journal.promises." + p.Status), p.Status == "kept" ? "check" : p.Status == "broken" ? "close" : "promise", col, true, true)));
        Add(UiKit.Label("“" + p.Text + "”", TextStyle.InkNarration, UiTheme.Ink, true));
        Rule();
        var to = UiKit.HBox(12);
        to.AddChild(new PortraitFrame(48, UiServices.Portrait(p.ToPortraitKey), p.To) { Ring = UiTheme.InkSoft, RingWidth = 1.5f });
        var tv = UiKit.VBox(0);
        tv.AddChild(UiKit.Label(Loc.T("journal.promises.promised_to").ToUpperInvariant(), TextStyle.InkCaps, UiTheme.InkFaint));
        tv.AddChild(UiKit.Label(p.To, TextStyle.InkH3));
        to.AddChild(tv);
        Add(to);
        Add(UiKit.Spacer(2, false));
        Field(Loc.T("journal.promises.when"), p.MadeWhen);
        Field(Loc.T("journal.promises.due"), p.Due, p.Status == "made" ? InkRed : null);
        Field(Loc.T(p.Status == "made" ? "journal.promises.at_stake" : "journal.promises.result"), p.Consequence);
        AskDm(Loc.T("journal.ask.promise", p.To));
    }

    void RulingDetail(RulingVm r)
    {
        bool house = r.Kind == "house";
        Add(UiKit.HBox(8, UiKit.Chip(Loc.T(house ? "journal.rulings.house" : "journal.rulings.srd"), house ? "ruling" : "rule", house ? InkViolet : InkBlue, true, true),
            UiKit.Label(r.When.ToUpperInvariant(), TextStyle.InkCaps, UiTheme.InkFaint)));
        Title(r.Title);
        Rule();
        Prose(r.Ruling);
        Add(UiKit.Spacer(2, false));
        Field(Loc.T("journal.rulings.check"), r.Check);
        if (r.Dc > 0) Field(Loc.T("journal.rulings.dc"), r.Dc.ToString());
        Field(Loc.T("journal.rulings.outcome"), r.Outcome);
        if (r.AppliesWhen != "") { Section(Loc.T("journal.rulings.applies")); Quote(r.AppliesWhen); }
        Add(UiKit.Spacer(6, false));
        var buttons = UiKit.HBox(10);
        if (r.RuleRef != "")
        {
            var b = UiKit.Button(Loc.T("journal.rulings.read_rule"), ButtonStyle.Ink, "rule", () => ShowRule(r.RuleRef));
            b.AddThemeFontSizeOverride("font_size", 12);
            buttons.AddChild(b);
        }
        var ask = UiKit.Button(Loc.T("journal.ask_dm"), ButtonStyle.Ink, "quill", () => AskDmAbout?.Invoke(Loc.T("journal.ask.ruling", r.Title)));
        ask.AddThemeFontSizeOverride("font_size", 12);
        buttons.AddChild(ask);
        Add(buttons);
    }

    void RuleDetail(RuleCardVm r)
    {
        Add(UiKit.HBox(8, UiKit.Icon(RuleIcon(r.Category), 16, UiTheme.InkSoft), UiKit.Label(r.Category.ToUpperInvariant(), TextStyle.InkCaps)));
        Title(r.Title);
        Rule();
        foreach (var para in r.Text.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var t = UiKit.Rich(para, 17, UiTheme.Ink);
            t.AddThemeFontOverride("bold_font", UiTheme.Body(800));
            Add(t);
        }
        Add(UiKit.Spacer(2, false));
        var cite = UiKit.HBox(8, UiKit.Icon("rule", 14, UiTheme.InkFaint));
        var cl = UiKit.Label($"{r.Citation} · {Loc.T("journal.page", r.Page)}", TextStyle.InkDim, UiTheme.InkSoft);
        cl.AddThemeFontOverride("font", UiTheme.BodyItalic());
        cite.AddChild(cl);
        Add(cite);
        if (r.Related.Count > 0)
        {
            Section(Loc.T("journal.rules.related"));
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 8); flow.AddThemeConstantOverride("v_separation", 8);
            foreach (var rel in r.Related)
            {
                var b = UiKit.Button(rel.Title, ButtonStyle.Ink, "", () => ShowRule(rel.Ref));
                b.AddThemeFontSizeOverride("font_size", 12);
                flow.AddChild(b);
            }
            Add(flow);
        }
        AskDm(Loc.T("journal.ask.rule", r.Title));
    }

    static string Short(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    // ── Keyboard ───────────────────────────────────────────────────────────────────────────────────────────
    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree() || e is not InputEventKey { Pressed: true } k) return;
        var focus = GetViewport().GuiGetFocusOwner();
        bool inSearch = focus == _search;
        if (!inSearch && focus is LineEdit or TextEdit) return; // someone else's text field (the composer): hands off
        bool mod = k.CtrlPressed || k.MetaPressed;
        bool handled = true;
        if (k.Keycode == Key.Escape)
        {
            if (inSearch) _search.ReleaseFocus(); else Close();
        }
        else if (mod && k.Keycode >= Key.Key1 && k.Keycode <= Key.Key9) Open(TabDefs[(int)(k.Keycode - Key.Key1)].Tab);
        else if (mod && k.Keycode == Key.F) FocusSearch();
        else if (k.Keycode == Key.Tab && !mod)
        {
            int i = Array.FindIndex(TabDefs, t => t.Tab == _tab);
            if (inSearch) _search.ReleaseFocus();
            Open(TabDefs[(i + (k.ShiftPressed ? TabDefs.Length - 1 : 1)) % TabDefs.Length].Tab);
        }
        else if ((k.Keycode == Key.Down || k.Keycode == Key.Up) && _rows.Count > 0)
        {
            _selected.TryGetValue(_tab, out var sel);
            int i = _rows.FindIndex(r => r.Id == sel);
            i = Mathf.Clamp(i + (k.Keycode == Key.Down ? 1 : -1), 0, _rows.Count - 1);
            Select(_rows[i].Id);
            _listScroll.EnsureControlVisible(_rows[i]);
        }
        else handled = false;
        if (handled) GetViewport().SetInputAsHandled();
    }
}

/// <summary>One entry of the journal's list page: leading visual, title, subtitle, trailing control.</summary>
public partial class JournalRow : PanelContainer
{
    public string Id { get; }
    public event Action? Pressed;
    bool _selected, _hover;
    readonly Label _title;
    readonly bool _dim;

    public bool Selected { get => _selected; set { _selected = value; Restyle(); } }

    public JournalRow(string id, Control? leading, string title, string subtitle, Control? trailing = null, bool dim = false)
    {
        Id = id; _dim = dim;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var h = UiKit.HBox(12);
        if (leading != null) h.AddChild(leading);
        var v = UiKit.VBox(0).Expand();
        v.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _title = UiKit.Label(title, TextStyle.Body);
        _title.AddThemeFontOverride("font", UiTheme.Body(600));
        _title.AddThemeFontSizeOverride("font_size", 16);
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        v.AddChild(_title);
        if (subtitle != "")
        {
            var s = UiKit.Label(subtitle, TextStyle.Small, UiTheme.TextFaint);
            s.AddThemeFontSizeOverride("font_size", 13);
            s.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            s.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            v.AddChild(s);
        }
        h.AddChild(v);
        if (trailing != null) { trailing.SizeFlagsVertical = SizeFlags.ShrinkCenter; h.AddChild(trailing); }
        AddChild(h);
        MouseEntered += () => { _hover = true; Restyle(); };
        MouseExited += () => { _hover = false; Restyle(); };
        Restyle();
    }

    void Restyle()
    {
        var s = new StyleBoxFlat
        {
            BgColor = _selected ? UiTheme.Brass.A(0.15f) : _hover ? UiTheme.Night4.A(0.4f) : Colors.Transparent,
            BorderColor = _selected ? UiTheme.BrassBright : Colors.Transparent, BorderWidthLeft = 3,
            ContentMarginLeft = 11, ContentMarginRight = 12, ContentMarginTop = 7, ContentMarginBottom = 7,
        };
        AddThemeStyleboxOverride("panel", s);
        _title.AddThemeColorOverride("font_color", _selected ? UiTheme.BrassBright : _dim ? UiTheme.TextDim : UiTheme.Text);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { Pressed?.Invoke(); AcceptEvent(); }
    }
}

/// <summary>Timeline bead for the story list: a vertical thread with a node on it.</summary>
public partial class TimelineNode : Control
{
    readonly bool _major, _first, _last;
    public TimelineNode(bool major, bool first, bool last)
    {
        _major = major; _first = first; _last = last;
        CustomMinimumSize = new Vector2(22, 34);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        float x = Size.X / 2f, y = Size.Y / 2f;
        var line = UiTheme.BrassDim.A(0.7f);
        if (!_first) DrawLine(new Vector2(x, -9), new Vector2(x, y), line, 1f);
        if (!_last) DrawLine(new Vector2(x, y), new Vector2(x, Size.Y + 9), line, 1f);
        if (_major)
        {
            DrawColoredPolygon(new[] { new Vector2(x - 7, y), new Vector2(x, y - 7), new Vector2(x + 7, y), new Vector2(x, y + 7) }, UiTheme.BrassBright);
        }
        else
        {
            DrawCircle(new Vector2(x, y), 5f, UiTheme.Night0, true, -1, true);
            DrawArc(new Vector2(x, y), 4.5f, 0, Mathf.Tau, 20, UiTheme.Brass, 1.5f, true);
        }
    }
}

/// <summary>Small ink lozenge used as a bullet on parchment.</summary>
public partial class InkBullet : Control
{
    public InkBullet() { CustomMinimumSize = new Vector2(16, 22); MouseFilter = MouseFilterEnum.Ignore; }
    public override void _Draw()
    {
        var c = new Vector2(8, 12);
        DrawColoredPolygon(new[] { c + new Vector2(-3.5f, 0), c + new Vector2(0, -3.5f), c + new Vector2(3.5f, 0), c + new Vector2(0, 3.5f) }, UiTheme.InkSoft);
    }
}
