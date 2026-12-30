using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The always-available text bar: the player's primary interface. One line that grows to several, an addressee
/// chip (the DM, a present NPC or a party member), rotating open-ended hints and no choice menu, ever.
///
/// Keys: Enter or "/" anywhere focuses it; Enter sends; Shift+Enter is a new line; Tab cycles the addressee;
/// ↑/↓ walk the history when the caret is on the first/last line; Esc leaves the field and keeps the draft.
/// It never grabs focus by itself and never submits a partial draft. While a turn is in flight
/// (<see cref="Busy"/>) the field stays typable: Enter queues the message, shows it as a cancellable chip, and it
/// is sent when the turn ends.
/// </summary>
public partial class Composer : Control
{
    /// <summary>The player sent a message: (text, addresseeId).</summary>
    public event Action<string, string>? TextSubmitted;
    /// <summary>A message was queued because a turn is in flight: (text, addresseeId).</summary>
    public event Action<string, string>? TextQueued;
    /// <summary>The queued message was cancelled (or pulled back for editing) before being sent.</summary>
    public event Action? QueueCancelled;
    public event Action<string>? AddresseeChanged;
    public event Action<string>? DraftChanged;
    public event Action<bool>? InputFocusChanged;

    public const float BarWidth = 640;
    /// <summary>Seconds each hint is shown.</summary>
    public float HintInterval { get; set; } = 6f;
    public int MaxVisibleLines { get; set; } = 5;
    /// <summary>When this returns true, Enter is reserved for something else (a pending roll, a modal) and does not focus the bar; "/" still does.</summary>
    public Func<bool>? EnterReserved { get; set; }

    Frame _frame = null!;
    TextEdit _edit = null!;
    Label _hint = null!;
    Button _chip = null!;
    PortraitFrame _chipPortrait = null!;
    TextureRect _chipIcon = null!;
    Label _chipLabel = null!;
    PortraitFrame _speaker = null!;
    Button _send = null!;
    HBoxContainer _keys = null!;
    PanelContainer _queuedChip = null!;
    Label _queuedLabel = null!;
    VBoxContainer _stack = null!;

    ComposerVm _vm = new(new SpeakerVm("", ""), new[] { new AddresseeVm("dm", "DM", "dm") });
    string _addressee = "dm";
    readonly List<string> _history = new();
    int _historyAt = -1;
    string _stash = "";
    List<string> _hints = new();
    int _hintAt;
    float _hintTime;
    bool _busy;
    (string text, string to)? _queued;
    int _marginBottom = 24;

    /// <summary>The unsent text. Survives blur, panels, interruptions and (through the host) saves.</summary>
    public string Draft
    {
        get => _edit?.Text ?? _stash;
        set { if (_edit != null) { _edit.Text = value; _edit.SetCaretLine(_edit.GetLineCount() - 1); _edit.SetCaretColumn(int.MaxValue); Refresh(); } else _stash = value; }
    }

    public string AddresseeId => _addressee;
    public bool HasInputFocus => _edit != null && _edit.HasFocus();
    public IReadOnlyList<string> History => _history;

