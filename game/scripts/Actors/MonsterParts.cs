using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// Sculpted heads and body bulk that turn the shared human rig into goblinoids, orcs and ogres. Each id is an
/// add-on (see <see cref="AddOns.Build"/>): "head_*" replaces the human head (the factory hides it), "bulk_*" adds
/// skinned muscle, fat, fur and crude gear. Shapes are authored in the rig's rest space (metres, +Z front) and follow
/// the look's bone-scale proportions like the body does. Meshes are cached per id and palette.
/// </summary>
public static class MonsterParts
{
    static readonly Dictionary<string, SkinnedCloth.Piece> Cache = new();

    public static bool IsHead(string id) => id.StartsWith("head_");
    public static bool Handles(string id) => id.StartsWith("head_") || id.StartsWith("bulk_") || id.StartsWith("fur_");

    // head-bone space → rest space (Head bone origin of the male body)
    static Vector3 P(float x, float y, float z) => new(x, 1.5998f + y, z - 0.0174f);
    static Vector3 V(float x, float y, float z) => new(x, y, z);
    static readonly int[] Sides = { -1, 1 };

    public static void Build(string id, CharacterRig rig)
    {
        var look = rig.Look;
        string key = $"{id}|{look.Body}|{look.Skin.ToHtml()}|{look.HairColor.ToHtml()}|{look.Leather.ToHtml()}|{look.Metal.ToHtml()}|{look.EyeGlow.ToHtml()}|{look.EyeGlowEnergy:0.0}|{look.Cloth.ToHtml()}";
        if (!Cache.TryGetValue(key, out var piece))
        {
            var s = new Sculpt();
            if (!Shape(id, s, look)) return;
            piece = s.Build(rig.Skeleton);
            Cache[key] = piece;
        }
        bool furry = id is "head_bugbear" or "bulk_bugbear" or "head_gnoll" || id.StartsWith("fur_");
        var mat = CharMaterials.Painted(furry ? 0.9f : 0.68f, furry ? 0.9f : 0.12f, furry ? 0.55f : 0.12f, 0f, Mathf.Max(1.2f, look.EyeGlowEnergy * 1.6f), look.Grime * 0.35f, furry ? 70f : 22f);
        rig.AddSkinned(piece, mat, id);
    }

