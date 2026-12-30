using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Mode banner shown under the initiative ribbon while an action waits for a target or a point:
/// "LONGSWORD — Choose a target · 2 in reach · 5 ft · Esc to cancel". Esc (unhandled input, so never while
/// typing) or the close button raises <see cref="Cancelled"/>.
/// </summary>
public partial class TargetBanner : Control
{
    public event Action? Cancelled;
    /// <summary>Enter while some, but not all, targets are chosen: go with these.</summary>
    public event Action? Confirmed;
    /// <summary>Backspace: take back the last pick.</summary>
    public event Action? Undone;
    Frame? _frame;
    int _chosen;

    public TargetBanner() { MouseFilter = MouseFilterEnum.Ignore; }

    public void SetModel(TargetPromptVm vm)
    {
        if (_frame != null) { RemoveChild(_frame); _frame.QueueFree(); }
        _frame = new Frame(FrameStyle.GlassPlain, 16, 7) { Accent = UiTheme.Ember };
        var row = UiKit.HBox(12);
        _frame.AddChild(row);
        row.AddChild(UiKit.Icon(vm.Icon, 20, UiTheme.Ember.Lightened(0.2f)));
        row.AddChild(UiKit.Label(vm.ActionName.ToUpperInvariant(), TextStyle.H3, UiTheme.BrassBright));
        row.AddChild(new VSeparator());
        string ask = vm.NeedsPoint ? Loc.T("combat.target.choose_point") : vm.MaxTargets > 1 ? Loc.T("combat.target.choose_many", vm.Chosen, vm.MaxTargets) : Loc.T("combat.target.choose_one");
        row.AddChild(UiKit.Label(ask, TextStyle.Body));
        if (vm.Picks != "") row.AddChild(UiKit.Chip(vm.Picks, "ring", UiTheme.Ember.Lightened(0.2f)).ShrinkV());
        if (!vm.NeedsPoint) row.AddChild(UiKit.Chip(Loc.T(vm.ValidTargets == 1 ? "combat.target.valid_one" : "combat.target.valid_n", vm.ValidTargets), "ring", vm.ValidTargets > 0 ? UiTheme.Verdigris : UiTheme.Failure).ShrinkV());
        if (vm.AreaText != "") row.AddChild(UiKit.Chip(vm.AreaText, "expand", UiTheme.Azure).ShrinkV());
        if (vm.RangeFt > 0) row.AddChild(UiKit.Chip(Loc.T("combat.range_ft", vm.RangeFt), "ranged", UiTheme.TextDim).ShrinkV());
        row.AddChild(new VSeparator());
        if (vm.Chosen > 0) row.AddChild(UiKit.HBox(6, UiKit.Key("Enter"), UiKit.Label(Loc.T("combat.target.confirm"), TextStyle.Small)));
        row.AddChild(UiKit.HBox(6, UiKit.Key("Esc"), UiKit.Label(Loc.T("combat.target.cancel"), TextStyle.Small)));
        row.AddChild(UiKit.IconButton("close", 26, ButtonStyle.Ghost, Cancel));
        AddChild(_frame);
        CombatUiExt.Wrap(this, _frame);
        if (vm.Chosen == 0) UiServices.PlaySound("combat.target_mode");
        _chosen = vm.Chosen;
    }

    void Cancel() { UiServices.PlaySound("ui.cancel"); Cancelled?.Invoke(); }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!IsVisibleInTree() || _frame == null) return;
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && GetViewport().GuiGetFocusOwner() is not (LineEdit or TextEdit))
        {
            GetViewport().SetInputAsHandled();
            Cancel();
        }
    }

    // Before the interface sees the key: Enter would otherwise open the text box.
    public override void _Input(InputEvent e)
    {
        if (_chosen == 0 || !IsVisibleInTree() || GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode is Key.Enter or Key.KpEnter) { GetViewport().SetInputAsHandled(); Confirmed?.Invoke(); }
        else if (key.Keycode == Key.Backspace) { GetViewport().SetInputAsHandled(); Undone?.Invoke(); }
    }
}

