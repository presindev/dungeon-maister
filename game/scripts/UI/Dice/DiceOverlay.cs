using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The dice and stakes moment. A parchment card slides in from the right with who is rolling, what for and the
/// DM's stakes; for high-risk checks it waits for "Roll" or "Think again". Then a 3D d20 (two with Advantage or
/// Disadvantage) is thrown across the middle of the screen and lands on the engine's number, the modifiers tally
/// in, and the verdict is struck. A compact one-line variant serves low-risk and attack rolls.
///
/// The overlay is full-rect but mouse-transparent except for the card, never takes keyboard focus (the composer
/// keeps its draft and caret) and leaves the bottom 170 px free. It only displays: every number comes from the
/// view models. Audio hooks go through <see cref="UiServices.PlaySound"/>: dice.card, dice.roll, dice.land,
/// dice.settle, dice.tally, check.success, check.failure, check.crit, check.fumble.
/// </summary>
public partial class DiceOverlay : Control
{
    /// <summary>The verdict of a roll has been shown (full or compact).</summary>
    public event Action<RollVm>? Rolled;
    /// <summary>The overlay was closed (Continue, Think again, or <see cref="Dismiss"/>).</summary>
    public event Action? Dismissed;
    /// <summary>The player answered the go-ahead question (true = roll).</summary>
    public event Action<bool>? Answered;

    public DiceSkin Skin { get; set; } = DiceSkin.Bone;
    /// <summary>Centre of the compact roll strip, as a fraction of the screen.</summary>
    public Vector2 CompactAnchor { get; set; } = new(0.5f, 0.71f);
    /// <summary>Seconds after which a finished full roll closes by itself (0 = wait for Continue or Dismiss).</summary>
    public float AutoDismissSeconds { get; set; }
    public bool IsOpen => _card.Visible || _stage.Visible;
    /// <summary>The 3D stage of the full roll (exposed for the lab and for host-side effects).</summary>
    public DiceTray Tray => _tray;
    public DiceTray CompactTray => _compactTray;

    const float CardWidth = 430, StageW = 720, StageH = 400;

    Frame _card = null!;
    VBoxContainer _cardBox = null!;
    HBoxContainer _buttons = null!;
    Control _stage = null!;
    DiceVignette _vignette = null!;
    DiceFlare _flare = null!;
    DiceTray _tray = null!;
    HBoxContainer _tally = null!;
    Label _verdict = null!, _consequence = null!;
    DiceRule _rule = null!;
    Frame _compact = null!;
    DiceTray _compactTray = null!;
    Label _compactTitle = null!, _compactVerdict = null!;
    RichTextLabel _compactLine = null!;

    CheckVm? _check;
    TaskCompletionSource<bool>? _ask;
    bool _awaitingContinue;
    float _cardSlide;
    int _gen, _compactGen;

