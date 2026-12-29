using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The active character's action bar: portrait, action / bonus action / reaction markers, movement left, then
/// the legal actions grouped (attacks, spells, class features, common actions, items) and End Turn.
/// Renders an <see cref="ActionBarVm"/>; raises <see cref="ActionChosen"/>, <see cref="EndTurnRequested"/> and
/// <see cref="ActionHovered"/>. Number keys 1–9 press the slot with that hotkey and Space ends the turn, but only
/// through unhandled input, so typing in the composer never triggers them. Levelled spells open in a flyout above
/// the bar (lifted by <see cref="FlyoutLift"/> so the composer strip stays clear).
/// In <see cref="ActionBarMode.OtherTurn"/> / <see cref="ActionBarMode.WaitingForDm"/> the bar shrinks to a status plate.
/// </summary>
public partial class ActionBar : Control
{
    public event Action<string>? ActionChosen;
    public event Action? EndTurnRequested;
    /// <summary>Slot under the pointer or keyboard focus (null when none): hosts preview range/area in the world.</summary>
    public event Action<string?>? ActionHovered;

    /// <summary>Gap between the bar's top edge and the spell flyout (room for the composer).</summary>
    public float FlyoutLift { get; set; } = 64;
    public bool FlyoutOpen => _flyout != null;

    ActionBarVm? _vm;
    Control? _frame;
    Frame? _flyout;
    Control? _bookTile;
    Tween? _breath;
    readonly Dictionary<int, ActionSlot> _hotkeys = new();
    readonly Dictionary<string, Control> _slotById = new();

    public ActionBar() { MouseFilter = MouseFilterEnum.Ignore; }

    /// <summary>The control of a slot (for pinning its tooltip, tutorials, focus).</summary>
    public Control? SlotControl(string actionId) => _slotById.GetValueOrDefault(actionId);

    public void SetModel(ActionBarVm vm)
    {
        bool reopen = _flyout != null && vm.Mode == ActionBarMode.PlayerTurn;
        _vm = vm;
        _breath?.Kill(); _breath = null;
        CloseFlyout();
        if (_frame != null) { RemoveChild(_frame); _frame.QueueFree(); }
        _hotkeys.Clear(); _slotById.Clear(); _bookTile = null;
        _frame = vm.Mode == ActionBarMode.PlayerTurn ? BuildTurn(vm) : BuildStatus(vm);
        AddChild(_frame);
        CombatUiExt.Wrap(this, _frame);
        if (reopen) OpenFlyout();
    }

