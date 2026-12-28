using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Checkpoint browser: the campaign's saves as a timeline with branches (newest at the top, one lane per
/// branch, forks drawn as lines), and a detail pane with Load / Branch from here / Delete. ↑/↓ move along the
/// timeline, Enter loads, Esc closes. Loading never discards later checkpoints; that is stated in the pane.
/// </summary>
public partial class SaveBrowser : Control
{
    public event Action<string>? LoadRequested, BranchRequested, DeleteConfirmed;
    public event Action? Closed;

    SaveTimelineVm? _vm;
    VBoxContainer _list = null!, _detail = null!;
    SaveGraph _graph = null!;
    Label _subtitle = null!;
    string _selected = "";
    readonly Dictionary<string, Button> _rows = new();
    public const float RowH = 70;
    public static readonly Color[] LaneColors = { UiTheme.Brass, UiTheme.Azure, UiTheme.Verdigris, UiTheme.Violet, UiTheme.Ember };
    public static Color LaneColor(int lane) => LaneColors[((lane % LaneColors.Length) + LaneColors.Length) % LaneColors.Length];

    public static string KindIcon(string kind) => kind switch
    {
        "auto" => "clock", "manual" => "save", "scene" => "place", "combat" => "attack", "death" => "skull", "ending" => "crown", "rest" => "rest", _ => "save",
    };