    public DiceOverlay()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        FocusMode = FocusModeEnum.None;
    }

    public override void _Ready()
    {
        Theme ??= UiTheme.Theme;
        _stage = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _stage.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_stage);

        _vignette = new DiceVignette();
        _stage.AddChild(_vignette);
        _flare = new DiceFlare();
        _stage.AddChild(_flare);
        _tray = new DiceTray(new Vector2(StageW, StageH));
        _tray.Bounced += (_, n) => { if (n < 3) UiServices.PlaySound("dice.land"); };
        _tray.Settled += () => UiServices.PlaySound("dice.settle");
        _stage.AddChild(_tray);
        _tally = UiKit.HBox(14);
        _tally.Alignment = BoxContainer.AlignmentMode.Center;
        _stage.AddChild(_tally);
        _verdict = UiKit.Label("", TextStyle.H1);
        _verdict.AddThemeFontOverride("font", UiTheme.Display(700, 6));
        _verdict.AddThemeFontSizeOverride("font_size", 46);
        Outline(_verdict, 10);
        _verdict.HorizontalAlignment = HorizontalAlignment.Center;
        _stage.AddChild(_verdict);
        _rule = new DiceRule();
        _stage.AddChild(_rule);
        _consequence = UiKit.Label("", TextStyle.Narration);
        _consequence.AddThemeFontOverride("font", UiTheme.NarrationItalic());
        _consequence.HorizontalAlignment = HorizontalAlignment.Center;
        _consequence.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Outline(_consequence, 6);
        _stage.AddChild(_consequence);

        _card = new Frame(FrameStyle.Parchment, 28, 24) { Visible = false, MouseFilter = MouseFilterEnum.Stop };
        _cardBox = UiKit.VBox(UiTheme.S3);
        _card.AddChild(_cardBox);
        AddChild(_card);

        _compact = new Frame(FrameStyle.GlassPlain, 14, 6) { Visible = false, MouseFilter = MouseFilterEnum.Ignore };
        _compactTray = new DiceTray(new Vector2(150, 76), 2.5f, dropIn: true);
        _compactTray.Bounced += (_, n) => { if (n < 2) UiServices.PlaySound("dice.land"); };
        _compactTitle = UiKit.Caps("", null, true);
        _compactLine = UiKit.Rich("", 18);
        _compactLine.AutowrapMode = TextServer.AutowrapMode.Off;
        _compactLine.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _compactVerdict = UiKit.Label("", TextStyle.H3);
        _compactVerdict.AddThemeFontOverride("font", UiTheme.Display(700, 3));
        _compactVerdict.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var text = UiKit.VBox(0, _compactTitle, _compactLine);
        text.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _compact.AddChild(UiKit.HBox(10, _compactTray, text, UiKit.Spacer(6, false), _compactVerdict, UiKit.Spacer(4, false)));
        AddChild(_compact);
    }

    static void Outline(Label l, int size)
    {
        l.AddThemeConstantOverride("outline_size", size);
        l.AddThemeColorOverride("font_outline_color", UiTheme.Night0.A(0.9f));
    }

    // ── Public API ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Slide in the stakes card for a check. Replaces whatever the overlay was showing.</summary>
    public void ShowCheck(CheckVm check)
    {
        _gen++;
        _ask?.TrySetResult(false);
        _ask = null; _awaitingContinue = false;
        _check = check;
        ResetStage();
        BuildCard(check);
        _card.Visible = true;
        _card.Modulate = Colors.White;
        UiServices.PlaySound("dice.card");
        if (Motion.Reduced) { _cardSlide = 0; return; }
        _cardSlide = 90;
        _card.Modulate = Colors.White.A(0);
        var tw = CreateTween().SetParallel();
        tw.TweenMethod(Callable.From<float>(v => _cardSlide = v), 90f, 0f, Motion.Slow).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
        tw.TweenProperty(_card, "modulate:a", 1f, Motion.Normal);
    }

    /// <summary>
    /// Offer "Roll" / "Think again" on the card and wait for the answer (Enter or Space rolls, Esc thinks again).
    /// Call it for high-risk checks only; lower-risk checks go straight to <see cref="PlayRoll"/>.
    /// "Think again" closes the overlay and returns false; the composer keeps its draft.
    /// </summary>
    public Task<bool> AskGoAhead()
    {
        if (_check == null) return Task.FromResult(true);
        _ask?.TrySetResult(false);
        var ask = _ask = new TaskCompletionSource<bool>();
        ShowButtons(asking: true);
        return ask.Task;
    }

    /// <summary>
    /// Throw the dice for the shown check, tally the modifiers and strike the verdict. Completes when the verdict
    /// is on screen; the overlay then waits for Continue (or <see cref="AutoDismissSeconds"/>, or <see cref="Dismiss"/>).
    /// </summary>
    public async Task PlayRoll(RollVm roll)
    {
        int gen = ++_gen;
        _ask?.TrySetResult(true);
        _ask = null; _awaitingContinue = false;
        ClearButtons();
        ResetStage();
        _stage.Visible = true;
        Motion.FadeIn(_stage, Motion.Normal);
        _tray.Skin = Skin;
        BuildTally(roll);
        Layout();

        var numbers = Numbers(roll, out int kept);
        UiServices.PlaySound("dice.roll");
        float flight = _tray.Roll(numbers, (ulong)(roll.Natural * 31 + (roll.Other ?? 0) * 7 + roll.Total + 1));
        await Motion.Wait(this, flight + (Motion.Reduced ? 0f : 0.12f));
        if (gen != _gen) return;

        bool crit = roll.Outcome == RollOutcome.CriticalSuccess || roll.Natural == 20;
        bool fumble = roll.Outcome == RollOutcome.CriticalFailure || roll.Natural == 1;
        if (numbers.Count == 2) _tray.Mark(1 - kept, DieMark.Dropped);
        _tray.Mark(kept, crit ? DieMark.Crit : fumble ? DieMark.Fumble : DieMark.Kept);
        if (crit) _flare.Play(_tray.Position + _tray.DiePoint(kept), UiTheme.Crit);
        if (fumble) _flare.Play(_tray.Position + _tray.DiePoint(kept), new Color(0.9f, 0.2f, 0.15f), rays: false);
        await Motion.Wait(this, Motion.Reduced ? 0f : 0.35f);
        if (gen != _gen) return;

        // the tally counts in term by term
        foreach (var node in _tally.GetChildren())
        {
            if (node is not CanvasItem term) continue;
            Motion.FadeIn(term, Motion.Fast);
            if (term.HasMeta("beat")) { UiServices.PlaySound("dice.tally"); await Motion.Wait(this, Motion.Reduced ? 0f : 0.22f); }
            if (gen != _gen) return;
        }
        await Motion.Wait(this, Motion.Reduced ? 0f : 0.18f);
        if (gen != _gen) return;

        ShowVerdict(roll);
        Rolled?.Invoke(roll);
        await Motion.Wait(this, Motion.Reduced ? 0f : 0.55f);
        if (gen != _gen) return;
        if (_card.Visible) { ShowButtons(asking: false); _awaitingContinue = true; }
        if (AutoDismissSeconds > 0)
        {
            await Motion.Wait(this, AutoDismissSeconds);
            if (gen == _gen) Dismiss();
        }
    }

    /// <summary>
    /// The small variant for low-risk auto-rolls and attack rolls: a strip with a little die and a one-line tally
    /// that shows itself, then fades. It does not touch the stakes card. Completes when it has faded.
    /// </summary>
    public async Task PlayRollCompact(RollVm roll, float holdSeconds = 1.6f)
    {
        int gen = ++_compactGen;
        _compactTray.Skin = Skin;
        _compactTitle.Text = roll.Title.ToUpperInvariant();
        _compactTitle.Visible = roll.Title != "";
        _compactLine.Text = "";
        _compactVerdict.Text = "";
        _compact.Visible = true;
        _compact.Modulate = Colors.White;
        Motion.FadeIn(_compact, Motion.Fast);
        var numbers = Numbers(roll, out int kept);
        UiServices.PlaySound("dice.roll");
        float flight = _compactTray.Roll(numbers, (ulong)(roll.Natural * 13 + roll.Total + 5));
        await Motion.Wait(this, flight);
        if (gen != _compactGen) return;
        bool crit = roll.Outcome == RollOutcome.CriticalSuccess || roll.Natural == 20;
        bool fumble = roll.Outcome == RollOutcome.CriticalFailure || roll.Natural == 1;
        if (numbers.Count == 2) _compactTray.Mark(1 - kept, DieMark.Dropped);
        _compactTray.Mark(kept, crit ? DieMark.Crit : fumble ? DieMark.Fumble : DieMark.None);
        _compactLine.Text = CompactLine(roll);
        Motion.FadeIn(_compactLine, Motion.Fast);
        var (word, colour, sound) = Verdict(roll.Outcome, compact: true);
        _compactVerdict.Text = word;
        _compactVerdict.AddThemeColorOverride("font_color", colour);
        Motion.FadeIn(_compactVerdict, Motion.Normal, Motion.Reduced ? 0 : 0.15f);
        if (sound != "") UiServices.PlaySound(sound);
        Rolled?.Invoke(roll);
        await Motion.Wait(this, holdSeconds);
        if (gen != _compactGen) return;
        Motion.FadeOut(_compact, Motion.Slow);
        await Motion.Wait(this, Motion.Reduced ? 0f : Motion.Slow);
    }

    /// <summary>Close the card and the stage. A pending <see cref="AskGoAhead"/> resolves to false.</summary>
    public void Dismiss()
    {
        _gen++;
        bool wasOpen = IsOpen;
        _ask?.TrySetResult(false);
        _ask = null; _awaitingContinue = false;
        _check = null;
        if (_card.Visible) Motion.FadeOut(_card, Motion.Normal);
        if (_stage.Visible) Motion.FadeOut(_stage, Motion.Normal);
        if (wasOpen) Dismissed?.Invoke();
    }

    // ── Input ──────────────────────────────────────────────────────────────────────────────────────────────

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        bool go = key.Keycode is Key.Enter or Key.KpEnter or Key.Space;
        bool back = key.Keycode == Key.Escape;
        if ((go || back) && TakeKey(go)) GetViewport().SetInputAsHandled();
    }

    /// <summary>Enter (go) or Escape for the card, also when it was pressed in an empty text box. False when the card waits for nothing.</summary>
    public bool TakeKey(bool go)
    {
        if (_ask != null) Answer(go);
        else if (_awaitingContinue) Dismiss();
        else return false;
        return true;
    }

    void Answer(bool roll)
    {
        var ask = _ask;
        if (ask == null) return;
        _ask = null;
        Answered?.Invoke(roll);
        if (roll) ClearButtons(); else Dismiss();
        ask.TrySetResult(roll);
    }

    // ── Card ───────────────────────────────────────────────────────────────────────────────────────────────

    void BuildCard(CheckVm c)
    {
        foreach (var n in _cardBox.GetChildren()) { _cardBox.RemoveChild(n); n.QueueFree(); }
        var portrait = new PortraitFrame(58, UiServices.Portrait(c.PortraitKey), c.ActorName) { Ring = UiTheme.InkSoft, FallbackTint = UiTheme.InkSoft };
        var kind = UiKit.HBox(6);
        if (c.IconId != "") kind.AddChild(UiKit.Icon(c.IconId, 15, UiTheme.InkSoft));
        kind.AddChild(UiKit.Label(c.Title.ToUpperInvariant(), TextStyle.InkCaps));
        var who = UiKit.VBox(2, kind, UiKit.Label(c.ActorName, TextStyle.InkH3));
        who.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _cardBox.AddChild(UiKit.HBox(UiTheme.S3, portrait, who));
        _cardBox.AddChild(UiKit.Label(c.Approach, TextStyle.InkH2, null, true));
        _cardBox.AddChild(new Divider(UiTheme.InkFaint));
        if (c.Stakes != "") _cardBox.AddChild(UiKit.Label(c.Stakes, TextStyle.InkNarration, null, true));

        var chips = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore };
        chips.AddThemeConstantOverride("h_separation", 6); chips.AddThemeConstantOverride("v_separation", 6);
        if (c.Target is { } target)
            chips.AddChild(c.ShowTarget
                ? UiKit.Chip($"{c.TargetLabel} {target}", "", null, false, true)
                : UiKit.Chip(Loc.T("dice.target_hidden", c.TargetLabel), "lock", null, false, true));
        if (c.Mode == RollMode.Advantage) chips.AddChild(UiKit.Chip(Loc.T("dice.advantage"), "chevron_up", new Color("#2f6b52"), true, true));
        if (c.Mode == RollMode.Disadvantage) chips.AddChild(UiKit.Chip(Loc.T("dice.disadvantage"), "chevron_down", new Color("#8c2f27"), true, true));
        switch (c.Risk)
        {
            case CheckRisk.High: chips.AddChild(UiKit.Chip(Loc.T("dice.risk.high"), "danger", new Color("#8c2f27"), false, true)); break;
            case CheckRisk.Low: chips.AddChild(UiKit.Chip(Loc.T("dice.risk.low"), "", UiTheme.InkFaint, false, true)); break;
        }
        _cardBox.AddChild(chips);

        var notes = new List<string>();
        if (c.Modifiers != null)
            foreach (var m in c.Modifiers) notes.Add(m.Dice != "" ? $"{m.Label} +{m.Dice}" : $"{m.Label} {UiKit.Signed(m.Value)}");
        if (notes.Count > 0) _cardBox.AddChild(UiKit.Label(string.Join("  ·  ", notes), TextStyle.InkDim, null, true));
        if (c.Mode != RollMode.Normal && c.ModeReason != "")
        {
            var why = UiKit.Label(c.ModeReason, TextStyle.InkDim, null, true);
            why.AddThemeFontOverride("font", UiTheme.BodyItalic());
            _cardBox.AddChild(why);
        }
        _buttons = UiKit.HBox(UiTheme.S2);
        _buttons.CustomMinimumSize = new Vector2(0, 40);
        _cardBox.AddChild(UiKit.Spacer(2, false));
        _cardBox.AddChild(_buttons);
        ClearButtons();
        _card.Size = new Vector2(CardWidth, 0);
    }

    void ClearButtons()
    {
        if (_buttons == null || !IsInstanceValid(_buttons)) return;
        foreach (var n in _buttons.GetChildren()) { _buttons.RemoveChild(n); n.QueueFree(); }
        _buttons.Visible = false;
    }

    void ShowButtons(bool asking)
    {
        if (_buttons == null || !IsInstanceValid(_buttons)) return;
        ClearButtons();
        _buttons.Visible = true;
        if (asking)
        {
            var roll = UiKit.Button(Loc.T("dice.roll"), ButtonStyle.InkPrimary, "d20", () => Answer(true));
            var think = UiKit.Button(Loc.T("dice.think_again"), ButtonStyle.Ink, "", () => Answer(false));
            roll.FocusMode = FocusModeEnum.None; think.FocusMode = FocusModeEnum.None;
            _buttons.AddChild(roll); _buttons.AddChild(UiKit.Key("Enter"));
            _buttons.AddChild(UiKit.Spacer());
            _buttons.AddChild(think); _buttons.AddChild(UiKit.Key("Esc"));
        }
        else
        {
            var go = UiKit.Button(Loc.T("dice.continue"), ButtonStyle.InkPrimary, "", Dismiss);
            go.FocusMode = FocusModeEnum.None;
            _buttons.AddChild(UiKit.Spacer());
            _buttons.AddChild(go); _buttons.AddChild(UiKit.Key("Enter"));
        }
        Motion.FadeIn(_buttons, Motion.Normal);
    }

    // ── Stage ──────────────────────────────────────────────────────────────────────────────────────────────

    void ResetStage()
    {
        _stage.Visible = false;
        foreach (var n in _tally.GetChildren()) { _tally.RemoveChild(n); n.QueueFree(); }
        _verdict.Text = ""; _verdict.Modulate = Colors.White.A(0);
        _consequence.Text = ""; _consequence.Modulate = Colors.White.A(0);
        _rule.Progress = 0;
        _flare.Stop();
    }

    /// <summary>Dice left to right, and which index is the one that counts.</summary>
    static List<int> Numbers(RollVm roll, out int kept)
    {
        kept = 0;
        if (roll.Other is not { } other || roll.Mode == RollMode.Normal) return new List<int> { roll.Natural };
        // vary which side the kept die lands on, deterministically
        kept = (roll.Natural + other) % 2;
        return kept == 0 ? new List<int> { roll.Natural, other } : new List<int> { other, roll.Natural };
    }

    Control Term(string number, string caption, Color colour, int size, bool beat = true)
    {
        var n = UiKit.Label(number, TextStyle.Number, colour);
        n.AddThemeFontSizeOverride("font_size", size);
        n.HorizontalAlignment = HorizontalAlignment.Center;
        Outline(n, 8);
        var c = UiKit.Label(caption.ToUpperInvariant(), TextStyle.CapsDim, UiTheme.TextDim);
        c.AddThemeFontSizeOverride("font_size", 11);
        c.HorizontalAlignment = HorizontalAlignment.Center;
        Outline(c, 5);
        var v = UiKit.VBox(-4, n, c);
        v.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        v.Modulate = Colors.White.A(0);
        if (beat) v.SetMeta("beat", true);
        return v;
    }

    void BuildTally(RollVm roll)
    {
        string dieCaption = roll.Mode switch { RollMode.Advantage => Loc.T("dice.advantage"), RollMode.Disadvantage => Loc.T("dice.disadvantage"), _ => "d20" };
        _tally.AddChild(Term(roll.Natural.ToString(), dieCaption, UiTheme.Text, 34));
        foreach (var m in roll.Modifiers)
        {
            string caption = m.Dice != "" ? $"{m.Label} {m.Dice}" : m.Label;
            _tally.AddChild(Term((m.Value >= 0 ? "+ " : "− ") + Math.Abs(m.Value), caption, m.Value >= 0 ? UiTheme.Text : UiTheme.Failure.Lerp(UiTheme.Text, 0.3f), 34));
        }
        _tally.AddChild(Term("= " + roll.Total, Loc.T("dice.total"), UiTheme.BrassBright, 44));
        if (roll.Target is { } target)
            _tally.AddChild(Term(roll.ShowTarget ? $"{Loc.T("dice.vs")} {roll.TargetLabel} {target}" : $"{Loc.T("dice.vs")} {roll.TargetLabel} ?", roll.ShowTarget ? Loc.T("dice.target") : Loc.T("dice.target_hidden", roll.TargetLabel), UiTheme.TextDim, 28, beat: false));
    }

    static (string word, Color colour, string sound) Verdict(RollOutcome o, bool compact = false) => o switch
    {
        RollOutcome.Success => (Loc.T("dice.success"), UiTheme.Success, "check.success"),
        RollOutcome.Failure => (Loc.T("dice.failure"), UiTheme.Failure, "check.failure"),
        RollOutcome.CriticalSuccess => (Loc.T(compact ? "dice.crit_short" : "dice.crit_success"), UiTheme.Crit, "check.crit"),
        RollOutcome.CriticalFailure => (Loc.T(compact ? "dice.fumble_short" : "dice.crit_failure"), UiTheme.Failure, "check.fumble"),
        _ => ("", UiTheme.Text, ""),
    };

    void ShowVerdict(RollVm roll)
    {
        var (word, colour, sound) = Verdict(roll.Outcome);
        if (word == "") { if (roll.Consequence == "") return; }
        _verdict.Text = word;
        _verdict.AddThemeColorOverride("font_color", colour);
        _rule.Color = colour.Lerp(UiTheme.Brass, 0.55f);
        _consequence.Text = roll.Consequence;
        Layout();
        if (sound != "") UiServices.PlaySound(sound);
        if (Motion.Reduced)
        {
            _verdict.Modulate = Colors.White; _consequence.Modulate = Colors.White; _rule.Progress = 1;
            return;
        }
        _verdict.PivotOffset = _verdict.Size / 2f;
        bool big = roll.Outcome is RollOutcome.CriticalSuccess or RollOutcome.CriticalFailure;
        _verdict.Scale = Vector2.One * (big ? 1.7f : 1.35f);
        var tw = CreateTween().SetParallel();
        tw.TweenProperty(_verdict, "modulate:a", 1f, 0.16f);
        tw.TweenProperty(_verdict, "scale", Vector2.One, big ? 0.5f : 0.36f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
        tw.TweenMethod(Callable.From<float>(v => _rule.Progress = v), 0f, 1f, 0.6f).SetDelay(0.12f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tw.TweenProperty(_consequence, "modulate:a", 1f, 0.4f).SetDelay(0.35f);
    }

    static string CompactLine(RollVm r)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append($"[b]{r.Natural}[/b]");
        if (r.Other is { } o && r.Mode != RollMode.Normal) sb.Append(UiKit.Col($" ({o})", UiTheme.TextFaint));
        foreach (var m in r.Modifiers)
            sb.Append(UiKit.Col(m.Value >= 0 ? " + " : " − ", UiTheme.TextDim)).Append(Math.Abs(m.Value)).Append(' ').Append(UiKit.Col(UiKit.Esc(m.Label), UiTheme.TextDim));
        sb.Append(UiKit.Col(" = ", UiTheme.TextDim)).Append(UiKit.Col($"[b]{r.Total}[/b]", UiTheme.BrassBright));
        if (r.Target is { } t) sb.Append(UiKit.Col(r.ShowTarget ? $"  {Loc.T("dice.vs")} {r.TargetLabel} {t}" : $"  {Loc.T("dice.vs")} {Loc.T("dice.target_hidden", r.TargetLabel)}", UiTheme.TextDim));
        return sb.ToString();
    }

    // ── Layout ─────────────────────────────────────────────────────────────────────────────────────────────

    public override void _Process(double delta)
    {
        if (_card.Visible || _stage.Visible || _compact.Visible) Layout();
    }

    void Layout()
    {
        var s = Size;
        if (_card.Visible)
        {
            float h = _card.GetCombinedMinimumSize().Y;
            _card.Size = new Vector2(CardWidth, h);
            float maxY = Mathf.Max(24, s.Y - 170 - h);
            _card.Position = new Vector2(s.X - CardWidth - 44 + _cardSlide, Mathf.Min(Mathf.Max(56, s.Y * 0.14f), maxY));
        }
        if (_stage.Visible)
        {
            float cx = Mathf.Min(s.X * 0.5f - 30, s.X - CardWidth - 44 - StageW * 0.5f + 90);
            float top = Mathf.Max(40, s.Y * 0.5f - 300);
            // the stage reaches the right screen edge (under the card), so the dice roll in from off-screen
            float half = Mathf.Max(StageW / 2f, s.X - cx);
            _tray.Resize(new Vector2(half * 2f, StageH));
            _tray.Position = new Vector2(cx - half, top);
            _vignette.Position = new Vector2(cx - 560, top - 120);
            _vignette.Size = new Vector2(1120, 800);
            _flare.Position = Vector2.Zero;
            var ts = _tally.GetCombinedMinimumSize();
            _tally.Size = ts;
            _tally.Position = new Vector2(cx - ts.X / 2f, top + StageH - 34);
            var vs = _verdict.GetCombinedMinimumSize();
            _verdict.Size = vs;
            _verdict.Position = new Vector2(cx - vs.X / 2f, _tally.Position.Y + ts.Y + 2);
            _rule.Size = new Vector2(Mathf.Max(260, vs.X + 80), 11);
            _rule.Position = new Vector2(cx - _rule.Size.X / 2f, _verdict.Position.Y + vs.Y - 2);
            _consequence.Size = new Vector2(620, 0);
            _consequence.Size = new Vector2(620, _consequence.GetCombinedMinimumSize().Y);
            _consequence.Position = new Vector2(cx - 310, _rule.Position.Y + 14);
        }
        if (_compact.Visible)
        {
            var cs = _compact.GetCombinedMinimumSize();
            _compact.Size = cs;
            _compact.Position = new Vector2(s.X * CompactAnchor.X - cs.X / 2f, s.Y * CompactAnchor.Y - cs.Y / 2f);
        }
    }
}

