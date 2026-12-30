using Godot;

namespace DmGame.World;

/// <summary>Ships, drawn afloat: the origin is on the water line, the bow points along +Z.</summary>
public static partial class ProcProps
{
    /// <summary>
    /// What is left of a bridge, between the two stumps of deck the level builder draws. Runs along Z over a gap of three
    /// cells; the origin is on the water line, the anchor posts stand on the banks' last planks.
    /// </summary>
    /// <summary>Height of a ferry's deck over the water it floats on.</summary>
    public const float RaftDeck = 0.3f;

    /// <summary>A raft six metres long (Z) and nearly four wide: logs, a plank deck, a rail down each side, posts that ride the cable.</summary>
    private static void FerryRaft(PropBuilder b)
    {
        var dark = b.M("wood_dark"); var old = b.M("wood_old"); var iron = b.M("iron");
        for (int k = 0; k < 7; k++)
        {
            float x = -1.62f + k * 0.54f, end = 2.86f - 0.12f * ((k * 5) % 3);
            dark.Tint = Sh(0.75f + 0.08f * ((k * 3) % 4));
            dark.Beam(V(x, 0f, -end), V(x, 0f, end), 0.24f, 0.22f, 9);
        }
        for (int k = 0; k < 19; k++)
        {
            old.Tint = Sh(1.35f + 0.1f * ((k * 7) % 5));
            old.Box(V(0.03f * ((k * 5) % 3 - 1), RaftDeck - 0.04f, -2.62f + k * 0.291f), V(3.62f, 0.07f, 0.262f), 0.012f);
        }
        dark.Tint = Sh(0.85f);
        foreach (int s in new[] { -1, 1 })
        {
            float x = s * 1.72f;
            for (int k = 0; k < 4; k++) dark.Box(V(x, RaftDeck + 0.48f, -2.4f + k * 1.6f), V(0.11f, 1.0f, 0.11f), 0.015f);
            old.Box(V(x, RaftDeck + 0.95f, 0), V(0.09f, 0.08f, 5.0f), 0.012f);
            old.Box(V(x, RaftDeck + 0.52f, 0), V(0.06f, 0.07f, 4.9f), 0.01f);
        }
        // the two horns the cable runs through, each with its sheave
        foreach (int s in new[] { -1, 1 })
        {
            dark.Beam(V(1.72f, RaftDeck, s * 1.9f), V(1.72f, RaftDeck + 1.42f, s * 1.9f), 0.1f, 0.085f, 8);
            iron.Beam(V(1.62f, RaftDeck + 1.2f, s * 1.9f), V(1.98f, RaftDeck + 1.2f, s * 1.9f), 0.12f, 0.12f, 10);
        }
        // a coil of rope, a pole laid along the rail
        for (int k = 0; k < 14; k++)
        {
            float a = k * Mathf.Tau / 14, c = (k + 1) * Mathf.Tau / 14;
            old.Tint = Sh(1.15f);
            for (int r = 0; r < 3; r++) old.Beam(V(-1.25f + 0.24f * Mathf.Cos(a), RaftDeck + 0.03f + r * 0.055f, 2.2f + 0.24f * Mathf.Sin(a)), V(-1.25f + 0.24f * Mathf.Cos(c), RaftDeck + 0.03f + r * 0.055f, 2.2f + 0.24f * Mathf.Sin(c)), 0.032f, 0.032f, 5);
        }
        old.Tint = Sh(0.9f);
        old.Beam(V(-1.5f, RaftDeck + 0.06f, -2.3f), V(-1.42f, RaftDeck + 0.06f, 1.7f), 0.035f, 0.03f, 6);
        old.Tint = dark.Tint = Colors.White;
    }

    /// <summary>The cable from post to post over the river; the raft's horns ride on it.</summary>
    private static void FerryCable(PropBuilder b)
    {
        var dark = b.M("wood_dark"); var rope = b.M("wood_old"); var iron = b.M("iron");
        const float reach = 11.2f, side = 1.85f, top = 1.95f, low = 1.5f;
        foreach (int s in new[] { -1, 1 })
        {
            dark.Beam(V(side, -0.8f, s * reach), V(side, top + 0.3f, s * (reach + 0.1f)), 0.19f, 0.16f, 9);
            dark.Beam(V(side, 0.1f, s * (reach + 1.5f)), V(side, top - 0.15f, s * (reach + 0.12f)), 0.09f, 0.08f, 7);   // a strut against the pull
            iron.Cylinder(V(side, top - 0.1f, s * (reach + 0.08f)), 0.21f, 0.21f, 0.16f, 10);
        }
        rope.Tint = Sh(0.55f);
        float Y(float u) => Mathf.Lerp(low, top, Mathf.Pow(Mathf.Abs(u), 2.4f));
        const int n = 28;
        for (int k = 0; k < n; k++)
        {
            float u = k * 2f / n - 1f, v = (k + 1) * 2f / n - 1f;
            rope.Beam(V(side, Y(u), u * reach), V(side, Y(v), v * reach), 0.034f, 0.034f, 6);
        }
        rope.Tint = Colors.White;
    }

