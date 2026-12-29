using System;
using System.Collections.Generic;
using System.Linq;
using DmGame.Render;
using Godot;

namespace DmGame.World;

/// <summary>
/// Solid stand-ins that throw the shadows of trees. Leaves are alpha-tested cards, and drawing a wood of them into the
/// sun's shadow maps cost more than everything else in the frame. The stand-in is the same trunk and the same cards,
/// each card shrunk towards its middle by about what its transparent rim takes away.
/// </summary>
public sealed partial class LevelBuilder
{
    private static readonly Dictionary<ulong, ArrayMesh?> TreeShadowCache = new();
    private const float LeafShrink = 0.74f;

    /// <summary>The stand-in for a mesh whose surfaces already carry their level materials; null when it has no leaf or bark surface.</summary>
    internal static ArrayMesh? TreeShadowMesh(Mesh mesh, Func<int, Material?> materialOf, float height)
    {
        ulong key = mesh.GetInstanceId();
        if (TreeShadowCache.TryGetValue(key, out var done)) return done;
        var verts = new List<Vector3>(); var uvs = new List<Vector2>(); var idx = new List<int>();
        bool any = false; int cards = 0;
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arr = mesh.SurfaceGetArrays(s);
            var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var ix = arr[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (v.Length == 0) continue;
            if (ix.Length == 0) ix = Enumerable.Range(0, v.Length).ToArray();
            string? shader = (materialOf(s) as ShaderMaterial)?.Shader?.ResourcePath;
            bool leaf = shader?.EndsWith("foliage.gdshader", StringComparison.Ordinal) == true;
            any |= leaf || shader?.EndsWith("trunk.gdshader", StringComparison.Ordinal) == true;
            if (leaf) { v = ShrinkCards(v, ix, out int n); cards += n; }
            int first = verts.Count;
            verts.AddRange(v);
            uvs.AddRange(Enumerable.Repeat(new Vector2(leaf ? 1f : 0f, 0f), v.Length));
            idx.AddRange(ix.Select(i => i + first));
        }
        if (!any || idx.Count == 0) return TreeShadowCache[key] = null;
        var a = new Godot.Collections.Array(); a.Resize((int)Mesh.ArrayType.Max);
        a[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        a[(int)Mesh.ArrayType.TexUV] = uvs.ToArray();
        a[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var m = new ArrayMesh();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, a);
        var mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("tree_shadow") };
        mat.SetShaderParameter("sway_scale", 1f / Mathf.Max(height, 0.3f));
        m.SurfaceSetMaterial(0, mat);
        if (OS.GetEnvironment("DM_LAB_STATS") == "1") GD.Print($"tree shadow: {idx.Count / 3} tris, {cards} leaf cards");
        return TreeShadowCache[key] = m;
    }

    /// <summary>Pulls each connected piece of leaf towards its middle. A piece as large as a crown keeps its shape.</summary>
    private static Vector3[] ShrinkCards(Vector3[] v, int[] ix, out int pieces)
    {
        var parent = Enumerable.Range(0, v.Length).ToArray();
        int Root(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
        for (int t = 0; t + 2 < ix.Length; t += 3) { parent[Root(ix[t + 1])] = Root(ix[t]); parent[Root(ix[t + 2])] = Root(ix[t]); }
        var box = new Dictionary<int, (Vector3 Sum, int N, Vector3 Min, Vector3 Max)>();
        Vector3 lo = v[0], hi = v[0];
        for (int i = 0; i < v.Length; i++)
        {
            int r = Root(i);
            var b = box.TryGetValue(r, out var e) ? e : (Sum: Vector3.Zero, N: 0, Min: v[i], Max: v[i]);
            box[r] = (b.Sum + v[i], b.N + 1, b.Min.Min(v[i]), b.Max.Max(v[i]));
            lo = lo.Min(v[i]); hi = hi.Max(v[i]);
        }
        float crown = (hi - lo).Length();
        var o = new Vector3[v.Length];
        for (int i = 0; i < v.Length; i++)
        {
            var b = box[Root(i)];
            var mid = b.Sum / b.N;
            o[i] = (b.Max - b.Min).Length() > crown * 0.6f ? v[i] : mid + (v[i] - mid) * LeafShrink;
        }
        pieces = box.Count;
        return o;
    }
}