/// <summary>Soft dark ellipse behind the dice and the tally so they read over any scene.</summary>
public partial class DiceVignette : Control
{
    public DiceVignette() { MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        var c = Size / 2f;
        const int n = 48;
        float[] stops = { 0f, 0.45f, 0.75f, 1f };
        float[] alpha = { 0.86f, 0.74f, 0.36f, 0f };
        for (int k = 0; k < stops.Length - 1; k++)
            for (int i = 0; i < n; i++)
            {
                float a0 = Mathf.Tau * i / n, a1 = Mathf.Tau * (i + 1) / n;
                Vector2 P(float a, float r) => c + new Vector2(Mathf.Cos(a) * c.X, Mathf.Sin(a) * c.Y) * r;
                var ci = UiTheme.Night0.A(alpha[k]); var co = UiTheme.Night0.A(alpha[k + 1]);
                DrawPolygon(new[] { P(a0, stops[k]), P(a1, stops[k]), P(a1, stops[k + 1]), P(a0, stops[k + 1]) }, new[] { ci, ci, co, co });
            }
    }
}

/// <summary>A rule that draws itself outward from the centre under the verdict.</summary>
public partial class DiceRule : Control
{
    float _progress;
    public Color Color { get; set; } = UiTheme.Brass;
    public float Progress { get => _progress; set { _progress = value; QueueRedraw(); } }
    public DiceRule() { MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        if (_progress <= 0.001f) return;
        float m = Size.X / 2f, y = Mathf.Floor(Size.Y / 2f) + 0.5f, half = m * _progress;
        var clear = Color.A(0);
        DrawLine(new Vector2(m - half, y) + Vector2.Down, new Vector2(m + half, y) + Vector2.Down, UiTheme.Night0.A(0.7f), 3f);
        DrawPolylineColors(new[] { new Vector2(m - half, y), new Vector2(m - 9, y) }, new[] { clear, Color }, 1.5f, true);
        DrawPolylineColors(new[] { new Vector2(m + 9, y), new Vector2(m + half, y) }, new[] { Color, clear }, 1.5f, true);
        DrawColoredPolygon(new[] { new Vector2(m - 5, y), new Vector2(m, y - 5), new Vector2(m + 5, y), new Vector2(m, y + 5) }, Color);
    }
}