static class CombatUiExt
{
    /// <summary>Size a free-standing widget to its content, keeping the edge/centre its grow directions imply.</summary>
    public static void Resize(Control host, Vector2 min)
    {
        if (host.CustomMinimumSize == min && host.Size == min) return;
        if (host.GetParent() is Container) { host.CustomMinimumSize = min; return; }
        // remember the edge or centre the grow directions pin, resize, then put that point back
        var r0 = new Rect2(host.Position, host.Size);
        float refX = host.GrowHorizontal switch { Control.GrowDirection.Begin => r0.End.X, Control.GrowDirection.Both => r0.Position.X + r0.Size.X / 2f, _ => r0.Position.X };
        float refY = host.GrowVertical switch { Control.GrowDirection.Begin => r0.End.Y, Control.GrowDirection.Both => r0.Position.Y + r0.Size.Y / 2f, _ => r0.Position.Y };
        host.CustomMinimumSize = min;
        host.Size = min;
        float nx = host.GrowHorizontal switch { Control.GrowDirection.Begin => refX - min.X, Control.GrowDirection.Both => refX - min.X / 2f, _ => refX };
        float ny = host.GrowVertical switch { Control.GrowDirection.Begin => refY - min.Y, Control.GrowDirection.Both => refY - min.Y / 2f, _ => refY };
        host.Position = new Vector2(nx, ny);
    }

    /// <summary>Fit <paramref name="host"/> around its single content frame, now and whenever the frame's minimum size changes.</summary>
    public static void Wrap(Control host, Control frame)
    {
        void Fit()
        {
            if (!GodotObject.IsInstanceValid(frame) || !GodotObject.IsInstanceValid(host)) return;
            var min = frame.GetCombinedMinimumSize();
            frame.Position = Vector2.Zero; frame.Size = min;
            Resize(host, min);
        }
        frame.MinimumSizeChanged += Fit;
        frame.TreeEntered += () => Callable.From(Fit).CallDeferred();
        Fit();
    }

    public static T ShrinkV<T>(this T c) where T : Control { c.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter; return c; }
}

/// <summary>
/// The hit-chance / damage preview beside a hovered target: big percentage, the arithmetic behind it
/// ("+5 to hit vs AC 13"), advantage or disadvantage with its reasons, cover, damage dice with type and average,
/// on-hit riders. For saves it shows the DC and the save ability instead. The host positions it with
/// <see cref="PlaceNear"/> (screen point of the target, e.g. <c>camera.UnprojectPosition</c>).
/// </summary>
public partial class TargetPreviewTip : Control
{
    Frame? _frame;

    public TargetPreviewTip() { MouseFilter = MouseFilterEnum.Ignore; }

