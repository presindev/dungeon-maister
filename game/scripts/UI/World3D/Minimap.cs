using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>
/// Draws a <see cref="MinimapVm"/>: explored cells by terrain (dim when remembered, bright when in sight), markers
/// and the camera footprint. Either fits the whole map (<see cref="FitAll"/>) or shows a window of
/// <see cref="CellPx"/>-pixel cells centred on the model's centre. Raises <see cref="CellClicked"/>.
/// </summary>
public partial class MapCanvas : Control
{
    public event Action<int, int>? CellClicked;
    MinimapVm? _vm;
    public bool FitAll { get; set; }
    public float CellPx { get; set; } = 7f;
    public bool ShowLabels { get; set; }
    public float MarkerScale { get; set; } = 1f;

    static readonly Color[] TerrainColors =
    {
        new("#55617a"), // floor
        new("#1b2231"), // wall
        new("#2f5f86"), // water
        new("#4c5b48"), // rough
        new("#7d6f52"), // road
        new("#7397ad"), // ice
        new("#6b5238"), // wood
    };

    public MapCanvas() { MouseFilter = MouseFilterEnum.Stop; TextureFilter = TextureFilterEnum.LinearWithMipmaps; ClipContents = true; }

    public void SetModel(MinimapVm vm) { _vm = vm; QueueRedraw(); }

    (Vector2 origin, float s) Xf()
    {
        if (_vm == null) return (Vector2.Zero, 1);
        if (FitAll)
        {
            // fit what has been explored (plus a margin), not the whole grid: the unknown is not shown as empty paper
            int minX = _vm.Width, minY = _vm.Height, maxX = -1, maxY = -1;
            for (int y = 0; y < _vm.Height; y++)
            for (int x = 0; x < _vm.Width; x++)
                if (_vm.Sight[y * _vm.Width + x] != 0) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
            if (maxX < 0) { minX = 0; minY = 0; maxX = _vm.Width - 1; maxY = _vm.Height - 1; }
            const int pad = 3;
            minX = Math.Max(0, minX - pad); minY = Math.Max(0, minY - pad); maxX = Math.Min(_vm.Width - 1, maxX + pad); maxY = Math.Min(_vm.Height - 1, maxY + pad);
            float bw = maxX - minX + 1, bh = maxY - minY + 1;
            float s = Mathf.Min(Size.X / bw, Size.Y / bh);
            return ((Size - new Vector2(bw, bh) * s) / 2f - new Vector2(minX, minY) * s, s);
        }
        return (Size / 2f - new Vector2(_vm.CenterX, _vm.CenterY) * CellPx, CellPx);
    }

    public static Color TerrainColor(CellTerrain t, bool visible)
    {
        var c = TerrainColors[Mathf.Clamp((int)t, 0, TerrainColors.Length - 1)];
        return visible ? c.Lightened(0.06f) : c.Darkened(0.38f).Lerp(UiTheme.Night3, 0.3f);
    }