    // ── Player turn ────────────────────────────────────────────────────────────────────────────────────────
    Control BuildTurn(ActionBarVm vm)
    {
        var frame = new Frame(FrameStyle.Glass, 14, 11);
        var row = UiKit.HBox(5);
        frame.AddChild(row);

        // who + economy + movement
        var pf = new PortraitFrame(60, UiServices.Portrait(vm.PortraitKey), vm.ActorName) { Ring = UiTheme.BrassBright, Glow = UiTheme.Brass.A(0.8f), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        row.AddChild(pf);
        var who = UiKit.VBox(6);
        who.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var name = UiKit.Label(vm.ActorName.ToUpperInvariant(), TextStyle.H3, UiTheme.BrassBright);
        name.AddThemeFontSizeOverride("font_size", 14);
        name.ClipText = true; name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        name.CustomMinimumSize = new Vector2(132, 0);
        who.AddChild(name);
        var econ = UiKit.HBox(10);
        econ.AddChild(new EconomyMarker("action", vm.ActionAvailable, UiTheme.Verdigris, Loc.T("combat.cost.action"), Loc.T(vm.ActionAvailable ? "combat.econ.action_ready" : "combat.econ.action_used")));
        econ.AddChild(new EconomyMarker("bonus", vm.BonusAvailable, UiTheme.Ember, Loc.T("combat.cost.bonus"), Loc.T(vm.BonusAvailable ? "combat.econ.bonus_ready" : "combat.econ.bonus_used")));
        econ.AddChild(new EconomyMarker("reaction", vm.ReactionAvailable, UiTheme.Violet, Loc.T("combat.cost.reaction"), Loc.T(vm.ReactionAvailable ? "combat.econ.reaction_ready" : "combat.econ.reaction_used")));
        if (vm.AttacksLeft > 0)
        {
            var al = UiKit.Chip(Loc.T("combat.attacks_left", vm.AttacksLeft), "attack", UiTheme.Verdigris);
            al.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            econ.AddChild(al);
        }
        who.AddChild(econ);
        var move = new Bar { CustomMinimumSize = new Vector2(112, 15), Fill = new Color("#3f8f78"), TickEvery = 5, Caption = Loc.T("combat.move_ft", vm.MovementLeftFt, vm.MovementMaxFt), CaptionSize = 11, MouseFilter = MouseFilterEnum.Pass };
        move.Set(vm.MovementLeftFt, Math.Max(vm.MovementMaxFt, 1), 0, false);
        UiKit.Tip(move, new Tip(Loc.T("combat.movement"), Loc.T("combat.movement_tip"), "", "", "movement"));
        who.AddChild(UiKit.HBox(6, UiKit.Icon("movement", 15, UiTheme.Verdigris), move));
        if (vm.ConcentratingOn != "") who.AddChild(UiKit.HBox(5, UiKit.Icon("concentration", 13, UiTheme.Azure), UiKit.Label(vm.ConcentratingOn, TextStyle.Tiny, UiTheme.Azure)));
        else if (vm.SubLine != "") who.AddChild(UiKit.Label(vm.SubLine, TextStyle.Tiny));
        row.AddChild(UiKit.Margin(who, 6, 0, 2, 0));

        var slots = vm.Slots ?? Array.Empty<ActionSlotVm>();
        foreach (var group in new[] { "attack", "spell", "feature", "common", "item" })
        {
            var items = slots.Where(s => s.Group == group).ToList();
            if (items.Count == 0) continue;
            row.AddChild(new VSeparator());
            var col = UiKit.VBox(5);
            col.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            var lab = UiKit.Caps(Loc.T("combat.group." + group), null, true);
            lab.AddThemeFontSizeOverride("font_size", 10);
            col.AddChild(lab);
            var body = UiKit.HBox(5);
            var inBar = group == "spell" ? items.Where(s => s.SpellLevel <= 0).ToList() : items;
            if (inBar.Count > 0)
            {
                var grid = new GridContainer { Columns = Math.Max(1, (inBar.Count + 1) / 2), MouseFilter = MouseFilterEnum.Ignore };
                grid.AddThemeConstantOverride("h_separation", 5); grid.AddThemeConstantOverride("v_separation", 5);
                foreach (var s in inBar) grid.AddChild(MakeSlot(s, vm));
                body.AddChild(grid);
            }
            if (group == "spell" && items.Any(s => s.SpellLevel > 0))
            {
                var tile = new SpellbookTile(vm.SpellSlots ?? Array.Empty<CombatSpellSlotsVm>());
                tile.Pressed += ToggleFlyout;
                UiKit.Tip(tile, new Tip(Loc.T("combat.spellbook"), Loc.T("combat.spellbook_tip"), "", "", "spell"));
                _bookTile = tile;
                body.AddChild(tile);
            }
            col.AddChild(body);
            row.AddChild(col);
        }

        row.AddChild(new VSeparator());
        var end = UiKit.Button(Loc.T("combat.end_turn"), ButtonStyle.Primary, "end_turn", () => { UiServices.PlaySound("combat.end_turn"); EndTurnRequested?.Invoke(); });
        end.Disabled = !vm.CanEndTurn;
        end.CustomMinimumSize = new Vector2(112, 54);
        UiKit.Tip(end, new Tip(Loc.T("combat.end_turn"), Loc.T("combat.end_turn_tip")));
        var hint = UiKit.HBox(6, UiKit.Key(Loc.T("combat.key.space")));
        hint.Alignment = BoxContainer.AlignmentMode.Center;
        var endCol = UiKit.VBox(6, end, hint);
        endCol.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(UiKit.Margin(endCol, 4, 0, 0, 0));
        return frame;
    }

    ActionSlot MakeSlot(ActionSlotVm s, ActionBarVm vm)
    {
        var slot = new ActionSlot(s, s.Id == vm.SelectedActionId);
        slot.Chosen += () => Choose(s);
        slot.Hovered += on => ActionHovered?.Invoke(on ? s.Id : null);
        UiKit.Tip(slot, SlotTip(s));
        if (s.Hotkey is >= 1 and <= 9) _hotkeys[s.Hotkey] = slot;
        _slotById[s.Id] = slot;
        return slot;
    }

    void Choose(ActionSlotVm s)
    {
        if (!s.Enabled) { UiServices.PlaySound("ui.denied"); return; }
        UiServices.PlaySound("combat.action_select");
        ActionChosen?.Invoke(s.Id);
    }

    internal static string CostWord(string cost) => Loc.T(cost switch { "bonus" => "combat.cost.bonus", "reaction" => "combat.cost.reaction", "free" => "combat.cost.free", "attack" => "combat.cost.attack", _ => "combat.cost.action" });
    internal static Color CostColor(string cost) => cost switch { "bonus" => UiTheme.Ember, "reaction" => UiTheme.Violet, "free" => UiTheme.TextDim, _ => UiTheme.Verdigris };
    internal static string CostIcon(string cost) => cost switch { "bonus" => "bonus", "reaction" => "reaction", "free" => "ring", _ => "action" };

    static Tip SlotTip(ActionSlotVm s)
    {
        string sub = s.Subtitle != "" ? s.Subtitle : CostWord(s.Cost);
        var body = new List<string>();
        if (s.Preview != "") body.Add(s.Preview);
        if (s.RulesText != "") body.Add(UiKit.Col(s.RulesText, UiTheme.TextDim));
        var tags = new List<string>();
        if (s.Concentration) tags.Add(UiKit.Col(Loc.T("combat.concentration"), UiTheme.Azure));
        if (s.Ritual) tags.Add(Loc.T("combat.ritual"));
        if (s.UsesMax > 0) tags.Add(Loc.T("combat.uses", s.UsesLeft, s.UsesMax));
        if (tags.Count > 0) body.Add(string.Join("  ·  ", tags));
        if (s.Hotkey > 0) sub += $"  ·  [{s.Hotkey}]";
        return new Tip(s.Label, string.Join("\n", body), sub, s.Enabled ? s.Citation : s.DisabledReason, s.Icon, !s.Enabled);
    }

    // ── Spell flyout ───────────────────────────────────────────────────────────────────────────────────────
    public void ToggleFlyout() { if (_flyout != null) CloseFlyout(); else OpenFlyout(); }

    public void CloseFlyout()
    {
        if (_flyout == null) return;
        var f = _flyout; _flyout = null;
        RemoveChild(f); f.QueueFree();
    }

    public void OpenFlyout()
    {
        if (_vm == null || _frame == null || _flyout != null) return;
        var spells = (_vm.Slots ?? Array.Empty<ActionSlotVm>()).Where(s => s.Group == "spell" && s.SpellLevel > 0).ToList();
        if (spells.Count == 0) return;
        UiServices.PlaySound("ui.open");
        var fly = new Frame(FrameStyle.GlassPlain, 14, 12);
        var v = UiKit.VBox(8);
        fly.AddChild(v);
        v.AddChild(UiKit.HBox(8, UiKit.Icon("spell", 16, UiTheme.Brass), UiKit.Label(Loc.T("combat.spells_prepared").ToUpperInvariant(), TextStyle.Caps), UiKit.Spacer(), UiKit.Key("Esc")));
        foreach (var lvl in spells.Select(s => s.SpellLevel).Distinct().OrderBy(l => l))
        {
            var slots = _vm.SpellSlots?.FirstOrDefault(x => x.Level == lvl);
            var head = UiKit.HBox(8);
            head.AddChild(UiKit.Caps(Loc.T("combat.spell_level", lvl), UiTheme.TextDim));
            if (slots != null)
            {
                var pips = new Pips(slots.Max, slots.Left, PipShape.Diamond, UiTheme.Azure, 9) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
                head.AddChild(pips);
                head.AddChild(UiKit.Label(Loc.T("combat.slots_left", slots.Left, slots.Max), TextStyle.Tiny, slots.Left == 0 ? UiTheme.Failure : UiTheme.TextFaint));
            }
            var line = new Divider(UiTheme.BrassDeep, false) { SizeFlagsVertical = SizeFlags.ShrinkCenter };
            head.AddChild(line);
            v.AddChild(head);
            var grid = new GridContainer { Columns = 2 };
            grid.AddThemeConstantOverride("h_separation", 6); grid.AddThemeConstantOverride("v_separation", 3);
            foreach (var s in spells.Where(x => x.SpellLevel == lvl))
            {
                var r = new SpellRow(s, s.Id == _vm.SelectedActionId);
                r.Chosen += () => { if (s.Enabled) CloseFlyout(); Choose(s); };   // the list steps aside for target selection
                r.Hovered += on => ActionHovered?.Invoke(on ? s.Id : null);
                UiKit.Tip(r, SlotTip(s));
                _slotById[s.Id] = r;
                grid.AddChild(r);
            }
            v.AddChild(grid);
        }
        AddChild(fly);
        _flyout = fly;
        var size = fly.GetCombinedMinimumSize();
        fly.Size = size;
        float x = _bookTile != null ? _bookTile.GlobalPosition.X - GlobalPosition.X + _bookTile.Size.X / 2 - size.X / 2 : 0;
        x = Mathf.Clamp(x, 0, Mathf.Max(0, _frame.Size.X - size.X));
        fly.Position = new Vector2(x, -size.Y - FlyoutLift);
        Motion.SlideIn(fly, new Vector2(0, 14), Motion.Normal);
    }

    // ── Status plate (not the player's turn) ───────────────────────────────────────────────────────────────
    Control BuildStatus(ActionBarVm vm)
    {
        var frame = new Frame(FrameStyle.GlassPlain, 18, 10);
        var row = UiKit.HBox(12);
        frame.AddChild(row);
        bool waiting = vm.Mode == ActionBarMode.WaitingForDm;
        row.AddChild(new PortraitFrame(44, UiServices.Portrait(vm.PortraitKey), vm.ActorName) { Ring = waiting ? UiTheme.Brass : UiTheme.Steel, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var icon = UiKit.Icon(waiting ? "quill" : "end_turn", 18, waiting ? UiTheme.BrassBright : UiTheme.Ember);
        row.AddChild(icon);
        var text = UiKit.VBox(1);
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        text.AddChild(UiKit.Label(vm.StatusText != "" ? vm.StatusText : Loc.T(waiting ? "combat.waiting_dm" : "combat.acting", vm.ActorName), TextStyle.Body));
        text.AddChild(UiKit.Label(Loc.T(waiting ? "combat.waiting_dm_hint" : "combat.other_turn_hint"), TextStyle.Tiny, UiTheme.TextFaint));
        row.AddChild(text);
        row.AddChild(new VSeparator());
        var re = new EconomyMarker("reaction", vm.ReactionAvailable, UiTheme.Violet, Loc.T("combat.cost.reaction"), Loc.T(vm.ReactionAvailable ? "combat.econ.reaction_ready" : "combat.econ.reaction_used"));
        row.AddChild(UiKit.HBox(6, re, UiKit.Label(Loc.T(vm.ReactionAvailable ? "combat.reaction_ready_short" : "combat.reaction_used_short"), TextStyle.Tiny, vm.ReactionAvailable ? UiTheme.Violet.Lightened(0.2f) : UiTheme.TextFaint)));
        frame.Ready += () => _breath = Motion.Breathe(icon, 0.35f, 1f, 1.6f);
        return frame;
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (_vm == null || _vm.Mode != ActionBarMode.PlayerTurn || !IsVisibleInTree()) return;
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        var focus = GetViewport().GuiGetFocusOwner();
        if (focus is LineEdit or TextEdit) return;
        if (k.Keycode == Key.Escape && _flyout != null) { CloseFlyout(); GetViewport().SetInputAsHandled(); return; }
        if (k.Keycode == Key.Space && _vm.CanEndTurn && !k.CtrlPressed && !k.AltPressed && !k.MetaPressed)
        {
            UiServices.PlaySound("combat.end_turn");
            EndTurnRequested?.Invoke(); GetViewport().SetInputAsHandled(); return;
        }
        int n = k.Keycode is >= Key.Key1 and <= Key.Key9 ? (int)(k.Keycode - Key.Key0) : k.Keycode is >= Key.Kp1 and <= Key.Kp9 ? (int)(k.Keycode - Key.Kp0) : 0;
        if (n > 0 && !k.CtrlPressed && !k.AltPressed && !k.MetaPressed && _hotkeys.TryGetValue(n, out var slot))
        {
            slot.Press(); GetViewport().SetInputAsHandled();
        }
    }
}

/// <summary>Action / bonus action / reaction marker: the cost shape, lit when available, hollow and dim when spent.</summary>
partial class EconomyMarker : Control
{
    readonly string _icon; readonly bool _on; readonly Color _col;
    public EconomyMarker(string icon, bool on, Color col, string title, string state)
    {
        _icon = icon; _on = on; _col = col;
        CustomMinimumSize = new Vector2(20, 20);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Pass;
        UiKit.Tip(this, new Tip(title, state, "", "", icon));
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        if (_on)
        {
            DrawTextureRect(Icons.Get(_icon), r.Grow(2), false, _col.A(0.22f));
            DrawTextureRect(Icons.Get(_icon), r, false, _col);
        }
        else
        {
            DrawTextureRect(Icons.Get(_icon), r, false, UiTheme.Night4);
            DrawTextureRect(Icons.Get(_icon), r.Grow(-3.5f), false, UiTheme.Night1);
            DrawLine(new Vector2(3, Size.Y - 3), new Vector2(Size.X - 3, 3), UiTheme.TextFaint, 1.5f, true);
        }
    }
}

/// <summary>One square action button of the bar.</summary>
partial class ActionSlot : Control
{
    public event Action? Chosen;
    public event Action<bool>? Hovered;
    readonly ActionSlotVm _s; readonly bool _selected;
    bool _hover, _down;
    /// <summary>What the slot does, for tools that drive the interface with real pointer events.</summary>
    public string Label => _s.Label;
    public const float SlotSize = 40;

    public ActionSlot(ActionSlotVm s, bool selected)
    {
        _s = s; _selected = selected;
        CustomMinimumSize = new Vector2(SlotSize, SlotSize);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = s.Enabled ? CursorShape.PointingHand : CursorShape.Arrow;
        MouseEntered += () => { _hover = true; if (_s.Enabled) UiServices.PlaySound("ui.hover"); Hovered?.Invoke(true); QueueRedraw(); };
        MouseExited += () => { _hover = false; _down = false; Hovered?.Invoke(false); QueueRedraw(); };
        FocusEntered += () => { Hovered?.Invoke(true); QueueRedraw(); };
        FocusExited += () => { Hovered?.Invoke(false); QueueRedraw(); };
    }

    public void Press()
    {
        Chosen?.Invoke();
        if (_s.Enabled) Motion.Pop(this, 0.88f, Motion.Normal);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left } mb)
        {
            if (mb.Pressed) _down = true; else if (_down) { _down = false; Press(); }
            QueueRedraw(); AcceptEvent();
        }
        else if (e.IsActionPressed("ui_accept")) { Press(); AcceptEvent(); }
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        bool en = _s.Enabled;
        float dim = en ? 1f : 0.38f;
        var bg = _selected ? UiTheme.Brass.A(0.28f) : _hover && en ? UiTheme.Night3 : UiTheme.Night0.A(0.85f);
        if (_down && en) bg = UiTheme.Night2;
        DrawRect(r, bg);
        DrawRect(new Rect2(1, 1, Size.X - 2, Size.Y * 0.45f), Colors.White.A(en ? 0.04f : 0.015f));
        var tint = _s.Tint != "" ? UiTheme.DamageColor(_s.Tint) : UiTheme.Text;
        float isz = Size.X * 0.56f;
        DrawTextureRect(Icons.Get(_s.Icon), new Rect2((Size - new Vector2(isz, isz)) / 2f + new Vector2(0, 1), new Vector2(isz, isz)), false, tint.A(dim));
        // cost marker, top-left
        var cc = ActionBar.CostColor(_s.Cost);
        DrawTextureRect(Icons.Get(ActionBar.CostIcon(_s.Cost)), new Rect2(3.5f, 3.5f, 9, 9), false, cc.A(dim));
        // hotkey numeral, bottom-right
        if (_s.Hotkey > 0)
        {
            var f = UiTheme.Display(700);
            string n = _s.Hotkey.ToString();
            var ts = f.GetStringSize(n, HorizontalAlignment.Left, -1, 11);
            DrawString(f, new Vector2(Size.X - ts.X - 3.5f, Size.Y - 3.5f), n, HorizontalAlignment.Left, -1, 11, UiTheme.Text.A(en ? 0.85f : 0.4f));
        }
        // uses left, top-right
        if (_s.UsesMax > 0)
        {
            var f = UiTheme.Body(800);
            string n = _s.UsesLeft.ToString();
            var ts = f.GetStringSize(n, HorizontalAlignment.Left, -1, 12);
            var pos = new Vector2(Size.X - ts.X - 4, 3 + f.GetAscent(12) - 2);
            DrawStringOutline(f, pos, n, HorizontalAlignment.Left, -1, 12, 3, UiTheme.Night0);
            DrawString(f, pos, n, HorizontalAlignment.Left, -1, 12, (_s.UsesLeft > 0 ? UiTheme.BrassBright : UiTheme.Failure).A(en ? 1 : 0.7f));
        }
        var border = _selected ? UiTheme.BrassBright : _hover && en ? UiTheme.Brass : UiTheme.BrassDeep.Lerp(UiTheme.BrassDim, en ? 0.45f : 0f);
        DrawRect(r.Grow(-0.5f), border, false, _selected ? 2f : 1f);
        if (_selected) DrawRect(r.Grow(2.5f), UiTheme.BrassBright.A(0.3f), false, 2f);
        if (HasFocus()) DrawRect(r.Grow(2.5f), UiTheme.BrassBright, false, 1.5f);
    }
}

/// <summary>The tall "prepared spells" tile: spell glyph plus one row of slot pips per level; opens the flyout.</summary>
partial class SpellbookTile : Control
{
    public event Action? Pressed;
    readonly IReadOnlyList<CombatSpellSlotsVm> _slots;
    bool _hover;

