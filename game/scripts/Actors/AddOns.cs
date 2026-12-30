using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DmGame.Actors;

/// <summary>
/// Small procedural meshes that sell an archetype where no CC0 model exists: ears, tusks, snouts, tails, hats,
/// robes, tabards, capes. Rigid pieces ride a BoneAttachment3D; cloth pieces are skinned to the shared skeleton.
/// Bone-local frame of the Quaternius rig at rest: X = right-left, Y = along the bone (up for spine/head), Z = front.
/// </summary>
public static class AddOns
{

    public static BoneAttachment3D Attach(Skeleton3D sk, string bone, string name)
    {
        var existing = sk.GetNodeOrNull<BoneAttachment3D>(name);
        if (existing != null) return existing;
        var a = new BoneAttachment3D { Name = name, BoneName = bone };
        sk.AddChild(a);
        return a;
    }

    static MeshInstance3D Prim(Node parent, Mesh mesh, Material mat, Vector3 pos, Vector3 dirY, Vector3 scale, string name)
    {
        var mi = new MeshInstance3D { Mesh = mesh, MaterialOverride = mat, Name = name };
        dirY = dirY.Normalized();
        Vector3 refAxis = Mathf.Abs(dirY.Y) < 0.99f ? Vector3.Up : Vector3.Right;
        Vector3 x = refAxis.Cross(dirY).Normalized();
        Vector3 z = x.Cross(dirY).Normalized();
        mi.Transform = new Transform3D(new Basis(x, dirY, z) * Basis.FromScale(scale), pos);
        parent.AddChild(mi);
        return mi;
    }

    static CylinderMesh Cone(float r, float h, int seg = 10) => new() { TopRadius = 0.001f, BottomRadius = r, Height = h, RadialSegments = seg, Rings = 1 };

