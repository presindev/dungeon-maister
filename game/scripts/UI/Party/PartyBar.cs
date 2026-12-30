using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The party column on the left edge: one <see cref="PartyMemberCard"/> per member. Dumb: call
/// <see cref="SetModel"/> whenever the party changes (same members → values glide, no rebuild).
/// Keyboard: Up/Down move between members, Space selects, Enter opens the sheet, L asks to level up.
/// </summary>
public partial class PartyBar : Control
{
    /// <summary>Single click or Space: make this member the selected/active character.</summary>
    public event Action<string>? MemberSelected;
    /// <summary>Double click or Enter: open the character sheet.</summary>
    public event Action<string>? MemberOpened;
    /// <summary>The level-up badge was pressed.</summary>
    public event Action<string>? LevelUpRequested;

    public const float CardWidth = 112, CardHeight = 116, Gap = 8;
    readonly VBoxContainer _box;
    readonly List<PartyMemberCard> _cards = new();

    public PartyBar()
    {
        Theme = UiTheme.Theme;
        MouseFilter = MouseFilterEnum.Ignore;
        _box = UiKit.VBox((int)Gap);
        AddChild(_box);
    }

    public void SetModel(PartyBarVm vm)
    {
        bool same = _cards.Count == vm.Members.Count && _cards.Select(c => c.MemberId).SequenceEqual(vm.Members.Select(m => m.Id));
        if (!same)
        {
            PartyUi.Clear(_box);
            _cards.Clear();
            foreach (var m in vm.Members)
            {
                var card = new PartyMemberCard();
                card.Selected += () => MemberSelected?.Invoke(card.MemberId);
                card.Opened += () => MemberOpened?.Invoke(card.MemberId);
                card.LevelUpPressed += () => LevelUpRequested?.Invoke(card.MemberId);
                _box.AddChild(card);
                _cards.Add(card);
            }
        }
        for (int i = 0; i < _cards.Count; i++) _cards[i].SetModel(vm.Members[i], animate: same);
        CustomMinimumSize = new Vector2(CardWidth, _cards.Count * (CardHeight + Gap) - Gap);
        Size = CustomMinimumSize;
    }

    /// <summary>Update one member in place (HP glides, damage flashes).</summary>
    public void UpdateMember(PartyMemberVm vm) => _cards.FirstOrDefault(c => c.MemberId == vm.Id)?.SetModel(vm, true);

    /// <summary>The card of a member (anchoring pop-ups, the lab's pinned tooltips).</summary>
    public PartyMemberCard? CardOf(string id) => _cards.FirstOrDefault(c => c.MemberId == id);
}

/// <summary>One party member on the bar: portrait, badges, conditions, name, class line or death saves, HP.</summary>
public partial class PartyMemberCard : Control
{
    public event Action? Selected, Opened, LevelUpPressed;
    public string MemberId => _vm?.Id ?? "";
    /// <summary>The portrait control (tooltip anchor).</summary>
    public PortraitFrame PortraitControl => _portrait;

    PartyMemberVm? _vm;
    readonly PortraitFrame _portrait;
    readonly Label _name, _line;
    readonly Bar _hp;
    readonly Control _conditions, _badges;
    readonly Pips _saveOk, _saveFail;
    Tween? _pulse;

    const float P = 72;

    public PartyMemberCard()
    {
        CustomMinimumSize = Size = new Vector2(PartyBar.CardWidth, PartyBar.CardHeight);
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;

        _portrait = new PortraitFrame(P) { Position = new Vector2(8, 0), Size = new Vector2(P, P) };
        AddChild(_portrait);
        _conditions = new Control { Position = new Vector2(86, 2), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_conditions);
        _badges = new Control { MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_badges);

        _name = UiKit.Label("", TextStyle.Caps, UiTheme.Text);
        _name.Position = new Vector2(8, 73); _name.Size = new Vector2(100, 16);
        _name.ClipText = true;
        _name.AddThemeFontSizeOverride("font_size", 12);
        AddChild(_name);
        _line = UiKit.Label("", TextStyle.Tiny, UiTheme.TextDim);
        _line.Position = new Vector2(8, 88); _line.Size = new Vector2(100, 13);
        _line.ClipText = true;
        AddChild(_line);
        // Both stand over whatever the world shows, snow included.
        _line.AddThemeColorOverride("font_color", UiTheme.Text.Darkened(0.08f));
        foreach (var l in new[] { _name, _line })
        {
            l.AddThemeColorOverride("font_outline_color", Colors.Black.A(0.85f));
            l.AddThemeConstantOverride("outline_size", 4);
        }
        _saveOk = new Pips(3, 0, PipShape.Circle, UiTheme.Success, 9) { Position = new Vector2(8, 91), Visible = false, Off = UiTheme.Night4 };
        _saveFail = new Pips(3, 0, PipShape.Circle, UiTheme.Failure, 9) { Position = new Vector2(56, 91), Visible = false, Off = UiTheme.Night4 };
        AddChild(_saveOk); AddChild(_saveFail);
        _hp = new Bar { Position = new Vector2(8, 103), Size = new Vector2(98, 13), CustomMinimumSize = new Vector2(98, 13), CaptionSize = 11 };
        AddChild(_hp);

        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        MouseEntered += () => UiServices.PlaySound("ui.hover");
    }

