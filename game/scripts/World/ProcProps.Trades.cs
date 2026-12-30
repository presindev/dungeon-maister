using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using DmGame.Render;
using Godot;

namespace DmGame.World;

/// <summary>The working gear of mills, dye houses, kilns and salt works.</summary>
public static partial class ProcProps
{
    /// <summary>A part built round its own origin that keeps turning, unless the place is frozen or in ruins.</summary>
    private static void Turning(PropBuilder b, Vector3 at, float speed, bool aboutY, System.Action<PropBuilder> build)
    {
        var part = new PropBuilder(b.Seed ^ 0x3Bu, b.W, b.D, b.Q) { Theme = b.Theme, Arg = b.Arg };
        build(part);
        bool still = b.Theme is { } t && (t.Winter && !b.Indoor || t.Id == "ruin") || b.StateOf("stopped") == "true";
        var node = new Spinner { Position = at, Speed = speed, AboutY = aboutY, ProcessMode = still ? Node.ProcessModeEnum.Disabled : Node.ProcessModeEnum.Inherit };
        var visual = part.Finish("turning");
        foreach (var c in visual.GetChildren())
            if (c is MeshInstance3D mi) mi.GIMode = GeometryInstance3D.GIModeEnum.Dynamic;
        node.AddChild(visual);
        b.Extras.Add(node);
    }

    /// <summary>An overshot wheel in its pit, flat against the wall behind it: feed trough above, dark water below.</summary>
    private static void Waterwheel(PropBuilder b)
    {
        var post = b.M("wood_dark"); var st = b.M("stone");
        const float r = 1.25f, hub = 1.42f;
        foreach (int s in new[] { -1, 1 })
        {
            post.Box(V(s * 0.32f, hub * 0.5f, 0.42f), V(0.16f, hub, 0.16f), 0.02f);                      // bearing posts in front
            post.Beam(V(s * 0.32f, 0.9f, 0.42f), V(s * 0.85f, 0.05f, 0.42f), 0.07f, 0.07f, 6);
            st.Box(V(s * 1.42f, 0.17f, 0f), V(0.16f, 0.34f, 1.05f), 0.03f);
        }
        post.Box(V(0, hub - 0.02f, 0.42f), V(0.8f, 0.14f, 0.18f), 0.02f);
        st.Box(V(0, 0.17f, 0.52f), V(3.0f, 0.34f, 0.14f), 0.03f); st.Box(V(0, 0.17f, -0.5f), V(3.0f, 0.34f, 0.12f), 0.03f);
        b.M("tint:marble:#2c6a72").Box(V(0, 0.24f, 0), V(2.76f, 0.02f, 0.9f));
        var trough = b.M("wood_old");                                                                      // feed
        trough.Box(V(-0.85f, 2.78f, 0), V(1.5f, 0.05f, 0.46f), 0.01f);
        foreach (int s in new[] { -1, 1 }) trough.Box(V(-0.85f, 2.88f, s * 0.22f), V(1.5f, 0.2f, 0.04f), 0.01f);
        b.M("tint:marble:#5aa6b0").Box(V(-0.83f, 2.84f, 0), V(1.46f, 0.02f, 0.4f));
        post.Box(V(-1.45f, 1.4f, -0.4f), V(0.13f, 2.8f, 0.13f), 0.02f);
        if (b.Theme is not { Winter: true } || b.Indoor) b.M("tint:marble:#8cc6cc").Beam(V(-0.06f, 2.84f, 0), V(0.32f, 2.45f, 0), 0.13f, 0.1f, 6);
        Turning(b, V(0, hub, 0), -0.55f, false, p =>
        {
            var w = p.M("wood_old"); var d = p.M("wood_dark");
            p.M("iron_dark").Beam(V(0, 0, -0.5f), V(0, 0, 0.55f), 0.07f, 0.07f, 8); d.Beam(V(0, 0, -0.34f), V(0, 0, 0.34f), 0.17f, 0.17f, 10);
            const int n = 16;
            for (int k = 0; k < n; k++)
            {
                float a = Mathf.Tau * k / n, a2 = Mathf.Tau * (k + 1) / n;
                Vector3 p0 = V(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0), p1 = V(Mathf.Cos(a2) * r, Mathf.Sin(a2) * r, 0);
                foreach (int s in new[] { -1, 1 })
                {
                    w.Beam(p0 + V(0, 0, s * 0.3f), p1 + V(0, 0, s * 0.3f), 0.06f, 0.06f, 5);              // rims
                    if (k % 2 == 0) d.Beam(V(0, 0, s * 0.28f), p0 + V(0, 0, s * 0.28f), 0.045f, 0.04f, 5); // spokes
                }
                w.Push(new Transform3D(new Basis(Vector3.Back, a + 0.45f), p0 * 1.02f)); w.Box(Vector3.Zero, V(0.34f, 0.035f, 0.6f)); w.Pop();   // buckets
            }
        });
    }

