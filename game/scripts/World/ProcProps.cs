using System;
using System.Collections.Generic;
using Godot;
using DmGame.Render;

namespace DmGame.World;

/// <summary>
/// Procedural props for object kinds that have no kit model: built from chamfered boxes, cylinders, lumpy rocks
/// and PBR prop materials. Each builder draws into a <see cref="PropBuilder"/> in the prop's local frame
/// (origin on the ground at the footprint centre, +Z front). Register new builders in <see cref="Table"/>.
/// </summary>
public static partial class ProcProps
{
    public static readonly Dictionary<string, Action<PropBuilder>> Table = new()
    {
        ["generic"] = Generic, ["pillar"] = Pillar, ["statue"] = Statue, ["altar"] = Altar, ["sarcophagus"] = Sarcophagus,
        ["coffin"] = Coffin, ["grave"] = Grave, ["brazier"] = Brazier, ["campfire"] = Campfire, ["fireplace"] = Fireplace,
        ["torch_stand"] = TorchStand, ["candelabra"] = Candelabra, ["lamp_post"] = LampPost, ["well"] = Well, ["fountain"] = Fountain,
        ["door"] = Door, ["window"] = Window, ["stairs"] = Stairs, ["ladder"] = Ladder, ["trapdoor"] = Trapdoor,
        ["portal_arch"] = PortalArch, ["magic_circle"] = MagicCircle, ["table"] = Table_, ["throne"] = Throne, ["counter"] = Counter,
        ["keg"] = Keg, ["tent"] = Tent, ["bedroll"] = Bedroll, ["rug"] = Rug, ["bones"] = Bones, ["rubble"] = Rubble,
        ["boulder"] = Boulder, ["stalagmite"] = Stalagmite, ["crystal"] = Crystal, ["mushrooms"] = Mushrooms, ["stump"] = Stump,
        ["log"] = Log, ["reeds"] = Reeds, ["lily_pads"] = LilyPads, ["lever"] = Lever, ["chains"] = Chains, ["sign"] = Sign,
        ["hay"] = Hay, ["woodpile"] = Woodpile, ["fence"] = Fence, ["boat"] = Boat, ["ship"] = Ship, ["bridge_wreck"] = BridgeWreck, ["ferry_raft"] = FerryRaft, ["ferry_cable"] = FerryCable, ["crane"] = Crane, ["stone_block"] = StoneBlock, ["barge"] = Barge, ["snow_patch"] = SnowPatch, ["sledge"] = Sledge, ["post"] = Post, ["decal"] = Decal,
        ["lava_vent"] = LavaVent, ["spit"] = Spit, ["forge"] = Forge, ["trough"] = Trough, ["obelisk"] = Obelisk,
        ["font"] = Font, ["lectern"] = Lectern, ["wall_art"] = WallArt_, ["rack"] = Rack, ["target"] = Target,
        ["grate"] = Grate, ["beam"] = SupportBeam, ["ore"] = Ore, ["mine_cart"] = MineCart, ["vines"] = Vines,
        ["nest"] = Nest, ["cocoon"] = Cocoon, ["cobweb"] = Cobweb, ["fishing_net"] = FishingNet, ["trap"] = Trap, ["scarecrow"] = Scarecrow,
        ["crops"] = Crops, ["platform"] = Platform, ["pile"] = SupplyPile, ["stones"] = SteppingStones, ["cave_mouth"] = CaveMouth,
        ["bed"] = Bed, ["wardrobe"] = Wardrobe, ["tub"] = Tub, ["torture"] = Torture, ["globe"] = Globe, ["beehive"] = Beehive,
        ["corpse"] = Corpse, ["cart"] = Cart, ["bench"] = Bench, ["stall"] = Stall,
        ["waterwheel"] = Waterwheel, ["millstones"] = Millstones, ["trip_hammer"] = TripHammer, ["dye_vat"] = DyeVat, ["drying_frame"] = DryingFrame,
        ["kiln"] = Kiln, ["charcoal_clamp"] = CharcoalClamp, ["salt_pan"] = SaltPan, ["salt_heap"] = SaltHeap,
        ["none"] = _ => { }, ["stove"] = Stove, ["stanchion"] = Stanchion, ["ship_lantern"] = ShipLantern,
    };

    public static void Build(string name, PropBuilder b)
    {
        if (!Table.TryGetValue(name, out var f)) { GD.PushWarning($"ProcProps: no builder '{name}'"); f = Generic; }
        f(b);
    }

    private static Vector3 V(float x, float y, float z) => new(x, y, z);
    private static Color Sh(float v) => new(v, v, v, 1);

    // ------------------------------------------------------------------ fallback

    /// <summary>Unknown kinds: a small neutral heap (crate, sack, bundle) rather than a grey box.</summary>
    private static void Generic(PropBuilder b)
    {
        var w = b.M("wood_old"); var c = b.M("canvas");
        w.Push(V(-0.18f, 0, 0.05f), b.Range(-20, 20, 1));
        w.Box(V(0, 0.28f, 0), V(0.6f, 0.56f, 0.6f), 0.02f);
        foreach (int s in new[] { -1, 1 }) { w.Tint = Sh(0.75f); w.Box(V(0, 0.28f, s * 0.305f), V(0.64f, 0.08f, 0.02f)); w.Box(V(s * 0.305f, 0.28f, 0), V(0.02f, 0.08f, 0.64f)); w.Tint = Colors.White; }
        w.Pop();
        c.Sphere(V(0.32f, 0.2f, -0.12f), V(0.26f, 0.22f, 0.24f), 6, 10);
        c.Sphere(V(0.3f, 0.43f, -0.12f), V(0.09f, 0.07f, 0.09f), 4, 8);
    }

    // ------------------------------------------------------------------ architecture

    private static void Pillar(PropBuilder b)
    {
        var s = b.M("stone");
        bool broken = b.Is("broken");
        float h = broken ? b.Range(0.9f, 2.0f, 1) : 3.5f;
        s.Box(V(0, 0.14f, 0), V(1.05f, 0.28f, 1.05f), 0.04f);
        s.Box(V(0, 0.36f, 0), V(0.88f, 0.16f, 0.88f), 0.04f);
        s.Cylinder(V(0, 0.44f, 0), 0.36f, 0.31f, h - 0.44f - (broken ? 0 : 0.42f), 10, false, true);
        // drum joints
        for (float y = 1.1f; y < h - 0.5f; y += 0.85f) s.Cylinder(V(0, y, 0), 0.375f, 0.375f, 0.05f, 10, true, true);
        if (!broken)
        {
            s.Cylinder(V(0, h - 0.42f, 0), 0.33f, 0.46f, 0.16f, 10, false, true);
            s.Box(V(0, h - 0.17f, 0), V(1.0f, 0.22f, 1.0f), 0.04f);
        }
        else
        {
            s.Push(new Transform3D(Basis.FromEuler(V(0.3f, b.R(2) * 6f, 0.12f)), V(0, h, 0)));
            s.Cylinder(V(0, -0.08f, 0), 0.3f, 0.2f, 0.25f, 7, true, true);
            s.Pop();
            var r = b.M("stone");
            for (int i = 0; i < 4; i++)
                r.Rock(V(b.Range(-0.8f, 0.8f, 10 + i), 0.1f, b.Range(-0.8f, 0.8f, 20 + i)), V(0.2f, 0.14f, 0.17f) * b.Range(0.7f, 1.5f, 30 + i), b.Seed + (uint)i);
        }
    }

    private static void Statue(PropBuilder b)
    {
        var s = b.M(b.Is("gargoyle") ? "stone_dark" : "stone");
        bool broken = b.Is("broken");
        s.Box(V(0, 0.2f, 0), V(1.0f, 0.4f, 1.0f), 0.05f);
        s.Box(V(0, 0.52f, 0), V(0.78f, 0.24f, 0.78f), 0.04f);
        float y0 = 0.64f;
        if (b.Is("gargoyle"))
        {
            // crouched winged beast
            s.Sphere(V(0, y0 + 0.32f, -0.05f), V(0.3f, 0.3f, 0.36f), 7, 10);
            s.Sphere(V(0, y0 + 0.68f, 0.2f), V(0.18f, 0.17f, 0.2f), 6, 9);
            s.Cylinder(V(-0.1f, y0 + 0.8f, 0.18f), 0.04f, 0f, 0.2f, 5); s.Cylinder(V(0.1f, y0 + 0.8f, 0.18f), 0.04f, 0f, 0.2f, 5);
            foreach (int sg in new[] { -1, 1 })
            {
                s.Triangle(V(sg * 0.15f, y0 + 0.55f, -0.2f), V(sg * 0.75f, y0 + 1.05f, -0.45f), V(sg * 0.5f, y0 + 0.3f, -0.4f));
                s.Triangle(V(sg * 0.5f, y0 + 0.3f, -0.4f), V(sg * 0.75f, y0 + 1.05f, -0.45f), V(sg * 0.15f, y0 + 0.55f, -0.2f));
                s.Box(V(sg * 0.2f, y0 + 0.1f, 0.22f), V(0.14f, 0.2f, 0.3f), 0.03f);
            }
            return;
        }
        // robed, hooded figure: reads clearly from above
        float top = broken ? 1.05f : 1.75f;
        s.Cylinder(V(0, y0, 0), 0.36f, 0.24f, 0.95f, 10, false, true);
        if (top > 1.2f)
        {
            s.Cylinder(V(0, y0 + 0.95f, 0), 0.26f, 0.2f, 0.42f, 10, false, true);
            s.Sphere(V(0, y0 + 1.38f, 0), V(0.3f, 0.12f, 0.2f), 5, 10);          // shoulders
            s.Sphere(V(0, y0 + 1.6f, 0.02f), V(0.15f, 0.18f, 0.16f), 7, 10);      // head
            s.Sphere(V(0, y0 + 1.63f, -0.03f), V(0.19f, 0.2f, 0.2f), 6, 10);      // hood
            // arms folded onto a sword planted in front
            foreach (int sg in new[] { -1, 1 }) s.Beam(V(sg * 0.27f, y0 + 1.33f, 0.02f), V(sg * 0.04f, y0 + 0.98f, 0.27f), 0.075f, 0.06f, 7);
            s.Box(V(0, y0 + 0.5f, 0.3f), V(0.07f, 1.0f, 0.03f), 0.01f);
            s.Box(V(0, y0 + 0.97f, 0.3f), V(0.32f, 0.05f, 0.05f), 0.01f);
        }
        else
        {
            s.Rock(V(0, y0 + 1.0f, 0), V(0.26f, 0.1f, 0.22f), b.Seed);
            s.Rock(V(0.6f, 0.14f, 0.5f), V(0.2f, 0.18f, 0.2f), b.Seed + 5);
            s.Rock(V(-0.5f, 0.1f, 0.62f), V(0.16f, 0.12f, 0.14f), b.Seed + 9);
        }
    }

