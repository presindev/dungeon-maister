using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Godot;

namespace DmGame.World;

/// <summary>
/// Tactical overlays drawn on the ground of a <see cref="LevelView"/>: reachable cells, target cells / areas,
/// a path preview ribbon, the hovered cell, selection rings, and a fresnel rim highlight for hovered objects.
/// Pure presentation: callers pass cells and nodes; nothing here knows the rules.
/// </summary>
public partial class GridOverlay : Node3D
{
    public static readonly Color MoveColor = new(0.35f, 0.75f, 1f, 0.9f);
    public static readonly Color DashColor = new(1f, 0.8f, 0.3f, 0.9f);
    public static readonly Color TargetColor = new(1f, 0.32f, 0.22f, 0.95f);
    public static readonly Color AllyColor = new(0.4f, 1f, 0.55f, 0.95f);
    public static readonly Color HoverColor = new(1f, 0.95f, 0.8f, 0.9f);

    private LevelView _level = null!;
    private readonly Dictionary<string, MeshInstance3D> _layers = new();
    private readonly Dictionary<string, MeshInstance3D> _rings = new();
    private readonly Dictionary<ulong, List<GeometryInstance3D>> _highlighted = new();
    private readonly Dictionary<Color, ShaderMaterial> _rimCache = new();
    private const float Lift = 0.06f;

    public GridOverlay() { Name = "GridOverlay"; }

    public void Setup(LevelView level) { _level = level; ClearAll(); }

    private static ShaderMaterial Mat(int mode, Color tint, float fill = 0.16f, float edge = 0.9f, float energy = 1.6f, float dashed = 0f, int priority = 10)
    {
        var m = new ShaderMaterial { Shader = MaterialLibrary.Shader("overlay"), RenderPriority = priority };
        m.SetShaderParameter("mode", mode); m.SetShaderParameter("tint", tint); m.SetShaderParameter("fill", fill);
        m.SetShaderParameter("edge", edge); m.SetShaderParameter("energy", energy); m.SetShaderParameter("dashed", dashed);
        return m;
    }

    private MeshInstance3D Layer(string name)
    {
        if (_layers.TryGetValue(name, out var mi)) return mi;
        mi = new MeshInstance3D { Name = name, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = 1u << 3, GIMode = GeometryInstance3D.GIModeEnum.Disabled };
        AddChild(mi); _layers[name] = mi;
        return mi;
    }

    private float Y(float x, float z) => _level.StandHeight(x, z) + Lift;

    // ------------------------------------------------------------------ cells

    /// <summary>Generic cell-set layer: translucent fill with a bright border around the set. Empty set clears it.</summary>
    public void ShowCells(string layer, IEnumerable<GridPos> cells, Color color, float fill = 0.16f, float edge = 0.9f, int priority = 10)
    {
        var mi = Layer(layer);
        var set = new HashSet<GridPos>(cells);
        if (set.Count == 0) { mi.Mesh = null; return; }
        var b = new MeshBuilder { UseCustom = false };
        float S = LevelView.Cell; const int sub = 4;
        foreach (var c in set)
        {
            float mid = Y((c.X + 0.5f) * S, (c.Y + 0.5f) * S);   // to tell the slope of a cell from the edge of a cliff
            var edges = new Color(set.Contains(new GridPos(c.X, c.Y - 1)) ? 0 : 1, set.Contains(new GridPos(c.X + 1, c.Y)) ? 0 : 1,
                                  set.Contains(new GridPos(c.X, c.Y + 1)) ? 0 : 1, set.Contains(new GridPos(c.X - 1, c.Y)) ? 0 : 1);
            // subdivided so the overlay follows uneven terrain
            for (int j = 0; j < sub; j++)
                for (int i = 0; i < sub; i++)
                {
                    float u0 = (float)i / sub, u1 = (float)(i + 1) / sub, v0 = (float)j / sub, v1 = (float)(j + 1) / sub;
                    Vector3 P(float u, float v) { float x = (c.X + u) * S, z = (c.Y + v) * S; return new Vector3(x, Mathf.Min(Y(x, z), mid + 0.4f), z); }   // never up the face of a wall
                    bool Over(float u, float v) => Y((c.X + u) * S, (c.Y + v) * S) < mid - 0.45f;
                    if (Over(u0, v0) || Over(u1, v0) || Over(u1, v1) || Over(u0, v1)) continue;   // past the brink there is nothing to stand on
                    int a0 = b.AddRaw(P(u0, v0), Vector3.Up, edges, default, new Vector2(u0, v0));
                    int a1 = b.AddRaw(P(u1, v0), Vector3.Up, edges, default, new Vector2(u1, v0));
                    int a2 = b.AddRaw(P(u1, v1), Vector3.Up, edges, default, new Vector2(u1, v1));
                    int a3 = b.AddRaw(P(u0, v1), Vector3.Up, edges, default, new Vector2(u0, v1));
                    b.Tri(a0, a1, a2); b.Tri(a0, a2, a3);
                }
        }
        mi.Mesh = b.ToMesh(Mat(0, color, fill, edge, layer is "reach" or "dash" ? 1.05f : 1.6f, 0f, priority));
    }

