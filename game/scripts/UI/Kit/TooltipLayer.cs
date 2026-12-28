using Godot;

namespace DmGame.UI;

/// <summary>
/// Shows the rich <see cref="Tip"/> of whatever control is hovered (or keyboard-focused), after a short delay, on
/// its own top canvas layer. Add one instance to the scene; attach tips with <c>UiKit.Tip(control, new Tip(…))</c>.
/// <see cref="ShowFor"/> pins a tooltip open (used by the lab for screenshots and by gamepad "inspect").
/// </summary>
public partial class TooltipLayer : CanvasLayer
{
    public static TooltipLayer? Instance { get; private set; }
    public float Delay { get; set; } = 0.35f;
    public float MaxWidth { get; set; } = 340;

    Frame _frame = null!;
    VBoxContainer _box = null!;
    Control? _current, _pinned;
    float _hoverTime;

    public override void _EnterTree() { Instance = this; }
    public override void _ExitTree() { if (Instance == this) Instance = null; }

    public override void _Ready()
    {
        Layer = 100;
        _frame = new Frame(FrameStyle.GlassPlain, 14, 10) { Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = UiTheme.Theme };
        var sb = UiTheme.Box(UiTheme.Night0.A(0.97f), UiTheme.Brass.A(0.8f), 1, UiTheme.Radius, 14, 10).WithShadow(16, 0.6f, 5);
        _frame.AddThemeStyleboxOverride("panel", sb);
        _box = UiKit.VBox(5);
        _frame.AddChild(_box);
        AddChild(_frame);
    }

    public override void _Process(double delta)
    {
        if (_pinned != null)
        {
            if (!IsInstanceValid(_pinned) || !_pinned.IsVisibleInTree()) { _pinned = null; _frame.Visible = false; }
            return;
        }
        var vp = GetViewport();
        Control? hovered = vp.GuiGetHoveredControl();
        Control? target = hovered != null && UiKit.TipOf(hovered) != null ? hovered : null;
        if (target == null)
        {
            var focus = vp.GuiGetFocusOwner();
            if (focus != null && focus is not LineEdit && focus is not TextEdit && UiKit.TipOf(focus) != null && Input.IsKeyPressed(Key.Alt)) target = focus;
        }
        if (target != _current)
        {
            _current = target; _hoverTime = 0;
            _frame.Visible = false;
        }
        if (_current == null) return;
        _hoverTime += (float)delta;
        if (!_frame.Visible && _hoverTime >= Delay)
        {
            Fill(UiKit.TipOf(_current)!);
            _frame.Visible = true;
            Motion.FadeIn(_frame, Motion.Fast);
        }
        if (_frame.Visible) Place(vp.GetMousePosition() + new Vector2(18, 20), vp.GetVisibleRect().Size);
    }

    /// <summary>Pin the tooltip of <paramref name="control"/> next to it (null unpins).</summary>
    public void ShowFor(Control? control, Vector2? at = null)
    {
        _pinned = control;
        if (control == null) { _frame.Visible = false; return; }
        var tip = UiKit.TipOf(control);
        if (tip == null) { _pinned = null; return; }
        Fill(tip);
        _frame.Visible = true;
        _frame.Modulate = Colors.White;
        var r = control.GetGlobalRect();
        Place(at ?? new Vector2(r.Position.X, r.Position.Y - 8 - _frame.GetCombinedMinimumSize().Y), GetViewport().GetVisibleRect().Size);
    }

    void Fill(Tip tip)
    {
        foreach (var c in _box.GetChildren()) { _box.RemoveChild(c); c.QueueFree(); }
        var head = UiKit.HBox(8);
        if (tip.Icon != "") head.AddChild(UiKit.Icon(tip.Icon, 20, UiTheme.BrassBright));
        var title = UiKit.Label(tip.Title, TextStyle.H3, UiTheme.BrassBright);
        title.AddThemeFontSizeOverride("font_size", 15);
        head.AddChild(title);
        _box.AddChild(head);
        if (tip.Subtitle != "") _box.AddChild(UiKit.Caps(tip.Subtitle, null, true));
        if (tip.Body != "")
        {
            var body = UiKit.Rich(tip.Body, 15);
            body.CustomMinimumSize = new Vector2(MaxWidth - 28, 0);
            _box.AddChild(body);
        }
        if (tip.Footer != "")
        {
            _box.AddChild(new Divider(UiTheme.BrassDeep, false));
            var foot = UiKit.Label(tip.Footer, TextStyle.Small, tip.Warn ? UiTheme.Failure : UiTheme.TextFaint, true);
            foot.CustomMinimumSize = new Vector2(tip.Body != "" ? MaxWidth - 28 : Mathf.Min(MaxWidth - 28, 220), 0);
            _box.AddChild(foot);
        }
        _frame.ResetSize();
    }

    void Place(Vector2 pos, Vector2 screen)
    {
        var size = _frame.GetCombinedMinimumSize();
        _frame.Size = size;
        pos.X = Mathf.Clamp(pos.X, 8, Mathf.Max(8, screen.X - size.X - 8));
        pos.Y = Mathf.Clamp(pos.Y, 8, Mathf.Max(8, screen.Y - size.Y - 8));
        _frame.Position = pos;
    }
}