    static bool Shape(string id, Sculpt s, ActorLook look)
    {
        Color skin = look.Skin, dark = skin.Darkened(0.55f), lip = skin.Darkened(0.35f).Lerp(new Color(0.35f, 0.12f, 0.1f), 0.25f);
        Color ivory = new("e6dcbc"), ivoryTip = new("b8a67a");
        Color fur = look.HairColor, furLight = look.HairColor.Lightened(0.18f);
        Color eye = look.EyeGlowEnergy > 0 ? look.EyeGlow : new Color("e8d8a0");
        float glow = look.EyeGlowEnergy > 0 ? 0.75f : 0.1f;
        Color pupil = new(0.03f, 0.02f, 0.02f);
        const string H = "Head", N = "neck_01", S3 = "spine_03", S2 = "spine_02", S1 = "spine_01", Pel = "pelvis";
        s.Cell = 0.0062f; s.Blend = 0.03f;

        void Eyes(float x, float y, float z, float r, float pr = 0.42f)
        {
            foreach (int sd in Sides)
            {
                s.Orb(P(sd * x, y, z), r, H, eye, glow);
                s.Orb(P(sd * x * 0.97f, y, z + r * 0.72f), r * pr, H, pupil);
            }
        }
        void Teeth(float y, float z, float halfWidth, int n, float len, bool up, float r = 0.0045f)
        {
            for (int i = 0; i < n; i++)
            {
                float u = n == 1 ? 0 : i / (float)(n - 1) * 2f - 1f;
                var a = P(u * halfWidth, y, z - Mathf.Abs(u) * halfWidth * 0.45f);
                var b = a + new Vector3(0, up ? len : -len, 0.002f);
                s.Horn(a, a.Lerp(b, 0.5f), b, r, 0.0008f, H, ivory, 2, 5, null, 1f, ivoryTip);
            }
        }

        switch (id)
        {
            case "head_orc":
            {
                s.Limb(P(0, -0.14f, -0.035f), P(0, 0.03f, -0.005f), 0.092f, 0.078f, N, skin, 0.03f, H);
                foreach (int sd in Sides) s.Limb(P(sd * 0.14f, -0.115f, -0.04f), P(sd * 0.03f, -0.02f, -0.03f), 0.05f, 0.06f, S3, skin, 0.04f, N);
                s.Ball(P(0, 0.128f, -0.012f), V(0.094f, 0.088f, 0.108f), H, skin, 0.03f);
                s.Ball(P(0, 0.08f, 0.045f), V(0.084f, 0.06f, 0.072f), H, skin, 0.03f);
                s.Limb(P(-0.052f, 0.13f, 0.086f), P(0.052f, 0.13f, 0.086f), 0.026f, 0.026f, H, skin, 0.022f);
                s.Ball(P(0, 0.018f, 0.04f), V(0.094f, 0.056f, 0.088f), H, skin, 0.03f);
                s.Ball(P(0, -0.012f, 0.096f), V(0.052f, 0.032f, 0.036f), H, skin, 0.025f);
                foreach (int sd in Sides)
                {
                    s.Ball(P(sd * 0.064f, 0.072f, 0.074f), 0.03f, H, skin, 0.025f);
                    s.Limb(P(sd * 0.088f, 0.1f, -0.012f), P(sd * 0.158f, 0.17f, -0.055f), 0.03f, 0.005f, H, skin, 0.014f);
                    s.Carve(P(sd * 0.041f, 0.101f, 0.118f), V(0.024f, 0.013f, 0.03f), dark);
                    s.Carve(P(sd * 0.012f, 0.062f, 0.152f), V(0.007f, 0.005f, 0.012f), dark);
                }
                s.Ball(P(0, 0.074f, 0.126f), V(0.032f, 0.026f, 0.026f), H, skin.Darkened(0.08f), 0.02f);
                s.Carve(P(0, 0.03f, 0.132f), V(0.056f, 0.0065f, 0.045f), lip.Darkened(0.4f));
                s.Mesh();
                eye = look.EyeGlowEnergy > 0 ? eye : new Color("b8701e");   // small amber eyes under the brow, not goggles
                Eyes(0.041f, 0.1f, 0.1f, 0.0095f, 0.55f);
                foreach (int sd in Sides) s.Horn(P(sd * 0.04f, 0.024f, 0.118f), P(sd * 0.052f, 0.05f, 0.14f), P(sd * 0.046f, 0.088f, 0.128f), 0.0125f, 0.0015f, H, ivory, 5, 7, null, 1f, ivoryTip);
                Teeth(0.03f, 0.128f, 0.022f, 4, 0.012f, true);
                // warrior's top-knot
                s.Cell = 0.007f; s.ShagAmp = 0.004f; s.ShagFreq = 70f;
                s.Ball(P(0, 0.222f, -0.03f), V(0.03f, 0.028f, 0.034f), H, fur, 0.02f);
                s.Limb(P(0, 0.235f, -0.045f), P(0, 0.12f, -0.16f), 0.026f, 0.012f, H, fur, 0.02f);
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "head_hobgoblin":
            {
                s.Limb(P(0, -0.13f, -0.035f), P(0, 0.03f, -0.005f), 0.076f, 0.066f, N, skin, 0.03f, H);
                s.Ball(P(0, 0.122f, -0.01f), V(0.09f, 0.094f, 0.105f), H, skin, 0.03f);
                s.Ball(P(0, 0.07f, 0.045f), V(0.078f, 0.062f, 0.07f), H, skin, 0.03f);
                s.Limb(P(-0.048f, 0.124f, 0.084f), P(0.048f, 0.124f, 0.084f), 0.02f, 0.02f, H, skin, 0.02f);
                s.Ball(P(0, 0.02f, 0.045f), V(0.08f, 0.05f, 0.078f), H, skin, 0.03f);
                s.Ball(P(0, -0.008f, 0.09f), V(0.046f, 0.03f, 0.032f), H, skin, 0.022f);
                s.Ball(P(0, 0.078f, 0.122f), V(0.03f, 0.022f, 0.02f), H, new Color("3a4a78").Lerp(skin, 0.45f), 0.018f); // blue-black nose
                foreach (int sd in Sides)
                {
                    s.Ball(P(sd * 0.06f, 0.07f, 0.074f), 0.027f, H, skin, 0.025f);
                    s.Limb(P(sd * 0.085f, 0.1f, -0.01f), P(sd * 0.125f, 0.19f, -0.075f), 0.026f, 0.004f, H, skin, 0.012f);
                    s.Carve(P(sd * 0.038f, 0.099f, 0.114f), V(0.022f, 0.011f, 0.03f), dark);
                }
                s.Carve(P(0, 0.032f, 0.124f), V(0.046f, 0.006f, 0.04f), lip.Darkened(0.4f));
                s.Mesh();
                Eyes(0.038f, 0.099f, 0.097f, 0.0105f);
                foreach (int sd in Sides) s.Horn(P(sd * 0.03f, 0.028f, 0.113f), P(sd * 0.034f, 0.045f, 0.125f), P(sd * 0.032f, 0.062f, 0.12f), 0.008f, 0.001f, H, ivory, 4, 6, null, 1f, ivoryTip);
                s.Cell = 0.007f; s.ShagAmp = 0.003f; s.ShagFreq = 80f;
                s.Ball(P(0, 0.15f, -0.03f), V(0.086f, 0.078f, 0.096f), H, fur, 0.02f); // cropped black hair, widow's peak
                s.Limb(P(0, 0.2f, 0.02f), P(0, 0.165f, 0.075f), 0.03f, 0.012f, H, fur, 0.02f);
                s.Ball(P(0, 0.238f, -0.05f), V(0.028f, 0.03f, 0.03f), H, fur, 0.015f);
                s.Limb(P(0, 0.25f, -0.06f), P(0, 0.1f, -0.17f), 0.022f, 0.009f, H, fur, 0.02f);
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "head_goblin":
            {
                s.Limb(P(0, -0.12f, -0.03f), P(0, 0.03f, -0.005f), 0.05f, 0.05f, N, skin, 0.03f, H);
                s.Ball(P(0, 0.122f, -0.01f), V(0.104f, 0.084f, 0.108f), H, skin, 0.03f);
                s.Ball(P(0, 0.065f, 0.045f), V(0.08f, 0.058f, 0.07f), H, skin, 0.03f);
                s.Ball(P(0, 0.005f, 0.07f), V(0.04f, 0.036f, 0.04f), H, skin, 0.03f);
                s.Limb(P(-0.05f, 0.128f, 0.085f), P(0.05f, 0.128f, 0.085f), 0.017f, 0.017f, H, skin, 0.02f);
                s.Limb(P(0, 0.092f, 0.1f), P(0, 0.05f, 0.205f), 0.024f, 0.009f, H, skin.Darkened(0.06f), 0.018f);
                foreach (int sd in Sides)
                {
                    s.Ball(P(sd * 0.062f, 0.066f, 0.07f), 0.026f, H, skin, 0.025f);
                    // big bat ears: a thick root and a long swept blade
                    s.Limb(P(sd * 0.09f, 0.1f, -0.01f), P(sd * 0.17f, 0.125f, -0.03f), 0.04f, 0.03f, H, skin, 0.014f);
                    s.Limb(P(sd * 0.17f, 0.125f, -0.03f), P(sd * 0.3f, 0.19f, -0.085f), 0.03f, 0.004f, H, skin, 0.014f);
                    s.Carve(P(sd * 0.175f, 0.122f, 0.012f), V(0.06f, 0.02f, 0.026f), lip, 0.008f, new Basis(Vector3.Back, sd * 0.35f));
                    s.Carve(P(sd * 0.044f, 0.098f, 0.112f), V(0.03f, 0.021f, 0.03f), dark);
                }
                s.Carve(P(0, 0.028f, 0.115f), V(0.062f, 0.0075f, 0.05f), lip.Darkened(0.5f));
                s.Mesh();
                Eyes(0.044f, 0.098f, 0.092f, 0.0175f, 0.3f);
                Teeth(0.034f, 0.112f, 0.034f, 6, 0.011f, false, 0.0042f);
                Teeth(0.022f, 0.11f, 0.026f, 2, 0.014f, true, 0.005f);
                return true;
            }
            case "head_bugbear":
            {
                s.ShagAmp = 0.006f; s.ShagFreq = 62f;
                s.Limb(P(0, -0.14f, -0.035f), P(0, 0.03f, -0.005f), 0.095f, 0.085f, N, fur, 0.03f, H);
                s.Ball(P(0, 0.125f, -0.012f), V(0.108f, 0.1f, 0.114f), H, fur, 0.03f);
                s.Ball(P(0, 0.08f, 0.055f), V(0.08f, 0.062f, 0.066f), H, skin, 0.03f);
                s.Ball(P(0, 0.062f, 0.105f), V(0.056f, 0.046f, 0.056f), H, skin.Lightened(0.08f), 0.03f); // short muzzle
                s.Ball(P(0, 0.015f, 0.05f), V(0.09f, 0.052f, 0.085f), H, fur, 0.03f);
                s.Ball(P(0, -0.004f, 0.105f), V(0.048f, 0.03f, 0.034f), H, skin, 0.022f);
                s.Limb(P(-0.055f, 0.132f, 0.088f), P(0.055f, 0.132f, 0.088f), 0.026f, 0.026f, H, fur, 0.022f);
                foreach (int sd in Sides)
                {
                    s.Ball(P(sd * 0.1f, 0.04f, 0.0f), V(0.05f, 0.07f, 0.06f), H, furLight, 0.03f);  // cheek ruff
                    s.Limb(P(sd * 0.1f, 0.135f, -0.02f), P(sd * 0.215f, 0.205f, -0.06f), 0.042f, 0.01f, H, fur, 0.014f);
                    s.Carve(P(sd * 0.165f, 0.165f, -0.012f), V(0.045f, 0.022f, 0.02f), lip, 0.008f, new Basis(Vector3.Back, sd * 0.55f));
                    s.Carve(P(sd * 0.04f, 0.104f, 0.118f), V(0.02f, 0.011f, 0.03f), dark);
                }
                s.Ball(P(0, 0.082f, 0.158f), V(0.03f, 0.02f, 0.018f), H, new Color(0.07f, 0.05f, 0.05f), 0.012f);
                s.Carve(P(0, 0.028f, 0.135f), V(0.05f, 0.007f, 0.045f), lip.Darkened(0.5f));
                s.Mesh(); s.ShagAmp = 0;
                Eyes(0.04f, 0.104f, 0.103f, 0.0095f);
                foreach (int sd in Sides) s.Horn(P(sd * 0.03f, 0.022f, 0.128f), P(sd * 0.036f, 0.045f, 0.142f), P(sd * 0.034f, 0.066f, 0.134f), 0.009f, 0.001f, H, ivory, 4, 6, null, 1f, ivoryTip);
                Teeth(0.036f, 0.142f, 0.022f, 4, 0.012f, false);
                return true;
            }
            case "head_gnoll":
            {
                // hyena: long blunt muzzle, round ears, a mane down the neck, dark mask
                Color mask = fur.Darkened(0.45f), pale = skin.Lightened(0.12f);
                s.ShagAmp = 0.0045f; s.ShagFreq = 66f;
                s.Limb(P(0, -0.14f, -0.045f), P(0, 0.04f, -0.005f), 0.085f, 0.075f, N, skin, 0.03f, H);
                s.Ball(P(0, 0.125f, -0.005f), V(0.092f, 0.088f, 0.108f), H, skin, 0.03f);
                s.Limb(P(0, 0.088f, 0.07f), P(0, 0.055f, 0.2f), 0.058f, 0.036f, H, mask, 0.03f);
                s.Limb(P(0, 0.022f, 0.06f), P(0, 0.008f, 0.17f), 0.04f, 0.024f, H, pale, 0.012f);
                s.Limb(P(0, 0.2f, -0.03f), P(0, 0.02f, -0.13f), 0.032f, 0.05f, H, fur, 0.025f);
                s.Limb(P(0, 0.02f, -0.13f), P(0, -0.2f, -0.13f), 0.05f, 0.035f, N, fur, 0.03f, S3);
                foreach (int sd in Sides)
                {
                    s.Ball(P(sd * 0.086f, 0.205f, -0.02f), V(0.036f, 0.052f, 0.02f), H, mask, 0.012f);
                    s.Carve(P(sd * 0.088f, 0.208f, 0.006f), V(0.02f, 0.034f, 0.014f), lip, 0.006f);
                    s.Carve(P(sd * 0.046f, 0.122f, 0.098f), V(0.02f, 0.011f, 0.026f), dark);
                }
                s.Carve(P(0, 0.033f, 0.165f), V(0.05f, 0.006f, 0.075f), lip.Darkened(0.5f));
                s.Mesh(); s.ShagAmp = 0;
                s.Orb(P(0, 0.066f, 0.233f), V(0.02f, 0.015f, 0.012f), H, new Color(0.05f, 0.04f, 0.04f));
                Eyes(0.046f, 0.122f, 0.086f, 0.0105f);
                Teeth(0.034f, 0.215f, 0.024f, 5, 0.013f, false, 0.0048f);
                Teeth(0.026f, 0.195f, 0.02f, 4, 0.012f, true, 0.0045f);
                return true;
            }
            case "head_ogre":
            {
                s.Limb(P(0, -0.15f, -0.04f), P(0, 0.03f, -0.005f), 0.125f, 0.1f, N, skin, 0.035f, H);
                s.Ball(P(0, 0.128f, -0.012f), V(0.088f, 0.08f, 0.098f), H, skin, 0.03f);
                s.Ball(P(0, 0.075f, 0.04f), V(0.09f, 0.062f, 0.075f), H, skin, 0.03f);
                s.Limb(P(-0.055f, 0.125f, 0.08f), P(0.055f, 0.125f, 0.08f), 0.03f, 0.03f, H, skin, 0.022f);
                s.Ball(P(0, 0.012f, 0.035f), V(0.112f, 0.072f, 0.1f), H, skin, 0.035f);       // slab jaw
                s.Ball(P(0, -0.022f, 0.1f), V(0.06f, 0.036f, 0.038f), H, skin, 0.025f);
                s.Ball(P(0, 0.07f, 0.128f), V(0.04f, 0.034f, 0.032f), H, skin.Darkened(0.1f).Lerp(new Color(0.6f, 0.3f, 0.25f), 0.2f), 0.02f);
                foreach (int sd in Sides)
                {
                    s.Ball(P(sd * 0.075f, 0.045f, 0.06f), V(0.04f, 0.045f, 0.04f), H, skin, 0.03f); // jowls
                    s.Ball(P(sd * 0.104f, 0.095f, -0.012f), V(0.02f, 0.036f, 0.03f), H, skin, 0.012f);
                    s.Carve(P(sd * 0.043f, 0.098f, 0.116f), V(0.022f, 0.011f, 0.03f), dark);
                    s.Carve(P(sd * 0.014f, 0.056f, 0.158f), V(0.008f, 0.006f, 0.012f), dark);
                }
                s.Ball(P(0.05f, 0.165f, 0.06f), 0.012f, H, skin.Darkened(0.12f), 0.01f);  // warts
                s.Ball(P(-0.07f, 0.02f, 0.09f), 0.011f, H, skin.Darkened(0.12f), 0.01f);
                s.Carve(P(0, 0.022f, 0.135f), V(0.068f, 0.008f, 0.05f), lip.Darkened(0.5f));
                s.Mesh();
                Eyes(0.043f, 0.098f, 0.1f, 0.0095f);
                s.Horn(P(0.045f, 0.018f, 0.125f), P(0.056f, 0.05f, 0.148f), P(0.05f, 0.092f, 0.135f), 0.015f, 0.002f, H, ivory, 5, 7, null, 1f, ivoryTip);
                s.Horn(P(-0.045f, 0.018f, 0.125f), P(-0.054f, 0.04f, 0.142f), P(-0.052f, 0.056f, 0.14f), 0.015f, 0.008f, H, ivory, 4, 7, null, 1f, ivoryTip); // broken
                Teeth(0.024f, 0.132f, 0.022f, 3, 0.012f, true, 0.006f);
                return true;
            }
            case "head_dragon":
            {
                Color belly = skin.Lightened(0.22f), crest = skin.Darkened(0.28f), hornC = skin.Darkened(0.7f).Lerp(ivory, 0.25f);
                s.Limb(P(0, -0.14f, -0.035f), P(0, 0.04f, -0.01f), 0.08f, 0.074f, N, skin, 0.03f, H);
                foreach (int sd in Sides) s.Limb(P(sd * 0.12f, -0.115f, -0.04f), P(sd * 0.03f, -0.02f, -0.03f), 0.045f, 0.055f, S3, skin, 0.04f, N);
                s.Ball(P(0, 0.12f, -0.015f), V(0.088f, 0.084f, 0.108f), H, skin, 0.03f);
                s.Limb(P(0, 0.095f, 0.05f), P(0, 0.07f, 0.185f), 0.066f, 0.044f, H, skin, 0.035f);        // muzzle
                s.Ball(P(0, 0.08f, 0.2f), V(0.044f, 0.028f, 0.03f), H, skin, 0.02f);
                s.Limb(P(0, 0.03f, 0.03f), P(0, 0.022f, 0.175f), 0.056f, 0.034f, H, belly, 0.016f);       // jaw
                s.Limb(P(0, 0.15f, 0.03f), P(0, 0.115f, 0.16f), 0.018f, 0.01f, H, crest, 0.02f);          // ridge along the muzzle
                foreach (int sd in Sides)
                {
                    s.Limb(P(sd * 0.03f, 0.15f, 0.085f), P(sd * 0.075f, 0.155f, 0.02f), 0.022f, 0.02f, H, skin, 0.018f);   // brow
                    s.Carve(P(sd * 0.055f, 0.122f, 0.085f), V(0.018f, 0.012f, 0.026f), dark);
                    s.Carve(P(sd * 0.018f, 0.092f, 0.224f), V(0.007f, 0.006f, 0.012f), dark);
                    for (int i = 0; i < 3; i++)
                        s.Limb(P(sd * 0.078f, 0.09f - i * 0.035f, -0.01f), P(sd * (0.13f - i * 0.012f), 0.085f - i * 0.045f, -0.085f), 0.018f, 0.004f, H, crest, 0.012f);   // cheek spines
                }
                s.Carve(P(0, 0.048f, 0.15f), V(0.066f, 0.006f, 0.085f), lip.Darkened(0.5f));
                s.Mesh();
                foreach (int sd in Sides)
                {
                    s.Orb(P(sd * 0.055f, 0.122f, 0.077f), 0.0125f, H, eye, glow);
                    s.Orb(P(sd * 0.0625f, 0.122f, 0.083f), V(0.003f, 0.0095f, 0.005f), H, pupil);
                    s.Horn(P(sd * 0.045f, 0.18f, -0.03f), P(sd * 0.075f, 0.235f, -0.12f), P(sd * 0.07f, 0.225f, -0.235f), 0.022f, 0.002f, H, hornC, 7, 8, null, 1f, ivoryTip);
                    s.Horn(P(sd * 0.075f, 0.15f, -0.05f), P(sd * 0.115f, 0.165f, -0.11f), P(sd * 0.115f, 0.15f, -0.175f), 0.014f, 0.0015f, H, hornC, 5, 7, null, 1f, ivoryTip);
                }
                for (int i = 0; i < 5; i++)
                    foreach (int sd in Sides)
                    {
                        var a = P(sd * (0.048f - i * 0.005f), 0.054f, 0.09f + i * 0.026f);
                        s.Horn(a, a + V(0, -0.007f, 0), a + V(0, -0.015f, 0.001f), 0.005f, 0.0007f, H, ivory, 2, 5);
                    }
                return true;
            }
            case "head_kobold":
            {
                Color belly = skin.Lightened(0.2f);
                s.Limb(P(0, -0.12f, -0.03f), P(0, 0.03f, -0.005f), 0.052f, 0.052f, N, skin, 0.03f, H);
                s.Ball(P(0, 0.115f, -0.01f), V(0.084f, 0.078f, 0.098f), H, skin, 0.03f);
                s.Limb(P(0, 0.085f, 0.05f), P(0, 0.06f, 0.2f), 0.058f, 0.03f, H, skin, 0.03f);          // snout
                s.Limb(P(0, 0.035f, 0.04f), P(0, 0.03f, 0.185f), 0.045f, 0.022f, H, belly, 0.012f);     // lower jaw
                foreach (int sd in Sides)
                {
                    s.Limb(P(sd * 0.04f, 0.13f, 0.07f), P(sd * 0.05f, 0.135f, 0.02f), 0.02f, 0.02f, H, skin, 0.015f);
                    s.Carve(P(sd * 0.05f, 0.108f, 0.085f), V(0.016f, 0.014f, 0.022f), dark);
                    s.Carve(P(sd * 0.014f, 0.082f, 0.222f), V(0.006f, 0.005f, 0.01f), dark);
                    // crest frills
                    s.Limb(P(sd * 0.075f, 0.12f, -0.03f), P(sd * 0.13f, 0.13f, -0.13f), 0.03f, 0.004f, H, skin.Darkened(0.15f), 0.012f);
                }
                s.Carve(P(0, 0.05f, 0.16f), V(0.05f, 0.005f, 0.07f), lip.Darkened(0.5f));
                s.Mesh();
                foreach (int sd in Sides)
                {
                    s.Orb(P(sd * 0.05f, 0.108f, 0.078f), 0.012f, H, eye, glow);
                    s.Orb(P(sd * 0.057f, 0.108f, 0.084f), V(0.003f, 0.009f, 0.005f), H, pupil);
                    s.Horn(P(sd * 0.04f, 0.17f, -0.04f), P(sd * 0.055f, 0.22f, -0.1f), P(sd * 0.05f, 0.21f, -0.17f), 0.016f, 0.002f, H, ivory, 5, 7, null, 1f, ivoryTip);
                }
                for (int i = 0; i < 5; i++)
                    foreach (int sd in Sides)
                    {
                        var a = P(sd * (0.034f - i * 0.004f), 0.052f, 0.1f + i * 0.022f);
                        s.Horn(a, a + V(0, -0.006f, 0), a + V(0, -0.012f, 0.001f), 0.004f, 0.0006f, H, ivory, 2, 5);
                    }
                return true;
            }

            case "bulk_ogre":
            {
                s.Cell = 0.011f; s.Blend = 0.05f;
                // gut, chest and a fat back; all on the spine so they sway with it
                s.Ball(V(0, 1.13f, 0.085f), V(0.2f, 0.19f, 0.185f), S1, skin, 0.05f);
                s.Ball(V(0, 1.02f, 0.06f), V(0.19f, 0.13f, 0.16f), Pel, skin, 0.05f);
                s.Ball(V(0, 1.1f, -0.05f), V(0.19f, 0.2f, 0.13f), S1, skin, 0.05f);
                foreach (int sd in Sides)
                {
                    s.Ball(V(sd * 0.09f, 1.33f, 0.085f), V(0.11f, 0.085f, 0.08f), S3, skin, 0.04f);
                    s.Ball(V(sd * 0.15f, 1.14f, 0.0f), V(0.09f, 0.15f, 0.13f), S1, skin, 0.05f);   // love handles
                    s.Limb(V(sd * 0.2f, 1.47f, -0.05f), V(sd * 0.04f, 1.56f, -0.05f), 0.085f, 0.08f, S3, skin, 0.05f);
                    s.Ball(V(sd * 0.215f, 1.46f, -0.06f), V(0.1f, 0.085f, 0.1f), sd < 0 ? "clavicle_r" : "clavicle_l", skin, 0.04f);
                    string th = sd < 0 ? "thigh_r" : "thigh_l", ca = sd < 0 ? "calf_r" : "calf_l", ft = sd < 0 ? "foot_r" : "foot_l";
                    s.Limb(V(sd * 0.12f, 0.95f, -0.03f), V(sd * 0.115f, 0.56f, -0.03f), 0.118f, 0.085f, th, skin, 0.04f);
                    s.Limb(V(sd * 0.115f, 0.52f, -0.035f), V(sd * 0.115f, 0.12f, -0.07f), 0.088f, 0.062f, ca, skin, 0.04f);
                    s.Ball(V(sd * 0.118f, 0.048f, 0.02f), V(0.068f, 0.048f, 0.135f), ft, skin, 0.03f);
                    string ua = sd < 0 ? "upperarm_r" : "upperarm_l", la = sd < 0 ? "lowerarm_r" : "lowerarm_l";
                    s.Limb(V(sd * 0.25f, 1.455f, -0.065f), V(sd * 0.44f, 1.455f, -0.07f), 0.072f, 0.06f, ua, skin, 0.03f);
                    s.Limb(V(sd * 0.48f, 1.455f, -0.072f), V(sd * 0.67f, 1.455f, -0.066f), 0.062f, 0.042f, la, skin, 0.03f);
                }
                s.Carve(V(0, 1.1f, 0.262f), V(0.014f, 0.012f, 0.02f), dark);   // navel
                s.Mesh();
                // hide strap over one shoulder with a bone toggle
                var strap = new List<Vector3>(); var sr = new List<float>();
                for (int i = 0; i <= 10; i++)
                {
                    float t = i / 10f;
                    float y = Mathf.Lerp(1.52f, 1.06f, t), x = Mathf.Lerp(0.15f, -0.2f, t);
                    float z = 0.1f + 0.19f * Mathf.Sin(Mathf.Pi * Mathf.Clamp(t * 0.95f + 0.05f, 0, 1)) * (0.55f + 0.45f * t);
                    strap.Add(V(x, y, z)); sr.Add(0.032f);
                }
                s.Tube(strap, sr, S3, look.Leather, 6, S1, Vector3.Back, 0.28f);
                s.Horn(V(-0.04f, 1.32f, 0.285f), V(-0.01f, 1.3f, 0.3f), V(0.03f, 1.275f, 0.29f), 0.012f, 0.004f, S2, ivory, 3, 6);
                foreach (int sd in Sides)
                    for (int t = 0; t < 4; t++)
                    {
                        var a = V(sd * (0.118f + (t - 1.5f) * 0.034f), 0.035f, 0.14f - Mathf.Abs(t - 1.5f) * 0.012f);
                        s.Horn(a, a + V(0, 0.004f, 0.016f), a + V(0, -0.012f, 0.034f), 0.012f, 0.002f, sd < 0 ? "ball_r" : "ball_l", ivoryTip, 3, 5);
                    }
                return true;
            }
            case "bulk_orc":
            {
                s.Cell = 0.01f; s.Blend = 0.045f;
                foreach (int sd in Sides)
                {
                    string cl = sd < 0 ? "clavicle_r" : "clavicle_l", ua = sd < 0 ? "upperarm_r" : "upperarm_l", la = sd < 0 ? "lowerarm_r" : "lowerarm_l";
                    s.Ball(V(sd * 0.2f, 1.47f, -0.05f), V(0.095f, 0.08f, 0.095f), cl, skin, 0.04f);
                    s.Limb(V(sd * 0.25f, 1.455f, -0.065f), V(sd * 0.43f, 1.455f, -0.07f), 0.068f, 0.056f, ua, skin, 0.03f);
                    s.Limb(V(sd * 0.49f, 1.455f, -0.072f), V(sd * 0.66f, 1.455f, -0.066f), 0.058f, 0.04f, la, skin, 0.03f);
                }
                s.Ball(V(0, 1.46f, -0.11f), V(0.17f, 0.1f, 0.08f), S3, skin, 0.05f);
                s.Mesh();
                // one crude spiked shoulder plate and a skull-less trophy belt of teeth
                Color iron = look.Metal.Darkened(0.35f);
                s.Orb(V(0.245f, 1.5f, -0.06f), V(0.12f, 0.075f, 0.12f), "clavicle_l", iron, 0f, new Basis(Vector3.Back, -0.35f), 6, 10);
                for (int i = 0; i < 3; i++)
                {
                    var a = V(0.2f + i * 0.05f, 1.555f - i * 0.012f, -0.06f + (i - 1) * 0.045f);
                    s.Horn(a, a + V(0.01f, 0.04f, 0), a + V(0.03f, 0.085f, 0), 0.02f, 0.001f, "clavicle_l", iron.Lightened(0.15f), 3, 6);
                }
                for (int i = 0; i < 7; i++)
                {
                    float ang = (i - 3) * 0.3f;
                    var a = V(Mathf.Sin(ang) * 0.17f, 1.02f, 0.02f + Mathf.Cos(ang) * 0.15f);
                    s.Horn(a, a + V(0, -0.02f, 0.004f), a + V(0, -0.045f, 0), 0.008f, 0.001f, Pel, ivory, 2, 5);
                }
                return true;
            }
            case "bulk_bugbear":
            {
                s.Cell = 0.0105f; s.Blend = 0.045f; s.ShagAmp = 0.016f; s.ShagFreq = 34f; s.ShagStretch = new Vector3(1.6f, 0.55f, 1.6f);
                // mane: neck ruff, shoulders, a ridge down the back
                s.Ball(V(0, 1.5f, -0.04f), V(0.2f, 0.085f, 0.15f), S3, fur, 0.05f);
                s.Ball(V(0, 1.44f, 0.07f), V(0.15f, 0.07f, 0.09f), S3, furLight, 0.05f);
                s.Limb(V(0, 1.5f, -0.12f), V(0, 1.12f, -0.12f), 0.12f, 0.07f, S3, fur, 0.05f, S1);
                foreach (int sd in Sides)
                {
                    string cl = sd < 0 ? "clavicle_r" : "clavicle_l", ua = sd < 0 ? "upperarm_r" : "upperarm_l", la = sd < 0 ? "lowerarm_r" : "lowerarm_l", ca = sd < 0 ? "calf_r" : "calf_l";
                    s.Ball(V(sd * 0.21f, 1.48f, -0.055f), V(0.115f, 0.09f, 0.11f), cl, fur, 0.04f);
                    s.Limb(V(sd * 0.27f, 1.455f, -0.065f), V(sd * 0.42f, 1.455f, -0.07f), 0.074f, 0.06f, ua, fur, 0.03f);
                    s.Limb(V(sd * 0.48f, 1.455f, -0.072f), V(sd * 0.68f, 1.455f, -0.066f), 0.07f, 0.05f, la, fur, 0.03f);
                    s.Limb(V(sd * 0.115f, 0.5f, -0.035f), V(sd * 0.115f, 0.14f, -0.075f), 0.082f, 0.06f, ca, fur, 0.03f);
                }
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "bulk_goblin":
            {
                s.Cell = 0.009f; s.Blend = 0.04f;
                s.Ball(V(0, 1.1f, 0.07f), V(0.13f, 0.11f, 0.11f), S1, skin, 0.04f);   // pot belly
                s.Ball(V(0, 1.4f, -0.1f), V(0.14f, 0.1f, 0.07f), S3, skin, 0.04f);    // hunched shoulders
                s.Mesh();
                return true;
            }
            case "mask":
            {
                // a kerchief tied over nose and mouth: it follows the cheeks, comes to a point under the chin and is knotted behind
                s.Cell = 0.0055f; s.Blend = 0.02f;
                bool man = look.Body == BodyType.Male;
                float f = man ? 1f : 0.95f, d = man ? 0f : -0.03f, n = man ? 0f : 0.004f;   // her head sits lower on the shared rig
                Color cloth = look.Cloth2.Lerp(new Color("2a2320"), 0.45f), fold = cloth.Darkened(0.25f);
                s.Ball(P(0, 0.05f + d, 0.028f), V(0.079f * f, 0.036f, 0.096f * f), H, cloth, 0.02f);
                s.Ball(P(0, 0.064f + d, 0.108f * f + n), V(0.022f, 0.024f, 0.03f), H, cloth, 0.022f);     // over the nose
                s.Ball(P(0, 0.016f + d, 0.055f), V(0.06f * f, 0.034f, 0.062f * f), H, cloth, 0.025f); // over the chin
                s.Limb(P(0, 0f + d, 0.092f), P(0, -0.05f + d, 0.078f), 0.03f, 0.008f, H, fold, 0.02f);
                s.Ball(P(0, 0.055f + d, -0.088f), V(0.02f, 0.014f, 0.014f), H, fold, 0.01f);
                foreach (int sd in Sides) s.Limb(P(sd * 0.01f, 0.05f + d, -0.095f), P(sd * 0.032f, 0f + d, -0.108f), 0.01f, 0.006f, H, cloth, 0.01f);
                s.Mesh();
                return true;
            }
            case "scarf":
            {
                // wool wound twice round the neck, one end tucked away and the other hanging down the chest, striped near its fringe
                bool man = look.Body == BodyType.Male;
                float w = man ? 1.16f : 0.86f, y = man ? 1.548f : 1.485f;
                s.Cell = 0.0085f; s.Blend = 0.022f; s.ShagAmp = 0.004f; s.ShagFreq = 70f; s.ShagStretch = new Vector3(1.6f, 0.5f, 1.6f);
                Color wool = new Color[] { new("7a2a22"), new("2f4a5a"), new("6a5a2a"), new("3f5a3a"), new("5a3a5a") }[(int)(look.StableHash() % 5)], stripe = wool.Lerp(new Color("cdbf9f"), 0.6f);
                for (int turn = 0; turn < 2; turn++)
                {
                    float rx = (0.082f + 0.02f * turn) * w, rz = (0.08f + 0.02f * turn) * w, low = y - 0.036f * turn;
                    Vector3 At(int k) { float a = Mathf.Tau * k / 12f; return V(Mathf.Sin(a) * rx, low + Mathf.Cos(a) * (turn == 0 ? -0.014f : -0.026f), (man ? 0f : -0.012f) + Mathf.Cos(a) * rz); }
                    for (int k = 0; k < 12; k++) s.Limb(At(k), At(k + 1), 0.027f, 0.027f, S3, turn == 0 ? wool : wool.Darkened(0.12f), 0.018f);
                }
                float front = man ? 0.142f : 0.138f;
                Vector3 a0 = V(0.03f, y - 0.05f, 0.1f * w), a1 = V(0.045f, 1.36f, front), a2 = V(0.05f, 1.27f, front + 0.012f), a3 = V(0.052f, 1.225f, front + 0.008f);
                s.Ball(a0, V(0.036f, 0.034f, 0.03f), S3, wool.Darkened(0.2f), 0.015f);
                foreach (float off in new[] { -0.016f, 0.016f })
                {
                    var side = V(off, 0, 0);
                    s.Limb(a0 + side * 0.6f, a1 + side, 0.02f, 0.019f, S3, wool, 0.02f);
                    s.Limb(a1 + side, a2 + side, 0.019f, 0.02f, S3, wool, 0.02f);
                    s.Limb(a2 + side, a3 + side * 1.2f, 0.021f, 0.016f, S3, stripe, 0.012f);
                }
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "fur_collar": case "fur_collar_dark":
            {
                // a pelt laid round the neck and over the shoulders, thin enough for a cloak to go over it
                bool man = look.Body == BodyType.Male;
                float w = man ? 1f : 0.84f, up = man ? 0.028f : 0f;
                s.Cell = 0.0095f; s.Blend = 0.04f; s.ShagAmp = 0.013f; s.ShagFreq = 42f; s.ShagStretch = new Vector3(1.5f, 0.6f, 1.5f);
                Color pelt = id == "fur_collar" ? Archetypes.FurTone(look) : new Color("4a3828"), tip = pelt.Lightened(0.22f);
                s.Ball(V(0, 1.485f + up, -0.05f), V(0.165f * w, 0.05f, 0.115f * w), S3, pelt, 0.04f);
                foreach (int sd in Sides)
                {
                    s.Ball(V(sd * 0.165f * w, 1.475f + up, -0.045f), V(0.085f * w, 0.05f, 0.09f * w), sd < 0 ? "clavicle_r" : "clavicle_l", pelt, 0.04f);
                    // the two ends come forward over the collarbones and hang
                    s.Limb(V(sd * 0.115f * w, 1.475f + up, 0.03f + up * 0.5f), V(sd * 0.06f * w, 1.36f, man ? 0.137f : 0.113f), 0.045f, 0.032f, S3, tip, 0.035f);
                }
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "fur_cloak":
            {
                // winter mantle: a shaggy collar and a pelt over the shoulders (pairs with the "cape" add-on)
                s.Cell = 0.0105f; s.Blend = 0.045f; s.ShagAmp = 0.014f; s.ShagFreq = 38f; s.ShagStretch = new Vector3(1.5f, 0.6f, 1.5f);
                Color pelt = look.Leather.Lerp(new Color("6a5a48"), 0.5f), tip = pelt.Lightened(0.25f);
                s.Ball(V(0, 1.5f, -0.035f), V(0.185f, 0.062f, 0.14f), S3, pelt, 0.04f);
                s.Ball(V(0, 1.46f, 0.085f), V(0.13f, 0.05f, 0.06f), S3, tip, 0.04f);
                s.Limb(V(0, 1.47f, -0.13f), V(0, 1.25f, -0.14f), 0.14f, 0.11f, S3, pelt, 0.05f, S2);
                foreach (int sd in Sides) s.Ball(V(sd * 0.2f, 1.475f, -0.05f), V(0.1f, 0.07f, 0.105f), sd < 0 ? "clavicle_r" : "clavicle_l", pelt, 0.04f);
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "fur_hat": case "fur_cap":
            {
                s.Cell = 0.0075f; s.ShagAmp = 0.008f; s.ShagFreq = 55f;
                Color pelt = id == "fur_cap" ? Archetypes.FurTone(look).Darkened(0.1f) : look.Leather.Lerp(new Color("6a5a48"), 0.5f);
                s.Ball(P(0, 0.175f, -0.012f), V(0.112f, 0.062f, 0.122f), "Head", pelt, 0.02f);
                s.Ball(P(0, 0.205f, -0.012f), V(0.095f, 0.05f, 0.1f), "Head", look.Cloth2.Lerp(pelt, 0.3f), 0.02f);
                foreach (int sd in Sides) s.Ball(P(sd * 0.1f, 0.1f, -0.01f), V(0.03f, 0.07f, 0.05f), "Head", pelt, 0.02f); // ear flaps
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
            case "fur_scarf":
            {
                s.Cell = 0.0075f; s.ShagAmp = 0.003f; s.ShagFreq = 90f;
                Color wool = look.Cloth2.Lerp(look.Cloth, 0.5f).Lightened(0.1f);
                for (int i = 0; i < 10; i++)
                {
                    float a = i / 10f * Mathf.Tau;
                    s.Ball(V(Mathf.Sin(a) * 0.075f, 1.535f + 0.012f * Mathf.Cos(a), -0.03f + Mathf.Cos(a) * 0.085f), V(0.045f, 0.04f, 0.045f), N, wool, 0.03f);
                }
                s.Limb(V(0.05f, 1.52f, 0.06f), V(0.075f, 1.28f, 0.14f), 0.04f, 0.035f, S3, wool, 0.02f, S2);
                s.Mesh(); s.ShagAmp = 0;
                return true;
            }
        }
        return false;
    }
}

/// <summary>Additive posture applied after animation: hunch, forward head. Angles in degrees about the model's
/// lateral axis (positive leans forward), so every clip keeps working on a creature that carries itself differently.</summary>
public partial class PostureModifier : SkeletonModifier3D
{
    (int bone, float rad)[] _rot = System.Array.Empty<(int, float)>();

    public void Setup(Skeleton3D sk, params (string bone, float deg)[] rotations)
    {
        var list = new List<(int, float)>();
        foreach (var (b, deg) in rotations)
        {
            int i = sk.FindBone(b);
            if (i >= 0 && Mathf.Abs(deg) > 0.01f) list.Add((i, Mathf.DegToRad(deg)));
        }
        _rot = list.ToArray();
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        var sk = GetSkeleton();
        if (sk == null) return;
        foreach (var (bone, rad) in _rot)
        {
            var g = sk.GetBoneGlobalPose(bone);
            sk.SetBoneGlobalPose(bone, new Transform3D(new Basis(Vector3.Right, rad) * g.Basis, g.Origin));
        }
    }
}