    /// <summary>Builds the add-on named <paramref name="id"/> onto the rig. Unknown ids are ignored.</summary>
    public static void Build(string id, CharacterRig rig)
    {
        var sk = rig.Skeleton; var look = rig.Look;
        if (id.StartsWith("head_") || id.StartsWith("bulk_") || id is "fur_cloak" or "fur_hat" or "fur_scarf") { MonsterParts.Build(id, rig); return; }
        if (BoneBody.Handles(id)) { BoneBody.Build(id, rig); return; }
        var skin = CharMaterials.Flat(look.Skin.Darkened(0.04f), 0.62f);
        var cloth = CharMaterials.Woven(look.Cloth, 0.9f, 0.5f, 0.7f);
        var cloth2 = CharMaterials.Woven(look.Cloth2, 0.9f, 0.5f, 0.7f);
        var leather = CharMaterials.Flat(look.Leather, 0.7f);
        var metal = CharMaterials.Flat(look.Metal.Darkened(0.2f), 0.44f, 0.92f);
        var ivory = CharMaterials.Flat(new Color("e8dfc4"), 0.45f);
        var head = new Func<BoneAttachment3D>(() => Attach(sk, "Head", "HeadAddOns"));
        switch (id)
        {
            case "ears_goblin":
                foreach (int s in new[] { -1, 1 })
                    Prim(head(), Cone(0.042f, 0.2f, 8), skin, new Vector3(s * 0.135f, 0.105f, -0.015f), new Vector3(s * 1f, 0.32f, -0.32f), new Vector3(0.3f, 1f, 1f), "Ear");
                break;
            case "ears_long":
                foreach (int s in new[] { -1, 1 })
                    Prim(head(), Cone(0.028f, 0.11f, 8), skin, new Vector3(s * 0.098f, 0.115f, -0.012f), new Vector3(s * 0.7f, 0.75f, -0.35f), new Vector3(0.35f, 1f, 1f), "Ear");
                break;
            case "tusks":
                foreach (int s in new[] { -1, 1 })
                    Prim(head(), Cone(0.0085f, 0.04f, 6), ivory, new Vector3(s * 0.024f, 0.046f, 0.099f), new Vector3(s * 0.12f, 1f, 0.22f), Vector3.One, "Tusk");
                break;
            case "nose_long":
                Prim(head(), Cone(0.021f, 0.085f, 8), skin, new Vector3(0, 0.083f, 0.142f), new Vector3(0, -0.22f, 1f), new Vector3(0.85f, 1f, 1f), "Nose");
                break;
            case "snout":
                Prim(head(), new CapsuleMesh { Radius = 0.047f, Height = 0.2f, RadialSegments = 10, Rings = 4 }, skin, new Vector3(0, 0.06f, 0.14f), new Vector3(0, -0.12f, 1f), new Vector3(1f, 1f, 0.8f), "Snout");
                Prim(head(), new CapsuleMesh { Radius = 0.036f, Height = 0.15f, RadialSegments = 10, Rings = 4 }, skin, new Vector3(0, 0.022f, 0.13f), new Vector3(0, -0.2f, 1f), new Vector3(1f, 1f, 0.6f), "Jaw");
                foreach (int s in new[] { -1, 1 })
                    Prim(head(), Cone(0.006f, 0.022f, 5), ivory, new Vector3(s * 0.025f, 0.03f, 0.21f), Vector3.Down, Vector3.One, "Fang");
                break;
            case "horns":
                foreach (int s in new[] { -1, 1 })
                    Prim(head(), Cone(0.02f, 0.13f, 7), ivory, new Vector3(s * 0.055f, 0.2f, -0.05f), new Vector3(s * 0.25f, 0.55f, -0.8f), Vector3.One, "Horn");
                break;
            case "tail":
            {
                var pel = Attach(sk, "pelvis", "PelvisAddOns");
                Prim(pel, Cone(0.055f, 0.5f, 8), skin, new Vector3(0, -0.12f, -0.3f), new Vector3(0, -0.55f, -1f), Vector3.One, "Tail");
                break;
            }
            case "horns_curved":
            {
                // out from the brow, back over the skull, tips up again
                var horn = CharMaterials.Flat(look.Skin.Darkened(0.62f), 0.4f);
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 a = new(s * 0.055f, 0.185f, 0.05f), b = new(s * 0.1f, 0.255f, 0.0f), c = new(s * 0.115f, 0.265f, -0.09f), d = new(s * 0.095f, 0.31f, -0.165f);
                    void Seg(Vector3 p, Vector3 q, float r0, float r1) =>
                        Prim(head(), new CylinderMesh { BottomRadius = r0, TopRadius = r1, Height = p.DistanceTo(q) * 1.08f, RadialSegments = 8, Rings = 1 }, horn, (p + q) * 0.5f, q - p, Vector3.One, "Horn");
                    Seg(a, b, 0.024f, 0.02f); Seg(b, c, 0.02f, 0.014f); Seg(c, d, 0.014f, 0.002f);
                }
                break;
            }
            case "antlers":
            {
                // a circlet of twigs with a stag's antlers
                var bone = CharMaterials.Flat(new Color(0.42f, 0.31f, 0.2f), 0.75f);
                var twig = CharMaterials.Flat(new Color(0.2f, 0.13f, 0.07f), 0.9f);
                void Seg(Vector3 p, Vector3 q, float r0, float r1, Material m) =>
                    Prim(head(), new CylinderMesh { BottomRadius = r0, TopRadius = r1, Height = p.DistanceTo(q) * 1.08f, RadialSegments = 7, Rings = 1 }, m, (p + q) * 0.5f, q - p, Vector3.One, "Antler");
                for (int i = 0; i < 14; i++)
                {
                    float a0 = i * MathF.Tau / 14f, a1 = (i + 1) * MathF.Tau / 14f;
                    Seg(new Vector3(MathF.Sin(a0) * 0.098f, 0.165f + 0.008f * MathF.Sin(i * 2.3f), 0.012f + MathF.Cos(a0) * 0.118f), new Vector3(MathF.Sin(a1) * 0.098f, 0.165f + 0.008f * MathF.Sin(i * 2.3f + 2.3f), 0.012f + MathF.Cos(a1) * 0.118f), 0.011f, 0.011f, twig);
                }
                foreach (int s in new[] { -1, 1 })
                {
                    Vector3 a = new(s * 0.07f, 0.17f, 0.075f), b = new(s * 0.115f, 0.245f, 0.055f), c = new(s * 0.165f, 0.315f, 0.015f), d = new(s * 0.15f, 0.4f, -0.02f);
                    Seg(a, b, 0.016f, 0.014f, bone); Seg(b, c, 0.014f, 0.011f, bone); Seg(c, d, 0.011f, 0.003f, bone);
                    Seg(b, new Vector3(s * 0.11f, 0.305f, 0.11f), 0.01f, 0.003f, bone);
                    Seg(c, new Vector3(s * 0.225f, 0.365f, 0.04f), 0.01f, 0.003f, bone);
                    Seg((c + d) * 0.5f, new Vector3(s * 0.1f, 0.405f, 0.015f), 0.007f, 0.002f, bone);
                }
                break;
            }
            case "tail_spade":
            {
                var pel = Attach(sk, "pelvis", "PelvisAddOns");
                var pts = new[] { new Vector3(0, 0.02f, -0.1f), new Vector3(0.02f, -0.18f, -0.24f), new Vector3(0.05f, -0.42f, -0.33f), new Vector3(0.1f, -0.62f, -0.46f), new Vector3(0.14f, -0.66f, -0.64f) };
                for (int i = 0; i + 1 < pts.Length; i++)
                    Prim(pel, new CapsuleMesh { Radius = 0.026f - i * 0.005f, Height = pts[i].DistanceTo(pts[i + 1]) + 0.04f, RadialSegments = 8, Rings = 3 }, skin, (pts[i] + pts[i + 1]) * 0.5f, pts[i + 1] - pts[i], Vector3.One, "Tail");
                Prim(pel, Cone(0.05f, 0.12f, 6), skin, pts[^1] + new Vector3(0.012f, 0.01f, -0.06f), new Vector3(0.2f, 0.1f, -1f), new Vector3(1f, 1f, 0.35f), "Spade");
                break;
            }
            case "nose_round":
                Prim(head(), new SphereMesh { Radius = 0.024f, Height = 0.044f, RadialSegments = 12, Rings = 6 }, skin, new Vector3(0, 0.078f, 0.122f), Vector3.Up, new Vector3(1f, 1f, 1.1f), "Nose");
                break;
            case "claws":
                break; // sold by HandSize; kept as a recognised id
            case "spark": case "eldritch_orb":
            {
                // a small light that keeps the left hand company
                bool orb = id == "eldritch_orb";
                var col = orb ? look.Cloth2.Lerp(new Color(0.6f, 0.3f, 1f), 0.45f) : new Color(1f, 0.55f, 0.18f);
                var glow = new StandardMaterial3D { AlbedoColor = col.Darkened(0.5f), Roughness = 0.2f, EmissionEnabled = true, Emission = col, EmissionEnergyMultiplier = orb ? 3f : 4f };
                var hand = Attach(sk, "hand_l", "HandLight");
                var at = orb ? new Vector3(0, 0.03f, 0.21f) : new Vector3(0, 0.12f, 0.09f);
                Prim(hand, new SphereMesh { Radius = orb ? 0.05f : 0.026f, Height = orb ? 0.1f : 0.052f, RadialSegments = 16, Rings = 8 }, glow, at, Vector3.Up, Vector3.One, "Core");
                if (orb)
                    Prim(hand, new TorusMesh { InnerRadius = 0.062f, OuterRadius = 0.07f, Rings = 24, RingSegments = 6 }, metal, at, new Vector3(0.4f, 1f, 0.3f), Vector3.One, "Ring");
                hand.AddChild(new OmniLight3D { Name = "HandLamp", Position = at, LightColor = col, LightEnergy = 0.55f, OmniRange = 1.6f, ShadowEnabled = false });
                break;
            }
            case "wizard_hat":
                head().AddChild(Headgear.WizardHat(cloth, metal));
                break;
            case "straw_hat":
            {
                var straw = CharMaterials.Flat(new Color("c9a85a"), 0.95f, 0f, 0.4f);
                Prim(head(), new CylinderMesh { TopRadius = 0.27f, BottomRadius = 0.28f, Height = 0.012f, RadialSegments = 20 }, straw, new Vector3(0, 0.185f, -0.01f), new Vector3(0, 1f, -0.08f), Vector3.One, "HatBrim");
                Prim(head(), new SphereMesh { Radius = 0.115f, Height = 0.16f, IsHemisphere = true, RadialSegments = 14, Rings = 5 }, straw, new Vector3(0, 0.185f, -0.01f), new Vector3(0, 1f, -0.08f), Vector3.One, "HatDome");
                break;
            }
            case "feathered_cap":
            {
                // a soft cap worn to one side, with a long plume
                var felt = CharMaterials.Flat(look.Cloth.Darkened(0.15f), 0.92f, 0f, 0.4f);
                var plume = CharMaterials.Flat(look.Cloth2.Lerp(Colors.White, 0.35f), 0.8f, 0f, 0.6f);
                Prim(head(), new CylinderMesh { TopRadius = 0.15f, BottomRadius = 0.165f, Height = 0.02f, RadialSegments = 20 }, felt, new Vector3(0, 0.168f, -0.01f), new Vector3(0.16f, 1f, -0.1f), new Vector3(1f, 1f, 1.1f), "CapBrim");
                Prim(head(), new SphereMesh { Radius = 0.5f, Height = 0.5f, IsHemisphere = true, RadialSegments = 16, Rings = 6 }, felt, new Vector3(-0.01f, 0.17f, -0.02f), new Vector3(0.24f, 1f, -0.2f), new Vector3(0.27f, 0.2f, 0.3f), "CapCrown");
                Prim(head(), new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 6 }, plume, new Vector3(0.12f, 0.265f, -0.13f), new Vector3(0.3f, 0.7f, -0.9f), new Vector3(0.012f, 0.34f, 0.07f), "Plume");
                break;
            }
            case "lute":
            {
                var back = Attach(sk, "spine_03", "Lute");
                var wood = CharMaterials.Flat(new Color("7a4520"), 0.45f, 0f, 0.3f);
                var board = CharMaterials.Flat(new Color("d9a860"), 0.5f, 0f, 0.3f);
                var dark = CharMaterials.Flat(new Color("20140c"), 0.6f, 0f);
                var up = new Vector3(0.62f, 1f, 0.05f).Normalized();
                var c = new Vector3(-0.05f, -0.06f, -0.235f);
                Prim(back, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 18, Rings = 9 }, wood, c, up, new Vector3(0.27f, 0.36f, 0.13f), "Bowl");
                Prim(back, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 18, Rings = 9 }, board, c + new Vector3(0, 0, -0.045f), up, new Vector3(0.25f, 0.335f, 0.055f), "Board");
                Prim(back, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 12, Rings = 5 }, dark, c + up * 0.03f + new Vector3(0, 0, -0.07f), up, new Vector3(0.075f, 0.075f, 0.012f), "Hole");
                Prim(back, new BoxMesh { Size = new Vector3(0.034f, 0.34f, 0.022f) }, dark, c + up * 0.31f + new Vector3(0, 0, -0.045f), up, Vector3.One, "Neck");
                Prim(back, new BoxMesh { Size = new Vector3(0.05f, 0.1f, 0.02f) }, wood, c + up * 0.5f + new Vector3(0, 0, -0.03f), up, Vector3.One, "Pegs");
                break;
            }
            case "quiver":
            {
                var back = Attach(sk, "spine_03", "Quiver");
                var hide = CharMaterials.Flat(look.Leather, 0.85f, 0f, 0.4f);
                var fletch = CharMaterials.Flat(new Color("d8d0bc"), 0.9f, 0f, 0.4f);
                var up = new Vector3(-0.45f, 1f, -0.04f).Normalized();
                var c = new Vector3(-0.04f, -0.02f, -0.225f);
                Prim(back, new CylinderMesh { TopRadius = 0.055f, BottomRadius = 0.042f, Height = 0.44f, RadialSegments = 12 }, hide, c, up, Vector3.One, "Case");
                for (int i = 0; i < 6; i++)
                {
                    float a = i * Mathf.Tau / 6f;
                    var off = new Vector3(Mathf.Cos(a) * 0.028f, 0, Mathf.Sin(a) * 0.028f);
                    Prim(back, new BoxMesh { Size = new Vector3(0.006f, 0.2f, 0.024f) }, fletch, c + up * (0.27f + (i % 3) * 0.012f) + off, up, Vector3.One, "Arrow");
                }
                break;
            }
            case "crown":
            {
                var gold = CharMaterials.Flat(new Color("f0c84a"), 0.25f, 1f);
                Prim(head(), new TorusMesh { InnerRadius = 0.088f, OuterRadius = 0.102f, Rings = 20, RingSegments = 6 }, gold, new Vector3(0, 0.185f, -0.008f), new Vector3(0, 1f, -0.1f), new Vector3(1f, 2.4f, 1f), "Crown");
                for (int i = 0; i < 8; i++)
                {
                    float a = i * Mathf.Tau / 8f;
                    Prim(head(), Cone(0.012f, 0.045f, 4), gold, new Vector3(Mathf.Sin(a) * 0.095f, 0.215f, -0.008f + Mathf.Cos(a) * 0.095f - 0.003f), Vector3.Up, Vector3.One, "Spike");
                }
                break;
            }
            case "mask":
                Prim(head(), new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 14, Rings = 7 }, cloth2, new Vector3(0, 0.05f, 0.045f), Vector3.Up, new Vector3(0.158f, 0.1f, 0.19f), "Mask");
                break;
            case "helmet1": case "helmet2": case "helmet3":
                head().AddChild(Headgear.Helmet(id[^1] - '0', look.Metal));
                break;
            case "shoulderpads":
            {
                foreach (int s in new[] { -1, 1 })
                {
                    var att = Attach(sk, s < 0 ? "upperarm_r" : "upperarm_l", s < 0 ? "ShoulderR" : "ShoulderL");
                    // upperarm frame: Y along the arm, X up/down, Z front
                    float up = s < 0 ? 1f : -1f; // local X sign that points up in the T-pose
                    Prim(att, new SphereMesh { Radius = 0.5f, Height = 0.5f, IsHemisphere = true, RadialSegments = 14, Rings = 5 }, metal, new Vector3(up * 0.02f, 0.035f, 0f), new Vector3(up, -0.25f, 0), new Vector3(0.22f, 0.2f, 0.25f), "Pauldron");
                    Prim(att, new SphereMesh { Radius = 0.5f, Height = 0.5f, IsHemisphere = true, RadialSegments = 14, Rings = 5 }, metal, new Vector3(up * 0.012f, 0.11f, 0f), new Vector3(up, 0.35f, 0), new Vector3(0.17f, 0.14f, 0.2f), "PauldronLower");
                }
                break;
            }
            case "holy_symbol": case "amulet":
            {
                bool holy = id == "holy_symbol";
                var glow = holy ? new Color(1f, 0.85f, 0.45f) : new Color(1f, 0.15f, 0.1f);
                var m = CharMaterials.Flat(holy ? new Color("f0d070") : new Color("5a1010"), 0.3f, 1f, 0f, glow, holy ? 2.2f : 1.6f);
                var chest = Attach(sk, "spine_03", "ChestAddOns");
                float z = look.HasAddOn("tabard") || look.HasAddOn("robe") ? 0.2f : 0.175f;
                var p = new Vector3(0, 0.02f, z);
                Prim(chest, new TorusMesh { InnerRadius = 0.026f, OuterRadius = 0.036f, Rings = 16, RingSegments = 6 }, m, p, new Vector3(0, 0.1f, 1f), Vector3.One, "Symbol");
                if (holy)
                {
                    Prim(chest, new BoxMesh { Size = new Vector3(0.012f, 0.085f, 0.008f) }, m, p, Vector3.Up, Vector3.One, "SymbolV");
                    Prim(chest, new BoxMesh { Size = new Vector3(0.06f, 0.012f, 0.008f) }, m, p + new Vector3(0, 0.012f, 0), Vector3.Up, Vector3.One, "SymbolH");
                }
                else Prim(chest, new SphereMesh { Radius = 0.014f, Height = 0.028f, RadialSegments = 8, Rings = 4 }, m, p, Vector3.Up, Vector3.One, "Gem");
                break;
            }
            case "sash":
            {
                // a broad cloth belt, knotted at the hip, its ends hanging
                var silk = CharMaterials.Flat(look.Cloth2, 0.85f, 0f, 0.4f);
                var pel = Attach(sk, "pelvis", "PelvisAddOns");
                Prim(pel, new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 24, Rings = 1, CapTop = false, CapBottom = false }, silk, new Vector3(0, 0.1f, 0.006f), Vector3.Up, new Vector3(0.37f, 0.12f, 0.3f), "Sash");
                Prim(pel, new SphereMesh { Radius = 0.032f, Height = 0.055f, RadialSegments = 10, Rings = 5 }, silk, new Vector3(0.075f, 0.09f, 0.135f), Vector3.Up, Vector3.One, "Knot");
                Prim(pel, new BoxMesh { Size = new Vector3(0.05f, 0.34f, 0.012f) }, silk, new Vector3(0.06f, -0.08f, 0.155f), new Vector3(-0.05f, 1f, -0.1f), Vector3.One, "TailA");
                Prim(pel, new BoxMesh { Size = new Vector3(0.045f, 0.27f, 0.012f) }, silk, new Vector3(0.1f, -0.045f, 0.145f), new Vector3(0.12f, 1f, -0.1f), Vector3.One, "TailB");
                break;
            }
            case "beads":
            {
                var wood = CharMaterials.Flat(new Color("4a2414"), 0.35f);
                var chest = Attach(sk, "spine_03", "ChestAddOns");
                const int n = 26;
                for (int i = 0; i < n; i++)
                {
                    float a = Mathf.Tau * i / n, front = 0.5f + 0.5f * Mathf.Cos(a);
                    var p = new Vector3(Mathf.Sin(a) * 0.115f, 0.175f - 0.15f * front * front, Mathf.Lerp(-0.075f, 0.178f, Mathf.Sqrt(front)));
                    Prim(chest, new SphereMesh { Radius = 0.0135f, Height = 0.027f, RadialSegments = 8, Rings = 4 }, wood, p, Vector3.Up, Vector3.One, "Bead");
                }
                break;
            }
            case "leaf_mantle":
            {
                // overlapping leaves over the shoulders, three rows, no two alike
                var chest = Attach(sk, "spine_03", "ChestAddOns");
                var greens = new[] { new Color(0.16f, 0.27f, 0.08f), new Color(0.24f, 0.34f, 0.1f), new Color(0.36f, 0.33f, 0.1f), new Color(0.38f, 0.2f, 0.07f) }.Select(c => (Material)CharMaterials.Flat(c, 0.8f)).ToArray();
                for (int row = 0; row < 3; row++)
                {
                    int n = 20 + row * 3;
                    float w = 0.215f - row * 0.045f, y = 0.125f + row * 0.035f;
                    for (int i = 0; i < n; i++)
                    {
                        float a = Mathf.Tau * (i + row * 0.5f) / n, sx = Mathf.Sin(a), cz = Mathf.Cos(a);
                        var p = new Vector3(sx * w, y - 0.03f * Mathf.Abs(cz) + 0.006f * Mathf.Sin(i * 5.1f), 0.03f + cz * (0.145f - row * 0.018f));
                        var down = new Vector3(sx * 0.75f, -1f, cz * 0.55f);
                        Prim(chest, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 4 }, greens[(i * 7 + row * 3) % 4], p, down, new Vector3(0.052f, 0.115f, 0.016f), "Leaf");
                    }
                }
                break;
            }
            case "pouch":
            {
                var pel = Attach(sk, "pelvis", "PelvisAddOns");
                Prim(pel, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 5 }, leather, new Vector3(0.17f, 0.02f, 0.07f), Vector3.Up, new Vector3(0.09f, 0.12f, 0.08f), "Pouch");
                break;
            }
            case "robe":
                rig.AddSkinned(SkinnedCloth.Robe(sk, look.Variant == LookVariant.Ghost ? 0.19f : 0.225f), cloth, "Robe");
                break;
            case "tabard":
            {
                bool overRobe = look.HasAddOn("robe");
                var trim = CharMaterials.Flat(look.Metal.Lerp(look.Cloth2, 0.25f), 0.45f, 0.6f);
                var main = CharMaterials.Flat(look.Cloth.Lerp(Colors.White, 0.08f), 0.9f, 0f, 0.5f);
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: true, halfWidthTop: 0.135f, halfWidthBottom: 0.15f, yTop: 1.47f, yBottom: 0.52f, hemZ: overRobe ? 0.245f : 0.2f, lift: 0.0f), trim, "TabardTrimF");
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: true, halfWidthTop: 0.115f, halfWidthBottom: 0.128f, yTop: 1.465f, yBottom: 0.545f, hemZ: overRobe ? 0.245f : 0.2f, lift: 0.006f), main, "TabardF");
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: false, halfWidthTop: 0.135f, halfWidthBottom: 0.15f, yTop: 1.5f, yBottom: 0.52f, hemZ: overRobe ? 0.245f : 0.2f, lift: 0.0f), trim, "TabardTrimB");
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: false, halfWidthTop: 0.115f, halfWidthBottom: 0.128f, yTop: 1.495f, yBottom: 0.545f, hemZ: overRobe ? 0.245f : 0.2f, lift: 0.006f), main, "TabardB");
                break;
            }
            case "apron":
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: true, halfWidthTop: 0.15f, halfWidthBottom: 0.2f, yTop: 1.3f, yBottom: 0.58f, hemZ: 0.2f, lift: 0.004f, wrap: 0.5f),
                    CharMaterials.Flat(new Color("d8d2c0").Lerp(look.Cloth, 0.25f), 0.92f, 0f, 0.4f), "Apron");
                break;
            case "cloak":
            {
                // A heavy winter cloak: a long back sheet wrapping well round the sides, and its two front edges.
                var wool = CharMaterials.Woven(look.Cloth2.Lerp(look.Cloth, 0.15f), 0.95f, 0.25f, 1f);
                bool overRobe = look.HasAddOn("robe");
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: false, halfWidthTop: 0.215f, halfWidthBottom: 0.34f, yTop: 1.54f, yBottom: 0.3f, hemZ: overRobe ? 0.34f : 0.31f, lift: 0.03f, wrap: 0.95f, folds: 1f, shoulders: true), wool, "Cloak");
                // the cloak's front edges fall from the shoulders on either side of the opening, so the chest shows between them
                foreach (int sx in new[] { -1, 1 })
                    rig.AddSkinned(SkinnedCloth.Sheet(sk, front: true, halfWidthTop: 0.07f, halfWidthBottom: 0.085f, yTop: 1.54f, yBottom: 0.62f, hemZ: overRobe ? 0.27f : 0.235f, lift: 0.03f, wrap: 0.4f, xCentre: sx * 0.145f, folds: 0.7f, shoulders: true), wool, sx < 0 ? "CloakEdgeR" : "CloakEdgeL");
                break;
            }
            case "fur_collar": case "fur_collar_dark":
            {
                var fur = CharMaterials.Flat(id == "fur_collar" ? Archetypes.FurTone(look) : new Color("33261c"), 0.98f, 0f, 1f);
                var chest = Attach(sk, "spine_03", "FurCollar");
                Prim(chest, new TorusMesh { InnerRadius = 0.07f, OuterRadius = 0.2f, Rings = 18, RingSegments = 8 }, fur, new Vector3(0, 0.165f, 0.005f), new Vector3(0, 1f, 0.12f), new Vector3(1.0f, 0.62f, 0.82f), "Collar");
                break;
            }
            case "scarf":
            {
                var knit = CharMaterials.Flat(new Color[] { new("7a2a22"), new("2f4a5a"), new("6a5a2a"), new("3f5a3a"), new("5a3a5a") }[(int)(look.StableHash() % 5)], 0.95f, 0f, 0.8f);
                var chest = Attach(sk, "spine_03", "Scarf");
                Prim(chest, new TorusMesh { InnerRadius = 0.06f, OuterRadius = 0.135f, Rings = 16, RingSegments = 8 }, knit, new Vector3(0, 0.185f, 0.01f), new Vector3(0, 1f, 0.15f), new Vector3(1.0f, 0.75f, 0.9f), "Wrap");
                Prim(chest, new BoxMesh { Size = new Vector3(0.06f, 0.2f, 0.02f) }, knit, new Vector3(0.055f, 0.07f, 0.243f), new Vector3(0.06f, 1f, 0.04f), Vector3.One, "Tail");
                break;
            }
            case "fur_cap":
            {
                var fur = CharMaterials.Flat(Archetypes.FurTone(look).Darkened(0.1f), 0.98f, 0f, 1f);
                var h = head();
                Prim(h, new SphereMesh { Radius = 0.5f, Height = 0.5f, IsHemisphere = true, RadialSegments = 16, Rings = 6 }, fur, new Vector3(0, 0.135f, -0.012f), new Vector3(0, 1f, -0.1f), new Vector3(0.262f, 0.25f, 0.28f), "Cap");
                Prim(h, new TorusMesh { InnerRadius = 0.105f, OuterRadius = 0.15f, Rings = 18, RingSegments = 8 }, fur, new Vector3(0, 0.14f, -0.012f), new Vector3(0, 1f, -0.1f), new Vector3(1f, 1.1f, 1.06f), "CapBrim");
                break;
            }
            case "mittens":
            {
                var knit = CharMaterials.Flat(look.Leather.Lerp(look.Cloth2, 0.4f), 0.95f, 0f, 0.7f);
                foreach (var hb in new[] { "hand_l", "hand_r" })
                {
                    if (sk.FindBone(hb) < 0) continue;
                    var att = Attach(sk, hb, "Mitten_" + hb);
                    Prim(att, new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 5 }, knit, new Vector3(0, 0.06f, 0), Vector3.Up, new Vector3(0.1f, 0.17f, 0.085f), "Mitten");
                }
                break;
            }
            case "cape":
                rig.AddSkinned(SkinnedCloth.Sheet(sk, front: false, halfWidthTop: 0.19f, halfWidthBottom: 0.3f, yTop: 1.53f, yBottom: 0.42f, hemZ: 0.3f, lift: 0.022f, wrap: 0.6f, folds: 1f, shoulders: true), cloth, "Cape");
                break;
        }
    }

    /// <summary>Scales/centres <paramref name="model"/> so its AABB extent on fitAxis equals size and its centre sits at pos.</summary>
}