/// <summary>Additive burst behind a die: slow turning rays and a halo for a natural 20, a single dull pulse for a natural 1.</summary>
public partial class DiceFlare : Control
{
    Vector2 _at;
    Color _color;
    bool _rays;
    float _strength, _angle;
    Tween? _tween;

    public DiceFlare()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        SetProcess(false);
    }

    public void Play(Vector2 at, Color color, bool rays = true)
    {
        _at = at; _color = color; _rays = rays;
        _tween?.Kill();
        if (Motion.Reduced) { _strength = rays ? 0.6f : 0.35f; QueueRedraw(); return; }
        _strength = 0;
        SetProcess(true);
        _tween = CreateTween();
        _tween.TweenMethod(Callable.From<float>(v => _strength = v), 0f, 1.3f, 0.18f);
        _tween.TweenMethod(Callable.From<float>(v => _strength = v), 1.3f, rays ? 0.6f : 0.3f, 0.9f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    public void Stop()
    {
        _tween?.Kill();
        _strength = 0;
        SetProcess(false);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        _angle += (float)delta * 0.22f;
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_strength <= 0.001f) return;
        const int rings = 14;
        for (int i = rings; i >= 1; i--)
        {
            float f = i / (float)rings;
            DrawCircle(_at, 150f * f, _color.A(0.035f * _strength * (1.2f - f)), true, -1, true);
        }
        if (!_rays) return;
        const int n = 14;
        for (int i = 0; i < n; i++)
        {
            float a = _angle + Mathf.Tau * i / n;
            float len = (i % 2 == 0 ? 250f : 170f) * (0.85f + 0.15f * _strength);
            float w = i % 2 == 0 ? 0.075f : 0.05f;
            var tip = _at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * len;
            var l = _at + new Vector2(Mathf.Cos(a - w), Mathf.Sin(a - w)) * 62f;
            var r = _at + new Vector2(Mathf.Cos(a + w), Mathf.Sin(a + w)) * 62f;
            var c = _color.A(0.20f * _strength);
            DrawPolygon(new[] { l, r, tip }, new[] { c, c, _color.A(0f) });
        }
    }
}
