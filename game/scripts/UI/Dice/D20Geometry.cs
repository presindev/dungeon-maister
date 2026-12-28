using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.UI;

/// <summary>
/// The d20 as geometry: a unit-circumradius icosahedron with bevelled edges, a numeral layout whose opposite
/// faces sum to 21, per-face frames (normal + "up" of the numeral) and the mesh with UVs into the numeral atlas.
/// Everything is computed once and shared by every die.
/// </summary>
public static class D20Geometry
{
    public const float CircumRadius = 1f;
    /// <summary>Distance from the centre to a face: the height of a die resting on the table.</summary>
    public const float InRadius = 0.7946545f;
    public const int AtlasCols = 5, AtlasRows = 4;

    /// <summary>Outward unit normal of the face showing number n (index n-1).</summary>
    public static readonly Vector3[] FaceNormal = new Vector3[20];
    /// <summary>In-plane unit vector pointing to the top of the numeral on face n (index n-1).</summary>
    public static readonly Vector3[] FaceUp = new Vector3[20];

    static ArrayMesh? _mesh;
    static readonly Vector3[] Verts = new Vector3[12];
    static readonly int[][] Faces = new int[20][];
    static readonly int[] NumberOfFace = new int[20];

    static D20Geometry()
    {
        float phi = (1 + Mathf.Sqrt(5)) / 2f;
        int vi = 0;
        foreach (float a in new[] { -1f, 1f })
        foreach (float b in new[] { -phi, phi })
        {
            Verts[vi++] = new Vector3(0, a, b).Normalized();
            Verts[vi++] = new Vector3(a, b, 0).Normalized();
            Verts[vi++] = new Vector3(b, 0, a).Normalized();
        }
        float edge = 2f / Mathf.Sqrt(1 + phi * phi);
        bool Adj(int i, int j) => Mathf.Abs(Verts[i].DistanceTo(Verts[j]) - edge) < 0.01f;
        int fi = 0;
        for (int i = 0; i < 12; i++)
        for (int j = i + 1; j < 12; j++)
        for (int k = j + 1; k < 12; k++)
            if (Adj(i, j) && Adj(j, k) && Adj(i, k)) Faces[fi++] = new[] { i, j, k };

        Vector3 Center(int f) => (Verts[Faces[f][0]] + Verts[Faces[f][1]] + Verts[Faces[f][2]]) / 3f;
        int Opposite(int f)
        {
            for (int g = 0; g < 20; g++) if (Center(g).DistanceTo(-Center(f)) < 0.01f) return g;
            throw new InvalidOperationException("no opposite face");
        }
        bool Neighbours(int f, int g)
        {
            int shared = 0;
            foreach (int a in Faces[f]) foreach (int b in Faces[g]) if (a == b) shared++;
            return shared == 2;
        }

        // Numbering: opposite faces sum to 21; 20 is ringed by 2, 8, 14 (so 1 by 19, 13, 7), as on a common d20.
        int top = 0;
        for (int f = 1; f < 20; f++) if (Center(f).Y > Center(top).Y + 0.001f) top = f;
        NumberOfFace[top] = 20; NumberOfFace[Opposite(top)] = 1;
        var ring = new Queue<int>(new[] { 2, 8, 14 });
        for (int f = 0; f < 20; f++)
            if (NumberOfFace[f] == 0 && Neighbours(f, top)) { int n = ring.Dequeue(); NumberOfFace[f] = n; NumberOfFace[Opposite(f)] = 21 - n; }
        var rest = new Queue<int>(new[] { 3, 17, 5, 15, 9, 11 });
        for (int f = 0; f < 20; f++)
            if (NumberOfFace[f] == 0) { int n = rest.Dequeue(); NumberOfFace[f] = n; NumberOfFace[Opposite(f)] = 21 - n; }

        for (int f = 0; f < 20; f++)
        {
            var c = Center(f);
            int n = NumberOfFace[f] - 1;
            FaceNormal[n] = c.Normalized();
            FaceUp[n] = (Verts[Faces[f][0]] - c).Normalized();
        }
    }

    /// <summary>
    /// Rotation that brings face <paramref name="number"/> to the top (+Y) with its numeral upright for a camera
    /// looking down from +Z, then turned by <paramref name="yaw"/> radians about the vertical for a natural rest.
    /// </summary>
    public static Quaternion RestOrientation(int number, float yaw = 0)
    {
        number = Mathf.Clamp(number, 1, 20);
        var n = FaceNormal[number - 1];
        var u = FaceUp[number - 1];
        var s = u.Cross(n);
        // (s, n, u) → (X, Y, −Z)
        var from = new Basis(s, n, u);
        var to = new Basis(Vector3.Right, Vector3.Up, Vector3.Forward);
        var q = (to * from.Inverse()).GetRotationQuaternion();
        return new Quaternion(Vector3.Up, yaw) * q;
    }

