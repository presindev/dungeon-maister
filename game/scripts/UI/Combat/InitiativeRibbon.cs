using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The initiative order as a ribbon of portraits along the top of the screen. The active combatant is enlarged
/// and glows; sides differ by shape as well as colour (party = round brass ring, hostile = square blood tile,
/// neutral = round steel ring with a dot marker). Party members show an exact HP bar, others a band word.
/// Dumb widget: <see cref="SetModel"/> renders, <see cref="Advance"/> animates a turn change.
/// </summary>
public partial class InitiativeRibbon : Control
{
    public event Action<string>? CombatantHovered;
    public event Action<string>? CombatantClicked;

    InitiativeVm? _vm;
    readonly HBoxContainer _row;
    readonly Dictionary<string, InitiativeToken> _tokens = new();
    internal const float Small = 46, Big = 62;

    public InitiativeRibbon()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _row = UiKit.HBox(10);
        _row.Alignment = BoxContainer.AlignmentMode.Center;
        AddChild(_row);
        _row.MinimumSizeChanged += Fit;
        Fit();
    }

    void Fit()
    {
        var min = _row.GetCombinedMinimumSize();
        var want = new Vector2(min.X + 56, Mathf.Max(96, min.Y));
        _row.Position = new Vector2(28, 0);
        _row.Size = new Vector2(min.X, want.Y);
        CombatUiExt.Resize(this, want);
        QueueRedraw();
    }

    public void SetModel(InitiativeVm vm)
    {
        _vm = vm;
        foreach (var c in _row.GetChildren()) { _row.RemoveChild(c); c.QueueFree(); }
        _tokens.Clear();
        _row.AddChild(new InitiativeRoundBadge(vm.Round));
        int activeIdx = Math.Max(0, vm.Order.ToList().FindIndex(c => c.Id == vm.ActiveId));
        int nextIdx = -1;
        for (int k = 1; k < vm.Order.Count; k++)
        {
            int j = (activeIdx + k) % vm.Order.Count;
            if (!vm.Order[j].Dead) { nextIdx = j; break; }
        }
        for (int i = 0; i < vm.Order.Count; i++)
        {
            var c = vm.Order[i];
            var t = new InitiativeToken(c, c.Id == vm.ActiveId, i == nextIdx);
            string id = c.Id;
            t.MouseEntered += () => CombatantHovered?.Invoke(id);
            t.Clicked += () => { UiServices.PlaySound("ui.click"); CombatantClicked?.Invoke(id); };
            _tokens[c.Id] = t;
            _row.AddChild(t);
        }
        Fit();
    }

    /// <summary>Move the turn marker to <paramref name="activeId"/> (and optionally a new round) with a short flourish.</summary>
    public void Advance(string activeId, int? round = null)
    {
        if (_vm == null) return;
        SetModel(_vm with { ActiveId = activeId, Round = round ?? _vm.Round });
        UiServices.PlaySound("combat.turn");
        if (_tokens.TryGetValue(activeId, out var t)) Callable.From(() => { if (IsInstanceValid(t)) Motion.Pop(t, 1.18f, Motion.Slow); }).CallDeferred();
    }

    public override void _Draw()
    {
        // a dark rail behind the portraits, fading out at both ends, with brass hairlines
        float w = Size.X, y0 = 10, h = 50;
        var dark = UiTheme.Night0.A(0.78f); var none = UiTheme.Night0.A(0f);
        float e = Mathf.Min(70, w * 0.2f);
        void Quad(float x0, float x1, Color a, Color b) =>
            DrawPolygon(new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y0 + h), new Vector2(x0, y0 + h) }, new[] { a, b, b, a });
        Quad(0, e, none, dark); Quad(e, w - e, dark, dark); Quad(w - e, w, dark, none);
        var brass = UiTheme.BrassDim.A(0.8f); var clear = brass.A(0);
        foreach (float y in new[] { y0 + 0.5f, y0 + h - 0.5f })
            DrawPolylineColors(new[] { new Vector2(0, y), new Vector2(e, y), new Vector2(w - e, y), new Vector2(w, y) }, new[] { clear, brass, brass, clear }, 1f);
    }

    internal static Color SideColor(string side) => side switch { "party" => UiTheme.Brass, "hostile" => UiTheme.Blood, _ => UiTheme.Steel };
}

