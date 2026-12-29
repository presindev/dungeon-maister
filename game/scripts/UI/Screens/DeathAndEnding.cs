using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>A large focusable choice card (control/setup choices only; never dialogue).</summary>
public partial class ChoiceCard : PanelContainer
{
    public event Action? Chosen;
    public bool Disabled { get; }
    readonly Color _accent;
    public VBoxContainer Body { get; }

    public ChoiceCard(string icon, string title, string text, Color accent, bool disabled = false, string disabledReason = "", float width = 330)
    {
        _accent = accent; Disabled = disabled;
        CustomMinimumSize = new Vector2(width, 0);
        FocusMode = disabled ? FocusModeEnum.None : FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = disabled ? CursorShape.Arrow : CursorShape.PointingHand;
        AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
        Body = UiKit.VBox(UiTheme.S2);
        var ic = UiKit.Icon(icon, 34, disabled ? UiTheme.TextFaint : accent);
        ic.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        Body.AddChild(ic);
        Body.AddChild(UiKit.Label(title.ToUpperInvariant(), TextStyle.H3, disabled ? UiTheme.TextFaint : UiTheme.Text, true));
        Body.AddChild(UiKit.Label(text, TextStyle.Body, disabled ? UiTheme.TextFaint : UiTheme.TextDim, true));
        if (disabled && disabledReason != "")
            Body.AddChild(UiKit.HBox(6, UiKit.Icon("lock", 14, UiTheme.Failure.A(0.8f)), UiKit.Label(disabledReason, TextStyle.Small, UiTheme.Failure.Lerp(UiTheme.TextDim, 0.3f), true)));
        AddChild(Body);
        Style(false);
        FocusEntered += () => { Style(true); UiServices.PlaySound("ui.hover"); };
        FocusExited += () => Style(false);
        MouseEntered += () => { if (!Disabled && !HasFocus()) Style(true); };
        MouseExited += () => { if (!HasFocus()) Style(false); };
    }

    void Style(bool hot)
    {
        var sb = UiTheme.Box(hot ? UiTheme.Night2.A(0.97f) : UiTheme.Night1.A(0.9f), hot ? _accent : UiTheme.BrassDim.A(Disabled ? 0.25f : 0.6f), hot ? 2 : 1, 4, 24, 22);
        if (hot) { sb.ShadowColor = _accent.A(0.3f); sb.ShadowSize = 18; }
        AddThemeStyleboxOverride("panel", sb);
    }

    public override void _GuiInput(InputEvent e)
    {
        if (Disabled) return;
        bool click = e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
        bool key = e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Enter or Key.KpEnter or Key.Space };
        if (click || key) { AcceptEvent(); UiServices.PlaySound("ui.confirm"); Chosen?.Invoke(); }
    }
}

/// <summary>
/// The protagonist has died. A short epitaph, then three control choices: end the tale, take over an eligible
/// companion, or create a new character. These are setup choices, not dialogue. There is deliberately no Esc.
/// </summary>
public partial class DeathDialog : Control
{
    /// <summary>kind: "end" | "companion" | "new"; companionId is set for "companion".</summary>
    public event Action<string, string?>? Chosen;
    DeathVm? _vm;
    VBoxContainer _col = null!;

