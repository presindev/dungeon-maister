using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The Dungeon Master's voice: an elegant column at the bottom-left of the screen. The newest line is at the bottom
/// at full strength; older lines recede. Narration streams in with a typewriter reveal
/// (<see cref="BeginLine"/> → <see cref="AppendDelta"/> → <see cref="EndLine"/>), NPC speech carries a small
/// portrait and a voice colour, the player's own lines are set apart, rolls and system notes are one compact line.
/// <see cref="Expanded"/> turns the column into a scrollable transcript. A quill writes while the DM thinks.
/// The panel anchors itself to the bottom-left; call <see cref="Place"/> to set the margins.
/// </summary>
public partial class NarrationPanel : Control
{
    /// <summary>The player asked to open or close the transcript (button or PageUp).</summary>
    public event Action<bool>? ExpandedChanged;
    /// <summary>A speaker's name or portrait was clicked (host may select that NPC as addressee).</summary>
    public event Action<string>? SpeakerClicked;

    public const float CollapsedWidth = 432, CollapsedHeight = 310, ExpandedWidth = 444, ExpandedHeight = 660, CompactHeight = 112;
    /// <summary>Typewriter speed in characters per second; the reveal speeds up when the stream runs ahead.</summary>
    public float CharsPerSecond { get; set; } = 55f;
    /// <summary>Lines kept in the transcript.</summary>
    public int MaxLines { get; set; } = 200;
    /// <summary>Seconds of quiet after which the collapsed column dims.</summary>
    public float IdleDimAfter { get; set; } = 14f;

    readonly List<Entry> _entries = new();
    VBoxContainer _lines = null!;
    ScrollContainer _scroll = null!;
    FadeMask _mask = null!;
    HBoxContainer _header = null!;
    Divider _headerRule = null!;
    HBoxContainer _badgeRow = null!;
    QuillIndicator _quill = null!;
    Label _status = null!;
    PanelContainer _badge = null!;
    Button _expand = null!;
    Entry? _streaming;
    bool _expanded;
    int _marginLeft = 24, _marginBottom = 24;
    float _idle;
    DmActivity _activity = DmActivity.Idle;
    DmBackend _backend = DmBackend.Available;
    bool _hover;

    sealed class Entry
    {
        public NarrationLineVm Vm = null!;
        public Control Root = null!;
        public RichTextLabel Body = null!;
        public string Full = "";
        public float Shown;
        public bool Revealing;
        public Tween? Fade;
    }

    bool _compact;
    /// <summary>Shrink the collapsed column to its last lines (the HUD sets this while a large panel is open).</summary>
    public bool Compact
    {
        get => _compact;
        set { if (_compact == value) return; _compact = value; if (IsInsideTree()) ApplyLayout(); }
    }