/// <summary>Cloth pieces skinned to the Quaternius rig so they follow the legs and spine.</summary>
public static class SkinnedCloth
{
    public sealed record Piece(ArrayMesh Mesh, Skin Skin);

    static readonly string[] Bones = { "pelvis", "thigh_l", "thigh_r", "calf_l", "calf_r", "spine_01", "spine_02", "spine_03" };

    static Skin MakeSkin(Skeleton3D sk)
    {
        var skin = new Skin();
        foreach (var b in Bones)
        {
            int i = sk.FindBone(b);
            skin.AddNamedBind(b, i >= 0 ? sk.GetBoneGlobalRest(i).AffineInverse() : Transform3D.Identity);
        }
        return skin;
    }

    struct Frame { public float PelvisY, HipY, KneeY, AnkleY, S1, S2, S3; }

    static Frame FrameOf(Skeleton3D sk)
    {
        float Y(string b, float d) { int i = sk.FindBone(b); return i >= 0 ? sk.GetBoneGlobalRest(i).Origin.Y : d; }
        return new Frame { PelvisY = Y("pelvis", 0.95f), HipY = Y("thigh_l", 0.97f), KneeY = Y("calf_l", 0.54f), AnkleY = Y("foot_l", 0.09f), S1 = Y("spine_01", 1.07f), S2 = Y("spine_02", 1.2f), S3 = Y("spine_03", 1.33f) };
    }