    private static void BridgeWreck(PropBuilder b)
    {
        var dark = b.M("wood_dark"); var old = b.M("wood_old"); var iron = b.M("iron");
        // piles that still stand, snapped at different heights and out of true
        foreach (var (x, z, h, lx, lz) in new[] { (-1.15f, -1.9f, 0.95f, 0.10f, 0.12f), (1.2f, -1.6f, 0.35f, -0.2f, 0.05f), (-1.2f, 1.7f, 0.5f, -0.12f, -0.22f), (1.1f, 2.0f, 1.2f, 0.16f, -0.1f) })
        {
            dark.Beam(V(x - lx, -2.4f, z - lz), V(x + lx * h, h, z + lz * h), 0.13f, 0.11f, 7);
            for (int k = 0; k < 3; k++) dark.Beam(V(x + lx * h, h - 0.05f, z + lz * h), V(x + lx * h + 0.07f * (k - 1), h + 0.14f + 0.08f * k, z + lz * h + 0.05f * (1 - k)), 0.045f, 0.004f, 4);   // splinters
        }
        // one length of deck, still on its beams, gone down by one corner
        var slab = new Transform3D(Basis.FromEuler(V(0.42f, 0.16f, -0.24f)), V(0.15f, -0.12f, -0.35f));
        old.Push(slab); dark.Push(slab);
        for (int k = 0; k < 9; k++)
        {
            if (k == 5) continue;
            old.Box(V(0.04f * (k % 3 - 1), 0, -1.25f + k * 0.3f), V(k == 7 ? 1.5f : 2.35f, 0.07f, 0.26f), 0.014f);
        }
        foreach (int s in new[] { -1, 1 }) dark.Box(V(s * 0.9f, -0.15f, 0), V(0.17f, 0.2f, 2.9f), 0.02f);
        old.Pop(); dark.Pop();
        // loose timbers the current has pushed against the piles
        dark.Beam(V(-2.1f, 0.05f, 1.3f), V(0.7f, 0.22f, 2.2f), 0.1f, 0.1f, 7);
        old.Beam(V(-1.7f, 0.02f, -2.1f), V(-0.6f, 0.62f, 0.4f), 0.07f, 0.06f, 6);
        old.Push(new Transform3D(Basis.FromEuler(V(0.03f, 0.8f, 0.05f)), V(-1.75f, 0.03f, -0.5f))); old.Box(V(0, 0, 0), V(0.28f, 0.06f, 1.9f), 0.012f); old.Pop();
        // the chain: post to post, sagging nearly to the water; the other one hangs from its post and is gone
        const float reach = 4.9f, top = 1.95f;
        foreach (int s in new[] { -1, 1 })
            foreach (int x in new[] { -1, 1 })
            {
                dark.Beam(V(x * 1.32f, -0.6f, s * reach), V(x * 1.32f, top + 0.18f, s * (reach + 0.12f)), 0.14f, 0.12f, 8);
                iron.Cylinder(V(x * 1.32f, top - 0.06f, s * (reach + 0.1f)), 0.155f, 0.155f, 0.1f, 9);
            }
        float Sag(float u) => Mathf.Lerp(0.42f, top, Mathf.Pow(Mathf.Abs(u), 1.8f));
        Links(iron, 70, k => { float u = k * 2f - 1f; return V(1.32f + 0.1f * Mathf.Sin(u * 2.6f), Sag(u), u * reach); });
        Links(iron, 24, k => V(-1.32f + 0.25f * k * k, Mathf.Lerp(top, -0.35f, Mathf.Pow(k, 0.72f)), -reach + 1.9f * k));
        static void Links(MeshBuilder iron, int n, System.Func<float, Vector3> at)
        {
            for (int k = 0; k < n; k++)
            {
                Vector3 p = at(k / (float)n), q = at((k + 1f) / n), d = (q - p).Normalized();
                var side = (k % 2 == 0 ? d.Cross(Vector3.Up) : d.Cross(d.Cross(Vector3.Up))).Normalized() * 0.034f;
                iron.Beam(p - d * 0.02f + side, q + d * 0.02f + side, 0.013f, 0.013f, 5);
                iron.Beam(p - d * 0.02f - side, q + d * 0.02f - side, 0.013f, 0.013f, 5);
            }
        }
    }