    public bool Expanded
    {
        get => _expanded;
        set
        {
            if (_expanded == value) return;
            _expanded = value;
            ApplyLayout();
            Restack(true);
            ExpandedChanged?.Invoke(value);
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Pass;
        var col = UiKit.VBox(6);
        col.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        col.OffsetLeft = 18; col.OffsetRight = -14; col.OffsetTop = 10; col.OffsetBottom = -10;
        AddChild(col);

        _header = UiKit.HBox(8, UiKit.Icon("quill", 16, UiTheme.Brass), UiKit.Caps(Loc.T("narration.transcript"), UiTheme.BrassBright));
        _header.Visible = false;
        _headerRule = new Divider(UiTheme.BrassDim, false) { Visible = false };
        col.AddChild(_header);
        col.AddChild(_headerRule);
        _scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, VerticalScrollMode = ScrollContainer.ScrollMode.ShowNever,
            SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass,
        };
        _lines = UiKit.VBox(11);
        _lines.Alignment = BoxContainer.AlignmentMode.End;
        _lines.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _lines.SizeFlagsVertical = SizeFlags.ExpandFill;
        _scroll.AddChild(_lines);
        _scroll.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _mask = new FadeMask { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _mask.AddChild(_scroll);
        col.AddChild(_mask);

        // footer: the DM's presence
        var foot = UiKit.HBox(8);
        foot.CustomMinimumSize = new Vector2(0, 24);
        _quill = new QuillIndicator();
        foot.AddChild(_quill);
        _status = UiKit.Label("", TextStyle.Small, UiTheme.TextDim);
        _status.AddThemeFontOverride("font", UiTheme.NarrationItalic());
        _status.AddThemeFontSizeOverride("font_size", 16);
        foot.AddChild(_status);
        _status.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _status.ClipText = true;
        _badge = UiKit.Chip(Loc.T("dm.resting"), "rest", UiTheme.Steel);
        _badgeRow = UiKit.HBox(0, _badge);
        _badgeRow.Visible = false;
        col.AddChild(_badgeRow);
        _expand = UiKit.IconButton("chevron_up", 24, ButtonStyle.Ghost, () => Expanded = !Expanded, new Tip(Loc.T("narration.transcript"), "", "", Loc.T("narration.transcript.key")));
        _expand.FocusMode = FocusModeEnum.None;
        foot.AddChild(_expand);
        col.AddChild(foot);

        MouseEntered += () => { _hover = true; _idle = 0; };
        MouseExited += () => _hover = false;
        ApplyLayout();
        ApplyStatus();
    }

    /// <summary>Margins from the bottom-left corner of the parent.</summary>
    public void Place(int marginLeft, int marginBottom)
    {
        _marginLeft = marginLeft; _marginBottom = marginBottom;
        if (IsInsideTree()) ApplyLayout();
    }

    void ApplyLayout()
    {
        float w = _expanded ? ExpandedWidth : CollapsedWidth, h = _expanded ? ExpandedHeight : _compact ? CompactHeight : CollapsedHeight;
        AnchorLeft = 0; AnchorRight = 0; AnchorTop = 1; AnchorBottom = 1;
        OffsetLeft = _marginLeft; OffsetRight = _marginLeft + w;
        OffsetBottom = -_marginBottom; OffsetTop = -_marginBottom - h;
        _scroll.VerticalScrollMode = _expanded ? ScrollContainer.ScrollMode.Auto : ScrollContainer.ScrollMode.ShowNever;
        _expand.Icon = Icons.Get(_expanded ? "chevron_down" : "chevron_up");
        _mask.FadeTop = _expanded ? 0 : _compact ? 26 : 54;
        _header.Visible = _headerRule.Visible = _expanded;
        QueueRedraw();
        ScrollToEnd();
    }

    // ── Public API ─────────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Add a complete line. <paramref name="typewriter"/> reveals it gradually (narration and speech), otherwise it appears at once.</summary>
    public void AddLine(NarrationLineVm line, bool typewriter = true)
    {
        EndLine();
        var e = Build(line);
        e.Full = line.Text;
        SetBody(e);
        bool reveal = typewriter && !Motion.Reduced && line.Kind is NarrationKind.Narration or NarrationKind.NpcSpeech or NarrationKind.Companion;
        e.Revealing = reveal;
        e.Shown = reveal ? 0 : -1;
        e.Body.VisibleCharacters = reveal ? 0 : -1;
        Push(e);
    }

    /// <summary>Start a streamed line (text may be empty); feed it with <see cref="AppendDelta"/>.</summary>
    public void BeginLine(NarrationLineVm line)
    {
        EndLine();
        var e = Build(line);
        e.Full = line.Text;
        e.Revealing = !Motion.Reduced;
        e.Shown = 0;
        SetBody(e);
        e.Body.VisibleCharacters = Motion.Reduced ? -1 : 0;
        _streaming = e;
        Push(e);
        SetActivity(DmActivity.Speaking);
    }

    /// <summary>Append streamed text to the line begun with <see cref="BeginLine"/>. With no open line, a narration line is started.</summary>
    public void AppendDelta(string delta)
    {
        if (string.IsNullOrEmpty(delta)) return;
        if (_streaming == null) BeginLine(new NarrationLineVm("stream." + Time.GetTicksMsec(), NarrationKind.Narration, ""));
        var e = _streaming!;
        e.Full += delta;
        SetBody(e);
        if (Motion.Reduced) e.Body.VisibleCharacters = -1;
        _idle = 0;
        ScrollToEnd();
    }

    /// <summary>Close the streamed line; the reveal finishes at its own pace.</summary>
    public void EndLine()
    {
        if (_streaming == null) return;
        _streaming = null;
        if (_activity == DmActivity.Speaking) SetActivity(DmActivity.Idle);
    }

    /// <summary>Remove every line that matches (a failed turn withdraws all it had shown).</summary>
    public void RemoveLines(Func<NarrationLineVm, bool> match)
    {
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            if (!match(e.Vm)) continue;
            if (_streaming == e) _streaming = null;
            _entries.RemoveAt(i);
            e.Root.QueueFree();
        }
    }

