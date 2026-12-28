using System;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// A line of speech over a speaker: name in the speaker's voice colour, wrapped text (about 38 characters a line),
/// a tail pointing at the anchor, typewriter reveal, then a hold computed from the length and a fade.
/// Interjections (companions' asides) are smaller and italic; Thinking shows three breathing dots until replaced.
/// </summary>
public partial class SpeechBubble : Control, IWorldAnchored
{
    public event Action? Finished;
    public SpeechBubbleVm Model { get; }

    readonly Label? _name;
    readonly Label? _text;
    readonly Color _voice;
    readonly bool _small, _thinking;
    float _tailX, _time;
    int _tailSide; // 0 below, 1 on the left edge, 2 on the right edge (no room above the speaker)
    bool _done, _hurry;
    Tween? _tween;
    const float Tail = 11, PadH = 14, PadV = 9;

    public SpeechBubble(SpeechBubbleVm vm)
    {
        Model = vm;
        MouseFilter = MouseFilterEnum.Ignore;
        _voice = UiTheme.VoiceColor(vm.SpeakerId);
        _small = vm.Kind == BubbleKind.Interjection;
        _thinking = vm.Kind == BubbleKind.Thinking;
        if (vm.SpeakerName != "" )
        {
            _name = UiKit.Label(vm.SpeakerName.ToUpperInvariant(), TextStyle.Caps, _voice);
            _name.AddThemeFontSizeOverride("font_size", _small ? 10 : 11);
            AddChild(_name);
        }
        if (!_thinking)
        {
            int fs = _small ? 15 : 18;
            var font = _small ? UiTheme.NarrationItalic() : UiTheme.Narration();
            float maxW = _small ? 230 : 310;
            float w = Mathf.Min(maxW, font.GetStringSize(vm.Text, HorizontalAlignment.Left, -1, fs).X + 2);
            _text = new Label
            {
                Text = vm.Text, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = MouseFilterEnum.Ignore,
                VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping,
            };
            _text.AddThemeFontOverride("font", font);
            _text.AddThemeFontSizeOverride("font_size", fs);
            _text.AddThemeColorOverride("font_color", _small ? UiTheme.Text.A(0.88f) : UiTheme.Text);
            _text.AddThemeConstantOverride("line_spacing", 1);
            _text.Size = new Vector2(w, 0);
            _text.CustomMinimumSize = new Vector2(w, 0);
            AddChild(_text);
        }
        Theme = UiTheme.Theme;
    }

    public override void _Ready()
    {
        Layout();
        CallDeferred(MethodName.Layout);
        Play();
    }

    void Layout()
    {
        float y = PadV, w = _thinking ? 46 : 0;
        if (_name != null)
        {
            var ns = _name.GetMinimumSize();
            _name.Position = new Vector2(PadH, y - 1); _name.Size = ns;
            w = Mathf.Max(w, ns.X); y += ns.Y + 1;
        }
        if (_text != null)
        {
            float tw = _text.CustomMinimumSize.X;
            _text.Size = new Vector2(tw, 0);
            var ts = _text.GetMinimumSize();
            _text.Position = new Vector2(PadH, y); _text.Size = new Vector2(tw, ts.Y);
            w = Mathf.Max(w, tw); y += ts.Y;
        }
        else y += 16;
        Size = new Vector2(w + PadH * 2, y + PadV + Tail);
        _tailX = Size.X / 2f;
        QueueRedraw();
    }

    void Play()
    {
        UiServices.PlaySound(_thinking ? "bubble.think" : _small ? "bubble.aside" : "bubble.speech");
        PivotOffset = new Vector2(Size.X / 2f, Size.Y);
        if (_thinking) { Motion.FadeIn(this, Motion.Fast); return; }
        int chars = Model.Text.Length;
        float hold = Model.Seconds > 0 ? Model.Seconds : Mathf.Clamp(1.4f + chars * 0.055f, 2.4f, 9f);
        if (Motion.Reduced || !IsInsideTree())
        {
            _tween = CreateTween();
            _tween.TweenInterval(hold + chars / 45f);
        }
        else
        {
            Modulate = Modulate with { A = 0 };
            Scale = new Vector2(0.92f, 0.92f);
            _text!.VisibleCharacters = 0;
            _tween = CreateTween();
            _tween.TweenProperty(this, "modulate:a", 1f, 0.16f);
            _tween.Parallel().TweenProperty(this, "scale", Vector2.One, 0.22f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Back);
            _tween.TweenProperty(_text, "visible_characters", chars, chars / 45f);
            _tween.TweenCallback(Callable.From(() => _text.VisibleCharacters = -1));
            _tween.TweenInterval(hold);
            _tween.TweenProperty(this, "modulate:a", 0f, 0.35f);
        }
        _tween.TweenCallback(Callable.From(End));
    }