partial class InitiativeRoundBadge : Control
{
    readonly int _round;
    public InitiativeRoundBadge(int round) { _round = round; CustomMinimumSize = new Vector2(56, 92); MouseFilter = MouseFilterEnum.Pass; UiKit.Tip(this, new Tip(Loc.T("combat.round_n", round), "", "", Loc.T("combat.round_tip"))); }
    public override void _Draw()
    {
        var c = new Vector2(Size.X / 2, 35);
        var pts = new[] { c + new Vector2(-23, 0), c + new Vector2(0, -23), c + new Vector2(23, 0), c + new Vector2(0, 23) };
        DrawColoredPolygon(pts, UiTheme.Night1);
        DrawPolyline(new[] { pts[0], pts[1], pts[2], pts[3], pts[0] }, UiTheme.Brass, 1.5f, true);
        var inner = pts.Select(p => c + (p - c) * 0.8f).ToArray();
        DrawPolyline(new[] { inner[0], inner[1], inner[2], inner[3], inner[0] }, UiTheme.BrassDim.A(0.6f), 1f, true);
        var f = UiTheme.Display(700);
        string n = _round.ToString();
        var ts = f.GetStringSize(n, HorizontalAlignment.Left, -1, 20);
        DrawString(f, new Vector2(c.X - ts.X / 2, c.Y - ts.Y / 2 + f.GetAscent(20)), n, HorizontalAlignment.Left, -1, 20, UiTheme.BrassBright);
        var cf = UiTheme.Display(700, 2);
        string cap = Loc.T("combat.round").ToUpperInvariant();
        var cs = cf.GetStringSize(cap, HorizontalAlignment.Left, -1, 9);
        var cp = new Vector2(c.X - cs.X / 2, 66 + cf.GetAscent(9));
        DrawStringOutline(cf, cp, cap, HorizontalAlignment.Left, -1, 9, 4, UiTheme.Night0.A(0.85f));
        DrawString(cf, cp, cap, HorizontalAlignment.Left, -1, 9, UiTheme.TextDim);
    }
}

partial class InitiativeToken : Control
{
    public event Action? Clicked;
    readonly CombatantVm _c;
    readonly bool _active, _next;
    bool _hover;
    readonly float _d;

    public InitiativeToken(CombatantVm c, bool active, bool next)
    {
        _c = c; _active = active; _next = next;
        _d = active ? InitiativeRibbon.Big : InitiativeRibbon.Small;
        float nameW = active ? Mathf.Min(210, UiTheme.Display(700, 1).GetStringSize(c.Name.ToUpperInvariant(), HorizontalAlignment.Left, -1, 11).X + 10) : 0;
        CustomMinimumSize = new Vector2(Mathf.Max(_d + 6, nameW), 96);
        MouseFilter = MouseFilterEnum.Stop;
        FocusMode = FocusModeEnum.Click;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var col = InitiativeRibbon.SideColor(c.Side);
        var pf = new PortraitFrame(_d, UiServices.Portrait(c.PortraitKey), c.Name, c.Side == "hostile" ? PortraitShape.Tile : PortraitShape.Circle)
        {
            Ring = active ? col.Lerp(Colors.White, 0.35f) : col, RingWidth = active ? 2.5f : 1.8f, Dimmed = c.Dead,
            Glow = active ? col.Lerp(UiTheme.BrassBright, 0.4f) : Colors.Transparent, FallbackTint = col.Darkened(0.6f), MouseFilter = MouseFilterEnum.Ignore,
        };
        pf.Position = new Vector2((CustomMinimumSize.X - _d) / 2f, PortraitTop);
        pf.Size = new Vector2(_d, _d);
        AddChild(pf);
        var overlay = new Control { MouseFilter = MouseFilterEnum.Ignore };
        overlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        overlay.Draw += () => DrawBadges(overlay);
        AddChild(overlay);
        MouseEntered += () => { _hover = true; QueueRedraw(); };
        MouseExited += () => { _hover = false; QueueRedraw(); };

        // tooltip: full status
        var sb = new System.Text.StringBuilder();
        if (c.ShowExactHp) sb.Append($"{Loc.T("combat.hp")} [b]{c.Hp}[/b] / {c.MaxHp}" + (c.TempHp > 0 ? $"  {UiKit.Col("+" + c.TempHp + " " + Loc.T("combat.temp"), UiTheme.Steel)}" : ""));
        else if (c.HpBand != "") sb.Append(UiKit.Col(BandWord(c.HpBand), BandColor(c.HpBand)));
        if (c.Surprised) sb.Append($"\n{UiKit.Col(Loc.T("combat.surprised"), UiTheme.Ember)} — {Loc.T("combat.surprised_tip")}");
        if (c.Concentrating) sb.Append($"\n{UiKit.Col(Loc.T("combat.concentrating"), UiTheme.Azure)}");
        foreach (var k in c.Conditions ?? Array.Empty<CombatConditionVm>())
            sb.Append($"\n[b]{UiKit.Esc(k.Name)}[/b]" + (k.RoundsLeft > 0 ? $" ({Loc.T("combat.rounds_left", k.RoundsLeft)})" : "") + (k.Description != "" ? $" — {UiKit.Esc(k.Description)}" : ""));
        UiKit.Tip(this, new Tip(c.Name, sb.ToString().TrimStart('\n'), $"{SideWord(c.Side)} · {Loc.T("combat.initiative")} {c.Initiative}", c.Dead ? Loc.T("combat.down") : (active ? Loc.T("combat.acting_now") : next ? Loc.T("combat.next_up") : "")));
    }

