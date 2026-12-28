using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Campaign shelf: one card per campaign in a row, the focused card expanded with Play / Delete, and a
/// "New adventure" card at the end. ←/→ move, Enter plays, Delete asks to delete, Esc goes back.
/// </summary>
public partial class CampaignShelf : Control
{
    public event Action<string>? PlayRequested, DeleteConfirmed;
    public event Action? NewRequested, Back;

    ShelfVm? _vm;
    HBoxContainer _row = null!;
    Label _count = null!;
    readonly Dictionary<string, ShelfCard> _cards = new();
    string _selected = "";

    public CampaignShelf()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Vignette, 1.1f));
        var root = UiKit.VBox(0);
        root.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 0);
        root.OffsetLeft = 72; root.OffsetRight = -72; root.OffsetTop = 48; root.OffsetBottom = -36;
        AddChild(root);

        var back = UiKit.Button(Loc.T("shell.common.back"), ButtonStyle.Ghost, "chevron_left", () => Back?.Invoke());
        _count = UiKit.Label("", TextStyle.Small, UiTheme.TextFaint);
        var titles = UiKit.VBox(2, UiKit.Caps(Loc.T("shell.shelf.caption")), UiKit.Label(Loc.T("shell.shelf.title"), TextStyle.H1));
        var head = UiKit.HBox(UiTheme.S5, titles, UiKit.Spacer(), UiKit.VBox(0, UiKit.Spacer(), _count), back);
        back.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        root.AddChild(head);
        root.AddChild(UiKit.Spacer(10, false));
        root.AddChild(new Divider());

        _row = UiKit.HBox(22);
        _row.Alignment = BoxContainer.AlignmentMode.Center;
        var scroll = new ScrollContainer { VerticalScrollMode = ScrollContainer.ScrollMode.Disabled, HorizontalScrollMode = ScrollContainer.ScrollMode.Auto, FollowFocus = true, SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var pad = UiKit.Margin(_row, 16, 26, 16, 26);
        pad.SizeFlagsHorizontal = SizeFlags.ExpandFill; pad.SizeFlagsVertical = SizeFlags.ExpandFill;
        scroll.AddChild(pad);
        root.AddChild(scroll);

        var hints = UiKit.HBox(UiTheme.S2,
            UiKit.Key("←"), UiKit.Key("→"), UiKit.Label(Loc.T("shell.hint.select"), TextStyle.Small), UiKit.Spacer(14, false),
            UiKit.Key("Enter"), UiKit.Label(Loc.T("shell.hint.play"), TextStyle.Small), UiKit.Spacer(14, false),
            UiKit.Key("Del"), UiKit.Label(Loc.T("shell.hint.delete"), TextStyle.Small), UiKit.Spacer(14, false),
            UiKit.Key("Esc"), UiKit.Label(Loc.T("shell.hint.back"), TextStyle.Small));
        hints.Alignment = BoxContainer.AlignmentMode.Center;
        root.AddChild(hints);
        if (_vm != null) Fill();
    }

    public void SetModel(ShelfVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    void Fill()
    {
        var vm = _vm!;
        foreach (var c in _row.GetChildren()) { _row.RemoveChild(c); c.QueueFree(); }
        _cards.Clear();
        _count.Text = Loc.T(vm.Campaigns.Count == 1 ? "shell.shelf.count_one" : "shell.shelf.count", vm.Campaigns.Count);
        foreach (var c in vm.Campaigns)
        {
            var card = new ShelfCard(c);
            card.FocusEntered += () => Select(c.Id);
            card.Play += () => PlayRequested?.Invoke(c.Id);
            card.Delete += () => AskDelete(c);
            _cards[c.Id] = card;
            _row.AddChild(card);
        }
        var add = new ShelfCard(null);
        add.FocusEntered += () => Select("");
        add.Play += () => NewRequested?.Invoke();
        _row.AddChild(add);
        _selected = "\0";
        var start = vm.SelectedId != "" && _cards.ContainsKey(vm.SelectedId) ? vm.SelectedId : vm.Campaigns.FirstOrDefault()?.Id ?? "";
        Select(start);
        Shell.FocusSoon(start != "" ? _cards[start] : add);
    }

    void Select(string id)
    {
        if (_selected == id) return;
        _selected = id;
        foreach (var (cid, card) in _cards) card.SetSelected(cid == id);
        UiServices.PlaySound("ui.hover");
    }

    void AskDelete(CampaignCardVm c)
    {
        var dlg = new ModalDialog(Loc.T("shell.shelf.delete_title", c.Title), Loc.T("shell.shelf.delete_body", c.Title, c.Day, c.Playtime), "trash", FrameStyle.Glass, 520)
            .AddButton("cancel", Loc.T("shell.common.keep"), ButtonStyle.Primary, cancel: true)
            .AddButton("delete", Loc.T("shell.common.delete_forever"), ButtonStyle.Danger, icon: "trash");
        dlg.Closed += id =>
        {
            if (id == "delete") DeleteConfirmed?.Invoke(c.Id);
            else if (_cards.TryGetValue(c.Id, out var card)) Shell.FocusSoon(card);
        };
        AddChild(dlg);
    }

    /// <summary>Open the delete confirmation for a campaign (also bound to the Delete key).</summary>
    public void RequestDelete(string id)
    {
        var c = _vm?.Campaigns.FirstOrDefault(x => x.Id == id);
        if (c != null) AskDelete(c);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Shell.IsBack(e)) { GetViewport().SetInputAsHandled(); Back?.Invoke(); }
    }
}