    public void SetModel(TargetPreviewVm vm)
    {
        if (_frame != null) { RemoveChild(_frame); _frame.QueueFree(); }
        var accent = vm.OutOfRange ? UiTheme.Failure : UiTheme.Brass;
        _frame = new Frame(FrameStyle.GlassPlain, 14, 10) { Accent = accent, MouseFilter = MouseFilterEnum.Ignore };
        var sb = UiTheme.Box(UiTheme.Night0.A(0.95f), accent.A(0.8f), 1, UiTheme.Radius, 14, 10).WithShadow(14, 0.55f, 4);
        _frame.AddThemeStyleboxOverride("panel", sb);
        var v = UiKit.VBox(6);
        _frame.AddChild(v);

        var head = UiKit.HBox(8);
        var name = UiKit.Label(vm.TargetName, TextStyle.H3, UiTheme.BrassBright);
        name.AddThemeFontSizeOverride("font_size", 15);
        head.AddChild(name);
        head.AddChild(UiKit.Spacer(8));
        if (vm.HpBand != "") head.AddChild(UiKit.Label(InitiativeToken.BandWord(vm.HpBand), TextStyle.Small, InitiativeToken.BandColor(vm.HpBand)));
        v.AddChild(head);

        var main = UiKit.HBox(12);
        var modeCol = vm.Mode == "advantage" ? UiTheme.Success : vm.Mode == "disadvantage" ? UiTheme.Failure : UiTheme.Text;
        if (vm.Kind == "bonus")
        {
            // the attacker's own numbers only: the target's Armor Class is not shown, so no chance is claimed
            main.AddChild(UiKit.Label(UiKit.Signed(vm.ToHitBonus), TextStyle.Number, UiTheme.Text));
            main.AddChild(UiKit.Label(Loc.T("party.to_hit"), TextStyle.Small, UiTheme.TextDim));
        }
        else if (vm.Kind == "dc")
        {
            // a saving throw the target makes: the caster knows their own DC, not the target's bonus
            main.AddChild(UiKit.Label(Loc.Language == "es" ? $"CD {vm.SaveDc}" : $"DC {vm.SaveDc}", TextStyle.Number, UiTheme.Text));
            main.AddChild(UiKit.Label(Loc.Language == "es" ? $"salvación de {vm.SaveAbility}" : $"{vm.SaveAbility} save", TextStyle.Small, UiTheme.TextDim));
        }
        else if (vm.Kind == "auto")
        {
            main.AddChild(UiKit.Label(Loc.T("combat.preview.auto"), TextStyle.Number, UiTheme.Success));
        }
        else
        {
            var pct = UiKit.Label(vm.HitChancePct + "%", TextStyle.Number, vm.OutOfRange ? UiTheme.TextFaint : modeCol);
            pct.AddThemeFontSizeOverride("font_size", 34);
            main.AddChild(pct);
            var calc = UiKit.VBox(0);
            calc.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            if (vm.Kind == "save")
            {
                calc.AddChild(UiKit.Label(Loc.T("combat.preview.fail_chance"), TextStyle.Small, UiTheme.Text));
                calc.AddChild(UiKit.Label(Loc.T("combat.preview.save_line", vm.SaveAbility, vm.SaveDc), TextStyle.Small));
            }
            else
            {
                calc.AddChild(UiKit.Label(Loc.T("combat.preview.to_hit"), TextStyle.Small, UiTheme.Text));
                calc.AddChild(UiKit.Label(Loc.T("combat.preview.attack_line", UiKit.Signed(vm.ToHitBonus), vm.TargetAc) + (vm.CritChancePct > 0 ? "  ·  " + Loc.T("combat.preview.crit", vm.CritChancePct) : ""), TextStyle.Small));
            }
            main.AddChild(calc);
        }
        v.AddChild(main);

        if (vm.Mode != "normal")
            v.AddChild(UiKit.HBox(6, UiKit.Chip(Loc.T("combat.mode." + vm.Mode), vm.Mode == "advantage" ? "chevron_up" : "chevron_down", modeCol, true)));
        foreach (var r in vm.Reasons ?? Array.Empty<string>())
            v.AddChild(UiKit.HBox(6, UiKit.Icon("dot", 9, UiTheme.TextFaint), UiKit.Label(r, TextStyle.Small)));

        if (vm.DamageDice != "")
        {
            v.AddChild(new Divider(UiTheme.BrassDeep, false));
            var dcol = UiTheme.DamageColor(vm.DamageType);
            var dmg = UiKit.HBox(7);
            dmg.AddChild(UiKit.Icon(Icons.Has(vm.DamageType) ? vm.DamageType : "attack", 16, dcol));
            dmg.AddChild(UiKit.Label($"{vm.DamageDice} {Loc.T("combat.dmg." + vm.DamageType)}", TextStyle.Body, dcol));
            if (vm.AverageDamage > 0) dmg.AddChild(UiKit.Label(Loc.T("combat.preview.avg", vm.AverageDamage.ToString("0.#")), TextStyle.Small, UiTheme.TextFaint));
            v.AddChild(dmg);
        }
        foreach (var r in vm.Riders ?? Array.Empty<string>())
            v.AddChild(UiKit.HBox(6, UiKit.Icon("plus", 10, UiTheme.Brass), UiKit.Label(r, TextStyle.Small, UiTheme.Text)));
        if (vm.Warning != "")
            v.AddChild(UiKit.HBox(6, UiKit.Icon("warning", 13, UiTheme.Failure), UiKit.Label(vm.Warning, TextStyle.Small, UiTheme.Failure)));

        _frame.CustomMinimumSize = new Vector2(230, 0);
        AddChild(_frame);
        CombatUiExt.Wrap(this, _frame);
    }