    public SaveBrowser()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public void SetModel(SaveTimelineVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Vignette, 1.1f));
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var frame = new Frame(FrameStyle.Glass, 34, 26) { CustomMinimumSize = new Vector2(1340, 780) };
        center.AddChild(frame);
        var v = UiKit.VBox(UiTheme.S3);
        frame.AddChild(v);
        _subtitle = UiKit.Label("", TextStyle.Small, UiTheme.TextDim);
        var close = UiKit.IconButton("close", 34, ButtonStyle.Ghost, () => Closed?.Invoke(), new Tip(Loc.T("shell.common.close"), "", "", "Esc"));
        v.AddChild(UiKit.HBox(UiTheme.S3, UiKit.Icon("branch", 26, UiTheme.Brass), UiKit.VBox(0, UiKit.Label(Loc.T("shell.saves.title"), TextStyle.H2, UiTheme.BrassBright), _subtitle), UiKit.Spacer(), close));
        v.AddChild(new Divider());

        var h = UiKit.HBox(UiTheme.S5);
        h.SizeFlagsVertical = SizeFlags.ExpandFill;
        v.AddChild(h);

        var stack = new Control { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list = UiKit.VBox(0);
        _list.SetAnchorsAndOffsetsPreset(LayoutPreset.TopWide);
        _graph = new SaveGraph();
        stack.AddChild(_list);
        stack.AddChild(_graph);
        var scroll = UiKit.Scroll(stack);
        scroll.FollowFocus = true;
        h.AddChild(scroll);
        _stack = stack;

        var side = new Frame(FrameStyle.Inset, 24, 22) { CustomMinimumSize = new Vector2(400, 0) };
        _detail = UiKit.VBox(UiTheme.S3);
        side.AddChild(_detail);
        h.AddChild(side);

        var hints = UiKit.HBox(UiTheme.S2,
            UiKit.Key("↑"), UiKit.Key("↓"), UiKit.Label(Loc.T("shell.hint.select"), TextStyle.Small), UiKit.Spacer(14, false),
            UiKit.Key("Enter"), UiKit.Label(Loc.T("shell.hint.load"), TextStyle.Small), UiKit.Spacer(14, false),
            UiKit.Key("Esc"), UiKit.Label(Loc.T("shell.hint.close"), TextStyle.Small));
        v.AddChild(hints);
        if (_vm != null) Fill();
    }

    Control _stack = null!;

    void Fill()
    {
        var vm = _vm!;
        foreach (var c in _list.GetChildren()) { _list.RemoveChild(c); c.QueueFree(); }
        _rows.Clear();
        var ordered = vm.Nodes.Reverse().ToList();           // newest first
        int lanes = vm.Nodes.Count == 0 ? 1 : vm.Nodes.Max(n => n.Lane) + 1;
        int branches = vm.Nodes.Select(n => n.Lane).Distinct().Count();
        _subtitle.Text = Loc.T("shell.saves.subtitle", vm.CampaignTitle, vm.Nodes.Count, branches);
        float gutter = 34 + lanes * 34;
        var group = new ButtonGroup();
        var seenLane = new HashSet<int>();
        // the first (oldest) node of each lane > 0 carries the branch label; find them
        var firstOfLane = vm.Nodes.GroupBy(n => n.Lane).ToDictionary(g => g.Key, g => g.First().Id);
        foreach (var n in ordered)
        {
            var b = new Button { ToggleMode = true, ButtonGroup = group, CustomMinimumSize = new Vector2(0, RowH), FocusMode = FocusModeEnum.All, MouseDefaultCursorShape = CursorShape.PointingHand, ClipContents = true };
            var norm = new StyleBoxFlat { BgColor = Colors.Transparent };
            var hov = new StyleBoxFlat { BgColor = UiTheme.Night4.A(0.35f) }; hov.SetCornerRadiusAll(3);
            var sel = new StyleBoxFlat { BgColor = UiTheme.Brass.A(0.13f), BorderColor = UiTheme.Brass.A(0.7f) }; sel.SetBorderWidthAll(1); sel.SetCornerRadiusAll(3);
            b.AddThemeStyleboxOverride("normal", norm); b.AddThemeStyleboxOverride("hover", hov);
            b.AddThemeStyleboxOverride("pressed", sel); b.AddThemeStyleboxOverride("hover_pressed", sel);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

            bool head = n.Id == vm.HeadId;
            var lane = LaneColor(n.Lane);
            var when = UiKit.Caps(Loc.T("shell.saves.day_time", n.Day, n.TimeOfDay), head ? UiTheme.BrassBright : UiTheme.Brass);
            var loc = UiKit.Label(n.Location, TextStyle.Body, UiTheme.Text);
            loc.AddThemeFontOverride("font", UiTheme.Body(600));
            var top = UiKit.HBox(UiTheme.S3, when, loc);
            if (head) top.AddChild(UiKit.Chip(Loc.T("shell.saves.you_are_here"), "place", UiTheme.BrassBright, true));
            if (n.Lane > 0 && firstOfLane[n.Lane] == n.Id) top.AddChild(UiKit.Chip(n.BranchName, "branch", lane));
            var dec = UiKit.Label(n.Decision, TextStyle.Narration, UiTheme.TextDim);
            dec.AddThemeFontOverride("font", UiTheme.NarrationItalic()); dec.AddThemeFontSizeOverride("font_size", 18);
            dec.ClipText = true; dec.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; dec.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var text = UiKit.VBox(1, top, dec);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill; text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var kind = UiKit.Icon(KindIcon(n.Kind), 18, UiTheme.TextFaint);
            var real = UiKit.Label(n.RealTime, TextStyle.Small, UiTheme.TextFaint);
            real.CustomMinimumSize = new Vector2(120, 0); real.HorizontalAlignment = HorizontalAlignment.Right;
            var row = UiKit.HBox(UiTheme.S3, text, real, kind);
            row.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            row.OffsetLeft = gutter; row.OffsetRight = -14;
            b.AddChild(row);
            b.Pressed += () => Select(n.Id);
            b.FocusEntered += () => { if (_selected != n.Id) { b.SetPressedNoSignal(true); Select(n.Id); } };
            b.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, DoubleClick: true, ButtonIndex: MouseButton.Left }) LoadRequested?.Invoke(n.Id);
                if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Delete }) AskDelete(n);
            };
            _rows[n.Id] = b;
            _list.AddChild(b);
        }
        _stack.CustomMinimumSize = new Vector2(0, ordered.Count * RowH);
        _graph.Set(ordered, vm.HeadId);
        _graph.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _selected = "";
        var start = vm.SelectedId != "" && _rows.ContainsKey(vm.SelectedId) ? vm.SelectedId : vm.HeadId;
        if (_rows.TryGetValue(start, out var sb)) { sb.SetPressedNoSignal(true); Select(start); Shell.FocusSoon(sb); }
    }

    void Select(string id)
    {
        if (_selected == id) return;
        _selected = id;
        _graph.Selected = id;
        UiServices.PlaySound("ui.hover");
        var n = _vm!.Nodes.First(x => x.Id == id);
        bool head = id == _vm.HeadId;
        var lane = LaneColor(n.Lane);
        foreach (var c in _detail.GetChildren()) { _detail.RemoveChild(c); c.QueueFree(); }

        var tile = new PanelContainer { CustomMinimumSize = new Vector2(0, 132) };
        var tsb = UiTheme.Box(lane.Darkened(0.72f), lane.A(0.6f), 1, 3, 0, 0);
        tile.AddThemeStyleboxOverride("panel", tsb);
        var glyph = UiKit.Icon(KindIcon(n.Kind), 64, lane.Lerp(Colors.White, 0.45f));
        tile.AddChild(glyph);
        _detail.AddChild(tile);

        var chips = UiKit.HBox(6, UiKit.Chip(n.BranchName, "branch", lane), UiKit.Chip(Loc.T("shell.saves.kind." + n.Kind), KindIcon(n.Kind), UiTheme.Steel));
        _detail.AddChild(chips);
        _detail.AddChild(UiKit.Label(n.Location, TextStyle.H2, UiTheme.Text, true));
        _detail.AddChild(UiKit.Caps(Loc.T("shell.saves.day_time", n.Day, n.TimeOfDay)));
        _detail.AddChild(new Divider(UiTheme.BrassDeep, false));
        _detail.AddChild(UiKit.Caps(Loc.T("shell.saves.decided"), null, true));
        var dec = UiKit.Label("“" + n.Decision + "”", TextStyle.Narration, UiTheme.Text, true);
        dec.AddThemeFontOverride("font", UiTheme.NarrationItalic());
        _detail.AddChild(dec);
        _detail.AddChild(UiKit.Label(Loc.T("shell.saves.meta", n.RealTime, n.Playtime), TextStyle.Small, UiTheme.TextFaint));
        _detail.AddChild(UiKit.Spacer());
        if (head) _detail.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Icon("place", 16, UiTheme.BrassBright), UiKit.Label(Loc.T("shell.saves.head_note"), TextStyle.Small, UiTheme.BrassBright, true)));
        else _detail.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Icon("info", 16, UiTheme.TextFaint), UiKit.Label(Loc.T("shell.saves.load_note"), TextStyle.Small, UiTheme.TextDim, true)));
        var load = UiKit.Button(Loc.T(head ? "shell.saves.resume" : "shell.saves.load"), ButtonStyle.Primary, "play", () => LoadRequested?.Invoke(id));
        var branch = UiKit.Button(Loc.T("shell.saves.branch"), ButtonStyle.Normal, "branch", () => BranchRequested?.Invoke(id)).Expand();
        UiKit.Tip(branch, new Tip(Loc.T("shell.saves.branch"), UiKit.Esc(Loc.T("shell.saves.branch_tip"))));
        var del = UiKit.IconButton("trash", 38, ButtonStyle.Danger, () => AskDelete(n), new Tip(Loc.T("shell.saves.delete"), "", "", "Del"));
        _detail.AddChild(load);
        _detail.AddChild(UiKit.HBox(UiTheme.S2, branch, del));
    }

    void AskDelete(SaveNodeVm n)
    {
        int children = _vm!.Nodes.Count(x => x.ParentId == n.Id);
        string body = Loc.T("shell.saves.delete_body", n.Day, n.TimeOfDay, n.Location) + (children > 0 ? "\n\n" + Loc.T("shell.saves.delete_children") : "");
        var dlg = new ModalDialog(Loc.T("shell.saves.delete_title"), body, "trash", FrameStyle.Glass, 520)
            .AddButton("cancel", Loc.T("shell.common.keep"), ButtonStyle.Primary, cancel: true)
            .AddButton("delete", Loc.T("shell.common.delete_forever"), ButtonStyle.Danger, icon: "trash");
        dlg.Closed += id => { if (id == "delete") DeleteConfirmed?.Invoke(n.Id); else Shell.FocusSoon(_rows.GetValueOrDefault(n.Id)); };
        AddChild(dlg);
    }

    /// <summary>Open the delete confirmation for a checkpoint.</summary>
    public void RequestDelete(string id) { var n = _vm?.Nodes.FirstOrDefault(x => x.Id == id); if (n != null) AskDelete(n); }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Shell.IsBack(e)) { GetViewport().SetInputAsHandled(); Closed?.Invoke(); }
        else if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter } && _selected != "" && GetViewport().GuiGetFocusOwner() is Button fb && _rows.ContainsValue(fb))
        { GetViewport().SetInputAsHandled(); LoadRequested?.Invoke(_selected); }
    }
}

