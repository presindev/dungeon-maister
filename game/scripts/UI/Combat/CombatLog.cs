using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The combat log. Collapsed: a header and the last two lines. Expanded: filter chips and a scrolling list
/// grouped by round and turn; a line with a roll opens to its dice breakdown (natural d20, the discarded die,
/// every labelled modifier, total vs AC/DC, damage dice) and a rule reference link.
/// Outcomes carry a word tag (HIT / MISS / CRIT / SAVED / FAILED) and a category glyph, so nothing depends on
/// colour alone. Anchor it bottom-right with both grow directions set to Begin: it grows up when expanded.
/// </summary>
public partial class CombatLog : Control
{
    public event Action<string>? RuleRequested;
    public event Action<bool>? ExpandedChanged;

    public float PanelWidth { get; set; } = 322;
    public float ExpandedListHeight { get; set; } = 330;

    CombatLogVm _vm = new(Array.Empty<CombatLogEntryVm>());
    bool _expanded;
    string _filter = "all";
    readonly HashSet<string> _open = new();
    Frame? _frame;
    ScrollContainer? _scroll;

    public CombatLog() { MouseFilter = MouseFilterEnum.Ignore; }

    public bool Expanded { get => _expanded; set { if (_expanded == value) return; _expanded = value; Rebuild(); ExpandedChanged?.Invoke(value); } }
    /// <summary>"all", "attack", "save", "damage" or "condition".</summary>
    public string Filter { get => _filter; set { _filter = value; Rebuild(); } }

    public void SetModel(CombatLogVm vm) { _vm = vm; Rebuild(); }

    public void Append(CombatLogEntryVm entry)
    {
        _vm = new CombatLogVm(_vm.Entries.Append(entry).ToList());
        Rebuild();
    }

    /// <summary>Open or close the breakdown of one entry.</summary>
    public void ToggleEntry(string id, bool? open = null)
    {
        bool want = open ?? !_open.Contains(id);
        if (want) _open.Add(id); else _open.Remove(id);
        bool atEnd = true;
        if (_scroll != null) { var b = _scroll.GetVScrollBar(); atEnd = b.Value >= b.MaxValue - b.Page - 6; }
        Rebuild(atEnd);
    }

    void Rebuild(bool scrollToEnd = true)
    {
        int keepScroll = _scroll?.ScrollVertical ?? 0;
        if (_frame != null) { RemoveChild(_frame); _frame.QueueFree(); }
        _scroll = null;
        _frame = new Frame(FrameStyle.GlassPlain, 12, 9) { CustomMinimumSize = new Vector2(PanelWidth, 0) };
        var v = UiKit.VBox(6);
        _frame.AddChild(v);

        int round = _vm.Entries.Count > 0 ? _vm.Entries[^1].Round : 0;
        var toggle = UiKit.IconButton(_expanded ? "chevron_down" : "chevron_up", 26, ButtonStyle.Ghost, () => { UiServices.PlaySound(_expanded ? "ui.close" : "ui.open"); Expanded = !_expanded; },
            new Tip(Loc.T(_expanded ? "combat.log.collapse" : "combat.log.expand")));
        var head = UiKit.HBox(8, UiKit.Icon("d20", 16, UiTheme.Brass), UiKit.Label(Loc.T("combat.log.title").ToUpperInvariant(), TextStyle.Caps));
        if (round > 0) head.AddChild(UiKit.Label("·  " + Loc.T("combat.round_n", round), TextStyle.Tiny, UiTheme.TextFaint));
        head.AddChild(UiKit.Spacer());
        head.AddChild(toggle);
        v.AddChild(head);

        if (!_expanded)
        {
            foreach (var e in _vm.Entries.TakeLast(2)) v.AddChild(Line(e, false));
        }
        else
        {
            var chips = UiKit.HBox(2);
            foreach (var f in new[] { "all", "attack", "save", "damage", "condition" })
            {
                string id = f;
                var b = UiKit.Button(Loc.T("combat.log.filter." + f), ButtonStyle.Tab, "", () => Filter = id);
                b.ToggleMode = true; b.ButtonPressed = _filter == f;
                b.AddThemeFontSizeOverride("font_size", 10);
                foreach (var s in new[] { "normal", "hover", "pressed" })
                {
                    var sb = (StyleBoxFlat)b.GetThemeStylebox(s, "ButtonTab").Duplicate();
                    sb.ContentMarginLeft = sb.ContentMarginRight = 7; sb.ContentMarginTop = sb.ContentMarginBottom = 4;
                    b.AddThemeStyleboxOverride(s, sb);
                }
                chips.AddChild(b);
            }
            v.AddChild(chips);
            var list = UiKit.VBox(3);
            int lastRound = -1; string lastTurn = "\0";
            foreach (var e in _vm.Entries)
            {
                if (_filter != "all" && e.Category != _filter) continue;
                if (e.Round != lastRound)
                {
                    lastRound = e.Round; lastTurn = "\0";
                    var rh = UiKit.HBox(8, new Divider(UiTheme.BrassDeep, false) { SizeFlagsVertical = SizeFlags.ShrinkCenter }, UiKit.Caps(Loc.T("combat.round_n", e.Round), UiTheme.Brass), new Divider(UiTheme.BrassDeep, false) { SizeFlagsVertical = SizeFlags.ShrinkCenter });
                    list.AddChild(UiKit.Margin(rh, 0, list.GetChildCount() > 0 ? 6 : 0, 0, 0));
                }
                if (e.TurnOwner != lastTurn)
                {
                    lastTurn = e.TurnOwner;
                    var col = InitiativeRibbon.SideColor(e.Side);
                    var th = UiKit.HBox(6, UiKit.Icon(e.Side == "party" ? "reaction" : e.Side == "hostile" ? "bonus" : "dot", 8, col), UiKit.Caps(Loc.T("combat.log.turn_of", e.TurnOwner), col.Lerp(UiTheme.Text, 0.3f)));
                    ((Label)th.GetChild(1)).AddThemeFontSizeOverride("font_size", 10);
                    if (e.Side == "hostile") ((TextureRect)th.GetChild(0)).FlipV = true;
                    list.AddChild(UiKit.Margin(th, 0, 3, 0, 0));
                }
                list.AddChild(Line(e, true));
            }
            if (list.GetChildCount() == 0) list.AddChild(UiKit.Label(Loc.T("combat.log.empty"), TextStyle.Small, UiTheme.TextFaint));
            _scroll = UiKit.Scroll(UiKit.Margin(list, 0, 0, 8, 0));
            _scroll.CustomMinimumSize = new Vector2(0, ExpandedListHeight);
            _scroll.SizeFlagsVertical = SizeFlags.Fill;
            v.AddChild(_scroll);
        }

        AddChild(_frame);
        CombatUiExt.Wrap(this, _frame);
        if (_scroll != null)
        {
            var sc = _scroll; var bar = sc.GetVScrollBar();
            void Apply() { if (IsInstanceValid(sc)) sc.ScrollVertical = scrollToEnd ? (int)bar.MaxValue : keepScroll; }
            bar.Changed += Apply;
            Callable.From(Apply).CallDeferred();
        }
    }

