using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>Wolves and dogs, rats, snakes and spiders. Same conventions as the rest of <see cref="SculptBeast"/>.</summary>
public partial class SculptBeast
{
    static readonly Color Black = new(0.04f, 0.035f, 0.035f), Ivory = new("e6dcbc");

    void Wolf(Sculpt s, string shape)
    {
        bool dire = shape == "dire_wolf", dog = shape == "dog";
        Color coat = dire ? new("2b2928") : dog ? new("4c3421") : new("544e43");
        Color back = coat.Darkened(dire ? 0.35f : 0.3f), pale = dire ? new("4a4541") : dog ? new("7d6244") : new("8b8270"), nose = Black;
        Height = 1.0f; Length = 1.45f; _swing = 0.5f;
        Bone("root", "", Vector3.Zero);
        Bone("hips", "root", V(0, 0.68f, -0.34f));
        _chest = Bone("chest", "hips", V(0, 0.68f, 0.05f));
        _neck = Bone("neck", "chest", V(0, 0.76f, 0.3f));
        _head = Bone("head", "neck", V(0, 0.92f, 0.5f));
        _jaw = Bone("jaw", "head", V(0, 0.895f, 0.57f));
        _wags.Add(new Wag(Bone("tail0", "hips", V(0, 0.71f, -0.5f)), 0.16f, 0f));
        _wags.Add(new Wag(Bone("tail1", "tail0", V(0, 0.58f, -0.68f)), 0.22f, 0.7f));
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            LegBones("f" + n, "chest", V(sd * 0.085f, 0.6f, 0.19f), V(sd * 0.09f, 0.34f, 0.15f), sd < 0 ? 0 : Mathf.Pi, sd);
            LegBones("b" + n, "hips", V(sd * 0.08f, 0.62f, -0.36f), V(sd * 0.09f, 0.37f, -0.28f), sd < 0 ? Mathf.Pi : 0, sd);
        }
        s.Cell = 0.0125f; s.Blend = 0.05f; s.ShagAmp = dog ? 0.004f : dire ? 0.012f : 0.008f; s.ShagFreq = 32f; s.ShagStretch = V(1f, 1f, 0.4f);
        s.Ball(V(0, 0.67f, -0.35f), V(0.105f, 0.135f, 0.17f), "hips", coat, 0.05f);
        s.Limb(V(0, 0.675f, -0.3f), V(0, 0.66f, 0.06f), 0.1f, 0.13f, "hips", coat, 0.05f, "chest");
        s.Ball(V(0, 0.62f, 0.14f), V(0.125f, 0.175f, 0.2f), "chest", coat, 0.05f);
        s.Ball(V(0, 0.53f, 0.1f), V(0.075f, 0.07f, 0.2f), "chest", pale, 0.04f);
        s.Ball(V(0, 0.75f, 0.22f), V(0.115f, 0.13f, 0.16f), "chest", coat, 0.05f);                     // shoulders
        s.Limb(V(0, 0.8f, 0.2f), V(0, 0.77f, -0.4f), 0.05f, 0.04f, "chest", back, 0.05f, "hips");      // dark saddle
        s.Limb(V(0, 0.75f, 0.25f), V(0, 0.91f, 0.45f), dog ? 0.105f : 0.135f, 0.088f, "chest", coat, 0.05f, "neck");
        s.Limb(V(0, 0.66f, 0.31f), V(0, 0.83f, 0.47f), 0.08f, 0.06f, "chest", pale, 0.04f, "neck");    // throat
        s.Limb(V(0, 0.9f, 0.32f), V(0, 0.98f, 0.45f), 0.045f, 0.035f, "neck", back, 0.04f);
        s.Limb(V(0, 0.72f, -0.48f), V(0, 0.58f, -0.68f), 0.045f, 0.062f, "tail0", coat, 0.04f);
        s.Limb(V(0, 0.58f, -0.68f), V(0, 0.4f, -0.76f), 0.06f, 0.018f, "tail1", back, 0.03f);
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            s.Limb(V(sd * 0.085f, 0.62f, 0.19f), V(sd * 0.09f, 0.34f, 0.15f), 0.07f, 0.037f, "f" + n + "_u", coat, 0.04f);
            s.Limb(V(sd * 0.09f, 0.34f, 0.15f), V(sd * 0.09f, 0.05f, 0.18f), 0.035f, 0.025f, "f" + n + "_l", pale, 0.02f);
            s.Ball(V(sd * 0.09f, 0.03f, 0.205f), V(0.036f, 0.028f, 0.052f), "f" + n + "_l", pale, 0.015f);
            s.Limb(V(sd * 0.075f, 0.63f, -0.37f), V(sd * 0.09f, 0.38f, -0.27f), 0.105f, 0.046f, "b" + n + "_u", coat, 0.04f);
            s.Limb(V(sd * 0.09f, 0.38f, -0.27f), V(sd * 0.09f, 0.22f, -0.42f), 0.042f, 0.027f, "b" + n + "_l", coat, 0.02f);
            s.Limb(V(sd * 0.09f, 0.22f, -0.42f), V(sd * 0.09f, 0.04f, -0.39f), 0.026f, 0.024f, "b" + n + "_l", pale, 0.015f);
            s.Ball(V(sd * 0.09f, 0.028f, -0.365f), V(0.034f, 0.026f, 0.05f), "b" + n + "_l", pale, 0.015f);
        }
        s.Mesh();
        s.Cell = 0.0068f; s.Blend = 0.022f; s.ShagAmp = dog ? 0.0015f : 0.003f; s.ShagFreq = 70f;
        s.Ball(V(0, 0.945f, 0.525f), V(0.074f, 0.068f, 0.085f), "head", coat, 0.03f);
        foreach (int sd in Sides) s.Ball(V(sd * 0.05f, 0.915f, 0.505f), V(0.042f, 0.05f, 0.05f), "head", pale, 0.03f);   // cheek ruff
        s.Limb(V(0, 0.99f, 0.48f), V(0, 0.965f, 0.6f), 0.034f, 0.022f, "head", back, 0.03f);
        s.Limb(V(0, 0.927f, 0.59f), V(0, 0.905f, 0.752f), 0.043f, 0.0265f, "head", coat.Lerp(pale, 0.35f), 0.022f);
        foreach (int sd in Sides)
        {
            if (dog) s.Limb(V(sd * 0.055f, 0.995f, 0.505f), V(sd * 0.095f, 0.935f, 0.52f), 0.024f, 0.017f, "head", back, 0.012f);
            else s.Limb(V(sd * 0.042f, 0.99f, 0.5f), V(sd * 0.057f, 1.075f, 0.485f), 0.029f, 0.005f, "head", back, 0.014f);
        }
        s.Mesh();
        s.Limb(V(0, 0.886f, 0.59f), V(0, 0.872f, 0.722f), 0.026f, 0.0165f, "jaw", pale, 0.01f);
        s.Mesh(); s.ShagAmp = 0;
        s.Orb(V(0, 0.915f, 0.776f), V(0.0165f, 0.0135f, 0.012f), "head", nose);
        foreach (int sd in Sides)
        {
            s.Orb(V(sd * 0.04f, 0.957f, 0.602f), 0.0115f, "head", dire ? new Color("ff7a28") : dog ? new Color("5a3416") : new Color("d8a234"), dire ? 0.8f : 0.12f);
            s.Orb(V(sd * 0.0425f, 0.9575f, 0.6115f), 0.0055f, "head", Black);
            s.Horn(V(sd * 0.018f, 0.89f, 0.742f), V(sd * 0.019f, 0.876f, 0.745f), V(sd * 0.018f, 0.862f, 0.741f), 0.0052f, 0.0008f, "head", Ivory, 3, 5);
            for (int i = 0; i < 4; i++) s.Horn(V(sd * (0.022f + i * 0.0025f), 0.893f, 0.72f - i * 0.022f), V(sd * (0.022f + i * 0.0025f), 0.886f, 0.72f - i * 0.022f), V(sd * (0.022f + i * 0.0025f), 0.88f, 0.72f - i * 0.022f), 0.004f, 0.0008f, "head", Ivory, 2, 4);
            s.Horn(V(sd * 0.013f, 0.878f, 0.727f), V(sd * 0.0135f, 0.89f, 0.731f), V(sd * 0.013f, 0.902f, 0.729f), 0.0042f, 0.0008f, "jaw", Ivory, 3, 5);
        }
    }

    /// <summary>Drawn at the size of a giant rat: the body is 0.6 m, the tail nearly as long again.</summary>
    void Rat(Sculpt s)
    {
        Color coat = new("54463a"), belly = new("8a7868"), skin = new("a8776a");
        Height = 0.34f; Length = 0.75f; _swing = 0.6f;
        Bone("root", "", Vector3.Zero);
        Bone("hips", "root", V(0, 0.16f, -0.15f));
        _chest = Bone("chest", "hips", V(0, 0.15f, 0.08f));
        _neck = Bone("neck", "chest", V(0, 0.16f, 0.2f));
        _head = Bone("head", "neck", V(0, 0.165f, 0.27f));
        _jaw = Bone("jaw", "head", V(0, 0.142f, 0.31f));
        string prev = "hips";
        for (int i = 0; i < 4; i++) { string t = "tail" + i; _wags.Add(new Wag(Bone(t, prev, V(0, 0.1f - i * 0.024f, -0.27f - i * 0.13f)), 0.14f + i * 0.05f, i * 0.8f)); prev = t; }
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            LegBones("f" + n, "chest", V(sd * 0.055f, 0.12f, 0.14f), V(sd * 0.068f, 0.06f, 0.14f), sd < 0 ? 0 : Mathf.Pi, sd);
            LegBones("b" + n, "hips", V(sd * 0.075f, 0.14f, -0.15f), V(sd * 0.1f, 0.075f, -0.1f), sd < 0 ? Mathf.Pi : 0, sd);
        }
        s.Cell = 0.0085f; s.Blend = 0.03f; s.ShagAmp = 0.005f; s.ShagFreq = 60f; s.ShagStretch = V(1f, 1f, 0.45f);
        s.Ball(V(0, 0.16f, -0.12f), V(0.108f, 0.122f, 0.16f), "hips", coat, 0.04f);
        s.Ball(V(0, 0.1f, -0.06f), V(0.075f, 0.055f, 0.17f), "hips", belly, 0.03f);
        s.Ball(V(0, 0.15f, 0.07f), V(0.086f, 0.095f, 0.14f), "chest", coat, 0.04f);
        s.Limb(V(0, 0.155f, 0.14f), V(0, 0.165f, 0.25f), 0.074f, 0.055f, "chest", coat, 0.03f, "neck");
        foreach (int sd in Sides)
        {
            string n = sd < 0 ? "r" : "l";
            s.Limb(V(sd * 0.055f, 0.12f, 0.14f), V(sd * 0.068f, 0.06f, 0.14f), 0.034f, 0.02f, "f" + n + "_u", coat, 0.02f);
            s.Limb(V(sd * 0.068f, 0.06f, 0.14f), V(sd * 0.068f, 0.014f, 0.155f), 0.016f, 0.0105f, "f" + n + "_l", skin, 0.01f);
            s.Ball(V(sd * 0.068f, 0.01f, 0.172f), V(0.015f, 0.009f, 0.025f), "f" + n + "_l", skin, 0.008f);
            s.Limb(V(sd * 0.072f, 0.14f, -0.15f), V(sd * 0.1f, 0.075f, -0.1f), 0.064f, 0.034f, "b" + n + "_u", coat, 0.03f);
            s.Limb(V(sd * 0.1f, 0.075f, -0.1f), V(sd * 0.1f, 0.018f, -0.15f), 0.024f, 0.013f, "b" + n + "_l", coat, 0.012f);
            s.Ball(V(sd * 0.1f, 0.011f, -0.115f), V(0.017f, 0.01f, 0.046f), "b" + n + "_l", skin, 0.01f);
        }
        s.Mesh();
        s.Cell = 0.0052f; s.Blend = 0.015f; s.ShagAmp = 0.002f; s.ShagFreq = 110f;
        s.Ball(V(0, 0.17f, 0.285f), V(0.054f, 0.053f, 0.07f), "head", coat, 0.02f);
        s.Limb(V(0, 0.162f, 0.32f), V(0, 0.147f, 0.405f), 0.04f, 0.0145f, "head", coat.Lerp(belly, 0.3f), 0.02f);
        s.Mesh();
        s.Limb(V(0, 0.136f, 0.315f), V(0, 0.133f, 0.375f), 0.02f, 0.01f, "jaw", belly, 0.008f);
        foreach (int sd in Sides) s.Ball(V(sd * 0.048f, 0.222f, 0.262f), V(0.03f, 0.033f, 0.007f), "head", skin, 0.004f, new Basis(Vector3.Up, sd * 0.5f));
        s.Mesh(); s.ShagAmp = 0;
        s.Orb(V(0, 0.149f, 0.42f), 0.0085f, "head", skin.Darkened(0.2f));
        foreach (int sd in Sides)
        {
            s.Orb(V(sd * 0.036f, 0.186f, 0.332f), 0.0095f, "head", new Color(0.12f, 0.02f, 0.02f), 0.05f);
            s.Horn(V(sd * 0.004f, 0.135f, 0.408f), V(sd * 0.004f, 0.125f, 0.411f), V(sd * 0.004f, 0.115f, 0.406f), 0.0042f, 0.0022f, "head", new Color("d8b060"), 3, 5);
            for (int i = 0; i < 3; i++) s.Tube(new[] { V(sd * 0.014f, 0.148f + i * 0.004f, 0.395f), V(sd * 0.06f, 0.142f + i * 0.014f, 0.405f), V(sd * 0.098f, 0.13f + i * 0.022f, 0.392f) }, new[] { 0.0009f, 0.0008f, 0.0004f }, "head", belly, 3);
        }
        for (int i = 0; i < 4; i++)
        {
            float r0 = 0.0175f - i * 0.0038f, r1 = i == 3 ? 0.0015f : 0.0175f - (i + 1) * 0.0038f;
            s.Tube(new[] { V(0, 0.1f - i * 0.024f, -0.25f - i * 0.13f), V(0, 0.1f - (i + 1) * 0.024f, -0.27f - (i + 1) * 0.13f) }, new[] { r0, r1 }, "tail" + i, skin.Darkened(0.12f), 7);
        }
    }

    /// <summary>Body in slow curves on the ground, the fore part raised to strike.</summary>
    void Snake(Sculpt s, string shape)
    {
        bool small = shape == "snake";
        Color back = small ? new("7a6238") : new("4a5230"), mark = small ? new("3a2616") : new("22281a"), belly = new("b8ac7c");
        Height = 0.72f; Length = 1.9f; _swing = 0.45f;
        Bone("root", "", Vector3.Zero);
        _chest = -1;
        const int N = 14;
        var at = new Vector3[N]; var rad = new float[N];
        for (int i = 0; i < N; i++)
        {
            float t = i / (float)(N - 1);
            rad[i] = Mathf.Lerp(0.072f, 0.012f, Mathf.Pow(t, 1.6f));
            at[i] = V(Mathf.Sin(i * 0.82f) * 0.24f * Mathf.Min(1f, i * 0.5f), rad[i], 0.12f - i * 0.15f);
        }
        string prev = "root";
        for (int i = 0; i < N; i++) { int b = Bone("seg" + i, prev, at[i]); if (i > 0) _wags.Add(new Wag(b, 0.2f, i * 0.62f)); prev = "seg" + i; }
        Bone("n1", "root", V(0, 0.1f, 0.2f));
        _neck = Bone("n2", "n1", V(0, 0.33f, 0.24f));
        _head = Bone("head", "n2", V(0, 0.6f, 0.26f));
        _jaw = Bone("jaw", "head", V(0, 0.592f, 0.29f));
        _coils = true; _fore = Skeleton.FindBone("n1");
        s.Cell = 0.0085f; s.Blend = 0.03f; s.ShagAmp = 0.0012f; s.ShagFreq = 95f;
        for (int i = 0; i < N - 1; i++)
        {
            s.Limb(at[i], at[i + 1], rad[i], rad[i + 1], "seg" + i, back, 0.02f, "seg" + (i + 1));
            var mid = at[i].Lerp(at[i + 1], 0.5f);
            s.Ball(mid + V(0, rad[i] * 0.5f, 0), V(rad[i] * 0.72f, rad[i] * 0.56f, 0.035f), "seg" + i, mark, 0.004f);   // saddles down the back
        }
        s.Limb(at[0], V(0, 0.1f, 0.2f), 0.072f, 0.074f, "root", back, 0.03f, "n1");
        s.Limb(V(0, 0.1f, 0.2f), V(0, 0.33f, 0.24f), 0.074f, 0.064f, "n1", back, 0.03f, "n2");
        s.Limb(V(0, 0.33f, 0.24f), V(0, 0.58f, 0.24f), 0.064f, 0.046f, "n2", back, 0.03f, "head");
        s.Limb(V(0, 0.12f, 0.245f), V(0, 0.56f, 0.268f), 0.05f, 0.032f, "n1", belly, 0.012f, "n2");
        s.Mesh();
        s.Cell = 0.0055f; s.Blend = 0.014f; s.ShagAmp = 0.0006f;
        s.Ball(V(0, 0.625f, 0.285f), V(0.056f, 0.036f, 0.062f), "head", back, 0.02f);
        s.Limb(V(0, 0.622f, 0.31f), V(0, 0.613f, 0.382f), 0.036f, 0.023f, "head", back, 0.02f);
        foreach (int sd in Sides) s.Limb(V(sd * 0.022f, 0.65f, 0.33f), V(sd * 0.04f, 0.646f, 0.28f), 0.0095f, 0.011f, "head", mark, 0.01f);
        s.Mesh();
        s.Limb(V(0, 0.588f, 0.285f), V(0, 0.588f, 0.372f), 0.032f, 0.018f, "jaw", belly, 0.01f);
        s.Mesh(); s.ShagAmp = 0;
        foreach (int sd in Sides)
        {
            s.Orb(V(sd * 0.036f, 0.634f, 0.332f), 0.0098f, "head", new Color("e0c030"), 0.25f);
            s.Orb(V(sd * 0.043f, 0.635f, 0.335f), V(0.0035f, 0.0082f, 0.0035f), "head", Black);
            s.Horn(V(sd * 0.014f, 0.605f, 0.378f), V(sd * 0.0145f, 0.588f, 0.386f), V(sd * 0.014f, 0.572f, 0.378f), 0.0042f, 0.0006f, "head", Ivory, 4, 5);
            s.Tube(new[] { V(0, 0.596f, 0.385f), V(0, 0.594f, 0.43f), V(sd * 0.012f, 0.602f, 0.458f) }, new[] { 0.0032f, 0.0026f, 0.0008f }, "jaw", new Color("7a1420"), 4);
        }
    }

    void Spider(Sculpt s, string shape)
    {
        bool hunter = shape == "wolf_spider";
        Color hide = hunter ? new("6a5638") : new("2c2624"), mark = hunter ? new("2e2418") : new("7a1c14"), joint = hide.Lightened(0.14f);
        Color eye = hunter ? new("202020") : new("ff2a14");
        Height = 0.78f; Length = 1.5f; _swing = 0.34f;
        Bone("root", "", Vector3.Zero);
        _chest = Bone("body", "root", V(0, 0.36f, 0.08f));
        _wags.Add(new Wag(Bone("abdomen", "body", V(0, 0.38f, -0.1f)), 0.05f, 0f));
        _head = Bone("head", "body", V(0, 0.36f, 0.22f));
        s.Cell = 0.0125f; s.Blend = 0.03f; s.ShagAmp = 0.007f; s.ShagFreq = 48f; s.Cavity = 0.6f;
        s.Ball(V(0, 0.37f, 0.09f), V(0.135f, 0.088f, 0.17f), "body", hide, 0.03f);
        s.Ball(V(0, 0.38f, 0.23f), V(0.085f, 0.07f, 0.07f), "head", hide, 0.03f);
        s.Limb(V(0, 0.37f, -0.06f), V(0, 0.39f, -0.13f), 0.045f, 0.06f, "body", hide, 0.02f, "abdomen");
        s.Ball(V(0, 0.44f, -0.36f), V(0.215f, 0.19f, 0.27f), "abdomen", hide, 0.03f);
        for (int i = 0; i < 4; i++) s.Ball(V(0, 0.605f - i * i * 0.012f, -0.24f - i * 0.09f), V(0.085f - i * 0.013f, 0.03f, 0.026f), "abdomen", mark, 0.006f);
        s.Ball(V(0, 0.4f, -0.63f), 0.035f, "abdomen", joint, 0.02f);
        s.Mesh();
        float[] zh = { 0.17f, 0.1f, 0.02f, -0.05f }, zk = { 0.42f, 0.16f, -0.12f, -0.36f }, zf = { 0.78f, 0.26f, -0.32f, -0.84f }, reach = { 0.62f, 0.78f, 0.78f, 0.66f };
        s.Cell = 0.0095f; s.Blend = 0.015f; s.ShagAmp = 0.004f; s.ShagFreq = 75f;
        for (int i = 0; i < 4; i++)
        {
            foreach (int sd in Sides)
            {
                string id = $"leg{i}{(sd < 0 ? "r" : "l")}";
                Vector3 hip = V(sd * 0.11f, 0.35f, zh[i]), knee = V(sd * (0.2f + reach[i] * 0.3f), 0.7f, zk[i]), foot = V(sd * reach[i], 0.012f, zf[i]);
                var shin = knee.Lerp(foot, 0.42f) + V(sd * 0.05f, 0.05f, 0);
                LegBones(id, "body", hip, knee, (i % 2 == 0 ? 0 : Mathf.Pi) + (sd < 0 ? 0 : Mathf.Pi), sd, true);
                s.Limb(hip, knee, 0.036f, 0.027f, id + "_u", hide, 0.01f);
                s.Ball(knee, 0.03f, id + "_l", joint, 0.01f);
                s.Limb(knee, shin, 0.025f, 0.018f, id + "_l", hide, 0.01f);
                s.Limb(shin, foot, 0.017f, 0.006f, id + "_l", hide.Darkened(0.25f), 0.01f);
            }
            s.Mesh();
        }
        s.ShagAmp = 0;
        foreach (int sd in Sides)
        {
            s.Limb(V(sd * 0.035f, 0.35f, 0.27f), V(sd * 0.04f, 0.29f, 0.305f), 0.032f, 0.026f, "head", joint, 0.008f);
            s.Limb(V(sd * 0.075f, 0.36f, 0.26f), V(sd * 0.12f, 0.33f, 0.4f), 0.018f, 0.014f, "head", hide, 0.008f);   // feelers
            s.Limb(V(sd * 0.12f, 0.33f, 0.4f), V(sd * 0.1f, 0.2f, 0.45f), 0.014f, 0.01f, "head", hide, 0.008f);
        }
        s.Mesh();
        foreach (int sd in Sides)
        {
            s.Horn(V(sd * 0.04f, 0.28f, 0.315f), V(sd * 0.045f, 0.22f, 0.335f), V(sd * 0.022f, 0.175f, 0.31f), 0.015f, 0.0015f, "head", Black, 6, 7);
            s.Orb(V(sd * 0.022f, 0.425f, 0.287f), hunter ? 0.02f : 0.014f, "head", eye, hunter ? 0.08f : 0.8f);
            s.Orb(V(sd * 0.054f, 0.42f, 0.268f), 0.0115f, "head", eye, hunter ? 0.08f : 0.8f);
            s.Orb(V(sd * 0.03f, 0.392f, 0.3f), 0.0095f, "head", eye, hunter ? 0.08f : 0.8f);
            s.Orb(V(sd * 0.058f, 0.392f, 0.282f), 0.0085f, "head", eye, hunter ? 0.08f : 0.8f);
        }
    }

    readonly List<(int Bone, int Side, float Lag)> _wings = new();

    /// <summary>Hangs in the air (the rig lifts it); feet down to y = 0, wings beating, sting under the tail.</summary>
    void Wasp(Sculpt s)
    {
        Color yellow = new("c8921c"), black = new(0.055f, 0.045f, 0.04f), amber = new("8a4a12");
        Height = 0.62f; Length = 1.0f; _swing = 0.12f;
        Bone("root", "", Vector3.Zero);
        _chest = Bone("body", "root", V(0, 0.4f, 0.08f));
        _head = Bone("head", "body", V(0, 0.42f, 0.24f));
        _jaw = Bone("jaw", "head", V(0, 0.37f, 0.33f));
        _wags.Add(new Wag(Bone("abd0", "body", V(0, 0.42f, -0.08f)), 0.05f, 0f));
        Bone("abd1", "abd0", V(0, 0.34f, -0.34f));
        s.Cell = 0.0085f; s.Blend = 0.016f; s.ShagAmp = 0.003f; s.ShagFreq = 80f;
        s.Ball(V(0, 0.42f, 0.08f), V(0.105f, 0.11f, 0.14f), "body", black, 0.03f);
        s.Ball(V(0, 0.5f, 0.05f), V(0.05f, 0.03f, 0.05f), "body", yellow, 0.006f);
        foreach (int sd in Sides) s.Ball(V(sd * 0.075f, 0.46f, 0.15f), V(0.032f, 0.036f, 0.04f), "body", yellow, 0.006f);
        s.Limb(V(0, 0.42f, -0.04f), V(0, 0.42f, -0.12f), 0.026f, 0.03f, "body", black, 0.01f, "abd0");
        s.Mesh(); s.ShagAmp = 0.0008f;
        for (int i = 0; i < 7; i++)
        {
            float t = i / 6f, r = 0.118f * Mathf.Sin(Mathf.Lerp(0.62f, 2.86f, t));
            s.Ball(V(0, 0.42f - t * t * 0.2f, -0.16f - t * 0.36f), V(r, r * 0.95f, 0.05f), i < 3 ? "abd0" : "abd1", i % 2 == 0 ? black : yellow, 0.007f);
        }
        s.Mesh();
        s.Ball(V(0, 0.42f, 0.27f), V(0.082f, 0.088f, 0.06f), "head", yellow, 0.02f);
        s.Ball(V(0, 0.48f, 0.275f), V(0.045f, 0.03f, 0.035f), "head", black, 0.008f);
        s.Limb(V(0, 0.38f, 0.3f), V(0, 0.35f, 0.33f), 0.04f, 0.028f, "head", yellow, 0.01f);
        for (int i = 0; i < 3; i++)
        {
            foreach (int sd in Sides)
            {
                string id = $"leg{i}{(sd < 0 ? "r" : "l")}";
                Vector3 hip = V(sd * 0.06f, 0.34f, 0.16f - i * 0.08f), knee = V(sd * 0.2f, 0.33f, 0.2f - i * 0.15f), foot = V(sd * 0.19f, 0.03f, 0.13f - i * 0.2f);
                LegBones(id, "body", hip, knee, i * 1.4f + (sd < 0 ? 0 : 0.6f), sd, true);
                s.Limb(hip, knee, 0.017f, 0.014f, id + "_u", black, 0.006f);
                s.Limb(knee, foot, 0.013f, 0.005f, id + "_l", amber, 0.006f);
            }
        }
        s.Mesh(); s.ShagAmp = 0;
        s.Horn(V(0, 0.225f, -0.53f), V(0, 0.18f, -0.57f), V(0, 0.115f, -0.565f), 0.013f, 0.0008f, "abd1", black, 5, 6);
        foreach (int sd in Sides)
        {
            s.Orb(V(sd * 0.064f, 0.435f, 0.285f), V(0.03f, 0.052f, 0.036f), "head", new Color("3a1408"), 0.06f);
            s.Horn(V(sd * 0.028f, 0.35f, 0.335f), V(sd * 0.036f, 0.315f, 0.36f), V(sd * 0.008f, 0.292f, 0.362f), 0.012f, 0.002f, "jaw", amber, 4, 5);
            s.Tube(new[] { V(sd * 0.022f, 0.485f, 0.305f), V(sd * 0.06f, 0.56f, 0.36f), V(sd * 0.095f, 0.53f, 0.46f) }, new[] { 0.0075f, 0.0065f, 0.004f }, "head", black, 5);
            foreach (bool fore in new[] { true, false })
            {
                float len = fore ? 0.56f : 0.38f;
                string n = $"wing{(fore ? "f" : "b")}{(sd < 0 ? "r" : "l")}";
                _wings.Add((Bone(n, "body", V(sd * 0.05f, 0.505f, fore ? 0.08f : 0.02f)), sd, fore ? 0f : 0.5f));
                var at = new BoneAttachment3D { BoneName = n };
                Skeleton.AddChild(at);
                at.AddChild(new MeshInstance3D { Mesh = WaspWing(len), MaterialOverride = WingFilm(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Rotation = V(0, sd > 0 ? (fore ? 0.35f : 0.75f) : Mathf.Pi - (fore ? 0.35f : 0.75f), 0) });
            }
        }
    }

    /// <summary>A long rounded blade in the XZ plane, root at the origin, tip along +X; the vertex alpha draws the veins.</summary>
    static ArrayMesh WaspWing(float len)
    {
        const int Along = 18, Across = 6;
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i <= Along; i++)
            for (int j = 0; j <= Across; j++)
            {
                float t = i / (float)Along, u = j / (float)Across - 0.5f;
                float half = len * (0.03f + 0.15f * Mathf.Sin(Mathf.Pow(t, 0.75f) * Mathf.Pi * 0.93f));
                bool vein = j is 0 or Across || i == Along || (j == 2 && t < 0.8f) || (j == 4 && t < 0.6f);
                st.SetColor(new Color(vein ? 0.3f : 0.95f, vein ? 0.17f : 0.86f, vein ? 0.06f : 0.62f, vein ? 0.7f : 0.14f));
                st.SetNormal(Vector3.Up);
                st.AddVertex(new Vector3(t * len, Mathf.Sin(t * 3f) * 0.012f, u * 2f * half));
            }
        for (int i = 0; i < Along; i++)
            for (int j = 0; j < Across; j++)
            {
                int a = i * (Across + 1) + j, b = a + Across + 1;
                foreach (int k in new[] { a, b, a + 1, a + 1, b, b + 1 }) st.AddIndex(k);
            }
        return st.Commit();
    }

    static StandardMaterial3D? _wingFilm;
    static StandardMaterial3D WingFilm() => _wingFilm ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Roughness = 0.55f, MetallicSpecular = 0.2f,   // glossier film sparkles edge-on and the bloom blows it up
    };

    void BeatWings()
    {
        foreach (var (bone, side, lag) in _wings)
        {
            float beat = Mathf.Sin(_t * 46f - lag) * 0.62f + 0.2f;
            Rot(bone, 0, side * _limp * 0.9f, side * Mathf.Lerp(beat, -0.12f, _limp));
        }
    }
}
