using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>Ink silhouette of a kind of place, for location cards. Purely decorative; never spoils layout.</summary>
public partial class PlaceSilhouette : Control
{
    public string Kind { get; set; } = "camp";
    public Color InkColor { get; set; } = UiTheme.Ink.A(0.82f);

    public PlaceSilhouette(string kind) { Kind = kind; CustomMinimumSize = new Vector2(120, 62); MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y, g = h - 6;      // g = ground line
        var ink = InkColor; var soft = ink.A(0.35f);
        Vector2 P(float x, float y) => new(x * w, g - y * (h - 10));
        void Poly(params Vector2[] p) => DrawColoredPolygon(p, ink);
        DrawCircle(new Vector2(w * 0.8f, h * 0.24f), h * 0.13f, soft, true, -1, true);
        DrawLine(new Vector2(0, g), new Vector2(w, g), ink, 1.5f);
        switch (Kind)
        {
            case "camp":
                Poly(P(0.08f, 0), P(0.24f, 0.55f), P(0.40f, 0));
                Poly(P(0.34f, 0), P(0.54f, 0.78f), P(0.74f, 0));
                Poly(P(0.68f, 0), P(0.80f, 0.42f), P(0.92f, 0));
                DrawLine(P(0.54f, 0.78f), P(0.54f, 0.98f), ink, 1.5f);
                Poly(P(0.54f, 0.98f), P(0.63f, 0.92f), P(0.54f, 0.86f));
                DrawColoredPolygon(new[] { P(0.50f, 0), P(0.54f, 0.3f), P(0.58f, 0) }, UiTheme.Parchment);
                break;
            case "village":
                foreach (var (x, bw, bh) in new[] { (0.06f, 0.2f, 0.34f), (0.3f, 0.26f, 0.5f), (0.62f, 0.2f, 0.3f), (0.8f, 0.14f, 0.24f) })
                {
                    Poly(P(x, 0), P(x, bh), P(x + bw, bh), P(x + bw, 0));
                    Poly(P(x - 0.02f, bh), P(x + bw / 2, bh + 0.3f), P(x + bw + 0.02f, bh));
                }
                Poly(P(0.48f, 0.6f), P(0.48f, 0.92f), P(0.52f, 0.92f), P(0.52f, 0.6f));
                DrawColoredPolygon(new[] { P(0.40f, 0), P(0.40f, 0.2f), P(0.46f, 0.2f), P(0.46f, 0) }, UiTheme.Parchment);
                break;
            case "interior":
            {
                var pts = new List<Vector2>();
                for (int i = 0; i <= 24; i++) { float a = Mathf.Pi * i / 24; pts.Add(P(0.5f - Mathf.Cos(a) * 0.46f, Mathf.Sin(a) * 0.95f)); }
                DrawPolyline(pts.ToArray(), ink, 3f, true);
                for (int i = 1; i < 6; i++) { float x = 0.04f + 0.92f * i / 6f; float a = Mathf.Acos((0.5f - x) / 0.46f); DrawLine(P(x, 0), P(x, Mathf.Sin(a) * 0.95f), soft, 1.5f); }
                Poly(P(0.3f, 0.22f), P(0.3f, 0.28f), P(0.7f, 0.28f), P(0.7f, 0.22f));
                DrawLine(P(0.34f, 0), P(0.34f, 0.22f), ink, 2f); DrawLine(P(0.66f, 0), P(0.66f, 0.22f), ink, 2f);
                DrawCircle(P(0.5f, 0.42f), 3f, ink);
                break;
            }
            case "swamp":
            {
                var rng = new RandomNumberGenerator { Seed = 3 };
                for (int i = 0; i < 26; i++)
                {
                    float x = 0.04f + 0.92f * i / 26f + rng.Randf() * 0.02f, top = 0.35f + rng.Randf() * 0.55f, lean = (rng.Randf() - 0.5f) * 0.05f;
                    DrawLine(P(x, 0), P(x + lean, top), ink, 1.3f, true);
                    if (i % 3 == 0) DrawLine(P(x + lean, top - 0.2f), P(x + lean, top), ink, 3.2f, true);
                }
                DrawDashedLine(new Vector2(4, g + 4), new Vector2(w - 4, g + 4), soft, 1f, 6f);
                break;
            }
            case "ruin":
                foreach (var (x, ch) in new[] { (0.1f, 0.5f), (0.26f, 0.82f), (0.62f, 0.9f), (0.8f, 0.36f) })
                {
                    Poly(P(x, 0), P(x, ch), P(x + 0.03f, ch + 0.06f), P(x + 0.07f, ch - 0.03f), P(x + 0.09f, ch), P(x + 0.09f, 0));
                }
                {
                    var arc = new List<Vector2>();
                    for (int i = 0; i <= 12; i++) { float a = Mathf.Pi * (0.08f + 0.6f * i / 12f); arc.Add(P(0.49f + Mathf.Cos(a) * 0.19f, 0.8f + Mathf.Sin(a) * 0.2f)); }
                    DrawPolyline(arc.ToArray(), ink, 4f, true);
                }
                Poly(P(0.4f, 0), P(0.44f, 0.1f), P(0.52f, 0.06f), P(0.56f, 0));
                break;
            case "forest":
                foreach (var (x, th) in new[] { (0.12f, 0.6f), (0.3f, 0.9f), (0.5f, 0.7f), (0.68f, 0.95f), (0.86f, 0.55f) })
                {
                    Poly(P(x - 0.09f, 0.12f), P(x, th), P(x + 0.09f, 0.12f));
                    DrawLine(P(x, 0), P(x, 0.14f), ink, 2f);
                }
                break;
            case "cave":
            {
                var pts = new List<Vector2> { P(0.02f, 0) };
                foreach (var (x, y) in new[] { (0.1f, 0.4f), (0.24f, 0.72f), (0.42f, 0.95f), (0.6f, 0.8f), (0.78f, 0.6f), (0.92f, 0.3f) }) pts.Add(P(x, y));
                pts.Add(P(0.98f, 0));
                DrawColoredPolygon(pts.ToArray(), ink);
                DrawColoredPolygon(new[] { P(0.38f, 0), P(0.42f, 0.36f), P(0.5f, 0.46f), P(0.58f, 0.34f), P(0.62f, 0) }, UiTheme.Parchment);
                break;
            }
            default: // tower
                Poly(P(0.42f, 0), P(0.42f, 0.86f), P(0.58f, 0.86f), P(0.58f, 0));
                for (int i = 0; i < 3; i++) Poly(P(0.40f + i * 0.075f, 0.86f), P(0.40f + i * 0.075f, 0.97f), P(0.44f + i * 0.075f, 0.97f), P(0.44f + i * 0.075f, 0.86f));
                Poly(P(0.2f, 0), P(0.2f, 0.3f), P(0.42f, 0.3f), P(0.42f, 0));
                break;
        }
    }
}