    /// <summary>Another line is waiting behind this one: finish the reveal and leave sooner.</summary>
    public void Hurry()
    {
        if (_hurry || _done || _tween == null) return;
        _hurry = true;
        _tween.SetSpeedScale(2.2f);
    }

    /// <summary>Remove now (speaker interrupted, scene changed). Does not raise <see cref="Finished"/>.</summary>
    public void Dismiss()
    {
        _done = true;
        _tween?.Kill();
        Motion.FadeOut(this, Motion.Fast, thenFree: true);
    }

    void End()
    {
        if (_done) return;
        _done = true;
        Finished?.Invoke();
        QueueFree();
    }

    public void PlaceAt(Vector2 point, Vector2 screen)
    {
        float bodyH = Size.Y - Tail;
        int side = 0; float tail; Vector2 p;
        if (point.Y - Size.Y - 2 < 8)
        {
            // no room above: sit beside the speaker with the tail on that edge
            const float gap = 96;
            side = point.X + gap + Size.X <= screen.X - 8 ? 1 : 2;
            p = new Vector2(side == 1 ? point.X + gap : point.X - gap - Size.X, Mathf.Clamp(point.Y - bodyH / 2f + 12, 8, Mathf.Max(8, screen.Y - Size.Y - 8)));
            tail = Mathf.Clamp(point.Y + 12 - p.Y, 14, bodyH - 14);
        }
        else
        {
            p = new Vector2(point.X - Size.X / 2f, point.Y - Size.Y - 2);
            p.X = Mathf.Clamp(p.X, 8, Mathf.Max(8, screen.X - Size.X - 8));
            p.Y = Mathf.Min(p.Y, Mathf.Max(8, screen.Y - Size.Y - 8));
            tail = Mathf.Clamp(point.X - p.X, 18, Size.X - 18);
        }
        if (side != _tailSide || !Mathf.IsEqualApprox(tail, _tailX)) { _tailSide = side; _tailX = tail; QueueRedraw(); }
        Position = p.Round();
    }

    public override void _Process(double delta)
    {
        if (!_thinking) { SetProcess(false); return; }
        _time += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        var body = new Rect2(0, 0, Size.X, Size.Y - Tail);
        var bg = _small ? UiTheme.Night1.A(0.9f) : UiTheme.Night0.A(0.95f);
        var edge = _voice.Darkened(0.25f).A(_small ? 0.55f : 0.8f);
        var sb = new StyleBoxFlat { BgColor = bg, BorderColor = edge, AntiAliasing = true, ShadowColor = Colors.Black.A(0.45f), ShadowSize = 10, ShadowOffset = new Vector2(0, 3) };
        sb.SetBorderWidthAll(1);
        sb.SetCornerRadiusAll(_small ? 9 : 5);
        DrawStyleBox(sb, body);
        float by = body.End.Y, tx = _tailX;
        Vector2 a, b, c;
        if (_tailSide == 0) { a = new Vector2(tx - 8, by - 1.5f); b = new Vector2(tx + 8, by - 1.5f); c = new Vector2(tx, by + Tail - 1); }
        else if (_tailSide == 1) { a = new Vector2(1.5f, tx - 8); b = new Vector2(1.5f, tx + 8); c = new Vector2(-Tail + 1, tx); }
        else { a = new Vector2(Size.X - 1.5f, tx - 8); b = new Vector2(Size.X - 1.5f, tx + 8); c = new Vector2(Size.X + Tail - 1, tx); }
        DrawColoredPolygon(new[] { a, b, c }, bg with { A = 1 });
        DrawLine(a, c, edge, 1f, true);
        DrawLine(b, c, edge, 1f, true);
        if (!_small && !_thinking) DrawLine(new Vector2(3, 1.5f), new Vector2(Size.X - 3, 1.5f), _voice.A(0.35f), 1f);
        if (_thinking)
        {
            float y = body.End.Y - PadV - 8;
            for (int i = 0; i < 3; i++)
            {
                float ph = Motion.Reduced ? 0.7f : 0.35f + 0.65f * Mathf.Max(0, Mathf.Sin(_time * 3.2f - i * 0.9f));
                DrawCircle(new Vector2(PadH + 6 + i * 13, y), 3.2f, _voice.A(ph), true, -1, true);
            }
        }
    }
}