    /// <summary>Cells the selected character can move to this turn (optionally a second ring reachable by dashing).</summary>
    public void ShowReachable(IEnumerable<GridPos> cells, IEnumerable<GridPos>? dashCells = null)
    {
        ShowCells("reach", cells, MoveColor, 0.05f, 0.5f, 10);
        ShowCells("dash", dashCells ?? Enumerable.Empty<GridPos>(), DashColor, 0.035f, 0.4f, 9);
    }
    public void ClearReachable() { ShowCells("reach", Enumerable.Empty<GridPos>(), MoveColor); ShowCells("dash", Enumerable.Empty<GridPos>(), DashColor); }

    /// <summary>Cells affected by the action being aimed (spell area, attack reach).</summary>
    public void ShowTargetArea(IEnumerable<GridPos> cells, Color? color = null) => ShowCells("target", cells, color ?? TargetColor, 0.22f, 1f, 12);
    public void ClearTargetArea() => ShowCells("target", Enumerable.Empty<GridPos>(), TargetColor);

    /// <summary>Outline of the cell under the cursor; null hides it.</summary>
    public void SetHoverCell(GridPos? cell, Color? color = null)
        => ShowCells("hover", cell.HasValue ? new[] { cell.Value } : System.Array.Empty<GridPos>(), color ?? HoverColor, 0.1f, 1f, 14);

    // ------------------------------------------------------------------ path