/// <summary>One campaign card (or, with a null model, the "New adventure" card).</summary>
public partial class ShelfCard : PanelContainer
{
    public event Action? Play, Delete;
    readonly CampaignCardVm? _c;
    Control? _actions;
    Label? _quote;
    bool _selected;
    const float W = 318;

    public ShelfCard(CampaignCardVm? c)
    {
        _c = c;
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        CustomMinimumSize = new Vector2(W, c == null ? 420 : 0);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        ApplyStyle();
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        if (c == null) BuildNew(); else Build(c);
        FocusEntered += () => { _selected = true; ApplyStyle(); };
        FocusExited += () => { if (_c == null) { _selected = false; ApplyStyle(); } };
    }

    void ApplyStyle()
    {
        var tint = _c != null ? Shell.ThemeTint(_c.Theme) : UiTheme.Brass;
        StyleBoxFlat sb;
        if (_c == null)
        {
            sb = UiTheme.Box(UiTheme.Night1.A(_selected ? 0.8f : 0.45f), (_selected ? UiTheme.BrassBright : UiTheme.BrassDim).A(_selected ? 1f : 0.6f), 1, 4, 0, 0);
        }
        else
        {
            sb = UiTheme.Box(UiTheme.Night1.A(0.96f), _selected ? UiTheme.BrassBright : UiTheme.BrassDim.A(0.6f), _selected ? 2 : 1, 4, 0, 0);
            sb.ShadowColor = _selected ? tint.A(0.45f) : Colors.Black.A(0.5f);
            sb.ShadowSize = _selected ? 26 : 14; sb.ShadowOffset = new Vector2(0, _selected ? 0 : 6);
        }
        AddThemeStyleboxOverride("panel", sb);
        Modulate = _selected || _c == null ? Colors.White : new Color(0.82f, 0.82f, 0.86f);
    }

    public void SetSelected(bool on)
    {
        _selected = on;
        ApplyStyle();
        if (_actions != null) _actions.Visible = on;
        if (_quote != null) { _quote.TextOverrunBehavior = on ? TextServer.OverrunBehavior.NoTrimming : TextServer.OverrunBehavior.TrimEllipsis; _quote.MaxLinesVisible = on ? -1 : 2; }
    }

    void Build(CampaignCardVm c)
    {
        var tint = Shell.ThemeTint(c.Theme);
        var v = UiKit.VBox(0);
        AddChild(v);
        v.AddChild(new ShelfCardHeader(c, tint));
        var body = UiKit.VBox(UiTheme.S3);
        v.AddChild(UiKit.Margin(body, 22, 16, 22, 20));

        var title = UiKit.Label(c.Title, TextStyle.H2, UiTheme.Text, true);
        title.AddThemeFontSizeOverride("font_size", 22);
        body.AddChild(title);
        body.AddChild(UiKit.HBox(6, UiKit.Icon("place", 15, tint.Lerp(UiTheme.Text, 0.3f)), UiKit.Label(c.Location, TextStyle.Body, UiTheme.TextDim)));

        var facts = UiKit.HBox(UiTheme.S4);
        void Fact(string caption, string value)
        {
            var num = UiKit.Label(value, TextStyle.Number); num.AddThemeFontSizeOverride("font_size", 18);
            facts.AddChild(UiKit.VBox(0, UiKit.Caps(caption, null, true), num));
        }
        Fact(Loc.T("shell.shelf.day"), c.Day.ToString());
        Fact(Loc.T("shell.shelf.level"), c.Level.ToString());
        Fact(Loc.T("shell.shelf.played"), c.Playtime);
        body.AddChild(facts);

        var party = UiKit.HBox(6);
        foreach (var p in c.Party)
        {
            var pf = new PortraitFrame(46, UiServices.Portrait(p.PortraitKey), p.Name) { Dimmed = p.Dead, Ring = p.Dead ? UiTheme.TextFaint : UiTheme.Brass, RingWidth = 1.5f };
            UiKit.Tip(pf, new Tip(p.Name, "", p.Dead ? Loc.T("shell.shelf.fallen") : ""));
            party.AddChild(pf);
        }
        body.AddChild(party);
        body.AddChild(new Divider(UiTheme.BrassDeep, false));
        body.AddChild(UiKit.Caps(Loc.T("shell.shelf.last_decision"), null, true));
        _quote = UiKit.Label("“" + c.LastDecision + "”", TextStyle.Narration, UiTheme.Text, true);
        _quote.AddThemeFontOverride("font", UiTheme.NarrationItalic());
        _quote.AddThemeFontSizeOverride("font_size", 18);
        _quote.MaxLinesVisible = 2;
        _quote.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        body.AddChild(_quote);
        body.AddChild(UiKit.Label(c.LastPlayed, TextStyle.Small, UiTheme.TextFaint));

        var play = UiKit.Button(Loc.T(c.Finished ? "shell.shelf.revisit" : "shell.shelf.play"), ButtonStyle.Primary, "play", () => Play?.Invoke()).Expand();
        var del = UiKit.IconButton("trash", 38, ButtonStyle.Normal, () => Delete?.Invoke(), new Tip(Loc.T("shell.shelf.delete"), "", "", "Del"));
        play.FocusMode = FocusModeEnum.None; del.FocusMode = FocusModeEnum.None;
        _actions = UiKit.VBox(0, UiKit.Spacer(4, false), UiKit.HBox(UiTheme.S2, play, del));
        _actions.Visible = false;
        body.AddChild(_actions);
    }