    public void SetModel(PartyMemberVm vm, bool animate)
    {
        var old = _vm;
        _vm = vm;
        bool down = vm.State is MemberState.Downed or MemberState.Stable;
        bool dead = vm.State == MemberState.Dead;

        _portrait.Texture = UiServices.Portrait(vm.PortraitKey);
        _portrait.FallbackName = vm.Name;
        _portrait.Dimmed = down || dead;
        _portrait.Ring = dead ? UiTheme.TextFaint : down ? UiTheme.Blood : vm.Selected ? UiTheme.BrassBright : UiTheme.Brass;
        _portrait.RingWidth = vm.Selected ? 2.5f : 2f;
        _portrait.Glow = vm.ActiveTurn ? UiTheme.BrassBright : Colors.Transparent;
        _portrait.QueueRedraw();

        _name.Text = vm.Name.ToUpperInvariant();
        _name.AddThemeColorOverride("font_color", dead ? UiTheme.TextFaint : vm.Selected ? UiTheme.BrassBright : UiTheme.Text);
        _line.Visible = !down;
        _line.Text = dead ? Loc.T("party.dead") : vm.ClassLine;
        _line.AddThemeColorOverride("font_color", dead ? UiTheme.Failure : UiTheme.TextDim);
        _saveOk.Visible = _saveFail.Visible = down;
        _saveOk.Filled = vm.State == MemberState.Stable ? 3 : vm.DeathSuccesses;
        _saveFail.Filled = vm.DeathFailures;

        float frac = vm.MaxHp > 0 ? vm.Hp / (float)vm.MaxHp : 0;
        _hp.Fill = frac <= 0.25f ? UiTheme.Failure : UiTheme.Blood;
        _hp.Caption = dead ? null : down ? (vm.State == MemberState.Stable ? Loc.T("party.stable") : Loc.T("party.dying")) : vm.TempHp > 0 ? $"{vm.Hp}+{vm.TempHp} / {vm.MaxHp}" : $"{vm.Hp} / {vm.MaxHp}";
        _hp.Set(vm.Hp, vm.MaxHp, vm.TempHp, animate);
        if (animate && old != null && vm.Hp < old.Hp) Flash(UiTheme.Failure);
        else if (animate && old != null && vm.Hp > old.Hp) Flash(UiTheme.Success);

        // Conditions: up to three icons in a column, then "+n"
        PartyUi.Clear(_conditions);
        var conds = vm.Conditions ?? Array.Empty<SheetConditionVm>();
        int shown = conds.Count > 3 ? 2 : conds.Count;
        for (int i = 0; i < shown; i++)
        {
            var c = conds[i];
            var b = new Badge(Icons.Has(c.Id) ? c.Id : "info", 21, PartyUi.ConditionColor(c.Id), UiTheme.Night0.A(0.92f)) { Position = new Vector2(0, i * 23) };
            UiKit.Tip(b, PartyUi.ConditionTip(c));
            _conditions.AddChild(b);
        }
        if (conds.Count > shown)
        {
            var more = new PanelContainer { Position = new Vector2(-1, shown * 23), MouseFilter = MouseFilterEnum.Pass };
            more.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night0.A(0.92f), UiTheme.BrassDim, 1, 10, 4, 0));
            var l = UiKit.Label("+" + (conds.Count - shown), TextStyle.Tiny, UiTheme.Text);
            more.AddChild(l);
            UiKit.Tip(more, new Tip(Loc.T("party.conditions"), string.Join("\n", conds.Skip(shown).Select(c => $"[b]{UiKit.Esc(c.Name)}[/b]  {UiKit.Col(UiKit.Esc(c.Duration), UiTheme.TextDim)}"))));
            _conditions.AddChild(more);
        }

        // Badges on the portrait rim
        PartyUi.Clear(_badges);
        _pulse?.Kill(); _pulse = null;
        if (vm.Inspiration && !dead)
        {
            var b = new Badge("inspiration", 22, UiTheme.Crit, new Color("#3a2d10")) { Position = new Vector2(4, -2) };
            UiKit.Tip(b, new Tip(Loc.T("party.inspiration"), Loc.T("party.inspiration.tip"), "", "SRD 5.2.1 p. 8", "inspiration"));
            _badges.AddChild(b);
        }
        if (vm.ConcentratingOn != null && !dead)
        {
            var b = new Badge("concentration", 22, UiTheme.Azure, new Color("#10202f")) { Position = new Vector2(4, 52) };
            UiKit.Tip(b, new Tip(Loc.T("party.concentrating"), Loc.T("party.concentrating.tip", UiKit.Esc(vm.ConcentratingOn)), "", "SRD 5.2.1 p. 179", "concentration"));
            _badges.AddChild(b);
        }
        if (down || dead)
        {
            var b = new Badge(dead ? "skull" : "dying", 26, dead ? UiTheme.TextDim : UiTheme.Failure, UiTheme.Night0.A(0.9f)) { Position = new Vector2(8 + P / 2 - 13, P / 2 - 13) };
            UiKit.Tip(b, new Tip(dead ? Loc.T("party.dead") : vm.State == MemberState.Stable ? Loc.T("party.stable") : Loc.T("party.dying"),
                dead ? "" : Loc.T("party.death_saves.tip", vm.DeathSuccesses, vm.DeathFailures), "", dead ? "" : "SRD 5.2.1 p. 17", "skull"));
            _badges.AddChild(b);
        }
        if (vm.CanLevelUp && !dead)
        {
            var b = new Badge("level_up", 26, UiTheme.Night0, UiTheme.BrassBright, true) { Position = new Vector2(58, -4), Rim = UiTheme.Crit };
            b.Pressed += () => LevelUpPressed?.Invoke();
            UiKit.Tip(b, new Tip(Loc.T("party.level_up"), Loc.T("party.level_up.tip", UiKit.Esc(vm.Name)), "", "", "level_up"));
            _badges.AddChild(b);
            if (!Motion.Reduced && IsInsideTree())
            {
                b.PivotOffset = b.Size / 2f;
                _pulse = b.CreateTween().SetLoops();
                _pulse.TweenProperty(b, "scale", new Vector2(1.14f, 1.14f), 0.7f).SetTrans(Tween.TransitionType.Sine);
                _pulse.TweenProperty(b, "scale", Vector2.One, 0.7f).SetTrans(Tween.TransitionType.Sine);
            }
        }

        string hpLine = dead ? Loc.T("party.dead") : $"{vm.Hp} / {vm.MaxHp} {Loc.T("party.hp")}" + (vm.TempHp > 0 ? $" · {vm.TempHp} {Loc.T("party.temp_hp")}" : "")
            + (vm.Hp > 0 && vm.Hp * 2 <= vm.MaxHp ? " · " + UiKit.Col(Loc.T("party.bloodied"), UiTheme.Failure) : "");
        UiKit.Tip(_portrait, new Tip(vm.Name, hpLine, vm.ClassLine, Loc.T("party.card.hint")));
        QueueRedraw();
    }

    void Flash(Color c)
    {
        if (Motion.Reduced || !IsInsideTree()) return;
        _portrait.Modulate = Colors.White.Lerp(c, 0.75f) * 1.4f;
        var tw = _portrait.CreateTween();
        tw.TweenProperty(_portrait, "modulate", Colors.White, 0.5f).SetEase(Tween.EaseType.Out);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            GrabFocus();
            AcceptEvent();
            UiServices.PlaySound("ui.click");
            if (mb.DoubleClick) Opened?.Invoke(); else Selected?.Invoke();
        }
        else if (e is InputEventKey { Pressed: true } k)
        {
            if (k.Keycode is Key.Enter or Key.KpEnter) { AcceptEvent(); Opened?.Invoke(); }
            else if (k.Keycode == Key.Space) { AcceptEvent(); Selected?.Invoke(); }
            else if (k.Keycode == Key.L && _vm is { CanLevelUp: true }) { AcceptEvent(); LevelUpPressed?.Invoke(); }
        }
    }

    public override void _Draw()
    {
        if (_vm == null) return;
        var r = new Rect2(0, -4, Size.X, Size.Y + 8);
        if (_vm.Selected)
        {
            var a = UiTheme.Brass.A(0.26f); var z = UiTheme.Brass.A(0f);
            DrawPolygon(new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) }, new[] { a, z, z, a });
            DrawRect(new Rect2(0, r.Position.Y, 2.5f, r.Size.Y), UiTheme.BrassBright);
        }
        else
        {
            // a faint veil so the name and numbers read over a bright world
            var a = UiTheme.Night0.A(0.5f); var z = UiTheme.Night0.A(0f);
            DrawPolygon(new[] { r.Position, new Vector2(r.End.X, r.Position.Y), r.End, new Vector2(r.Position.X, r.End.Y) }, new[] { a, z, z, a });
        }
        if (HasFocus()) DrawRect(new Rect2(1, r.Position.Y + 1, Size.X - 2, r.Size.Y - 2), UiTheme.BrassBright.A(0.9f), false, 1.5f);
    }
}
