using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// Helmets and hats built as smooth shells in head space (origin at the head bone, +Y up, +Z out of the face; the
/// brow is near y = 0.15, the crown near 0.23, the chin near 0). A helmet is one surface around the head whose lower
/// edge depends on the angle, so a face opening is just an edge that runs high in front.
/// </summary>
public static class Headgear
{
    const float HalfWidth = 0.104f, HalfDepth = 0.126f, Zc = 0.004f;

    /// <param name="Top">Height of the crown.</param>
    /// <param name="Equator">Height where the dome starts; straight walls below.</param>
    /// <param name="Point">1 = round dome, larger = flatter top, smaller = more pointed.</param>
    /// <param name="Taper">How much the wall narrows (positive) or flares (negative) per metre below the equator.</param>
    /// <param name="Edge">Lower edge by angle; 0 is the face, ±π the nape.</param>
    readonly record struct Shape(float Top, float Equator, float Point, float Taper, float Ridge, Func<float, float> Edge);

    static Vector3 At(in Shape s, float th, float y, float grow)
    {
        float r = y > s.Equator ? Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow((y - s.Equator) / (s.Top - s.Equator), 2f * s.Point)), 0.5f / Mathf.Min(1f, s.Point)) : 1f - s.Taper * (s.Equator - y);
        float w = HalfWidth * r + grow, d = HalfDepth * r + grow;
        float ridge = s.Ridge * Mathf.Exp(-th * th * 60f) + s.Ridge * Mathf.Exp(-Mathf.Pow(Mathf.Pi - Mathf.Abs(th), 2f) * 60f);
        return new Vector3(Mathf.Sin(th) * w, y + (y > s.Equator ? grow * 0.8f : 0f), Mathf.Cos(th) * (d + ridge) + Zc);
    }

    /// <summary>The shell as a mesh. <paramref name="hole"/> leaves out cells (angle, height), for slits and breathing holes.</summary>
    static ArrayMesh Shell(Shape s, float grow, bool inside, Func<float, float, bool>? hole = null, float[]? cuts = null, float yFrom = float.NaN, float yTo = float.NaN)
    {
        const int Around = 144, Rows = 40;
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        var ys = new float[Around + 1][];
        for (int i = 0; i <= Around; i++)
        {
            float th = -Mathf.Pi + i * Mathf.Tau / Around;
            float lo = float.IsNaN(yFrom) ? s.Edge(th) : yFrom, hi = float.IsNaN(yTo) ? s.Top - 0.0002f : yTo;
            var row = new float[Rows + 1];
            for (int j = 0; j <= Rows; j++) { float t = j / (float)Rows; row[j] = Mathf.Lerp(lo, hi, float.IsNaN(yTo) ? 1f - Mathf.Pow(1f - t, 1.7f) : t); }
            if (cuts != null) foreach (float c in cuts) { int k = Enumerable.Range(1, Rows - 1).MinBy(j => Mathf.Abs(row[j] - c)); row[k] = c; }   // a clean edge along each cut
            ys[i] = row;
            for (int j = 0; j <= Rows; j++) st.AddVertex(At(s, th, row[j], grow));
        }
        for (int i = 0; i < Around; i++)
            for (int j = 0; j < Rows; j++)
            {
                float th = -Mathf.Pi + (i + 0.5f) * Mathf.Tau / Around;
                if (hole != null && hole(th, (ys[i][j] + ys[i][j + 1]) * 0.5f)) continue;
                int a = i * (Rows + 1) + j, b = a + Rows + 1;
                foreach (int k in inside ? new[] { a, b, a + 1, a + 1, b, b + 1 } : new[] { a, a + 1, b, a + 1, b + 1, b }) st.AddIndex(k);
            }
        st.GenerateNormals();
        return st.Commit();
    }

    /// <summary>A round bar along a line (rolled rims, nasals, combs).</summary>
    static ArrayMesh Bar(IReadOnlyList<Vector3> p, Func<float, float> radius, bool closed = false, int sides = 10)
    {
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        int n = p.Count;
        for (int i = 0; i < n; i++)
        {
            var t = (p[closed ? (i + 1) % n : Math.Min(i + 1, n - 1)] - p[closed ? (i + n - 1) % n : Math.Max(i - 1, 0)]).Normalized();
            var side = t.Cross(new Vector3(p[i].X, 0.02f, p[i].Z).Normalized()).Normalized(); var up = side.Cross(t);
            float r = radius(i / (float)Math.Max(1, n - 1));
            for (int k = 0; k < sides; k++) { float a = k * Mathf.Tau / sides; var dir = side * Mathf.Cos(a) + up * Mathf.Sin(a); st.SetNormal(dir); st.AddVertex(p[i] + dir * r); }
        }
        for (int i = 0; i < (closed ? n : n - 1); i++)
            for (int k = 0; k < sides; k++)
            {
                int a = i * sides + k, b = i * sides + (k + 1) % sides, c = (i + 1) % n * sides + k, d = (i + 1) % n * sides + (k + 1) % sides;
                foreach (int x in new[] { a, b, c, b, d, c }) st.AddIndex(x);
            }
        return st.Commit();
    }

    static List<Vector3> Rim(Shape s, float grow) => Enumerable.Range(0, 144).Select(i => { float th = -Mathf.Pi + i * Mathf.Tau / 144f; return At(s, th, s.Edge(th), grow); }).ToList();

    static void Add(Node3D to, Mesh mesh, Material m, string name) => to.AddChild(new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = m });

    static void Rivets(Node3D to, Shape s, IEnumerable<(float Th, float Y)> at, Material m)
    {
        var ball = new SphereMesh { Radius = 0.0036f, Height = 0.0072f, RadialSegments = 8, Rings = 4 };
        foreach (var (th, y) in at) to.AddChild(new MeshInstance3D { Mesh = ball, MaterialOverride = m, Position = At(s, th, y, 0.0045f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    static float Smooth(float a, float b, float x) => Mathf.SmoothStep(a, b, x);

    public static Node3D Helmet(int kind, Color metal)
    {
        var root = new Node3D { Name = "Helmet" };
        var steel = CharMaterials.Flat(metal * 0.62f, 0.4f, 0.92f);
        var dark = CharMaterials.Flat(new Color(0.025f, 0.023f, 0.022f), 0.95f);
        var brass = CharMaterials.Flat(new Color("a07a34"), 0.42f, 0.9f);
        Shape s;
        if (kind == 1)
        {
            // barbute: the walls reach the jaw and close in on the face, leaving a tall opening
            s = new Shape(0.262f, 0.15f, 1f, 0.35f, 0.006f, th =>
            {
                float a = Mathf.Abs(th);
                float face = Mathf.Lerp(0.142f, -0.03f, Smooth(0.4f, 0.52f, a));        // brow over the eyes, cheek plates beside the mouth
                return Mathf.Lerp(face, 0.0f, Smooth(1.1f, 2.4f, a));                      // up again at the nape
            });
            Add(root, Shell(s, 0f, false), steel, "Shell");
            Add(root, Shell(s, -0.004f, true), dark, "Lining");
            Add(root, Bar(Rim(s, 0f), _ => 0.0042f, closed: true), steel, "Rim");
            Add(root, Bar(new[] { At(s, 0, 0.16f, 0.002f), At(s, 0, 0.13f, 0.004f), At(s, 0, 0.1f, 0.008f), At(s, 0, 0.076f, 0.013f) }, t => Mathf.Lerp(0.0075f, 0.011f, t)), steel, "Nasal");
            Add(root, Bar(Enumerable.Range(0, 25).Select(i => { float a = Mathf.Lerp(-1.25f, 1.35f, i / 24f); return new Vector3(0, 0.15f + Mathf.Cos(a) * 0.113f, Mathf.Sin(a) * 0.13f + Zc); }).ToList(), t => 0.0065f * Mathf.Sin(Mathf.Clamp(t, 0.03f, 0.97f) * Mathf.Pi)), steel, "Comb");
            Rivets(root, s, new[] { -1f, 1f }.SelectMany(sd => new[] { (sd * 0.62f, 0.12f), (sd * 0.62f, 0.07f), (sd * 0.62f, 0.02f), (sd * 1.4f, 0.155f), (sd * 2.2f, 0.155f), (sd * 0.62f, 0.165f) }), brass);
        }
        else if (kind == 2)
        {
            // nasal helm: pointed skull in four plates, a brass brow band, a nose guard, mail over the neck
            s = new Shape(0.292f, 0.155f, 0.78f, 0f, 0f, th => Mathf.Lerp(0.146f, 0.115f, Smooth(0.6f, 1.7f, Mathf.Abs(th))));
            var edge = s;
            Add(root, Shell(s, 0f, false), steel, "Shell");
            Add(root, Shell(s, -0.004f, true), dark, "Lining");
            Add(root, Bar(Rim(s, 0.001f), _ => 0.0045f, closed: true), brass, "Rim");
            Add(root, Bar(Enumerable.Range(0, 144).Select(i => { float th = -Mathf.Pi + i * Mathf.Tau / 144f; return At(edge, th, edge.Edge(th) + 0.03f, 0.001f); }).ToList(), _ => 0.0035f, closed: true), brass, "Band");
            for (int q = 0; q < 4; q++)
            {
                float th = q * Mathf.Pi / 2f;
                Add(root, Bar(Enumerable.Range(0, 20).Select(i => At(edge, th, Mathf.Lerp(edge.Edge(th) + 0.028f, edge.Top - 0.003f, 1f - Mathf.Pow(1f - i / 19f, 1.7f)), 0.0005f)).ToList(), t => Mathf.Lerp(0.0065f, 0.0035f, t)), brass, "Strap");
            }
            Add(root, Bar(new[] { At(s, 0, 0.165f, 0.003f), At(s, 0, 0.135f, 0.005f), At(s, 0, 0.1f, 0.009f), At(s, 0, 0.07f, 0.014f) }, t => Mathf.Lerp(0.008f, 0.0115f, t)), steel, "Nasal");
            Rivets(root, s, Enumerable.Range(0, 16).Select(i => { float th = (i + 0.5f) * Mathf.Tau / 16f - Mathf.Pi; return (th, edge.Edge(th) + 0.015f); }), brass);
            var mail = new Shape(0.2f, 0.17f, 1f, -0.9f, 0f, th => Mathf.Lerp(0.125f, -0.075f, Smooth(1.0f, 1.5f, Mathf.Abs(th))));
            Add(root, Shell(mail, -0.003f, false, (th, _) => Mathf.Abs(th) < 1.02f, yTo: 0.14f), CharMaterials.Flat(metal * 0.4f, 0.62f, 0.75f, 0.2f), "Mail");
        }
        else
        {
            // great helm: closed to the collar, one eye slit, a brass cross and breathing holes
            s = new Shape(0.258f, 0.2f, 1.7f, 0.1f, 0.012f, th => Mathf.Lerp(-0.055f, -0.02f, Smooth(0.5f, 2.2f, Mathf.Abs(th))));
            const float lo = 0.088f, hi = 0.108f;
            bool Slit(float th, float y) => y is > lo and < hi && Mathf.Abs(th) is > 0.09f and < 0.8f
                || Mathf.Abs(th) is > 0.2f and < 0.66f && y is > -0.012f and < 0.058f && Mathf.PosMod(Mathf.Abs(th) - 0.2f, 0.1309f) < 0.04f && Mathf.PosMod(y + 0.012f, 0.024f) < 0.012f;
            Add(root, Shell(s, 0f, false, Slit, new[] { lo, hi }), steel, "Shell");
            Add(root, Shell(s, -0.005f, true, Slit, new[] { lo, hi }), dark, "Lining");
            Add(root, Bar(Rim(s, 0f), _ => 0.0045f, closed: true), steel, "Rim");
            var g = s;
            Add(root, Bar(Enumerable.Range(0, 26).Select(i => At(g, 0, Mathf.Lerp(-0.05f, 0.225f, i / 25f), 0.001f)).ToList(), _ => 0.0068f), brass, "CrossV");
            foreach (float y in new[] { lo - 0.004f, hi + 0.004f })
                Add(root, Bar(Enumerable.Range(0, 41).Select(i => At(g, Mathf.Lerp(-0.95f, 0.95f, i / 40f), y, 0.001f)).ToList(), t => 0.0046f * Mathf.Sqrt(Mathf.Clamp(Mathf.Sin(t * Mathf.Pi) * 8f, 0.05f, 1f))), brass, "Slit");
            Add(root, Bar(Enumerable.Range(0, 144).Select(i => At(g, -Mathf.Pi + i * Mathf.Tau / 144f, 0.2f, 0.001f)).ToList(), _ => 0.0034f, closed: true), steel, "Seam");
            Rivets(root, s, Enumerable.Range(0, 18).Select(i => ((i + 0.5f) * Mathf.Tau / 18f - Mathf.Pi, 0.19f)), brass);
        }
        return root;
    }

    /// <summary>A felt hat in one piece: a wide drooping brim, a creased cone that bends back at the tip, a band.</summary>
    public static Node3D WizardHat(Material felt, Material band)
    {
        var root = new Node3D { Name = "WizardHat" };
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        const int Around = 72;
        // (along the hat: distance out or up, radius)
        var rows = new List<(Vector3 C, float Rx, float Rz, float Droop)>();
        for (int i = 0; i <= 10; i++) { float t = i / 10f; rows.Add((new Vector3(0, 0.172f, -0.008f), Mathf.Lerp(0.262f, 0.112f, t), Mathf.Lerp(0.272f, 0.132f, t), 1f - t)); }
        for (int i = 1; i <= 34; i++)
        {
            float t = i / 34f, bend = Mathf.Max(0f, t - 0.5f) / 0.5f;
            var c = new Vector3(0.05f * bend * bend, 0.172f + 0.36f * t - 0.12f * bend * bend * bend, -0.008f - 0.03f * t - 0.17f * bend * bend);
            float r = Mathf.Lerp(1f, 0.05f, Mathf.Pow(t, 0.82f)) * (1f + 0.05f * Mathf.Sin(t * 26f) * (1f - t));   // creases where it folds
            rows.Add((c, 0.112f * r, 0.132f * r, 0f));
        }
        foreach (var (c, rx, rz, droop) in rows)
            for (int k = 0; k <= Around; k++)
            {
                float a = k * Mathf.Tau / Around;
                float wave = droop * droop * (-0.03f * Mathf.Cos(2f * a) * -1f - 0.028f + 0.008f * Mathf.Sin(5f * a + 0.7f));
                st.AddVertex(c + new Vector3(Mathf.Sin(a) * rx, wave, Mathf.Cos(a) * rz));
            }
        int count = rows.Count * (Around + 1);
        foreach (var (c, rx, rz, droop) in rows.Take(11))   // the brim is seen from below too: its own vertices, facing down
            for (int k = 0; k <= Around; k++)
            {
                float a = k * Mathf.Tau / Around;
                float wave = droop * droop * (-0.03f * Mathf.Cos(2f * a) * -1f - 0.028f + 0.008f * Mathf.Sin(5f * a + 0.7f));
                st.AddVertex(c + new Vector3(Mathf.Sin(a) * rx, wave - 0.006f * (1f - droop), Mathf.Cos(a) * rz));
            }
        for (int i = 0; i < rows.Count - 1; i++)
            for (int k = 0; k < Around; k++)
            {
                int a = i * (Around + 1) + k, b = a + Around + 1;
                foreach (int x in new[] { a, a + 1, b, a + 1, b + 1, b }) st.AddIndex(x);
                if (i < 10) foreach (int x in new[] { a, b, a + 1, a + 1, b, b + 1 }) st.AddIndex(count + x);
            }
        st.GenerateNormals();
        Add(root, st.Commit(), felt, "Hat");
        Add(root, Bar(Enumerable.Range(0, 60).Select(i => { float a = i * Mathf.Tau / 60f; return new Vector3(Mathf.Sin(a) * 0.111f, 0.192f, Mathf.Cos(a) * 0.131f - 0.01f); }).ToList(), _ => 0.0095f, closed: true), band, "HatBand");
        root.AddChild(new MeshInstance3D { Name = "Buckle", Mesh = new TorusMesh { InnerRadius = 0.011f, OuterRadius = 0.018f, Rings = 4, RingSegments = 6 }, MaterialOverride = band, Position = new Vector3(0, 0.192f, 0.133f), RotationDegrees = new Vector3(90, 45, 0) });
        return root;
    }
}