    void BuildNew()
    {
        var v = UiKit.VBox(UiTheme.S3);
        v.Alignment = BoxContainer.AlignmentMode.Center;
        var icon = UiKit.Icon("plus", 54, UiTheme.Brass);
        var t = UiKit.Label(Loc.T("shell.shelf.new"), TextStyle.H2, UiTheme.BrassBright); t.HorizontalAlignment = HorizontalAlignment.Center;
        var s = UiKit.Label(Loc.T("shell.shelf.new_sub"), TextStyle.Narration, UiTheme.TextDim, true); s.HorizontalAlignment = HorizontalAlignment.Center;
        s.AddThemeFontOverride("font", UiTheme.NarrationItalic()); s.AddThemeFontSizeOverride("font_size", 18);
        v.AddChild(icon); v.AddChild(t); v.AddChild(s);
        AddChild(UiKit.Margin(v, 30, 30, 30, 30));
    }

    public override void _Draw()
    {
        if (_c != null) return;
        // dashed inner border for the "new" card
        var r = new Rect2(Vector2.Zero, Size).Grow(-9);
        var col = UiTheme.Brass.A(_selected ? 0.7f : 0.35f);
        DrawDashedLine(r.Position, new Vector2(r.End.X, r.Position.Y), col, 1f, 7f);
        DrawDashedLine(new Vector2(r.End.X, r.Position.Y), r.End, col, 1f, 7f);
        DrawDashedLine(r.End, new Vector2(r.Position.X, r.End.Y), col, 1f, 7f);
        DrawDashedLine(new Vector2(r.Position.X, r.End.Y), r.Position, col, 1f, 7f);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            if (HasFocus() && (mb.DoubleClick || _c == null)) Play?.Invoke(); else GrabFocus();
            AcceptEvent();
        }
        else if (e is InputEventKey { Pressed: true, Echo: false } k)
        {
            if (k.Keycode is Key.Enter or Key.KpEnter or Key.Space) { UiServices.PlaySound("ui.confirm"); Play?.Invoke(); AcceptEvent(); }
            else if (k.Keycode is Key.Delete or Key.Backspace && _c != null) { Delete?.Invoke(); AcceptEvent(); }
        }
    }
}

/// <summary>Tinted banner at the top of a campaign card: theme colour wash, a large faint glyph, status chip.</summary>
public partial class ShelfCardHeader : Control
{
    readonly CampaignCardVm _c;
    readonly Color _tint;
    public ShelfCardHeader(CampaignCardVm c, Color tint)
    {
        _c = c; _tint = tint;
        CustomMinimumSize = new Vector2(0, 104);
        MouseFilter = MouseFilterEnum.Ignore;
        if (c.Finished)
        {
            var chip = UiKit.Chip(Loc.T("shell.shelf.finished"), "crown", UiTheme.BrassBright, true);
            chip.Position = new Vector2(16, 14);
            AddChild(chip);
        }
    }

    public override void _Draw()
    {
        var r = new Rect2(2, 2, Size.X - 4, Size.Y - 2);
        var pts = new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) };
        var top = _tint.Darkened(0.25f).A(0.95f); var bottom = UiTheme.Night1.A(0.0f);
        DrawRect(r, UiTheme.Night2);
        DrawPolygon(pts, new[] { top, _tint.Darkened(0.55f).A(0.9f), bottom, _tint.Darkened(0.5f).A(0.25f) });
        var tex = Icons.Get(_c.ThemeIcon);
        float s = 118;
        DrawTextureRect(tex, new Rect2(Size.X - s - 6, (Size.Y - s) / 2 + 14, s, s), false, Colors.White.A(0.13f));
        DrawTextureRect(tex, new Rect2(Size.X - 58, 18, 34, 34), false, _tint.Lerp(Colors.White, 0.6f).A(0.9f));
        DrawLine(new Vector2(2, Size.Y - 0.5f), new Vector2(Size.X - 2, Size.Y - 0.5f), _tint.A(0.5f), 1f);
    }
}