    /// <summary>A turn is in flight: typing continues, sending queues.</summary>
    public bool Busy
    {
        get => _busy;
        set
        {
            if (_busy == value) return;
            _busy = value;
            if (!IsInsideTree()) return;
            Refresh();
            if (!_busy && _queued is { } q)
            {
                _queued = null;
                Refresh();
                Send(q.text, q.to);
            }
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _stack = UiKit.VBox(6);
        _stack.Alignment = BoxContainer.AlignmentMode.End;
        _stack.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(_stack);

        // queued message chip (above the bar)
        _queuedChip = new PanelContainer { Visible = false, SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        _queuedChip.AddThemeStyleboxOverride("panel", UiTheme.Box(UiTheme.Night1.A(0.92f), UiTheme.BrassDim, 1, 12, 12, 4));
        var qrow = UiKit.HBox(8);
        qrow.AddChild(UiKit.Icon("end_turn", 14, UiTheme.Brass));
        qrow.AddChild(UiKit.Caps(Loc.T("composer.queued"), UiTheme.Brass));
        _queuedLabel = UiKit.Label("", TextStyle.Small, UiTheme.Text);
        _queuedLabel.AddThemeFontOverride("font", UiTheme.BodyItalic());
        qrow.AddChild(_queuedLabel);
        var cancel = UiKit.IconButton("close", 20, ButtonStyle.Ghost, CancelQueued, new Tip(Loc.T("composer.queued.cancel")));
        cancel.FocusMode = FocusModeEnum.None;
        qrow.AddChild(cancel);
        _queuedChip.AddChild(qrow);
        _stack.AddChild(_queuedChip);

        // the bar
        _frame = new Frame(FrameStyle.GlassPlain, 8, 6);
        var row = UiKit.HBox(8);
        _frame.AddChild(row);
        _stack.AddChild(_frame);

        _speaker = new PortraitFrame(32) { RingWidth = 1.5f, SizeFlagsVertical = SizeFlags.ShrinkEnd };
        row.AddChild(_speaker);

        _chip = new Button { ThemeTypeVariation = "ButtonGhost", FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkEnd, MouseDefaultCursorShape = CursorShape.PointingHand, CustomMinimumSize = new Vector2(0, 32) };
        var chipSb = UiTheme.Box(UiTheme.Night0.A(0.7f), UiTheme.BrassDim.A(0.8f), 1, 16, 10, 3);
        var chipHover = UiTheme.Box(UiTheme.Night3, UiTheme.Brass, 1, 16, 10, 3);
        _chip.AddThemeStyleboxOverride("normal", chipSb); _chip.AddThemeStyleboxOverride("hover", chipHover); _chip.AddThemeStyleboxOverride("pressed", chipHover);
        var chipRow = UiKit.HBox(6);
        chipRow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        chipRow.OffsetLeft = 8; chipRow.OffsetRight = -10;
        chipRow.Alignment = BoxContainer.AlignmentMode.Center;
        var toLabel = UiKit.Caps(Loc.T("composer.to"), UiTheme.TextFaint);
        toLabel.AddThemeFontSizeOverride("font_size", 10);
        chipRow.AddChild(toLabel);
        _chipPortrait = new PortraitFrame(22) { RingWidth = 1f, SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore };
        chipRow.AddChild(_chipPortrait);
        _chipIcon = UiKit.Icon("quill", 16, UiTheme.BrassBright);
        chipRow.AddChild(_chipIcon);
        _chipLabel = UiKit.Caps("DM", UiTheme.BrassBright);
        chipRow.AddChild(_chipLabel);
        _chip.AddChild(chipRow);
        _chip.Pressed += () => CycleAddressee(1);
        UiKit.Tip(_chip, new Tip(Loc.T("composer.addressee"), Loc.T("composer.addressee.tip"), "", "Tab"));
        row.AddChild(_chip);

        var field = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _edit = new TextEdit
        {
            WrapMode = TextEdit.LineWrappingMode.Boundary, ScrollFitContentHeight = true, ContextMenuEnabled = false,
            CaretBlink = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, HighlightCurrentLine = false, DrawTabs = false,
        };
        foreach (var s in new[] { "normal", "focus", "read_only" }) _edit.AddThemeStyleboxOverride(s, UiTheme.Empty(4, 5));
        _edit.AddThemeFontSizeOverride("font_size", 18);
        _edit.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _edit.Text = _stash;
        _edit.TextChanged += () => { _historyAt = -1; Refresh(); DraftChanged?.Invoke(_edit.Text); };
        _edit.GuiInput += OnEditInput;
        _edit.FocusEntered += () => { Refresh(); InputFocusChanged?.Invoke(true); };
        _edit.FocusExited += () => { Refresh(); InputFocusChanged?.Invoke(false); };
        field.AddChild(_edit);
        _hint = UiKit.Label("", TextStyle.Dim, UiTheme.TextFaint);
        _hint.AddThemeFontOverride("font", UiTheme.BodyItalic());
        _hint.AddThemeFontSizeOverride("font_size", 18);
        _hint.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _hint.OffsetLeft = 5; _hint.OffsetTop = 0;
        _hint.VerticalAlignment = VerticalAlignment.Center;
        _hint.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _hint.ClipText = true;
        field.AddChild(_hint);
        row.AddChild(field);

        _keys = UiKit.HBox(4);
        _keys.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        _keys.CustomMinimumSize = new Vector2(0, 32);
        row.AddChild(_keys);

        _send = UiKit.IconButton("send", 32, ButtonStyle.Ghost, Submit, new Tip(Loc.T("composer.send"), "", "", "Enter"));
        _send.FocusMode = FocusModeEnum.None;
        _send.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        row.AddChild(_send);

        SetModel(_vm);
        Place(_marginBottom);
        Refresh();
    }

    /// <summary>Anchor bottom-centre with this bottom margin (the HUD raises it above the action bar in combat).</summary>
    public void Place(int marginBottom)
    {
        _marginBottom = marginBottom;
        AnchorLeft = 0.5f; AnchorRight = 0.5f; AnchorTop = 1; AnchorBottom = 1;
        OffsetLeft = -BarWidth / 2; OffsetRight = BarWidth / 2;
        OffsetBottom = -marginBottom; OffsetTop = -marginBottom - 260;
    }

    public void SetModel(ComposerVm vm)
    {
        _vm = vm;
        _hints = (vm.Hints is { Count: > 0 } h ? h : Enumerable.Range(1, 8).Select(i => Loc.T("composer.hint." + i))).ToList();
        if (!IsInsideTree() && _edit == null) { _addressee = vm.AddresseeId; return; }
        _speaker.Texture = vm.Speaker.PortraitKey == "" ? null : UiServices.Portrait(vm.Speaker.PortraitKey);
        _speaker.FallbackName = vm.Speaker.Name;
        _speaker.Visible = vm.Speaker.Name != "";
        UiKit.Tip(_speaker, vm.Speaker.Name == "" ? null : new Tip(Loc.T("composer.speaking_as", vm.Speaker.Name)));
        if (vm.Addressees.All(a => a.Id != _addressee)) _addressee = vm.Addressees.Any(a => a.Id == vm.AddresseeId) ? vm.AddresseeId : vm.Addressees.FirstOrDefault()?.Id ?? "dm";
        else if (vm.AddresseeId != "" && vm.Addressees.Any(a => a.Id == vm.AddresseeId)) _addressee = vm.AddresseeId;
        _hintAt = 0;
        Refresh();
    }

    /// <summary>Select who the next message is for (e.g. the player clicked an NPC in the world). Unknown ids are ignored.</summary>
    public void SetAddressee(string id)
    {
        if (_vm.Addressees.All(a => a.Id != id) || id == _addressee) return;
        _addressee = id;
        Refresh();
        if (IsInsideTree()) Motion.Pop(_chip, 1.12f, 0.3f);
        AddresseeChanged?.Invoke(id);
    }

    public void CycleAddressee(int step)
    {
        if (_vm.Addressees.Count < 2) return;
        int i = Math.Max(0, _vm.Addressees.ToList().FindIndex(a => a.Id == _addressee));
        SetAddressee(_vm.Addressees[((i + step) % _vm.Addressees.Count + _vm.Addressees.Count) % _vm.Addressees.Count].Id);
        UiServices.PlaySound("ui.tick");
    }

    /// <summary>Give the field keyboard focus; optionally put text in it (e.g. "…or describe what you do" from a context menu).</summary>
    public void FocusInput(string? prefill = null)
    {
        if (prefill != null && _edit.Text.Length == 0) Draft = prefill;
        _edit.GrabFocus();
    }

    public void BlurInput() { if (_edit.HasFocus()) _edit.ReleaseFocus(); }

    public void CancelQueued()
    {
        if (_queued == null) return;
        _queued = null;
        Refresh();
        QueueCancelled?.Invoke();
    }

    /// <summary>Lab only: press Enter programmatically.</summary>
    public void SubmitForLab() => Submit();

    void Submit()
    {
        string text = _edit.Text.Trim();
        if (text.Length == 0) return;
        if (_history.Count == 0 || _history[^1] != text) _history.Add(text);
        _historyAt = -1;
        _edit.Text = "";
        DraftChanged?.Invoke("");
        if (_busy)
        {
            // one queued declaration at a time; a new one replaces it
            _queued = (text, _addressee);
            Refresh();
            UiServices.PlaySound("composer.queue");
            TextQueued?.Invoke(text, _addressee);
            return;
        }
        Refresh();
        Send(text, _addressee);
    }

    void Send(string text, string to)
    {
        UiServices.PlaySound("composer.send");
        TextSubmitted?.Invoke(text, to);
    }

    /// <summary>Enter (true) or Escape (false) pressed with nothing written: whoever is waiting for an answer may take it (the roll card).</summary>
    public Func<bool, bool>? EmptyKey { get; set; }

    void OnEditInput(InputEvent ev)
    {
        if (ev is not InputEventKey { Pressed: true } k) return;
        switch (k.Keycode)
        {
            case Key.Enter or Key.KpEnter when !k.ShiftPressed:
                _edit.AcceptEvent();
                if (!k.Echo && !(_edit.Text.Trim().Length == 0 && EmptyKey?.Invoke(true) == true)) Submit();
                break;
            case Key.Tab:
                _edit.AcceptEvent();
                if (!k.Echo) CycleAddressee(k.ShiftPressed ? -1 : 1);
                break;
            case Key.Escape:
                _edit.AcceptEvent();
                if (!k.Echo && _edit.Text.Trim().Length == 0 && EmptyKey?.Invoke(false) == true) break;
                _edit.ReleaseFocus();
                break;
            case Key.Up when _edit.GetCaretLine() == 0 && (_history.Count > 0 || _queued != null):
                if (_edit.Text.Length == 0 && _queued is { } q && _historyAt == -1)
                {
                    // pull the queued message back for editing
                    _edit.AcceptEvent();
                    _queued = null;
                    Draft = q.text;
                    QueueCancelled?.Invoke();
                    break;
                }
                if (_history.Count == 0 || (_historyAt == -1 && _edit.Text.Length > 0 && _edit.GetLineCount() > 1)) break;
                _edit.AcceptEvent();
                if (_historyAt == -1) { _stash = _edit.Text; _historyAt = _history.Count; }
                if (_historyAt > 0) { _historyAt--; int at = _historyAt; Draft = _history[at]; _historyAt = at; }
                break;
            case Key.Down when _historyAt != -1 && _edit.GetCaretLine() == _edit.GetLineCount() - 1:
                _edit.AcceptEvent();
                if (_historyAt < _history.Count - 1) { int at = _historyAt + 1; Draft = _history[at]; _historyAt = at; }
                else { string s = _stash; Draft = s; _historyAt = -1; }
                break;
        }
    }

    public override void _UnhandledKeyInput(InputEvent ev)
    {
        if (ev is not InputEventKey { Pressed: true, Echo: false } k || _edit.HasFocus()) return;
        var owner = GetViewport().GuiGetFocusOwner();
        if (owner is LineEdit or TextEdit) return;
        if (k.Keycode is Key.Enter or Key.KpEnter or Key.Slash)
        {
            if (owner is BaseButton && k.Keycode != Key.Slash) return; // Enter belongs to the focused button
            if (k.Keycode != Key.Slash && EnterReserved?.Invoke() == true) return;
            _edit.GrabFocus();
            GetViewport().SetInputAsHandled();
        }
    }

    void Refresh()
    {
        if (_edit == null) return;
        bool focused = _edit.HasFocus();
        bool empty = _edit.Text.Length == 0;
        // grow with the text, up to MaxVisibleLines
        int lineH = _edit.GetLineHeight();
        int lines = Mathf.Clamp(_edit.GetTotalVisibleLineCount(), 1, MaxVisibleLines);
        ((Control)_edit.GetParent()).CustomMinimumSize = new Vector2(0, Mathf.Max(32, lines * lineH + 10));

        var to = _vm.Addressees.FirstOrDefault(a => a.Id == _addressee) ?? new AddresseeVm("dm", "DM", "dm");
        bool dm = to.Kind == "dm";
        _chipLabel.Text = (dm ? Loc.T("composer.to_dm") : to.Name).ToUpperInvariant();
        _chipIcon.Visible = dm;
        _chipPortrait.Visible = !dm;
        if (!dm)
        {
            _chipPortrait.Texture = to.PortraitKey == "" ? null : UiServices.Portrait(to.PortraitKey);
            _chipPortrait.FallbackName = to.Name;
            _chipPortrait.Ring = to.Kind == "party" ? UiTheme.Brass : UiTheme.VoiceColor(to.Id);
        }
        var col = dm ? UiTheme.BrassBright : to.Kind == "party" ? UiTheme.Brass : UiTheme.VoiceColor(to.Id);
        _chipLabel.AddThemeColorOverride("font_color", col);
        _chip.CustomMinimumSize = new Vector2(((Control)_chip.GetChild(0)).GetCombinedMinimumSize().X + 22, 32);

        _hint.Visible = empty;
        if (empty) _hint.Text = focused ? HintText() : Loc.T("composer.placeholder");

        foreach (var c in _keys.GetChildren()) { _keys.RemoveChild(c); c.QueueFree(); }
        if (!focused && empty) _keys.AddChild(UiKit.Key("Enter"));
        _send.Visible = !empty;
        _send.Icon = Icons.Get(_busy ? "end_turn" : "send");
        UiKit.Tip(_send, new Tip(Loc.T(_busy ? "composer.queue" : "composer.send"), _busy ? Loc.T("composer.queue.tip") : "", "", "Enter"));

        _frame.Accent = focused ? UiTheme.Brass : null;
        _queuedChip.Visible = _queued != null;
        if (_queued is { } q)
        {
            string t = q.text.Replace('\n', ' ');
            _queuedLabel.Text = "“" + (t.Length > 64 ? t[..63] + "…" : t) + "”";
        }
    }

    string HintText() => _hints.Count == 0 ? "" : Loc.T("composer.try", _hints[_hintAt % _hints.Count]);

    public override void _Process(double delta)
    {
        if (!_hint.Visible || !_edit.HasFocus() || _hints.Count < 2) { _hintTime = 0; return; }
        _hintTime += (float)delta;
        if (_hintTime < HintInterval) return;
        _hintTime = 0;
        _hintAt++;
        if (Motion.Reduced) { _hint.Text = HintText(); return; }
        var tw = _hint.CreateTween();
        tw.TweenProperty(_hint, "modulate:a", 0f, 0.35f);
        tw.TweenCallback(Callable.From(() => _hint.Text = HintText()));
        tw.TweenProperty(_hint, "modulate:a", 1f, 0.5f);
    }
}