    /// <summary>Remove the line being streamed (the DM's draft was withdrawn; the final text follows as a new line).</summary>
    public void DiscardStreaming()
    {
        if (_streaming == null) return;
        var e = _streaming;
        _streaming = null;
        _entries.Remove(e);
        e.Root.QueueFree();
    }

    /// <summary>Show everything at once (the player pressed a key to skip the reveal).</summary>
    public void SkipReveal()
    {
        foreach (var e in _entries) { e.Revealing = false; e.Shown = -1; e.Body.VisibleCharacters = -1; }
    }

    /// <summary>Lab only: freeze the newest line mid-reveal at <paramref name="chars"/> characters.</summary>
    public void VisibleCharsForLab(int chars)
    {
        if (_entries.Count == 0) return;
        _entries[^1].Body.VisibleCharacters = chars;
    }

    public bool IsRevealing => _entries.Exists(e => e.Revealing);

    public void SetActivity(DmActivity activity) { _activity = activity; _idle = 0; if (IsInsideTree()) ApplyStatus(); }
    public void SetBackend(DmBackend backend) { _backend = backend; if (IsInsideTree()) ApplyStatus(); }

    /// <summary>Replace the transcript (loading a save). No reveal animation.</summary>
    public void SetTranscript(IEnumerable<NarrationLineVm> lines)
    {
        Clear();
        foreach (var l in lines) AddLine(l, false);
    }

    public void Clear()
    {
        _streaming = null;
        foreach (var e in _entries) e.Root.QueueFree();
        _entries.Clear();
    }

    // ── Internals ──────────────────────────────────────────────────────────────────────────────────────────

    void ApplyStatus()
    {
        _quill.Active = _activity == DmActivity.Thinking;
        _quill.Visible = _activity != DmActivity.Idle;
        _status.Text = _activity == DmActivity.Thinking ? Loc.T("dm.thinking") : "";
        _badgeRow.Visible = _backend != DmBackend.Available;
        if (_backend != DmBackend.Available)
        {
            string key = _backend == DmBackend.Resting ? "dm.resting" : "dm.local";
            ((Label)_badge.GetChild(0).GetChild(1)).Text = Loc.T(key).ToUpperInvariant();
            UiKit.Tip(_badge, new Tip(Loc.T(key), Loc.T(key + ".tip"), "", "", "rest"));
        }
    }

    void Push(Entry e)
    {
        _entries.Add(e);
        _lines.AddChild(e.Root);
        while (_entries.Count > MaxLines)
        {
            _entries[0].Root.QueueFree();
            _entries.RemoveAt(0);
        }
        if (!Motion.Reduced) { e.Root.Modulate = e.Root.Modulate with { A = 0 }; }
        Restack(false);
        _idle = 0;
        ScrollToEnd();
    }