    static string CategoryIcon(string cat) => cat switch { "attack" => "attack", "save" => "abjuration", "damage" => "heart", "condition" => "stunned", _ => "dot" };

    static (string word, Color col) OutcomeTag(string o) => o switch
    {
        "hit" => (Loc.T("combat.log.hit"), UiTheme.Success), "crit" => (Loc.T("combat.log.crit"), UiTheme.Crit), "miss" => (Loc.T("combat.log.miss"), UiTheme.TextDim),
        "saved" => (Loc.T("combat.log.saved"), UiTheme.Verdigris), "failed" => (Loc.T("combat.log.failed"), UiTheme.Failure), _ => ("", UiTheme.TextDim),
    };

    Control Line(CombatLogEntryVm e, bool interactive)
    {
        bool hasDetail = e.Roll != null || (e.Damage?.Count ?? 0) > 0 || e.RuleRef != "" || e.Detail != "";
        bool open = interactive && _open.Contains(e.Id);
        var row = new LogRow(interactive && hasDetail, open);
        var h = UiKit.HBox(7);
        var ic = UiKit.Icon(CategoryIcon(e.Category), 13, InitiativeRibbon.SideColor(e.Side).Lerp(UiTheme.Text, 0.25f));
        ic.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        h.AddChild(UiKit.Margin(ic, 0, 4, 0, 0));
        h.AddChild(UiKit.Rich(e.Summary, 15));
        var (word, col) = OutcomeTag(e.Outcome);
        if (word != "")
        {
            var tag = UiKit.Label(word.ToUpperInvariant(), TextStyle.Caps, col);
            tag.AddThemeFontSizeOverride("font_size", 10);
            tag.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            h.AddChild(UiKit.Margin(tag, 0, 4, 0, 0));
        }
        if (interactive && hasDetail)
        {
            var ch = UiKit.Icon(open ? "chevron_down" : "chevron_right", 11, UiTheme.TextFaint);
            ch.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            h.AddChild(UiKit.Margin(ch, 0, 5, 0, 0));
        }
        var body = UiKit.VBox(5, h);
        row.AddChild(body);
        if (interactive && hasDetail)
        {
            string id = e.Id;
            row.Pressed += () => { UiServices.PlaySound("ui.click"); ToggleEntry(id); };
        }
        if (open) body.AddChild(Detail(e));
        return row;
    }