/// <summary>An oracle card on the forging table: a parchment face, or a sealed back with a wax seal.</summary>
public partial class ForgeCard : Control
{
    public static readonly Vector2 CardSize = new(170, 238);
    public ForgeCardVm Vm { get; }
    public Vector2 Home { get; set; }
    public float Phase { get; set; }

    public ForgeCard(ForgeCardVm vm)
    {
        Vm = vm;
        Size = CardSize; CustomMinimumSize = CardSize;
        PivotOffset = CardSize / 2f;
        MouseFilter = MouseFilterEnum.Pass;
        if (vm.Sealed)
        {
            UiKit.Tip(this, new Tip(vm.Label, UiKit.Esc(Loc.T("shell.forge.sealed_tip")), Loc.T("shell.forge.sealed"), "", "sealed"));
            return;
        }
        var frame = new Frame(FrameStyle.Parchment, 14, 12) { MouseFilter = MouseFilterEnum.Ignore };
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(frame);
        var v = UiKit.VBox(5);
        frame.AddChild(v);
        var cap = UiKit.Label(vm.Label.ToUpperInvariant(), TextStyle.InkCaps);
        cap.AddThemeFontSizeOverride("font_size", vm.Label.Length > 13 ? 10 : 11);
        cap.HorizontalAlignment = HorizontalAlignment.Center;
        cap.ClipText = true;
        v.AddChild(cap);
        if (vm.Silhouette != "") v.AddChild(new PlaceSilhouette(vm.Silhouette));
        else if (vm.Icon != "")
        {
            var ic = UiKit.Icon(vm.Icon, 40, UiTheme.InkSoft);
            v.AddChild(UiKit.Margin(ic, 0, 6, 0, 2));
        }
        v.AddChild(new Divider(UiTheme.InkFaint));
        var text = UiKit.Label(vm.Text, TextStyle.InkNarration, null, true);
        text.AddThemeFontSizeOverride("font_size", vm.Text.Length > 70 ? 15 : 17);
        text.AddThemeConstantOverride("line_spacing", 0);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.HorizontalAlignment = HorizontalAlignment.Center;
        text.SizeFlagsVertical = SizeFlags.ExpandFill;
        text.ClipText = false; text.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        text.MaxLinesVisible = vm.Silhouette != "" ? 4 : 5;
        v.AddChild(text);
        if (vm.Roll != "")
        {
            var roll = UiKit.Label(vm.Roll, TextStyle.InkDim);
            roll.AddThemeFontSizeOverride("font_size", 11); roll.AddThemeColorOverride("font_color", UiTheme.InkFaint);
            roll.HorizontalAlignment = HorizontalAlignment.Center;
            v.AddChild(roll);
        }
    }

