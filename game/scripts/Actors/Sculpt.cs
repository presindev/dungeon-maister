using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// Procedural sculpting for the things no CC0 model covers: monster heads, body bulk, fur, a bear, bones.
/// Soft parts are ellipsoids and tapered capsules blended as a signed distance field and meshed with surface nets;
/// hard parts (tusks, teeth, claws, eyes, tubes) are appended analytically. Everything lands in one skinned surface:
/// each primitive names the bone it follows, vertex colours carry the paint (alpha below 1 = glow), baked cavity
/// shading darkens creases, and the rest position rides in UV/UV2 so shader noise does not swim under animation.
/// Deterministic: no RNG, no clock. Coordinates are the skeleton's rest space.
/// </summary>
public sealed class Sculpt
{
    sealed class Prim
    {
        public bool Capsule, Carve;
        public Vector3 A, B, Radii, Min, Max;
        public float Ra, Rb, K, MinR;
        public Basis Inv = Basis.Identity;
        public int BoneA, BoneB;
        public Color Color;
    }

    readonly List<Prim> _prims = new();
    readonly List<string> _bones = new();
    readonly List<Vector3> _v = new(), _n = new();
    readonly List<Color> _c = new();
    readonly List<int> _i = new(), _b = new();
    readonly List<float> _w = new();

    /// <summary>Grid step of the next <see cref="Mesh"/> call, in rest-space units.</summary>
    public float Cell = 0.01f;
    /// <summary>Distance over which neighbouring primitives share skin weights and colour.</summary>
    public float Blend = 0.03f;
    /// <summary>Fur clumps: noise amplitude added to the field (0 = smooth) and its spatial frequency.</summary>
    public float ShagAmp, ShagFreq = 40f;
    public Vector3 ShagStretch = Vector3.One;
    /// <summary>Cavity shading strength baked into vertex colour (0 off).</summary>
    public float Cavity = 0.45f;

    public int VertexCount => _v.Count;

    int Bone(string name)
    {
        int i = _bones.IndexOf(name);
        if (i >= 0) return i;
        _bones.Add(name);
        return _bones.Count - 1;
    }

    // ------------------------------------------------------------------ soft primitives

    /// <summary>Ellipsoid blended into the field with smoothness <paramref name="k"/>.</summary>
    public Sculpt Ball(Vector3 c, Vector3 r, string bone, Color col, float k = 0.02f, Basis? rot = null)
    {
        _prims.Add(new Prim { A = c, Radii = r, MinR = Mathf.Min(r.X, Mathf.Min(r.Y, r.Z)), K = k, Inv = (rot ?? Basis.Identity).Inverse(), BoneA = Bone(bone), BoneB = Bone(bone), Color = col });
        return this;
    }

    public Sculpt Ball(Vector3 c, float r, string bone, Color col, float k = 0.02f) => Ball(c, Vector3.One * r, bone, col, k);

    /// <summary>Tapered capsule from a (radius ra) to b (radius rb); weights slide from boneA to boneB along it.</summary>
    public Sculpt Limb(Vector3 a, Vector3 b, float ra, float rb, string boneA, Color col, float k = 0.02f, string? boneB = null)
    {
        _prims.Add(new Prim { Capsule = true, A = a, B = b, Ra = ra, Rb = rb, K = k, BoneA = Bone(boneA), BoneB = Bone(boneB ?? boneA), Color = col });
        return this;
    }

    /// <summary>Subtracts an ellipsoid (eye socket, mouth, nostril); the cut surface takes <paramref name="col"/>.</summary>
    public Sculpt Carve(Vector3 c, Vector3 r, Color col, float k = 0.008f, Basis? rot = null)
    {
        _prims.Add(new Prim { Carve = true, A = c, Radii = r, MinR = Mathf.Min(r.X, Mathf.Min(r.Y, r.Z)), K = k, Inv = (rot ?? Basis.Identity).Inverse(), Color = col });
        return this;
    }

