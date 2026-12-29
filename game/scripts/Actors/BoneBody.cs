using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// A human skeleton sculpted on the shared rig, with the proportions of the people it once was: it holds their weapons,
/// wears their rags and moves with their animations. Add-on ids: "bones" (all of it) and "bones_jawless" (the lower
/// jaw is gone). Rest space of the male body: metres, +Z front, arms out along X. Meshes are cached per id and palette.
/// </summary>
public static class BoneBody
{
    static readonly Dictionary<string, SkinnedCloth.Piece> Cache = new();
    static readonly int[] Sides = { -1, 1 };
    static Vector3 V(float x, float y, float z) => new(x, y, z);
    // head-bone space → rest space
    static Vector3 P(float x, float y, float z) => new(x, 1.5998f + y, z - 0.0174f);

    public static bool Handles(string id) => id is "bones" or "bones_jawless";

    public static void Build(string id, CharacterRig rig)
    {
        var look = rig.Look;
        string key = $"{id}|{look.Skin.ToHtml()}|{look.EyeGlow.ToHtml()}";
        if (!Cache.TryGetValue(key, out var piece))
        {
            var s = new Sculpt { Cavity = 0.6f, Blend = 0.012f };
            Skull(s, look, id != "bones_jawless");
            Trunk(s, look.Skin);
            Arms(s, look.Skin, rig.Skeleton);
            Legs(s, look.Skin);
            Cache[key] = piece = s.Build(rig.Skeleton);
        }
        rig.AddSkinned(piece, CharMaterials.Painted(0.72f, 0f, 0f, 0.8f, Mathf.Max(1.5f, look.EyeGlowEnergy * 1.5f), look.Grime * 0.6f, 22f), id);
    }

    static void Skull(Sculpt s, ActorLook look, bool jaw)
    {
        const string H = "Head";
        Color bone = look.Skin, pit = new(0.035f, 0.028f, 0.022f), tooth = bone.Lightened(0.12f);
        s.Cell = 0.0042f;
        s.Ball(P(0, 0.132f, -0.012f), V(0.073f, 0.076f, 0.094f), H, bone, 0.02f);                 // braincase
        s.Ball(P(0, 0.118f, 0.046f), V(0.056f, 0.038f, 0.036f), H, bone, 0.02f);                  // forehead
        s.Limb(P(-0.045f, 0.112f, 0.069f), P(0.045f, 0.112f, 0.069f), 0.0105f, 0.0105f, H, bone, 0.012f);   // brow
        s.Ball(P(0, 0.075f, 0.046f), V(0.044f, 0.032f, 0.036f), H, bone, 0.014f);
        s.Ball(P(0, 0.043f, 0.056f), V(0.032f, 0.023f, 0.028f), H, bone, 0.012f);                 // upper jaw
        foreach (int sd in Sides)
        {
            s.Limb(P(sd * 0.043f, 0.071f, 0.062f), P(sd * 0.063f, 0.075f, 0.03f), 0.0105f, 0.0075f, H, bone, 0.01f);   // cheekbone
            s.Limb(P(sd * 0.063f, 0.075f, 0.03f), P(sd * 0.066f, 0.08f, -0.012f), 0.0065f, 0.0065f, H, bone, 0.008f);
            s.Carve(P(sd * 0.0285f, 0.092f, 0.082f), V(0.0195f, 0.0175f, 0.034f), pit, 0.006f, new Basis(Vector3.Back, sd * -0.18f));
            s.Carve(P(sd * 0.079f, 0.1f, 0.034f), V(0.02f, 0.026f, 0.03f), bone.Darkened(0.35f), 0.012f);              // temples
            s.Carve(P(sd * 0.048f, 0.044f, 0.05f), V(0.013f, 0.017f, 0.03f), bone.Darkened(0.4f), 0.01f);             // hollow under the cheek
        }
        s.Carve(P(0, 0.066f, 0.092f), V(0.0095f, 0.0145f, 0.024f), pit, 0.004f);                  // nose
        s.Mesh();
        for (int i = 0; i < 8; i++)
        {
            float a = (i - 3.5f) / 3.5f * 1.05f;
            var at = P(Mathf.Sin(a) * 0.0285f, 0.026f, 0.05f + Mathf.Cos(a) * 0.028f);
            s.Orb(at, V(0.0042f, 0.0075f, 0.0036f), H, tooth);
        }
        if (jaw)
        {
            s.Limb(P(-0.017f, -0.008f, 0.07f), P(0.017f, -0.008f, 0.07f), 0.0125f, 0.0125f, H, bone, 0.01f);
            foreach (int sd in Sides)
            {
                s.Limb(P(sd * 0.017f, -0.007f, 0.069f), P(sd * 0.047f, 0.008f, 0.012f), 0.0115f, 0.0095f, H, bone, 0.01f);
                s.Limb(P(sd * 0.047f, 0.008f, 0.012f), P(sd * 0.054f, 0.066f, 0.002f), 0.0095f, 0.0065f, H, bone, 0.01f);
            }
            s.Mesh();
            for (int i = 0; i < 8; i++)
            {
                float a = (i - 3.5f) / 3.5f;
                s.Orb(P(a * 0.026f, 0.0095f, 0.077f - a * a * 0.024f), V(0.0038f, 0.0068f, 0.0034f), H, tooth.Darkened(0.06f));
            }
        }
        if (look.EyeGlowEnergy > 0f) foreach (int sd in Sides) s.Orb(P(sd * 0.0285f, 0.092f, 0.066f), 0.0062f, H, look.EyeGlow, 1f);
    }