    float PortraitTop => 10 + 25 - _d / 2f; // centred on the rail (rail y 10..60)

    static string SideWord(string side) => Loc.T(side switch { "party" => "combat.side.party", "hostile" => "combat.side.hostile", _ => "combat.side.neutral" });
    public static string BandWord(string band) => Loc.T("combat.band." + band);
    public static Color BandColor(string band) => band switch { "unhurt" => UiTheme.Success, "hurt" => UiTheme.Brass, "bloodied" => UiTheme.Ember, "near_death" => UiTheme.Failure, _ => UiTheme.TextDim };

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { Clicked?.Invoke(); AcceptEvent(); }
    }

    public override void _Draw()
    {
        float cx = Size.X / 2f, top = PortraitTop, bottom = top + _d;
        var col = InitiativeRibbon.SideColor(_c.Side);
        if (_hover && !_active) DrawArc(new Vector2(cx, top + _d / 2), _d / 2 + 3, 0, Mathf.Tau, 48, UiTheme.BrassBright.A(0.5f), 1.5f, true);

        // side marker under the portrait: party ◆, hostile ▼, neutral ●  (shape, not only colour)
        var m = new Vector2(cx, bottom + 1);
        if (_c.Side == "party") DrawColoredPolygon(new[] { m + new Vector2(-4, 0), m + new Vector2(0, -4), m + new Vector2(4, 0), m + new Vector2(0, 4) }, col);
        else if (_c.Side == "hostile") DrawColoredPolygon(new[] { m + new Vector2(-5, -3), m + new Vector2(5, -3), m + new Vector2(0, 4) }, col);
        else DrawCircle(m, 3.2f, col, true, -1, true);

        // name + hp below
        float y = bottom + 8;
        var f = _active ? UiTheme.Display(700, 1) : UiTheme.Body(600);
        int fs = _active ? 11 : 11;
        string name = _active ? _c.Name.ToUpperInvariant() : _c.Name.Split(' ')[0];
        var nameCol = _c.Dead ? UiTheme.TextFaint : _active ? UiTheme.BrassBright : UiTheme.TextDim;
        if (_active || _hover)
        {
            float maxW = _active ? 206 : 70;
            var ts = f.GetStringSize(name, HorizontalAlignment.Left, -1, fs);
            float tw = Mathf.Min(ts.X, maxW);
            var pos = new Vector2(cx - tw / 2, y + f.GetAscent(fs));
            DrawStringOutline(f, pos, name, HorizontalAlignment.Left, maxW, fs, 4, UiTheme.Night0.A(0.85f));
            DrawString(f, pos, name, HorizontalAlignment.Left, maxW, fs, nameCol);
            y += 15;
        }
        else y += 2;
        if (_c.Dead) return;
        if (_c.ShowExactHp && _c.MaxHp > 0)
        {
            float bw = _active ? 62 : 40, bh = _active ? 6 : 5;
            var r = new Rect2(cx - bw / 2, y, bw, bh);
            DrawRect(r, UiTheme.Night0.A(0.9f));
            float tot = Mathf.Max(_c.MaxHp, _c.Hp + _c.TempHp);
            DrawRect(new Rect2(r.Position, new Vector2(bw * _c.Hp / tot, bh)), UiTheme.Blood.Lightened(0.08f));
            if (_c.TempHp > 0) DrawRect(new Rect2(r.Position.X + bw * _c.Hp / tot, y, bw * _c.TempHp / tot, bh), UiTheme.Steel);
            DrawRect(r, UiTheme.BrassDeep, false, 1f);
        }
        else if (_c.HpBand != "" && (_active || _hover))
        {
            var bf = UiTheme.Body(700);
            string w = BandWord(_c.HpBand);
            var ts = bf.GetStringSize(w, HorizontalAlignment.Left, -1, 11);
            var pos = new Vector2(cx - ts.X / 2, y - 3 + bf.GetAscent(11));
            DrawStringOutline(bf, pos, w, HorizontalAlignment.Left, -1, 11, 4, UiTheme.Night0.A(0.85f));
            DrawString(bf, pos, w, HorizontalAlignment.Left, -1, 11, BandColor(_c.HpBand));
        }
        else if (_c.HpBand != "")
        {
            // four notches: a colour-independent band meter
            int lit = _c.HpBand switch { "unhurt" => 4, "hurt" => 3, "bloodied" => 2, "near_death" => 1, _ => 0 };
            for (int i = 0; i < 4; i++)
                DrawRect(new Rect2(cx - 19 + i * 10, y, 8, 4), i < lit ? BandColor(_c.HpBand) : UiTheme.Night3);
        }
    }

    void DrawBadges(Control o)
    {
        float cx = Size.X / 2f, top = PortraitTop, bottom = top + _d;
        // badges on the portrait
    float bx = cx + _d / 2f - 6, by = top + 6;
    if (_c.Dead) Badge(o, new Vector2(cx, top + _d / 2), "skull", UiTheme.Text.A(0.8f), 13, false);
    if (_c.Surprised && !_c.Dead) { Badge(o, new Vector2(bx, by), "surprised", UiTheme.Ember, 8.5f); }
    if (_c.Concentrating && !_c.Dead) Badge(o, new Vector2(cx - _d / 2f + 6, by), "concentration", UiTheme.Azure, 8.5f);
    var conds = _c.Conditions ?? Array.Empty<CombatConditionVm>();
    int n = Math.Min(conds.Count, 3);
    for (int i = 0; i < n && !_c.Dead; i++)
        Badge(o, new Vector2(cx + _d / 2f - 5 - i * 17, bottom - 6), conds[i].Id, CondColor(conds[i].Id), 8.5f);

    }

    static void Badge(Control o, Vector2 c, string icon, Color col, float r, bool disc = true)
    {
        if (disc)
        {
            o.DrawCircle(c, r, UiTheme.Night0, true, -1, true);
            o.DrawArc(c, r, 0, Mathf.Tau, 24, col, 1.2f, true);
        }
        float s = disc ? r * 1.45f : r * 2f;
        o.DrawTextureRect(Icons.Get(icon), new Rect2(c - new Vector2(s, s) / 2, new Vector2(s, s)), false, col);
    }

    static Color CondColor(string id) => id switch
    {
        "poisoned" => UiTheme.DamageColor("poison"), "burning" => UiTheme.DamageColor("fire"), "blessed" => UiTheme.DamageColor("radiant"),
        "frightened" or "charmed" => UiTheme.Violet, "hasted" => UiTheme.Verdigris, _ => UiTheme.Text,
    };
}