    public SpellbookTile(IReadOnlyList<CombatSpellSlotsVm> slots)
    {
        _slots = slots;
        CustomMinimumSize = new Vector2(56, ActionSlot.SlotSize * 2 + 5);
        MouseFilter = MouseFilterEnum.Stop; FocusMode = FocusModeEnum.All; MouseDefaultCursorShape = CursorShape.PointingHand;
        MouseEntered += () => { _hover = true; QueueRedraw(); };
        MouseExited += () => { _hover = false; QueueRedraw(); };
        FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } || e.IsActionPressed("ui_accept")) { Pressed?.Invoke(); AcceptEvent(); }
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        DrawRect(r, _hover ? UiTheme.Night3 : UiTheme.Night0.A(0.85f));
        DrawRect(new Rect2(1, 1, Size.X - 2, Size.Y * 0.4f), Colors.White.A(0.04f));
        DrawTextureRect(Icons.Get("spell"), new Rect2(Size.X / 2 - 12, 7, 24, 24), false, UiTheme.Azure.Lightened(0.25f));
        var f = UiTheme.Display(700);
        float y = 38;
        string[] roman = { "", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX" };
        foreach (var s in _slots.Take(4))
        {
            DrawString(f, new Vector2(5, y + 8), roman[Math.Clamp(s.Level, 0, 9)], HorizontalAlignment.Left, -1, 9, UiTheme.TextDim);
            for (int i = 0; i < s.Max; i++)
            {
                var c = new Vector2(24 + i * 8, y + 4.5f);
                var col = i < s.Left ? UiTheme.Azure : UiTheme.Night4;
                DrawColoredPolygon(new[] { c + new Vector2(-3.5f, 0), c + new Vector2(0, -3.5f), c + new Vector2(3.5f, 0), c + new Vector2(0, 3.5f) }, col);
            }
            y += 12;
        }
        DrawTextureRect(Icons.Get("chevron_up"), new Rect2(Size.X - 14, Size.Y - 14, 10, 10), false, UiTheme.TextDim);
        DrawRect(r.Grow(-0.5f), _hover ? UiTheme.Brass : UiTheme.BrassDim.A(0.7f), false, 1f);
        if (HasFocus()) DrawRect(r.Grow(2.5f), UiTheme.BrassBright, false, 1.5f);
    }
}