    static string SpineBone(float y) => y > 1.51f ? "neck_01" : y > 1.29f ? "spine_03" : y > 1.165f ? "spine_02" : y > 1.05f ? "spine_01" : "pelvis";
    // the curve of the back: hollow at the loins, full at the shoulders
    static float SpineZ(float y) => -0.052f - 0.022f * Mathf.Sin((y - 1.0f) / 0.5f * Mathf.Pi - 0.6f);

    static void Trunk(Sculpt s, Color bone)
    {
        Color dark = bone.Darkened(0.16f);
        s.Cell = 0.0062f;
        for (float y = 1.0f; y < 1.6f; y += 0.031f)
        {
            float z = SpineZ(y), r = Mathf.Lerp(0.0205f, 0.0135f, (y - 1f) / 0.6f);
            string b = SpineBone(y);
            s.Ball(V(0, y, z), V(r, 0.0125f, r * 0.9f), b, bone, 0.004f);
            s.Limb(V(0, y, z - r * 0.7f), V(0, y - 0.016f, z - r - 0.02f), 0.0062f, 0.0045f, b, dark, 0.005f);
            s.Limb(V(-r - 0.012f, y, z - 0.008f), V(r + 0.012f, y, z - 0.008f), 0.0052f, 0.0052f, b, dark, 0.005f);
        }
        s.Mesh();

        // ribs: from the spine out, round and down to the breastbone; the last three stop short
        float[] half = { 0.066f, 0.093f, 0.111f, 0.122f, 0.128f, 0.13f, 0.127f, 0.119f, 0.106f, 0.09f };
        for (int i = 0; i < half.Length; i++)
        {
            float y0 = 1.478f - i * 0.0285f, back = SpineZ(y0) - 0.004f, front = Mathf.Lerp(0.05f, 0.092f, Mathf.Min(i, 6) / 6f);
            float drop = 0.03f + i * 0.0045f, reach = i < 7 ? 1f : 0.8f - (i - 7) * 0.13f;
            string b = y0 > 1.29f ? "spine_03" : "spine_02";
            foreach (int sd in Sides)
            {
                var pts = new List<Vector3>(); var rad = new List<float>();
                const int n = 11;
                for (int k = 0; k <= n; k++)
                {
                    float t = k / (float)n * reach, a = Mathf.Lerp(0.12f, Mathf.Pi - 0.17f, t);
                    float zc = (back + front) * 0.5f, zr = (front - back) * 0.5f;
                    pts.Add(V(sd * half[i] * Mathf.Pow(Mathf.Sin(a), 0.8f), y0 - drop * Mathf.Sin(t * Mathf.Pi * 0.62f) * 1.6f + (t > 0.72f ? (t - 0.72f) * 0.07f : 0f), zc - zr * Mathf.Cos(a)));
                    rad.Add(k == n && reach < 1f ? 0.0025f : Mathf.Lerp(0.0076f, 0.0062f, t));
                }
                s.Tube(pts, rad, b, bone, 7, null, V(1, 0, 0), 0.75f);
            }
        }
        s.Cell = 0.0065f;
        s.Limb(V(0, 1.445f, 0.05f), V(0, 1.415f, 0.06f), 0.019f, 0.015f, "spine_03", bone, 0.01f);        // breastbone
        s.Limb(V(0, 1.415f, 0.06f), V(0, 1.285f, 0.09f), 0.0135f, 0.0105f, "spine_03", bone, 0.01f);
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "_r" : "_l";
            s.Limb(V(sd * 0.018f, 1.468f, 0.045f), V(sd * 0.1f, 1.484f, 0.035f), 0.0095f, 0.0075f, "clavicle" + n, bone, 0.006f);   // collarbone
            s.Limb(V(sd * 0.1f, 1.484f, 0.035f), V(sd * 0.185f, 1.482f, -0.045f), 0.0075f, 0.0095f, "clavicle" + n, bone, 0.006f);
            s.Ball(V(sd * 0.107f, 1.405f, -0.098f), V(0.043f, 0.064f, 0.0085f), "clavicle" + n, bone, 0.008f, new Basis(Vector3.Up, sd * -0.35f) * new Basis(Vector3.Back, sd * 0.25f));
            s.Limb(V(sd * 0.075f, 1.435f, -0.108f), V(sd * 0.183f, 1.482f, -0.06f), 0.0075f, 0.0105f, "clavicle" + n, bone, 0.008f);   // blade's ridge
        }
        s.Mesh();