    public override void _Draw()
    {
        if (_vm == null) return;
        var (o, s) = Xf();
        int w = _vm.Width, h = _vm.Height;
        int y0 = Mathf.Max(0, Mathf.FloorToInt(-o.Y / s)), y1 = Mathf.Min(h, Mathf.CeilToInt((Size.Y - o.Y) / s));
        int x0 = Mathf.Max(0, Mathf.FloorToInt(-o.X / s)), x1 = Mathf.Min(w, Mathf.CeilToInt((Size.X - o.X) / s));
        for (int y = y0; y < y1; y++)
        {
            int run = x0;
            while (run < x1)
            {
                int i = y * w + run;
                byte sight = _vm.Sight[i], terr = _vm.Terrain[i];
                int end = run + 1;
                while (end < x1 && _vm.Sight[y * w + end] == sight && _vm.Terrain[y * w + end] == terr) end++;
                if (sight != (byte)CellSight.Unexplored)
                    DrawRect(new Rect2(o.X + run * s, o.Y + y * s, (end - run) * s + 0.5f, s + 0.5f), TerrainColor((CellTerrain)terr, sight == (byte)CellSight.Visible));
                run = end;
            }
        }
        // a soft edge where walls meet floor, only when cells are large enough to read it
        if (s >= 5f)
        {
            var edge = Colors.Black.A(0.28f);
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                int i = y * w + x;
                if (_vm.Sight[i] == 0 || _vm.Terrain[i] != (byte)CellTerrain.Wall) continue;
                if (y + 1 < h && _vm.Terrain[i + w] != (byte)CellTerrain.Wall && _vm.Sight[i + w] != 0) DrawRect(new Rect2(o.X + x * s, o.Y + (y + 1) * s, s, Mathf.Max(1, s * 0.22f)), edge);
            }
        }
        // a charted outline where the known meets the unknown
        if (s >= 4f)
        {
            var ink = UiTheme.BrassDim.A(0.55f);
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                if (_vm.Sight[y * w + x] == 0) continue;
                float px = o.X + x * s, py = o.Y + y * s;
                if (x == 0 || _vm.Sight[y * w + x - 1] == 0) DrawRect(new Rect2(px - 1, py, 1, s + 0.5f), ink);
                if (x == w - 1 || _vm.Sight[y * w + x + 1] == 0) DrawRect(new Rect2(px + s, py, 1, s + 0.5f), ink);
                if (y == 0 || _vm.Sight[(y - 1) * w + x] == 0) DrawRect(new Rect2(px, py - 1, s + 0.5f, 1), ink);
                if (y == h - 1 || _vm.Sight[(y + 1) * w + x] == 0) DrawRect(new Rect2(px, py + s, s + 0.5f, 1), ink);
            }
        }
        // camera footprint
        if (_vm.View.Count >= 8)
        {
            var pts = new Vector2[5];
            for (int k = 0; k < 4; k++) pts[k] = o + new Vector2(_vm.View[k * 2], _vm.View[k * 2 + 1]) * s;
            pts[4] = pts[0];
            DrawColoredPolygon(new[] { pts[0], pts[1], pts[2], pts[3] }, Colors.White.A(0.05f));
            DrawPolyline(pts, UiTheme.Text.A(0.55f), 1.2f, true);
        }
        var taken = new List<Rect2>();
        // markers: quiet ones first, the protagonist last
        foreach (var pass in new[] { 0, 1, 2 })
            foreach (var m in _vm.Markers)
            {
                int rank = m.Kind switch { MarkerKind.Protagonist => 2, MarkerKind.Party or MarkerKind.Hostile => 1, _ => 0 };
                if (rank != pass) continue;
                var p = o + new Vector2(m.X + 0.5f, m.Y + 0.5f) * s;
                DrawMarker(this, m.Kind, p, MarkerScale);
                if (ShowLabels && m.Label != "")
                {
                    var f = UiTheme.Display(700, 1);
                    string t = m.Label.ToUpperInvariant();
                    var ts = f.GetStringSize(t, HorizontalAlignment.Left, -1, 10);
                    float off = 11 * MarkerScale;
                    // try right, left, below, above; skip the label if every side collides
                    foreach (var lp in new[] { p + new Vector2(off, 4), p + new Vector2(-off - ts.X, 4), p + new Vector2(-ts.X / 2, off + 9), p + new Vector2(-ts.X / 2, -off) })
                    {
                        var r = new Rect2(lp.X - 3, lp.Y - 11, ts.X + 6, 15);
                        if (r.Position.X < 0 || r.End.X > Size.X || r.Position.Y < 0 || r.End.Y > Size.Y) continue;
                        bool hit = false;
                        foreach (var o2 in taken) if (o2.Intersects(r)) { hit = true; break; }
                        if (hit) continue;
                        taken.Add(r);
                        DrawStringOutline(f, lp, t, HorizontalAlignment.Left, -1, 10, 5, Colors.Black.A(0.85f));
                        DrawString(f, lp, t, HorizontalAlignment.Left, -1, 10, m.Kind == MarkerKind.Hostile ? new Color("#f0b3ab") : m.Kind == MarkerKind.Exit ? new Color("#b9d6f0") : UiTheme.Text);
                        break;
                    }
                }
            }
    }

    /// <summary>Shared marker glyphs (also used by the legend).</summary>
    public static void DrawMarker(CanvasItem ci, MarkerKind kind, Vector2 p, float k = 1f)
    {
        switch (kind)
        {
            case MarkerKind.Protagonist:
                ci.DrawCircle(p, 6.5f * k, Colors.Black.A(0.7f), true, -1, true);
                ci.DrawCircle(p, 4.5f * k, UiTheme.BrassBright, true, -1, true);
                ci.DrawArc(p, 8.5f * k, 0, Mathf.Tau, 28, UiTheme.BrassBright.A(0.8f), 1.2f, true);
                break;
            case MarkerKind.Party:
                ci.DrawCircle(p, 5f * k, Colors.Black.A(0.7f), true, -1, true);
                ci.DrawCircle(p, 3.5f * k, UiTheme.Brass, true, -1, true);
                break;
            case MarkerKind.Npc:
                ci.DrawCircle(p, 4.5f * k, Colors.Black.A(0.7f), true, -1, true);
                ci.DrawCircle(p, 3f * k, UiTheme.Verdigris, true, -1, true);
                break;
            case MarkerKind.Hostile:
            {
                float r = 5f * k;
                ci.DrawColoredPolygon(new[] { p + new Vector2(-r - 1.5f, 0), p + new Vector2(0, -r - 1.5f), p + new Vector2(r + 1.5f, 0), p + new Vector2(0, r + 1.5f) }, Colors.Black.A(0.7f));
                ci.DrawColoredPolygon(new[] { p + new Vector2(-r, 0), p + new Vector2(0, -r), p + new Vector2(r, 0), p + new Vector2(0, r) }, new Color("#d8554a"));
                break;
            }
            case MarkerKind.Door:
                ci.DrawRect(new Rect2(p - new Vector2(4, 4) * k, new Vector2(8, 8) * k), Colors.Black.A(0.7f));
                ci.DrawRect(new Rect2(p - new Vector2(2.5f, 2.5f) * k, new Vector2(5, 5) * k), UiTheme.Brass);
                break;
            case MarkerKind.Exit:
            {
                float r = 5.5f * k;
                var col = UiTheme.Azure;
                ci.DrawPolyline(new[] { p + new Vector2(-r, r * 0.55f), p + new Vector2(0, -r * 0.55f), p + new Vector2(r, r * 0.55f) }, Colors.Black.A(0.7f), 4.5f, true);
                ci.DrawPolyline(new[] { p + new Vector2(-r, r * 0.55f), p + new Vector2(0, -r * 0.55f), p + new Vector2(r, r * 0.55f) }, col, 2.2f, true);
                break;
            }
            case MarkerKind.Poi:
            {
                float r = 7f * k, q = r * 0.3f;
                var star = new[] { p + new Vector2(0, -r), p + new Vector2(q, -q), p + new Vector2(r, 0), p + new Vector2(q, q), p + new Vector2(0, r), p + new Vector2(-q, q), p + new Vector2(-r, 0), p + new Vector2(-q, -q) };
                ci.DrawCircle(p, r * 0.75f, Colors.Black.A(0.6f), true, -1, true);
                ci.DrawColoredPolygon(star, UiTheme.Crit);
                break;
            }
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (_vm == null || e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb) return;
        var (o, s) = Xf();
        int x = Mathf.FloorToInt((mb.Position.X - o.X) / s), y = Mathf.FloorToInt((mb.Position.Y - o.Y) / s);
        if (x < 0 || y < 0 || x >= _vm.Width || y >= _vm.Height) return;
        AcceptEvent();
        CellClicked?.Invoke(x, y);
    }
}