    /// <summary>Animated ribbon through the centres of <paramref name="path"/> (first cell = start). Fewer than two cells clears it.</summary>
    public void ShowPath(IReadOnlyList<GridPos> path, Color? color = null, bool dashed = false)
    {
        var mi = Layer("path");
        if (path == null || path.Count < 2) { mi.Mesh = null; return; }
        float S = LevelView.Cell;
        var pts = path.Select(c => new Vector2((c.X + 0.5f) * S, (c.Y + 0.5f) * S)).ToList();
        // Catmull-Rom smoothing so corners curve
        var smooth = new List<Vector2>();
        for (int i = 0; i < pts.Count - 1; i++)
        {
            var p0 = pts[Mathf.Max(i - 1, 0)]; var p1 = pts[i]; var p2 = pts[i + 1]; var p3 = pts[Mathf.Min(i + 2, pts.Count - 1)];
            for (int k = 0; k < 6; k++)
            {
                float t = k / 6f;
                smooth.Add(0.5f * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t));
            }
        }
        smooth.Add(pts[^1]);
        float total = 0; var dist = new float[smooth.Count];
        for (int i = 1; i < smooth.Count; i++) { total += smooth[i].DistanceTo(smooth[i - 1]); dist[i] = total; }
        float headLen = Mathf.Min(0.7f, total * 0.4f), bodyEnd = total - headLen;
        const float half = 0.2f;
        var b = new MeshBuilder { UseCustom = false };
        int prevL = -1, prevR = -1;
        Vector2 tipDir = Vector2.Up, tipBase = smooth[^1];
        for (int i = 0; i < smooth.Count; i++)
        {
            var dir = (smooth[Mathf.Min(i + 1, smooth.Count - 1)] - smooth[Mathf.Max(i - 1, 0)]).Normalized();
            if (dist[i] > bodyEnd)
            {
                // cut the body where the arrow head begins
                float over = dist[i] - bodyEnd; var p = smooth[i] - dir * over;
                tipBase = p; tipDir = dir;
                Emit(p, dir, bodyEnd);
                break;
            }
            Emit(smooth[i], dir, dist[i]);
            tipBase = smooth[i]; tipDir = dir;
        }
        void Emit(Vector2 p, Vector2 dir, float d)
        {
            var nrm = new Vector2(-dir.Y, dir.X) * half;
            Vector2 l = p + nrm, r = p - nrm;
            int il = AddV(l, new Vector2(d, 0)), ir = AddV(r, new Vector2(d, 1));
            if (prevL >= 0) { b.Tri(prevL, il, ir); b.Tri(prevL, ir, prevR); }
            prevL = il; prevR = ir;
        }
        int AddV(Vector2 p, Vector2 uv)
        {
            int idx = b.AddRaw(new Vector3(p.X, Y(p.X, p.Y) + 0.02f, p.Y), Vector3.Up, Colors.White, default, uv);
            return idx;
        }
        // arrow head: solid triangle (UV.y = 0.5 centre so it reads as "core")
        {
            var n2 = new Vector2(-tipDir.Y, tipDir.X) * (half * 2.3f);
            var tip = tipBase + tipDir * headLen;
            int a = AddV(tipBase + n2, new Vector2(bodyEnd - 0.5f, 0.2f)), c = AddV(tipBase - n2, new Vector2(bodyEnd - 0.5f, 0.8f)), t = AddV(tip, new Vector2(bodyEnd - 0.5f, 0.5f));
            b.Tri(a, t, c);
        }
        var mat = Mat(1, color ?? MoveColor, 0f, 0f, 2.2f, dashed ? 1f : 0f, 16);
        var mesh = b.ToMesh(mat);
        mi.Mesh = mesh;
        // UV2.x = total length for the tail fade
        mat.SetShaderParameter("total_length", total);
    }
    public void ClearPath() => Layer("path").Mesh = null;

    // ------------------------------------------------------------------ rings

    /// <summary>Selection / target ring that follows a node (or stays at a point if node is null). Radius in metres.</summary>
    public void SetRing(string id, Node3D? follow, Vector3 position, float radius = 0.85f, Color? color = null)
    {
        if (!_rings.TryGetValue(id, out var mi))
        {
            mi = new MeshInstance3D { Name = "Ring_" + id, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Layers = 1u << 3 };
            AddChild(mi); _rings[id] = mi;
        }
        mi.Mesh = new PlaneMesh { Size = Vector2.One * radius * 2f };
        mi.MaterialOverride = Mat(2, color ?? AllyColor, 0.12f, 1f, 2.0f, 0f, 15);
        mi.SetMeta("follow", follow != null ? follow.GetPath() : new NodePath());
        mi.GlobalPosition = Snap(follow?.GlobalPosition ?? position);
    }
    public void ClearRing(string id) { if (_rings.Remove(id, out var mi)) mi.QueueFree(); }

    private Vector3 Snap(Vector3 p) => new(p.X, Y(p.X, p.Z) + 0.01f, p.Z);

    public override void _Process(double delta)
    {
        foreach (var mi in _rings.Values)
        {
            var path = mi.GetMeta("follow", new NodePath()).AsNodePath();
            if (!path.IsEmpty && GetNodeOrNull<Node3D>(path) is { } n) mi.GlobalPosition = Snap(n.GlobalPosition);
        }
    }

    // ------------------------------------------------------------------ rim highlight

    /// <summary>Adds or removes a fresnel rim highlight on every mesh under <paramref name="node"/> (hover / selection outline).</summary>
    public void SetHighlight(Node3D? node, bool on, Color? color = null)
    {
        if (node == null || !IsInstanceValid(node)) return;
        ulong id = node.GetInstanceId();
        if (_highlighted.Remove(id, out var old))
            foreach (var g in old) if (IsInstanceValid(g)) g.MaterialOverlay = null;
        if (!on) return;
        var col = color ?? new Color(1f, 0.86f, 0.5f);
        if (!_rimCache.TryGetValue(col, out var mat))
        {
            mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("rim") };
            mat.SetShaderParameter("color", col);
            _rimCache[col] = mat;
        }
        var list = new List<GeometryInstance3D>();
        void Walk(Node n)
        {
            if (n is MeshInstance3D g) { g.MaterialOverlay = mat; list.Add(g); }
            foreach (var c in n.GetChildren()) Walk(c);
        }
        Walk(node);
        _highlighted[id] = list;
    }

    public void ClearHighlights()
    {
        foreach (var l in _highlighted.Values) foreach (var g in l) if (IsInstanceValid(g)) g.MaterialOverlay = null;
        _highlighted.Clear();
    }

    public void ClearAll()
    {
        foreach (var mi in _layers.Values) mi.Mesh = null;
        foreach (var mi in _rings.Values) mi.QueueFree();
        _rings.Clear();
        ClearHighlights();
    }
}
