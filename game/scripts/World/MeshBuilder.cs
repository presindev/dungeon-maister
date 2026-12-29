using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.World;

/// <summary>
/// Accumulates triangles for one surface of an <see cref="ArrayMesh"/>. Everything procedural in the level
/// (floors, walls, terrain, props) goes through this. Shaders use triplanar mapping, so UVs are optional.
/// A transform stack lets prop code place primitives in local frames.
/// </summary>
public sealed class MeshBuilder
{
    public readonly List<Vector3> V = new();
    public readonly List<Vector3> N = new();
    public readonly List<Vector2> UV = new();
    public readonly List<Color> C = new();
    public readonly List<Color> Custom = new();
    public readonly List<int> I = new();
    public bool UseCustom;
    public Color Tint = Colors.White;
    public Color CustomValue = new(0, 0, 0, 0);
    public Transform3D Xf = Transform3D.Identity;
    private readonly Stack<Transform3D> _stack = new();

    public int VertexCount => V.Count;
    public bool IsEmpty => I.Count == 0;

    public void Push(Transform3D local) { _stack.Push(Xf); Xf = Xf * local; }
    public void Push(Vector3 offset, float yawDeg = 0, float scale = 1)
        => Push(new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.DegToRad(yawDeg), 0)).Scaled(Vector3.One * scale), offset));
    public void Pop() => Xf = _stack.Pop();

    public int Add(Vector3 p, Vector3 n, Vector2 uv = default)
    {
        V.Add(Xf * p);
        N.Add((Xf.Basis * n).Normalized());
        UV.Add(uv);
        C.Add(Tint);
        Custom.Add(CustomValue);
        return V.Count - 1;
    }

    public int AddRaw(Vector3 p, Vector3 n, Color c, Color custom, Vector2 uv = default)
    {
        V.Add(p); N.Add(n); UV.Add(uv); C.Add(c); Custom.Add(custom);
        return V.Count - 1;
    }

    public void Tri(int a, int b, int c) { I.Add(a); I.Add(b); I.Add(c); }

    /// <summary>Quad a-b-c-d, counter-clockwise seen from the front (Godot front faces are clockwise, handled here).</summary>
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        var n = (c - a).Cross(b - a).Normalized();
        if (n.LengthSquared() < 0.5f) n = (d - a).Cross(c - a).Normalized();
        n = -n;
        int i0 = Add(a, n, new Vector2(0, 1)), i1 = Add(b, n, new Vector2(1, 1)), i2 = Add(c, n, new Vector2(1, 0)), i3 = Add(d, n, new Vector2(0, 0));
        Tri(i0, i2, i1); Tri(i0, i3, i2);
    }

    public void Triangle(Vector3 a, Vector3 b, Vector3 c)
    {
        var n = -(c - a).Cross(b - a).Normalized();
        int i0 = Add(a, n), i1 = Add(b, n), i2 = Add(c, n);
        Tri(i0, i2, i1);
    }

    /// <summary>Axis-aligned box with optional chamfer on all edges (bevel &gt; 0 gives soft highlights).</summary>
    public void Box(Vector3 centre, Vector3 size, float bevel = 0f)
    {
        var h = size * 0.5f;
        bevel = Mathf.Min(bevel, Mathf.Min(h.X, Mathf.Min(h.Y, h.Z)) * 0.95f);
        if (bevel <= 0.0005f)
        {
            for (int axis = 0; axis < 3; axis++)
                for (int s = -1; s <= 1; s += 2)
                    Face(centre, h, axis, s, 0);
            return;
        }
        // Chamfered: 6 inset faces + 12 edge strips + 8 corner triangles, built from the 24 face-corner points.
        for (int axis = 0; axis < 3; axis++)
            for (int s = -1; s <= 1; s += 2)
                Face(centre, h, axis, s, bevel);
        // Edges: for each pair of axes (a,b) and signs, a strip along the third axis c.
        for (int c = 0; c < 3; c++)
        {
            int a = (c + 1) % 3, b = (c + 2) % 3;
            for (int sa = -1; sa <= 1; sa += 2)
                for (int sb = -1; sb <= 1; sb += 2)
                {
                    Vector3 P(int sc, bool onA)
                    {
                        var v = Vector3.Zero;
                        v[a] = sa * (onA ? h[a] : h[a] - bevel);
                        v[b] = sb * (onA ? h[b] - bevel : h[b]);
                        v[c] = sc * (h[c] - bevel);
                        return centre + v;
                    }
                    var n = Vector3.Zero; n[a] = sa; n[b] = sb; n = n.Normalized();
                    Vector3 p0 = P(-1, true), p1 = P(1, true), p2 = P(1, false), p3 = P(-1, false);
                    QuadN(p0, p1, p2, p3, n);
                }
        }
        for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    var s = new Vector3(sx, sy, sz);
                    var a = centre + new Vector3(sx * h.X, sy * (h.Y - bevel), sz * (h.Z - bevel));
                    var b = centre + new Vector3(sx * (h.X - bevel), sy * h.Y, sz * (h.Z - bevel));
                    var c = centre + new Vector3(sx * (h.X - bevel), sy * (h.Y - bevel), sz * h.Z);
                    TriN(a, b, c, s.Normalized());
                }
    }

    private void Face(Vector3 centre, Vector3 h, int axis, int s, float bevel)
    {
        int u = (axis + 1) % 3, v = (axis + 2) % 3;
        var n = Vector3.Zero; n[axis] = s;
        Vector3 P(int su, int sv)
        {
            var p = Vector3.Zero;
            p[axis] = s * h[axis]; p[u] = su * (h[u] - bevel); p[v] = sv * (h[v] - bevel);
            return centre + p;
        }
        QuadN(P(-1, -1), P(1, -1), P(1, 1), P(-1, 1), n);
    }

    /// <summary>Quad with an explicit normal; winding is fixed up to face along it.</summary>
    public void QuadN(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
    {
        int i0 = Add(a, n, new Vector2(0, 1)), i1 = Add(b, n, new Vector2(1, 1)), i2 = Add(c, n, new Vector2(1, 0)), i3 = Add(d, n, new Vector2(0, 0));
        var geo = (b - a).Cross(c - a);
        if (geo.Dot(n) > 0) { Tri(i0, i2, i1); Tri(i0, i3, i2); }
        else { Tri(i0, i1, i2); Tri(i0, i2, i3); }
    }

    public void TriN(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
    {
        int i0 = Add(a, n), i1 = Add(b, n), i2 = Add(c, n);
        if ((b - a).Cross(c - a).Dot(n) > 0) Tri(i0, i2, i1); else Tri(i0, i1, i2);
    }

    /// <summary>Tapered cylinder / cone along +Y from <paramref name="baseCentre"/>. Smooth sides, flat caps.</summary>
    public void Cylinder(Vector3 baseCentre, float r0, float r1, float height, int sides = 12, bool capBottom = false, bool capTop = true, float uvRepeat = 1f)
    {
        float slope = (r0 - r1) / Mathf.Max(height, 0.0001f);
        int start = V.Count;
        for (int i = 0; i <= sides; i++)
        {
            float a = Mathf.Tau * i / sides;
            var dir = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            var n = new Vector3(dir.X, slope, dir.Z).Normalized();
            Add(baseCentre + dir * r0, n, new Vector2(uvRepeat * i / sides, 1));
            Add(baseCentre + dir * r1 + Vector3.Up * height, n, new Vector2(uvRepeat * i / sides, 0));
        }
        for (int i = 0; i < sides; i++)
        {
            int a = start + i * 2, b = a + 1, c = a + 2, d = a + 3;
            Tri(a, c, b); Tri(c, d, b);
        }
        if (capTop && r1 > 0.0005f) Disc(baseCentre + Vector3.Up * height, r1, sides, Vector3.Up);
        if (capBottom && r0 > 0.0005f) Disc(baseCentre, r0, sides, Vector3.Down);
    }

    public void Disc(Vector3 centre, float r, int sides, Vector3 normal)
    {
        int c = Add(centre, normal, new Vector2(0.5f, 0.5f));
        int start = V.Count;
        for (int i = 0; i <= sides; i++)
        {
            float a = Mathf.Tau * i / sides;
            Add(centre + new Vector3(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r), normal, new Vector2(0.5f + 0.5f * Mathf.Cos(a), 0.5f + 0.5f * Mathf.Sin(a)));
        }
        for (int i = 0; i < sides; i++)
        {
            if (normal.Y > 0) Tri(c, start + i, start + i + 1); else Tri(c, start + i + 1, start + i);
        }
    }

    /// <summary>Cylinder between two arbitrary points (beams, poles, bones, rope).</summary>
    public void Beam(Vector3 from, Vector3 to, float r0, float r1 = -1, int sides = 8, bool caps = true)
    {
        if (r1 < 0) r1 = r0;
        var axis = to - from;
        float len = axis.Length();
        if (len < 0.0001f) return;
        var y = axis / len;
        var x = Mathf.Abs(y.Y) > 0.99f ? Vector3.Right : Vector3.Up.Cross(y).Normalized();
        var z = x.Cross(y);
        Push(new Transform3D(new Basis(x, y, z), from));
        Cylinder(Vector3.Zero, r0, r1, len, sides, caps, caps);
        Pop();
    }

    /// <summary>UV sphere / ellipsoid.</summary>
    public void Sphere(Vector3 centre, Vector3 radii, int rings = 8, int sides = 12)
    {
        int start = V.Count;
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.Pi * r / rings;
            for (int s = 0; s <= sides; s++)
            {
                float th = Mathf.Tau * s / sides;
                var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                var n = new Vector3(d.X / radii.X, d.Y / radii.Y, d.Z / radii.Z).Normalized();
                Add(centre + d * radii, n, new Vector2((float)s / sides, (float)r / rings));
            }
        }
        int w = sides + 1;
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int a = start + r * w + s, b = a + 1, c = a + w, d = c + 1;
                Tri(a, c, b); Tri(b, c, d);
            }
    }

    /// <summary>A lumpy rock: a sphere displaced by value noise. Deterministic from <paramref name="seed"/>.</summary>
    public void Rock(Vector3 centre, Vector3 radii, uint seed, float lumpiness = 0.28f, int rings = 7, int sides = 10, bool flatBottom = true, bool smooth = false)
    {
        int start = V.Count;
        var pts = new Vector3[(rings + 1) * (sides + 1)];
        for (int r = 0; r <= rings; r++)
        {
            float phi = Mathf.Pi * r / rings;
            for (int s = 0; s <= sides; s++)
            {
                float th = Mathf.Tau * (s % sides) / sides;
                var d = new Vector3(Mathf.Sin(phi) * Mathf.Cos(th), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(th));
                float k = 1f + lumpiness * (Hash.Noise3(d * 1.7f + new Vector3(seed % 97, seed % 89, seed % 83)) * 2f - 1f)
                             + lumpiness * 0.45f * (Hash.Noise3(d * 4.1f + new Vector3(seed % 53, 7, seed % 31)) * 2f - 1f);
                var p = d * radii * k;
                if (flatBottom && p.Y < -radii.Y * 0.35f) p.Y = -radii.Y * 0.35f;
                pts[r * (sides + 1) + s] = p;
            }
        }
        int w = sides + 1;
        // Faceted look with slightly softened normals: average of face normal and radial direction.
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                Vector3 a = pts[r * w + s], b = pts[r * w + s + 1], c = pts[(r + 1) * w + s], d = pts[(r + 1) * w + s + 1];
                void T(Vector3 p0, Vector3 p1, Vector3 p2)
                {
                    var fn = (p1 - p0).Cross(p2 - p0);
                    if (fn.LengthSquared() < 1e-10f) return;
                    fn = fn.Normalized();
                    var mid = (p0 + p1 + p2) / 3f;
                    if (fn.Dot(mid) < 0) fn = -fn;
                    // smooth: the ellipsoid's own normal, shared by neighbouring faces (snow, not stone)
                    Vector3 Nn(Vector3 p) => smooth ? (p / (radii * radii)).Normalized() : (fn * 0.55f + p.Normalized() * 0.45f).Normalized();
                    int i0 = Add(centre + p0, Nn(p0)), i1 = Add(centre + p1, Nn(p1)), i2 = Add(centre + p2, Nn(p2));
                    if ((p1 - p0).Cross(p2 - p0).Dot(fn) > 0) Tri(i0, i2, i1); else Tri(i0, i1, i2);
                }
                T(a, b, c); T(b, d, c);
            }
        _ = start;
    }

    /// <summary>Gable prism: a triangular roof/tent shape with ridge along local Z.</summary>
    public void Prism(Vector3 baseCentre, float width, float height, float length, bool ends = true)
    {
        float hw = width / 2, hl = length / 2;
        Vector3 a = baseCentre + new Vector3(-hw, 0, -hl), b = baseCentre + new Vector3(hw, 0, -hl);
        Vector3 c = baseCentre + new Vector3(hw, 0, hl), d = baseCentre + new Vector3(-hw, 0, hl);
        Vector3 r0 = baseCentre + new Vector3(0, height, -hl), r1 = baseCentre + new Vector3(0, height, hl);
        QuadN(a, d, r1, r0, new Vector3(-height, hw, 0).Normalized());
        QuadN(b, c, r1, r0, new Vector3(height, hw, 0).Normalized());
        if (ends) { TriN(a, b, r0, Vector3.Forward); TriN(d, c, r1, Vector3.Back); }
    }

    public void Append(MeshBuilder other, Transform3D xf)
    {
        int offset = V.Count;
        for (int i = 0; i < other.V.Count; i++)
        {
            V.Add(xf * other.V[i]); N.Add((xf.Basis * other.N[i]).Normalized()); UV.Add(other.UV[i]); C.Add(other.C[i]); Custom.Add(other.Custom[i]);
        }
        foreach (int i in other.I) I.Add(offset + i);
    }

    /// <summary>Adds this builder as a surface. Returns the surface index or -1 if empty.</summary>
    public int Commit(ArrayMesh mesh, Material? material)
    {
        if (I.Count == 0) return -1;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = V.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = N.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = UV.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = C.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = I.ToArray();
        var flags = (Mesh.ArrayFormat)0;
        if (UseCustom)
        {
            var data = new float[Custom.Count * 4];
            for (int i = 0; i < Custom.Count; i++)
            {
                data[i * 4] = Custom[i].R; data[i * 4 + 1] = Custom[i].G; data[i * 4 + 2] = Custom[i].B; data[i * 4 + 3] = Custom[i].A;
            }
            arrays[(int)Mesh.ArrayType.Custom0] = data;
            flags = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift);
        }
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: flags);
        int idx = mesh.GetSurfaceCount() - 1;
        if (material != null) mesh.SurfaceSetMaterial(idx, material);
        return idx;
    }

    public ArrayMesh ToMesh(Material? material)
    {
        var m = new ArrayMesh();
        Commit(m, material);
        return m;
    }
}

