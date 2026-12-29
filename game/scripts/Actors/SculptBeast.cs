using System;
using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// Animals no CC0 model covers (bears, owlbear, boars, crocodile, centipede), sculpted with <see cref="Sculpt"/> on a
/// skeleton made here and moved by code. Model space: metres, +Y up, +Z forward, feet at y = 0. Every bone rests with
/// an identity basis, so pose rotations are plain body-axis angles. The stride follows the distance the body really
/// travels, so feet do not slide whatever the speed.
/// </summary>
public partial class SculptBeast : Node3D
{
    sealed record Leg(int Upper, int Lower, float Phase, float Side, float Length, bool Sprawl);
    sealed record Wag(int Bone, float Amp, float Lag);

    static readonly Dictionary<string, SkinnedCloth.Piece> Cache = new();

    public Skeleton3D Skeleton = null!;
    public float Height = 1f, Length = 1f;
    readonly List<Leg> _legs = new();
    readonly List<Wag> _wags = new();
    int _chest = -1, _neck = -1, _head = -1, _jaw = -1;
    float _swing = 0.45f, _attack = 1f, _attackLen = 0.6f, _amp, _phase, _t, _limp;
    bool _rears, _dead, _coils;
    int _fore = -1;
    /// <summary>Has no side to fall on (snakes): dying lays the raised part down instead of tipping the body over.</summary>
    public bool Coils => _coils;
    Vector3 _last;
    bool _hasLast;

    // ------------------------------------------------------------------ build

    public static SculptBeast Create(string shape, float size)
    {
        var b = new SculptBeast { Name = "Beast", Skeleton = new Skeleton3D { Name = "Skeleton3D" } };
        b.AddChild(b.Skeleton);
        b.Scale = Vector3.One * size;
        var s = new Sculpt();
        bool fur = shape is not ("crocodile" or "giant_centipede" or "snake" or "giant_snake" or "wasp");
        switch (shape)
        {
            case "brown_bear": case "black_bear": case "owlbear": b.Bear(s, shape); break;
            case "wolf": case "dire_wolf": case "dog": b.Wolf(s, shape); break;
            case "rat": b.Rat(s); break;
            case "snake": case "giant_snake": b.Snake(s, shape); break;
            case "spider": case "wolf_spider": b.Spider(s, shape); break;
            case "wasp": b.Wasp(s); break;
            case "boar": b.Boar(s); break;
            case "crocodile": b.Crocodile(s); break;
            default: b.Centipede(s); break;
        }
        b.Skeleton.ResetBonePoses();
        if (shape is "wolf" or "dire_wolf" or "dog") b.Skeleton.SetBonePoseScale(b._head, Vector3.One * (shape == "dog" ? 1.18f : 1.24f));
        if (!Cache.TryGetValue(shape, out var piece)) Cache[shape] = piece = s.Build(b.Skeleton);
        var mat = fur ? CharMaterials.Painted(0.9f, 0.7f, 0.5f, 0f, 1.2f, 0.1f, 26f) : CharMaterials.Painted(shape == "crocodile" ? 0.62f : 0.35f, 0.05f, 0.2f, 0f, 1.2f, 0.15f, 18f);
        var mi = new MeshInstance3D { Name = "Hide", Mesh = piece.Mesh, Skin = piece.Skin, MaterialOverride = mat };
        b.Skeleton.AddChild(mi);
        mi.Skeleton = mi.GetPathTo(b.Skeleton);
        b.Height *= size; b.Length *= size;
        b._t = (float)GD.RandRange(0.0, 10.0);
        return b;
    }

    readonly Dictionary<string, Vector3> _at = new();

    int Bone(string name, string parent, Vector3 at)
    {
        int i = Skeleton.AddBone(name);
        var from = Vector3.Zero;
        if (parent != "") { Skeleton.SetBoneParent(i, Skeleton.FindBone(parent)); from = _at[parent]; }
        Skeleton.SetBoneRest(i, new Transform3D(Basis.Identity, at - from));
        _at[name] = at;
        return i;
    }