/// <summary>
/// The HUD minimap: a round, brass-ringed window on the explored map around the party, with the location name
/// beneath and a button (or the M key, handled by the host) to open the overview. 200×228.
/// </summary>
public partial class Minimap : Control
{
    public event Action<int, int>? CellClicked;
    public event Action? ExpandRequested;

    readonly MapCanvas _canvas;
    readonly Label _name;
    readonly MinimapMask _mask;
    const float D = 196;

    public Minimap()
    {
        CustomMinimumSize = new Vector2(200, 228);
        Size = CustomMinimumSize;
        MouseFilter = MouseFilterEnum.Ignore;
        Theme = UiTheme.Theme;
        _mask = new MinimapMask { Position = new Vector2(2, 2), Size = new Vector2(D, D), ClipChildren = ClipChildrenMode.AndDraw, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(_mask);
        _canvas = new MapCanvas { Size = new Vector2(D, D), CellPx = 8f };
        _canvas.CellClicked += (x, y) => CellClicked?.Invoke(x, y);
        _mask.AddChild(_canvas);
        AddChild(new MinimapRing { Position = new Vector2(2, 2), Size = new Vector2(D, D), MouseFilter = MouseFilterEnum.Ignore });
        var expand = UiKit.IconButton("expand", 30, ButtonStyle.Normal, () => ExpandRequested?.Invoke(), new Tip(Loc.T("world.map.expand"), "", "M"));
        foreach (var st in new[] { "normal", "hover", "pressed" })
        {
            var sb = UiTheme.Box(st == "normal" ? UiTheme.Night1 : UiTheme.Night3, st == "normal" ? UiTheme.Brass : UiTheme.BrassBright, 1, 15, 4, 4);
            expand.AddThemeStyleboxOverride(st, sb);
        }
        expand.Position = new Vector2(D - 34, D - 34);
        AddChild(expand);
        _name = UiKit.Label("", TextStyle.Caps, UiTheme.Text);
        _name.HorizontalAlignment = HorizontalAlignment.Center;
        _name.AddThemeFontSizeOverride("font_size", 11);
        _name.AddThemeColorOverride("font_outline_color", Colors.Black.A(0.8f));
        _name.AddThemeConstantOverride("outline_size", 5);
        _name.Position = new Vector2(0, D + 8); _name.Size = new Vector2(200, 18);
        _name.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        AddChild(_name);
    }

    public void SetModel(MinimapVm vm)
    {
        _canvas.SetModel(vm);
        _name.Text = vm.LocationName.ToUpperInvariant();
    }

    /// <summary>Pixels per cell (zoom). Default 8.</summary>
    public float Zoom { get => _canvas.CellPx; set { _canvas.CellPx = value; _canvas.QueueRedraw(); } }
}

public partial class MinimapMask : Control
{
    public override void _Draw()
    {
        float r = Mathf.Min(Size.X, Size.Y) / 2f;
        DrawCircle(Size / 2f, r - 1, new Color("#0b0f17"), true, -1, true);
    }
}

public partial class MinimapRing : Control
{
    public override void _Draw()
    {
        var c = Size / 2f;
        float r = Mathf.Min(Size.X, Size.Y) / 2f - 1.5f;
        // inner vignette, then the ring
        for (int i = 0; i < 6; i++) DrawArc(c, r - 2 - i * 2.5f, 0, Mathf.Tau, 96, Colors.Black.A(0.28f - i * 0.045f), 3f, true);
        DrawArc(c, r, 0, Mathf.Tau, 96, UiTheme.BrassDeep, 5f, true);
        DrawArc(c, r, 0, Mathf.Tau, 96, UiTheme.Brass, 2f, true);
        DrawArc(c, r - 4, 0, Mathf.Tau, 96, UiTheme.BrassDim.A(0.6f), 1f, true);
        for (int i = 0; i < 4; i++)
        {
            float a = -Mathf.Pi / 2 + i * Mathf.Pi / 2;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var n = new Vector2(-d.Y, d.X);
            var p = c + d * r;
            if (i == 0)
            {
                // north pointer
                DrawColoredPolygon(new[] { p - d * 9, p + n * 5 + d * 2, p + d * 5, p - n * 5 + d * 2 }, UiTheme.BrassBright);
                DrawPolyline(new[] { p - d * 9, p + n * 5 + d * 2, p + d * 5, p - n * 5 + d * 2, p - d * 9 }, UiTheme.BrassDeep, 1f, true);
            }
            else DrawColoredPolygon(new[] { p - d * 4, p + n * 3, p + d * 4, p - n * 3 }, UiTheme.Brass);
        }
    }
}

/// <summary>
/// The expanded overview map (about 720×560): whole explored area, labelled points of interest, a legend and the
/// share explored. Esc or the close button raises <see cref="Closed"/>.
/// </summary>
public partial class MapOverview : Control
{
    public event Action<int, int>? CellClicked;
    public event Action? Closed;

