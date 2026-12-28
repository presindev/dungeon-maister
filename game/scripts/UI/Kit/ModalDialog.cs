using System;
using Godot;

namespace DmGame.UI;

/// <summary>
/// A centred modal on a scrim: icon, title, body text, optional custom content, and a row of buttons. Esc presses
/// the button marked as cancel; the first primary button takes keyboard focus. Emits <see cref="Closed"/> with the
/// id of the chosen button and frees itself. Use for confirmations and neutral acknowledgements, never for
/// dialogue choices.
/// </summary>
public partial class ModalDialog : Control
{
    public event Action<string>? Closed;
    readonly Frame _frame;
    readonly VBoxContainer _box;
    readonly HBoxContainer _buttons;
    string _cancelId = "";
    Button? _focus;

    public VBoxContainer Content => _box;

    public ModalDialog(string title, string body = "", string icon = "", FrameStyle style = FrameStyle.Glass, float width = 460, float scrim = 0.72f)
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        AddChild(UiKit.Scrim(scrim));
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(center);
        _frame = new Frame(style, 28, 22) { CustomMinimumSize = new Vector2(width, 0) };
        if (style != FrameStyle.Parchment) _frame.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night1.A(0.99f), UiTheme.BrassDim.A(0.8f), 1, UiTheme.Radius, 28, 22).WithShadow(26, 0.6f, 8));
        center.AddChild(_frame);
        bool ink = style == FrameStyle.Parchment;
        var outer = UiKit.VBox(UiTheme.S3);
        _frame.AddChild(outer);
        var head = UiKit.HBox(UiTheme.S3);
        if (icon != "") head.AddChild(UiKit.Icon(icon, 26, ink ? UiTheme.Ink : UiTheme.BrassBright));
        head.AddChild(UiKit.Label(title, ink ? TextStyle.InkH2 : TextStyle.H2, ink ? null : UiTheme.BrassBright, true));
        outer.AddChild(head);
        outer.AddChild(new Divider(ink ? UiTheme.InkFaint : UiTheme.BrassDim));
        _box = UiKit.VBox(UiTheme.S3);
        outer.AddChild(_box);
        if (body != "") _box.AddChild(UiKit.Label(body, ink ? TextStyle.Ink : TextStyle.Body, null, true));
        _buttons = UiKit.HBox(UiTheme.S3);
        _buttons.Alignment = BoxContainer.AlignmentMode.End;
        outer.AddChild(UiKit.Spacer(4, false));
        outer.AddChild(_buttons);
    }

    /// <summary>Add a button; returns this for chaining. <paramref name="cancel"/> marks the Esc target.</summary>
    public ModalDialog AddButton(string id, string label, ButtonStyle style = ButtonStyle.Normal, bool cancel = false, string icon = "", bool disabled = false, Tip? tip = null)
    {
        var b = UiKit.Button(label, style, icon, () => Close(id));
        b.Disabled = disabled;
        if (tip != null) UiKit.Tip(b, tip);
        _buttons.AddChild(b);
        if (cancel) _cancelId = id;
        if (_focus == null && !disabled && (style is ButtonStyle.Primary or ButtonStyle.InkPrimary)) _focus = b;
        return this;
    }

    public override void _Ready()
    {
        Motion.FadeIn(this, Motion.Fast);
        (_focus ?? (_buttons.GetChildCount() > 0 ? _buttons.GetChild<Button>(0) : null))?.CallDeferred(Control.MethodName.GrabFocus);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Keycode: Key.Escape } && _cancelId != "")
        {
            GetViewport().SetInputAsHandled();
            Close(_cancelId);
        }
    }

    public void Close(string id)
    {
        Closed?.Invoke(id);
        Motion.FadeOut(this, Motion.Fast, thenFree: true);
    }
}