    /// <summary>Put the tip to the right of a screen point (flips left / clamps to stay on screen).</summary>
    public void PlaceNear(Vector2 screenPoint, float gap = 46)
    {
        var screen = GetViewportRect().Size;
        var pos = new Vector2(screenPoint.X + gap, screenPoint.Y - Size.Y * 0.35f);
        if (pos.X + Size.X > screen.X - 8) pos.X = screenPoint.X - gap - Size.X;
        pos.Y = Mathf.Clamp(pos.Y, 8, Mathf.Max(8, screen.Y - Size.Y - 8));
        GlobalPosition = pos;
    }
}

/// <summary>
/// A reaction window (Shield, Uncanny Dodge, opportunity attack). Timer-free: the game waits. Shows what
/// triggered it with the already-rolled result, what the reaction would change, and its cost. Accept = Y or
/// Enter, Decline = N or Esc (unhandled input only). It is a plate in the upper middle with no full-screen scrim,
/// so the world, the log and the composer stay visible and usable. Raises <see cref="Answered"/> once and fades.
/// </summary>
public partial class ReactionPrompt : Control
{
    public event Action<string, bool>? Answered;
    ReactionPromptVm? _vm;
    Frame? _frame;
    bool _done;

    public ReactionPrompt() { MouseFilter = MouseFilterEnum.Ignore; }