    /// <summary>Older lines recede in the collapsed column; everything is full strength in the transcript.</summary>
    void Restack(bool instant)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            int rank = _entries.Count - 1 - i;
            float a = _expanded ? 1f : rank switch { 0 => 1f, 1 => 0.9f, 2 => 0.72f, 3 => 0.52f, 4 => 0.36f, _ => 0.24f };
            var e = _entries[i];
            var root = e.Root;
            e.Fade?.Kill();
            e.Fade = null;
            if (instant || Motion.Reduced || !IsInsideTree()) root.Modulate = root.Modulate with { A = a };
            else { e.Fade = root.CreateTween(); e.Fade.TweenProperty(root, "modulate:a", a, 0.5f).SetEase(Tween.EaseType.Out); }
        }
    }

    async void ScrollToEnd()
    {
        if (!IsInsideTree()) return;
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        if (!IsInstanceValid(_scroll)) return;
        _scroll.ScrollVertical = (int)_scroll.GetVScrollBar().MaxValue;
    }

    static string Markup(string text)
    {
        // plain text from the game or a model: escape BBCode, then allow *emphasis*
        var s = UiKit.Esc(text);
        var sb = new System.Text.StringBuilder();
        bool open = false;
        foreach (char c in s)
        {
            if (c == '*') { sb.Append(open ? "[/i]" : "[i]"); open = !open; }
            else sb.Append(c);
        }
        if (open) sb.Append("[/i]");
        return sb.ToString();
    }

    void SetBody(Entry e)
    {
        var vm = e.Vm;
        e.Body.Text = vm.Kind switch
        {
            NarrationKind.NpcSpeech or NarrationKind.Companion => "“" + Markup(e.Full) + "”",
            NarrationKind.Player => "[i]" + UiKit.Esc(e.Full) + "[/i]",
            NarrationKind.Roll => RollMarkup(vm, e.Full),
            _ => Markup(e.Full),
        };
    }

    static string RollMarkup(NarrationLineVm vm, string text)
    {
        var (word, col) = vm.Outcome switch
        {
            "success" => (Loc.T("roll.success"), UiTheme.Success), "failure" => (Loc.T("roll.failure"), UiTheme.Failure),
            "crit_success" => (Loc.T("roll.crit_success"), UiTheme.Crit), "crit_failure" => (Loc.T("roll.crit_failure"), UiTheme.Failure),
            _ => ("", UiTheme.TextDim),
        };
        string s = UiKit.Esc(text);
        return word == "" ? s : $"{s}  [b]{UiKit.Col(word.ToUpperInvariant(), col)}[/b]";
    }

    static void Shade(RichTextLabel r)
    {
        r.AddThemeColorOverride("font_shadow_color", Colors.Black.A(0.75f));
        r.AddThemeConstantOverride("shadow_offset_x", 0);
        r.AddThemeConstantOverride("shadow_offset_y", 1);
        r.AddThemeConstantOverride("shadow_outline_size", 4);
    }

    Entry Build(NarrationLineVm vm)
    {
        var e = new Entry { Vm = vm };
        switch (vm.Kind)
        {
            case NarrationKind.NpcSpeech:
            case NarrationKind.Companion:
            {
                bool small = vm.Kind == NarrationKind.Companion;
                var voice = UiTheme.VoiceColor(vm.SpeakerId == "" ? vm.SpeakerName : vm.SpeakerId);
                var row = UiKit.HBox(10);
                var portrait = new PortraitFrame(small ? 38 : 48, vm.PortraitKey == "" ? null : UiServices.Portrait(vm.PortraitKey), vm.SpeakerName) { AwaitKey = vm.PortraitKey, Ring = voice, RingWidth = 1.5f, SizeFlagsVertical = SizeFlags.ShrinkBegin };
                portrait.MouseDefaultCursorShape = CursorShape.PointingHand;
                portrait.GuiInput += ev => { if (ev is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) SpeakerClicked?.Invoke(vm.SpeakerId); };
                row.AddChild(portrait);
                var v = UiKit.VBox(1);
                v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                var name = UiKit.Caps(vm.SpeakerName, voice);
                name.AddThemeColorOverride("font_shadow_color", Colors.Black.A(0.8f));
                name.AddThemeConstantOverride("shadow_outline_size", 3);
                v.AddChild(name);
                e.Body = UiKit.Rich("", small ? 17 : 19, voice.Lerp(UiTheme.Text, 0.72f), true);
                v.AddChild(e.Body);
                row.AddChild(v);
                e.Root = row;
                break;
            }
            case NarrationKind.Player:
            {
                var row = UiKit.HBox(10);
                row.AddChild(UiKit.Spacer(26, false));
                var rule = new ColorRect { Color = UiTheme.Brass.A(0.7f), CustomMinimumSize = new Vector2(2, 0), MouseFilter = MouseFilterEnum.Ignore };
                row.AddChild(rule);
                var v = UiKit.VBox(0);
                v.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                string who = vm.SpeakerName == "" ? Loc.T("narration.you") : vm.SpeakerName;
                var head = UiKit.Caps(vm.Tag == "" ? who : $"{who} · {vm.Tag}", UiTheme.Brass);
                head.AddThemeConstantOverride("shadow_outline_size", 3);
                head.AddThemeColorOverride("font_shadow_color", Colors.Black.A(0.8f));
                v.AddChild(head);
                e.Body = UiKit.Rich("", 17, UiTheme.TextDim.Lerp(UiTheme.Text, 0.45f));
                v.AddChild(e.Body);
                row.AddChild(v);
                e.Root = row;
                break;
            }
            case NarrationKind.Roll:
            case NarrationKind.System:
            {
                bool roll = vm.Kind == NarrationKind.Roll;
                var col = roll ? vm.Outcome switch { "success" => UiTheme.Success, "crit_success" => UiTheme.Crit, "failure" or "crit_failure" => UiTheme.Failure, _ => UiTheme.Brass } : UiTheme.TextDim;
                var row = UiKit.HBox(8);
                var icon = UiKit.Icon(vm.Icon != "" ? vm.Icon : roll ? "d20" : "info", 16, col);
                icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
                row.AddChild(UiKit.Margin(icon, 0, 3, 0, 0));
                e.Body = UiKit.Rich("", 15, UiTheme.TextDim.Lerp(UiTheme.Text, roll ? 0.5f : 0.15f));
                row.AddChild(e.Body);
                e.Root = row;
                break;
            }
            default:
                e.Body = UiKit.Rich("", 20, UiTheme.Text, true);
                e.Body.AddThemeConstantOverride("line_separation", 4);
                e.Root = e.Body;
                break;
        }
        Shade(e.Body);
        e.Body.VisibleCharactersBehavior = TextServer.VisibleCharactersBehavior.CharsAfterShaping;
        return e;
    }

    public override void _Process(double delta)
    {
        float d = (float)delta;
        foreach (var e in _entries)
        {
            if (!e.Revealing) continue;
            int total = e.Body.GetTotalCharacterCount();
            float backlog = total - e.Shown;
            float rate = CharsPerSecond * (backlog > 160 ? 3f : backlog > 70 ? 1.7f : 1f);
            e.Shown = Mathf.Min(total, e.Shown + rate * d);
            e.Body.VisibleCharacters = (int)e.Shown;
            if (e.Shown >= total && e != _streaming) { e.Revealing = false; e.Body.VisibleCharacters = -1; }
            _idle = 0;
        }
        // collapsed and quiet: recede so the world has the screen
        _idle += d;
        bool quiet = !_expanded && !_hover && _activity == DmActivity.Idle && _idle > IdleDimAfter;
        float target = quiet ? 0.55f : 1f;
        if (!Mathf.IsEqualApprox(_lines.Modulate.A, target))
            _lines.Modulate = _lines.Modulate with { A = Motion.Reduced ? target : Mathf.MoveToward(_lines.Modulate.A, target, d * (quiet ? 0.5f : 4f)) };
    }

    public override void _UnhandledKeyInput(InputEvent ev)
    {
        if (ev is not InputEventKey { Pressed: true, Echo: false } k) return;
        if (k.Keycode == Key.Pageup && !_expanded) { Expanded = true; GetViewport().SetInputAsHandled(); }
        else if ((k.Keycode == Key.Pagedown || k.Keycode == Key.Escape) && _expanded) { Expanded = false; GetViewport().SetInputAsHandled(); }
        else if (k.Keycode == Key.Space && IsRevealing) { SkipReveal(); GetViewport().SetInputAsHandled(); }
    }

    public override void _Draw()
    {
        var size = Size;
        // a veil, not a box: dark behind every line of text, gone just past the right edge and towards the top.
        // It has to carry the story over fresh snow, so it only starts to thin where the lines end.
        int bands = 12;
        for (int i = 0; i < bands; i++)
        {
            float t0 = i / (float)bands, t1 = (i + 1) / (float)bands;
            float y0 = size.Y * t0, y1 = size.Y * t1;
            float Av(float t) => (_expanded ? 0.93f : 0.86f) * (_expanded ? 1f : Mathf.SmoothStep(0f, 0.34f, t));
            var l0 = UiTheme.Night0.A(Av(t0)); var l1 = UiTheme.Night0.A(Av(t1));
            float mid = size.X * (_expanded ? 0.92f : 0.88f), end = size.X + (_expanded ? 0 : 90);
            DrawPolygon(new[] { new Vector2(0, y0), new Vector2(mid, y0), new Vector2(mid, y1), new Vector2(0, y1) }, new[] { l0, l0.A(l0.A * (_expanded ? 1f : 0.94f)), l1.A(l1.A * (_expanded ? 1f : 0.94f)), l1 });
            DrawPolygon(new[] { new Vector2(mid, y0), new Vector2(end, y0), new Vector2(end, y1), new Vector2(mid, y1) },
                new[] { l0.A(l0.A * (_expanded ? 1f : 0.94f)), l0.A(_expanded ? l0.A : 0), l1.A(_expanded ? l1.A : 0), l1.A(l1.A * (_expanded ? 1f : 0.94f)) });
        }
        // the brass thread at the left
        var b = UiTheme.Brass;
        float top = _expanded ? 6 : size.Y * 0.18f;
        DrawPolylineColors(new[] { new Vector2(4.5f, top), new Vector2(4.5f, top + 60), new Vector2(4.5f, size.Y - 8) }, new[] { b.A(0), b.A(0.8f), b.A(0.8f) }, 1.5f);
        var p = new Vector2(4.5f, size.Y - 6);
        DrawColoredPolygon(new[] { p + new Vector2(-4, 0), p + new Vector2(0, -4), p + new Vector2(4, 0), p + new Vector2(0, 4) }, UiTheme.BrassBright);
        if (_expanded) DrawRect(new Rect2(Vector2.Zero, size), UiTheme.BrassDim.A(0.5f), false, 1f);
    }
}

