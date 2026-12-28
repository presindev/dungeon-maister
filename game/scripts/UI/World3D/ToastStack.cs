using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Notifications that the world changed: thread updated, clock advanced (with a small dial that ticks forward),
/// item received, Heroic Inspiration, promise or ruling recorded. At most <see cref="MaxVisible"/> show at once;
/// the rest queue. Each slides in from the right, stays <c>vm.Seconds</c>, and fades. Clicking one raises
/// <see cref="ToastActivated"/> so the host can open the journal at the right entry. Width 310; grows downward.
/// </summary>
public partial class ToastStack : Control
{
    /// <summary>(kind, refId)</summary>
    public event Action<ToastKind, string>? ToastActivated;
    public int MaxVisible { get; set; } = 3;
    public const float ToastWidth = 310;

    readonly Queue<ToastVm> _queue = new();
    readonly VBoxContainer _box;
    int _visible;

    public ToastStack()
    {
        CustomMinimumSize = new Vector2(ToastWidth, 0);
        Size = new Vector2(ToastWidth, 0);
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Theme;
        _box = UiKit.VBox(8);
        _box.Size = new Vector2(ToastWidth, 0);
        AddChild(_box);
    }

    public void Push(ToastVm vm)
    {
        _queue.Enqueue(vm);
        Pump();
    }

    public void Clear()
    {
        _queue.Clear();
        foreach (var c in _box.GetChildren()) c.QueueFree();
        _visible = 0;
    }

    void Pump()
    {
        while (_visible < MaxVisible && _queue.Count > 0)
        {
            var vm = _queue.Dequeue();
            var t = new Toast(vm);
            t.Activated += () => { ToastActivated?.Invoke(vm.Kind, vm.RefId); t.Leave(); };
            t.Gone += () => { _visible--; Pump(); };
            _visible++;
            _box.AddChild(t);
        }
    }

    public static (string icon, Color color, string label) Style(ToastKind kind) => kind switch
    {
        ToastKind.Thread => ("thread", UiTheme.Brass, "world.toast.thread"),
        ToastKind.Clock => ("clock", UiTheme.Ember, "world.toast.clock"),
        ToastKind.Item => ("bag", UiTheme.Text, "world.toast.item"),
        ToastKind.Inspiration => ("inspiration", UiTheme.Crit, "world.toast.inspiration"),
        ToastKind.Promise => ("promise", UiTheme.Azure, "world.toast.promise"),
        ToastKind.Ruling => ("ruling", UiTheme.Violet, "world.toast.ruling"),
        _ => ("info", UiTheme.Steel, "world.toast.info"),
    };
}

/// <summary>One toast card. Created by <see cref="ToastStack"/>.</summary>
public partial class Toast : Control
{
    public event Action? Activated;
    public event Action? Gone;
    readonly ToastVm _vm;
    readonly PanelContainer _card;
    ClockDial? _dial;
    bool _leaving, _hover;

    public Toast(ToastVm vm)
    {
        _vm = vm;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        var (icon, color, labelKey) = ToastStack.Style(vm.Kind);
        _card = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        var sb = UiTheme.Box(UiTheme.Night1.A(0.94f), UiTheme.BrassDim.A(0.7f), 1, UiTheme.Radius, 12, 9).WithShadow(12, 0.45f, 4);
        sb.BorderWidthLeft = 3; sb.BorderColor = color.A(0.9f);
        _card.AddThemeStyleboxOverride("panel", sb);
        var row = UiKit.HBox(12);
        if (vm.Kind == ToastKind.Clock && vm.ClockSegments > 0)
        {
            _dial = new ClockDial(vm.ClockSegments, vm.ClockFrom, 40, color) { SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
            row.AddChild(_dial);
        }
        else
        {
            var badge = new PanelContainer { CustomMinimumSize = new Vector2(38, 38), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            badge.AddThemeStyleboxOverride("panel", UiTheme.Box(color.A(0.12f), color.A(0.6f), 1, 19, 0, 0));
            badge.AddChild(UiKit.Icon(icon, 20, color));
            row.AddChild(badge);
        }
        var v = UiKit.VBox(1).Expand();
        v.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var kind = UiKit.Label(Loc.T(labelKey).ToUpperInvariant(), TextStyle.Caps, color.Lerp(UiTheme.Text, 0.2f));
        kind.AddThemeFontSizeOverride("font_size", 10);
        v.AddChild(kind);
        string titleText = vm.Kind == ToastKind.Clock && vm.ClockSegments > 0 ? $"{vm.Title}: {vm.ClockTo}/{vm.ClockSegments}" : vm.Title;
        var title = UiKit.Label(titleText, TextStyle.Body, null, true);
        title.AddThemeFontOverride("font", UiTheme.Body(600));
        title.AddThemeFontSizeOverride("font_size", 16);
        v.AddChild(title);
        if (vm.Text != "")
        {
            var text = UiKit.Label(vm.Text, TextStyle.Small, null, true);
            text.AddThemeFontOverride("font", UiTheme.BodyItalic());
            v.AddChild(text);
        }
        row.AddChild(v);
        _card.AddChild(row);
        _card.CustomMinimumSize = new Vector2(ToastStack.ToastWidth, 0);
        AddChild(_card);
        MouseEntered += () => _hover = true;
        MouseExited += () => _hover = false;
    }

    public override void _Ready()
    {
        Fit();
        CallDeferred(MethodName.Fit);
        var (_, _, _) = ToastStack.Style(_vm.Kind);
        UiServices.PlaySound("toast." + _vm.Kind.ToString().ToLowerInvariant());
        if (!Motion.Reduced)
        {
            _card.Position = new Vector2(48, 0);
            _card.Modulate = _card.Modulate with { A = 0 };
            var tw = _card.CreateTween().SetParallel();
            tw.TweenProperty(_card, "position:x", 0f, 0.38f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
            tw.TweenProperty(_card, "modulate:a", 1f, 0.25f);
        }
        if (_dial != null)
        {
            var t = GetTree().CreateTimer(Motion.Reduced ? 0.01f : 0.55f);
            t.Timeout += () => { if (IsInstanceValid(_dial)) { _dial.Advance(_vm.ClockTo); UiServices.PlaySound("clock.tick"); } };
        }
        Life();
    }

    void Fit()
    {
        var ms = _card.GetCombinedMinimumSize();
        _card.Size = ms;
        CustomMinimumSize = new Vector2(ToastStack.ToastWidth, ms.Y);
    }

    async void Life()
    {
        float left = Mathf.Max(1.5f, _vm.Seconds);
        while (left > 0 && IsInsideTree() && !_leaving)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!IsInstanceValid(this) || !IsInsideTree()) return;
            if (!_hover) left -= (float)GetProcessDeltaTime();
        }
        Leave();
    }

    public void Leave()
    {
        if (_leaving || !IsInstanceValid(this)) return;
        _leaving = true;
        void End() { Gone?.Invoke(); QueueFree(); }
        if (Motion.Reduced || !IsInsideTree()) { End(); return; }
        var tw = CreateTween();
        tw.TweenProperty(_card, "modulate:a", 0f, 0.3f);
        tw.Parallel().TweenProperty(_card, "position:x", 30f, 0.3f).SetEase(Tween.EaseType.In);
        tw.TweenProperty(this, "custom_minimum_size:y", 0f, 0.16f);
        tw.TweenCallback(Callable.From(End));
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { AcceptEvent(); UiServices.PlaySound("ui.click"); Activated?.Invoke(); }
    }
}