    /// <summary>A cog: clinker hull with sheer, castles fore and aft, one mast with its square sail furled on the yard.</summary>
    private static void Ship(PropBuilder b)
    {
        const float len = 13.4f, keel = -0.9f, deckY = 1.05f;
        const int stations = 22, strakes = 8;
        var hull = b.M("grain:wood_old:#e0b88a"); var pale = b.M("grain:wood_old:#f6e2c0"); var rope = b.M("straw");
        // half width and rail height along the ship (0 = stern, 1 = stem)
        float Half(float t) => t < 0.45f ? Mathf.Lerp(1.55f, 2.35f, Mathf.Sin(t / 0.45f * Mathf.Pi * 0.5f)) : 2.35f * Mathf.Pow(Mathf.Max(0f, Mathf.Cos((t - 0.45f) / 0.55f * Mathf.Pi * 0.5f)), 0.62f) + 0.05f;
        float Rail(float t) => 1.75f + 1.5f * Mathf.Pow(Mathf.Abs(t - 0.45f) / 0.55f, 2.2f);
        Vector3 P(int sg, float t, float j)   // j: 0 keel .. 1 rail
        {
            float belly = Mathf.Pow(j, 0.42f);
            return V(sg * (Half(t) * belly + 0.03f), Mathf.Lerp(keel, Rail(t), j), -len * 0.5f + t * len + (t > 0.9f ? j * 0.5f * (t - 0.9f) / 0.1f : 0));
        }
        for (int k = 0; k < stations; k++)
        {
            float t0 = (float)k / stations, t1 = (float)(k + 1) / stations;
            for (int s = 0; s < strakes; s++)
            {
                float j0 = (float)s / strakes, j1 = (float)(s + 1) / strakes;
                foreach (int sg in new[] { -1, 1 })
                {
                    Vector3 lap = V(sg * 0.035f, 0, 0);   // each plank overlaps the one below
                    Vector3 a = P(sg, t0, j1), c = P(sg, t1, j1), d = P(sg, t1, Mathf.Max(0, j0 - 0.025f)) + lap, e = P(sg, t0, Mathf.Max(0, j0 - 0.025f)) + lap;
                    hull.Tint = Sh((s == strakes - 2 ? 1.25f : 0.8f) + 0.16f * Hash.F(k / 3, s, b.Seed));
                    Strake(hull, a, c, d, e, s * 0.31f + 0.07f * sg, z0: t0 * len, z1: t1 * len); Strake(hull, c, a, e, d, s * 0.31f, t1 * len, t0 * len);
                }
            }
            foreach (int sg in new[] { -1, 1 })
            {
                pale.Tint = Sh(0.8f);
                pale.Beam(P(sg, t0, 1f) + V(0, 0.04f, 0), P(sg, t1, 1f) + V(0, 0.04f, 0), 0.08f, 0.08f, 6, false);
                hull.Tint = Sh(0.62f);
                hull.Beam(P(sg, t0, 0.62f) + V(sg * 0.05f, 0, 0), P(sg, t1, 0.62f) + V(sg * 0.05f, 0, 0), 0.075f, 0.075f, 5, false);   // wale
                if (k % 2 == 1 && t0 < 0.92f) hull.Beam(P(sg, t0, 0.6f) + V(sg * 0.02f, 0, 0), P(sg, t0, 1f) + V(sg * 0.02f, 0, 0), 0.055f, 0.045f, 5, false);   // ribs
            }
            // deck
            float jd0 = (deckY - keel) / (Rail(t0) - keel), jd1 = (deckY - keel) / (Rail(t1) - keel);
            float w0 = Mathf.Abs(P(1, t0, jd0).X), w1 = Mathf.Abs(P(1, t1, jd1).X), z0 = -len * 0.5f + t0 * len, z1 = -len * 0.5f + t1 * len;
            pale.Tint = Sh(k % 2 == 0 ? 0.92f : 0.82f);
            for (int q = 0; q < 6; q++)
            {
                float f0 = q / 3f - 1f, f1 = (q + 1) / 3f - 1f;
                Strake(pale, V(f1 * w1, deckY, z1), V(f1 * w0, deckY, z0), V(f0 * w0, deckY, z0), V(f0 * w1, deckY, z1), q * 0.37f, z1, z0);
            }
        }
        // one plank's face: edge a-c above, e-d below, texture running from z0 to z1
        static void Strake(MeshBuilder mb, Vector3 a, Vector3 c, Vector3 d, Vector3 e, float u, float z0, float z1)
        {
            var n = (c - a).Cross(e - a).Normalized();
            const float tile = 1f / 2.2f;
            int i0 = mb.Add(a, n, new Vector2(z0 * tile, u)), i1 = mb.Add(c, n, new Vector2(z1 * tile, u)), i2 = mb.Add(d, n, new Vector2(z1 * tile, u + 0.2f)), i3 = mb.Add(e, n, new Vector2(z0 * tile, u + 0.2f));
            mb.Tri(i0, i2, i1); mb.Tri(i0, i3, i2);
        }
        // transom, stem post, rudder
        hull.Tint = Sh(0.78f);
        for (int s = 0; s < strakes; s++)
        {
            float j0 = (float)s / strakes, j1 = (float)(s + 1) / strakes;
            hull.Quad(P(-1, 0, j1), P(1, 0, j1), P(1, 0, j0), P(-1, 0, j0)); hull.Quad(P(1, 0, j1), P(-1, 0, j1), P(-1, 0, j0), P(1, 0, j0));
        }
        hull.Tint = Sh(0.65f);
        hull.Beam(V(0, keel, len * 0.5f - 0.1f), V(0, Rail(1) + 0.75f, len * 0.5f + 0.75f), 0.15f, 0.12f, 8);
        hull.Box(V(0, 0.35f, -len * 0.5f - 0.24f), V(0.12f, 2.5f, 0.5f), 0.03f);
        pale.Beam(V(0, 2.0f, -len * 0.5f - 0.2f), V(0, 3.9f, -len * 0.5f + 1.3f), 0.05f, 0.04f, 6);

        // castles: a raised deck aft with a cabin door, a small one forward
        Castle(0.02f, 0.27f, 2.75f, true);
        Castle(0.8f, 0.93f, 2.55f, false);
        void Castle(float t0, float t1, float y, bool door)
        {
            float z0 = -len * 0.5f + t0 * len, z1 = -len * 0.5f + t1 * len, w0 = Half(t0) + 0.12f, w1 = Half(t1) + 0.12f, mid = (z0 + z1) * 0.5f, half = Mathf.Min(w0, w1);
            pale.Tint = Sh(0.88f);
            pale.Quad(V(-w0, y, z0), V(-w1, y, z1), V(w1, y, z1), V(w0, y, z0)); pale.Quad(V(w0, y, z0), V(w1, y, z1), V(-w1, y, z1), V(-w0, y, z0));
            hull.Tint = Sh(0.72f);
            foreach (int sg in new[] { -1, 1 })
            {
                hull.Beam(V(sg * w0, y, z0), V(sg * w1, y, z1), 0.1f, 0.1f, 6);
                int posts = Mathf.Max(3, Mathf.RoundToInt((z1 - z0) / 0.8f));
                for (int i = 0; i <= posts; i++)
                {
                    float f = (float)i / posts; var foot = V(sg * Mathf.Lerp(w0, w1, f), y, Mathf.Lerp(z0, z1, f));
                    pale.Beam(foot, foot + V(0, 0.75f, 0), 0.045f, 0.04f, 5);
                }
                pale.Beam(V(sg * w0, y + 0.75f, z0), V(sg * w1, y + 0.75f, z1), 0.055f, 0.055f, 6);
            }
            float front = door ? z1 : z0; float wf = door ? w1 : w0;
            hull.Beam(V(-wf, y, front), V(wf, y, front), 0.1f, 0.1f, 6);
            float back = door ? z0 : z1, wb = door ? w0 : w1;
            pale.Beam(V(-wb, y + 0.75f, back), V(wb, y + 0.75f, back), 0.055f, 0.055f, 6);
            if (!door) return;
            hull.Tint = Sh(0.85f);
            hull.Box(V(0, (deckY + y) * 0.5f, front - 0.06f), V(half * 2f - 0.1f, y - deckY, 0.08f), 0.01f);
            pale.Tint = Sh(0.7f); pale.Box(V(-0.5f, deckY + 0.72f, front), V(0.72f, 1.42f, 0.06f), 0.015f);
            b.M("glow:#ffb766:1.2").Box(V(0.75f, deckY + 0.95f, front), V(0.34f, 0.3f, 0.05f));
            for (int i = 0; i < 6; i++) pale.Box(V(1.45f, deckY + 0.14f + i * 0.27f, front + 0.95f - i * 0.17f), V(0.62f, 0.05f, 0.2f), 0.01f);   // steps
        }

        // mast, yard and furled sail, shrouds, pennant
        const float mastZ = 0.35f, top = 10.6f, yard = 8.3f;
        hull.Tint = Sh(1.05f);
        hull.Beam(V(0, deckY - 0.1f, mastZ), V(0, top, mastZ), 0.2f, 0.11f, 10);
        hull.Cylinder(V(0, yard + 0.95f, mastZ), 0.42f, 0.55f, 0.6f, 10, true, false);   // crow's nest
        pale.Tint = Sh(0.85f);
        var brace = new Transform3D(new Basis(Vector3.Up, 0.5f), V(0, yard, mastZ + 0.22f));   // yard braced round, off the pier
        pale.Beam(brace * V(-3.1f, 0, 0), brace * V(3.1f, 0, 0), 0.08f, 0.08f, 8);
        var sail = b.M("tint:canvas:#d8cdb2");
        for (int i = 0; i < 12; i++)
        {
            float x0 = -2.9f + i * 5.8f / 12, x1 = x0 + 5.8f / 12;
            float R0(float x) => 0.17f + 0.06f * Mathf.Sin(x * 5.1f) + 0.05f * (1f - Mathf.Abs(x) / 2.9f);
            sail.Tint = Sh(0.86f + 0.14f * (i & 1));
            sail.Beam(brace * V(x0, -0.2f - R0(x0) * 0.4f, 0), brace * V(x1, -0.2f - R0(x1) * 0.4f, 0), R0(x0), R0(x1), 9, true);
            if (i % 2 == 0) rope.Beam(brace * V(x0, -0.22f, -0.01f), brace * V(x0 + 0.05f, -0.22f, 0.01f), R0(x0) + 0.05f, R0(x0) + 0.05f, 9);
        }
        rope.Tint = Sh(0.55f);
        foreach (int sg in new[] { -1, 1 })
            for (int i = -1; i <= 1; i++)
            {
                float t = 0.5f + (mastZ + i * 0.95f - 0.5f) / len;
                rope.Beam(P(sg, t, 1f), V(sg * 0.12f, yard + 0.8f, mastZ), 0.022f, 0.022f, 4, false);
            }
        rope.Beam(V(0, Rail(1) + 0.6f, len * 0.5f + 0.7f), V(0, top - 0.4f, mastZ), 0.022f, 0.022f, 4, false);
        rope.Beam(V(0, 3.5f, -len * 0.5f), V(0, top - 0.4f, mastZ), 0.022f, 0.022f, 4, false);
        foreach (int sg in new[] { -1, 1 }) rope.Beam(brace * V(sg * 3.05f, 0, 0), V(0, top - 0.5f, mastZ), 0.018f, 0.018f, 4, false);
        var flag = b.M("tint:canvas:" + new[] { "#8e2f2a", "#2f4f7a", "#b0862c", "#3b6a45" }[(int)(b.Seed % 4)]);
        for (int i = 0; i < 5; i++)
        {
            Vector3 A(int n) => V(0.08f + n * 0.34f, top - 0.12f + 0.08f * Mathf.Sin(n * 1.3f), mastZ + 0.1f * Mathf.Sin(n * 1.7f)); float h0 = 0.42f * (1 - i / 5f), h1 = 0.42f * (1 - (i + 1) / 5f) + 0.01f;
            flag.Quad(A(i), A(i + 1), A(i + 1) - V(0, h1, 0), A(i) - V(0, h0, 0)); flag.Quad(A(i + 1), A(i), A(i) - V(0, h0, 0), A(i + 1) - V(0, h1, 0));
        }

        // cargo amidships, a hatch, a coil of rope
        pale.Tint = Sh(0.7f); pale.Box(V(0, deckY + 0.09f, -1.3f), V(1.5f, 0.18f, 1.3f), 0.03f);
        pale.Tint = Sh(0.95f);
        foreach (var (x, z, s) in new[] { (-1.35f, 1.7f, 0.7f), (-0.62f, 1.9f, 0.62f), (-1.3f, 2.5f, 0.6f) }) pale.Box(V(x, deckY + s * 0.5f, z), V(s, s, s), 0.03f);
        hull.Tint = Sh(1.1f);
        foreach (var (x, z) in new[] { (1.35f, 1.6f), (1.45f, 2.25f), (0.85f, 2.0f) }) hull.Cylinder(V(x, deckY, z), 0.26f, 0.26f, 0.78f, 12);
        hull.Tint = Colors.White; pale.Tint = Colors.White; rope.Tint = Colors.White;
    }
}