/// <summary>
/// "The DM is thinking": a quill that writes a line of ink, lifts, and writes again, with an ember glow at the nib.
/// Deliberately not a spinner. Still (a resting quill) when <see cref="Active"/> is false or motion is reduced.
/// </summary>
public partial class QuillIndicator : Control
{
    public bool Active { get; set; }
    float _t;

    public QuillIndicator() { CustomMinimumSize = new Vector2(58, 24); MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        if (Active && !Motion.Reduced) _t += (float)delta;
        QueueRedraw();
    }

    public override void _Draw()
    {
        const float period = 2.2f;
        float phase = Active && !Motion.Reduced ? (_t % period) / period : 0.6f;
        float write = Mathf.Clamp(phase / 0.7f, 0, 1);          // 0..1 while writing
        float fade = phase > 0.7f ? 1 - (phase - 0.7f) / 0.3f : 1; // ink dries and fades before the next line
        float x0 = 4, x1 = Size.X - 22, baseY = Size.Y - 6;
        int n = 26;
        var pts = new List<Vector2>();
        for (int i = 0; i <= n; i++)
        {
            float u = i / (float)n;
            if (u > write) break;
            pts.Add(new Vector2(Mathf.Lerp(x0, x1, u), baseY - Mathf.Sin(u * 15f) * 2.6f * (0.4f + 0.6f * Mathf.Sin(u * Mathf.Pi))));
        }
        if (pts.Count >= 2) DrawPolyline(pts.ToArray(), UiTheme.BrassBright.A(0.85f * fade), 1.4f, true);
        var nib = pts.Count > 0 ? pts[^1] : new Vector2(x0, baseY);
        if (phase > 0.7f) nib += new Vector2(0, -4f * Mathf.Sin((phase - 0.7f) / 0.3f * Mathf.Pi));
        float glow = 0.5f + 0.5f * Mathf.Sin(_t * 5f);
        DrawCircle(nib, 5f, UiTheme.Ember.A(0.10f + 0.10f * glow), true, -1, true);
        DrawCircle(nib, 2.2f, UiTheme.Ember.A(0.5f + 0.3f * glow), true, -1, true);
        float tilt = Active ? Mathf.Sin(_t * 9f) * 0.07f : 0f;
        DrawSetTransform(nib, tilt, Vector2.One);
        DrawTextureRect(Icons.Get("quill"), new Rect2(-3.5f, -19.5f, 22, 22), false, UiTheme.Text);
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}

/// <summary>Clips its children with a soft fade at the top edge, so lines scroll out of the column instead of being cut.</summary>
public partial class FadeMask : Control
{
    float _fadeTop = 48;
    public float FadeTop { get => _fadeTop; set { _fadeTop = value; QueueRedraw(); } }

    public FadeMask()
    {
        ClipChildren = ClipChildrenMode.Only;
        MouseFilter = MouseFilterEnum.Pass;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        var s = Size;
        float f = Mathf.Min(_fadeTop, s.Y);
        if (f > 0)
            DrawPolygon(new[] { Vector2.Zero, new Vector2(s.X, 0), new Vector2(s.X, f), new Vector2(0, f) },
                new[] { Colors.White.A(0), Colors.White.A(0), Colors.White, Colors.White });
        DrawRect(new Rect2(0, f, s.X, s.Y - f), Colors.White);
    }
}