    public void SetModel(ReactionPromptVm vm)
    {
        _vm = vm; _done = false;
        if (_frame != null) { RemoveChild(_frame); _frame.QueueFree(); }
        _frame = new Frame(FrameStyle.Glass, 22, 16) { Accent = UiTheme.Violet.Lightened(0.15f), CustomMinimumSize = new Vector2(520, 0) };
        var v = UiKit.VBox(10);
        _frame.AddChild(v);

        var head = UiKit.HBox(12);
        head.AddChild(new PortraitFrame(54, UiServices.Portrait(vm.PortraitKey), vm.DeciderName) { Ring = UiTheme.Violet.Lightened(0.2f), Glow = UiTheme.Violet });
        var titles = UiKit.VBox(2);
        titles.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        titles.AddChild(UiKit.HBox(6, UiKit.Icon("reaction", 11, UiTheme.Violet.Lightened(0.2f)), UiKit.Caps(Loc.T("combat.reaction.caption", vm.DeciderName), UiTheme.Violet.Lightened(0.3f))));
        titles.AddChild(UiKit.HBox(8, UiKit.Icon(vm.Icon, 22, UiTheme.BrassBright), UiKit.Label(vm.Title, TextStyle.H2, UiTheme.BrassBright)));
        head.AddChild(titles);
        head.AddChild(UiKit.Spacer());
        if (vm.TriggerPortraitKey != "")
            head.AddChild(new PortraitFrame(44, UiServices.Portrait(vm.TriggerPortraitKey), "?", PortraitShape.Tile) { Ring = UiTheme.Blood, SizeFlagsVertical = SizeFlags.ShrinkCenter });
        v.AddChild(head);
        v.AddChild(new Divider());

        v.AddChild(UiKit.Rich(UiKit.Esc(vm.TriggerText), 18, null, true));
        if (vm.RollText != "")
        {
            var well = new Frame(FrameStyle.Inset, 12, 7);
            well.AddChild(UiKit.HBox(8, UiKit.Icon("d20", 16, UiTheme.TextDim), UiKit.Rich(vm.RollText, 15)));
            v.AddChild(well);
        }
        if (vm.EffectText != "") v.AddChild(UiKit.HBox(8, IconTop(vm.Icon, UiTheme.Success), UiKit.Rich(vm.EffectText, 16)));
        if (vm.CostText != "") v.AddChild(UiKit.HBox(8, IconTop("reaction", UiTheme.Violet.Lightened(0.2f)), UiKit.Rich(UiKit.Col(vm.CostText, UiTheme.TextDim), 15)));

        var buttons = UiKit.HBox(10);
        if (vm.Citation != "") buttons.AddChild(UiKit.Label(vm.Citation, TextStyle.Small, UiTheme.TextFaint).ShrinkV());
        buttons.AddChild(UiKit.Spacer());
        var no = UiKit.Button(Loc.T("combat.reaction.decline"), ButtonStyle.Normal, "", () => Answer(false));
        var yes = UiKit.Button(Loc.T("combat.reaction.accept", vm.Title), ButtonStyle.Primary, vm.Icon, () => Answer(true));
        buttons.AddChild(UiKit.HBox(6, UiKit.Key("N"), no));
        for (int i = 0; vm.Others != null && i < vm.Others.Count && i < OtherKeys.Length; i++)
        {
            var other = vm.Others[i];
            var b = UiKit.Button(other.Title, ButtonStyle.Normal, "", () => Answer(true, other.ReactionId));
            b.TooltipText = other.Tip;
            buttons.AddChild(UiKit.HBox(6, UiKit.Key(OtherKeys[i].ToString()), b));
        }
        buttons.AddChild(UiKit.HBox(6, UiKit.Key("Y"), yes));
        v.AddChild(buttons);

        AddChild(_frame);
        CombatUiExt.Wrap(this, _frame);
        UiServices.PlaySound("combat.reaction_prompt");
    }

    static Control IconTop(string icon, Color c)
    {
        var i = UiKit.Icon(icon, 16, c);
        i.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        return UiKit.Margin(i, 0, 3, 0, 0);
    }

    public override void _Ready() => Motion.FadeIn(this, Motion.Normal);

    static readonly Key[] OtherKeys = { Key.T, Key.U };

    void Answer(bool accept, string? instead = null)
    {
        if (_done || _vm == null) return;
        _done = true;
        UiServices.PlaySound(accept ? "combat.reaction_accept" : "combat.reaction_decline");
        Answered?.Invoke(instead ?? _vm.ReactionId, accept);
        Motion.FadeOut(this, Motion.Fast);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (_done || _vm == null || !IsVisibleInTree()) return;
        if (e is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        int other = Array.IndexOf(OtherKeys, k.Keycode);
        if (other >= 0 && _vm.Others is { } more && other < more.Count) { GetViewport().SetInputAsHandled(); Answer(true, more[other].ReactionId); return; }
        bool? a = k.Keycode switch { Key.Y or Key.Enter or Key.KpEnter => true, Key.N or Key.Escape => false, _ => null };
        if (a is { } accept) { GetViewport().SetInputAsHandled(); Answer(accept); }
    }
}

/// <summary>
/// A momentary full-width banner: "YOUR TURN — Maren", "Roll for initiative", "Victory · 150 XP".
/// <see cref="Play"/> sweeps it in, holds and fades; it never blocks input.
/// </summary>
public partial class CombatBanner : Control
{
    CombatBannerVm? _vm;
    float _open = 1;

    public CombatBanner()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(760, 84);
    }

    public void SetModel(CombatBannerVm vm) { _vm = vm; QueueRedraw(); }

