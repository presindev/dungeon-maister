using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Full-screen level-up: the new level revealed, what was gained, the new features, and the decisions the
/// engine's <c>LevelUpChoices</c> needs as pickable cards. Nothing is applied here: <see cref="Confirmed"/>
/// carries the picks, <see cref="Cancelled"/> (Esc, "Decide later") leaves the level pending.
/// Keyboard: Tab/arrows move between cards, Space/Enter toggles, Ctrl+Enter confirms, Esc cancels.
/// </summary>
public partial class LevelUpScreen : Control
{
    public event Action<LevelUpChoiceVm>? Confirmed;
    public event Action? Cancelled;

    LevelUpVm? _vm;
    readonly Dictionary<string, List<string>> _picks = new();
    readonly Dictionary<string, Dictionary<string, PickCard>> _cards = new();
    readonly Dictionary<string, Label> _groupStatus = new();
    Button _confirm = null!;
    Label _summary = null!;
    Control _content = null!;
    readonly List<Control> _reveal = new();
    Label _title = null!;

    public LevelUpScreen()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = UiTheme.Theme;
    }

    /// <summary>Current picks (group id → option ids).</summary>
    public IReadOnlyDictionary<string, List<string>> Picks => _picks;

    /// <summary>Pick or unpick an option as a click would (also used by the lab).</summary>
    public void Toggle(string groupId, string optionId)
    {
        var g = _vm?.Groups.FirstOrDefault(x => x.Id == groupId);
        if (g == null) return;
        var list = _picks[groupId];
        if (g.AllowRepeat)
        {
            if (list.Count < g.PickCount) list.Add(optionId);
            else if (list.Contains(optionId)) list.RemoveAll(x => x == optionId);
            else { list.RemoveAt(list.Count - 1); list.Add(optionId); }
        }
        else
        {
            if (list.Remove(optionId)) { }
            else { if (list.Count >= g.PickCount) list.RemoveAt(0); list.Add(optionId); }
        }
        if (list.Count > 0)
            foreach (var other in _vm!.Groups)
                if (other.Id != g.Id && (other.Id == g.ExclusiveWith || other.ExclusiveWith == g.Id)) _picks[other.Id].Clear();
        UiServices.PlaySound("ui.pick");
        Refresh();
    }

    public void SetModel(LevelUpVm vm)
    {
        _vm = vm;
        _picks.Clear(); _cards.Clear(); _groupStatus.Clear(); _reveal.Clear();
        // A choice of one is no choice: it comes picked.
        foreach (var g in vm.Groups) _picks[g.Id] = !g.AllowRepeat && g.ExclusiveWith == "" && g.Options.Count <= g.PickCount ? g.Options.Select(o => o.Id).ToList() : new List<string>();
        PartyUi.Clear(this);

        AddChild(new LevelUpBackdrop());
        var margin = UiKit.Margin(_content = UiKit.VBox(UiTheme.S3), 150, 22, 150, 22);
        margin.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(margin);
        var root = (VBoxContainer)_content;

        // ── Reveal ──
        var top = UiKit.VBox(2);
        top.Alignment = BoxContainer.AlignmentMode.Center;
        var portrait = new PortraitFrame(78, UiServices.Portrait(vm.PortraitKey), vm.Name) { Ring = UiTheme.BrassBright, RingWidth = 3, Glow = UiTheme.Crit, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        top.AddChild(portrait);
        var who = UiKit.Caps($"{vm.Name} · {vm.Class}");
        who.HorizontalAlignment = HorizontalAlignment.Center;
        top.AddChild(UiKit.Margin(who, 0, 6, 0, 0));
        _title = UiKit.Label(Loc.T("party.levelup.level", vm.ToLevel), TextStyle.Display);
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        _title.AddThemeFontSizeOverride("font_size", 54);
        _title.AddThemeConstantOverride("line_spacing", -6);
        _title.AddThemeColorOverride("font_shadow_color", Colors.Black.A(0.6f));
        _title.AddThemeConstantOverride("shadow_offset_y", 3);
        _title.AddThemeConstantOverride("shadow_outline_size", 6);
        top.AddChild(_title);
        var div = new Divider(UiTheme.Brass) { CustomMinimumSize = new Vector2(460, 11), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        top.AddChild(div);
        root.AddChild(top);

        var gains = UiKit.HBox(UiTheme.S2);
        gains.Alignment = BoxContainer.AlignmentMode.Center;
        gains.AddChild(PartyUi.StatTile($"{Loc.T("party.hit_points")} · {vm.HpDetail}", "+" + vm.HpGained, "heart", new Tip(Loc.T("party.hit_points"), UiKit.Esc(vm.HpDetail), "", "SRD 5.2.1 p. 23", "heart"), UiTheme.Success, 132));
        gains.AddChild(PartyUi.StatTile(Loc.T("party.levelup.max_hp"), vm.NewMaxHp.ToString(), "", null, null, 112));
        foreach (var c in vm.Changes) gains.AddChild(PartyUi.StatTile(c.Key, c.Value, "", null, null, 112));
        root.AddChild(gains);
        _reveal.Add(gains);

        // ── Features and choices ──
        var cols = UiKit.HBox(UiTheme.S5).Expand(true, true);
        root.AddChild(cols);
        var left = UiKit.VBox(UiTheme.S2).MinSize(370, 0);
        left.AddChild(PartyUi.Section(Loc.T("party.levelup.new_features")));
        foreach (var f in vm.NewFeatures)
        {
            var card = new Frame(FrameStyle.GlassPlain, 14, 11, false);
            var v = UiKit.VBox(4);
            var head = UiKit.HBox(UiTheme.S2);
            head.AddChild(UiKit.Icon(f.Icon, 18, UiTheme.BrassBright));
            head.AddChild(UiKit.Label(f.Name, TextStyle.H3, UiTheme.BrassBright));
            head.AddChild(UiKit.Spacer());
            head.AddChild(UiKit.Caps(f.Source, null, true));
            v.AddChild(head);
            v.AddChild(UiKit.Rich(UiKit.Esc(f.Description), 15, UiTheme.TextDim));
            if (f.Citation != "") v.AddChild(UiKit.Label(f.Citation, TextStyle.Tiny, UiTheme.TextFaint));
            card.AddChild(v);
            left.AddChild(card);
        }
        if (vm.NewFeatures.Count > 0) cols.AddChild(left); else left.QueueFree();
        if (vm.NewFeatures.Count > 0) _reveal.Add(left);

        var right = UiKit.VBox(UiTheme.S2);
        foreach (var g in vm.Groups)
        {
            var status = UiKit.Label("", TextStyle.Tiny, UiTheme.TextFaint);
            status.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            _groupStatus[g.Id] = status;
            right.AddChild(PartyUi.Section(g.Title, status));
            if (g.Prompt != "") right.AddChild(UiKit.Label(g.Prompt, TextStyle.Small, UiTheme.TextDim, true));
            bool compact = g.Options.All(o => o.RulesText == "");
            var grid = new GridContainer { Columns = compact ? Math.Min(6, g.Options.Count) : Math.Min(g.Options.Count, g.Options.Count > 3 ? 4 : 3) };
            grid.AddThemeConstantOverride("h_separation", 8); grid.AddThemeConstantOverride("v_separation", 8);
            _cards[g.Id] = new Dictionary<string, PickCard>();
            foreach (var o in g.Options)
            {
                var card = new PickCard(o, compact);
                card.Expand();
                card.Toggled += () => Toggle(g.Id, o.Id);
                if (o.RulesText != "" || o.Citation != "") UiKit.Tip(card, new Tip(o.Title, UiKit.Esc(o.RulesText), o.Subtitle, o.Citation, o.Icon));
                grid.AddChild(card);
                _cards[g.Id][o.Id] = card;
            }
            right.AddChild(grid);
            right.AddChild(UiKit.Spacer(2, false));
        }
        var scroll = UiKit.Scroll(UiKit.Margin(right, 0, 0, 10, 0));
        cols.AddChild(scroll);
        _reveal.Add(scroll);

        // ── Footer ──
        root.AddChild(new Divider(UiTheme.BrassDim, false));
        var foot = UiKit.HBox(UiTheme.S3);
        _summary = UiKit.Label("", TextStyle.Body, UiTheme.TextDim);
        _summary.Expand();
        _summary.ClipText = true;
        foot.AddChild(_summary);
        var later = UiKit.Button(Loc.T("party.levelup.later"), ButtonStyle.Ghost, "", Cancel);
        foot.AddChild(later);
        foot.AddChild(UiKit.Key("Esc"));
        _confirm = UiKit.Button(Loc.T("party.levelup.confirm", vm.ToLevel), ButtonStyle.Primary, "level_up", Confirm);
        foot.AddChild(_confirm);
        root.AddChild(foot);
        _reveal.Add(foot);

        Refresh();
        if (IsInsideTree()) PlayReveal();
    }

    public override void _Ready() { if (_vm != null) PlayReveal(); }

    void PlayReveal()
    {
        UiServices.PlaySound("levelup.fanfare");
        if (Motion.Reduced) return;
        Motion.FadeIn(this, Motion.Normal);
        _title.Modulate = _title.Modulate with { A = 0 };
        var tw = _title.CreateTween().SetParallel();
        tw.TweenProperty(_title, "modulate:a", 1f, 0.5f).SetDelay(0.15f);
        _title.Scale = new Vector2(1.18f, 1.18f);
        Callable.From(() => _title.PivotOffset = _title.Size / 2f).CallDeferred();
        tw.TweenProperty(_title, "scale", Vector2.One, 0.7f).SetDelay(0.15f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        float d = 0.45f;
        foreach (var c in _reveal) { Motion.FadeIn(c, Motion.Slow, d); d += 0.12f; }
    }

    bool GroupDone(LevelUpGroupVm g)
    {
        if (_picks[g.Id].Count == g.PickCount) return true;
        if (_picks[g.Id].Count > 0) return false;
        return _vm!.Groups.Any(o => o.Id != g.Id && (o.Id == g.ExclusiveWith || o.ExclusiveWith == g.Id) && _picks[o.Id].Count == o.PickCount);
    }

    void Refresh()
    {
        if (_vm == null) return;
        var parts = new List<string>();
        foreach (var g in _vm.Groups)
        {
            var list = _picks[g.Id];
            foreach (var (id, card) in _cards[g.Id])
            {
                int n = list.Count(x => x == id);
                card.SetPicked(n, g.AllowRepeat);
            }
            bool done = GroupDone(g);
            bool replaced = done && list.Count == 0;
            var st = _groupStatus[g.Id];
            st.Text = replaced ? "—" : $"{list.Count} / {g.PickCount}";
            st.AddThemeColorOverride("font_color", done ? UiTheme.Success : UiTheme.TextFaint);
            foreach (var grp in list.GroupBy(x => x))
            {
                var o = g.Options.First(x => x.Id == grp.Key);
                parts.Add(g.Kind == "asi" ? $"{o.Title} +{grp.Count()}" : o.Title);
            }
        }
        bool all = _vm.Groups.All(GroupDone);
        _summary.Text = parts.Count == 0 ? Loc.T("party.levelup.choose") : string.Join("  ·  ", parts);
        _summary.AddThemeColorOverride("font_color", parts.Count == 0 ? UiTheme.TextFaint : UiTheme.Text);
        _confirm.Disabled = !all;
        UiKit.Tip(_confirm, all ? null : new Tip(Loc.T("party.levelup.confirm", _vm.ToLevel), "", "", Loc.T("party.levelup.incomplete"), "", true));
    }

    void Confirm()
    {
        if (_vm == null || _confirm.Disabled) return;
        UiServices.PlaySound("levelup.confirm");
        var picks = _picks.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value.ToList());
        Confirmed?.Invoke(new LevelUpChoiceVm(_vm.CharacterId, picks));
    }

    void Cancel() { UiServices.PlaySound("ui.close"); Cancelled?.Invoke(); }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!IsVisibleInTree() || e is not InputEventKey { Pressed: true } k) return;
        if (k.Keycode == Key.Escape) { GetViewport().SetInputAsHandled(); Cancel(); }
        else if (k.Keycode is Key.Enter or Key.KpEnter && k.CtrlPressed) { GetViewport().SetInputAsHandled(); Confirm(); }
    }
}