    static float Dist(Prim p, Vector3 x, out float t)
    {
        t = 0;
        if (p.Capsule)
        {
            var ab = p.B - p.A;
            t = Mathf.Clamp((x - p.A).Dot(ab) / Mathf.Max(ab.LengthSquared(), 1e-12f), 0f, 1f);
            return (x - (p.A + ab * t)).Length() - Mathf.Lerp(p.Ra, p.Rb, t);
        }
        var q = p.Inv * (x - p.A);
        var qr = q / p.Radii;
        float k0 = qr.Length();
        if (k0 < 1e-5f) return -p.MinR;
        float k1 = (qr / p.Radii).Length();
        return k0 * (k0 - 1f) / k1;
    }

    static float Hash(int x, int y, int z)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647);
            h = (h ^ (h >> 13)) * 1274126177u;
            return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
        }
    }

    static float Noise(Vector3 p)
    {
        int xi = Mathf.FloorToInt(p.X), yi = Mathf.FloorToInt(p.Y), zi = Mathf.FloorToInt(p.Z);
        float fx = p.X - xi, fy = p.Y - yi, fz = p.Z - zi;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy); fz = fz * fz * (3 - 2 * fz);
        float L(float a, float b, float t) => a + (b - a) * t;
        return L(L(L(Hash(xi, yi, zi), Hash(xi + 1, yi, zi), fx), L(Hash(xi, yi + 1, zi), Hash(xi + 1, yi + 1, zi), fx), fy),
                 L(L(Hash(xi, yi, zi + 1), Hash(xi + 1, yi, zi + 1), fx), L(Hash(xi, yi + 1, zi + 1), Hash(xi + 1, yi + 1, zi + 1), fx), fy), fz);
    }

    const float Far = 1e4f;

    float Eval(Vector3 x)
    {
        float d = Far;
        foreach (var p in _prims)
        {
            if (x.X < p.Min.X || x.Y < p.Min.Y || x.Z < p.Min.Z || x.X > p.Max.X || x.Y > p.Max.Y || x.Z > p.Max.Z) continue;
            float di = Dist(p, x, out _);
            if (p.Carve)
            {
                if (d >= Far) continue;
                float a = d, b = -di, h = Mathf.Max(p.K - Mathf.Abs(a - b), 0f) / p.K;
                d = Mathf.Max(a, b) + h * h * p.K * 0.25f;
            }
            else if (d >= Far) d = di;
            else
            {
                float h = Mathf.Max(p.K - Mathf.Abs(d - di), 0f) / p.K;
                d = Mathf.Min(d, di) - h * h * p.K * 0.25f;
            }
        }
        if (ShagAmp > 0f && d < Far)
        {
            var q = x * ShagFreq * ShagStretch;
            d -= ShagAmp * (Noise(q) * 0.65f + Noise(q * 2.3f + new Vector3(7.1f, 3.3f, 1.7f)) * 0.35f - 0.5f) * 2f;
        }
        return d;
    }

    readonly float[] _boneAcc = new float[256];

    void Attributes(Vector3 x, out Color col, int[] bi, float[] bw)
    {
        float dmin = Far;
        foreach (var p in _prims) if (!p.Carve) dmin = Mathf.Min(dmin, Dist(p, x, out _));
        Vector3 rgb = Vector3.Zero; float glow = 0, wsum = 0;
        Array.Clear(_boneAcc, 0, _bones.Count);
        foreach (var p in _prims)
        {
            if (p.Carve) continue;
            float di = Dist(p, x, out float t);
            float e = (di - dmin) / Blend;
            if (e > 5f) continue;
            float w = Mathf.Exp(-e * 1.6f);
            rgb += new Vector3(p.Color.R, p.Color.G, p.Color.B) * w; glow += (1f - p.Color.A) * w; wsum += w;
            _boneAcc[p.BoneA] += w * (1f - t); _boneAcc[p.BoneB] += w * t;
        }
        rgb /= Mathf.Max(wsum, 1e-6f); glow /= Mathf.Max(wsum, 1e-6f);
        foreach (var p in _prims)
        {
            if (!p.Carve) continue;
            float dc = Dist(p, x, out _);
            float t = Mathf.Clamp(1f - dc / (Cell * 2.2f), 0f, 1f);
            rgb = rgb.Lerp(new Vector3(p.Color.R, p.Color.G, p.Color.B), t);
            glow = Mathf.Lerp(glow, 1f - p.Color.A, t);
        }
        col = new Color(rgb.X, rgb.Y, rgb.Z, 1f - glow);
        float total = 0;
        for (int k = 0; k < 4; k++)
        {
            int best = -1; float bv = 1e-5f;
            for (int j = 0; j < _bones.Count; j++) if (_boneAcc[j] > bv) { bv = _boneAcc[j]; best = j; }
            if (best < 0) { bi[k] = 0; bw[k] = 0; continue; }
            bi[k] = best; bw[k] = bv; total += bv; _boneAcc[best] = 0;
        }
        if (total <= 0) { bw[0] = 1; total = 1; }
        for (int k = 0; k < 4; k++) bw[k] /= total;
    }

    /// <summary>Meshes the pending soft primitives (surface nets) into the output and clears them.</summary>
    public Sculpt Mesh()
    {
        if (_prims.Count == 0) return this;
        float cell = Cell;
        Vector3 lo = Vector3.One * Far, hi = Vector3.One * -Far;
        foreach (var p in _prims)
        {
            float pad = p.K + ShagAmp * 2f + cell * 6f;
            Vector3 a, b;
            if (p.Capsule) { var r = Vector3.One * Mathf.Max(p.Ra, p.Rb); a = p.A.Min(p.B) - r; b = p.A.Max(p.B) + r; }
            else { var r = Vector3.One * Mathf.Max(p.Radii.X, Mathf.Max(p.Radii.Y, p.Radii.Z)); a = p.A - r; b = p.A + r; }
            p.Min = a - Vector3.One * pad; p.Max = b + Vector3.One * pad;
            if (!p.Carve) { lo = lo.Min(a - Vector3.One * (ShagAmp * 2f + cell * 3f)); hi = hi.Max(b + Vector3.One * (ShagAmp * 2f + cell * 3f)); }
        }
        int nx = Mathf.CeilToInt((hi.X - lo.X) / cell) + 1, ny = Mathf.CeilToInt((hi.Y - lo.Y) / cell) + 1, nz = Mathf.CeilToInt((hi.Z - lo.Z) / cell) + 1;
        var f = new float[nx * ny * nz];
        int S(int x, int y, int z) => (z * ny + y) * nx + x;
        Vector3 P(int x, int y, int z) => lo + new Vector3(x, y, z) * cell;
        // coarse-to-fine: blocks of 4 samples far from the surface take one evaluation
        const int Bs = 4;
        float skip = cell * (2.7f * 1.6f) + ShagAmp * 2f;
        for (int bz = 0; bz < nz; bz += Bs)
            for (int by = 0; by < ny; by += Bs)
                for (int bx = 0; bx < nx; bx += Bs)
                {
                    float dc = Eval(P(bx, by, bz) + Vector3.One * (cell * 1.5f));
                    bool far = Mathf.Abs(dc) > skip;
                    for (int z = bz; z < Math.Min(bz + Bs, nz); z++)
                        for (int y = by; y < Math.Min(by + Bs, ny); y++)
                            for (int x = bx; x < Math.Min(bx + Bs, nx); x++)
                                f[S(x, y, z)] = far ? dc : Eval(P(x, y, z));
                }
        int cx = nx - 1, cy = ny - 1, cz = nz - 1;
        var cellVert = new int[cx * cy * cz];
        Array.Fill(cellVert, -1);
        int C(int x, int y, int z) => (z * cy + y) * cx + x;
        int baseV = _v.Count;
        var bi = new int[4]; var bw = new float[4];
        Span<float> cv = stackalloc float[8];
        for (int z = 0; z < cz; z++)
            for (int y = 0; y < cy; y++)
                for (int x = 0; x < cx; x++)
                {
                    int mask = 0;
                    for (int k = 0; k < 8; k++)
                    {
                        cv[k] = f[S(x + (k & 1), y + ((k >> 1) & 1), z + ((k >> 2) & 1))];
                        if (cv[k] < 0) mask |= 1 << k;
                    }
                    if (mask == 0 || mask == 255) continue;
                    Vector3 acc = Vector3.Zero; int cnt = 0;
                    for (int k = 0; k < 8; k++)
                        for (int ax = 0; ax < 3; ax++)
                        {
                            if ((k & (1 << ax)) != 0) continue;
                            int k2 = k | (1 << ax);
                            float a = cv[k], b = cv[k2];
                            if ((a < 0) == (b < 0)) continue;
                            float t = a / (a - b);
                            var pa = new Vector3(k & 1, (k >> 1) & 1, (k >> 2) & 1);
                            var pb = new Vector3(k2 & 1, (k2 >> 1) & 1, (k2 >> 2) & 1);
                            acc += pa.Lerp(pb, t); cnt++;
                        }
                    var pos = lo + (new Vector3(x, y, z) + acc / cnt) * cell;
                    cellVert[C(x, y, z)] = _v.Count;
                    _v.Add(pos);
                    float e = cell * 0.5f;
                    var g = new Vector3(Eval(pos + new Vector3(e, 0, 0)) - Eval(pos - new Vector3(e, 0, 0)), Eval(pos + new Vector3(0, e, 0)) - Eval(pos - new Vector3(0, e, 0)), Eval(pos + new Vector3(0, 0, e)) - Eval(pos - new Vector3(0, 0, e)));
                    var nrm = g.LengthSquared() > 1e-16f ? g.Normalized() : Vector3.Up;
                    _n.Add(nrm);
                    Attributes(pos, out var col, bi, bw);
                    if (Cavity > 0f)
                    {
                        float h1 = cell * 2.5f, h2 = cell * 6f;
                        float ao = Mathf.Clamp(Eval(pos + nrm * h1) / h1, 0f, 1f) * 0.5f + Mathf.Clamp(Eval(pos + nrm * h2) / h2, 0f, 1f) * 0.5f;
                        float m = 1f - Cavity * (1f - ao);
                        col = new Color(col.R * m, col.G * m, col.B * m, col.A);
                    }
                    _c.Add(col);
                    for (int k = 0; k < 4; k++) { _b.Add(bi[k]); _w.Add(bw[k]); }
                }
        // quads around every sign-changing grid edge
        for (int z = 0; z < nz - 1; z++)
            for (int y = 0; y < ny - 1; y++)
                for (int x = 0; x < nx - 1; x++)
                {
                    float a = f[S(x, y, z)];
                    for (int ax = 0; ax < 3; ax++)
                    {
                        float b = f[S(x + (ax == 0 ? 1 : 0), y + (ax == 1 ? 1 : 0), z + (ax == 2 ? 1 : 0))];
                        if ((a < 0) == (b < 0)) continue;
                        int u = (ax + 1) % 3, w = (ax + 2) % 3;
                        int[] o = { x, y, z };
                        if (o[u] == 0 || o[w] == 0) continue;
                        int V(int du, int dw) { var q = (int[])o.Clone(); q[u] -= du; q[w] -= dw; return q[0] < cx && q[1] < cy && q[2] < cz ? cellVert[C(q[0], q[1], q[2])] : -1; }
                        int v0 = V(1, 1), v1 = V(0, 1), v2 = V(0, 0), v3 = V(1, 0);
                        if (v0 < 0 || v1 < 0 || v2 < 0 || v3 < 0) continue;
                        if (a < 0) { _i.Add(v0); _i.Add(v2); _i.Add(v1); _i.Add(v0); _i.Add(v3); _i.Add(v2); }
                        else { _i.Add(v0); _i.Add(v1); _i.Add(v2); _i.Add(v0); _i.Add(v2); _i.Add(v3); }
                    }
                }
        _prims.Clear();
        return this;
    }

    // ------------------------------------------------------------------ hard parts

    void Push(Vector3 p, Vector3 n, Color c, int bone, int bone2 = -1, float w2 = 0f)
    {
        _v.Add(p); _n.Add(n); _c.Add(c);
        _b.Add(bone); _b.Add(bone2 < 0 ? 0 : bone2); _b.Add(0); _b.Add(0);
        _w.Add(1f - w2); _w.Add(bone2 < 0 ? 0 : w2); _w.Add(0); _w.Add(0);
    }

    /// <summary>Swept tube through points with a radius per point (0 closes to a tip). <paramref name="flat"/> squashes
    /// the section along the given axis (feathers, straps, blades).</summary>
    public Sculpt Tube(IReadOnlyList<Vector3> pts, IReadOnlyList<float> radii, string bone, Color col, int sides = 7, string? boneEnd = null, Vector3? flat = null, float flatAmount = 1f, Color? colEnd = null)
    {
        int b0 = Bone(bone), b1 = boneEnd != null ? Bone(boneEnd) : -1;
        int n = pts.Count, start = _v.Count;
        Vector3 prevT = (pts[1] - pts[0]).Normalized();
        Vector3 side = prevT.Cross(Mathf.Abs(prevT.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        for (int i = 0; i < n; i++)
        {
            Vector3 t = (pts[Math.Min(i + 1, n - 1)] - pts[Math.Max(i - 1, 0)]).Normalized();
            var q = new Quaternion(prevT, t);
            if (prevT.Dot(t) < 0.9999f) side = (q * side).Normalized();
            side = (side - t * side.Dot(t)).Normalized();
            prevT = t;
            Vector3 up = t.Cross(side);
            float u = i / (float)(n - 1);
            var c = colEnd.HasValue ? col.Lerp(colEnd.Value, u) : col;
            for (int s = 0; s < sides; s++)
            {
                float a = s * Mathf.Tau / sides;
                Vector3 dir = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                Vector3 off = dir * radii[i];
                Vector3 nrm = dir;
                if (flat.HasValue)
                {
                    var fa = flat.Value.Normalized();
                    off -= fa * off.Dot(fa) * (1f - flatAmount);
                    nrm = (dir + fa * dir.Dot(fa) * (1f / Mathf.Max(flatAmount, 0.05f) - 1f)).Normalized();
                }
                Push(pts[i] + off, nrm, c, b0, b1, b1 < 0 ? 0 : u);
            }
        }
        for (int i = 0; i < n - 1; i++)
            for (int s = 0; s < sides; s++)
            {
                int a = start + i * sides + s, b = start + i * sides + (s + 1) % sides, c2 = a + sides, d = b + sides;
                _i.Add(a); _i.Add(c2); _i.Add(b); _i.Add(b); _i.Add(c2); _i.Add(d);
            }
        // flat caps where the end radius is not a tip
        void Cap(int ring, Vector3 centre, Vector3 nrm, bool flip, Color c, float u)
        {
            int ci = _v.Count;
            Push(centre, nrm, c, b0, b1, b1 < 0 ? 0 : u);
            for (int s = 0; s < sides; s++)
            {
                int a = start + ring * sides + s, b = start + ring * sides + (s + 1) % sides;
                if (flip) { _i.Add(ci); _i.Add(a); _i.Add(b); } else { _i.Add(ci); _i.Add(b); _i.Add(a); }
            }
        }
        if (radii[0] > 1e-5f) Cap(0, pts[0], -(pts[1] - pts[0]).Normalized(), false, col, 0);
        if (radii[n - 1] > 1e-5f) Cap(n - 1, pts[n - 1], (pts[n - 1] - pts[n - 2]).Normalized(), true, colEnd ?? col, 1);
        return this;
    }

    /// <summary>Curved cone (tusk, horn, claw, tooth, beak half): quadratic bezier a → ctrl → b, radius r0 → r1.</summary>
    public Sculpt Horn(Vector3 a, Vector3 ctrl, Vector3 b, float r0, float r1, string bone, Color col, int seg = 5, int sides = 7, Vector3? flat = null, float flatAmount = 1f, Color? colEnd = null)
    {
        var pts = new Vector3[seg + 1]; var rr = new float[seg + 1];
        for (int i = 0; i <= seg; i++)
        {
            float t = i / (float)seg;
            pts[i] = a.Lerp(ctrl, t).Lerp(ctrl.Lerp(b, t), t);
            rr[i] = Mathf.Lerp(r0, r1, t);
        }
        return Tube(pts, rr, bone, col, sides, null, flat, flatAmount, colEnd);
    }

    /// <summary>Hard ellipsoid (eyeball, stud, knuckle). <paramref name="glow"/> 0..1 makes it emissive.</summary>
    public Sculpt Orb(Vector3 c, Vector3 r, string bone, Color col, float glow = 0f, Basis? rot = null, int rings = 6, int segs = 9)
    {
        int b0 = Bone(bone), start = _v.Count;
        var basis = rot ?? Basis.Identity;
        var cc = new Color(col.R, col.G, col.B, 1f - glow);
        for (int y = 0; y <= rings; y++)
        {
            float v = y / (float)rings * Mathf.Pi;
            for (int s = 0; s <= segs; s++)
            {
                float u = s / (float)segs * Mathf.Tau;
                var d = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                Push(c + basis * (d * r), (basis * (d / r)).Normalized(), cc, b0);
            }
        }
        for (int y = 0; y < rings; y++)
            for (int s = 0; s < segs; s++)
            {
                int a = start + y * (segs + 1) + s, b = a + 1, c2 = a + segs + 1, d2 = c2 + 1;
                _i.Add(a); _i.Add(b); _i.Add(c2); _i.Add(b); _i.Add(d2); _i.Add(c2);
            }
        return this;
    }

    public Sculpt Orb(Vector3 c, float r, string bone, Color col, float glow = 0f) => Orb(c, Vector3.One * r, bone, col, glow);

    // ------------------------------------------------------------------ output

    /// <summary>Finishes the mesh and binds it to <paramref name="sk"/> (bones missing from the skeleton fall back to bone 0).</summary>
    public SkinnedCloth.Piece Build(Skeleton3D sk)
    {
        Mesh();
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        var uv = new Vector2[_v.Count]; var uv2 = new Vector2[_v.Count];
        for (int i = 0; i < _v.Count; i++) { uv[i] = new Vector2(_v[i].X, _v[i].Y); uv2[i] = new Vector2(_v[i].Z, 0); }
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = _v.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Normal] = _n.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Color] = _c.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.TexUV] = uv;
        arrays[(int)Godot.Mesh.ArrayType.TexUV2] = uv2;
        arrays[(int)Godot.Mesh.ArrayType.Bones] = _b.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Weights] = _w.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Index] = _i.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
        var skin = new Skin();
        foreach (var b in _bones)
        {
            int i = sk.FindBone(b);
            if (i < 0) { GD.PushWarning($"Sculpt: skeleton has no bone '{b}'"); i = 0; }
            skin.AddNamedBind(sk.GetBoneName(i), sk.GetBoneGlobalRest(i).AffineInverse());
        }
        return new SkinnedCloth.Piece(mesh, skin);
    }
}