    private static void Altar(PropBuilder b)
    {
        var s = b.M("stone"); float w = Mathf.Max(b.W - 0.5f, 1.4f);
        s.Box(V(0, 0.09f, 0), V(w + 0.3f, 0.18f, 1.3f), 0.03f);
        s.Box(V(0, 0.5f, 0), V(w - 0.25f, 0.66f, 0.8f), 0.04f);
        foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * (w * 0.5f - 0.2f), 0.5f, 0), V(0.3f, 0.66f, 1.0f), 0.04f);
        s.Box(V(0, 0.93f, 0), V(w + 0.1f, 0.2f, 1.15f), 0.05f);
        var c = b.M("cloth_red");
        c.Box(V(0, 1.035f, 0), V(0.7f, 0.015f, 1.19f)); c.Box(V(0, 0.8f, 0.585f), V(0.7f, 0.46f, 0.015f)); c.Box(V(0, 0.8f, -0.585f), V(0.7f, 0.46f, 0.015f));
        var g = b.M("gold");
        g.Cylinder(V(0, 1.045f, 0), 0.16f, 0.2f, 0.07f, 12); g.Cylinder(V(0, 1.045f, 0), 0.05f, 0.05f, 0.03f, 8);
        foreach (int sg in new[] { -1, 1 })
        {
            g.Cylinder(V(sg * (w * 0.5f - 0.22f), 1.03f, 0), 0.07f, 0.035f, 0.1f, 8);
            b.M("wax").Cylinder(V(sg * (w * 0.5f - 0.22f), 1.13f, 0), 0.03f, 0.03f, 0.2f, 8);
            b.Fire(V(sg * (w * 0.5f - 0.22f), 1.36f, 0), 0.22f, "candle");
        }
    }

    private static void Sarcophagus(PropBuilder b)
    {
        var s = b.M("stone"); float len = Mathf.Max(b.D - 0.9f, 2.3f), wid = 1.05f;
        s.Box(V(0, 0.1f, 0), V(wid + 0.3f, 0.2f, len + 0.3f), 0.03f);
        s.Box(V(0, 0.55f, 0), V(wid, 0.72f, len), 0.05f);
        // panel pilasters
        s.Tint = Sh(0.86f);
        for (int i = -1; i <= 1; i++) foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * (wid * 0.5f + 0.01f), 0.55f, i * len * 0.33f), V(0.06f, 0.6f, 0.14f), 0.015f);
        s.Tint = Colors.White;
        var lid = b.M("stone_smooth");
        bool open = b.StateOf("open") == "true" || b.StateOf("looted") == "true";
        lid.Push(new Transform3D(Basis.FromEuler(V(0, open ? 0.22f : 0f, 0)), V(open ? 0.42f : 0, 0.91f, 0)));
        lid.Box(V(0, 0.06f, 0), V(wid + 0.16f, 0.12f, len + 0.16f), 0.03f);
        lid.Box(V(0, 0.16f, 0), V(wid - 0.1f, 0.1f, len - 0.1f), 0.045f);
        // effigy: body, head, hands, sword
        lid.Sphere(V(0, 0.26f, 0.12f), V(0.25f, 0.11f, len * 0.33f), 6, 10);
        lid.Sphere(V(0, 0.3f, -len * 0.33f), V(0.14f, 0.13f, 0.16f), 6, 10);
        lid.Box(V(0, 0.36f, 0.2f), V(0.05f, 0.03f, len * 0.5f), 0.01f); lid.Box(V(0, 0.36f, -0.12f), V(0.3f, 0.03f, 0.05f), 0.01f);
        lid.Pop();
    }

    private static void Coffin(PropBuilder b)
    {
        var w = b.M("wood_dark"); var i = b.M("iron_dark");
        w.Box(V(0, 0.22f, 0), V(0.7f, 0.44f, 1.85f), 0.03f);
        w.Tint = Sh(0.85f); w.Box(V(0, 0.47f, 0), V(0.74f, 0.06f, 1.89f), 0.02f); w.Tint = Colors.White;
        foreach (float z in new[] { -0.6f, 0f, 0.6f }) i.Box(V(0, 0.25f, z), V(0.76f, 0.5f, 0.05f), 0.005f);
        b.M("gold").Box(V(0, 0.505f, -0.45f), V(0.2f, 0.01f, 0.3f));
    }

    private static void Grave(PropBuilder b)
    {
        var s = b.M(b.R(1) > 0.5f ? "stone" : "rock_mossy");
        if (b.Is("slab"))
        {
            s.Box(V(0, 0.1f, 0), V(1.0f, 0.2f, 1.8f), 0.04f); s.Box(V(0, 0.23f, 0), V(0.8f, 0.06f, 1.6f), 0.02f);
            return;
        }
        float tilt = b.Range(-0.12f, 0.12f, 2);
        s.Push(new Transform3D(Basis.FromEuler(V(tilt, 0, b.Range(-0.08f, 0.08f, 3))), V(0, 0, -0.62f)));
        float h = b.Range(0.75f, 1.05f, 4);
        s.Box(V(0, h * 0.5f, 0), V(0.62f, h, 0.15f), 0.03f);
        if (b.R(5) > 0.4f) s.Cylinder(V(0, h, -0.075f), 0.31f, 0.31f, 0.15f, 12, true, true); // rounded top (lying disc)
        s.Pop();
        var d = b.M("dirt");
        d.Sphere(V(0, 0.0f, 0.2f), V(0.5f, 0.16f, 0.85f), 5, 10);
    }

    // ------------------------------------------------------------------ fire and light

    private static void Brazier(PropBuilder b)
    {
        var i = b.M("iron_dark");
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.Tau * k / 3 + 0.4f;
            i.Beam(V(Mathf.Cos(a) * 0.38f, 0, Mathf.Sin(a) * 0.38f), V(Mathf.Cos(a) * 0.16f, 0.82f, Mathf.Sin(a) * 0.16f), 0.03f, 0.025f, 6);
        }
        i.Cylinder(V(0, 0.36f, 0), 0.25f, 0.25f, 0.025f, 10, true, true);
        i.Cylinder(V(0, 0.78f, 0), 0.16f, 0.4f, 0.26f, 12, true, false);
        i.Cylinder(V(0, 1.03f, 0), 0.42f, 0.42f, 0.03f, 12, false, false);
        var coal = b.M("coal"); coal.Sphere(V(0, 0.96f, 0), V(0.34f, 0.1f, 0.34f), 5, 10);
        b.M("glow:#ff5a14:2.5").Sphere(V(0, 0.99f, 0), V(0.24f, 0.06f, 0.24f), 4, 8);
        b.Fire(V(0, 1.08f, 0), 1.25f);
    }

    private static void Campfire(PropBuilder b)
    {
        var r = b.M("rock"); bool pit = b.Is("pit");
        int n = 9;
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n + b.R(k) * 0.3f; float rad = pit ? 0.72f : 0.6f;
            r.Rock(V(Mathf.Cos(a) * rad, 0.07f, Mathf.Sin(a) * rad), V(0.17f, 0.13f, 0.15f) * b.Range(0.8f, 1.3f, 20 + k), b.Seed + (uint)k);
        }
        b.M("ash").Cylinder(V(0, 0, 0), 0.56f, 0.5f, 0.04f, 12);
        var w = b.M("bark");
        for (int k = 0; k < 5; k++)
        {
            float a = Mathf.Tau * k / 5 + 0.3f;
            w.Beam(V(Mathf.Cos(a) * 0.42f, 0.05f, Mathf.Sin(a) * 0.42f), V(-Mathf.Cos(a) * 0.06f, 0.36f, -Mathf.Sin(a) * 0.06f), 0.06f, 0.05f, 6);
        }
        b.M("glow:#ff5a14:3").Sphere(V(0, 0.07f, 0), V(0.26f, 0.06f, 0.26f), 4, 8);
        b.Fire(V(0, 0.2f, 0), pit ? 2.1f : 1.8f);
    }

    private static void Fireplace(PropBuilder b)
    {
        // Back against the wall at -Z.
        var s = b.M("stone"); float back = -0.98f;
        s.Box(V(0, 0.08f, back + 0.5f), V(2.0f, 0.16f, 1.0f), 0.03f);                      // hearth
        foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * 0.78f, 0.75f, back + 0.3f), V(0.42f, 1.34f, 0.6f), 0.04f);
        s.Box(V(0, 1.52f, back + 0.3f), V(2.0f, 0.3f, 0.66f), 0.04f);                      // lintel
        s.Box(V(0, 0.75f, back + 0.06f), V(1.2f, 1.34f, 0.1f));                            // fire back
        s.Box(V(0, 2.5f, back + 0.24f), V(1.3f, 1.7f, 0.46f), 0.04f);                      // chimney breast
        b.M("wood_dark").Box(V(0, 1.72f, back + 0.36f), V(2.2f, 0.1f, 0.78f), 0.02f);      // mantel
        b.M("coal").Box(V(0, 0.75f, back + 0.12f), V(1.14f, 1.3f, 0.02f));
        var w = b.M("bark");
        w.Beam(V(-0.4f, 0.26f, back + 0.36f), V(0.4f, 0.3f, back + 0.3f), 0.08f, 0.07f, 6);
        w.Beam(V(-0.36f, 0.24f, back + 0.52f), V(0.36f, 0.24f, back + 0.5f), 0.07f, 0.07f, 6);
        w.Beam(V(-0.3f, 0.4f, back + 0.4f), V(0.32f, 0.38f, back + 0.46f), 0.06f, 0.06f, 6);
        b.M("glow:#ff5a14:3").Sphere(V(0, 0.2f, back + 0.42f), V(0.4f, 0.05f, 0.14f), 4, 8);
        var ir = b.M("iron_dark");
        foreach (int sg in new[] { -1, 1 }) ir.Box(V(sg * 0.5f, 0.3f, back + 0.66f), V(0.04f, 0.3f, 0.04f));
        b.Fire(V(0, 0.42f, back + 0.5f), 1.7f);
    }

    private static void TorchStand(PropBuilder b)
    {
        var i = b.M("iron_dark");
        i.Cylinder(V(0, 0, 0), 0.24f, 0.2f, 0.05f, 10);
        i.Cylinder(V(0, 0.05f, 0), 0.035f, 0.03f, 1.45f, 7);
        i.Cylinder(V(0, 1.45f, 0), 0.05f, 0.12f, 0.16f, 8, false, false);
        b.M("wood_dark").Cylinder(V(0, 1.45f, 0), 0.04f, 0.055f, 0.3f, 7);
        b.Fire(V(0, 1.82f, 0), 0.9f);
    }

    private static void Candelabra(PropBuilder b)
    {
        var g = b.M(b.Is("iron") ? "iron_dark" : "gold");
        g.Cylinder(V(0, 0, 0), 0.2f, 0.14f, 0.06f, 10); g.Cylinder(V(0, 0.06f, 0), 0.03f, 0.025f, 1.25f, 7);
        for (int k = 0; k < 3; k++)
        {
            float a = Mathf.Tau * k / 3; var tip = V(Mathf.Cos(a) * 0.26f, 1.36f, Mathf.Sin(a) * 0.26f);
            g.Beam(V(0, 1.15f, 0), V(tip.X, 1.26f, tip.Z), 0.018f, 0.018f, 5); g.Cylinder(V(tip.X, 1.26f, tip.Z), 0.05f, 0.06f, 0.04f, 7);
            b.M("wax").Cylinder(V(tip.X, 1.3f, tip.Z), 0.024f, 0.024f, 0.16f, 7);
            b.Fire(V(tip.X, 1.5f, tip.Z), 0.2f, "candle");
        }
    }

    private static void LampPost(PropBuilder b)
    {
        var w = b.M("wood_dark"); var i = b.M("iron_dark");
        w.Box(V(0, 1.45f, 0), V(0.14f, 2.9f, 0.14f), 0.02f);
        w.Box(V(0.3f, 2.75f, 0), V(0.7f, 0.09f, 0.09f), 0.015f);
        w.Beam(V(0, 2.3f, 0), V(0.4f, 2.72f, 0), 0.035f, 0.035f, 5);
        i.Beam(V(0.55f, 2.72f, 0), V(0.55f, 2.52f, 0), 0.01f, 0.01f, 4);
        i.Box(V(0.55f, 2.5f, 0), V(0.2f, 0.03f, 0.2f)); i.Box(V(0.55f, 2.18f, 0), V(0.2f, 0.03f, 0.2f));
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) i.Box(V(0.55f + sx * 0.09f, 2.34f, sz * 0.09f), V(0.02f, 0.3f, 0.02f));
        b.M(b.Object?.State.GetValueOrDefault("lit") == "false" ? "glow:#a08a68:0.25" : "glow:#ffb054:5").Box(V(0.55f, 2.33f, 0), V(0.13f, 0.24f, 0.13f), 0.02f);
        b.Fire(V(0.55f, 2.33f, 0), 0.3f, "glow");
    }

    // ------------------------------------------------------------------ water features

    private static void Well(PropBuilder b)
    {
        var s = b.M("stone"); var w = b.M("wood_dark");
        int n = 12; float r = 0.78f;
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n;
            s.Push(new Transform3D(new Basis(Vector3.Up, -a), V(Mathf.Cos(a) * r, 0, Mathf.Sin(a) * r)));
            s.Tint = Sh(0.85f + 0.3f * b.R(k));
            s.Box(V(0, 0.2f, 0), V(0.3f, 0.4f, 0.42f), 0.04f); s.Box(V(0, 0.6f, 0), V(0.3f, 0.38f, 0.44f), 0.04f);
            s.Pop();
        }
        s.Tint = Colors.White;
        b.M("coal").Cylinder(V(0, 0, 0), r - 0.14f, r - 0.14f, 0.3f, 12);
        bool frozen = b.Theme?.Winter == true && !b.Indoor;
        if (frozen)
        {
            // Winter: the water is a pale lid of ice with a hole chopped for the bucket, and snow sits on the kerb.
            b.M("tint:snow:#b9cfdc").Disc(V(0, 0.36f, 0), r - 0.14f, 12, Vector3.Up);
            b.M("coal").Disc(V(0.12f, 0.365f, -0.08f), 0.2f, 8, Vector3.Up);
            var sn = b.M("snow");
            for (int k = 0; k < n; k += 1 + (int)(b.R(40 + k) * 2f))
            {
                float a = Mathf.Tau * (k + 0.5f) / n;
                sn.Sphere(V(Mathf.Cos(a) * r, 0.8f, Mathf.Sin(a) * r), V(0.26f, 0.07f, 0.24f), 4, 8);
            }
        }
        else b.M("glass:#28556a").Disc(V(0, 0.34f, 0), r - 0.14f, 12, Vector3.Up);
        foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.86f, 1.2f, 0), V(0.13f, 2.4f, 0.13f), 0.02f);
        w.Beam(V(-0.86f, 1.75f, 0), V(0.86f, 1.75f, 0), 0.06f, 0.06f, 8);
        w.Beam(V(0.86f, 1.75f, 0), V(1.08f, 1.75f, 0), 0.02f, 0.02f, 5); w.Beam(V(1.08f, 1.75f, 0), V(1.08f, 1.5f, 0), 0.02f, 0.02f, 5);
        var roof = b.M(b.Is("thatch") ? "thatch" : "planks");
        roof.Push(new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2), V(0, 2.35f, 0))); roof.Prism(Vector3.Zero, 1.5f, 0.6f, 2.2f); roof.Pop();
        b.M("canvas").Beam(V(0, 1.75f, 0), V(0, 0.95f, 0), 0.012f, 0.012f, 4);
        w.Cylinder(V(0, 0.75f, 0), 0.11f, 0.14f, 0.24f, 8, true, false);
    }

    private static void Fountain(PropBuilder b)
    {
        var s = b.M("stone"); float r = Mathf.Min(b.W, b.D) * 0.5f - 0.25f;
        s.Cylinder(V(0, 0, 0), r + 0.12f, r + 0.12f, 0.14f, 16);
        int n = 16;
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n;
            s.Push(new Transform3D(new Basis(Vector3.Up, -a), V(Mathf.Cos(a) * r, 0.14f, Mathf.Sin(a) * r)));
            s.Box(V(0, 0.22f, 0), V(0.3f, 0.44f, r * 0.42f), 0.04f); s.Pop();
        }
        b.M("glass:#3a8aa0").Disc(V(0, 0.48f, 0), r - 0.1f, 16, Vector3.Up);
        s.Cylinder(V(0, 0.14f, 0), 0.26f, 0.18f, 1.1f, 10); s.Cylinder(V(0, 1.24f, 0), 0.2f, 0.62f, 0.16f, 12, false, false);
        s.Cylinder(V(0, 1.38f, 0), 0.62f, 0.62f, 0.04f, 12, false, false);
        b.M("glass:#3a8aa0").Disc(V(0, 1.38f, 0), 0.58f, 12, Vector3.Up);
        s.Cylinder(V(0, 1.38f, 0), 0.09f, 0.06f, 0.4f, 8); s.Sphere(V(0, 1.84f, 0), V(0.1f, 0.1f, 0.1f), 5, 8);
    }

    private static void Trough(PropBuilder b)
    {
        var w = b.M(b.Is("stone") ? "stone" : "wood_old"); float len = Mathf.Max(b.W - 0.5f, 1.3f);
        w.Box(V(0, 0.22f, 0), V(len, 0.1f, 0.6f), 0.02f);
        foreach (int sg in new[] { -1, 1 }) { w.Box(V(0, 0.42f, sg * 0.28f), V(len, 0.4f, 0.07f), 0.02f); w.Box(V(sg * (len * 0.5f - 0.035f), 0.42f, 0), V(0.07f, 0.4f, 0.6f), 0.02f); w.Box(V(sg * len * 0.32f, 0.1f, 0), V(0.12f, 0.2f, 0.66f), 0.02f); }
        b.M("glass:#3a6a7a").Box(V(0, 0.53f, 0), V(len - 0.1f, 0.01f, 0.5f));
    }

    private static void Font(PropBuilder b)
    {
        var s = b.M(b.Is("bowl") ? "stone_dark" : "marble");
        s.Cylinder(V(0, 0, 0), 0.42f, 0.34f, 0.12f, 10); s.Cylinder(V(0, 0.12f, 0), 0.16f, 0.13f, 0.62f, 8);
        s.Cylinder(V(0, 0.74f, 0), 0.16f, 0.5f, 0.22f, 12, false, false); s.Cylinder(V(0, 0.96f, 0), 0.5f, 0.5f, 0.05f, 12, false, false);
        if (b.Is("bowl")) { b.M("gold").Sphere(V(0.1f, 0.98f, 0.05f), V(0.1f, 0.03f, 0.1f), 3, 8); b.M("glow:#ff7a2a:1.5").Sphere(V(-0.1f, 0.98f, -0.05f), V(0.12f, 0.03f, 0.12f), 3, 8); }
        else b.M("glass:#5aa6c0").Disc(V(0, 0.97f, 0), 0.46f, 12, Vector3.Up);
    }

    // ------------------------------------------------------------------ doors, windows, stairs

    private static void Door(PropBuilder b)
    {
        // Local X spans the opening (wall runs along X). Jambs touch the neighbouring wall cells.
        float span = b.W, h = 2.45f;
        string kind = b.Arg ?? "wood";
        var s = b.M(kind is "gate" or "curtain_wood" ? "wood_dark" : "stone");
        float jw = kind == "gate" ? 0.2f : 0.36f, depth = kind == "gate" ? 0.24f : 0.78f, open = span - 2 * jw;
        if (kind == "secret")
        {
            // A wall-coloured slab filling the opening.
            b.M("stone").Box(V(0, 1.7f, 0), V(span, 3.4f, 0.9f), 0.03f);
            return;
        }
        foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * (span * 0.5f - jw * 0.5f), h * 0.5f, 0), V(jw, h, depth), 0.04f);
        if (kind != "gate")
        {
            s.Box(V(0, h + 0.22f, 0), V(span, 0.44f, depth + 0.06f), 0.05f);
            s.Tint = Sh(0.8f); s.Box(V(0, h + 0.02f, 0), V(0.34f, 0.5f, depth + 0.12f), 0.04f); s.Tint = Colors.White; // keystone
        }
        if (kind == "archway") return;
        if (kind == "portcullis")
        {
            var ir = b.M("iron_dark"); bool up = b.StateOf("open") == "true";
            float lift = up ? 1.75f : 0f;
            for (float x = -open * 0.5f + 0.12f; x <= open * 0.5f; x += 0.22f) { ir.Box(V(x, h * 0.5f + lift, 0), V(0.05f, h, 0.05f)); if (!up) ir.Cylinder(V(x, -0.0f, 0), 0f, 0.03f, 0.08f, 4); }
            for (float y = 0.4f; y < h; y += 0.5f) ir.Box(V(0, y + lift, 0), V(open, 0.05f, 0.03f));
            return;
        }
        if (kind == "curtain")
        {
            var c = b.M("cloth_red"); b.M("wood_dark").Beam(V(-open * 0.5f, h - 0.12f, 0), V(open * 0.5f, h - 0.12f, 0), 0.03f, 0.03f, 6);
            int folds = 9;
            for (int k = 0; k < folds; k++)
            {
                float x = -open * 0.5f + (k + 0.5f) * open / folds;
                c.Tint = Sh(0.8f + 0.25f * (k % 2));
                c.Cylinder(V(x, 0.05f, (k % 2 - 0.5f) * 0.07f), open / folds * 0.62f, open / folds * 0.55f, h - 0.17f, 6, false, true);
            }
            return;
        }
        // leaves: a pivot node named "Leaf" so the level can swing it open
        bool dbl = kind is "double" or "gate" || span > 2.5f;
        string wood = kind == "iron" ? "iron" : "wood";
        float lh = kind == "gate" ? 1.5f : h - 0.04f;
        int leaves = dbl ? 2 : 1;
        for (int li = 0; li < leaves; li++)
        {
            float lw = open / leaves - 0.02f; int sg = li == 0 ? -1 : 1;
            var pb = new PropBuilder(b.Seed + (uint)li, lw, 0.1f, b.Q);
            var w = pb.M(wood); var ir = pb.M("iron_dark");
            // hinge at local origin, leaf extends along +X (mirrored for the second leaf)
            int planks = Mathf.Max(3, Mathf.RoundToInt(lw / 0.24f));
            for (int k = 0; k < planks; k++)
            {
                w.Tint = Sh(0.86f + 0.25f * Hash.F(b.Seed + (uint)(k * 31 + li)));
                w.Box(V((k + 0.5f) * lw / planks, lh * 0.5f, 0), V(lw / planks - 0.012f, lh, 0.07f), 0.01f);
            }
            foreach (float y in new[] { 0.35f, lh - 0.35f }) { ir.Box(V(lw * 0.5f, y, 0.04f), V(lw * 0.92f, 0.07f, 0.015f)); ir.Box(V(lw * 0.5f, y, -0.04f), V(lw * 0.92f, 0.07f, 0.015f)); }
            if (kind == "gate") { w.Tint = Sh(0.8f); w.Beam(V(0.05f, 0.2f, 0.045f), V(lw - 0.05f, lh - 0.2f, 0.045f), 0.035f, 0.035f, 4); }
            else { ir.Cylinder(V(lw - 0.14f, lh * 0.45f, 0.04f), 0.05f, 0.05f, 0.02f, 8); ir.Sphere(V(lw - 0.14f, lh * 0.45f + 0.01f, 0.075f), V(0.03f, 0.03f, 0.03f), 4, 6); }
            var leaf = pb.Finish("leaf");
            var pivot = new Node3D { Name = li == 0 ? "Leaf" : "Leaf2" };
            pivot.Position = V(sg * open * 0.5f, 0.02f, 0);
            if (sg > 0) leaf.Scale = new Vector3(-1, 1, 1);
            pivot.AddChild(leaf);
            b.Extras.Add(pivot);
        }
    }

    private static void Window(PropBuilder b)
    {
        // Mounted on a wall face; local +Z points into the room. Centre 1.75 m up.
        bool slit = b.Is("slit"); float w = slit ? 0.22f : 0.95f, h = slit ? 1.2f : 1.25f, y = 1.75f;
        var s = b.M("stone"); var wd = b.M("wood_dark");
        s.Box(V(0, y - h * 0.5f - 0.07f, 0.05f), V(w + 0.34f, 0.14f, 0.2f), 0.02f);
        s.Box(V(0, y + h * 0.5f + 0.08f, 0.04f), V(w + 0.34f, 0.16f, 0.16f), 0.02f);
        foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * (w * 0.5f + 0.08f), y, 0.03f), V(0.16f, h, 0.12f), 0.02f);
        if (!slit) { wd.Box(V(0, y, 0.03f), V(0.05f, h, 0.05f)); wd.Box(V(0, y, 0.03f), V(w, 0.05f, 0.05f)); }
        bool night = b.Indoor; // interior side: daylight or moonlight glow through the pane
        string glow = b.Arg == "lit" ? "glow:#ffc880:2.2" : b.Arg == "night" ? "glow:#2a3c66:0.5" : "glow:#9fc4e8:1.1";
        b.M(slit ? (b.Arg == "night" ? "glow:#2a3c66:0.4" : "glow:#8fb4d8:0.8") : glow).Box(V(0, y, -0.01f), V(w, h, 0.02f));
        _ = night;
    }

    private static void Stairs(PropBuilder b)
    {
        bool down = !b.Is("up");
        var s = b.M("stone"); float w = 1.7f; int n = 7; float run = 1.9f / n, rise = 0.22f;
        if (down)
        {
            // A dark well with steps descending towards -Z (the wall side).
            b.M("coal").Box(V(0, 0.012f, 0), V(w + 0.06f, 0.02f, 1.96f));
            for (int k = 0; k < n; k++)
            {
                s.Tint = Sh(1f - k * 0.13f);
                s.Box(V(0, 0.03f + 0.012f * (n - k), 0.95f - (k + 0.5f) * run), V(w - k * 0.04f, 0.02f, run * 0.72f));
            }
            s.Tint = Colors.White;
            foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * (w * 0.5f + 0.08f), 0.13f, 0), V(0.16f, 0.26f, 2.0f), 0.03f);
            s.Box(V(0, 0.13f, -0.98f), V(w + 0.32f, 0.26f, 0.16f), 0.03f);
        }
        else
        {
            for (int k = 0; k < n; k++) s.Box(V(0, rise * (k + 1) * 0.5f, 0.95f - (k + 0.5f) * run), V(w, rise * (k + 1), run + 0.01f), 0.015f);
            foreach (int sg in new[] { -1, 1 }) s.Box(V(sg * (w * 0.5f + 0.07f), rise * n * 0.5f + 0.1f, -0.5f), V(0.14f, rise * n + 0.2f, 0.9f), 0.03f);
            b.M("coal").Box(V(0, rise * n + 0.9f, -0.99f), V(w, 1.8f, 0.02f)); // dark doorway at the top
        }
    }

    private static void Ladder(PropBuilder b)
    {
        var w = b.M("wood_old"); float h = 3.3f, lean = 0.5f;
        foreach (int sg in new[] { -1, 1 }) w.Beam(V(sg * 0.24f, 0, 0.1f), V(sg * 0.24f, h, 0.1f - lean), 0.04f, 0.04f, 6);
        for (float y = 0.3f; y < h - 0.1f; y += 0.34f) w.Beam(V(-0.26f, y, 0.1f - lean * y / h), V(0.26f, y, 0.1f - lean * y / h), 0.025f, 0.025f, 5);
    }

    private static void Trapdoor(PropBuilder b)
    {
        var w = b.M("wood_old"); var i = b.M("iron_dark");
        w.Box(V(0, 0.03f, 0), V(1.36f, 0.06f, 1.36f), 0.01f);
        for (int k = 0; k < 5; k++) { w.Tint = Sh(0.85f + 0.25f * b.R(k)); w.Box(V(-0.5f + k * 0.25f, 0.07f, 0), V(0.235f, 0.03f, 1.24f), 0.008f); }
        foreach (float z in new[] { -0.4f, 0.4f }) i.Box(V(0, 0.09f, z), V(1.3f, 0.015f, 0.07f));
        i.Cylinder(V(0.4f, 0.09f, 0), 0.07f, 0.07f, 0.015f, 8, false, false);
    }

    private static void PortalArch(PropBuilder b)
    {
        var s = b.M("stone_dark"); float half = Mathf.Max(b.W * 0.5f - 0.35f, 1.0f); int seg = 9; float baseH = 1.5f;
        foreach (int sg in new[] { -1, 1 }) { s.Box(V(sg * half, baseH * 0.5f, 0), V(0.5f, baseH, 0.6f), 0.05f); s.Box(V(sg * half, 0.12f, 0), V(0.66f, 0.24f, 0.76f), 0.04f); }
        for (int k = 0; k < seg; k++)
        {
            float a = Mathf.Pi * (k + 0.5f) / seg;
            s.Push(new Transform3D(new Basis(Vector3.Back, a - Mathf.Pi / 2), V(Mathf.Cos(a) * half, baseH + Mathf.Sin(a) * half, 0)));
            s.Tint = Sh(0.85f + 0.3f * b.R(k));
            s.Box(Vector3.Zero, V(Mathf.Pi * half / seg + 0.03f, 0.5f, 0.58f), 0.04f);
            s.Pop();
        }
        s.Tint = Colors.White;
        var rune = b.M("glow:#7fd4ff:4");
        foreach (int sg in new[] { -1, 1 }) for (int k = 0; k < 3; k++) rune.Box(V(sg * half, 0.5f + k * 0.38f, 0.305f), V(0.14f, 0.14f, 0.01f));
        string color = b.Object?.LightColor ?? "#7fb8ff";
        var veil = new MeshInstance3D { Name = "Veil", Mesh = new QuadMesh { Size = new Vector2(half * 2 - 0.4f, baseH + half - 0.15f) }, Position = V(0, (baseH + half) * 0.5f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        var mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("magic") };
        mat.SetShaderParameter("color", MaterialLibrary.ParseColor(color, new Color(0.5f, 0.75f, 1f)));
        mat.SetShaderParameter("mode", 1f); mat.SetShaderParameter("noise_tex", ProcTextures.Noise);
        veil.MaterialOverride = mat;
        b.Extras.Add(veil);
        b.Fire(V(0, 1.4f, 0), 1.6f, "magic");
    }

    private static void MagicCircle(PropBuilder b)
    {
        string color = b.Object?.LightColor ?? (b.Is("trap") ? "#ff5a3a" : "#8fa8ff");
        float size = b.Is("trap") ? 1.7f : Mathf.Min(b.W, b.D) - 0.3f;
        var q = new MeshInstance3D { Name = "Circle", Mesh = new PlaneMesh { Size = new Vector2(size, size) }, Position = V(0, 0.03f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        var mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("magic") };
        mat.SetShaderParameter("color", MaterialLibrary.ParseColor(color, new Color(0.55f, 0.65f, 1f)));
        mat.SetShaderParameter("mode", 0f); mat.SetShaderParameter("noise_tex", ProcTextures.Noise);
        mat.SetShaderParameter("seed", b.R(1) * 10f);
        q.MaterialOverride = mat;
        b.Extras.Add(q);
        if (!b.Is("trap")) b.Fire(V(0, 0.15f, 0), size * 0.6f, "magic");
    }

    // ------------------------------------------------------------------ furniture

    private static void Table_(PropBuilder b)
    {
        var w = b.M("wood");
        if (b.Is("round"))
        {
            w.Cylinder(V(0, 0.74f, 0), 0.68f, 0.68f, 0.07f, 16, true, true); w.Cylinder(V(0, 0.06f, 0), 0.1f, 0.08f, 0.68f, 8);
            w.Cylinder(V(0, 0, 0), 0.36f, 0.3f, 0.06f, 10);
        }
        else
        {
            float len = Mathf.Max(b.W - 0.55f, 1.3f), dep = b.Is("desk") ? 0.75f : 0.95f;
            int planks = 4;
            for (int k = 0; k < planks; k++) { w.Tint = Sh(0.88f + 0.22f * b.R(k)); w.Box(V(0, 0.76f, -dep * 0.5f + (k + 0.5f) * dep / planks), V(len, 0.06f, dep / planks - 0.01f), 0.012f); }
            w.Tint = Sh(0.8f);
            foreach (int sx in new[] { -1, 1 }) { foreach (int sz in new[] { -1, 1 }) w.Box(V(sx * (len * 0.5f - 0.12f), 0.365f, sz * (dep * 0.5f - 0.1f)), V(0.09f, 0.73f, 0.09f), 0.012f); w.Box(V(sx * (len * 0.5f - 0.12f), 0.3f, 0), V(0.05f, 0.07f, dep - 0.2f)); }
            w.Box(V(0, 0.3f, 0), V(len - 0.24f, 0.07f, 0.05f)); w.Tint = Colors.White;
            if (b.Is("desk")) { w.Box(V(len * 0.28f, 0.52f, 0), V(len * 0.34f, 0.4f, dep - 0.1f), 0.015f); b.M("canvas").Box(V(-0.15f, 0.795f, 0.05f), V(0.36f, 0.006f, 0.26f)); }
            if (b.Is("map")) { b.M("canvas").Box(V(0, 0.795f, 0), V(len * 0.8f, 0.006f, dep * 0.8f)); b.M("gold").Cylinder(V(0.3f, 0.8f, 0.1f), 0.04f, 0.02f, 0.08f, 6); }
            if (b.Is("alchemy"))
            {
                foreach (var (x, c) in new[] { (-0.5f, "#58e08a"), (-0.1f, "#e05a8a"), (0.35f, "#5aa8ff") })
                { b.M("glow:" + c + ":2").Sphere(V(x, 0.9f, 0.05f), V(0.09f, 0.1f, 0.09f), 5, 8); b.M("glass").Cylinder(V(x, 0.96f, 0.05f), 0.03f, 0.025f, 0.14f, 6); }
                b.M("iron_dark").Cylinder(V(0.6f, 0.79f, -0.15f), 0.1f, 0.13f, 0.12f, 8, true, false);
                b.Fire(V(-0.1f, 0.95f, 0.05f), 0.4f, "magic");
            }
            if (b.Is("butcher")) { b.M("iron").Box(V(0.2f, 0.81f, 0), V(0.3f, 0.01f, 0.09f)); b.M("tint:fur:#7a2a22").Sphere(V(-0.25f, 0.84f, 0), V(0.2f, 0.07f, 0.14f), 4, 8); }
        }
    }

    private static void Bench(PropBuilder b)
    {
        var w = b.M("wood"); float len = Mathf.Max(b.W - 0.4f, 1.5f); bool pew = b.Is("pew");
        w.Box(V(0, 0.45f, 0.05f), V(len, 0.06f, 0.42f), 0.012f);
        foreach (int sx in new[] { -1, 1 }) w.Box(V(sx * (len * 0.5f - 0.1f), 0.22f, 0.05f), V(0.07f, 0.44f, 0.4f), 0.012f);
        if (pew) { w.Box(V(0, 0.8f, -0.19f), V(len, 0.66f, 0.05f), 0.012f); foreach (int sx in new[] { -1, 1 }) w.Box(V(sx * len * 0.5f, 0.55f, -0.02f), V(0.06f, 1.1f, 0.5f), 0.015f); }
    }

    private static void Throne(PropBuilder b)
    {
        var s = b.M(b.Is("wood") ? "wood_dark" : "stone_dark"); var g = b.M("gold"); var c = b.M("cloth_red");
        s.Box(V(0, 0.12f, 0.1f), V(1.5f, 0.24f, 1.5f), 0.04f);
        s.Box(V(0, 0.5f, 0), V(0.95f, 0.52f, 0.9f), 0.04f);
        foreach (int sg in new[] { -1, 1 }) { s.Box(V(sg * 0.56f, 0.72f, 0.03f), V(0.2f, 0.96f, 0.86f), 0.04f); g.Sphere(V(sg * 0.56f, 1.26f, 0.4f), V(0.09f, 0.09f, 0.09f), 5, 8); }
        s.Box(V(0, 1.55f, -0.4f), V(1.1f, 2.6f, 0.2f), 0.05f);
        s.Push(new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2), V(0, 2.85f, -0.4f))); s.Prism(Vector3.Zero, 0.2f, 0.5f, 1.1f); s.Pop();
        g.Sphere(V(0, 3.4f, -0.4f), V(0.1f, 0.1f, 0.1f), 5, 8);
        c.Box(V(0, 0.79f, 0.02f), V(0.9f, 0.08f, 0.8f), 0.03f); c.Box(V(0, 1.6f, -0.29f), V(0.74f, 1.6f, 0.03f), 0.01f);
    }

    private static void Counter(PropBuilder b)
    {
        var w = b.M("wood_dark"); var t = b.M("wood"); float len = Mathf.Max(b.W - 0.1f, 1.8f);
        w.Box(V(0, 0.52f, -0.1f), V(len, 1.04f, 0.62f), 0.02f);
        w.Tint = Sh(0.82f);
        for (float x = -len * 0.5f + 0.3f; x < len * 0.5f; x += 0.62f) w.Box(V(x, 0.52f, 0.22f), V(0.07f, 0.96f, 0.03f));
        w.Box(V(0, 0.1f, 0.24f), V(len, 0.2f, 0.06f)); w.Tint = Colors.White;
        t.Box(V(0, 1.08f, -0.06f), V(len + 0.12f, 0.08f, 0.86f), 0.02f);
        if (b.Is("bar"))
        {
            var m = b.M("iron");
            for (int k = 0; k < 3; k++) m.Cylinder(V(-len * 0.3f + k * len * 0.3f + b.Range(-0.1f, 0.1f, k), 1.12f, b.Range(-0.2f, 0.2f, 9 + k)), 0.045f, 0.05f, 0.13f, 8, true, false);
            b.M("glass:#4a6a3a").Cylinder(V(len * 0.4f, 1.12f, -0.3f), 0.05f, 0.05f, 0.22f, 8);
        }
        else if (b.Is("display")) b.M("glass").Box(V(0, 1.32f, -0.06f), V(len - 0.2f, 0.4f, 0.6f), 0.01f);
        else { b.M("canvas").Box(V(-len * 0.25f, 1.125f, 0), V(0.34f, 0.006f, 0.26f)); b.M("gold").Cylinder(V(len * 0.25f, 1.12f, 0.1f), 0.07f, 0.07f, 0.03f, 8); }
    }

    private static void Keg(PropBuilder b)
    {
        var w = b.M("wood"); var i = b.M("iron_dark"); var st = b.M("wood_dark");
        foreach (float x in new[] { -0.3f, 0.3f }) { st.Box(V(x, 0.14f, 0), V(0.1f, 0.28f, 0.9f), 0.015f); }
        // barrel on its side, axis along X
        w.Push(new Transform3D(new Basis(Vector3.Back, -Mathf.Pi / 2), V(-0.5f, 0.68f, 0)));
        w.Cylinder(V(0, 0, 0), 0.4f, 0.47f, 0.5f, 12, true, false); w.Cylinder(V(0, 0.5f, 0), 0.47f, 0.4f, 0.5f, 12, false, true);
        w.Pop();
        i.Push(new Transform3D(new Basis(Vector3.Back, -Mathf.Pi / 2), V(-0.5f, 0.68f, 0)));
        foreach (float y in new[] { 0.12f, 0.47f, 0.83f }) i.Cylinder(V(0, y, 0), 0.475f - Mathf.Abs(y - 0.5f) * 0.13f, 0.475f - Mathf.Abs(y - 0.47f) * 0.13f, 0.05f, 12, false, false);
        i.Pop();
        b.M("gold").Beam(V(0, 0.5f, 0.42f), V(0, 0.5f, 0.56f), 0.025f, 0.02f, 6);
    }

    private static void Bed(PropBuilder b)
    {
        // Head towards -Z. Arg: "bunk", "cot".
        var w = b.M("wood_dark"); var c = b.M(b.Is("cot") ? "canvas" : "cloth_blue"); var p = b.M("canvas");
        float len = 1.95f, wid = b.Is("cot") ? 0.8f : 1.0f; int levels = b.Is("bunk") || b.Is("berth") ? 2 : 1;
        for (int l = 0; l < levels; l++)
        {
            float y = 0.3f + l * 1.05f;
            w.Box(V(0, y, 0), V(wid, 0.1f, len), 0.015f);
            c.Box(V(0, y + 0.12f, 0.12f), V(wid - 0.06f, 0.14f, len - 0.4f), 0.04f);
            p.Box(V(0, y + 0.13f, -len * 0.5f + 0.24f), V(wid - 0.25f, 0.12f, 0.34f), 0.05f);
        }
        float ph = 0.3f + (levels - 1) * 1.05f + 0.45f;
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) w.Box(V(sx * (wid * 0.5f), ph * 0.5f, sz * len * 0.5f), V(0.09f, ph, 0.09f), 0.015f);
        w.Box(V(0, ph - 0.2f, -len * 0.5f), V(wid, 0.36f, 0.05f), 0.012f);
        if (!b.Is("cot")) w.Box(V(0, 0.42f, len * 0.5f), V(wid, 0.26f, 0.05f), 0.012f);
        if (b.Is("berth"))
        {
            // A ship's berth: boxed in at head and foot, with a patched curtain half drawn along the open side.
            foreach (int sz in new[] { -1, 1 }) w.Box(V(0, ph * 0.5f, sz * len * 0.5f), V(wid, ph, 0.05f), 0.012f);
            foreach (int sx in new[] { -1, 1 }) w.Box(V(sx * wid * 0.5f, ph - 0.04f, 0), V(0.07f, 0.08f, len), 0.01f);   // top rails; open above so the bedding shows
            int side = b.R(5) < 0.5f ? -1 : 1; float open = b.Range(0.25f, 0.6f, 6);
            string[] cloths = { "cloth_red", "cloth_blue", "cloth_green", "canvas", "cloth_dark" };
            var cu = b.M(cloths[(int)(b.R(7) * cloths.Length) % cloths.Length]);
            float cl = len * (1f - open), z0 = -len * 0.5f + 0.04f;
            for (int k = 0; k < 6; k++)
            {
                float z = z0 + cl * (k + 0.5f) / 6f;
                cu.Tint = Sh(0.8f + 0.25f * b.R(20 + k));
                cu.Box(V(side * (wid * 0.5f + 0.03f + (k % 2) * 0.025f), ph * 0.5f + 0.1f, z), V(0.03f, ph - 0.25f, cl / 6f + 0.02f), 0.01f);
            }
            cu.Tint = Colors.White;
            b.M("iron_dark").Beam(V(side * (wid * 0.5f + 0.04f), ph - 0.03f, -len * 0.5f), V(side * (wid * 0.5f + 0.04f), ph - 0.03f, len * 0.5f), 0.012f, 0.012f, 4);
        }
    }

    private static void Wardrobe(PropBuilder b)
    {
        var w = b.M("wood_dark"); bool low = b.Is("cupboard");
        float h = low ? 1.2f : 2.1f;
        w.Box(V(0, h * 0.5f, -0.3f), V(1.3f, h, 0.6f), 0.025f);
        w.Tint = Sh(1.12f);
        foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.31f, h * 0.5f, 0.01f), V(0.56f, h - 0.2f, 0.03f), 0.012f);
        w.Tint = Sh(0.85f); w.Box(V(0, h + 0.03f, -0.3f), V(1.4f, 0.07f, 0.68f), 0.02f); w.Tint = Colors.White;
        foreach (int sg in new[] { -1, 1 }) b.M("gold").Sphere(V(sg * 0.07f, h * 0.5f, 0.04f), V(0.025f, 0.025f, 0.025f), 4, 6);
    }

    private static void Tub(PropBuilder b)
    {
        var w = b.M("wood"); var i = b.M("iron_dark"); int n = 14;
        for (int k = 0; k < n; k++)
        {
            float a = Mathf.Tau * k / n;
            w.Push(new Transform3D(new Basis(Vector3.Up, -a), V(Mathf.Cos(a) * 0.55f, 0, Mathf.Sin(a) * 0.8f)));
            w.Tint = Sh(0.88f + 0.22f * b.R(k)); w.Box(V(0, 0.36f, 0), V(0.06f, 0.72f, 0.3f), 0.012f); w.Pop();
        }
        i.Tint = Colors.White;
        b.M("wood").Cylinder(V(0, 0.05f, 0), 0.56f, 0.56f, 0.04f, 14);
        b.M("glass:#6a9ab0").Disc(V(0, 0.56f, 0), 0.54f, 14, Vector3.Up);
    }

    private static void Lectern(PropBuilder b)
    {
        var w = b.M("wood_dark");
        w.Box(V(0, 0.04f, 0), V(0.5f, 0.08f, 0.5f), 0.02f); w.Box(V(0, 0.6f, 0), V(0.14f, 1.1f, 0.14f), 0.02f);
        w.Push(new Transform3D(Basis.FromEuler(V(0.5f, 0, 0)), V(0, 1.2f, 0.02f)));
        w.Box(Vector3.Zero, V(0.6f, 0.04f, 0.46f), 0.012f); w.Box(V(0, 0.03f, 0.22f), V(0.6f, 0.05f, 0.03f));
        b.M("canvas").Push(w.Xf); b.M("canvas").Box(V(0, 0.045f, 0), V(0.46f, 0.05f, 0.32f), 0.012f); b.M("canvas").Pop();
        w.Pop();
    }

    private static void Rack(PropBuilder b)
    {
        // Arg: weapons, armor, potions, scrolls, pantry, loom
        var w = b.M("wood_dark"); float len = Mathf.Max(b.W - 0.5f, 1.2f);
        if (b.Is("armor"))
        {
            w.Box(V(0, 0.04f, 0), V(0.5f, 0.08f, 0.5f), 0.02f); w.Box(V(0, 0.8f, 0), V(0.08f, 1.5f, 0.08f)); w.Box(V(0, 1.4f, 0), V(0.7f, 0.07f, 0.07f));
            var m = b.M("iron");
            m.Cylinder(V(0, 0.85f, 0), 0.2f, 0.26f, 0.6f, 10, true, true); m.Sphere(V(0, 1.72f, 0), V(0.15f, 0.17f, 0.16f), 6, 10);
            foreach (int sg in new[] { -1, 1 }) m.Sphere(V(sg * 0.33f, 1.42f, 0), V(0.13f, 0.1f, 0.13f), 5, 8);
            return;
        }
        if (b.Is("loom"))
        {
            foreach (int sg in new[] { -1, 1 }) { w.Box(V(sg * 0.6f, 0.8f, 0), V(0.08f, 1.6f, 0.08f)); w.Box(V(sg * 0.6f, 0.04f, 0), V(0.1f, 0.08f, 0.8f)); }
            w.Beam(V(-0.6f, 1.55f, 0), V(0.6f, 1.55f, 0), 0.05f, 0.05f, 7); w.Beam(V(-0.6f, 0.4f, 0), V(0.6f, 0.4f, 0), 0.05f, 0.05f, 7);
            b.M("canvas").Box(V(0, 0.98f, 0), V(1.05f, 1.1f, 0.015f)); b.M("cloth_blue").Box(V(0, 0.62f, 0.01f), V(1.05f, 0.4f, 0.015f));
            return;
        }
        foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * len * 0.5f, 0.9f, -0.3f), V(0.07f, 1.8f, 0.34f), 0.012f);
        float[] ys = { 0.25f, 0.75f, 1.25f, 1.75f };
        foreach (float y in ys) w.Box(V(0, y, -0.3f), V(len, 0.04f, 0.34f), 0.01f);
        w.Tint = Sh(0.75f); w.Box(V(0, 0.9f, -0.46f), V(len, 1.8f, 0.02f)); w.Tint = Colors.White;
        for (int k = 0; k < 14; k++)
        {
            float x = b.Range(-len * 0.42f, len * 0.42f, 40 + k), y = ys[k % 4] + 0.02f;
            if (b.Is("weapons"))
            {
                if (k >= 5) break;
                x = -len * 0.4f + k * len * 0.2f;
                b.M("iron").Box(V(x, 1.0f, -0.12f), V(0.05f, 1.1f, 0.012f)); b.M("wood").Box(V(x, 0.35f, -0.12f), V(0.035f, 0.3f, 0.035f)); b.M("iron").Box(V(x, 0.5f, -0.12f), V(0.2f, 0.035f, 0.035f));
            }
            else if (b.Is("potions"))
            {
                string c = (k % 4) switch { 0 => "#e05a6a", 1 => "#5ae08a", 2 => "#5a9aff", _ => "#d8b04a" };
                b.M("glow:" + c + ":1.2").Sphere(V(x, y + 0.08f, -0.28f), V(0.06f, 0.07f, 0.06f), 4, 7); b.M("glass").Cylinder(V(x, y + 0.12f, -0.28f), 0.02f, 0.018f, 0.08f, 5);
            }
            else if (b.Is("scrolls")) b.M("canvas").Beam(V(x - 0.02f, y + 0.035f, -0.42f), V(x + 0.02f, y + 0.035f, -0.16f), 0.035f, 0.035f, 6);
            else
            {
                if (k % 3 == 0) b.M("canvas").Sphere(V(x, y + 0.1f, -0.3f), V(0.11f, 0.11f, 0.11f), 4, 7);
                else if (k % 3 == 1) b.M("tint:stone:#b06a48").Cylinder(V(x, y, -0.3f), 0.07f, 0.09f, 0.18f, 8);
                else b.M("wood").Box(V(x, y + 0.07f, -0.3f), V(0.2f, 0.14f, 0.2f), 0.01f);
            }
        }
    }

    private static void WallArt_(PropBuilder b)
    {
        // Hung on a wall face, +Z into the room. Arg: painting, tapestry, mirror, trophy, banner, shelf, board
        string a = b.Arg ?? "painting";
        var w = b.M("wood_dark");
        if (a == "tapestry" || a == "banner")
        {
            string[] cols = { "cloth_red", "cloth_blue", "cloth_green", "cloth_purple" };
            var c = b.M(cols[(int)(b.R(1) * 3.99f)]); float tw = a == "banner" ? 0.7f : 1.3f, th = a == "banner" ? 1.7f : 1.5f;
            w.Beam(V(-tw * 0.5f - 0.08f, 2.75f, 0.06f), V(tw * 0.5f + 0.08f, 2.75f, 0.06f), 0.03f, 0.03f, 6);
            c.Box(V(0, 2.75f - th * 0.5f, 0.05f), V(tw, th, 0.02f));
            c.Triangle(V(-tw * 0.5f, 2.75f - th, 0.06f), V(tw * 0.5f, 2.75f - th, 0.06f), V(0, 2.75f - th - 0.3f, 0.06f));
            var g = b.M("gold"); g.Box(V(0, 2.75f - th * 0.45f, 0.065f), V(tw * 0.5f, tw * 0.5f, 0.006f), 0.0f);
            b.M(cols[(int)(b.R(2) * 3.99f)]).Box(V(0, 2.75f - th * 0.45f, 0.07f), V(tw * 0.3f, tw * 0.3f, 0.006f));
            return;
        }
        if (a == "inscription")
        {
            // A face of living rock dressed flat, a margin round it, and rows of cut letters: strokes, not a readable alphabet.
            // One cell wide: panels side by side make one wall of writing.
            float iw = 1.5f, ih = 1.75f, cy = 1.45f;
            var face = b.M("tint:stone:#b9ad98"); var edge = b.M("stone"); var cut = b.M("tint:stone:#1c1814");
            edge.Box(V(0, 1.2f, -0.12f), V(iw, 2.5f, 0.64f), 0.03f);   // down to the floor and well into the rock
            face.Box(V(0, cy, 0.1f), V(iw + 0.002f, ih, 0.24f));
            const int lines = 7;
            float pitch = (ih - 0.24f) / lines, high = pitch * 0.58f, z = 0.2225f;
            for (int r = 0; r < lines; r++)
            {
                float y = cy + ih * 0.5f - 0.12f - pitch * (r + 0.5f), x = -iw * 0.5f + 0.07f, stop = iw * 0.5f - 0.13f - 0.08f * b.R(700 + r);
                for (int k = 0; x < stop; k++)
                {
                    int s = r * 40 + k; float wide = b.Range(0.05f, 0.095f, s);
                    if (k > 0 && b.R(s + 3000) < 0.2f) { x += 0.075f; }   // between words
                    float m = x + wide * 0.5f;
                    if (b.R(s + 500) < 0.75f) cut.Box(V(x, y, z), V(0.016f, high, 0.006f));
                    if (b.R(s + 900) < 0.5f) cut.Box(V(x + wide, y, z), V(0.014f, high, 0.006f));
                    float bar = b.R(s + 1300);
                    cut.Box(V(m, y + (bar < 0.4f ? high * 0.46f : bar < 0.75f ? 0f : -high * 0.46f), z), V(wide, 0.014f, 0.006f));
                    x += wide + 0.042f;
                }
            }
            return;
        }
        if (a == "trophy")
        {
            w.Box(V(0, 2.0f, 0.03f), V(0.5f, 0.62f, 0.05f), 0.02f);
            var f = b.M("fur"); f.Sphere(V(0, 2.0f, 0.22f), V(0.16f, 0.18f, 0.24f), 6, 9);
            var bn = b.M("bone"); foreach (int sg in new[] { -1, 1 }) { bn.Beam(V(sg * 0.1f, 2.14f, 0.18f), V(sg * 0.36f, 2.5f, 0.26f), 0.03f, 0.008f, 5); bn.Beam(V(sg * 0.25f, 2.36f, 0.23f), V(sg * 0.42f, 2.36f, 0.34f), 0.018f, 0.006f, 4); }
            return;
        }
        if (a == "shelf")
        {
            w.Box(V(0, 1.6f, 0.16f), V(1.3f, 0.05f, 0.32f), 0.01f); foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.5f, 1.48f, 0.1f), V(0.04f, 0.2f, 0.2f));
            b.M("tint:stone:#b06a48").Cylinder(V(-0.35f, 1.625f, 0.16f), 0.07f, 0.09f, 0.2f, 8); b.M("canvas").Box(V(0.1f, 1.68f, 0.16f), V(0.3f, 0.1f, 0.2f), 0.01f); b.M("iron").Cylinder(V(0.45f, 1.625f, 0.16f), 0.05f, 0.05f, 0.12f, 7);
            return;
        }
        if (a == "board")
        {
            w.Box(V(0, 1.6f, 0.04f), V(1.3f, 0.95f, 0.06f), 0.015f);
            for (int k = 0; k < 4; k++) b.M("canvas").Box(V(-0.4f + k * 0.27f + b.Range(-0.03f, 0.03f, k), 1.6f + b.Range(-0.2f, 0.2f, 9 + k), 0.075f), V(0.2f, 0.28f, 0.004f));
            return;
        }
        float pw = a == "mirror" ? 0.7f : b.Range(0.8f, 1.2f, 3), ph = a == "mirror" ? 1.2f : b.Range(0.7f, 1.0f, 4);
        var fr = b.M(a == "mirror" ? "gold" : "wood_dark");
        fr.Box(V(0, 1.9f, 0.03f), V(pw + 0.14f, ph + 0.14f, 0.05f), 0.02f);
        if (a == "mirror") b.M("tint:iron:#cfd8e0").Box(V(0, 1.9f, 0.058f), V(pw, ph, 0.004f));
        else
        {
            string[] cols = { "tint:canvas:#6a7a5a", "tint:canvas:#7a5a48", "tint:canvas:#4a5f7a", "tint:canvas:#8a7a4a" };
            b.M(cols[(int)(b.R(5) * 3.99f)]).Box(V(0, 1.9f, 0.058f), V(pw, ph, 0.004f));
            b.M("tint:canvas:#d8c8a0").Box(V(b.Range(-0.15f, 0.15f, 6), 1.9f + b.Range(-0.1f, 0.1f, 7), 0.062f), V(pw * 0.35f, ph * 0.45f, 0.003f));
        }
    }

    // ------------------------------------------------------------------ camp and village

    private static void Tent(PropBuilder b)
    {
        bool snowy = b.Is("snow") || b.Is("pavilion_snow");
        bool big = b.Is("pavilion") || b.Is("pavilion_snow"); float w = b.W - 0.5f, d = b.D - 0.5f;
        var c = b.M(big ? "tint:canvas:#b8a078" : "canvas"); var p = b.M("wood_old");
        if (big)
        {
            float h = 2.3f;
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) p.Box(V(sx * w * 0.5f, h * 0.5f, sz * d * 0.5f), V(0.1f, h, 0.1f));
            p.Box(V(0, 1.7f, 0), V(0.12f, 3.4f, 0.12f));
            Vector3 apex = V(0, 3.5f, 0);
            Vector3[] cn = { V(-w * 0.5f - 0.2f, h, -d * 0.5f - 0.2f), V(w * 0.5f + 0.2f, h, -d * 0.5f - 0.2f), V(w * 0.5f + 0.2f, h, d * 0.5f + 0.2f), V(-w * 0.5f - 0.2f, h, d * 0.5f + 0.2f) };
            for (int k = 0; k < 4; k++) { var a0 = cn[k]; var a1 = cn[(k + 1) % 4]; c.Tint = Sh(k % 2 == 0 ? 1f : 0.86f); c.Triangle(a0, apex, a1); c.Triangle(a1, apex, a0); c.Quad(a0, a1, a1 - V(0, 0.3f, 0), a0 - V(0, 0.3f, 0)); c.Quad(a1, a0, a0 - V(0, 0.3f, 0), a1 - V(0, 0.3f, 0)); }
            b.M("cloth_red").Triangle(apex + V(0, 0.5f, 0), apex + V(0.5f, 0.38f, 0), apex + V(0, 0.26f, 0)); b.M("cloth_red").Triangle(apex + V(0, 0.26f, 0), apex + V(0.5f, 0.38f, 0), apex + V(0, 0.5f, 0));
            p.Box(apex + V(0, 0.2f, 0), V(0.04f, 0.7f, 0.04f));
            if (snowy)
            {
                // snow rests on the lower half of each roof face and in a ring at the foot
                var sn = b.M("snow");
                for (int k = 0; k < 4; k++)
                {
                    var a0 = cn[k]; var a1 = cn[(k + 1) % 4];
                    var nn = (a1 - a0).Cross(apex - a0).Normalized(); if (nn.Y < 0) nn = -nn;
                    Vector3 m0 = a0.Lerp(apex, 0.62f), m1 = a1.Lerp(apex, 0.62f), l0 = a0.Lerp(a1, 0.06f).Lerp(apex, 0.05f), l1 = a1.Lerp(a0, 0.06f).Lerp(apex, 0.05f);
                    sn.QuadN(l0 + nn * 0.05f, m0 + nn * 0.04f, m1 + nn * 0.04f, l1 + nn * 0.05f, nn);
                    sn.QuadN(l1 + nn * 0.05f, m1 + nn * 0.04f, m0 + nn * 0.04f, l0 + nn * 0.05f, nn);
                }
                for (int k = 0; k < 6; k++) { float an = b.R(60 + k) * Mathf.Tau; sn.Rock(V(Mathf.Cos(an) * (w * 0.5f + 0.25f), 0, Mathf.Sin(an) * (d * 0.5f + 0.25f)), V(0.5f, 0.16f, 0.4f), b.Seed + (uint)k, 0.18f); }
            }
            return;
        }
        if (b.StateOf("broken") == "true")
        {
            // pulled down: canvas in folds over what was inside it, the poles sticking out from under
            for (int k = 0; k < 7; k++)
            {
                float an = k * 0.9f + b.R(20 + k) * 0.6f, r = k == 0 ? 0f : 0.3f + b.R(30 + k) * 0.22f;
                c.Tint = Sh(0.74f + 0.26f * b.R(40 + k));
                c.Rock(V(Mathf.Cos(an) * w * r, 0, Mathf.Sin(an) * d * r), V(w * (0.24f + 0.12f * b.R(50 + k)), 0.13f + 0.2f * b.R(60 + k), d * (0.2f + 0.12f * b.R(70 + k))), b.Seed ^ (uint)(k * 131 + 7), 0.22f, 8, 14, true, true);
            }
            c.Tint = Colors.White;
            p.Beam(V(-w * 0.52f, 0.05f, -d * 0.2f), V(w * 0.3f, 0.34f, d * 0.1f), 0.04f, 0.04f, 6);
            p.Beam(V(w * 0.1f, 0.3f, -d * 0.1f), V(w * 0.5f, 0.05f, d * 0.52f), 0.04f, 0.04f, 6);
            return;
        }
        float th = 1.9f;
        c.Prism(V(0, 0, 0), w, th, d, false);
        // back wall closed, front with a parted flap
        c.Tint = Sh(0.85f);
        c.Triangle(V(-w * 0.5f, 0, -d * 0.5f), V(0, th, -d * 0.5f), V(w * 0.5f, 0, -d * 0.5f)); c.Triangle(V(w * 0.5f, 0, -d * 0.5f), V(0, th, -d * 0.5f), V(-w * 0.5f, 0, -d * 0.5f));
        c.Triangle(V(-w * 0.5f, 0, d * 0.5f), V(-w * 0.14f, 0, d * 0.5f), V(0, th, d * 0.5f)); c.Triangle(V(0, th, d * 0.5f), V(-w * 0.14f, 0, d * 0.5f), V(-w * 0.5f, 0, d * 0.5f));
        c.Triangle(V(w * 0.5f, 0, d * 0.5f), V(0, th, d * 0.5f), V(w * 0.14f, 0, d * 0.5f)); c.Triangle(V(w * 0.14f, 0, d * 0.5f), V(0, th, d * 0.5f), V(w * 0.5f, 0, d * 0.5f));
        c.Tint = Colors.White;
        // inside is double-sided: add reversed roof
        var inner = b.M("tint:canvas:#6a5f4a");
        inner.QuadN(V(-w * 0.5f + 0.02f, 0, -d * 0.5f), V(-w * 0.5f + 0.02f, 0, d * 0.5f), V(0, th - 0.03f, d * 0.5f), V(0, th - 0.03f, -d * 0.5f), V(1, -0.5f, 0).Normalized());
        inner.QuadN(V(w * 0.5f - 0.02f, 0, -d * 0.5f), V(w * 0.5f - 0.02f, 0, d * 0.5f), V(0, th - 0.03f, d * 0.5f), V(0, th - 0.03f, -d * 0.5f), V(-1, -0.5f, 0).Normalized());
        p.Beam(V(0, 0, d * 0.5f), V(0, th + 0.15f, d * 0.5f), 0.04f, 0.04f, 6); p.Beam(V(0, 0, -d * 0.5f), V(0, th + 0.15f, -d * 0.5f), 0.04f, 0.04f, 6);
        p.Beam(V(0, th, -d * 0.5f - 0.1f), V(0, th, d * 0.5f + 0.1f), 0.03f, 0.03f, 6);
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) { p.Beam(V(sx * (w * 0.5f + 0.3f), 0, sz * d * 0.45f), V(sx * (w * 0.5f + 0.3f), 0.2f, sz * d * 0.45f), 0.025f, 0.02f, 4); b.M("canvas").Beam(V(sx * (w * 0.5f + 0.3f), 0.15f, sz * d * 0.45f), V(sx * w * 0.3f, th * 0.42f, sz * d * 0.45f), 0.008f, 0.008f, 3); }
        b.M("fur").Box(V(0, 0.03f, 0), V(w * 0.6f, 0.06f, d * 0.8f), 0.02f);
        if (snowy)
        {
            var sn = b.M("snow");
            foreach (int sg in new[] { -1, 1 })
            {
                var nn = V(sg * th, w * 0.5f, 0).Normalized();
                Vector3 lo0 = V(sg * w * 0.47f, th * 0.06f, -d * 0.48f), lo1 = V(sg * w * 0.47f, th * 0.06f, d * 0.48f);
                Vector3 hi0 = V(sg * w * 0.16f, th * 0.68f, -d * 0.42f), hi1 = V(sg * w * 0.16f, th * 0.68f, d * 0.4f);
                sn.QuadN(lo0 + nn * 0.05f, hi0 + nn * 0.04f, hi1 + nn * 0.04f, lo1 + nn * 0.05f, nn);
                sn.QuadN(lo1 + nn * 0.05f, hi1 + nn * 0.04f, hi0 + nn * 0.04f, lo0 + nn * 0.05f, nn);
                // drift banked against the foot of the wall
                sn.Rock(V(sg * (w * 0.5f + 0.12f), 0, b.Range(-0.3f, 0.3f, 70 + sg)), V(0.34f, 0.2f, d * 0.5f), b.Seed + (uint)(sg + 3), 0.16f);
            }
        }
    }

    private static void Bedroll(PropBuilder b)
    {
        string[] cols = { "cloth_green", "cloth_blue", "fur", "cloth_dark" };
        var c = b.M(cols[(int)(b.R(1) * 3.99f)]);
        c.Box(V(0, 0.05f, 0.1f), V(0.75f, 0.1f, 1.65f), 0.04f);
        b.M("canvas").Beam(V(-0.36f, 0.14f, -0.8f), V(0.36f, 0.14f, -0.8f), 0.13f, 0.13f, 8);
    }

    private static void Rug(PropBuilder b)
    {
        float w = b.W - 0.35f, d = b.D - 0.35f;
        if (b.Is("fur"))
        {
            var f = b.M("fur"); f.Sphere(V(0, 0.0f, 0), V(0.75f, 0.035f, 0.95f), 4, 12);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) f.Sphere(V(sx * 0.6f, 0, sz * 0.75f), V(0.18f, 0.03f, 0.3f), 3, 8);
            f.Sphere(V(0, 0.05f, -1.0f), V(0.17f, 0.1f, 0.2f), 5, 8);
            return;
        }
        // Worn village weaving: a dull field, a darker border, bands at both ends, a row of small diamonds, fringe.
        (string Field, string Dark, string Light)[] dyes =
        {
            ("#6b3a30", "#3d211d", "#a08a62"), ("#4a5260", "#2a2f3a", "#9a927c"), ("#5c5a3c", "#33331f", "#a3946a"),
            ("#5a4048", "#33232a", "#9c8a70"), ("#7a5c3a", "#46331f", "#b0a07c"),
        };
        var (field, dark, light) = dyes[(int)(b.R(1) * 4.99f)];
        MeshBuilder Dye(string hex) => b.M("tint:fabric:" + hex);
        bool along = d >= w;                                   // the long axis carries the bands
        float len = along ? d : w, wid = along ? w : d;
        Vector3 At(float l, float y, float a) => along ? V(a, y, l) : V(l, y, a);
        Vector3 Dim(float l, float y, float a) => along ? V(a, y, l) : V(l, y, a);
        Dye(dark).Box(At(0, 0.01f, 0), Dim(len, 0.02f, wid));
        Dye(field).Box(At(0, 0.013f, 0), Dim(len - 0.16f, 0.022f, wid - 0.16f));
        foreach (int sg in new[] { -1, 1 })
        {
            Dye(light).Box(At(sg * (len / 2 - 0.2f), 0.016f, 0), Dim(0.05f, 0.022f, wid - 0.16f));
            Dye(dark).Box(At(sg * (len / 2 - 0.3f), 0.016f, 0), Dim(0.09f, 0.022f, wid - 0.16f));
            Dye(light).Box(At(sg * (len / 2 - 0.4f), 0.016f, 0), Dim(0.03f, 0.022f, wid - 0.16f));
            int tassels = Mathf.Max(6, (int)(wid / 0.09f));
            for (int k = 0; k < tassels; k++)
                Dye(light).Box(At(sg * (len / 2 + 0.045f), 0.006f, (k + 0.5f) / tassels * wid - wid / 2), Dim(0.09f, 0.008f, 0.025f));
        }
        int n = Mathf.Max(1, (int)((len - 1.0f) / 0.42f) + 1);
        float step = n > 1 ? (len - 1.15f) / (n - 1) : 0, size = Mathf.Min(0.26f, wid * 0.2f);
        for (int k = 0; k < n; k++)
        {
            var c = At(n > 1 ? -(len - 1.15f) / 2 + k * step : 0, 0, 0);
            var m = Dye(dark); m.Push(c + V(0, 0.016f, 0), 45); m.Box(Vector3.Zero, V(size, 0.022f, size)); m.Pop();
            m = Dye(light); m.Push(c + V(0, 0.019f, 0), 45); m.Box(Vector3.Zero, V(size * 0.45f, 0.022f, size * 0.45f)); m.Pop();
        }
    }

    private static void Sign(PropBuilder b)
    {
        var w = b.M("wood_old");
        if (b.Is("board"))
        {
            foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.6f, 1.0f, 0), V(0.1f, 2.0f, 0.1f), 0.015f);
            w.Box(V(0, 1.35f, 0), V(1.3f, 0.95f, 0.05f), 0.012f);
            w.Push(new Transform3D(new Basis(Vector3.Up, Mathf.Pi / 2), V(0, 2.0f, 0))); w.Prism(Vector3.Zero, 0.3f, 0.2f, 1.5f); w.Pop();
            for (int k = 0; k < 4; k++) b.M("canvas").Box(V(-0.4f + k * 0.27f, 1.35f + b.Range(-0.2f, 0.2f, k), 0.03f), V(0.2f, 0.28f, 0.004f));
            return;
        }
        w.Box(V(0, 1.1f, 0), V(0.1f, 2.2f, 0.1f), 0.015f);
        w.Push(new Transform3D(Basis.FromEuler(V(0, 0, b.Range(-0.08f, 0.08f, 1))), V(0.3f, 1.85f, 0.06f))); w.Box(Vector3.Zero, V(0.95f, 0.3f, 0.04f), 0.01f); w.Pop();
        if (b.R(2) > 0.5f) { w.Push(new Transform3D(Basis.FromEuler(V(0, 0, b.Range(-0.08f, 0.08f, 3))), V(-0.28f, 1.48f, 0.06f))); w.Box(Vector3.Zero, V(0.85f, 0.26f, 0.04f), 0.01f); w.Pop(); }
    }

    private static void Hay(PropBuilder b)
    {
        var s = b.M("straw");
        if (b.Is("stack")) { s.Sphere(V(0, 0.55f, 0), V(0.9f, 0.85f, 0.9f), 7, 12); s.Cylinder(V(0, 0, 0), 0.9f, 0.86f, 0.6f, 12, false, false); b.M("wood_old").Beam(V(0, 1.2f, 0), V(0.05f, 1.75f, 0), 0.03f, 0.02f, 5); }
        else
        {
            s.Push(V(0, 0, 0), b.Range(-15, 15, 1)); s.Box(V(0, 0.28f, 0), V(1.1f, 0.56f, 0.62f), 0.06f);
            var r = b.M("canvas"); foreach (float x in new[] { -0.3f, 0.3f }) r.Box(V(x, 0.28f, 0), V(0.025f, 0.58f, 0.64f));
            s.Pop();
        }
    }

    private static void Woodpile(PropBuilder b)
    {
        var w = b.M("bark"); var e = b.M("wood");
        int k = 0;
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 6 - row; i++)
            {
                float x = -0.55f + i * 0.2f + row * 0.1f, y = 0.1f + row * 0.17f; k++;
                w.Beam(V(x, y, -0.42f + b.Range(-0.04f, 0.04f, k)), V(x, y, 0.42f + b.Range(-0.04f, 0.04f, k + 50)), 0.095f, 0.095f, 7, false);
                e.Disc(V(0, 0, 0), 0f, 3, Vector3.Up);
            }
        foreach (int sg in new[] { -1, 1 }) b.M("wood_old").Box(V(sg * 0.72f, 0.35f, 0), V(0.07f, 0.7f, 0.07f));
    }

    private static void Fence(PropBuilder b)
    {
        // One cell of fence centred on the cell, running along X. Arg: "palisade".
        if (b.Is("palisade"))
        {
            var w = b.M("bark");
            for (int k = 0; k < 6; k++)
            {
                float x = -0.84f + k * 0.335f, h = b.Range(2.3f, 2.8f, k);
                w.Cylinder(V(x, 0, b.Range(-0.05f, 0.05f, 9 + k)), 0.16f, 0.14f, h, 7, false, false); w.Cylinder(V(x, h, 0), 0.14f, 0f, 0.3f, 7, false, false);
            }
            b.M("wood_old").Box(V(0, 1.5f, 0.15f), V(2.0f, 0.12f, 0.06f));
            return;
        }
        var f = b.M("wood_old");
        foreach (int sg in new[] { -1, 1 }) f.Box(V(sg * 0.98f, 0.55f, 0), V(0.11f, 1.1f, 0.11f), 0.015f);
        f.Push(new Transform3D(Basis.FromEuler(V(0, 0, b.Range(-0.03f, 0.03f, 1))), V(0, 0.85f, 0))); f.Box(Vector3.Zero, V(2.0f, 0.1f, 0.05f), 0.012f); f.Pop();
        f.Push(new Transform3D(Basis.FromEuler(V(0, 0, b.Range(-0.03f, 0.03f, 2))), V(0, 0.45f, 0))); f.Box(Vector3.Zero, V(2.0f, 0.1f, 0.05f), 0.012f); f.Pop();
    }

    private static void Post(PropBuilder b)
    {
        var w = b.M("wood_old");
        if (b.Is("hitching")) { foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.7f, 0.55f, 0), V(0.12f, 1.1f, 0.12f), 0.02f); w.Beam(V(-0.85f, 1.0f, 0), V(0.85f, 1.0f, 0), 0.05f, 0.05f, 7); b.M("iron_dark").Cylinder(V(0.3f, 0.9f, 0), 0.07f, 0.07f, 0.02f, 8, false, false); }
        else if (b.Is("stocks")) { foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.6f, 0.75f, 0), V(0.12f, 1.5f, 0.12f), 0.02f); w.Box(V(0, 1.15f, 0), V(1.3f, 0.2f, 0.09f), 0.015f); w.Box(V(0, 1.36f, 0), V(1.3f, 0.2f, 0.09f), 0.015f); b.M("iron_dark").Box(V(0.62f, 1.26f, 0.05f), V(0.06f, 0.14f, 0.02f)); }
        else { w.Cylinder(V(0, -0.4f, 0), 0.13f, 0.11f, 1.5f, 8); b.M("canvas").Cylinder(V(0, 0.75f, 0), 0.135f, 0.135f, 0.12f, 8, false, false); }
    }

    private static void Boat(PropBuilder b)
    {
        var w = b.M("wood_old"); float len = 3.0f;
        int n = 8;
        for (int k = 0; k < n; k++)
        {
            float t0 = (float)k / n, t1 = (float)(k + 1) / n;
            float W0 = Mathf.Sin(Mathf.Pi * (0.08f + t0 * 0.84f)) * 0.55f, W1 = Mathf.Sin(Mathf.Pi * (0.08f + t1 * 0.84f)) * 0.55f;
            float z0 = -len * 0.5f + t0 * len, z1 = -len * 0.5f + t1 * len;
            foreach (int sg in new[] { -1, 1 })
            {
                Vector3 a = V(sg * W0, 0.5f, z0), c = V(sg * W1, 0.5f, z1), a2 = V(sg * W0 * 0.45f, 0.08f, z0), c2 = V(sg * W1 * 0.45f, 0.08f, z1);
                w.Tint = Sh(0.9f); w.Quad(a, c, c2, a2); w.Quad(c, a, a2, c2);
            }
            w.Tint = Sh(0.7f); w.Quad(V(-W0 * 0.45f, 0.08f, z0), V(W0 * 0.45f, 0.08f, z0), V(W1 * 0.45f, 0.08f, z1), V(-W1 * 0.45f, 0.08f, z1)); w.Quad(V(W0 * 0.45f, 0.08f, z0), V(-W0 * 0.45f, 0.08f, z0), V(-W1 * 0.45f, 0.08f, z1), V(W1 * 0.45f, 0.08f, z1));
        }
        w.Tint = Colors.White;
        foreach (float z in new[] { -0.5f, 0.45f }) w.Box(V(0, 0.38f, z), V(0.95f, 0.05f, 0.24f), 0.01f);
        w.Beam(V(0.3f, 0.45f, -0.9f), V(0.9f, 0.6f, 0.9f), 0.025f, 0.025f, 5);
    }

    /// <summary>A canal barge held fast in the ice: blunt bow, tarred hull, low cabin aft, cargo under a snowed tarpaulin. Length along Z.</summary>
    private static void Barge(PropBuilder b)
    {
        var hull = b.M("wood_dark"); var w = b.M("wood_old"); var sn = b.M("snow"); var iron = b.M("iron_dark");
        float len = 6.4f, half = 1.15f, top = 0.62f, bot = -0.12f; int n = 10;
        float Wd(float t) => half * (0.42f + 0.58f * Mathf.Pow(Mathf.Sin(Mathf.Pi * Mathf.Clamp(0.1f + t * 0.8f, 0f, 1f)), 0.45f));
        for (int k = 0; k < n; k++)
        {
            float t0 = (float)k / n, t1 = (float)(k + 1) / n, z0 = -len * 0.5f + t0 * len, z1 = -len * 0.5f + t1 * len, w0 = Wd(t0), w1 = Wd(t1);
            foreach (int sg in new[] { -1, 1 })
            {
                Vector3 a = V(sg * w0, top, z0), c = V(sg * w1, top, z1), a2 = V(sg * w0 * 0.82f, bot, z0), c2 = V(sg * w1 * 0.82f, bot, z1);
                hull.Tint = Sh(0.8f); if (sg > 0) hull.Quad(a2, c2, c, a); else hull.Quad(a, c, c2, a2);
                // gunwale and a rubbing strake
                w.Tint = Sh(0.95f); w.Beam(a + V(0, 0.03f, 0), c + V(0, 0.03f, 0), 0.055f, 0.055f, 5, false);
                w.Beam(a.Lerp(a2, 0.45f) + V(sg * 0.02f, 0, 0), c.Lerp(c2, 0.45f) + V(sg * 0.02f, 0, 0), 0.035f, 0.035f, 4, false);
            }
            // deck
            w.Tint = Sh(k % 2 == 0 ? 0.82f : 0.74f);
            w.Quad(V(-w0, top - 0.08f, z0), V(-w1, top - 0.08f, z1), V(w1, top - 0.08f, z1), V(w0, top - 0.08f, z0));
        }
        hull.Tint = Sh(0.7f);
        hull.Quad(V(-Wd(0), top, -len * 0.5f), V(Wd(0), top, -len * 0.5f), V(Wd(0) * 0.82f, bot, -len * 0.5f), V(-Wd(0) * 0.82f, bot, -len * 0.5f));
        hull.Quad(V(Wd(1), top, len * 0.5f), V(-Wd(1), top, len * 0.5f), V(-Wd(1) * 0.82f, bot, len * 0.5f), V(Wd(1) * 0.82f, bot, len * 0.5f));
        hull.Tint = Colors.White; w.Tint = Colors.White;
        // cabin aft with a stove pipe and a lit window
        float cz = -len * 0.5f + 1.35f;
        w.Box(V(0, top + 0.42f, cz), V(1.5f, 0.92f, 1.7f), 0.02f);
        b.M("wood_dark").Box(V(0, top + 0.92f, cz), V(1.68f, 0.09f, 1.9f), 0.03f);
        sn.Rock(V(0, top + 0.95f, cz), V(0.8f, 0.14f, 0.92f), b.Seed + 5, 0.12f);
        iron.Cylinder(V(0.45f, top + 0.9f, cz - 0.45f), 0.06f, 0.06f, 0.6f, 6);
        foreach (int sg in new[] { -1, 1 }) b.M("glow:#ffb766:1.4").Box(V(sg * 0.755f, top + 0.5f, cz), V(0.02f, 0.26f, 0.34f));
        b.M("wood_dark").Box(V(0, top + 0.36f, cz + 0.86f), V(0.5f, 0.76f, 0.03f));
        // tiller
        w.Beam(V(0, top + 0.2f, -len * 0.5f + 0.1f), V(0.25f, top + 0.75f, -len * 0.5f + 0.75f), 0.035f, 0.03f, 5);
        // cargo amidships under a tarpaulin, snow on top
        float gz = 1.0f;
        b.M("tint:canvas:#6f6a58").Box(V(0, top + 0.26f, gz), V(1.55f, 0.6f, 2.5f), 0.12f);
        sn.Rock(V(0.05f, top + 0.52f, gz), V(0.72f, 0.14f, 1.2f), b.Seed + 9, 0.2f);
        foreach (int k in new[] { -1, 0, 1 }) b.M("straw").Beam(V(-0.8f, top + 0.1f, gz + k * 0.8f), V(0.8f, top + 0.1f, gz + k * 0.8f), 0.02f, 0.02f, 4);
        // bow: mooring bitt, coiled rope, snow in the bows, the pole laid along the gunwale
        w.Cylinder(V(0, top - 0.08f, len * 0.5f - 0.5f), 0.07f, 0.07f, 0.36f, 6);
        b.M("straw").Cylinder(V(0.4f, top - 0.08f, len * 0.5f - 0.9f), 0.2f, 0.18f, 0.1f, 8);
        sn.Rock(V(-0.1f, top - 0.08f, len * 0.5f - 0.75f), V(0.6f, 0.1f, 0.5f), b.Seed + 11, 0.2f);
        w.Beam(V(-Wd(0.5f) + 0.12f, top + 0.1f, -0.6f), V(-Wd(0.8f) + 0.12f, top + 0.1f, len * 0.5f - 0.3f), 0.025f, 0.02f, 5);
        // ice has heaved up around the hull
        for (int k = 0; k < 9; k++)
        {
            float t = b.R(20 + k), sg = k % 2 == 0 ? -1 : 1, z = -len * 0.5f + t * len;
            sn.Rock(V(sg * (Wd(t) + 0.2f), bot - 0.02f, z), V(0.22f + 0.14f * b.R(40 + k), 0.07f + 0.06f * b.R(50 + k), 0.4f), b.Seed + (uint)(30 + k), 0.3f);
        }
    }

    /// <summary>A low drift of snow: what a pond plant or a flower bed is in winter.</summary>
    private static void SnowPatch(PropBuilder b)
    {
        var sn = b.M("snow");
        for (int k = 0; k < 3; k++)
            sn.Rock(V(b.Range(-0.45f, 0.45f, 10 + k), -0.02f, b.Range(-0.45f, 0.45f, 20 + k)), V(b.Range(0.35f, 0.6f, 30 + k), b.Range(0.06f, 0.12f, 40 + k), b.Range(0.3f, 0.5f, 50 + k)), b.Seed + (uint)k, 0.2f);
    }

    /// <summary>A hauling sledge. Args: "big" (freight sledge), "loaded" (a stacked, lashed load under snow). Length along X.</summary>
    private static void Sledge(PropBuilder b)
    {
        bool big = b.Is("big"), loaded = b.Is("loaded") || big;
        var w = b.M("wood_old"); var i = b.M("iron_dark"); var sn = b.M("snow");
        float len = big ? 3.0f : 2.1f, wid = big ? 1.3f : 1.0f, bed = 0.36f;
        foreach (int sg in new[] { -1, 1 })
        {
            float z = sg * wid * 0.5f;
            // runner with an upturned nose, shod with iron
            w.Box(V(-0.1f, 0.06f, z), V(len, 0.09f, 0.08f), 0.01f);
            w.Beam(V(len * 0.5f - 0.12f, 0.06f, z), V(len * 0.5f + 0.3f, 0.34f, z), 0.045f, 0.04f, 5);
            w.Beam(V(len * 0.5f + 0.3f, 0.34f, z), V(len * 0.5f + 0.18f, 0.52f, z), 0.04f, 0.03f, 5);
            i.Box(V(-0.1f, 0.012f, z), V(len, 0.02f, 0.05f));
            for (int k = 0; k < 3; k++) w.Box(V(-len * 0.38f + k * len * 0.34f, 0.2f, z), V(0.07f, 0.26f, 0.07f));
            w.Box(V(-0.05f, bed + 0.16f, z), V(len * 0.92f, 0.05f, 0.05f));
            for (int k = 0; k < 4; k++) w.Box(V(-len * 0.42f + k * len * 0.27f, bed + 0.08f, z), V(0.04f, 0.16f, 0.04f));
        }
        w.Box(V(-0.05f, bed, 0), V(len * 0.94f, 0.06f, wid + 0.1f), 0.012f);
        w.Beam(V(len * 0.5f + 0.18f, 0.52f, -wid * 0.5f), V(len * 0.5f + 0.18f, 0.52f, wid * 0.5f), 0.03f, 0.03f, 5);
        // hauling ropes lying forward on the snow
        foreach (int sg in new[] { -1, 1 }) b.M("straw").Beam(V(len * 0.5f + 0.2f, 0.4f, sg * wid * 0.3f), V(len * 0.5f + 1.1f, 0.03f, sg * wid * (0.2f + 0.3f * b.R(3 + sg))), 0.018f, 0.018f, 4);
        if (loaded)
        {
            var crate = b.M("wood"); var sack = b.M("canvas");
            float x = -len * 0.36f;
            crate.Box(V(x, bed + 0.3f, 0.08f), V(0.62f, 0.54f, 0.7f), 0.012f); x += 0.66f;
            b.M("wood_dark").Cylinder(V(x, bed + 0.03f, -0.12f), 0.27f, 0.27f, 0.62f, 10); x += 0.52f;
            sack.Sphere(V(x, bed + 0.2f, 0.16f), V(0.3f, 0.2f, 0.36f), 5, 8); sack.Sphere(V(x + 0.05f, bed + 0.2f, -0.3f), V(0.28f, 0.19f, 0.3f), 5, 8);
            if (big) { crate.Box(V(x + 0.62f, bed + 0.26f, 0), V(0.6f, 0.46f, 0.9f), 0.012f); sack.Sphere(V(x + 0.3f, bed + 0.5f, 0), V(0.3f, 0.18f, 0.34f), 5, 8); }
            foreach (int k in new[] { 0, 1 }) b.M("straw").Beam(V(-len * 0.3f + k * len * 0.4f, bed + 0.05f, -wid * 0.5f), V(-len * 0.3f + k * len * 0.4f, bed + 0.62f, 0.05f), 0.015f, 0.015f, 4);
            sn.Rock(V(-len * 0.36f, bed + 0.57f, 0.08f), V(0.3f, 0.07f, 0.34f), b.Seed + 2, 0.2f);
            sn.Rock(V(-len * 0.36f + 0.66f, bed + 0.65f, -0.12f), V(0.25f, 0.06f, 0.25f), b.Seed + 3, 0.2f);
        }
        else
        {
            b.M("fur").Box(V(-0.2f, bed + 0.06f, 0), V(len * 0.5f, 0.07f, wid * 0.8f), 0.03f);
            sn.Rock(V(len * 0.2f, bed + 0.03f, 0.1f), V(0.3f, 0.06f, 0.3f), b.Seed + 2, 0.2f);
        }
        // drift along the windward runner
        sn.Rock(V(-0.2f, 0, -wid * 0.5f - 0.2f), V(len * 0.42f, 0.13f, 0.28f), b.Seed + 7, 0.2f);
    }

    private static void Scarecrow(PropBuilder b)
    {
        var w = b.M("wood_old"); w.Box(V(0, 1.0f, 0), V(0.08f, 2.0f, 0.08f)); w.Beam(V(-0.7f, 1.5f, 0), V(0.7f, 1.5f, 0), 0.03f, 0.03f, 5);
        b.M("canvas").Sphere(V(0, 1.95f, 0), V(0.18f, 0.2f, 0.18f), 6, 9); b.M("straw").Cylinder(V(0, 2.08f, 0), 0.3f, 0.02f, 0.25f, 9);
        b.M("cloth_dark").Cylinder(V(0, 0.85f, 0), 0.3f, 0.2f, 0.72f, 8, false, false); b.M("cloth_dark").Beam(V(-0.6f, 1.5f, 0), V(0.6f, 1.5f, 0), 0.07f, 0.07f, 6);
        foreach (int sg in new[] { -1, 1 }) b.M("straw").Cylinder(V(sg * 0.68f, 1.42f, 0), 0.02f, 0.1f, 0.18f, 6);
    }

    /// <summary>One leaf from its root: three bends along its length, folded along the rib, seen from both sides.</summary>
    private static void Leaf(MeshBuilder g, Vector3 root, float yaw, float length, float width, float rise, float droop, float fold)
    {
        var o = V(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)); var side = V(-o.Z, 0, o.X);
        Vector3 Rib(float t) => root + o * (length * t * (1f - 0.18f * t)) + Vector3.Up * (rise * t - droop * t * t);
        float Half(float t) => width * (t < 0.55f ? Mathf.Lerp(0.28f, 1f, t / 0.55f) : Mathf.Lerp(1f, 0.12f, (t - 0.55f) / 0.45f));
        const int n = 4;
        for (int k = 0; k < n; k++)
        {
            float t0 = k / (float)n, t1 = (k + 1) / (float)n;
            foreach (int sg in new[] { -1, 1 })
            {
                Vector3 a = Rib(t0), d = Rib(t1), e0 = a + side * (sg * Half(t0)) + Vector3.Up * (fold * Half(t0)), e1 = d + side * (sg * Half(t1)) + Vector3.Up * (fold * Half(t1));
                // lit as foliage: both faces lean to the sky, so the far side of a leaf is not black
                var n0 = (e0 - a).Cross(d - a).Normalized(); if (n0.Y < 0) n0 = -n0;
                var lit = (n0 * 0.5f + Vector3.Up * 0.8f).Normalized();
                int i0 = g.Add(a, lit), i1 = g.Add(e0, lit), i2 = g.Add(e1, lit), i3 = g.Add(d, lit);
                g.Tri(i0, i1, i2); g.Tri(i0, i2, i3); g.Tri(i0, i2, i1); g.Tri(i0, i3, i2);
            }
        }
    }

    /// <summary>A bed of one kind of plant: cabbages, leeks or kale, some already cut.</summary>
    private static void Crops(PropBuilder b)
    {
        var d = b.M("dirt"); d.Rock(V(0, -0.02f, 0), V(0.98f, 0.17f, 0.33f), b.Seed, 0.12f, 6, 14);
        int kind = b.Is("herbs") ? 3 : (int)(b.Seed % 3);
        var g = b.M(kind switch { 0 => "tint:moss:#a9c08a", 1 => "tint:moss:#9cc083", 2 => "tint:moss:#8fb0a0", _ => "tint:moss:#6f9a4a" });
        var heart = kind == 0 ? b.M("tint:moss:#d3dfac") : kind == 1 ? b.M("tint:plaster:#e6e8d2") : b.M("tint:moss:#7c8a5a");
        for (int k = 0; k < 6; k++)
        {
            if (b.R(60 + k) < 0.14f) { heart.Cylinder(V(-0.75f + k * 0.3f, 0.08f, 0), 0.03f, 0.025f, 0.07f, 6); continue; }   // cut: only the stump is left
            var at = V(-0.75f + k * 0.3f + b.Range(-0.03f, 0.03f, 10 + k), 0.09f, b.Range(-0.05f, 0.05f, k));
            float size = b.Range(0.82f, 1.15f, 20 + k), turn = b.R(30 + k) * Mathf.Tau;
            if (kind == 0)
            {
                heart.Sphere(at + V(0, 0.085f * size, 0), V(0.075f, 0.075f, 0.075f) * size, 5, 8);
                for (int l = 0; l < 5; l++) Leaf(g, at + V(0, 0.03f, 0), turn + l * Mathf.Tau / 5f, 0.12f * size, 0.075f * size, 0.19f * size, 0.05f * size, 0.35f);
                for (int l = 0; l < 6; l++) Leaf(g, at, turn + 0.5f + l * Mathf.Tau / 6f, 0.2f * size, 0.095f * size, 0.13f * size, 0.11f * size, 0.3f);
            }
            else if (kind == 1)
            {
                heart.Cylinder(at - V(0, 0.02f, 0), 0.028f * size, 0.026f * size, 0.13f * size, 8);
                for (int l = 0; l < 7; l++) Leaf(g, at + V(0, 0.09f * size, 0), turn + (l % 2) * Mathf.Pi + (l - 3) * 0.09f, (0.1f + 0.03f * l) * size, 0.034f * size, (0.34f - 0.03f * l) * size, (0.02f + 0.045f * l) * size, 0.5f);
            }
            else
            {
                float h = (kind == 2 ? 0.2f : 0.06f) * size;
                heart.Cylinder(at - V(0, 0.02f, 0), 0.018f, 0.014f, h + 0.02f, 5);
                int leaves = kind == 2 ? 10 : 12;
                for (int l = 0; l < leaves; l++)
                {
                    float up = l / (float)leaves;
                    Leaf(g, at + V(0, h * (0.35f + 0.65f * up), 0), turn + l * 2.4f, Mathf.Lerp(0.2f, 0.1f, up) * size, (kind == 2 ? 0.045f : 0.028f) * size, Mathf.Lerp(0.1f, 0.2f, up) * size, Mathf.Lerp(0.17f, 0.05f, up) * size, 0.45f);
                }
            }
        }
    }

    private static void Platform(PropBuilder b)
    {
        var w = b.M("wood_old"); float s = Mathf.Min(b.W, b.D) - 0.3f, h = 3.0f;
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) { w.Beam(V(sx * s * 0.5f, 0, sz * s * 0.5f), V(sx * s * 0.42f, h, sz * s * 0.42f), 0.1f, 0.09f, 7); }
        w.Box(V(0, h, 0), V(s, 0.1f, s), 0.015f);
        foreach (int sg in new[] { -1, 1 }) { w.Box(V(sg * s * 0.48f, h + 0.55f, 0), V(0.06f, 0.08f, s)); w.Box(V(0, h + 0.55f, sg * s * 0.48f), V(s, 0.08f, 0.06f)); w.Beam(V(sg * s * 0.5f, 0.3f, -s * 0.5f), V(sg * s * 0.44f, h - 0.3f, s * 0.44f), 0.04f, 0.04f, 5); }
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) w.Box(V(sx * s * 0.48f, h + 0.3f, sz * s * 0.48f), V(0.08f, 0.6f, 0.08f));
        foreach (int sg in new[] { -1, 1 }) w.Beam(V(sg * 0.22f, 0, s * 0.5f + 0.5f), V(sg * 0.22f, h, s * 0.5f), 0.035f, 0.035f, 5);
        for (float y = 0.3f; y < h; y += 0.35f) w.Beam(V(-0.22f, y, s * 0.5f + 0.5f * (1 - y / h)), V(0.22f, y, s * 0.5f + 0.5f * (1 - y / h)), 0.025f, 0.025f, 4);
    }

    private static void SupplyPile(PropBuilder b)
    {
        Generic(b);
        var w = b.M("wood"); w.Cylinder(V(-0.5f, 0, -0.45f), 0.3f, 0.34f, 0.42f, 10, false, false); w.Cylinder(V(-0.5f, 0.42f, -0.45f), 0.34f, 0.3f, 0.42f, 10);
        b.M("iron_dark").Cylinder(V(-0.5f, 0.4f, -0.45f), 0.345f, 0.345f, 0.05f, 10, false, false);
        if (b.Is("pickaxes")) { var i = b.M("iron"); for (int k = 0; k < 3; k++) { b.M("wood_old").Beam(V(0.2f + k * 0.15f, 0, 0.55f), V(0.1f + k * 0.2f, 0.95f, 0.3f), 0.025f, 0.025f, 5); i.Beam(V(-0.1f + k * 0.2f, 0.9f, 0.3f), V(0.3f + k * 0.2f, 0.92f, 0.3f), 0.03f, 0.008f, 4); } }
        else b.M("canvas").Sphere(V(0.45f, 0.2f, 0.5f), V(0.28f, 0.2f, 0.24f), 5, 9);
    }

    private static void Cart(PropBuilder b)
    {
        // Length along X. Arg: "wagon" (bigger, covered), "mine".
        var w = b.M("wood_old"); var i = b.M("iron_dark");
        bool wagon = b.Is("wagon"); float len = wagon ? 3.2f : 2.3f, wid = wagon ? 1.5f : 1.2f, bed = 0.75f;
        w.Box(V(0, bed, 0), V(len, 0.09f, wid), 0.015f);
        foreach (int sg in new[] { -1, 1 }) { w.Box(V(0, bed + 0.28f, sg * wid * 0.5f), V(len, 0.5f, 0.05f), 0.012f); w.Box(V(sg * len * 0.5f, bed + 0.28f, 0), V(0.05f, 0.5f, wid), 0.012f); }
        float[] axles = wagon ? new[] { -len * 0.32f, len * 0.32f } : new[] { 0f };
        foreach (float ax in axles)
        {
            w.Beam(V(ax, 0.5f, -wid * 0.5f - 0.12f), V(ax, 0.5f, wid * 0.5f + 0.12f), 0.04f, 0.04f, 6);
            foreach (int sg in new[] { -1, 1 })
            {
                var c = V(ax, 0.5f, sg * (wid * 0.5f + 0.1f));
                w.Push(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), c));
                w.Cylinder(V(0, -0.04f, 0), 0.5f, 0.5f, 0.08f, 14, true, true);
                w.Pop();
                i.Push(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), c)); i.Cylinder(V(0, -0.05f, 0), 0.1f, 0.1f, 0.1f, 8, true, true); i.Pop();
            }
        }
        foreach (int sg in new[] { -1, 1 }) w.Beam(V(len * 0.5f, bed - 0.05f, sg * 0.3f), V(len * 0.5f + 1.3f, wagon ? 0.6f : 0.12f, sg * 0.3f), 0.035f, 0.03f, 5);
        if (wagon)
        {
            var c = b.M("canvas");
            int seg = 8;
            for (int k = 0; k < seg; k++)
            {
                float a0 = Mathf.Pi * k / seg, a1 = Mathf.Pi * (k + 1) / seg;
                Vector3 p0 = V(0, bed + 0.5f + Mathf.Sin(a0) * 1.0f, Mathf.Cos(a0) * wid * 0.5f), p1 = V(0, bed + 0.5f + Mathf.Sin(a1) * 1.0f, Mathf.Cos(a1) * wid * 0.5f);
                c.Tint = Sh(0.9f + 0.1f * (k % 2));
                c.Quad(p0 + V(-len * 0.42f, 0, 0), p0 + V(len * 0.42f, 0, 0), p1 + V(len * 0.42f, 0, 0), p1 + V(-len * 0.42f, 0, 0));
                c.Quad(p0 + V(len * 0.42f, 0, 0), p0 + V(-len * 0.42f, 0, 0), p1 + V(-len * 0.42f, 0, 0), p1 + V(len * 0.42f, 0, 0));
            }
        }
        else { b.M("canvas").Sphere(V(-0.3f, bed + 0.25f, 0), V(0.4f, 0.25f, 0.4f), 5, 9); b.M("wood").Box(V(0.5f, bed + 0.3f, 0.1f), V(0.5f, 0.45f, 0.5f), 0.02f); }
    }

    private static void Stall(PropBuilder b)
    {
        var w = b.M("wood_old"); float len = Mathf.Max(b.W - 0.4f, 2.4f);
        string[] cols = { "cloth_red", "cloth_blue", "cloth_green", "tint:fabric:#c8a040" };
        int ci = (int)(b.R(1) * 3.99f);
        foreach (int sx in new[] { -1, 1 }) { w.Box(V(sx * len * 0.5f, 1.25f, -0.55f), V(0.09f, 2.5f, 0.09f)); w.Box(V(sx * len * 0.5f, 1.05f, 0.55f), V(0.09f, 2.1f, 0.09f)); }
        w.Box(V(0, 0.9f, 0), V(len + 0.1f, 0.07f, 1.2f), 0.015f); w.Box(V(0, 0.5f, 0.56f), V(len, 0.7f, 0.04f), 0.01f);
        int stripes = 7;
        for (int k = 0; k < stripes; k++)
        {
            float x0 = -len * 0.5f - 0.15f + k * (len + 0.3f) / stripes, x1 = x0 + (len + 0.3f) / stripes;
            var c = b.M(k % 2 == 0 ? cols[ci] : "canvas");
            c.Quad(V(x0, 2.55f, -0.7f), V(x0, 2.1f, 0.8f), V(x1, 2.1f, 0.8f), V(x1, 2.55f, -0.7f)); c.Quad(V(x1, 2.55f, -0.7f), V(x1, 2.1f, 0.8f), V(x0, 2.1f, 0.8f), V(x0, 2.55f, -0.7f));
            c.Quad(V(x0, 2.1f, 0.8f), V(x0, 1.88f, 0.8f), V(x1, 1.88f, 0.8f), V(x1, 2.1f, 0.8f)); c.Quad(V(x1, 2.1f, 0.8f), V(x1, 1.88f, 0.8f), V(x0, 1.88f, 0.8f), V(x0, 2.1f, 0.8f));
        }
        // wares
        for (int k = 0; k < 5; k++)
        {
            float x = -len * 0.4f + k * len * 0.2f;
            if (k % 3 == 0) { b.M("wood").Box(V(x, 1.03f, 0.1f), V(0.38f, 0.18f, 0.38f), 0.01f); for (int j = 0; j < 4; j++) b.M(j % 2 == 0 ? "tint:fabric:#c84a3a" : "tint:fabric:#d8a030").Sphere(V(x - 0.09f + (j % 2) * 0.18f, 1.14f, 0.02f + (j / 2) * 0.16f), V(0.075f, 0.075f, 0.075f), 4, 7); }
            else if (k % 3 == 1) b.M("tint:stone:#b06a48").Cylinder(V(x, 0.94f, 0), 0.1f, 0.13f, 0.28f, 9);
            else b.M(cols[(ci + 2) % 4]).Box(V(x, 1.0f, -0.1f), V(0.34f, 0.14f, 0.5f), 0.03f);
        }
    }

    private static void Beehive(PropBuilder b)
    {
        b.M("wood_old").Box(V(0, 0.2f, 0), V(0.6f, 0.4f, 0.6f), 0.02f);
        var s = b.M("straw"); for (int k = 0; k < 5; k++) s.Cylinder(V(0, 0.4f + k * 0.13f, 0), 0.3f - k * 0.045f, 0.27f - k * 0.045f, 0.13f, 10, false, k == 4);
        b.M("coal").Box(V(0, 0.46f, 0.29f), V(0.1f, 0.05f, 0.02f));
    }

    // ------------------------------------------------------------------ nature and cave

    private static void Bones(PropBuilder b)
    {
        var bn = b.M("bone"); string a = b.Arg ?? "bones";
        void Skull(Vector3 p, float yaw, float s = 1f)
        {
            bn.Push(new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * s), p));
            bn.Sphere(V(0, 0.1f, 0), V(0.095f, 0.1f, 0.115f), 6, 9); bn.Box(V(0, 0.04f, 0.07f), V(0.09f, 0.06f, 0.07f), 0.015f);
            bn.Pop();
            var d = b.M("coal"); d.Push(new Transform3D(new Basis(Vector3.Up, yaw).Scaled(Vector3.One * s), p));
            foreach (int sg in new[] { -1, 1 }) d.Sphere(V(sg * 0.04f, 0.11f, 0.095f), V(0.026f, 0.028f, 0.02f), 3, 6);
            d.Pop();
        }
        void Bone(Vector3 p, float yaw, float len)
        {
            var d = V(Mathf.Cos(yaw), 0, Mathf.Sin(yaw)) * len * 0.5f;
            bn.Beam(p - d, p + d, 0.022f, 0.022f, 5); bn.Sphere(p - d, V(0.035f, 0.03f, 0.035f), 3, 6); bn.Sphere(p + d, V(0.035f, 0.03f, 0.035f), 3, 6);
        }
        if (a == "skulls")
        {
            int k = 0;
            for (int layer = 0; layer < 3; layer++)
                for (int i = 0; i < 6 - layer * 2; i++)
                { float ang = Mathf.Tau * i / (6 - layer * 2) + layer; float r = 0.32f - layer * 0.13f; Skull(V(Mathf.Cos(ang) * r, layer * 0.15f, Mathf.Sin(ang) * r), b.R(k++) * 6f); }
            return;
        }
        if (a == "skeleton")
        {
            Skull(V(0, 0, -0.62f), b.Range(-0.6f, 0.6f, 1));
            for (int k = 0; k < 5; k++) { float z = -0.42f + k * 0.085f; bn.Beam(V(-0.15f, 0.03f, z), V(0, 0.1f, z), 0.012f, 0.012f, 4); bn.Beam(V(0.15f, 0.03f, z), V(0, 0.1f, z), 0.012f, 0.012f, 4); }
            bn.Beam(V(0, 0.04f, -0.5f), V(0, 0.04f, 0.05f), 0.02f, 0.02f, 5); bn.Sphere(V(0, 0.04f, 0.08f), V(0.13f, 0.04f, 0.08f), 3, 8);
            Bone(V(-0.12f, 0.03f, 0.35f), 1.45f, 0.44f); Bone(V(0.13f, 0.03f, 0.36f), 1.7f, 0.44f); Bone(V(-0.14f, 0.03f, 0.78f), 1.6f, 0.4f); Bone(V(0.2f, 0.03f, 0.76f), 1.2f, 0.4f);
            Bone(V(-0.3f, 0.03f, -0.25f), 1.1f, 0.34f); Bone(V(0.32f, 0.03f, -0.2f), 2.1f, 0.34f);
            if (b.R(3) > 0.5f) b.M("rust").Box(V(0.45f, 0.02f, 0.2f), V(0.05f, 0.012f, 0.8f));
            return;
        }
        int n = 5 + (int)(b.R(2) * 4);
        for (int k = 0; k < n; k++) Bone(V(b.Range(-0.5f, 0.5f, 10 + k), 0.025f + (k % 2) * 0.03f, b.Range(-0.5f, 0.5f, 30 + k)), b.R(50 + k) * 6.28f, b.Range(0.25f, 0.45f, 70 + k));
        if (b.R(4) > 0.35f) Skull(V(b.Range(-0.3f, 0.3f, 5), 0, b.Range(-0.3f, 0.3f, 6)), b.R(7) * 6.28f);
    }

    private static void Corpse(PropBuilder b)
    {
        var c = b.M("cloth_dark"); var s = b.M("tint:plaster:#b8a890");
        c.Sphere(V(0, 0.12f, 0), V(0.25f, 0.13f, 0.45f), 5, 9); s.Sphere(V(0.03f, 0.12f, -0.56f), V(0.11f, 0.12f, 0.13f), 5, 8);
        c.Beam(V(-0.1f, 0.08f, 0.35f), V(-0.22f, 0.07f, 1.05f), 0.08f, 0.06f, 6); c.Beam(V(0.1f, 0.08f, 0.35f), V(0.3f, 0.07f, 0.95f), 0.08f, 0.06f, 6);
        c.Beam(V(-0.24f, 0.1f, -0.3f), V(-0.6f, 0.05f, -0.05f), 0.06f, 0.045f, 6); c.Beam(V(0.24f, 0.1f, -0.3f), V(0.5f, 0.05f, -0.7f), 0.06f, 0.045f, 6);
        b.M("tint:fabric:#4a0f0c").Box(V(0.2f, 0.008f, 0.1f), V(0.9f, 0.012f, 0.7f));
    }

    private static void Rubble(PropBuilder b)
    {
        string mat = b.Is("debris") ? "wood_old" : "stone";
        var r = b.M("stone"); int n = 7 + (int)(b.R(1) * 5);
        for (int k = 0; k < n; k++)
        {
            float rad = b.Range(0.08f, 0.3f, 10 + k) * (k < 2 ? 1.5f : 1f);
            var p = V(b.Range(-0.65f, 0.65f, 30 + k), rad * 0.3f, b.Range(-0.65f, 0.65f, 50 + k));
            if (k % 3 == 0) { r.Push(new Transform3D(Basis.FromEuler(V(b.R(70 + k), b.R(80 + k) * 6f, b.R(90 + k))), p + V(0, rad * 0.3f, 0))); r.Box(Vector3.Zero, V(rad * 2.2f, rad * 1.1f, rad * 1.4f), 0.02f); r.Pop(); }
            else r.Rock(p, V(rad, rad * 0.7f, rad * 0.9f), b.Seed + (uint)k * 17);
        }
        if (mat == "wood_old") { var w = b.M("wood_old"); for (int k = 0; k < 4; k++) { w.Push(new Transform3D(Basis.FromEuler(V(b.Range(-0.3f, 0.3f, 100 + k), b.R(110 + k) * 6f, b.Range(-0.2f, 0.2f, 120 + k))), V(b.Range(-0.5f, 0.5f, 130 + k), 0.12f + k * 0.04f, b.Range(-0.5f, 0.5f, 140 + k)))); w.Box(Vector3.Zero, V(b.Range(0.8f, 1.5f, 150 + k), 0.05f, 0.16f), 0.01f); w.Pop(); } }
    }

    private static void Boulder(PropBuilder b)
    {
        var r = b.M(b.R(9) > 0.6f ? "rock_mossy" : "rock"); bool small = b.Is("small");
        float s = small ? b.Range(0.3f, 0.5f, 1) : b.Range(0.75f, 0.98f, 1);
        r.Rock(V(0, s * 0.55f, 0), V(s, s * b.Range(0.7f, 1.0f, 2), s * b.Range(0.8f, 1.05f, 3)), b.Seed, 0.3f, 8, 12);
        r.Rock(V(s * 0.8f, s * 0.2f, s * 0.4f), V(s * 0.4f, s * 0.3f, s * 0.35f), b.Seed + 7);
        if (!small) r.Rock(V(-s * 0.7f, s * 0.15f, -s * 0.6f), V(s * 0.3f, s * 0.22f, s * 0.3f), b.Seed + 13);
    }

    public static void StalagmiteShape(MeshBuilder r, Vector3 p, float h, float rad, uint seed)
    {
        // A dripstone cone: flared foot, a couple of flowstone bulges, blunt tip. Faces wind outward.
        int rings = 9, sides = 10;
        int start = r.V.Count;
        float ph = Hash.F(seed ^ 0x51u) * 6f;
        var lean = new Vector3(Hash.F(seed ^ 0x52u) - 0.5f, 0, Hash.F(seed ^ 0x53u) - 0.5f) * 0.1f * h;
        for (int k = 0; k <= rings; k++)
        {
            float t = (float)k / rings;
            float profile = Mathf.Pow(1 - t, 1.15f) * 0.82f + 0.18f * Mathf.Pow(1 - t, 5f) * 2.2f;   // cone + flared foot
            float bulge = 1f + 0.16f * Mathf.Sin(t * 11f + ph) * (1 - t);
            float rr = rad * profile * bulge + 0.035f * (1 - t * 0.6f);
            for (int s = 0; s <= sides; s++)
            {
                float a = Mathf.Tau * s / sides; float lump = 1f + 0.2f * (Hash.F(k, s % sides, seed) - 0.5f) * (1 - t * 0.5f);
                var dir = V(Mathf.Cos(a), 0, Mathf.Sin(a));
                r.Add(p + dir * rr * lump + lean * (t * t) + V(0, t * h, 0), (dir + Vector3.Up * (rad / Mathf.Max(h, 0.1f) + 0.15f)).Normalized());
            }
        }
        int w = sides + 1;
        for (int k = 0; k < rings; k++) for (int s = 0; s < sides; s++) { int a = start + k * w + s, b2 = a + 1, c = a + w, d = c + 1; r.Tri(a, b2, c); r.Tri(b2, d, c); }
    }

    private static void Stalagmite(PropBuilder b)
    {
        var r = b.M(b.Is("ice") ? "tint:snow:#8fb4cc" : b.Is("dark") ? "tint:rock_wet:#5c5450" : b.Is("violet") ? "tint:rock_wet:#8c86a4" : "rock_wet");
        StalagmiteShape(r, V(b.Range(-0.15f, 0.15f, 5), -0.08f, b.Range(-0.15f, 0.15f, 6)), b.Range(1.3f, 2.2f, 1), b.Range(0.34f, 0.46f, 2), b.Seed);
        int n = 3 + (int)(b.R(3) * 3);
        for (int k = 0; k < n; k++)
        {
            float a = b.R(10 + k) * Mathf.Tau, d = b.Range(0.38f, 0.78f, 20 + k);
            float h = b.Range(0.3f, 1.05f, 30 + k);
            StalagmiteShape(r, V(Mathf.Cos(a) * d, -0.06f, Mathf.Sin(a) * d), h, 0.1f + h * 0.17f, b.Seed + (uint)k * 3 + 1);
        }
        r.Rock(V(0, 0.02f, 0), V(0.75f, 0.12f, 0.7f), b.Seed ^ 0x77u, 0.25f);
    }

    private static void Crystal(PropBuilder b)
    {
        string col = b.Object?.LightColor ?? (b.Is("glow") ? "#6fd0ff" : "#b48aff");
        bool glow = b.Is("glow") || b.Is("ore_glow");
        var c = b.M($"crystal:{col}:{(glow ? "1.1" : "0.3")}"); var r = b.M("rock");
        r.Rock(V(0, 0.08f, 0), V(0.5f, 0.2f, 0.45f), b.Seed);
        int n = 5 + (int)(b.R(1) * 3);
        for (int k = 0; k < n; k++)
        {
            float h = k == 0 ? b.Range(0.9f, 1.4f, 2) : b.Range(0.3f, 0.8f, 10 + k), rad = h * 0.14f;
            var basis = Basis.FromEuler(V(k == 0 ? 0.05f : b.Range(-0.6f, 0.6f, 20 + k), b.R(30 + k) * 6f, k == 0 ? 0.08f : b.Range(-0.6f, 0.6f, 40 + k)));
            c.Push(new Transform3D(basis, V(k == 0 ? 0 : b.Range(-0.32f, 0.32f, 50 + k), 0.1f, k == 0 ? 0 : b.Range(-0.32f, 0.32f, 60 + k))));
            c.Cylinder(V(0, 0, 0), rad, rad * 0.9f, h * 0.78f, 6, false, false); c.Cylinder(V(0, h * 0.78f, 0), rad * 0.9f, 0f, h * 0.22f, 6, false, false);
            c.Pop();
        }
        if (glow) b.Fire(V(0, 0.7f, 0), 0.8f, "magic");
    }

    private static void Ore(PropBuilder b)
    {
        var r = b.M("rock"); r.Rock(V(0, 0.45f, -0.5f), V(0.85f, 0.75f, 0.5f), b.Seed, 0.3f);
        var g = b.M(b.R(1) > 0.5f ? "gold" : "tint:iron:#c87a4a");
        for (int k = 0; k < 7; k++) g.Rock(V(b.Range(-0.6f, 0.6f, 10 + k), b.Range(0.2f, 0.9f, 20 + k), -0.5f + b.Range(0.25f, 0.42f, 30 + k)), V(0.1f, 0.08f, 0.06f) * b.Range(0.6f, 1.4f, 40 + k), b.Seed + (uint)k, 0.4f, 4, 6, false);
    }

    private static void Mushrooms(PropBuilder b)
    {
        string a = b.Arg ?? "cluster"; bool glow = a == "glow", giant = a == "giant";
        string col = b.Object?.LightColor ?? "#58f0c0";
        string cap = glow ? $"shroom:{col}:0.9" : giant ? "tint:fabric:#a8503a" : (b.R(1) > 0.5f ? "tint:fabric:#b8683a" : "tint:fabric:#c8b090");
        var st = b.M(glow ? $"shroom:{col}:0.5" : "tint:plaster:#e0d8c0"); var cp = b.M(cap);
        int n = giant ? 3 : 6 + (int)(b.R(2) * 5);
        for (int k = 0; k < n; k++)
        {
            float h = giant ? (k == 0 ? b.Range(1.9f, 2.6f, 3) : b.Range(0.6f, 1.2f, 10 + k)) : b.Range(0.12f, 0.42f, 10 + k);
            float rc = h * (giant ? 0.42f : 0.6f) * b.Range(0.8f, 1.2f, 20 + k);
            var p = k == 0 && giant ? Vector3.Zero : V(b.Range(-0.6f, 0.6f, 30 + k), 0, b.Range(-0.6f, 0.6f, 40 + k));
            float lean = b.Range(-0.15f, 0.15f, 50 + k);
            st.Beam(p, p + V(lean * h, h, lean * h * 0.5f), h * 0.085f + 0.012f, h * 0.06f + 0.008f, 7, false);
            var top = p + V(lean * h, h, lean * h * 0.5f);
            cp.Sphere(top + V(0, -rc * 0.12f, 0), V(rc, rc * 0.5f, rc), 5, 10);
            if (glow && k < 3) { }
        }
        if (glow) b.Fire(V(0, 0.45f, 0), 0.7f, "magic");
    }

    private static void Stump(PropBuilder b)
    {
        var w = b.M("bark"); float r = b.Range(0.32f, 0.5f, 1), h = b.Range(0.35f, 0.6f, 2);
        w.Cylinder(V(0, -0.05f, 0), r * 1.25f, r, h + 0.05f, 10, false, false);
        b.M("tint:wood:#c8a878").Disc(V(0, h, 0), r, 10, Vector3.Up);
        for (int k = 0; k < 4; k++) { float a = Mathf.Tau * k / 4 + b.R(3); w.Beam(V(Mathf.Cos(a) * r * 0.8f, 0.14f, Mathf.Sin(a) * r * 0.8f), V(Mathf.Cos(a) * r * 2.0f, -0.05f, Mathf.Sin(a) * r * 2.0f), 0.1f, 0.04f, 5, false); }
        if (b.R(4) > 0.5f) b.M("moss").Sphere(V(r * 0.5f, h * 0.9f, 0), V(r * 0.6f, 0.06f, r * 0.7f), 4, 8);
    }

    private static void Log(PropBuilder b)
    {
        var w = b.M("bark"); float len = Mathf.Max(b.W - 0.5f, 1.4f), r = b.Range(0.22f, 0.32f, 1);
        w.Beam(V(-len * 0.5f, r * 0.9f, 0), V(len * 0.5f, r * 0.85f, 0.05f), r, r * 0.88f, 10, false);
        var e = b.M("tint:wood:#c8a878");
        e.Push(new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), V(-len * 0.5f, r * 0.9f, 0))); e.Disc(Vector3.Zero, r, 10, Vector3.Up); e.Pop();
        e.Push(new Transform3D(new Basis(Vector3.Back, -Mathf.Pi / 2), V(len * 0.5f, r * 0.85f, 0.05f))); e.Disc(Vector3.Zero, r * 0.88f, 10, Vector3.Up); e.Pop();
        w.Beam(V(len * 0.15f, r * 1.2f, 0), V(len * 0.25f, r * 2.6f, 0.3f), 0.06f, 0.03f, 5);
        if (b.R(2) > 0.4f) b.M("moss").Sphere(V(-len * 0.15f, r * 1.75f, 0), V(len * 0.25f, 0.05f, r * 0.7f), 4, 8);
    }

    private static void Reeds(PropBuilder b)
    {
        var g = b.M("tint:moss:#7f9a4a"); var h = b.M("tint:bark:#6a4a30");
        int n = 16;
        for (int k = 0; k < n; k++)
        {
            var p = V(b.Range(-0.75f, 0.75f, k), -0.3f, b.Range(-0.75f, 0.75f, 30 + k)); float ht = b.Range(1.1f, 1.9f, 60 + k);
            var top = p + V(b.Range(-0.2f, 0.2f, 90 + k), ht, b.Range(-0.2f, 0.2f, 120 + k));
            g.Beam(p, top, 0.018f, 0.008f, 4, false);
            if (k % 3 == 0) h.Beam(p.Lerp(top, 0.8f), top, 0.035f, 0.03f, 5);
        }
    }

    private static void LilyPads(PropBuilder b)
    {
        var g = b.M("tint:moss:#5a8a3a");
        for (int k = 0; k < 6; k++)
        {
            var p = V(b.Range(-0.7f, 0.7f, k), 0.012f + k * 0.001f, b.Range(-0.7f, 0.7f, 20 + k)); float r = b.Range(0.16f, 0.3f, 40 + k);
            g.Tint = Sh(0.85f + 0.3f * b.R(60 + k)); g.Disc(p, r, 9, Vector3.Up);
            if (k % 3 == 0) b.M("tint:plaster:#f4d8e8").Sphere(p + V(0, 0.05f, 0), V(0.07f, 0.05f, 0.07f), 4, 7);
        }
    }

    private static void Vines(PropBuilder b)
    {
        var g = b.M("tint:moss:#4f7a3a"); bool roots = b.Is("roots"); var m = roots ? b.M("bark") : g;
        for (int k = 0; k < 7; k++)
        {
            var p = V(b.Range(-0.8f, 0.8f, k), 0.02f, b.Range(-0.8f, 0.8f, 20 + k));
            for (int s = 0; s < 4; s++)
            {
                var q = p + V(b.Range(-0.4f, 0.4f, 100 + k * 7 + s), roots ? b.Range(0f, 0.08f, 200 + k * 7 + s) : 0.01f, b.Range(-0.4f, 0.4f, 300 + k * 7 + s));
                m.Beam(p, q, roots ? 0.05f : 0.02f, roots ? 0.03f : 0.015f, 5, false); p = q;
                if (!roots && s % 2 == 0) g.Sphere(q + V(0, 0.03f, 0), V(0.1f, 0.03f, 0.08f), 3, 6);
            }
        }
    }

    private static void Nest(PropBuilder b)
    {
        var s = b.M("straw"); var w = b.M("bark");
        s.Cylinder(V(0, 0, 0), 0.75f, 0.6f, 0.26f, 12, false, false); s.Cylinder(V(0, 0.26f, 0), 0.6f, 0.4f, -0.14f, 12, false, false);
        for (int k = 0; k < 12; k++) { float a = b.R(k) * 6.28f, a2 = a + b.Range(0.6f, 1.4f, 20 + k); w.Beam(V(Mathf.Cos(a) * 0.7f, b.Range(0.05f, 0.28f, 40 + k), Mathf.Sin(a) * 0.7f), V(Mathf.Cos(a2) * 0.72f, b.Range(0.05f, 0.3f, 60 + k), Mathf.Sin(a2) * 0.72f), 0.02f, 0.015f, 4); }
        for (int k = 0; k < 3; k++) b.M("bone").Sphere(V(-0.12f + k * 0.14f, 0.2f, b.Range(-0.1f, 0.1f, 80 + k)), V(0.08f, 0.1f, 0.08f), 5, 8);
    }

    private static void Cocoon(PropBuilder b)
    {
        var c = b.M("tint:plaster:#d8d8d0"); c.Sphere(V(0, 0.75f, 0), V(0.32f, 0.75f, 0.32f), 8, 10);
        for (int k = 0; k < 5; k++) { float a = b.R(k) * 6.28f; c.Beam(V(0, b.Range(0.5f, 1.3f, 10 + k), 0), V(Mathf.Cos(a) * 0.9f, b.Range(0f, 2.2f, 20 + k), Mathf.Sin(a) * 0.9f), 0.012f, 0.006f, 3); }
    }

    private static void Cobweb(PropBuilder b)
    {
        // Corner web: thin strands fanned low across the cell (reads from above without a transparent card).
        var c = b.M("tint:plaster:#e8e8e4");
        Vector3 o = V(-0.9f, 0.05f, -0.9f);
        for (int k = 0; k < 6; k++) { float a = Mathf.Pi * 0.5f * k / 5f; c.Beam(o + V(0, 1.6f, 0), o + V(Mathf.Cos(a) * 1.5f, 0.02f, Mathf.Sin(a) * 1.5f), 0.006f, 0.004f, 3, false); }
        for (int r = 1; r <= 3; r++) for (int k = 0; k < 5; k++)
        {
            float a0 = Mathf.Pi * 0.5f * k / 5f, a1 = Mathf.Pi * 0.5f * (k + 1) / 5f, t = r / 4f;
            c.Beam(o + V(Mathf.Cos(a0) * 1.5f * t, 1.6f * (1 - t), Mathf.Sin(a0) * 1.5f * t), o + V(Mathf.Cos(a1) * 1.5f * t, 1.6f * (1 - t), Mathf.Sin(a1) * 1.5f * t), 0.004f, 0.004f, 3, false);
        }
    }

    private static void SteppingStones(PropBuilder b)
    {
        var r = b.M("rock");
        for (int k = 0; k < 3; k++) r.Rock(V(b.Range(-0.5f, 0.5f, k), -0.02f, -0.6f + k * 0.6f), V(0.34f, 0.16f, 0.3f) * b.Range(0.9f, 1.2f, 9 + k), b.Seed + (uint)k, 0.2f);
    }

    private static void CaveMouth(PropBuilder b)
    {
        var r = b.M("rock");
        foreach (int sg in new[] { -1, 1 }) { r.Rock(V(sg * 0.95f, 1.0f, 0), V(0.5f, 1.5f, 0.6f), b.Seed + (uint)(sg + 2), 0.3f, 8, 10); }
        r.Rock(V(0, 2.5f, 0), V(1.5f, 0.6f, 0.7f), b.Seed + 9, 0.3f, 8, 12, false);
        b.M("coal").Box(V(0, 1.1f, -0.2f), V(1.3f, 2.2f, 0.05f));
    }

    private static void Obelisk(PropBuilder b)
    {
        bool standing = b.Is("standing"); bool idol = b.Is("idol");
        var s = b.M(standing ? "menhir" : "stone_dark");
        if (standing)
        {
            float h = b.Range(2.2f, 3.2f, 1);
            s.Push(new Transform3D(Basis.FromEuler(V(b.Range(-0.08f, 0.08f, 2), b.R(3) * 6f, b.Range(-0.08f, 0.08f, 4))), Vector3.Zero));
// widest a little above the ground and sunk in it: a slab somebody set up, not an egg on its tip
            float w = b.Range(0.46f, 0.62f, 5), d = b.Range(0.25f, 0.34f, 6);
            s.Rock(V(0, h * 0.26f, 0), V(w, h * 0.74f, d), b.Seed, 0.2f, 9, 9);
            s.Pop();
            // packed round the foot with what was at hand
            for (int k = 0; k < 5; k++)
            {
                float a = Mathf.Tau * (k + 0.6f * b.R(20 + k)) / 5f, size = b.Range(0.1f, 0.2f, 30 + k);
                s.Rock(V(Mathf.Cos(a) * (w + 0.04f), size * 0.25f, Mathf.Sin(a) * (d + 0.16f)), V(size, size * 0.7f, size * 0.85f), b.Seed + 40u + (uint)k, 0.3f, 5, 6);
            }
            b.M("glow:#8fd0ff:1.6").Box(V(0, 1.3f, 0.0f), V(0.02f, 0.02f, 0.02f));
            return;
        }
        if (idol)
        {
            s.Box(V(0, 0.15f, 0), V(0.8f, 0.3f, 0.8f), 0.04f); s.Cylinder(V(0, 0.3f, 0), 0.26f, 0.2f, 0.7f, 8);
            s.Sphere(V(0, 1.2f, 0), V(0.24f, 0.28f, 0.24f), 7, 10);
            foreach (int sg in new[] { -1, 1 }) { b.M("glow:#ff4a2a:3").Sphere(V(sg * 0.09f, 1.25f, 0.2f), V(0.035f, 0.035f, 0.03f), 4, 6); s.Cylinder(V(sg * 0.15f, 1.4f, 0), 0.05f, 0f, 0.3f, 5); }
            b.M("gold").Cylinder(V(0, 0.3f, 0.36f), 0.14f, 0.18f, 0.08f, 8, true, false);
            return;
        }
        s.Box(V(0, 0.15f, 0), V(0.95f, 0.3f, 0.95f), 0.04f);
        s.Cylinder(V(0, 0.3f, 0), 0.4f, 0.22f, 2.6f, 4, false, false); s.Cylinder(V(0, 2.9f, 0), 0.22f, 0f, 0.35f, 4, false, false);
        var g = b.M("glow:#8fd0ff:2.5"); for (int k = 0; k < 4; k++) g.Box(V(0, 0.9f + k * 0.4f, 0.27f - k * 0.018f), V(0.12f, 0.16f, 0.02f));
    }

    private static void LavaVent(PropBuilder b)
    {
        var r = b.M("rock_dark" == "" ? "rock" : "coal");
        for (int k = 0; k < 8; k++) { float a = Mathf.Tau * k / 8; r.Rock(V(Mathf.Cos(a) * 0.6f, 0.08f, Mathf.Sin(a) * 0.6f), V(0.26f, 0.2f, 0.22f) * b.Range(0.8f, 1.3f, k), b.Seed + (uint)k); }
        b.M("glow:#ff4a10:6").Disc(V(0, 0.07f, 0), 0.52f, 10, Vector3.Up);
        b.Fire(V(0, 0.15f, 0), 1.3f);
    }

    // ------------------------------------------------------------------ work, kitchen, dungeon devices

    private static void Spit(PropBuilder b)
    {
        Campfire(b);
        var i = b.M("iron_dark");
        foreach (int sg in new[] { -1, 1 }) { i.Beam(V(sg * 0.8f, 0, -0.12f), V(sg * 0.8f, 1.0f, 0), 0.025f, 0.02f, 5); i.Beam(V(sg * 0.8f, 0, 0.12f), V(sg * 0.8f, 1.0f, 0), 0.025f, 0.02f, 5); }
        i.Beam(V(-0.95f, 0.98f, 0), V(0.95f, 0.98f, 0), 0.015f, 0.015f, 5);
        b.M("tint:fur:#8a4a2a").Sphere(V(0, 0.98f, 0), V(0.34f, 0.14f, 0.16f), 5, 9);
    }

    private static void Forge(PropBuilder b)
    {
        bool oven = b.Is("oven");
        var s = b.M(oven ? "brick" : "stone"); float w = oven ? 1.5f : Mathf.Max(b.W - 0.6f, 2.2f);
        s.Box(V(0, 0.5f, -0.3f), V(w, 1.0f, 1.1f), 0.04f);
        if (oven)
        {
            s.Sphere(V(0, 1.0f, -0.3f), V(0.72f, 0.7f, 0.55f), 7, 12); s.Box(V(0, 2.0f, -0.6f), V(0.4f, 1.4f, 0.4f), 0.03f);
            b.M("coal").Box(V(0, 1.2f, 0.24f), V(0.6f, 0.4f, 0.05f), 0.02f); b.M("glow:#ff5a14:3").Box(V(0, 1.12f, 0.25f), V(0.44f, 0.16f, 0.05f), 0.02f);
            b.Fire(V(0, 1.2f, 0.3f), 0.6f);
            return;
        }
        s.Box(V(0, 1.08f, -0.3f), V(w - 0.3f, 0.16f, 0.9f), 0.03f);
        b.M("coal").Box(V(-w * 0.15f, 1.17f, -0.3f), V(w * 0.5f, 0.06f, 0.7f), 0.02f); b.M("glow:#ff5a14:4").Sphere(V(-w * 0.15f, 1.2f, -0.3f), V(w * 0.2f, 0.05f, 0.25f), 4, 8);
        s.Box(V(-w * 0.15f, 2.3f, -0.62f), V(w * 0.55f, 1.3f, 0.36f), 0.04f);
        s.Push(new Transform3D(Basis.Identity, V(-w * 0.15f, 1.7f, -0.3f))); s.Prism(Vector3.Zero, 1.0f, 0.5f, w * 0.55f); s.Pop();
        // bellows
        b.M("leather").Sphere(V(w * 0.36f, 1.3f, -0.3f), V(0.3f, 0.16f, 0.4f), 5, 9); b.M("wood_dark").Box(V(w * 0.36f, 1.47f, -0.3f), V(0.5f, 0.04f, 0.7f), 0.01f);
        b.Fire(V(-w * 0.15f, 1.25f, -0.3f), 1.0f);
    }

    /// <summary>A cast-iron galley stove on a brick pad, back to the wall at -Z, with a flue going up.</summary>
    private static void Stove(PropBuilder b)
    {
        var br = b.M("brick"); var i = b.M("iron_dark"); var ir = b.M("iron");
        br.Box(V(0, 0.06f, -0.2f), V(1.7f, 0.12f, 1.5f), 0.02f);
        b.M("iron").Box(V(0, 0.75f, -0.95f), V(1.5f, 1.3f, 0.04f), 0.01f);                   // heat shield on the bulkhead
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) i.Box(V(sx * 0.48f, 0.22f, -0.3f + sz * 0.3f), V(0.08f, 0.2f, 0.08f));
        i.Box(V(0, 0.72f, -0.3f), V(1.2f, 0.8f, 0.8f), 0.05f);                               // body
        ir.Box(V(0, 1.14f, -0.3f), V(1.3f, 0.06f, 0.9f), 0.02f);                             // hob
        ir.Box(V(0, 0.32f, -0.3f), V(1.26f, 0.05f, 0.86f), 0.015f);
        foreach (int sx in new[] { -1, 1 }) ir.Cylinder(V(sx * 0.3f, 1.17f, -0.25f), 0.17f, 0.17f, 0.015f, 12);
        i.Box(V(-0.22f, 0.72f, 0.11f), V(0.5f, 0.42f, 0.03f), 0.02f);                        // fire door
        b.M("glow:#ff6a1c:3.2").Box(V(-0.22f, 0.7f, 0.125f), V(0.34f, 0.2f, 0.02f), 0.01f);  // grate glow
        ir.Box(V(0.32f, 0.72f, 0.11f), V(0.36f, 0.42f, 0.03f), 0.02f);                       // oven door
        i.Cylinder(V(0.34f, 1.14f, -0.52f), 0.11f, 0.11f, 1.9f, 10, false, false);           // flue
        i.Cylinder(V(0.34f, 1.6f, -0.52f), 0.125f, 0.125f, 0.05f, 10);
        var pot = b.M("iron");
        pot.Cylinder(V(-0.3f, 1.18f, -0.25f), 0.17f, 0.2f, 0.2f, 10, false, false); b.M("coal").Disc(V(-0.3f, 1.33f, -0.25f), 0.18f, 10, Vector3.Up);
        b.M("bark").Beam(V(0.62f, 0.2f, 0.35f), V(0.2f, 0.2f, 0.42f), 0.07f, 0.07f, 6); b.M("bark").Beam(V(0.6f, 0.2f, 0.2f), V(0.22f, 0.33f, 0.3f), 0.06f, 0.06f, 6);
        b.Fire(V(-0.22f, 0.5f, 0.5f), 0.5f, "glow");
    }

    /// <summary>A timber post holding the deck above: square stanchion, knees to the beam, a rope coil on a peg.</summary>
    private static void Stanchion(PropBuilder b)
    {
        var w = b.M("wood_dark"); float h = b.Theme?.Wall.Height ?? 2.8f;
        w.Box(V(0, 0.09f, 0), V(0.5f, 0.18f, 0.5f), 0.03f);
        w.Box(V(0, h * 0.5f, 0), V(0.3f, h, 0.3f), 0.03f);
        w.Tint = Sh(0.85f); w.Box(V(0, h - 0.11f, 0), V(1.8f, 0.22f, 0.3f), 0.02f); w.Tint = Colors.White;        // a stub of deck beam
        foreach (int sg in new[] { -1, 1 }) w.Beam(V(sg * 0.15f, h - 0.85f, 0), V(sg * 0.75f, h - 0.2f, 0), 0.07f, 0.07f, 4);
        var i = b.M("iron_dark"); i.Box(V(0, 0.2f, 0), V(0.34f, 0.05f, 0.34f)); i.Box(V(0, h - 0.95f, 0), V(0.34f, 0.05f, 0.34f));
        if (b.R(3) < 0.6f)
        {
            var r = b.M("canvas"); float y = 1.35f;
            w.Beam(V(0, y + 0.12f, 0.15f), V(0, y + 0.16f, 0.3f), 0.02f, 0.02f, 5);
            for (int k = 0; k < 4; k++) { r.Push(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), V(0, y - 0.03f, 0.19f + k * 0.022f))); r.Cylinder(V(0, 0, 0), 0.15f, 0.15f, 0.022f, 10, false, false); r.Pop(); }
        }
    }

    /// <summary>A ship's lantern on a short chain from the deck head. Origin on the floor under it.</summary>
    private static void ShipLantern(PropBuilder b)
    {
        float top = (b.Theme?.Wall.Height ?? 2.8f) + 0.1f, y = top - 0.75f;
        var i = b.M("iron_dark");
        i.Beam(V(0, top, 0), V(0, y + 0.36f, 0), 0.012f, 0.012f, 4, false);
        i.Cylinder(V(0, y + 0.28f, 0), 0.15f, 0.04f, 0.09f, 6, false, true);
        i.Cylinder(V(0, y - 0.04f, 0), 0.12f, 0.12f, 0.03f, 6, true, true);
        for (int k = 0; k < 4; k++) { float a = Mathf.Tau * k / 4 + 0.4f; i.Beam(V(Mathf.Cos(a) * 0.11f, y - 0.02f, Mathf.Sin(a) * 0.11f), V(Mathf.Cos(a) * 0.11f, y + 0.28f, Mathf.Sin(a) * 0.11f), 0.01f, 0.01f, 4, false); }
        b.M("glow:#ffb65c:2.8").Cylinder(V(0, y, 0), 0.085f, 0.085f, 0.26f, 6, false, false);
        b.Fire(V(0, y + 0.1f, 0), 0.25f, "glow");
    }

    private static void Lever(PropBuilder b)
    {
        var s = b.M("stone"); var i = b.M("iron");
        if (b.Is("winch"))
        {
            var w = b.M("wood_dark"); foreach (int sg in new[] { -1, 1 }) w.Box(V(sg * 0.45f, 0.5f, 0), V(0.12f, 1.0f, 0.5f), 0.02f);
            w.Beam(V(-0.5f, 0.75f, 0), V(0.5f, 0.75f, 0), 0.14f, 0.14f, 10); b.M("canvas").Beam(V(-0.3f, 0.75f, 0), V(0.3f, 0.75f, 0), 0.165f, 0.165f, 10, false);
            i.Beam(V(0.5f, 0.75f, 0), V(0.72f, 0.75f, 0), 0.025f, 0.025f, 5); i.Beam(V(0.72f, 0.75f, 0), V(0.72f, 1.05f, 0.1f), 0.025f, 0.025f, 5);
            return;
        }
        s.Box(V(0, 0.09f, 0), V(0.56f, 0.18f, 0.4f), 0.03f); i.Box(V(0, 0.2f, 0), V(0.1f, 0.08f, 0.3f));
        bool on = b.StateOf("pulled") == "true" || b.StateOf("on") == "true";
        var tip = V(0, 0.92f, on ? 0.38f : -0.38f);
        i.Beam(V(0, 0.2f, 0), tip, 0.03f, 0.025f, 6); b.M("tint:wood:#7a2a22").Sphere(tip, V(0.075f, 0.075f, 0.075f), 5, 8);
    }

    private static void Chains(PropBuilder b)
    {
        // Wall mounted: manacles hanging from a ring.
        var i = b.M("iron_dark");
        foreach (int sg in new[] { -1, 1 })
        {
            i.Cylinder(V(sg * 0.35f, 2.0f, 0.02f), 0.07f, 0.07f, 0.03f, 8, false, false);
            for (int k = 0; k < 8; k++) i.Box(V(sg * 0.35f + (k % 2) * 0.012f, 1.9f - k * 0.1f, 0.06f), V(0.035f, 0.09f, 0.035f), 0.008f);
            i.Cylinder(V(sg * 0.35f, 1.02f, 0.06f), 0.075f, 0.075f, 0.06f, 8, false, false);
        }
    }

    private static void Torture(PropBuilder b)
    {
        if (b.Is("maiden"))
        {
            var i = b.M("iron_dark"); i.Cylinder(V(0, 0, 0), 0.42f, 0.36f, 1.7f, 10); i.Sphere(V(0, 1.85f, 0), V(0.3f, 0.3f, 0.3f), 6, 10);
            i.Tint = Sh(1.4f); foreach (float y in new[] { 0.3f, 0.9f, 1.5f }) i.Cylinder(V(0, y, 0), 0.43f, 0.43f, 0.06f, 10, false, false);
            b.M("coal").Box(V(0, 0.9f, 0.41f), V(0.02f, 1.6f, 0.02f));
            return;
        }
        var w = b.M("wood_dark"); float len = 2.6f;
        w.Box(V(0, 0.75f, 0), V(0.95f, 0.08f, len), 0.015f);
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) w.Box(V(sx * 0.4f, 0.37f, sz * (len * 0.5f - 0.15f)), V(0.1f, 0.74f, 0.1f));
        foreach (int sz in new[] { -1, 1 }) { w.Beam(V(-0.55f, 0.85f, sz * (len * 0.5f - 0.1f)), V(0.55f, 0.85f, sz * (len * 0.5f - 0.1f)), 0.09f, 0.09f, 8); b.M("canvas").Beam(V(-0.25f, 0.85f, sz * (len * 0.5f - 0.1f)), V(0.25f, 0.85f, sz * (len * 0.5f - 0.1f)), 0.105f, 0.105f, 8, false); }
        b.M("iron_dark").Beam(V(0.55f, 0.85f, len * 0.5f - 0.1f), V(0.8f, 1.15f, len * 0.5f - 0.1f), 0.02f, 0.02f, 5);
    }

    private static void Target(PropBuilder b)
    {
        var w = b.M("wood_old");
        if (b.Is("grindstone"))
        {
            foreach (int sg in new[] { -1, 1 }) { w.Box(V(sg * 0.25f, 0.4f, 0), V(0.08f, 0.8f, 0.6f), 0.015f); }
            var s = b.M("stone_smooth"); s.Push(new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), V(0.09f, 0.8f, 0))); s.Cylinder(Vector3.Zero, 0.38f, 0.38f, 0.18f, 14, true, true); s.Pop();
            return;
        }
        foreach (int sg in new[] { -1, 1 }) w.Beam(V(sg * 0.4f, 0, -0.3f), V(0, 1.6f, 0), 0.04f, 0.04f, 5); w.Beam(V(0, 0, 0.45f), V(0, 1.6f, 0), 0.04f, 0.04f, 5);
        var s2 = b.M("straw"); s2.Push(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2 - 0.15f), V(0, 1.15f, 0.12f))); s2.Cylinder(Vector3.Zero, 0.55f, 0.55f, 0.14f, 16, true, true);
        var r = b.M("cloth_red"); r.Push(s2.Xf); r.Cylinder(V(0, 0.142f, 0), 0.36f, 0.36f, 0.004f, 14); r.Pop();
        var c = b.M("canvas"); c.Push(s2.Xf); c.Cylinder(V(0, 0.147f, 0), 0.22f, 0.22f, 0.004f, 12); c.Pop();
        r.Push(s2.Xf); r.Cylinder(V(0, 0.152f, 0), 0.09f, 0.09f, 0.004f, 10); r.Pop();
        s2.Pop();
    }

    private static void Grate(PropBuilder b)
    {
        var i = b.M("iron_dark");
        if (b.Is("pipe"))
        {
            var s = b.M("stone"); s.Push(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), V(0, 0.75f, -0.05f)));
            s.Cylinder(Vector3.Zero, 0.6f, 0.6f, 0.4f, 12, false, false); s.Cylinder(Vector3.Zero, 0.46f, 0.46f, 0.4f, 12, false, false); s.Pop();
            b.M("coal").Push(new Transform3D(new Basis(Vector3.Right, Mathf.Pi / 2), V(0, 0.75f, 0.0f))); b.M("coal").Disc(V(0, 0.02f, 0), 0.47f, 12, Vector3.Up); b.M("coal").Pop();
            for (float x = -0.3f; x <= 0.31f; x += 0.2f) i.Box(V(x, 0.75f, 0.33f), V(0.035f, 0.9f, 0.035f));
            b.M("glass:#4a6a4a").Box(V(0, 0.02f, 0.9f), V(0.5f, 0.015f, 1.2f));
            return;
        }
        b.M("coal").Box(V(0, 0.012f, 0), V(1.1f, 0.02f, 1.1f));
        i.Box(V(0, 0.03f, 0.57f), V(1.24f, 0.05f, 0.08f)); i.Box(V(0, 0.03f, -0.57f), V(1.24f, 0.05f, 0.08f)); i.Box(V(0.57f, 0.03f, 0), V(0.08f, 0.05f, 1.2f)); i.Box(V(-0.57f, 0.03f, 0), V(0.08f, 0.05f, 1.2f));
        for (float x = -0.4f; x <= 0.41f; x += 0.16f) i.Box(V(x, 0.03f, 0), V(0.04f, 0.04f, 1.1f));
    }

    private static void SupportBeam(PropBuilder b)
    {
        var w = b.M("wood_old");
        foreach (int sg in new[] { -1, 1 }) { w.Box(V(sg * 0.85f, 1.45f, 0), V(0.2f, 2.9f, 0.2f), 0.02f); w.Beam(V(sg * 0.85f, 2.2f, 0), V(sg * 0.35f, 2.85f, 0), 0.06f, 0.06f, 5); }
        w.Box(V(0, 3.0f, 0), V(2.1f, 0.22f, 0.24f), 0.02f);
    }

    private static void MineCart(PropBuilder b)
    {
        var i = b.M("rust"); var d = b.M("iron_dark");
        i.Box(V(0, 0.62f, 0), V(0.95f, 0.6f, 1.35f), 0.03f); b.M("coal").Box(V(0, 0.9f, 0), V(0.85f, 0.06f, 1.25f));
        for (int k = 0; k < 5; k++) b.M("rock").Rock(V(b.Range(-0.3f, 0.3f, k), 0.95f, b.Range(-0.45f, 0.45f, 9 + k)), V(0.16f, 0.12f, 0.15f), b.Seed + (uint)k);
        foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) { d.Push(new Transform3D(new Basis(Vector3.Back, Mathf.Pi / 2), V(sx * 0.5f, 0.2f, sz * 0.42f))); d.Cylinder(V(0, -0.03f, 0), 0.2f, 0.2f, 0.06f, 10, true, true); d.Pop(); }
        foreach (int sx in new[] { -1, 1 }) d.Box(V(sx * 0.42f, 0.03f, 0), V(0.06f, 0.06f, 2.0f));
        for (float z = -0.8f; z <= 0.81f; z += 0.4f) b.M("wood_old").Box(V(0, 0.015f, z), V(1.2f, 0.04f, 0.14f));
    }

    private static void Globe(PropBuilder b)
    {
        var w = b.M("wood_dark"); var g = b.M("gold");
        if (b.Is("telescope"))
        {
            for (int k = 0; k < 3; k++) { float a = Mathf.Tau * k / 3; w.Beam(V(Mathf.Cos(a) * 0.45f, 0, Mathf.Sin(a) * 0.45f), V(0, 1.25f, 0), 0.03f, 0.025f, 5); }
            g.Beam(V(0, 1.2f, -0.45f), V(0, 1.75f, 0.5f), 0.07f, 0.05f, 8); g.Beam(V(0, 1.75f, 0.5f), V(0, 1.86f, 0.7f), 0.055f, 0.055f, 8);
            return;
        }
        w.Cylinder(V(0, 0, 0), 0.3f, 0.24f, 0.06f, 10); w.Cylinder(V(0, 0.06f, 0), 0.04f, 0.03f, 0.7f, 6);
        b.M("tint:fabric:#4a7a9a").Sphere(V(0, 1.1f, 0), V(0.34f, 0.34f, 0.34f), 9, 14);
        g.Push(new Transform3D(Basis.FromEuler(V(0, 0, 0.4f)), V(0, 1.1f, 0))); g.Cylinder(V(0, -0.012f, 0), 0.37f, 0.37f, 0.024f, 16, false, false); g.Pop();
    }

    private static void Trap(PropBuilder b)
    {
        string a = b.Arg ?? "plate";
        if (a == "spikes") { b.M("coal").Box(V(0, 0.01f, 0), V(1.5f, 0.02f, 1.5f)); var i = b.M("iron"); for (int x = 0; x < 4; x++) for (int z = 0; z < 4; z++) i.Cylinder(V(-0.54f + x * 0.36f, 0.02f, -0.54f + z * 0.36f), 0.045f, 0f, 0.45f, 5, false, false); }
        else if (a == "pit") { b.M("coal").Box(V(0, 0.012f, 0), V(1.7f, 0.02f, 1.7f)); var s = b.M("stone"); foreach (int sg in new[] { -1, 1 }) { s.Box(V(sg * 0.88f, 0.03f, 0), V(0.1f, 0.06f, 1.86f)); s.Box(V(0, 0.03f, sg * 0.88f), V(1.86f, 0.06f, 0.1f)); } }
        else if (a == "wire") { var i = b.M("iron_dark"); foreach (int sg in new[] { -1, 1 }) i.Box(V(sg * 0.95f, 0.1f, 0), V(0.04f, 0.2f, 0.04f)); b.M("tint:plaster:#c8c8c0").Beam(V(-0.95f, 0.16f, 0), V(0.95f, 0.16f, 0), 0.005f, 0.005f, 3); }
        else { var s = b.M("stone_smooth"); s.Box(V(0, 0.015f, 0), V(1.3f, 0.03f, 1.3f), 0.01f); s.Tint = Sh(0.8f); s.Box(V(0, 0.03f, 0), V(0.9f, 0.02f, 0.9f), 0.008f); }
    }

    private static void Decal(PropBuilder b)
    {
        // Flat stains: puddle, blood.
        if (b.Is("blood")) { var m = b.M("tint:fabric:#4a0c0a"); m.Disc(V(0, 0.012f, 0), 0.5f, 11, Vector3.Up); m.Disc(V(0.45f, 0.012f, 0.3f), 0.18f, 8, Vector3.Up); m.Disc(V(-0.3f, 0.012f, 0.5f), 0.1f, 7, Vector3.Up); }
        else { var m = b.M("glass:#3a5a66"); m.Disc(V(0, 0.012f, 0), 0.7f, 12, Vector3.Up); m.Disc(V(0.5f, 0.012f, 0.35f), 0.32f, 9, Vector3.Up); }
    }
}