/// <summary>Night scrim with a warm glow and faint rays behind the level title.</summary>
public partial class LevelUpBackdrop : Control
{
    public LevelUpBackdrop()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), UiTheme.Night0.A(0.9f));
        var c = new Vector2(Size.X / 2f, 130);
        const int rays = 28;
        for (int i = 0; i < rays; i++)
        {
            float a0 = Mathf.Tau * i / rays, w = Mathf.Tau / rays * (i % 2 == 0 ? 0.34f : 0.18f);
            float len = i % 2 == 0 ? 520 : 380;
            var p1 = c + new Vector2(Mathf.Cos(a0 - w), Mathf.Sin(a0 - w)) * len;
            var p2 = c + new Vector2(Mathf.Cos(a0 + w), Mathf.Sin(a0 + w)) * len;
            DrawPolygon(new[] { c, p1, p2 }, new[] { UiTheme.Brass.A(0.10f), UiTheme.Brass.A(0f), UiTheme.Brass.A(0f) });
        }
        const int n = 40;
        var hot = new Color("#d19a3a").A(0.22f); var cold = hot.A(0f);
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * i / n, b = Mathf.Tau * (i + 1) / n;
            DrawPolygon(new[] { c, c + new Vector2(Mathf.Cos(a) * 620, Mathf.Sin(a) * 300), c + new Vector2(Mathf.Cos(b) * 620, Mathf.Sin(b) * 300) }, new[] { hot, cold, cold });
        }
    }
}