    Control Detail(CombatLogEntryVm e)
    {
        var well = new Frame(FrameStyle.Inset, 10, 7);
        var v = UiKit.VBox(4);
        well.AddChild(v);
        if (e.Roll is { } r)
        {
            v.AddChild(UiKit.Caps(r.Label, UiTheme.TextDim));
            var sb = new System.Text.StringBuilder();
            sb.Append($"d20 [b]{UiKit.Col(r.Natural.ToString(), r.Natural == 20 ? UiTheme.Crit : r.Natural == 1 ? UiTheme.Failure : UiTheme.Text)}[/b]");
            if (r.Other > 0) sb.Append(UiKit.Col($" ({Loc.T("combat.log.other_die", r.Other)})", UiTheme.TextFaint));
            foreach (var m in r.Mods) sb.Append($"  {(m.Value >= 0 ? "+" : "−")} {Math.Abs(m.Value)} {UiKit.Col(UiKit.Esc(m.Label), UiTheme.TextDim)}");
            sb.Append($"  =  [b]{r.Total}[/b]  {UiKit.Col($"{Loc.T("combat.log.vs")} {r.TargetLabel} {r.Target}", UiTheme.TextDim)}");
            v.AddChild(UiKit.Rich(sb.ToString(), 14));
            if (r.Mode != "normal")
                v.AddChild(UiKit.HBox(6, UiKit.Chip(Loc.T("combat.mode." + r.Mode), r.Mode == "advantage" ? "chevron_up" : "chevron_down", r.Mode == "advantage" ? UiTheme.Success : UiTheme.Failure, true), UiKit.Label(r.Reason, TextStyle.Tiny).ShrinkV()));
        }
        foreach (var d in e.Damage ?? Array.Empty<LogDamageVm>())
        {
            var dc = UiTheme.DamageColor(d.Type);
            string rolls = d.Rolls.Count > 0 ? $" [{string.Join(", ", d.Rolls)}]" : "";
            string bonus = d.Bonus != 0 ? $" {(d.Bonus > 0 ? "+" : "−")} {Math.Abs(d.Bonus)}" : "";
            var line = UiKit.HBox(6, UiKit.Icon(Icons.Has(d.Type) ? d.Type : "attack", 13, dc),
                UiKit.Rich($"{d.Dice}{UiKit.Col(rolls, UiTheme.TextDim)}{bonus}  =  [b]{UiKit.Col($"{d.Total} {Loc.T("combat.dmg." + d.Type)}", dc)}[/b]{(d.Note != "" ? "  " + UiKit.Col(UiKit.Esc(d.Note), UiTheme.TextFaint) : "")}", 14));
            v.AddChild(line);
        }
        if (e.Detail != "") v.AddChild(UiKit.Rich(UiKit.Col(e.Detail, UiTheme.TextDim), 14));
        if (e.RuleRef != "")
        {
            string rref = e.RuleRef;
            var link = UiKit.Button(e.RuleLabel != "" ? e.RuleLabel : e.RuleRef, ButtonStyle.Ghost, "rule", () => RuleRequested?.Invoke(rref));
            link.AddThemeFontSizeOverride("font_size", 11);
            link.AddThemeConstantOverride("icon_max_width", 12);
            link.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            UiKit.Tip(link, new Tip(Loc.T("combat.log.open_rule")));
            v.AddChild(link);
        }
        return well;
    }
}

/// <summary>A log line: hover highlight, click to open its breakdown.</summary>
partial class LogRow : PanelContainer
{
    public event Action? Pressed;
    readonly bool _interactive;

    public LogRow(bool interactive, bool open)
    {
        _interactive = interactive;
        MouseFilter = interactive ? MouseFilterEnum.Stop : MouseFilterEnum.Ignore;
        if (interactive) { MouseDefaultCursorShape = CursorShape.PointingHand; FocusMode = FocusModeEnum.All; }
        var normal = UiTheme.Box(open ? UiTheme.Night3.A(0.45f) : Colors.Transparent, null, 0, 2, 5, 2);
        var hover = UiTheme.Box(UiTheme.Night4.A(0.5f), null, 0, 2, 5, 2);
        AddThemeStyleboxOverride("panel", normal);
        if (interactive)
        {
            MouseEntered += () => AddThemeStyleboxOverride("panel", hover);
            MouseExited += () => AddThemeStyleboxOverride("panel", normal);
            FocusEntered += () => AddThemeStyleboxOverride("panel", hover);
            FocusExited += () => AddThemeStyleboxOverride("panel", normal);
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (!_interactive) return;
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } || e.IsActionPressed("ui_accept")) { Pressed?.Invoke(); AcceptEvent(); }
    }
}