    /// <summary>
    /// The bevelled die mesh. UV = position inside the numeral's atlas cell (may leave 0..1 near the corners),
    /// UV2 = atlas cell (column, row), or (−1, −1) on bevels; COLOR.r = a per-face facet value for gem shading.
    /// </summary>
    public static ArrayMesh Mesh
    {
        get
        {
            if (_mesh != null) return _mesh;
            const float shrink = 0.86f;
            var pos = new List<Vector3>(); var nor = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var col = new List<Color>();
            var idx = new List<int>();
            // shrunk corner of face f at original vertex v
            var corner = new Dictionary<(int f, int v), Vector3>();
            var rng = new RandomNumberGenerator { Seed = 20 };
            var none = new Vector2(-1, -1);

            void Tri(int a, int b, int c)
            {
                // front faces are clockwise in Godot: make the geometric normal point outward
                var gn = (pos[b] - pos[a]).Cross(pos[c] - pos[a]);
                var outward = pos[a] + pos[b] + pos[c];
                if (gn.Dot(outward) > 0) { idx.Add(a); idx.Add(c); idx.Add(b); } else { idx.Add(a); idx.Add(b); idx.Add(c); }
            }
            int Add(Vector3 p, Vector3 n, Vector2 t, Vector2 cell, float facet)
            {
                pos.Add(p); nor.Add(n); uv.Add(t); uv2.Add(cell); col.Add(new Color(facet, facet, facet));
                return pos.Count - 1;
            }

            var facets = new float[20];
            for (int f = 0; f < 20; f++)
            {
                var c = (Verts[Faces[f][0]] + Verts[Faces[f][1]] + Verts[Faces[f][2]]) / 3f;
                int n = NumberOfFace[f] - 1;
                var normal = FaceNormal[n]; var up = FaceUp[n]; var right = up.Cross(normal);
                facets[f] = rng.Randf();
                var cell = new Vector2(n % AtlasCols, n / AtlasCols);
                var ids = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    var p = c + (Verts[Faces[f][k]] - c) * shrink;
                    corner[(f, Faces[f][k])] = p;
                    var d = p - c;
                    const float span = 0.60f; // world units covered by one atlas cell
                    var t = new Vector2(0.5f + d.Dot(right) / span, 0.5f - d.Dot(up) / span);
                    ids[k] = Add(p, normal, t, cell, facets[f]);
                }
                Tri(ids[0], ids[1], ids[2]);
            }
            // edge bevels: a quad between the two faces sharing each edge, normals taken from the faces
            for (int f = 0; f < 20; f++)
            for (int g = f + 1; g < 20; g++)
            {
                var shared = new List<int>();
                foreach (int a in Faces[f]) foreach (int b in Faces[g]) if (a == b) shared.Add(a);
                if (shared.Count != 2) continue;
                var nf = FaceNormal[NumberOfFace[f] - 1]; var ng = FaceNormal[NumberOfFace[g] - 1];
                float fc = (facets[f] + facets[g]) / 2f;
                int a0 = Add(corner[(f, shared[0])], nf, Vector2.Zero, none, fc), a1 = Add(corner[(f, shared[1])], nf, Vector2.Zero, none, fc);
                int b0 = Add(corner[(g, shared[0])], ng, Vector2.Zero, none, fc), b1 = Add(corner[(g, shared[1])], ng, Vector2.Zero, none, fc);
                Tri(a0, a1, b1); Tri(a0, b1, b0);
            }
            // corner caps: the pentagon of shrunk corners around each original vertex
            for (int v = 0; v < 12; v++)
            {
                var around = new List<(float angle, int id)>();
                var axis = Verts[v];
                var e1 = axis.Cross(Mathf.Abs(axis.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
                var e2 = axis.Cross(e1);
                for (int f = 0; f < 20; f++)
                {
                    if (!corner.TryGetValue((f, v), out var p)) continue;
                    int id = Add(p, FaceNormal[NumberOfFace[f] - 1], Vector2.Zero, none, 0.5f);
                    around.Add((Mathf.Atan2(p.Dot(e2), p.Dot(e1)), id));
                }
                around.Sort((x, y) => x.angle.CompareTo(y.angle));
                for (int k = 1; k + 1 < around.Count; k++) Tri(around[0].id, around[k].id, around[k + 1].id);
            }

            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = pos.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Normal] = nor.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.TexUV] = uv.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.TexUV2] = uv2.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Color] = col.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Index] = idx.ToArray();
            _mesh = new ArrayMesh();
            _mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
            return _mesh;
        }
    }
}

/// <summary>Paints the 5×4 numeral atlas (white on black) that the die shader samples; rendered once in a SubViewport.</summary>
public partial class D20AtlasPainter : Control
{
    public const int Cell = 256;

    public D20AtlasPainter() { Size = new Vector2(Cell * D20Geometry.AtlasCols, Cell * D20Geometry.AtlasRows); }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Colors.Black);
        var font = UiTheme.Display(800);
        for (int n = 1; n <= 20; n++)
        {
            var c = new Vector2(((n - 1) % D20Geometry.AtlasCols + 0.5f) * Cell, ((n - 1) / D20Geometry.AtlasCols + 0.5f) * Cell);
            string s = n.ToString();
            int fs = s.Length == 1 ? 172 : 136;
            var ts = font.GetStringSize(s, HorizontalAlignment.Left, -1, fs);
            float baseline = c.Y + fs * 0.345f;
            DrawString(font, new Vector2(c.X - ts.X / 2f, baseline), s, HorizontalAlignment.Left, -1, fs, Colors.White);
            if (n is 6 or 9) DrawRect(new Rect2(c.X - ts.X * 0.36f, baseline + 13, ts.X * 0.72f, 11), Colors.White);
        }
    }
}