/// <summary>A pickable option card (level-up choices). Toggle with click, Space or Enter.</summary>
public partial class PickCard : PanelContainer
{
    public event Action? Toggled;
    readonly Label _count;
    readonly TextureRect _check;
    readonly Label? _value;
    readonly string _base = "";
    int _picked;
    bool _hover;

    public PickCard(LevelUpOptionVm o, bool compact)
    {
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var v = UiKit.VBox(compact ? 0 : 4);
        if (compact)
        {
            var cap = UiKit.Caps(o.Title);
            cap.HorizontalAlignment = HorizontalAlignment.Center;
            cap.AddThemeFontSizeOverride("font_size", 11);
            v.AddChild(cap);
            _base = o.Subtitle;
            _value = UiKit.Label(o.Subtitle, TextStyle.Number);
            _value.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(_value);
        }
        else
        {
            var head = UiKit.HBox(UiTheme.S2);
            if (o.Icon != "") head.AddChild(UiKit.Icon(o.Icon, 17, UiTheme.Brass));
            var t = UiKit.Label(o.Title, TextStyle.Body);
            t.AddThemeFontOverride("font", UiTheme.Body(700));
            t.Expand();
            t.ClipText = true;
            t.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            head.AddChild(t);
            v.AddChild(head);
            if (o.Subtitle != "")
            {
                var sub = UiKit.Caps(o.Subtitle, null, true);
                sub.AddThemeFontSizeOverride("font_size", 10);
                sub.ClipText = true;
                v.AddChild(sub);
            }
            var body = UiKit.Label(o.RulesText, TextStyle.Small, UiTheme.TextDim, true);
            body.AddThemeFontSizeOverride("font_size", 13);
            body.MaxLinesVisible = 4;
            body.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
            body.CustomMinimumSize = new Vector2(150, 0);
            v.AddChild(body);
        }
        AddChild(v);

        var overlay = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(overlay);
        _check = UiKit.Icon("check", 14, UiTheme.Crit);
        _check.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _check.Position = new Vector2(-12, -4);
        _check.Visible = false;
        overlay.AddChild(_check);
        _count = UiKit.Label("", TextStyle.Number, UiTheme.Crit);
        _count.AddThemeFontSizeOverride("font_size", 14);
        _count.SetAnchorsAndOffsetsPreset(LayoutPreset.TopRight);
        _count.Position = new Vector2(-20, -6);
        _count.Visible = false;
        overlay.AddChild(_count);

        MouseEntered += () => { _hover = true; Style(); UiServices.PlaySound("ui.hover"); };
        MouseExited += () => { _hover = false; Style(); };
        FocusEntered += Style;
        FocusExited += Style;
        Style();
    }