    readonly MapCanvas _canvas;
    readonly Label _name, _sub, _explored;

    public MapOverview()
    {
        CustomMinimumSize = new Vector2(720, 560);
        Size = CustomMinimumSize;
        MouseFilter = MouseFilterEnum.Stop;
        var frame = new Frame(FrameStyle.Glass, 20, 16);
        frame.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(frame);
        var v = UiKit.VBox(UiTheme.S3);
        frame.AddChild(v);
        _name = UiKit.Label("", TextStyle.H3, UiTheme.BrassBright);
        _sub = UiKit.Label("", TextStyle.Dim);
        _sub.AddThemeFontOverride("font", UiTheme.BodyItalic());
        _explored = UiKit.Label("", TextStyle.CapsDim);
        var close = UiKit.IconButton("close", 30, ButtonStyle.Ghost, Close, new Tip(Loc.T("world.map.close"), "", "Esc"));
        v.AddChild(UiKit.HBox(UiTheme.S3, UiKit.Icon("map", 20, UiTheme.Brass), _name, _sub, UiKit.Spacer(), _explored, UiKit.Key("Esc"), close));
        v.AddChild(new Divider());
        var well = new Frame(FrameStyle.Inset, 8, 8).Expand(true, true);
        well.AddThemeStyleboxOverride("panel", UiTheme.Box(new Color("#0b0f17"), UiTheme.BrassDeep, 1, 3, 10, 10));
        _canvas = new MapCanvas { FitAll = true, ShowLabels = true, MarkerScale = 1.15f };
        _canvas.CellClicked += (x, y) => CellClicked?.Invoke(x, y);
        well.AddChild(_canvas);
        v.AddChild(well);
        var legend = UiKit.HBox(18);
        legend.Alignment = BoxContainer.AlignmentMode.Center;
        foreach (var (kind, key) in new[] { (MarkerKind.Protagonist, "you"), (MarkerKind.Party, "party"), (MarkerKind.Npc, "npc"), (MarkerKind.Hostile, "hostile"), (MarkerKind.Door, "door"), (MarkerKind.Exit, "exit"), (MarkerKind.Poi, "poi") })
        {
            var l = UiKit.Label(Loc.T("world.map.legend." + key), TextStyle.Small);
            legend.AddChild(UiKit.HBox(6, new LegendSwatch(kind), l));
        }
        legend.AddChild(UiKit.HBox(6, new LegendSwatch(null), UiKit.Label(Loc.T("world.map.legend.view"), TextStyle.Small)));
        v.AddChild(legend);
    }