/// <summary>The branch graph drawn over the checkpoint rows: lanes, fork curves, nodes, the current head.</summary>
public partial class SaveGraph : Control
{
    List<SaveNodeVm> _rows = new();
    string _head = "", _selected = "";
    public string Selected { get => _selected; set { _selected = value; QueueRedraw(); } }
    public SaveGraph() { MouseFilter = MouseFilterEnum.Ignore; }

    public void Set(List<SaveNodeVm> rowsNewestFirst, string head) { _rows = rowsNewestFirst; _head = head; QueueRedraw(); }

    static Vector2 Pos(int row, int lane) => new(34 + lane * 34, row * SaveBrowser.RowH + SaveBrowser.RowH / 2f);

    public override void _Draw()
    {
        var index = new Dictionary<string, int>();
        for (int i = 0; i < _rows.Count; i++) index[_rows[i].Id] = i;
        // edges first
        for (int i = 0; i < _rows.Count; i++)
        {
            var n = _rows[i];
            if (n.ParentId == null || !index.TryGetValue(n.ParentId, out int pi)) continue;
            var p = _rows[pi];
            var a = Pos(i, n.Lane); var b = Pos(pi, p.Lane);
            var col = SaveBrowser.LaneColor(n.Lane).A(0.85f);
            if (n.Lane == p.Lane) DrawLine(a, b, col, 2f, true);
            else
            {
                var turn = new Vector2(a.X, b.Y - SaveBrowser.RowH * 0.55f);
                DrawLine(a, turn, col, 2f, true);
                const int steps = 14;
                var pts = new Vector2[steps + 1];
                for (int k = 0; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    var c1 = new Vector2(turn.X, b.Y - 4); var c2 = new Vector2(a.X + (b.X - a.X) * 0.4f, b.Y);
                    pts[k] = turn.BezierInterpolate(c1, c2, b, t);
                }
                DrawPolyline(pts, col, 2f, true);
            }
        }
        for (int i = 0; i < _rows.Count; i++)
        {
            var n = _rows[i];
            var c = Pos(i, n.Lane);
            var col = SaveBrowser.LaneColor(n.Lane);
            bool head = n.Id == _head, sel = n.Id == _selected;
            if (head) for (int g = 4; g >= 1; g--) DrawCircle(c, 9 + g * 2.6f, UiTheme.BrassBright.A(0.07f), true, -1, true);
            DrawCircle(c, head ? 9.5f : 7.5f, UiTheme.Night0, true, -1, true);
            DrawCircle(c, head ? 7f : 5f, head ? UiTheme.BrassBright : n.Kind == "death" ? UiTheme.Blood : col, true, -1, true);
            DrawArc(c, head ? 9.5f : 7.5f, 0, Mathf.Tau, 28, sel ? Colors.White : col, sel ? 2f : 1.4f, true);
        }
    }
}