    /// <summary>A pair of stones on their timber frame, with the hopper above and meal in the trough.</summary>
    private static void Millstones(PropBuilder b)
    {
        var w = b.M("wood"); var d = b.M("wood_dark"); var s = b.M("stone_smooth");
        foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) d.Box(V(x * 0.85f, 0.35f, z * 0.85f), V(0.18f, 0.7f, 0.18f), 0.02f);
        w.Box(V(0, 0.72f, 0), V(2.0f, 0.1f, 2.0f), 0.02f);
        s.Cylinder(V(0, 0.77f, 0), 0.8f, 0.8f, 0.22f, 24);
        foreach (int x in new[] { -1, 1 })
        {
            d.Box(V(x * 0.72f, 1.55f, 0), V(0.08f, 1.0f, 0.1f), 0.01f); d.Box(V(x * 0.72f, 1.02f, 0), V(0.1f, 0.08f, 1.0f), 0.01f);
        }
        d.Box(V(0, 1.72f, 0.3f), V(1.5f, 0.07f, 0.07f), 0.01f); d.Box(V(0, 1.72f, -0.3f), V(1.5f, 0.07f, 0.07f), 0.01f);
        w.Push(new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 4), V(0, 1.5f, 0))); w.Cylinder(Vector3.Zero, 0.1f, 0.62f, 0.62f, 4, false, false); w.Pop();   // hopper
        b.M("straw").Box(V(0, 2.02f, 0), V(0.66f, 0.03f, 0.66f), 0.01f);
        w.Box(V(0, 0.55f, 1.08f), V(0.5f, 0.05f, 0.5f), 0.01f); b.M("bone").Sphere(V(0, 0.6f, 1.08f), V(0.2f, 0.12f, 0.18f), 4, 9);                            // meal
        foreach (int x in new[] { -1, 1 }) w.Box(V(x * 0.25f, 0.65f, 1.08f), V(0.04f, 0.2f, 0.5f), 0.01f);
        Turning(b, V(0, 1.0f, 0), 0.9f, true, p =>
        {
            p.M("stone").Cylinder(Vector3.Zero, 0.78f, 0.76f, 0.24f, 24);
            p.M("iron_dark").Cylinder(V(0, 0.235f, 0), 0.13f, 0.13f, 0.02f, 10); p.M("iron_dark").Box(V(0, 0.25f, 0), V(0.62f, 0.02f, 0.07f));
            p.M("wood_dark").Beam(V(0.55f, 0.2f, 0), V(0.55f, 0.42f, 0), 0.035f, 0.035f, 6);
        });
    }

    /// <summary>Three water-driven hammers over a trough: fulling cloth, crushing ore or rags.</summary>
    private static void TripHammer(PropBuilder b)
    {
        var d = b.M("wood_dark"); var w = b.M("wood"); var i = b.M("iron");
        foreach (int s in new[] { -1, 1 }) { d.Box(V(s * 1.25f, 1.0f, -0.35f), V(0.2f, 2.0f, 0.22f), 0.02f); d.Box(V(s * 1.25f, 0.1f, 0f), V(0.24f, 0.2f, 1.2f), 0.02f); }
        d.Box(V(0, 1.95f, -0.35f), V(2.8f, 0.2f, 0.22f), 0.02f); d.Beam(V(-1.3f, 1.25f, -0.35f), V(1.3f, 1.25f, -0.35f), 0.06f, 0.06f, 8);
        w.Box(V(0, 0.3f, 0.38f), V(2.2f, 0.5f, 0.55f), 0.03f); b.M("canvas").Box(V(0, 0.56f, 0.38f), V(1.9f, 0.05f, 0.36f), 0.02f);
        for (int k = 0; k < 3; k++)
        {
            float x = (k - 1) * 0.68f, lift = 0.12f + 0.2f * ((k * 2 + b.Seed % 3) % 3);
            Vector3 pivot = V(x, 1.25f, -0.35f), head = V(x, 0.78f + lift, 0.38f);
            w.Beam(pivot, head, 0.06f, 0.07f, 6);
            w.Box(head, V(0.34f, 0.42f, 0.34f), 0.04f); i.Box(head + V(0, 0.12f, 0), V(0.37f, 0.06f, 0.37f), 0.01f); i.Box(head - V(0, 0.12f, 0), V(0.37f, 0.06f, 0.37f), 0.01f);
        }
    }

    private static readonly string[] Dyes = { "#2f4a8c", "#a3322a", "#c79a2c", "#4a6e34", "#6a3568" };

    private static void DyeVat(PropBuilder b)
    {
        string dye = Dyes[(int)(b.Seed % (uint)Dyes.Length)];
        var w = b.M("wood_old"); var i = b.M("iron_dark");
        w.Cylinder(V(0, 0, 0), 0.56f, 0.64f, 0.86f, 16, false, false); w.Cylinder(V(0, 0.8f, 0), 0.58f, 0.58f, 0.005f, 16);
        i.Cylinder(V(0, 0.2f, 0), 0.595f, 0.6f, 0.05f, 16, false, false); i.Cylinder(V(0, 0.62f, 0), 0.63f, 0.635f, 0.05f, 16, false, false);
        b.M("tint:marble:" + dye).Disc(V(0, 0.81f, 0), 0.6f, 16, Vector3.Up);
        b.M("wood").Beam(V(-0.35f, 0.75f, 0.1f), V(0.52f, 1.35f, -0.2f), 0.025f, 0.025f, 5);                 // stirring pole
        var c = b.M("tint:canvas:" + dye); c.Box(V(0.12f, 0.88f, 0.6f), V(0.42f, 0.03f, 0.18f), 0.01f); c.Box(V(0.12f, 0.62f, 0.68f), V(0.42f, 0.54f, 0.03f), 0.01f);
    }

    /// <summary>A tenter frame: lengths of dyed cloth stretched to dry.</summary>
    private static void DryingFrame(PropBuilder b)
    {
        var d = b.M("wood_old");
        foreach (float x in new[] { -1.35f, 0f, 1.35f }) { d.Box(V(x, 0.95f, 0), V(0.09f, 1.9f, 0.09f), 0.01f); d.Beam(V(x, 0.7f, 0), V(x, 0, 0.42f), 0.035f, 0.035f, 5); }
        d.Box(V(0, 1.85f, 0), V(2.85f, 0.07f, 0.07f), 0.01f); d.Box(V(0, 0.42f, 0), V(2.85f, 0.06f, 0.06f), 0.01f);
        for (int k = 0; k < 2; k++)
        {
            string dye = b.R(5 + k) < 0.35f ? "#d8cfb8" : Dyes[(int)((b.Seed + (uint)k * 3) % (uint)Dyes.Length)];
            var c = b.M("tint:canvas:" + dye); float x0 = k == 0 ? -1.27f : 0.08f;
            const int n = 6; float cw = 1.19f / n;
            for (int j = 0; j < n; j++) c.Box(V(x0 + cw * (j + 0.5f), 1.14f, 0.02f * Mathf.Sin(j * 1.9f + k)), V(cw + 0.015f, 1.36f, 0.025f));
        }
    }

    /// <summary>A fishing net hung over a pole to dry: a slack mesh with cork floats along its foot, the rest of it in a heap.</summary>
    private static void FishingNet(PropBuilder b)
    {
        var w = b.M("wood_old");
        foreach (float x in new[] { -0.78f, 0.78f }) { w.Beam(V(x, 0, 0), V(x, 1.62f, 0), 0.05f, 0.04f, 6); w.Beam(V(x, 1.0f, 0), V(x, 0, -0.42f), 0.03f, 0.03f, 5); }
        w.Beam(V(-0.95f, 1.56f, 0), V(0.95f, 1.6f, 0), 0.035f, 0.03f, 6);
        string[] twine = { "#8a7a58", "#6f7462", "#7d5a3e" };
        var n = b.M("tint:canvas:" + twine[(int)(b.Seed % 3)]);
        const int cols = 9, rows = 9; float phase = b.R(3) * 6f;
        Vector3 Knot(int c, int r)
        {
            float u = c / (float)cols, v = r / (float)rows, sag = Mathf.Sin(u * Mathf.Pi);
            return V(Mathf.Lerp(-0.72f, 0.72f, u) * (1f - 0.1f * v), 1.58f - v * (1.12f + 0.24f * sag), 0.06f + 0.3f * v * v + 0.07f * Mathf.Sin(u * 11f + phase) * v);
        }
        for (int r = 0; r < rows; r++) for (int c = r % 2; c <= cols; c += 2)   // knots on every other crossing: diamonds
        {
            if (c > 0) n.Beam(Knot(c, r), Knot(c - 1, r + 1), 0.011f, 0.011f, 3, false);
            if (c < cols) n.Beam(Knot(c, r), Knot(c + 1, r + 1), 0.011f, 0.011f, 3, false);
        }
        for (int c = 0; c < cols; c++) n.Beam(Knot(c, rows), Knot(c + 1, rows), 0.018f, 0.018f, 4, false);
        var cork = b.M("tint:wood:#b9743c");
        for (int c = 0; c <= cols; c += 3) cork.Sphere(Knot(c, rows), V(0.065f, 0.05f, 0.05f), 5, 8);
        n.Rock(V(0.3f, 0, 0.42f), V(0.36f, 0.17f, 0.26f), b.Seed, 0.3f); cork.Sphere(V(0.2f, 0.17f, 0.5f), V(0.065f, 0.05f, 0.05f), 5, 8); cork.Sphere(V(0.46f, 0.13f, 0.4f), V(0.05f, 0.06f, 0.05f), 5, 8);
    }

    /// <summary>A bottle kiln of brick, its stoke hole glowing.</summary>
    private static void Kiln(PropBuilder b)
    {
        var k = b.M("brick"); var i = b.M("iron_dark");
        k.Cylinder(V(0, 0, 0), 1.22f, 1.15f, 1.3f, 18, false, false); k.Cylinder(V(0, 1.3f, 0), 1.15f, 0.42f, 1.35f, 18, false, false); k.Cylinder(V(0, 2.65f, 0), 0.42f, 0.36f, 0.7f, 14, false, false);
        k.Cylinder(V(0, 3.3f, 0), 0.44f, 0.44f, 0.12f, 14); b.M("coal").Disc(V(0, 3.43f, 0), 0.3f, 12, Vector3.Up);
        foreach (float y in new[] { 0.35f, 1.2f }) i.Cylinder(V(0, y, 0), 1.24f - y * 0.05f, 1.235f - y * 0.05f, 0.05f, 18, false, false);
        k.Box(V(0, 0.45f, 1.16f), V(0.9f, 0.9f, 0.3f), 0.04f); b.M("coal").Box(V(0, 0.4f, 1.3f), V(0.56f, 0.56f, 0.05f), 0.02f);
        bool lit = b.Object?.Flag("lit") ?? true;
        if (lit) { b.M("glow:#ff6a1e:3").Box(V(0, 0.3f, 1.325f), V(0.44f, 0.26f, 0.02f), 0.01f); b.Fire(V(0, 0.45f, 1.45f), 0.5f, "glow"); Smoke(b, V(0, 3.7f, 0)); }
        for (int n = 0; n < 5; n++) b.M("tint:brick:#b8704a").Cylinder(V(0.8f + b.Range(-0.1f, 0.3f, n), 0, 1.05f + b.Range(-0.1f, 0.25f, 9 + n)), 0.1f, 0.13f, b.Range(0.18f, 0.34f, 20 + n), 9);   // pots
    }

    /// <summary>A charcoal burner's clamp: stacked wood under turf and earth, smoking at the seams.</summary>
    private static void CharcoalClamp(PropBuilder b)
    {
        b.M("ash").Rock(V(0, 0.02f, 0), V(1.4f, 0.1f, 1.4f), b.Seed ^ 5u, 0.12f);
        b.M("dirt").Rock(V(0, 0, 0), V(1.18f, 1.45f, 1.18f), b.Seed, 0.1f, 9, 16, true, true);
        var w = b.M("bark");
        for (int k = 0; k < 14; k++)
        {
            float a = Mathf.Tau * k / 14 + b.Range(-0.1f, 0.1f, k); var o = V(Mathf.Cos(a), 0, Mathf.Sin(a));
            w.Beam(o * 1.24f, o * 1.02f + V(0, b.Range(0.45f, 0.7f, 30 + k), 0), 0.07f, 0.06f, 6);
        }
        b.M("glow:#ff5a14:1.6").Box(V(0.35f, 0.3f, 1.13f), V(0.12f, 0.07f, 0.06f), 0.01f);
        Smoke(b, V(0, 1.6f, 0));
    }

    /// <summary>A brine pan over a low hearth, crusted white, with a heap of raked salt beside it.</summary>
    private static void SaltPan(PropBuilder b)
    {
        b.M("brick").Box(V(-0.25f, 0.22f, 0), V(2.1f, 0.44f, 1.15f), 0.04f); b.M("rust").Box(V(-0.25f, 0.5f, 0), V(2.2f, 0.14f, 1.25f), 0.02f);
        b.M("tint:marble:#b8d0cc").Box(V(-0.25f, 0.58f, 0), V(2.06f, 0.01f, 1.1f)); var s = b.M("tint:snow:#f0ece4");
        s.Rock(V(-1.0f, 0.55f, 0.1f), V(0.3f, 0.07f, 0.42f), b.Seed ^ 7u, 0.3f); s.Rock(V(0.45f, 0.55f, -0.25f), V(0.32f, 0.06f, 0.26f), b.Seed ^ 9u, 0.3f);
        s.Cylinder(V(1.15f, 0, 0.12f), 0.36f, 0.03f, 0.55f, 11); b.M("wood_old").Beam(V(1.1f, 0.05f, 0.55f), V(0.62f, 1.3f, 0.35f), 0.025f, 0.025f, 5);
        if (b.Indoor || b.Object?.Flag("lit") == true) b.M("glow:#ff6a1e:2").Box(V(-0.25f, 0.18f, 0.585f), V(0.5f, 0.16f, 0.02f), 0.01f);
    }

    private static void SaltHeap(PropBuilder b)
    {
        var s = b.M("tint:snow:#f0ece4"); float h = b.Range(0.7f, 1.0f, 1);
        s.Cylinder(V(0, 0, 0), 0.72f, 0.05f, h, 13); s.Cylinder(V(0.4f, 0, 0.35f), 0.36f, 0.03f, h * 0.45f, 10);
        b.M("wood").Beam(V(-0.5f, 0, 0.45f), V(-0.12f, h + 0.45f, 0.05f), 0.025f, 0.025f, 5);
    }

    private static void Smoke(PropBuilder b, Vector3 at)
    {
        var m = Fx.ChimneySmoke(b.Q, b.R(77) * 10f);
        m.Position = at;
        b.Extras.Add(m);
    }

    /// <summary>A block squared for building: drill marks down one face, another on top now and then.</summary>
    private static void StoneBlock(PropBuilder b)
    {
        var st = b.M("tint:marble:#b9b3a5"); var dark = b.M("tint:marble:#7a756b");
        float w = b.Range(1.25f, 1.6f, 1), h = b.Range(0.7f, 0.95f, 2), d = b.Range(0.85f, 1.1f, 3);
        st.Tint = Sh(b.Range(0.88f, 1f, 4)); st.Box(V(0, h * 0.5f, 0), V(w, h, d), 0.05f);
        for (int i = 0; i < 5; i++) dark.Box(V(-w * 0.36f + i * w * 0.18f, h - 0.09f, d * 0.5f), V(0.045f, 0.16f, 0.02f));   // wedge holes along the brink
        if (b.R(5) > 0.55f)
        {
            st.Push(V(b.Range(-0.12f, 0.12f, 6), h, b.Range(-0.05f, 0.05f, 7)), b.Range(-14, 14, 8));
            st.Tint = Sh(0.94f); st.Box(V(0, 0.32f, 0), V(w * 0.78f, 0.62f, d * 0.85f), 0.05f); st.Pop();
        }
        else for (int i = 0; i < 4; i++) dark.Rock(V(b.Range(-0.9f, 0.9f, 20 + i), 0.05f, d * 0.5f + b.Range(0.12f, 0.4f, 30 + i)), V(0.12f, 0.09f, 0.1f), b.Seed + (uint)i);
        st.Tint = Colors.White;
    }

    /// <summary>A quarry crane: mast stepped in crossed sills, a jib with a block on the hook, and the wheel men walk in.</summary>
    private static void Crane(PropBuilder b)
    {
        var post = b.M("tint:wood_old:#ecc79a"); var dark = b.M("wood_dark"); var iron = b.M("iron_dark"); var rope = b.M("straw");
        foreach (float a in new[] { 0f, 90f }) { dark.Push(V(0, 0.14f, 0), a + 45f); dark.Box(Vector3.Zero, V(4.2f, 0.28f, 0.3f), 0.03f); dark.Pop(); }
        const float top = 6.4f;
        post.Beam(V(0, 0.1f, 0), V(0, top, 0), 0.19f, 0.15f, 10);
        for (int i = 0; i < 4; i++)
        {
            float a = Mathf.Pi * 0.25f + i * Mathf.Pi * 0.5f; var foot = V(Mathf.Cos(a) * 1.85f, 0.2f, Mathf.Sin(a) * 1.85f);
            dark.Beam(foot, V(0, 2.7f, 0), 0.1f, 0.09f, 7);
        }
        // jib, strut and stay
        Vector3 heel = V(0.1f, 3.3f, 0), tip = V(3.5f, 6.9f, 0);
        post.Beam(heel, tip, 0.14f, 0.1f, 8); dark.Beam(V(0.1f, 5.6f, 0), heel.Lerp(tip, 0.62f), 0.07f, 0.07f, 6);
        rope.Tint = Sh(0.6f);
        rope.Beam(V(0, top - 0.1f, 0), tip, 0.028f, 0.028f, 5); rope.Beam(V(0, top - 0.1f, 0), V(-1.9f, 1.4f, 0), 0.028f, 0.028f, 5);
        iron.Push(new Transform3D(Basis.FromEuler(V(Mathf.Pi / 2, 0, 0)), tip + V(0, 0, -0.08f))); iron.Cylinder(Vector3.Zero, 0.2f, 0.2f, 0.16f, 12, true, true); iron.Pop();
        // the load, slung in chains
        float hang = 2.3f; rope.Beam(tip + V(0.18f, 0, 0), V(tip.X + 0.18f, hang + 1.35f, 0), 0.03f, 0.03f, 5);
        foreach (int s in new[] { -1, 1 }) iron.Beam(V(tip.X + 0.18f, hang + 1.35f, 0), V(tip.X + 0.18f + s * 0.52f, hang + 0.66f, 0), 0.03f, 0.03f, 5);
        b.M("tint:marble:#b9b3a5").Box(V(tip.X + 0.18f, hang + 0.33f, 0), V(1.15f, 0.66f, 0.8f), 0.05f);
        rope.Tint = Colors.White;
        // treadwheel behind the mast, still while nobody walks in it
        var hub = V(-1.55f, 1.5f, 0); const float r = 1.25f; const int n = 18;
        dark.Beam(hub + V(0, 0, -0.75f), hub + V(0, 0, 0.75f), 0.1f, 0.1f, 8);
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n, a2 = Mathf.Tau * (k + 1) / n;
            Vector3 p0 = V(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0), p1 = V(Mathf.Cos(a2) * r, Mathf.Sin(a2) * r, 0);
            foreach (int s in new[] { -1, 1 })
            {
                post.Beam(hub + p0 + V(0, 0, s * 0.45f), hub + p1 + V(0, 0, s * 0.45f), 0.065f, 0.065f, 5, false);
                if (k % 3 == 0) dark.Beam(hub + V(0, 0, s * 0.45f), hub + p0 + V(0, 0, s * 0.45f), 0.05f, 0.045f, 5);
            }
            post.Beam(hub + p0 * 0.97f + V(0, 0, -0.45f), hub + p0 * 0.97f + V(0, 0, 0.45f), 0.05f, 0.05f, 5, false);
        }
        foreach (int s in new[] { -1, 1 }) { dark.Beam(V(-2.1f, 0.1f, s * 0.68f), hub + V(0, 0.1f, s * 0.68f), 0.09f, 0.08f, 6); dark.Beam(V(-1f, 0.1f, s * 0.68f), hub + V(0, 0.1f, s * 0.68f), 0.09f, 0.08f, 6); }
    }
}