    public void SetModel(MinimapVm vm)
    {
        _canvas.SetModel(vm);
        _name.Text = vm.LocationName.ToUpperInvariant();
        _sub.Text = vm.Subtitle;
        int seen = 0, walk = 0;
        for (int i = 0; i < vm.Sight.Length; i++)
        {
            if (vm.Terrain[i] == (byte)CellTerrain.Wall) continue;
            walk++;
            if (vm.Sight[i] != 0) seen++;
        }
        _explored.Text = Loc.T("world.map.explored", walk == 0 ? 0 : seen * 100 / walk).ToUpperInvariant();
    }

    public void Close()
    {
        Motion.FadeOut(this, Motion.Fast);
        Closed?.Invoke();
    }

    public override void _Input(InputEvent e)
    {
        if (!IsVisibleInTree() || e is not InputEventKey { Pressed: true, Keycode: Key.Escape }) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        GetViewport().SetInputAsHandled();
        Close();
    }
}

public partial class LegendSwatch : Control
{
    readonly MarkerKind? _kind;
    public LegendSwatch(MarkerKind? kind) { _kind = kind; CustomMinimumSize = new Vector2(20, 20); MouseFilter = MouseFilterEnum.Ignore; SizeFlagsVertical = SizeFlags.ShrinkCenter; }
    public override void _Draw()
    {
        if (_kind is { } k) MapCanvas.DrawMarker(this, k, Size / 2f, 1f);
        else DrawRect(new Rect2(2, 5, 16, 10), UiTheme.Text.A(0.55f), false, 1.2f);
    }
}