    public DeathDialog()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public void SetModel(DeathVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Blood));
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        _col = UiKit.VBox(UiTheme.S3);
        _col.CustomMinimumSize = new Vector2(1100, 0);
        center.AddChild(_col);
        if (_vm != null) Fill();
        UiServices.PlaySound("death.toll");
    }

    void Fill()
    {
        var vm = _vm!;
        foreach (var c in _col.GetChildren()) { _col.RemoveChild(c); c.QueueFree(); }
        var portrait = new PortraitFrame(124, UiServices.Portrait(vm.PortraitKey), vm.Name) { Dimmed = true, Ring = UiTheme.Blood, RingWidth = 2.5f, Glow = UiTheme.Blood.A(0.7f), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _col.AddChild(portrait);
        var cap = UiKit.Caps(Loc.T("shell.death.caption"), UiTheme.Blood.Lerp(UiTheme.Text, 0.35f)); cap.HorizontalAlignment = HorizontalAlignment.Center;
        _col.AddChild(cap);
        var name = UiKit.Label(Loc.T("shell.death.title", vm.Name), TextStyle.H1); name.HorizontalAlignment = HorizontalAlignment.Center;
        name.AddThemeFontSizeOverride("font_size", 42);
        _col.AddChild(name);
        var cause = UiKit.Label($"{vm.Cause}  ·  {vm.Where}", TextStyle.Small, UiTheme.TextDim); cause.HorizontalAlignment = HorizontalAlignment.Center;
        _col.AddChild(cause);
        _col.AddChild(new Divider(UiTheme.Blood.Darkened(0.2f)) { CustomMinimumSize = new Vector2(380, 11), SizeFlagsHorizontal = SizeFlags.ShrinkCenter });
        var ep = UiKit.Label(vm.Epitaph, TextStyle.Narration, UiTheme.Text, true); ep.HorizontalAlignment = HorizontalAlignment.Center;
        ep.AddThemeFontOverride("font", UiTheme.NarrationItalic()); ep.AddThemeFontSizeOverride("font_size", 23);
        var epBox = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(780, 0) };
        epBox.AddChild(ep);
        _col.AddChild(epBox);
        _col.AddChild(UiKit.Spacer(14, false));
        var what = UiKit.Caps(Loc.T("shell.death.what_now"), null, true); what.HorizontalAlignment = HorizontalAlignment.Center;
        _col.AddChild(what);

        var row = UiKit.HBox(UiTheme.S4);
        row.Alignment = BoxContainer.AlignmentMode.Center;
        var end = new ChoiceCard("story", Loc.T("shell.death.end"), Loc.T("shell.death.end_text"), UiTheme.Steel);
        end.Chosen += () => Chosen?.Invoke("end", null);

        var eligible = vm.Companions.Where(c => c.Eligible).ToList();
        bool any = eligible.Count > 0;
        var take = new ChoiceCard("people", Loc.T("shell.death.companion"), Loc.T("shell.death.companion_text"), UiTheme.BrassBright, !any, any ? "" : Loc.T(vm.Companions.Count == 0 ? "shell.death.no_companions" : "shell.death.none_eligible"), 400);
        take.FocusMode = FocusModeEnum.None; take.MouseDefaultCursorShape = CursorShape.Arrow;
        Button? firstCompanion = null;
        if (vm.Companions.Count > 0) take.Body.AddChild(UiKit.Spacer(4, false));
        foreach (var c in vm.Companions)
        {
            var b = new Button { CustomMinimumSize = new Vector2(0, 62), Disabled = !c.Eligible, FocusMode = c.Eligible ? FocusModeEnum.All : FocusModeEnum.None, MouseDefaultCursorShape = CursorShape.PointingHand };
            var pf = new PortraitFrame(48, UiServices.Portrait(c.PortraitKey), c.Name) { Dimmed = !c.Eligible, RingWidth = 1.5f, MouseFilter = MouseFilterEnum.Ignore };
            var nm = UiKit.Label(c.Name, TextStyle.Body, c.Eligible ? UiTheme.Text : UiTheme.TextFaint); nm.AddThemeFontOverride("font", UiTheme.Body(700));
            var sub = UiKit.Label(c.Eligible ? c.Role : c.Reason, TextStyle.Small, c.Eligible ? UiTheme.TextDim : UiTheme.Failure.Lerp(UiTheme.TextFaint, 0.4f));
            var inner = UiKit.HBox(UiTheme.S3, pf, UiKit.VBox(-2, nm, sub).Expand(), UiKit.Icon("chevron_right", 16, c.Eligible ? UiTheme.Brass : UiTheme.TextFaint.A(0.3f)));
            inner.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
            inner.OffsetLeft = 8; inner.OffsetRight = -10;
            b.AddChild(inner);
            if (c.Eligible) { b.Pressed += () => { UiServices.PlaySound("ui.confirm"); Chosen?.Invoke("companion", c.Id); }; firstCompanion ??= b; }
            else UiKit.Tip(b, new Tip(c.Name, "", "", c.Reason, "", true));
            take.Body.AddChild(b);
        }
        var fresh = new ChoiceCard("sheet", Loc.T("shell.death.new"), Loc.T("shell.death.new_text"), UiTheme.Verdigris);
        fresh.Chosen += () => Chosen?.Invoke("new", null);
        foreach (var c in new[] { end, take, fresh }) c.SizeFlagsVertical = SizeFlags.Fill;
        row.AddChild(end); row.AddChild(take); row.AddChild(fresh);
        _col.AddChild(row);
        var note = UiKit.Label(Loc.T("shell.death.note"), TextStyle.Small, UiTheme.TextFaint); note.HorizontalAlignment = HorizontalAlignment.Center;
        _col.AddChild(UiKit.Spacer(4, false));
        _col.AddChild(note);
        Motion.FadeIn(_col, 0.9f);
        Shell.FocusSoon(firstCompanion ?? (Control)fresh);
    }
}