    static Vector3 V(float x, float y, float z) => new(x, y, z);
    static readonly int[] Sides = { -1, 1 };

    void LegBones(string id, string parent, Vector3 hip, Vector3 knee, float phase, int side, bool sprawl = false)
    {
        int u = Bone(id + "_u", parent, hip), l = Bone(id + "_l", id + "_u", knee);
        _legs.Add(new Leg(u, l, phase, side, sprawl ? Mathf.Abs(knee.X - hip.X) + 0.05f : hip.Y, sprawl));
    }

    void Bear(Sculpt s, string shape)
    {
        bool owl = shape == "owlbear";
        Color fur = shape switch { "black_bear" => new("2a2523"), "owlbear" => new("4f3c29"), _ => new("5b3d26") };
        Color light = fur.Lightened(owl ? 0.22f : 0.1f), muzzle = shape == "black_bear" ? new Color("8a6a4c") : fur.Lightened(0.2f), claw = new("2b2622"), black = new(0.04f, 0.035f, 0.035f);
        Height = 1.25f; Length = 2.1f; _rears = true;
        Bone("root", "", Vector3.Zero);
        Bone("hips", "root", V(0, 0.74f, -0.48f));
        _chest = Bone("chest", "hips", V(0, 0.76f, 0.2f));
        _neck = Bone("neck", "chest", V(0, 0.88f, 0.68f));
        _head = Bone("head", "neck", V(0, 0.95f, 0.95f));
        _jaw = Bone("jaw", "head", V(0, 0.87f, 1.04f));
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            LegBones("f" + n, "chest", V(sd * 0.23f, 0.7f, 0.45f), V(sd * 0.25f, 0.37f, 0.47f), sd < 0 ? 0 : Mathf.Pi, sd);
            LegBones("b" + n, "hips", V(sd * 0.2f, 0.68f, -0.52f), V(sd * 0.23f, 0.36f, -0.42f), sd < 0 ? Mathf.Pi : 0, sd);
        }
        s.Cell = 0.021f; s.Blend = 0.09f; s.ShagAmp = owl ? 0.016f : 0.011f; s.ShagFreq = owl ? 15f : 22f; s.ShagStretch = V(1f, 1f, 0.55f);
        s.Ball(V(0, 0.75f, -0.46f), V(0.31f, 0.34f, 0.4f), "hips", fur, 0.1f);
        s.Limb(V(0, 0.7f, -0.3f), V(0, 0.71f, 0.3f), 0.33f, 0.33f, "hips", fur, 0.1f, "chest");
        s.Ball(V(0, 0.76f, 0.38f), V(0.32f, 0.37f, 0.36f), "chest", fur, 0.1f);
        s.Ball(V(0, 1.02f, 0.4f), V(0.19f, 0.14f, 0.25f), "chest", light, 0.1f);          // the shoulder hump
        s.Limb(V(0, 0.84f, 0.58f), V(0, 0.93f, 0.93f), 0.25f, 0.17f, "chest", fur, 0.09f, "neck");
        s.Ball(V(0, 0.8f, -0.87f), 0.06f, "hips", fur, 0.05f);
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            s.Limb(V(sd * 0.22f, 0.72f, 0.44f), V(sd * 0.25f, 0.37f, 0.47f), 0.16f, 0.105f, "f" + n + "_u", fur, 0.07f);
            s.Limb(V(sd * 0.25f, 0.37f, 0.47f), V(sd * 0.25f, 0.09f, 0.46f), 0.105f, 0.088f, "f" + n + "_l", fur.Darkened(0.2f), 0.05f);
            s.Ball(V(sd * 0.25f, 0.06f, 0.53f), V(0.1f, 0.062f, 0.13f), "f" + n + "_l", fur.Darkened(0.3f), 0.04f);
            s.Limb(V(sd * 0.19f, 0.68f, -0.52f), V(sd * 0.23f, 0.36f, -0.42f), 0.2f, 0.115f, "b" + n + "_u", fur, 0.07f);
            s.Limb(V(sd * 0.23f, 0.36f, -0.42f), V(sd * 0.23f, 0.09f, -0.54f), 0.105f, 0.08f, "b" + n + "_l", fur.Darkened(0.2f), 0.05f);
            s.Ball(V(sd * 0.23f, 0.055f, -0.47f), V(0.092f, 0.058f, 0.15f), "b" + n + "_l", fur.Darkened(0.3f), 0.04f);
        }
        s.Mesh();
        s.Cell = 0.0125f; s.Blend = 0.035f; s.ShagAmp = 0.006f; s.ShagFreq = 38f;
        s.Ball(V(0, 0.965f, 0.99f), V(0.165f, 0.15f, 0.175f), "head", owl ? light : fur, 0.05f);
        if (owl)
        {
            foreach (int sd in Sides)
            {
                s.Ball(V(sd * 0.075f, 0.98f, 1.1f), V(0.085f, 0.09f, 0.045f), "head", light.Lightened(0.25f), 0.02f);   // facial discs
                s.Limb(V(sd * 0.09f, 1.08f, 0.99f), V(sd * 0.17f, 1.24f, 0.9f), 0.045f, 0.008f, "head", fur, 0.03f);     // ear tufts
            }
            s.Mesh();
            Color beak = new("c98a2a");
            s.Horn(V(0, 0.95f, 1.12f), V(0, 0.96f, 1.27f), V(0, 0.83f, 1.29f), 0.055f, 0.004f, "head", beak, 7, 9, null, 1f, new Color("3a2a18"));
            s.Horn(V(0, 0.89f, 1.1f), V(0, 0.87f, 1.17f), V(0, 0.85f, 1.21f), 0.038f, 0.006f, "jaw", beak.Darkened(0.25f), 4, 8);
            foreach (int sd in Sides)
            {
                s.Orb(V(sd * 0.075f, 0.99f, 1.135f), 0.034f, "head", new Color("f0b428"), 0.35f);
                s.Orb(V(sd * 0.076f, 0.99f, 1.158f), 0.018f, "head", black);
            }
        }
        else
        {
            s.Limb(V(0, 0.925f, 1.08f), V(0, 0.9f, 1.27f), 0.092f, 0.058f, "head", muzzle, 0.04f);
            s.Limb(V(0, 0.85f, 1.05f), V(0, 0.835f, 1.23f), 0.055f, 0.036f, "jaw", muzzle.Darkened(0.2f), 0.012f);
            foreach (int sd in Sides) s.Ball(V(sd * 0.125f, 1.1f, 0.95f), V(0.052f, 0.056f, 0.03f), "head", fur.Darkened(0.1f), 0.02f);
            s.Mesh();
            s.Orb(V(0, 0.925f, 1.325f), V(0.032f, 0.023f, 0.02f), "head", black);
            foreach (int sd in Sides)
            {
                s.Orb(V(sd * 0.072f, 0.995f, 1.135f), 0.017f, "head", black);
                s.Horn(V(sd * 0.03f, 0.875f, 1.27f), V(sd * 0.032f, 0.855f, 1.28f), V(sd * 0.03f, 0.835f, 1.275f), 0.009f, 0.001f, "head", new Color("e6dcbc"), 3, 5);
            }
        }
        foreach (int sd in Sides)
            for (int c = -1; c <= 1; c++)
            {
                string n = sd < 0 ? "r" : "l";
                s.Horn(V(sd * 0.25f + c * 0.05f, 0.06f, 0.63f), V(sd * 0.25f + c * 0.052f, 0.065f, 0.69f), V(sd * 0.25f + c * 0.054f, 0.015f, 0.715f), 0.014f, 0.002f, "f" + n + "_l", claw, 3, 5);
                s.Horn(V(sd * 0.23f + c * 0.046f, 0.05f, -0.34f), V(sd * 0.23f + c * 0.047f, 0.05f, -0.3f), V(sd * 0.23f + c * 0.048f, 0.012f, -0.285f), 0.012f, 0.002f, "b" + n + "_l", claw, 3, 5);
            }
    }

    void Boar(Sculpt s)
    {
        Color hide = new("4a3a30"), dark = hide.Darkened(0.4f), snout = new("7a5a4e"), ivory = new("e6dcbc"), black = new(0.04f, 0.035f, 0.035f);
        Height = 0.9f; Length = 1.35f; _swing = 0.5f;
        Bone("root", "", Vector3.Zero);
        Bone("hips", "root", V(0, 0.52f, -0.34f));
        _chest = Bone("chest", "hips", V(0, 0.55f, 0.1f));
        _neck = Bone("neck", "chest", V(0, 0.57f, 0.36f));
        _head = Bone("head", "neck", V(0, 0.54f, 0.5f));
        _jaw = Bone("jaw", "head", V(0, 0.45f, 0.56f));
        int tail = Bone("tail", "hips", V(0, 0.6f, -0.58f));
        _wags.Add(new Wag(tail, 0.35f, 0));
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            LegBones("f" + n, "chest", V(sd * 0.13f, 0.42f, 0.24f), V(sd * 0.13f, 0.21f, 0.26f), sd < 0 ? 0 : Mathf.Pi, sd);
            LegBones("b" + n, "hips", V(sd * 0.12f, 0.42f, -0.36f), V(sd * 0.13f, 0.22f, -0.3f), sd < 0 ? Mathf.Pi : 0, sd);
        }
        s.Cell = 0.013f; s.Blend = 0.05f; s.ShagAmp = 0.007f; s.ShagFreq = 34f; s.ShagStretch = V(1f, 1f, 0.45f);
        s.Ball(V(0, 0.52f, -0.34f), V(0.18f, 0.2f, 0.24f), "hips", hide, 0.06f);
        s.Limb(V(0, 0.51f, -0.25f), V(0, 0.53f, 0.15f), 0.2f, 0.225f, "hips", hide, 0.06f, "chest");
        s.Ball(V(0, 0.57f, 0.18f), V(0.2f, 0.25f, 0.23f), "chest", hide, 0.06f);
        s.Limb(V(0, 0.76f, 0.24f), V(0, 0.68f, -0.32f), 0.035f, 0.02f, "chest", dark, 0.03f, "hips");       // bristle ridge
        s.Limb(V(0, 0.57f, 0.3f), V(0, 0.54f, 0.48f), 0.18f, 0.14f, "chest", hide, 0.05f, "neck");
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            s.Limb(V(sd * 0.12f, 0.45f, 0.23f), V(sd * 0.13f, 0.21f, 0.26f), 0.09f, 0.045f, "f" + n + "_u", hide, 0.04f);
            s.Limb(V(sd * 0.13f, 0.21f, 0.26f), V(sd * 0.13f, 0.03f, 0.25f), 0.042f, 0.032f, "f" + n + "_l", dark, 0.02f);
            s.Limb(V(sd * 0.11f, 0.45f, -0.36f), V(sd * 0.13f, 0.22f, -0.3f), 0.11f, 0.05f, "b" + n + "_u", hide, 0.04f);
            s.Limb(V(sd * 0.13f, 0.22f, -0.3f), V(sd * 0.13f, 0.03f, -0.37f), 0.042f, 0.032f, "b" + n + "_l", dark, 0.02f);
        }
        s.Mesh();
        s.Cell = 0.008f; s.Blend = 0.025f; s.ShagAmp = 0.003f; s.ShagFreq = 60f;
        s.Ball(V(0, 0.55f, 0.52f), V(0.115f, 0.12f, 0.13f), "head", hide, 0.04f);
        s.Limb(V(0, 0.52f, 0.58f), V(0, 0.45f, 0.76f), 0.085f, 0.05f, "head", hide.Lerp(snout, 0.4f), 0.03f);
        s.Limb(V(0, 0.43f, 0.57f), V(0, 0.405f, 0.7f), 0.045f, 0.028f, "jaw", snout.Darkened(0.2f), 0.01f);
        foreach (int sd in Sides) s.Limb(V(sd * 0.08f, 0.63f, 0.48f), V(sd * 0.14f, 0.74f, 0.44f), 0.036f, 0.008f, "head", dark, 0.015f);
        s.Mesh(); s.ShagAmp = 0;
        s.Orb(V(0, 0.448f, 0.808f), V(0.046f, 0.042f, 0.014f), "head", snout);
        foreach (int sd in Sides)
        {
            s.Orb(V(sd * 0.018f, 0.45f, 0.82f), V(0.008f, 0.011f, 0.005f), "head", black);
            s.Orb(V(sd * 0.082f, 0.575f, 0.61f), 0.012f, "head", black);
            s.Horn(V(sd * 0.04f, 0.43f, 0.7f), V(sd * 0.1f, 0.44f, 0.74f), V(sd * 0.085f, 0.54f, 0.73f), 0.013f, 0.0015f, "head", ivory, 6, 7);
        }
        s.Tube(new[] { V(0, 0.6f, -0.56f), V(0, 0.55f, -0.64f), V(0, 0.43f, -0.66f) }, new[] { 0.014f, 0.01f, 0.016f }, "tail", dark);
    }

    void Crocodile(Sculpt s)
    {
        Color back = new("4c5438"), belly = new("a89f74"), dark = back.Darkened(0.35f), ivory = new("e6dcbc");
        Height = 0.55f; Length = 3.2f; _swing = 0.5f;
        Bone("root", "", Vector3.Zero);
        Bone("hips", "root", V(0, 0.27f, -0.4f));
        _chest = Bone("chest", "hips", V(0, 0.27f, 0.15f));
        _neck = Bone("neck", "chest", V(0, 0.27f, 0.55f));
        _head = Bone("head", "neck", V(0, 0.28f, 0.75f));
        _jaw = Bone("jaw", "head", V(0, 0.23f, 0.82f));
        _wags.Add(new Wag(_chest, 0.12f, 0f));
        string prev = "hips";
        for (int i = 0; i < 5; i++)
        {
            int t = Bone("tail" + i, prev, V(0, 0.25f - i * 0.03f, -0.65f - i * 0.26f));
            _wags.Add(new Wag(t, 0.13f + 0.04f * i, 0.6f + i * 0.55f));
            prev = "tail" + i;
        }
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            LegBones("f" + n, "chest", V(sd * 0.17f, 0.24f, 0.38f), V(sd * 0.38f, 0.2f, 0.36f), sd < 0 ? 0 : Mathf.Pi, sd, true);
            LegBones("b" + n, "hips", V(sd * 0.17f, 0.24f, -0.45f), V(sd * 0.4f, 0.22f, -0.42f), sd < 0 ? Mathf.Pi : 0, sd, true);
        }
        s.Cell = 0.016f; s.Blend = 0.05f; s.ShagAmp = 0.004f; s.ShagFreq = 26f;
        s.Limb(V(0, 0.27f, -0.5f), V(0, 0.27f, 0.4f), 0.18f, 0.19f, "hips", back, 0.06f, "chest");
        s.Ball(V(0, 0.2f, -0.05f), V(0.19f, 0.11f, 0.6f), "hips", belly, 0.03f);
        s.Limb(V(0, 0.27f, 0.4f), V(0, 0.28f, 0.74f), 0.17f, 0.13f, "chest", back, 0.05f, "neck");
        for (int i = 0; i < 5; i++)
        {
            float r0 = 0.165f - i * 0.03f, r1 = i == 4 ? 0.012f : 0.165f - (i + 1) * 0.03f;
            s.Limb(V(0, 0.25f - i * 0.03f, -0.55f - i * 0.26f), V(0, 0.22f - i * 0.03f, -0.83f - i * 0.26f), r0, r1, i == 0 ? "hips" : "tail" + (i - 1), back, 0.05f, "tail" + i);
        }
        foreach (int sd in Sides)
            foreach (var (id, z, kx, ky) in new[] { ("f", 0.37f, 0.38f, 0.2f), ("b", -0.43f, 0.4f, 0.22f) })
            {
                string n = id + (sd < 0 ? "r" : "l");
                s.Limb(V(sd * 0.14f, 0.24f, z), V(sd * kx, ky, z), 0.09f, 0.055f, n + "_u", back, 0.04f);
                s.Limb(V(sd * kx, ky, z), V(sd * (kx + 0.04f), 0.04f, z + 0.03f), 0.055f, 0.04f, n + "_l", back, 0.03f);
                s.Ball(V(sd * (kx + 0.05f), 0.03f, z + 0.09f), V(0.065f, 0.026f, 0.1f), n + "_l", dark, 0.02f);
            }
        s.Mesh();
        s.Cell = 0.011f; s.Blend = 0.025f; s.ShagAmp = 0.002f;
        s.Ball(V(0, 0.29f, 0.82f), V(0.14f, 0.085f, 0.15f), "head", back, 0.04f);
        s.Limb(V(0, 0.285f, 0.9f), V(0, 0.27f, 1.33f), 0.095f, 0.052f, "head", back, 0.03f);
        s.Ball(V(0, 0.29f, 1.35f), V(0.055f, 0.04f, 0.05f), "head", back, 0.02f);
        foreach (int sd in Sides) s.Ball(V(sd * 0.07f, 0.365f, 0.86f), 0.036f, "head", back, 0.02f);
        s.Mesh();
        s.Limb(V(0, 0.2f, 0.82f), V(0, 0.2f, 1.32f), 0.085f, 0.045f, "jaw", belly, 0.02f);
        s.Mesh();
        foreach (int sd in Sides)
        {
            s.Orb(V(sd * 0.088f, 0.378f, 0.873f), 0.02f, "head", new Color("d8b83a"), 0.3f);
            s.Orb(V(sd * 0.1f, 0.38f, 0.88f), V(0.007f, 0.017f, 0.012f), "head", new Color(0.03f, 0.03f, 0.03f));
            for (int i = 0; i < 9; i++)
            {
                float z = 0.94f + i * 0.047f, x = Mathf.Lerp(0.086f, 0.05f, i / 8f);
                s.Horn(V(sd * x, 0.25f, z), V(sd * x * 1.06f, 0.225f, z), V(sd * x * 1.04f, 0.2f, z), 0.009f, 0.001f, "head", ivory, 2, 5);
            }
        }
        // two rows of scutes down the back and one down the tail
        for (int i = 0; i < 13; i++)
            foreach (int sd in Sides)
            {
                float z = 0.5f - i * 0.085f;
                s.Horn(V(sd * 0.055f, 0.43f, z), V(sd * 0.058f, 0.47f, z - 0.01f), V(sd * 0.06f, 0.488f, z - 0.035f), 0.03f, 0.004f, z > -0.1f ? "chest" : "hips", dark, 2, 5);
            }
        for (int i = 0; i < 5; i++)
            for (int k = 0; k < 2; k++)
            {
                float z = -0.68f - i * 0.26f - k * 0.13f, y = 0.38f - (i + k * 0.5f) * 0.06f;
                s.Horn(V(0, y, z), V(0, y + 0.04f, z - 0.02f), V(0, y + 0.055f, z - 0.05f), 0.03f, 0.004f, "tail" + i, dark, 2, 5);
            }
    }

    void Centipede(Sculpt s)
    {
        Color shell = new("5a2618"), edge = new("a8481c"), leg = new("c8862c"), black = new(0.04f, 0.03f, 0.03f);
        Height = 0.3f; Length = 1.5f; _swing = 0.4f;
        const int N = 13; const float Step = 0.105f;
        Bone("root", "", Vector3.Zero);
        string prev = "root";
        for (int i = 0; i < N; i++)
        {
            float z = 0.6f - i * Step;
            int b = Bone("seg" + i, prev, V(0, 0.13f, z));
            if (i == 0) _head = b; else _wags.Add(new Wag(b, 0.16f, i * 0.75f));
            prev = "seg" + i;
        }
        _jaw = -1;
        s.Cell = 0.0085f; s.Blend = 0.02f; s.Cavity = 0.7f;
        for (int i = 0; i < N; i++)
        {
            float z = 0.6f - i * Step, w = i == 0 ? 0.075f : Mathf.Lerp(0.088f, 0.055f, i / (float)(N - 1));
            s.Ball(V(0, 0.135f, z), V(w, 0.042f, Step * 0.62f), "seg" + i, i % 2 == 0 ? shell : shell.Lightened(0.07f), 0.006f);
            s.Ball(V(0, 0.112f, z), V(w * 0.8f, 0.035f, Step * 0.55f), "seg" + i, edge, 0.006f);
        }
        s.Mesh();
        for (int i = 1; i < N; i++)
            foreach (int sd in Sides)
            {
                float z = 0.6f - i * Step, w = Mathf.Lerp(0.088f, 0.055f, i / (float)(N - 1)), back = i > N - 3 ? -0.07f : 0f;
                string id = $"s{i}{(sd < 0 ? "r" : "l")}";
                LegBones(id, "seg" + i, V(sd * w * 0.85f, 0.12f, z), V(sd * (w + 0.085f), 0.17f, z + back * 0.5f), i * 0.9f + (sd < 0 ? 0 : Mathf.Pi), sd, true);
                s.Tube(new[] { V(sd * w * 0.8f, 0.115f, z), V(sd * (w + 0.085f), 0.17f, z + back * 0.5f) }, new[] { 0.013f, 0.01f }, id + "_u", leg, 5);
                s.Tube(new[] { V(sd * (w + 0.085f), 0.17f, z + back * 0.5f), V(sd * (w + 0.15f), 0.004f, z + back) }, new[] { 0.01f, 0.003f }, id + "_l", leg.Darkened(0.25f), 5);
            }
        foreach (int sd in Sides)
        {
            s.Horn(V(sd * 0.05f, 0.11f, 0.64f), V(sd * 0.085f, 0.1f, 0.72f), V(sd * 0.015f, 0.09f, 0.74f), 0.018f, 0.002f, "seg0", black, 6, 7);
            s.Tube(new[] { V(sd * 0.03f, 0.15f, 0.65f), V(sd * 0.1f, 0.24f, 0.76f), V(sd * 0.19f, 0.22f, 0.92f) }, new[] { 0.008f, 0.006f, 0.002f }, "seg0", edge, 5);
            s.Orb(V(sd * 0.045f, 0.16f, 0.645f), 0.012f, "seg0", black);
        }
    }

    // ------------------------------------------------------------------ motion

    /// <summary>Bite or swipe: jaw, head and (for bears) a short rear, over <paramref name="seconds"/>.</summary>
    public void Strike(float seconds) { _attack = 0f; _attackLen = Mathf.Max(0.2f, seconds); }

    public void SetDead(bool dead) => _dead = dead;

    void Rot(int bone, float x, float y, float z)
    {
        if (bone >= 0) Skeleton.SetBonePoseRotation(bone, Quaternion.FromEuler(new Vector3(x, y, z)));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (dt <= 0f) return;
        _t += dt;
        // how far the body really went (the parent moves us); a jump is a teleport, not a stride
        var here = GlobalPosition;
        float moved = _hasLast ? new Vector2(here.X - _last.X, here.Z - _last.Z).Length() : 0f;
        if (moved > 1.5f) moved = 0f;
        _last = here; _hasLast = true;
        float speed = moved / dt;
        _amp = Mathf.MoveToward(_amp, _dead ? 0f : Mathf.Clamp(speed / 0.8f, 0f, 1f), dt * 5f);
        _limp = Mathf.MoveToward(_limp, _dead ? 1f : 0f, dt * 2.5f);
        float legLen = _legs.Count > 0 ? _legs[0].Length * Scale.X : 1f;
        _phase += Mathf.Tau * moved / Mathf.Max(4f * legLen * Mathf.Sin(_swing), 0.05f);
        if (_phase > Mathf.Tau * 64f) _phase -= Mathf.Tau * 64f;

        if (_attack < 1f) _attack = Mathf.Min(1f, _attack + dt / _attackLen);
        float wind = _attack < 1f ? Mathf.Sin(Mathf.Clamp(_attack / 0.35f, 0f, 1f) * Mathf.Pi) : 0f;         // draw back
        float snap = _attack is > 0.25f and < 1f ? Mathf.Sin((_attack - 0.25f) / 0.75f * Mathf.Pi) : 0f;     // and strike
        float alive = 1f - _limp, breath = Mathf.Sin(_t * 1.7f) * 0.018f * alive, look = Mathf.Sin(_t * 0.43f) * Mathf.Sin(_t * 0.19f) * 0.35f * (1f - _amp) * alive;

        foreach (var l in _legs)
        {
            float ph = _phase + l.Phase, sw = Mathf.Sin(ph) * _swing * _amp, lift = Mathf.Max(0f, -Mathf.Cos(ph)) * _amp;
            if (l.Sprawl)
            {
                // swings in the ground plane and lifts at the hip; dead legs fold in
                Rot(l.Upper, 0, l.Side * sw, l.Side * (lift * 0.45f + _limp * 0.5f));
                Rot(l.Lower, 0, 0, l.Side * -_limp * 1.1f);
            }
            else
            {
                bool front = _rears && l.Upper == _legs[l.Side < 0 ? 0 : 2].Upper;
                float swipe = front ? (-wind * 0.5f - snap * 0.9f) * (l.Side > 0 ? 1f : 0.45f) : 0f;
                Rot(l.Upper, sw + swipe + _limp * 0.35f, 0, 0);
                Rot(l.Lower, lift * 0.95f + (front ? snap * 0.35f : 0f) + _limp * 0.5f, 0, 0);
            }
        }
        foreach (var w in _wags) Rot(w.Bone, 0, Mathf.Sin((_amp > 0.05f ? _phase : _t * 0.9f) - w.Lag) * w.Amp * Mathf.Lerp(0.3f, 1f, _amp) * alive, 0);
        if (_wags.Count == 0 || _wags[0].Bone != _chest) Rot(_chest, breath - (_rears ? wind * 0.12f + snap * 0.16f : 0f), 0, Mathf.Sin(_phase) * 0.035f * _amp);
        Rot(_neck, breath + 0.05f * Mathf.Sin(_phase * 2f) * _amp - wind * 0.25f + snap * 0.15f + _limp * (_coils ? 0.05f : 0.25f), look * 0.5f, 0);
        if (_coils) Rot(_fore, _limp * 1.32f - wind * 0.35f + snap * 0.75f, 0, 0);   // draws the raised part back, then throws it forward
        Rot(_head, -wind * 0.2f + snap * 0.2f + _limp * 0.1f, look * 0.6f, 0);
        BeatWings();
        Rot(_jaw, (Mathf.Max(wind, snap) * 0.55f) + _limp * 0.25f + Mathf.Max(0f, breath) * 1.5f, 0, 0);
    }
}