        // pelvis: two open wings on the sacrum, closed in front
        s.Ball(V(0, 0.985f, -0.078f), V(0.034f, 0.048f, 0.017f), "pelvis", bone, 0.012f);
        s.Limb(V(-0.03f, 0.915f, 0.022f), V(0.03f, 0.915f, 0.022f), 0.0125f, 0.0125f, "pelvis", bone, 0.01f);
        foreach (int sd in Sides)
        {
            var wing = new Basis(Vector3.Up, sd * -0.75f) * new Basis(Vector3.Right, -0.3f);
            s.Ball(V(sd * 0.086f, 1.012f, -0.036f), V(0.062f, 0.05f, 0.0125f), "pelvis", bone, 0.012f, wing);
            s.Limb(V(sd * 0.05f, 1.05f, -0.07f), V(sd * 0.133f, 1.04f, 0.0f), 0.0095f, 0.0105f, "pelvis", bone, 0.012f);
            s.Ball(V(sd * 0.09f, 0.962f, -0.03f), V(0.027f, 0.029f, 0.028f), "pelvis", bone, 0.014f);      // hip socket
            s.Limb(V(sd * 0.082f, 0.95f, -0.01f), V(sd * 0.026f, 0.917f, 0.022f), 0.0125f, 0.011f, "pelvis", bone, 0.01f);
            s.Limb(V(sd * 0.08f, 0.945f, -0.045f), V(sd * 0.052f, 0.885f, -0.03f), 0.0135f, 0.0125f, "pelvis", bone, 0.01f);
            s.Limb(V(sd * 0.052f, 0.885f, -0.03f), V(sd * 0.024f, 0.908f, 0.018f), 0.011f, 0.0095f, "pelvis", bone, 0.01f);
        }
        s.Mesh();
    }

    static void Arms(Sculpt s, Color bone, Skeleton3D sk)
    {
        Vector3 At(string b) => sk.GetBoneGlobalRest(sk.FindBone(b)).Origin;
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "_r" : "_l", U = "upperarm" + n, L = "lowerarm" + n, Ha = "hand" + n;
            s.Cell = 0.0055f;
            s.Ball(V(sd * 0.21f, 1.457f, -0.065f), V(0.023f, 0.023f, 0.022f), U, bone, 0.01f);
            s.Limb(V(sd * 0.215f, 1.455f, -0.066f), V(sd * 0.275f, 1.455f, -0.067f), 0.017f, 0.0115f, U, bone, 0.012f);
            s.Limb(V(sd * 0.275f, 1.455f, -0.067f), V(sd * 0.43f, 1.455f, -0.072f), 0.0112f, 0.0118f, U, bone, 0.012f);
            s.Limb(V(sd * 0.447f, 1.455f, -0.094f), V(sd * 0.447f, 1.455f, -0.052f), 0.0135f, 0.0135f, U, bone, 0.016f);
            s.Mesh();
            s.Ball(V(sd * 0.468f, 1.455f, -0.092f), V(0.017f, 0.0135f, 0.014f), L, bone, 0.008f);          // elbow
            s.Limb(V(sd * 0.47f, 1.455f, -0.086f), V(sd * 0.69f, 1.455f, -0.086f), 0.0105f, 0.0068f, L, bone, 0.008f);
            s.Limb(V(sd * 0.475f, 1.457f, -0.056f), V(sd * 0.6f, 1.462f, -0.05f), 0.0085f, 0.0078f, L, bone, 0.006f);
            s.Limb(V(sd * 0.6f, 1.462f, -0.05f), V(sd * 0.692f, 1.456f, -0.056f), 0.0078f, 0.0115f, L, bone, 0.006f);
            s.Mesh();
            s.Cell = 0.0044f;
            for (int i = 0; i < 4; i++)
                s.Ball(V(sd * (0.713f + (i % 2) * 0.011f), 1.4545f, -0.045f - i * 0.0125f), V(0.0098f, 0.0088f, 0.0088f), Ha, bone.Darkened(0.05f), 0.004f);
            var wrist = V(sd * 0.724f, 1.454f, -0.065f);
            foreach (var f in new[] { "index", "middle", "ring", "pinky", "thumb" })
            {
                bool th = f == "thumb";
                float r = th ? 0.0078f : f == "pinky" ? 0.0056f : 0.0066f;
                Vector3 a = At($"{f}_01{n}"), b = At($"{f}_02{n}"), c = At($"{f}_03{n}"), d = At($"{f}_04_leaf{n}");
                s.Limb(wrist.Lerp(a, th ? 0.2f : 0.12f), a.Lerp(wrist, 0.06f), r * 0.95f, r, Ha, bone, 0.003f);
                s.Limb(a, b.Lerp(a, 0.08f), r, r * 0.82f, $"{f}_01{n}", bone, 0.0025f);
                s.Limb(b, c.Lerp(b, 0.08f), r * 0.92f, r * 0.75f, $"{f}_02{n}", bone, 0.0025f);
                s.Limb(c, d.Lerp(c, 0.05f), r * 0.82f, r * 0.45f, $"{f}_03{n}", bone, 0.0025f);
            }
            s.Mesh();
        }
    }

    static void Legs(Sculpt s, Color bone)
    {
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "_r" : "_l", T = "thigh" + n, C = "calf" + n, F = "foot" + n, B = "ball" + n;
            float x = sd * 0.1143f;
            s.Cell = 0.0065f;
            s.Ball(V(sd * 0.092f, 0.964f, -0.03f), 0.0215f, T, bone, 0.008f);
            s.Limb(V(sd * 0.095f, 0.962f, -0.032f), V(sd * 0.137f, 0.93f, -0.036f), 0.0135f, 0.0175f, T, bone, 0.012f);
            s.Limb(V(sd * 0.137f, 0.93f, -0.036f), V(sd * 0.127f, 0.8f, -0.03f), 0.0165f, 0.0135f, T, bone, 0.014f);
            s.Limb(V(sd * 0.127f, 0.8f, -0.03f), V(x, 0.59f, -0.034f), 0.0132f, 0.0145f, T, bone, 0.014f);
            foreach (int e in Sides) s.Ball(V(x + e * 0.0185f, 0.564f, -0.042f), V(0.0165f, 0.0195f, 0.0245f), T, bone, 0.012f);
            s.Mesh();
            s.Ball(V(x, 0.562f, 0.001f), V(0.0175f, 0.0195f, 0.0095f), C, bone, 0.004f);                 // kneecap
            s.Ball(V(x, 0.526f, -0.038f), V(0.034f, 0.0135f, 0.0245f), C, bone, 0.012f);
            s.Limb(V(sd * 0.11f, 0.52f, -0.034f), V(sd * 0.111f, 0.36f, -0.034f), 0.0185f, 0.0128f, C, bone, 0.014f);
            s.Limb(V(sd * 0.111f, 0.36f, -0.034f), V(sd * 0.107f, 0.1f, -0.082f), 0.0128f, 0.0145f, C, bone, 0.012f);
            s.Limb(V(sd * 0.142f, 0.51f, -0.052f), V(sd * 0.139f, 0.09f, -0.09f), 0.0075f, 0.0085f, C, bone, 0.004f);   // the thin outer bone
            s.Mesh();
            s.Cell = 0.0052f;
            s.Ball(V(x, 0.066f, -0.078f), V(0.0235f, 0.0195f, 0.027f), F, bone, 0.01f);
            s.Limb(V(x, 0.05f, -0.09f), V(x, 0.026f, -0.125f), 0.0185f, 0.0205f, F, bone, 0.012f);             // heel
            s.Ball(V(x, 0.05f, -0.035f), V(0.029f, 0.0145f, 0.027f), F, bone, 0.01f);
            for (int i = 0; i < 5; i++)
            {
                float u = (i - 2) / 2f * -sd;                       // big toe on the inside
                bool big = i == 0;
                float r = big ? 0.0095f : 0.0062f, len = big ? 0.128f : 0.122f - i * 0.0085f;
                var root = V(x + u * 0.02f, 0.043f, -0.018f); var knuckle = V(x + u * 0.034f, 0.0165f, 0.056f - i * 0.0045f); var tip = V(x + u * 0.037f, 0.009f, len);
                s.Limb(root, knuckle, r * 0.9f, r, F, bone, 0.0035f);
                s.Limb(knuckle.Lerp(tip, 0.06f), tip, r * 0.95f, r * 0.62f, B, bone, 0.0025f);
            }
            s.Mesh();
        }
    }
}