/// <summary>One levelled spell in the flyout: school-tinted icon, name, cost shape, concentration / ritual marks.</summary>
partial class SpellRow : Control
{
    public event Action? Chosen;
    public event Action<bool>? Hovered;
    readonly ActionSlotVm _s; readonly bool _selected;
    bool _hover;
    public string Label => _s.Label;

    public SpellRow(ActionSlotVm s, bool selected)
    {
        _s = s; _selected = selected;
        CustomMinimumSize = new Vector2(214, 30);
        MouseFilter = MouseFilterEnum.Stop; FocusMode = FocusModeEnum.All;
        MouseDefaultCursorShape = s.Enabled ? CursorShape.PointingHand : CursorShape.Arrow;
        MouseEntered += () => { _hover = true; Hovered?.Invoke(true); QueueRedraw(); };
        MouseExited += () => { _hover = false; Hovered?.Invoke(false); QueueRedraw(); };
        FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } || e.IsActionPressed("ui_accept")) { Chosen?.Invoke(); AcceptEvent(); }
    }

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        bool en = _s.Enabled; float dim = en ? 1 : 0.4f;
        if (_selected) DrawRect(r, UiTheme.Brass.A(0.22f));
        else if (_hover && en) DrawRect(r, UiTheme.Night4.A(0.7f));
        else DrawRect(r, UiTheme.Night0.A(0.45f));
        var tint = _s.Tint != "" ? UiTheme.DamageColor(_s.Tint) : UiTheme.Azure;
        DrawTextureRect(Icons.Get(_s.Icon), new Rect2(7, 6, 18, 18), false, tint.A(dim));
        var f = UiTheme.Body(600);
        float right = Size.X - 8;
        DrawTextureRect(Icons.Get(ActionBar.CostIcon(_s.Cost)), new Rect2(right - 9, 10.5f, 9, 9), false, ActionBar.CostColor(_s.Cost).A(dim));
        right -= 15;
        if (_s.Concentration) { DrawTextureRect(Icons.Get("concentration"), new Rect2(right - 12, 9, 12, 12), false, UiTheme.Azure.A(dim)); right -= 17; }
        if (_s.Ritual) { DrawString(UiTheme.Display(700), new Vector2(right - 8, 20), "R", HorizontalAlignment.Left, -1, 10, UiTheme.TextDim.A(dim)); right -= 14; }
        DrawString(f, new Vector2(32, 20.5f), _s.Label, HorizontalAlignment.Left, right - 36, 15, (en ? UiTheme.Text : UiTheme.TextDim).A(en ? 1 : 0.6f));
        if (_selected) DrawRect(r.Grow(-0.5f), UiTheme.BrassBright, false, 1f);
        if (HasFocus()) DrawRect(r.Grow(1.5f), UiTheme.BrassBright, false, 1.5f);
    }
}