    // weights for a cloth point, 4 influences max (indices into Bones)
    static void Weights(in Frame f, float x, float y, float legFollow, int[] bi, float[] bw)
    {
        Array.Clear(bi); Array.Clear(bw);
        float wl = Mathf.SmoothStep(-0.09f, 0.09f, x), wr = 1f - wl;
        if (y >= f.S3) { bi[0] = 7; bw[0] = 1; }
        else if (y >= f.S2) { float t = (y - f.S2) / (f.S3 - f.S2); bi[0] = 6; bw[0] = 1 - t; bi[1] = 7; bw[1] = t; }
        else if (y >= f.S1) { float t = (y - f.S1) / (f.S2 - f.S1); bi[0] = 5; bw[0] = 1 - t; bi[1] = 6; bw[1] = t; }
        else if (y >= f.HipY) { float t = Mathf.Clamp((y - f.HipY) / (f.S1 - f.HipY), 0, 1); bi[0] = 0; bw[0] = 1 - t; bi[1] = 5; bw[1] = t; }
        else if (y >= f.KneeY)
        {
            float t = (f.HipY - y) / (f.HipY - f.KneeY);
            float leg = Mathf.Min(1f, t * 1.4f) * legFollow;
            bi[0] = 0; bw[0] = 1 - leg; bi[1] = 1; bw[1] = leg * wl; bi[2] = 2; bw[2] = leg * wr;
        }
        else
        {
            float t = Mathf.Clamp((f.KneeY - y) / (f.KneeY - f.AnkleY), 0, 1);
            float calf = t * 0.8f;
            // no pelvis below the knee (4-influence limit); legFollow < 1 is approximated by favouring the thigh
            float th = 1 - calf;
            bi[0] = 1; bw[0] = th * wl; bi[1] = 2; bw[1] = th * wr; bi[2] = 3; bw[2] = calf * wl; bi[3] = 4; bw[3] = calf * wr;
        }
    }