    /// <summary>Show, hold for <paramref name="hold"/> seconds, fade out (the control stays, hidden).</summary>
    public void Play(CombatBannerVm vm, float hold = 1.4f)
    {
        SetModel(vm);
        Visible = true;
        UiServices.PlaySound("combat.banner." + vm.Tone);
        if (Motion.Reduced || !IsInsideTree()) { _open = 1; Modulate = Colors.White; GetTree()?.CreateTimer(hold).Connect(SceneTreeTimer.SignalName.Timeout, Callable.From(() => Visible = false)); return; }
        Modulate = Colors.White with { A = 0 }; _open = 0;
        var tw = CreateTween();
        tw.SetParallel();
        tw.TweenProperty(this, "modulate:a", 1f, 0.25f);
        tw.TweenMethod(Callable.From<float>(x => { _open = x; QueueRedraw(); }), 0f, 1f, 0.5f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
        tw.Chain().TweenInterval(hold);
        tw.Chain().TweenProperty(this, "modulate:a", 0f, 0.45f);
        tw.Chain().TweenCallback(Callable.From(() => Visible = false));
    }

    public override void _Draw()
    {
        if (_vm == null) return;
        var accent = _vm.Tone switch { "victory" => UiTheme.Crit, "defeat" => UiTheme.Failure, "start" => UiTheme.Ember, _ => UiTheme.BrassBright };
        float w = Size.X * (0.55f + 0.45f * _open), x0 = (Size.X - w) / 2, h = Size.Y;
        var mid = UiTheme.Night0.A(0.86f); var none = UiTheme.Night0.A(0);
        float e = w * 0.3f;
        void Quad(float a, float b, Color ca, Color cb) => DrawPolygon(new[] { new Vector2(a, 8), new Vector2(b, 8), new Vector2(b, h - 8), new Vector2(a, h - 8) }, new[] { ca, cb, cb, ca });
        Quad(x0, x0 + e, none, mid); Quad(x0 + e, x0 + w - e, mid, mid); Quad(x0 + w - e, x0 + w, mid, none);
        var line = accent.A(0.9f); var clear = accent.A(0);
        foreach (float y in new[] { 8.5f, h - 8.5f })
            DrawPolylineColors(new[] { new Vector2(x0, y), new Vector2(x0 + e, y), new Vector2(x0 + w - e, y), new Vector2(x0 + w, y) }, new[] { clear, line, line, clear }, 1.5f);
        float cx = Size.X / 2;
        foreach (float y in new[] { 8.5f, h - 8.5f })
            DrawColoredPolygon(new[] { new Vector2(cx - 5, y), new Vector2(cx, y - 5), new Vector2(cx + 5, y), new Vector2(cx, y + 5) }, accent);
        var f = UiTheme.Display(700, 4);
        string title = _vm.Title.ToUpperInvariant();
        int fs = 30;
        var ts = f.GetStringSize(title, HorizontalAlignment.Left, -1, fs);
        float iconW = _vm.Icon != "" ? 38 : 0;
        float ty = _vm.Subtitle != "" ? h / 2 - 12 : h / 2;
        float tx = cx - (ts.X + iconW) / 2;
        if (_vm.Icon != "") DrawTextureRect(Icons.Get(_vm.Icon), new Rect2(tx, ty - 14, 28, 28), false, accent);
        var pos = new Vector2(tx + iconW, ty - ts.Y / 2 + f.GetAscent(fs));
        DrawStringOutline(f, pos, title, HorizontalAlignment.Left, -1, fs, 6, UiTheme.Night0.A(0.6f));
        DrawString(f, pos, title, HorizontalAlignment.Left, -1, fs, accent);
        if (_vm.Subtitle != "")
        {
            var sf = UiTheme.NarrationItalic();
            var ss = sf.GetStringSize(_vm.Subtitle, HorizontalAlignment.Left, -1, 18);
            DrawString(sf, new Vector2(cx - ss.X / 2, h / 2 + 8 + sf.GetAscent(18)), _vm.Subtitle, HorizontalAlignment.Left, -1, 18, UiTheme.Text);
        }
    }
}