    public override void _Draw()
    {
        if (!Vm.Sealed) return;
        var r = new Rect2(Vector2.Zero, Size);
        // drop shadow
        for (int i = 5; i >= 1; i--) DrawRect(new Rect2(r.Position + new Vector2(-i * 2, -i * 2 + 6), r.Size + new Vector2(i * 4, i * 4)), Colors.Black.A(0.07f));
        DrawRect(r, new Color("#141b2a"));
        // lattice
        var lat = UiTheme.Brass.A(0.10f);
        const float step = 17;
        for (float d = -Size.Y; d < Size.X; d += step)
        {
            DrawLine(Clip(new Vector2(d, 0), new Vector2(d + Size.Y, Size.Y)).a, Clip(new Vector2(d, 0), new Vector2(d + Size.Y, Size.Y)).b, lat, 1f, true);
            DrawLine(Clip(new Vector2(d + Size.Y, 0), new Vector2(d, Size.Y)).a, Clip(new Vector2(d + Size.Y, 0), new Vector2(d, Size.Y)).b, lat, 1f, true);
        }
        DrawRect(r.Grow(-0.5f), UiTheme.BrassDim, false, 1f);
        DrawRect(r.Grow(-6), UiTheme.Brass.A(0.75f), false, 1.2f);
        DrawRect(r.Grow(-9), UiTheme.Brass.A(0.25f), false, 1f);
        // caption
        var caps = UiTheme.Display(700, 2);
        string label = Vm.Label.ToUpperInvariant();
        float lw = caps.GetStringSize(label, HorizontalAlignment.Left, -1, 11).X;
        DrawString(caps, new Vector2((Size.X - lw) / 2, 34), label, HorizontalAlignment.Left, -1, 11, UiTheme.Brass);
        // wax seal
        var c = new Vector2(Size.X / 2, Size.Y * 0.5f);
        const int lobes = 13; const int n = lobes * 8;
        var pts = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = Mathf.Tau * i / n;
            float rad = 36 + Mathf.Sin(a * lobes) * 2.4f + Mathf.Sin(a * 3 + 1.3f) * 1.6f;
            pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad;
        }
        DrawCircle(c + new Vector2(0, 4), 39, Colors.Black.A(0.35f), true, -1, true);
        DrawColoredPolygon(pts, new Color("#8e2a24"));
        DrawCircle(c + new Vector2(-1.5f, -2), 30, new Color("#a93a31"), true, -1, true);
        DrawArc(c, 27, 0, Mathf.Tau, 48, new Color("#6c1a17"), 2f, true);
        DrawArc(c + new Vector2(-1, -1.5f), 31, Mathf.Pi * 1.05f, Mathf.Pi * 1.6f, 16, new Color("#d8695c").A(0.7f), 2f, true);
        DrawTextureRect(Icons.Get("eye"), new Rect2(c - new Vector2(17, 17), new Vector2(34, 34)), false, new Color("#5e1512"));
        // footer
        string s1 = Loc.T("shell.forge.sealed").ToUpperInvariant();
        float w1 = caps.GetStringSize(s1, HorizontalAlignment.Left, -1, 12).X;
        DrawString(caps, new Vector2((Size.X - w1) / 2, Size.Y - 42), s1, HorizontalAlignment.Left, -1, 12, UiTheme.BrassBright);
        var it = UiTheme.NarrationItalic();
        string s2 = Loc.T("shell.forge.dm_knows");
        float w2 = it.GetStringSize(s2, HorizontalAlignment.Left, -1, 15).X;
        DrawString(it, new Vector2((Size.X - w2) / 2, Size.Y - 22), s2, HorizontalAlignment.Left, -1, 15, UiTheme.TextDim);
    }

    (Vector2 a, Vector2 b) Clip(Vector2 a, Vector2 b)
    {
        // clip a 45° line to the card rect inset by 10
        var r = new Rect2(10, 10, Size.X - 20, Size.Y - 20);
        var d = b - a;
        float t0 = 0, t1 = 1;
        void Edge(float p, float q) { if (Mathf.Abs(p) < 1e-5f) { if (q < 0) t0 = 2; return; } float t = q / p; if (p < 0) t0 = Mathf.Max(t0, t); else t1 = Mathf.Min(t1, t); }
        Edge(-d.X, a.X - r.Position.X); Edge(d.X, r.End.X - a.X); Edge(-d.Y, a.Y - r.Position.Y); Edge(d.Y, r.End.Y - a.Y);
        if (t0 > t1) return (a, a);
        return (a + d * t0, a + d * t1);
    }
}