    static Piece Commit(Skeleton3D sk, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> idx, List<int> b, List<float> w, List<Vector2>? uv2 = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = v.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = n.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        if (uv2 != null) arrays[(int)Mesh.ArrayType.TexUV2] = uv2.ToArray();
        arrays[(int)Mesh.ArrayType.Bones] = b.ToArray();
        arrays[(int)Mesh.ArrayType.Weights] = w.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return new Piece(mesh, MakeSkin(sk));
    }

    /// <summary>Ankle-length skirt from the waist; legs push it around as they move.</summary>
    public static Piece Robe(Skeleton3D sk, float hemRadius = 0.3f)
    {
        var f = FrameOf(sk);
        const int rings = 18, seg = 72;
        float yTop = f.S1 + 0.03f, yBot = f.AnkleY + 0.04f;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var idx = new List<int>(); var b = new List<int>(); var w = new List<float>();
        var bi = new int[4]; var bw = new float[4];
        for (int r = 0; r <= rings; r++)
        {
            float t = r / (float)rings;
            float y = Mathf.Lerp(yTop, yBot, t);
            float e = Mathf.Pow(t, 1.25f);
            float rx = Mathf.Lerp(0.185f, hemRadius, e), rz = Mathf.Lerp(0.15f, hemRadius * 0.88f, e);
            if (r == 0) { rx *= 0.8f; rz *= 0.8f; }
            for (int s = 0; s <= seg; s++)
            {
                float a = s / (float)seg * Mathf.Tau;
                float fall = Mathf.Sin(a * 11f + 1.2f * Mathf.Sin(a * 3f)) * 0.7f + Mathf.Sin(a * 19f + 2f) * 0.3f;   // -1 valley … 1 ridge
                float fold = 1f + 0.075f * Mathf.Pow(t, 0.8f) * fall;
                float x = Mathf.Sin(a) * rx * fold, z = Mathf.Cos(a) * rz * fold - 0.02f;
                v.Add(new Vector3(x, y, z));
                n.Add(new Vector3(Mathf.Sin(a) / rx, 0.25f / (rx + rz), Mathf.Cos(a) / rz).Normalized());
                uv.Add(new Vector2(s / (float)seg * 1.6f, (yTop - y)));
                uv2.Add(new Vector2(t, fall * 0.5f + 0.5f));
                Weights(f, x, y, 0.92f, bi, bw);
                for (int k = 0; k < 4; k++) { b.Add(bi[k]); w.Add(bw[k]); }
            }
        }
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < seg; s++)
            {
                int i0 = r * (seg + 1) + s, i1 = i0 + 1, i2 = i0 + seg + 1, i3 = i2 + 1;
                idx.Add(i0); idx.Add(i1); idx.Add(i2); idx.Add(i1); idx.Add(i3); idx.Add(i2);
            }
        return Commit(sk, v, n, uv, idx, b, w, uv2);
    }

    /// <summary>A hanging panel in front of (tabard, apron) or behind (cape) the body.</summary>
    public static Piece Sheet(Skeleton3D sk, bool front, float halfWidthTop, float halfWidthBottom, float yTop, float yBottom, float hemZ, float lift, float wrap = 0.25f, float xCentre = 0f, float folds = 0.35f, bool shoulders = false)
    {
        var f = FrameOf(sk);
        const int rows = 18; int cols = halfWidthBottom > 0.15f ? 32 : 12;
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var uv2 = new List<Vector2>(); var idx = new List<int>(); var b = new List<int>(); var w = new List<float>();
        var bi = new int[4]; var bw = new float[4];
        float sign = front ? 1f : -1f;
        for (int r = 0; r <= rows; r++)
        {
            float t = r / (float)rows;
            float y = Mathf.Lerp(yTop, yBottom, t);
            // distance of the body surface from the spine line at this height
            float zBody = front
                ? (y > f.S3 + 0.08f ? Mathf.Lerp(0.155f, 0.11f, Mathf.Clamp((y - f.S3 - 0.08f) / 0.12f, 0, 1)) : y > f.S1 ? 0.165f : Mathf.Lerp(0.165f, hemZ, Mathf.Clamp((f.S1 - y) / (f.S1 - f.KneeY), 0, 1)))
                : (y > f.S3 + 0.1f ? 0.15f : y > f.S1 ? 0.155f : Mathf.Lerp(0.155f, hemZ, Mathf.Clamp((f.S1 - y) / (f.S1 - f.KneeY), 0, 1)));
            float hw = Mathf.Lerp(halfWidthTop, halfWidthBottom, t);
            for (int c = 0; c <= cols; c++)
            {
                float u = c / (float)cols * 2f - 1f;
                float x = xCentre + u * hw;
                float z = sign * (zBody + lift - wrap * hw * u * u * 0.6f - Mathf.Abs(xCentre) * 0.35f) - 0.02f;
                // cloth hangs in uneven folds that open towards the hem
                float m = x * 46f, fall = Mathf.Sin(m + 1.3f * Mathf.Sin(m * 0.37f + 0.8f)) * 0.75f + Mathf.Sin(m * 1.9f + 1.7f) * 0.25f;   // -1 valley … 1 ridge
                z += sign * fall * folds * 0.026f * Mathf.Pow(t, 0.7f);
                float yy = y + folds * 0.012f * fall * Mathf.SmoothStep(0.75f, 1f, t);
                if (shoulders)
                {
                    // the top edge lies on the shoulders: it slopes down from the neck and closes in on it
                    float top = 1f - Mathf.SmoothStep(0f, 0.13f, t), ax = Mathf.Abs(x);
                    yy -= top * Mathf.Max(0f, ax - 0.07f) * 0.55f;
                    z = Mathf.Lerp(z, sign * (front ? 0.02f : Mathf.Lerp(0.125f, 0.01f, Mathf.Clamp((ax - 0.06f) / 0.14f, 0f, 1f))) - 0.02f, top);
                }
                v.Add(new Vector3(x, yy, z));
                uv.Add(new Vector2(x, yTop - y));
                uv2.Add(new Vector2(t, fall * 0.5f + 0.5f));
                Weights(f, x, y, front ? 0.75f : 0.45f, bi, bw);
                for (int k = 0; k < 4; k++) { b.Add(bi[k]); w.Add(bw[k]); }
            }
        }
        Vector3 At(int r, int c) => v[Math.Clamp(r, 0, rows) * (cols + 1) + Math.Clamp(c, 0, cols)];
        for (int r = 0; r <= rows; r++)
            for (int c = 0; c <= cols; c++)
            {
                var across = (At(r, c + 1) - At(r, c - 1)).Cross(At(r - 1, c) - At(r + 1, c)).Normalized();
                n.Add(across * sign);
            }
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i0 = r * (cols + 1) + c, i1 = i0 + 1, i2 = i0 + cols + 1, i3 = i2 + 1;
                if (!front) { idx.Add(i0); idx.Add(i2); idx.Add(i1); idx.Add(i1); idx.Add(i2); idx.Add(i3); }
                else { idx.Add(i0); idx.Add(i1); idx.Add(i2); idx.Add(i1); idx.Add(i3); idx.Add(i2); }
            }
        return Commit(sk, v, n, uv, idx, b, w, uv2);
    }
}