/// <summary>
/// Adventure ending: the outcome, the DM's epilogue (typewriter), what became of people, where the clocks
/// stopped, loose threads that carry into the next adventure, and a few honest numbers.
/// </summary>
public partial class EndingScreen : Control
{
    public event Action? ContinueWorldRequested, TitleRequested;
    EndingVm? _vm;
    Control? _root;

    public EndingScreen()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public void SetModel(EndingVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Vignette, 1.28f));
        AddChild(new EmberField(22) { Tint = new Color(1f, 0.85f, 0.55f) });
        if (_vm != null) Fill();
    }

    static Color ToneColor(string tone) => tone switch
    {
        "triumph" => UiTheme.BrassBright, "tragic" => UiTheme.Blood.Lerp(UiTheme.Text, 0.3f), "bittersweet" => UiTheme.Azure.Lerp(UiTheme.Text, 0.3f), _ => UiTheme.Text,
    };

    void Fill()
    {
        var vm = _vm!;
        _root?.QueueFree();
        var h = UiKit.HBox(56);
        h.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        h.OffsetLeft = 96; h.OffsetRight = -64; h.OffsetTop = 52; h.OffsetBottom = -44;
        AddChild(h);
        _root = h;

        // left: outcome and epilogue
        var left = UiKit.VBox(UiTheme.S3);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        left.AddChild(UiKit.HBox(8, UiKit.Icon("crown", 18, UiTheme.Brass), UiKit.Caps($"{vm.AdventureTitle}  ·  {Loc.T("shell.ending.caption")}"), UiKit.Chip(Loc.T("shell.ending.tone." + vm.Tone), "", ToneColor(vm.Tone))));
        var title = UiKit.Label(vm.OutcomeTitle, TextStyle.H1, UiTheme.BrassBright, true);
        title.AddThemeFontSizeOverride("font_size", 36);
        title.AddThemeConstantOverride("line_spacing", 4);
        left.AddChild(title);
        left.AddChild(new Divider(UiTheme.Brass) { CustomMinimumSize = new Vector2(420, 11), SizeFlagsHorizontal = SizeFlags.ShrinkBegin });
        var epi = UiKit.Rich(string.Join("\n\n", vm.Epilogue.Select(UiKit.Esc)), 22, UiTheme.Text, true);
        epi.AddThemeConstantOverride("line_separation", 5);
        var scroll = UiKit.Scroll(epi);
        left.AddChild(scroll);
        var cont = UiKit.Button(Loc.T("shell.ending.continue"), ButtonStyle.Primary, "chevron_right", () => ContinueWorldRequested?.Invoke());
        cont.IconAlignment = HorizontalAlignment.Right; cont.Disabled = !vm.CanContinueWorld;
        UiKit.Tip(cont, new Tip(Loc.T("shell.ending.continue"), UiKit.Esc(Loc.T("shell.ending.continue_tip"))));
        var back = UiKit.Button(Loc.T("shell.ending.title_button"), ButtonStyle.Normal, "", () => TitleRequested?.Invoke());
        left.AddChild(UiKit.Spacer(4, false));
        left.AddChild(UiKit.HBox(UiTheme.S3, cont, back));
        h.AddChild(left);

        // right: the ledger
        var frame = new Frame(FrameStyle.Glass, 26, 20) { CustomMinimumSize = new Vector2(560, 0), SizeFlagsHorizontal = SizeFlags.ShrinkEnd };
        left.CustomMinimumSize = new Vector2(520, 0);
        left.ClipContents = true;
        var rv = UiKit.VBox(UiTheme.S2);
        frame.AddChild(UiKit.Scroll(rv));
        h.AddChild(frame);

        rv.AddChild(Shell.Section(Loc.T("shell.ending.fates")));
        foreach (var f in vm.Fates)
        {
            bool gone = f.Status is "dead" or "gone";
            var pf = new PortraitFrame(44, UiServices.Portrait(f.PortraitKey), f.Name) { Dimmed = gone, RingWidth = 1.5f, Ring = f.Status == "dead" ? UiTheme.Blood : UiTheme.Brass };
            pf.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            var nm = UiKit.Label(f.Name, TextStyle.Body, UiTheme.Text); nm.AddThemeFontOverride("font", UiTheme.Body(700));
            var head = UiKit.HBox(8, nm);
            if (f.Status != "alive") head.AddChild(UiKit.Chip(Loc.T("shell.ending.status." + f.Status), "", f.Status == "dead" ? UiTheme.Blood : UiTheme.Steel));
            var line = UiKit.Label(f.Line, TextStyle.Body, UiTheme.TextDim, true);
            line.AddThemeConstantOverride("line_spacing", 0);
            rv.AddChild(UiKit.Margin(UiKit.HBox(UiTheme.S3, pf, UiKit.VBox(-2, head, line).Expand()), 0, 1, 0, 1));
        }
        rv.AddChild(UiKit.Spacer(2, false));
        rv.AddChild(Shell.Section(Loc.T("shell.ending.clocks")));
        var clocks = new GridContainer { Columns = 2 };
        clocks.AddThemeConstantOverride("h_separation", UiTheme.S4); clocks.AddThemeConstantOverride("v_separation", UiTheme.S2);
        foreach (var c in vm.Clocks)
        {
            bool full = c.Filled >= c.Segments;
            var dial = new ClockDial(c.Segments, c.Filled, 50, full ? UiTheme.Blood : UiTheme.Ember) { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            var lab = UiKit.Label(c.Label, TextStyle.Small, UiTheme.Text, true); lab.AddThemeFontOverride("font", UiTheme.Body(700));
            var o = UiKit.Label(c.Outcome, TextStyle.Small, UiTheme.TextDim, true);
            lab.AddThemeConstantOverride("line_spacing", -1); o.AddThemeConstantOverride("line_spacing", -1);
            var cell = UiKit.HBox(UiTheme.S2, dial, UiKit.VBox(0, lab, o).Expand());
            cell.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            clocks.AddChild(cell);
        }
        rv.AddChild(UiKit.Margin(clocks, 0, 4, 0, 4));
        rv.AddChild(UiKit.Spacer(2, false));
        rv.AddChild(Shell.Section(Loc.T("shell.ending.threads")));
        foreach (var t in vm.LooseThreads)
        {
            var ic = UiKit.Icon("thread", 16, UiTheme.Brass); ic.SizeFlagsVertical = SizeFlags.ShrinkBegin;
            var tl = UiKit.Label(t, TextStyle.Body, UiTheme.Text, true); tl.AddThemeConstantOverride("line_spacing", 0);
            rv.AddChild(UiKit.HBox(UiTheme.S2, UiKit.Margin(ic, 0, 4, 0, 0), tl));
        }
        rv.AddChild(UiKit.Label(Loc.T("shell.ending.threads_note"), TextStyle.Small, UiTheme.TextFaint, true));
        rv.AddChild(UiKit.Spacer(2, false));
        rv.AddChild(Shell.Section(Loc.T("shell.ending.stats")));
        var stats = new HFlowContainer();
        stats.AddThemeConstantOverride("h_separation", UiTheme.S2); stats.AddThemeConstantOverride("v_separation", UiTheme.S2);
        foreach (var s in vm.Stats)
        {
            var num = UiKit.Label(s.Value, TextStyle.Number, UiTheme.BrassBright); num.HorizontalAlignment = HorizontalAlignment.Center;
            var cap = UiKit.Caps(s.Label, null, true); cap.HorizontalAlignment = HorizontalAlignment.Center; cap.AddThemeFontSizeOverride("font_size", 10);
            cap.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            var box = new PanelContainer { CustomMinimumSize = new Vector2(104, 0) };
            box.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night0.A(0.6f), UiTheme.BrassDeep, 1, 3, 6, 8));
            box.AddChild(UiKit.VBox(0, num, cap));
            stats.AddChild(box);
        }
        rv.AddChild(stats);

        Motion.FadeIn(h, 0.8f);
        Motion.Typewriter(epi, 70f);
        UiServices.PlaySound("ending." + vm.Tone);
        Shell.FocusSoon(vm.CanContinueWorld ? cont : back);
    }

    /// <summary>Skip the typewriter (any key during the reveal).</summary>
    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Space } && _root != null)
            foreach (var n in _root.FindChildren("*", "RichTextLabel", true, false)) ((RichTextLabel)n).VisibleCharacters = -1;
    }
}