/// <summary>Horizontal stage rail: Oracle → Bible → Validation → Names → Opening scene.</summary>
public partial class ForgeStageRail : Control
{
    IReadOnlyList<ForgeStageVm> _stages = Array.Empty<ForgeStageVm>();
    int _current;
    float _t;
    public ForgeStageRail() { CustomMinimumSize = new Vector2(600, 46); MouseFilter = MouseFilterEnum.Ignore; }

    public void Set(IReadOnlyList<ForgeStageVm> stages, string currentId, bool allDone = false)
    {
        _stages = stages;
        _current = allDone ? stages.Count : Math.Max(0, stages.ToList().FindIndex(s => s.Id == currentId));
        QueueRedraw();
    }

    public override void _Process(double delta) { _t += (float)delta; if (!Motion.Reduced) QueueRedraw(); }

    public override void _Draw()
    {
        if (_stages.Count == 0) return;
        var caps = UiTheme.Display(700, 2);
        float w = Size.X, seg = w / _stages.Count;
        for (int i = 0; i < _stages.Count; i++)
        {
            var c = new Vector2(seg * i + 10, 12);
            bool done = i < _current, cur = i == _current;
            if (i < _stages.Count - 1)
            {
                var a = c + new Vector2(14, 0); var b = new Vector2(seg * (i + 1) - 4, 12);
                DrawLine(a, b, UiTheme.BrassDeep, 1.5f);
                if (done) DrawLine(a, b, UiTheme.Brass, 1.5f);
                else if (cur)
                {
                    float f = Motion.Reduced ? 0.5f : (_t * 0.35f) % 1f;
                    var p = a.Lerp(b, f);
                    DrawLine(a, p, UiTheme.Brass.A(0.6f), 1.5f);
                    DrawCircle(p, 2.2f, UiTheme.BrassBright);
                }
            }
            var loz = new[] { c + new Vector2(-8, 0), c + new Vector2(0, -8), c + new Vector2(8, 0), c + new Vector2(0, 8) };
            if (cur)
            {
                float pulse = Motion.Reduced ? 0.5f : 0.5f + 0.5f * Mathf.Sin(_t * 2.4f);
                var big = new[] { c + new Vector2(-13, 0), c + new Vector2(0, -13), c + new Vector2(13, 0), c + new Vector2(0, 13) };
                DrawColoredPolygon(big, UiTheme.Ember.A(0.12f + 0.16f * pulse));
            }
            DrawColoredPolygon(loz, done ? UiTheme.Brass : cur ? UiTheme.Ember : UiTheme.Night2);
            DrawPolyline(new[] { loz[0], loz[1], loz[2], loz[3], loz[0] }, done || cur ? UiTheme.BrassBright : UiTheme.BrassDim, 1.2f, true);
            DrawString(caps, new Vector2(c.X - 8, 40), _stages[i].Label.ToUpperInvariant(), HorizontalAlignment.Left, seg - 8, 11, cur ? UiTheme.BrassBright : done ? UiTheme.Text : UiTheme.TextFaint);
        }
    }
}