    public void SetPicked(int count, bool showCount)
    {
        bool changed = count != _picked;
        _picked = count;
        _check.Visible = count > 0 && !showCount;
        _count.Visible = count > 0 && showCount && _value == null;
        _count.Text = "+" + count;
        if (_value != null)
        {
            bool num = int.TryParse(_base, out int b);
            _value.Text = count > 0 ? (num ? $"{b}  →  {b + count}" : $"{_base} +{count}") : _base;
            _value.AddThemeColorOverride("font_color", count > 0 ? UiTheme.Crit : UiTheme.Text);
        }
        Style();
        if (changed && count > 0 && IsInsideTree()) Motion.Pop(this, 1.05f, Motion.Normal);
    }

    void Style()
    {
        bool on = _picked > 0;
        var bg = on ? new Color("#3a2d12").A(0.95f) : _hover ? UiTheme.Night3.A(0.95f) : UiTheme.Night1.A(0.92f);
        var border = on ? UiTheme.BrassBright : HasFocus() ? UiTheme.Brass : _hover ? UiTheme.BrassDim : UiTheme.BrassDeep;
        var sb = UiTheme.Box(bg, border, on || HasFocus() ? 2 : 1, UiTheme.Radius, 12, 9);
        AddThemeStyleboxOverride("panel", sb);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { AcceptEvent(); GrabFocus(); Toggled?.Invoke(); }
        else if (e is InputEventKey { Pressed: true } k && k.Keycode is Key.Space or Key.Enter or Key.KpEnter && !((InputEventKey)e).CtrlPressed) { AcceptEvent(); Toggled?.Invoke(); }
    }
}