/// <summary>Deterministic integer hashing and value noise. The renderer never uses Godot's global RNG.</summary>
public static class Hash
{
    public static uint U(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
        return x;
    }
    public static uint U(int x, int y, uint seed = 0) => U((uint)x * 0x9E3779B1u ^ U((uint)y * 0x85EBCA6Bu ^ seed));
    public static uint U(int x, int y, int z, uint seed) => U((uint)z * 0xC2B2AE35u ^ U(x, y, seed));
    /// <summary>0..1</summary>
    public static float F(int x, int y, uint seed = 0) => (U(x, y, seed) & 0xFFFFFF) / 16777216f;
    public static float F(uint h) => (U(h) & 0xFFFFFF) / 16777216f;
    public static uint Seed(ulong s) => (uint)(s ^ (s >> 32));
    public static uint Str(string s)
    {
        uint h = 2166136261;
        foreach (char ch in s) { h ^= ch; h *= 16777619; }
        return h;
    }

    public static float Noise2(float x, float y, uint seed = 0)
    {
        int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
        float fx = x - xi, fy = y - yi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float a = F(xi, yi, seed), b = F(xi + 1, yi, seed), c = F(xi, yi + 1, seed), d = F(xi + 1, yi + 1, seed);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    public static float Fbm2(float x, float y, uint seed = 0, int octaves = 4)
    {
        float sum = 0, amp = 0.5f, norm = 0;
        for (int o = 0; o < octaves; o++)
        {
            sum += amp * Noise2(x, y, seed + (uint)o * 131);
            norm += amp; amp *= 0.5f; x *= 2.03f; y *= 2.03f;
        }
        return sum / norm;
    }

    public static float Noise3(Vector3 p)
    {
        int xi = Mathf.FloorToInt(p.X), yi = Mathf.FloorToInt(p.Y), zi = Mathf.FloorToInt(p.Z);
        float fx = p.X - xi, fy = p.Y - yi, fz = p.Z - zi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float V(int dx, int dy, int dz) => (U(xi + dx, yi + dy, zi + dz, 17) & 0xFFFFFF) / 16777216f;
        float x00 = Mathf.Lerp(V(0, 0, 0), V(1, 0, 0), fx), x10 = Mathf.Lerp(V(0, 1, 0), V(1, 1, 0), fx);
        float x01 = Mathf.Lerp(V(0, 0, 1), V(1, 0, 1), fx), x11 = Mathf.Lerp(V(0, 1, 1), V(1, 1, 1), fx);
        return Mathf.Lerp(Mathf.Lerp(x00, x10, fy), Mathf.Lerp(x01, x11, fy), fz);
    }
}