/// <summary>
/// The forging screen: while the adventure is generated (minutes), the oracle's dice-drawn elements are dealt
/// onto a dark table one by one. Player-safe elements land face-up; spoilers land sealed. A quill log, a stage
/// rail and an elapsed clock show honest progress. Call <see cref="RevealCard"/>, <see cref="AddProgressLine"/>
/// and <see cref="SetStage"/> as the forge reports; finish with <see cref="Complete"/>.
/// </summary>
public partial class ForgingScreen : Control
{
    public event Action? Cancelled, BeginRequested;

    ForgeVm? _vm;
    Control _table = null!;
    ForgeTableSlots _slots = null!;
    ForgeStageRail _rail = null!;
    VBoxContainer _log = null!;
    Label _elapsed = null!, _count = null!, _premise = null!;
    Button _cancel = null!;
    readonly List<ForgeCard> _cards = new();
    double _seconds;
    bool _done;
    float _t;
    const int Cols = 6;
    static readonly Vector2 Cell = new(186, 262);

    public ForgingScreen()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Theme = UiTheme.Theme;
    }

    public override void _Ready()
    {
        AddChild(new ShellShade(ShadeMode.Table));
        AddChild(new EmberField());

        var head = UiKit.VBox(2);
        head.Position = new Vector2(64, 40); head.Size = new Vector2(1116, 0);
        head.AddChild(UiKit.HBox(8, UiKit.Icon("ember", 16, UiTheme.Ember), UiKit.Caps(Loc.T("shell.forge.caption"))));
        head.AddChild(UiKit.Label(Loc.T("shell.forge.title"), TextStyle.H1));
        _premise = UiKit.Label("", TextStyle.Narration, UiTheme.TextDim);
        _premise.AddThemeFontOverride("font", UiTheme.NarrationItalic()); _premise.AddThemeFontSizeOverride("font_size", 18);
        _premise.CustomMinimumSize = new Vector2(1100, 0); _premise.ClipText = true; _premise.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        head.AddChild(_premise);
        AddChild(head);

        _rail = new ForgeStageRail { Position = new Vector2(70, 150), Size = new Vector2(1100, 46) };
        AddChild(_rail);

        _table = new Control { Position = new Vector2(64, 214), Size = new Vector2(Cell.X * Cols, Cell.Y * 2), MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_table);
        _slots = new ForgeTableSlots(Cols, 2, Cell, ForgeCard.CardSize);
        _slots.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _table.AddChild(_slots);

        _count = UiKit.Label("", TextStyle.Small, UiTheme.TextDim);
        var foot = UiKit.HBox(UiTheme.S3, UiKit.Icon("sealed", 18, UiTheme.BrassDim), _count);
        foot.Position = new Vector2(70, 214 + Cell.Y * 2 + 10);
        AddChild(foot);

        // right column: the quill log
        var side = new Frame(FrameStyle.Glass, 22, 18);
        side.SetAnchorsAndOffsetsPreset(LayoutPreset.RightWide);
        side.OffsetLeft = -388; side.OffsetRight = -48; side.OffsetTop = 44; side.OffsetBottom = -44;
        AddChild(side);
        var sv = UiKit.VBox(UiTheme.S3);
        side.AddChild(sv);
        sv.AddChild(UiKit.Header(Loc.T("shell.forge.log_title"), "quill"));
        sv.AddChild(new Divider());
        _log = UiKit.VBox(10);
        _log.SizeFlagsVertical = SizeFlags.ExpandFill;
        _log.Alignment = BoxContainer.AlignmentMode.End;
        var clip = new Control { ClipContents = true, SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        _log.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        clip.AddChild(_log);
        sv.AddChild(clip);
        sv.AddChild(new Divider(UiTheme.BrassDeep, false));
        _elapsed = UiKit.Label("0:00", TextStyle.Number, UiTheme.BrassBright);
        _elapsed.AddThemeFontSizeOverride("font_size", 30);
        var el = UiKit.VBox(0, UiKit.Caps(Loc.T("shell.forge.elapsed"), null, true), _elapsed);
        _cancel = UiKit.Button(Loc.T("shell.common.cancel"), ButtonStyle.Ghost, "close", AskCancel);
        _cancel.SizeFlagsVertical = SizeFlags.ShrinkEnd;
        sv.AddChild(UiKit.HBox(UiTheme.S3, el, UiKit.Spacer(), _cancel));
        sv.AddChild(UiKit.Label(Loc.T("shell.forge.patience"), TextStyle.Small, UiTheme.TextFaint, true));

        if (_vm != null) Fill();
    }

    public void SetModel(ForgeVm vm) { _vm = vm; if (IsNodeReady()) Fill(); }

    void Fill()
    {
        var vm = _vm!;
        foreach (var c in _cards) c.QueueFree();
        _cards.Clear();
        foreach (var c in _log.GetChildren()) { _log.RemoveChild(c); c.QueueFree(); }
        _premise.Text = vm.Premise;
        _seconds = vm.ElapsedSeconds;
        _rail.Set(vm.Stages, vm.CurrentStage);
        foreach (var card in vm.Cards) Deal(card, false);
        foreach (var l in vm.Lines) AddLine(l, false);
        UpdateCount();
        Shell.FocusSoon(_cancel);
    }

    /// <summary>Deal one more oracle card onto the table (face-up, or sealed when <c>vm.Sealed</c>).</summary>
    public void RevealCard(ForgeCardVm card)
    {
        Deal(card, true);
        UiServices.PlaySound(card.Sealed ? "forge.card_sealed" : "forge.card");
        UpdateCount();
    }

    void Deal(ForgeCardVm vm, bool animate)
    {
        int i = _cards.Count;
        if (i >= Cols * 2) return;
        var card = new ForgeCard(vm);
        uint h = (uint)(i * 2654435761u + 12345u);
        float rot = (((h >> 8) % 1000) / 1000f - 0.5f) * 0.075f;
        var jitter = new Vector2(((h >> 3) % 9) - 4f, ((h >> 12) % 9) - 4f);
        card.Home = new Vector2(i % Cols * Cell.X, i / Cols * Cell.Y) + (Cell - ForgeCard.CardSize) / 2f + jitter;
        card.Phase = i * 1.7f;
        card.Position = card.Home; card.Rotation = rot;
        _table.AddChild(card);
        _cards.Add(card);
        _slots.Used = _cards.Count;
        if (animate && !Motion.Reduced)
        {
            card.Modulate = card.Modulate with { A = 0 };
            card.Scale = new Vector2(1.25f, 1.25f);
            var from = card.Home + new Vector2(60, -90);
            card.Position = from; card.Rotation = rot + 0.35f;
            card.SetMeta("dealing", true);
            var tw = card.CreateTween().SetParallel();
            tw.TweenProperty(card, "position", card.Home, 0.55f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Quint);
            tw.TweenProperty(card, "rotation", rot, 0.55f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tw.TweenProperty(card, "scale", Vector2.One, 0.55f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
            tw.TweenProperty(card, "modulate:a", 1f, 0.3f);
            tw.Chain().TweenCallback(Callable.From(() => card.RemoveMeta("dealing")));
        }
    }

    /// <summary>Append a line to the quill log; older lines fade.</summary>
    public void AddProgressLine(string line) => AddLine(line, true);

    void AddLine(string line, bool animate)
    {
        var label = UiKit.Label(line, TextStyle.Narration, UiTheme.Text, true);
        label.AddThemeFontOverride("font", UiTheme.NarrationItalic()); label.AddThemeFontSizeOverride("font_size", 18);
        label.AddThemeConstantOverride("line_spacing", 0);
        var row = UiKit.HBox(8, UiKit.Icon("quill", 14, UiTheme.Brass), label);
        ((Control)row.GetChild(0)).SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _log.AddChild(row);
        while (_log.GetChildCount() > 14) { var old = _log.GetChild(0); _log.RemoveChild(old); old.QueueFree(); }
        int n = _log.GetChildCount();
        for (int i = 0; i < n; i++)
        {
            int age = n - 1 - i;
            ((Control)_log.GetChild(i)).Modulate = new Color(1, 1, 1, age == 0 ? 1f : Mathf.Max(0.22f, 0.72f - age * 0.07f));
        }
        if (animate) Motion.FadeIn(row, Motion.Slow);
    }

    public void SetStage(string stageId)
    {
        if (_vm == null) return;
        _vm = _vm with { CurrentStage = stageId };
        _rail.Set(_vm.Stages, stageId);
        UiServices.PlaySound("forge.stage");
    }

    /// <summary>Host-driven clock (otherwise the screen counts up by itself from the model's value).</summary>
    public void SetElapsed(int seconds) => _seconds = seconds;

    void UpdateCount()
    {
        int sealedCount = _cards.Count(c => c.Vm.Sealed);
        _count.Text = Loc.T("shell.forge.count", _cards.Count, Math.Max(_vm?.ExpectedCards ?? 12, _cards.Count), sealedCount);
    }

    /// <summary>The adventure is ready: show its title and hook over the table with a Begin button.</summary>
    public void Complete(string title, string hook)
    {
        _done = true;
        if (_vm != null) _rail.Set(_vm.Stages, "", true);
        _cancel.Visible = false;
        UiServices.PlaySound("forge.complete");
        var veil = new ColorRect { Color = UiTheme.Night0.A(0.9f), MouseFilter = MouseFilterEnum.Stop };
        veil.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(veil);
        var center = new CenterContainer();
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        veil.AddChild(center);
        var v = UiKit.VBox(UiTheme.S4);
        v.CustomMinimumSize = new Vector2(860, 0);
        center.AddChild(v);
        var cap = UiKit.Caps(Loc.T("shell.forge.ready")); cap.HorizontalAlignment = HorizontalAlignment.Center;
        var t = UiKit.Label(title, TextStyle.Display, null, true); t.HorizontalAlignment = HorizontalAlignment.Center;
        var div = new Divider(UiTheme.Brass) { CustomMinimumSize = new Vector2(420, 11), SizeFlagsHorizontal = SizeFlags.ShrinkCenter };
        var hk = UiKit.Label(hook, TextStyle.Narration, UiTheme.Text, true); hk.HorizontalAlignment = HorizontalAlignment.Center;
        hk.AddThemeFontSizeOverride("font_size", 23);
        var begin = UiKit.Button(Loc.T("shell.forge.begin"), ButtonStyle.Primary, "chevron_right", () => BeginRequested?.Invoke());
        begin.IconAlignment = HorizontalAlignment.Right;
        begin.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        begin.AddThemeFontSizeOverride("font_size", 17);
        begin.CustomMinimumSize = new Vector2(260, 52);
        var time = UiKit.Label(Loc.T("shell.forge.forged_in", FormatTime(_seconds)), TextStyle.Small, UiTheme.TextFaint); time.HorizontalAlignment = HorizontalAlignment.Center;
        v.AddChild(cap); v.AddChild(t); v.AddChild(div); v.AddChild(hk); v.AddChild(UiKit.Spacer(10, false)); v.AddChild(begin); v.AddChild(time);
        Motion.FadeIn(veil, 0.8f);
        Shell.FocusSoon(begin);
    }

    void AskCancel()
    {
        var dlg = new ModalDialog(Loc.T("shell.forge.cancel_title"), Loc.T("shell.forge.cancel_body"), "warning", FrameStyle.Glass, 500)
            .AddButton("stay", Loc.T("shell.forge.cancel_stay"), ButtonStyle.Primary, cancel: true)
            .AddButton("stop", Loc.T("shell.forge.cancel_stop"), ButtonStyle.Danger);
        dlg.Closed += id => { if (id == "stop") Cancelled?.Invoke(); else Shell.FocusSoon(_cancel); };
        AddChild(dlg);
    }

    static string FormatTime(double s) => $"{(int)s / 60}:{(int)s % 60:00}";

    public override void _Process(double delta)
    {
        if (!_done) _seconds += delta;
        _elapsed.Text = FormatTime(_seconds);
        if (Motion.Reduced) return;
        _t += (float)delta;
        foreach (var c in _cards)
        {
            if (c.HasMeta("dealing")) continue;
            c.Position = c.Home + new Vector2(0, Mathf.Sin(_t * 0.8f + c.Phase) * 2.2f);
        }
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (Shell.IsBack(e) && !_done) { GetViewport().SetInputAsHandled(); AskCancel(); }
    }
}

/// <summary>Faint dashed outlines where the next oracle cards will land.</summary>
public partial class ForgeTableSlots : Control
{
    readonly int _cols, _rows; readonly Vector2 _cell, _card;
    int _used;
    public int Used { get => _used; set { _used = value; QueueRedraw(); } }
    public ForgeTableSlots(int cols, int rows, Vector2 cell, Vector2 card) { _cols = cols; _rows = rows; _cell = cell; _card = card; MouseFilter = MouseFilterEnum.Ignore; }

    public override void _Draw()
    {
        for (int i = _used; i < _cols * _rows; i++)
        {
            var p = new Vector2(i % _cols * _cell.X, i / _cols * _cell.Y) + (_cell - _card) / 2f;
            var r = new Rect2(p, _card);
            var col = UiTheme.Brass.A(i == _used ? 0.34f : 0.13f);
            DrawDashedLine(r.Position, new Vector2(r.End.X, r.Position.Y), col, 1f, 6f);
            DrawDashedLine(new Vector2(r.End.X, r.Position.Y), r.End, col, 1f, 6f);
            DrawDashedLine(r.End, new Vector2(r.Position.X, r.End.Y), col, 1f, 6f);
            DrawDashedLine(new Vector2(r.Position.X, r.End.Y), r.Position, col, 1f, 6f);
            var c = r.GetCenter();
            DrawColoredPolygon(new[] { c + new Vector2(-5, 0), c + new Vector2(0, -5), c + new Vector2(5, 0), c + new Vector2(0, 5) }, col.A(col.A * 0.7f));
        }
    }
}
