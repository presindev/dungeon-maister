using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DmGame.Actors;

/// <summary>An assembled humanoid: one Skeleton3D carrying body, outfit parts, hair, add-ons and held items.</summary>
public sealed class CharacterRig
{
    public required Node3D Root { get; init; }
    public required Skeleton3D Skeleton { get; init; }
    public required ActorLook Look { get; init; }
    public BoneAttachment3D? HandR, HandL;
    public Node3D? MainItem, OffItem;
    public string MainId = "", OffId = "";
    /// <summary>How each item sits in the hand, kept while it hangs at the belt or on the back.</summary>
    public Transform3D MainGrip, OffGrip;
    public bool Stowed;
    /// <summary>Unscaled height of the crown of the head above the feet (metres, rest pose).</summary>
    public float RestHeight = 1.82f;
    public float HeadHeight => RestHeight * Look.Scale * Mathf.Lerp(1f, Look.Head, 0.12f) * Look.TorsoHeight;

    public int Bone(string name) => Skeleton.FindBone(name);

    public MeshInstance3D AddSkinned(SkinnedCloth.Piece piece, Material mat, string name)
    {
        var mi = new MeshInstance3D { Mesh = piece.Mesh, Skin = piece.Skin, Name = name, MaterialOverride = mat };
        Skeleton.AddChild(mi);
        mi.Skeleton = new NodePath("..");
        return mi;
    }
}

/// <summary>
/// Builds humanoids from <see cref="ActorLook"/> data: Quaternius base body + modular outfit parts + rigged hair
/// on one shared skeleton, recoloured through the character surface shader, reproportioned with bone scales.
/// </summary>
public static class CharacterFactory
{
    public const string Kit = "res://assets/kits/characters/quaternius_universal/";
    static readonly Dictionary<string, PackedScene?> Scenes = new();
    static readonly Dictionary<string, ArrayMesh> RegionMeshes = new();

    // body regions (vertex colour id) used to hide skin under clothing
    public const int RHead = 0, RTorso = 1, RUpperArm = 2, RForearm = 3, RHand = 4, RThigh = 5, RCalf = 6, RFoot = 7, RNeck = 8, RHips = 9;

    static PackedScene? Scene(string path)
    {
        if (Scenes.TryGetValue(path, out var s)) return s;
        s = ResourceLoader.Exists(path) ? GD.Load<PackedScene>(path) : null;
        if (s == null) GD.PushWarning($"CharacterFactory: missing {path}");
        Scenes[path] = s;
        return s;
    }

    static string PartPath(BodyType body, string outfit, string part)
    {
        string sex = body == BodyType.Male ? "Male" : "Female";
        // upstream naming irregularities
        if (part == "Acc_Pauldron" && body == BodyType.Female) part = "Acc_Pauldrons";
        if (part == "Feet_Kneepads" && body == BodyType.Male) part = "Feet_KneePads";
        return $"{Kit}outfits/{sex}_{outfit}_{part}.gltf";
    }

    const float HipLine = 1.045f;

    static int RegionOfBone(string bone)
    {
        if (bone == "Head") return RHead;
        if (bone == "neck_01") return RNeck;
        if (bone.StartsWith("upperarm")) return RUpperArm;
        if (bone.StartsWith("lowerarm")) return RForearm;
        if (bone.StartsWith("hand") || bone.StartsWith("index") || bone.StartsWith("middle") || bone.StartsWith("ring") || bone.StartsWith("pinky") || bone.StartsWith("thumb")) return RHand;
        if (bone.StartsWith("thigh")) return RThigh;
        if (bone.StartsWith("calf")) return RCalf;
        if (bone.StartsWith("foot") || bone.StartsWith("ball")) return RFoot;
        return RTorso;
    }

    /// <summary>Copy of a body mesh whose vertex colour (red) carries the region id of the dominant bone.</summary>
    static ArrayMesh RegionMesh(MeshInstance3D mi, string key)
    {
        if (RegionMeshes.TryGetValue(key, out var cached)) return cached;
        var src = mi.Mesh;
        var arrays = src.SurfaceGetArrays(0);
        var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
        var weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
        int per = bones.Length / verts.Length;
        var colors = new Color[verts.Length];
        var skin = mi.Skin;
        for (int v = 0; v < verts.Length; v++)
        {
            var acc = new float[9];
            for (int k = 0; k < per; k++)
            {
                float w = weights[v * per + k];
                if (w <= 0) continue;
                acc[RegionOfBone(skin.GetBindName(bones[v * per + k]).ToString())] += w;
            }
            int best = 0;
            for (int r = 1; r < 9; r++) if (acc[r] > acc[best]) best = r;
            if (best == RTorso && verts[v].Y < HipLine) best = RHips;   // the painted briefs must not show through trousers
            // green is the distance inside the undershirt's outline (rest pose, 0.5 = its hem), so that the shader can
            // paint it with a clean edge whatever the triangles are
            var p = verts[v];
            float neckline = 1.375f + 0.42f * Mathf.Abs(p.X) + (p.Z < 0 ? 0.06f : 0f);
            float inside = Mathf.Min(Mathf.Min(neckline - p.Y, 0.2f - Mathf.Abs(p.X)), p.Y - 0.9f);
            colors[v] = new Color(best / 255f, Mathf.Clamp(0.5f + inside * 6f, 0f, 1f), 0, 1);
        }
        arrays[(int)Mesh.ArrayType.Color] = colors;
        for (int c = (int)Mesh.ArrayType.Custom0; c <= (int)Mesh.ArrayType.Custom3; c++) arrays[c] = default;
        var mesh = new ArrayMesh();
        var flags = (Mesh.ArrayFormat)0;
        if (per == 8) flags |= Mesh.ArrayFormat.FlagUse8BoneWeights;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, flags);
        mesh.SurfaceSetMaterial(0, src.SurfaceGetMaterial(0));
        RegionMeshes[key] = mesh;
        return mesh;
    }

    static readonly Dictionary<string, ArrayMesh> PressedHairs = new();

    /// <summary>Copy of a hair mesh flattened under a fur cap: whatever would stand out of the cap is drawn in beneath it.</summary>
    static ArrayMesh PressedHair(Mesh src, string key)
    {
        if (PressedHairs.TryGetValue(key, out var cached)) return cached;
        // the fur of the cap in MonsterParts ("fur_cap"), a little smaller; heights are those of the rest pose
        Vector3 centre = new(0, 1.5998f + 0.175f, -0.0294f), radii = new(0.1f, 0.055f, 0.11f);
        float brim = centre.Y - 0.045f;
        var mesh = new ArrayMesh();
        for (int s = 0; s < src.GetSurfaceCount(); s++)
        {
            var arrays = src.SurfaceGetArrays(s);
            var verts = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            int per = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array().Length / Math.Max(1, verts.Length);
            for (int v = 0; v < verts.Length; v++)
            {
                float under = Mathf.SmoothStep(brim - 0.02f, brim + 0.02f, verts[v].Y);
                if (under <= 0) continue;
                var d = (verts[v] - centre) / radii;
                if (d.Length() > 1f) verts[v] = verts[v].Lerp(centre + d.Normalized() * radii, under);
            }
            arrays[(int)Mesh.ArrayType.Vertex] = verts;
            for (int c = (int)Mesh.ArrayType.Custom0; c <= (int)Mesh.ArrayType.Custom3; c++) arrays[c] = default;
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, null, null, per == 8 ? Mesh.ArrayFormat.FlagUse8BoneWeights : 0);
            mesh.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        return PressedHairs[key] = mesh;
    }

    static ShaderMaterial OutfitMaterial(Material? src, string outfit, ActorLook look, bool armored)
    {
        string key = $"{outfit}|{look.Cloth.ToHtml()}|{look.Cloth2.ToHtml()}|{look.Leather.ToHtml()}|{look.Metal.ToHtml()}|{armored}|{look.Grime:0.00}";
        return CharMaterials.FromStandard(src, key, m =>
        {
            m.SetShaderParameter("tint_metal", look.Metal);
            m.SetShaderParameter("grime", look.Grime);
            m.SetShaderParameter("fuzz", 0.35f);
            if (armored)
            {
                m.SetShaderParameter("recolor_mode", 5);
                m.SetShaderParameter("ref_b", 0.16f);
                m.SetShaderParameter("fuzz", 0f);
            }
            else if (outfit == "Ranger")
            {
                m.SetShaderParameter("recolor_mode", 2);
                m.SetShaderParameter("key_hue", 0.30f);
                m.SetShaderParameter("key_width", 0.16f);
                m.SetShaderParameter("tint_a", look.Cloth);
                m.SetShaderParameter("tint_b", look.Leather);
                m.SetShaderParameter("ref_a", 0.16f);
                m.SetShaderParameter("ref_b", 0.085f);
            }
            else
            {
                m.SetShaderParameter("recolor_mode", 3);
                m.SetShaderParameter("tint_a", look.Cloth);
                m.SetShaderParameter("tint_b", look.Cloth2);
                m.SetShaderParameter("ref_a", 0.42f);
                m.SetShaderParameter("ref_b", 0.05f);
            }
        });
    }

    static ShaderMaterial GhostFor(ActorLook look) =>
        CharMaterials.GhostMaterial(look.Skin, look.EyeGlow.Lerp(new Color(0.35f, 0.25f, 0.7f), 0.5f), 0.72f, 2.2f, null, 0f, 0.004f);

    static MeshInstance3D? Adopt(Skeleton3D target, string path, Func<Material?, Material> material)
    {
        var scene = Scene(path);
        if (scene == null) return null;
        var inst = scene.Instantiate();
        var mi = inst.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().FirstOrDefault();
        if (mi == null) { inst.Free(); return null; }
        mi.GetParent().RemoveChild(mi);
        mi.Owner = null;
        target.AddChild(mi);
        mi.Skeleton = new NodePath("..");
        for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++) mi.SetSurfaceOverrideMaterial(s, material(mi.Mesh.SurfaceGetMaterial(s)));
        inst.Free();
        return mi;
    }

    /// <summary>Assembles a humanoid. The returned Root is unparented; the model faces +Z.</summary>
    public static CharacterRig Build(ActorLook look)
    {
        bool male = look.Body == BodyType.Male;
        bool ghost = look.Variant == LookVariant.Ghost;
        bool hollow = look.Variant == LookVariant.HollowArmor;
        string bodyPath = Kit + "body/" + (male ? "Superhero_Male_FullBody.gltf" : "Superhero_Female_FullBody.gltf");
        var root = Scene(bodyPath)!.Instantiate<Node3D>();
        root.Name = "Character";
        var sk = root.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().First();
        var rig = new CharacterRig { Root = root, Skeleton = sk, Look = look };
        int headTop = sk.FindBone("Head");
        rig.RestHeight = sk.GetBoneGlobalRest(headTop).Origin.Y + 0.215f;

        bool helmet = look.AddOns.Contains("helmet");
        bool sculptHead = look.AddOns.Contains("head_");
        bool bones = look.Variant == LookVariant.Skeleton;
        bool headCovered = look.Hood || helmet;

        // --- which skin regions are covered by clothing
        int hide = 0;
        if (look.Torso != "" && !(look.Torso == "Peasant" && !male)) hide |= 1 << RTorso; // the female peasant top has an open neckline
        if (look.Arms == "Ranger") hide |= (1 << RUpperArm) | (1 << RForearm);
        if (look.Arms == "Peasant") hide |= 1 << RUpperArm;
        if (look.Torso != "" && !(look.Torso == "Peasant" && !male)) hide |= 1 << RHips;
        if (look.Legs != "") hide |= (1 << RThigh) | (1 << RHips);
        if (look.Feet != "") hide |= (1 << RFoot) | (1 << RCalf);
        if (look.Torso == "Peasant" && look.Arms == "") hide |= 0; // sleeves end mid upper arm: keep skin
        if (look.HasAddOn("robe") && !ghost) hide |= (1 << RThigh) | (1 << RCalf);
        if (sculptHead) hide |= 1 << RHead;
        // modest default: the female peasant bodice gets a linen chemise painted over the skin it leaves bare
        int cover = look.Torso == "Peasant" && !male && !look.BareMidriff ? (1 << RTorso) | (1 << RHips) : 0;
        var chemise = new Color("d9d2bd").Lerp(look.Cloth, 0.18f);

        // --- body, eyes, brows
        foreach (var mi in sk.GetChildren().OfType<MeshInstance3D>().ToList())
        {
            string n = mi.Name.ToString();
            var src = mi.Mesh.SurfaceGetMaterial(0);
            if (n.StartsWith("Eyebrows"))
            {
                if (hollow || ghost || sculptHead || bones) { mi.Visible = false; continue; }
                mi.SetSurfaceOverrideMaterial(0, HairMaterial(src, look.HairColor.Darkened(0.25f)));
            }
            else if (n.StartsWith("Eyes"))
            {
                bool glow = look.EyeGlowEnergy > 0f;
                if (sculptHead || bones) { mi.Visible = false; continue; }
                if (ghost || hollow)
                    mi.SetSurfaceOverrideMaterial(0, CharMaterials.Flat(look.EyeGlow, 0.3f, 0f, 0f, look.EyeGlow, Mathf.Max(look.EyeGlowEnergy, 2f)));
                else
                    mi.SetSurfaceOverrideMaterial(0, CharMaterials.FromStandard(src, $"eye|{look.EyeGlow.ToHtml()}|{look.EyeGlowEnergy:0.0}", m =>
                    {
                        m.SetShaderParameter("roughness", 0.18f);
                        if (glow) { m.SetShaderParameter("emission_color", look.EyeGlow); m.SetShaderParameter("emission_energy", look.EyeGlowEnergy); }
                    }));
            }
            else
            {
                if (hollow || bones) { mi.Visible = false; continue; }
                if (ghost) { mi.SetSurfaceOverrideMaterial(0, GhostFor(look)); continue; }
                mi.Mesh = RegionMesh(mi, male ? "male" : "female");
                int h = hide;
                mi.SetSurfaceOverrideMaterial(0, CharMaterials.FromStandard(src, $"skin|{look.Skin.ToHtml()}|{look.Grime:0.00}|{h}|{cover}|{chemise.ToHtml()}", m =>
                {
                    m.SetShaderParameter("recolor_mode", 1);
                    m.SetShaderParameter("tint_a", look.Skin);
                    m.SetShaderParameter("sss", 0.28f);
                    m.SetShaderParameter("roughness_scale", 0.92f);
                    m.SetShaderParameter("grime", look.Grime * 0.5f);
                    m.SetShaderParameter("use_regions", true);
                    m.SetShaderParameter("hide_mask", h);
                    m.SetShaderParameter("cover_mask", cover);
                    m.SetShaderParameter("cover_color", chemise);
                }));
            }
        }

        // --- outfit parts
        void Part(string outfit, string part, string slot)
        {
            if (outfit == "") return;
            Adopt(sk, PartPath(look.Body, outfit, part), src => ghost ? GhostFor(look) : OutfitMaterial(src, outfit, look, look.IsArmored(slot)));
        }
        Part(look.Torso, "Body", "torso");
        Part(look.Arms, "Arms", "arms");
        if (!look.HasAddOn("robe") || ghost) Part(look.Legs, "Legs", "legs");   // a robe to the floor hides them, and thick thighs would come through it
        Part(look.Feet, look.Feet == "Ranger" ? "Feet_Boots" : "Feet", "feet");
        if (look.Hood) Part("Ranger", "Head_Hood", "hood");
        if (look.Pauldrons) Part("Ranger", "Acc_Pauldron", "torso");
        if (look.Bracers) Part("Ranger", "Arms_Bracer", "arms");
        if (look.Belts) Part("Ranger", "Body_Belts", "belts");
        if (look.Kneepads) Part("Ranger", "Feet_Kneepads", "feet");

        // --- hair
        if (!ghost && !hollow && !sculptHead && !bones)
        {
            if (look.Hair != "" && !headCovered)
            {
                var hair = Adopt(sk, $"{Kit}body/Hair_{look.Hair}.gltf", src => HairMaterial(src, look.HairColor));
                if (hair != null && (look.HasAddOn("fur_cap") || look.HasAddOn("fur_hat"))) hair.Mesh = PressedHair(hair.Mesh, look.Hair);
            }
            if (look.Beard)
                Adopt(sk, $"{Kit}body/Hair_Beard.gltf", src => HairMaterial(src, look.HairColor));
        }

        // --- proportions
        ApplyProportions(sk, look);
        root.Scale = Vector3.One * look.Scale;

        // --- add-ons
        foreach (var id in look.AddOns.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            AddOns.Build(id, rig);
        if (ghost)
            CharMaterials.ForEachMesh(root, mi => { if (mi.MaterialOverride != null && !mi.Name.ToString().StartsWith("Eyes")) mi.MaterialOverride = GhostFor(look); });

        // --- carriage (hunch, forward head) layered after animation
        if (look.Hunch != 0f || look.HeadForward != 0f)
        {
            var posture = new PostureModifier { Name = "Posture" };
            sk.AddChild(posture);
            posture.Setup(sk, ("spine_01", look.Hunch * 0.3f), ("spine_02", look.Hunch * 0.35f), ("spine_03", look.Hunch * 0.35f),
                ("neck_01", look.HeadForward), ("Head", -(look.Hunch * 0.85f + look.HeadForward * 0.9f)),
                ("clavicle_l", -look.Hunch * 0.25f), ("clavicle_r", -look.Hunch * 0.25f));
        }

        // --- hands
        rig.HandR = AddOns.Attach(sk, "hand_r", "HandR");
        rig.HandL = AddOns.Attach(sk, "hand_l", "HandL");
        Equip(rig, look.MainHand, look.OffHand);

        CharMaterials.ForEachMesh(root, mi => { mi.ExtraCullMargin = 0.6f; });
        return rig;
    }

    static ShaderMaterial HairMaterial(Material? src, Color c) =>
        CharMaterials.FromStandard(src, "hair|" + c.ToHtml(), m =>
        {
            m.SetShaderParameter("recolor_mode", 4);
            m.SetShaderParameter("tint_a", c);
            m.SetShaderParameter("ref_a", 0.06f);
            m.SetShaderParameter("fuzz", 0.6f);
            m.SetShaderParameter("roughness_scale", 0.85f);
        });

    static void ApplyProportions(Skeleton3D sk, ActorLook l)
    {
        void S(string bone, Vector3 s) { int i = sk.FindBone(bone); if (i >= 0) sk.SetBonePoseScale(i, s); }
        var torso = new Vector3(l.TorsoWidth, l.TorsoHeight, l.TorsoDepth);
        S("spine_01", torso);
        float tAvg = (torso.X + torso.Y + torso.Z) / 3f;
        // head hangs off the (scaled) spine: compensate so Head is relative to overall scale
        S("Head", new Vector3(l.Head / torso.X, l.Head / torso.Y, l.Head / torso.Z));
        foreach (var side in new[] { "_l", "_r" })
        {
            S("upperarm" + side, new Vector3(l.LimbThickness / tAvg, l.ArmLength / tAvg, l.LimbThickness / tAvg));
            S("hand" + side, Vector3.One * l.HandSize / Mathf.Max(0.5f, l.LimbThickness));
            // legs are not thickened: a non-uniform thigh scale shears the bent calf and pushes feet through the floor
        }
    }

    // Hand frame of the rig at rest: Y points along the fingers, Z towards the thumb (forward in the T-pose),
    // X is up for the right hand and down for the left.
    static Transform3D WeaponGrip(bool right)
    {
        // item X (wide) → hand Y, item Y (blade) → hand Z, item Z (thin) → hand X
        var basis = new Basis(new Vector3(0, 1, 0), new Vector3(0, 0, 1), new Vector3(1, 0, 0));
        return new Transform3D(basis, new Vector3(right ? -0.032f : 0.032f, 0.085f, 0.01f));
    }

    static Transform3D ShieldGrip(bool right)
    {
        // face (item Z) points out of the back of the hand, top (item Y) towards the thumb
        float outSign = right ? 1f : -1f;
        var basis = new Basis(new Vector3(0, -outSign, 0), new Vector3(0, 0, 1), new Vector3(outSign, 0, 0));
        return new Transform3D(basis, new Vector3(outSign * 0.07f, -0.02f, 0.0f));
    }

    /// <summary>Swaps held items at runtime (ids from <see cref="ItemCatalog"/>; "" empties the hand).</summary>
    public static void Equip(CharacterRig rig, string mainHand, string offHand)
    {
        rig.MainItem?.QueueFree(); rig.OffItem?.QueueFree();
        rig.MainItem = rig.OffItem = null;
        (rig.MainId, rig.OffId) = (mainHand, offHand);
        bool stowed = rig.Stowed;
        rig.Stowed = false;
        float inv = 1f / Mathf.Max(0.3f, rig.Look.HandSize / Mathf.Max(0.5f, rig.Look.LimbThickness));
        void Put(string id, bool right)
        {
            var def = ItemCatalog.Find(id);
            var node = ItemCatalog.Instantiate(id);
            if (def == null || node == null) return;
            var hand = right ? rig.HandR! : rig.HandL!;
            var grip = def.Kind == ItemKind.Shield ? ShieldGrip(right) : WeaponGrip(right);
            // keep items at world scale regardless of creature proportions (a goblin's dagger is still a dagger)
            float keep = Mathf.Lerp(1f, 1f / rig.Look.Scale, 0.3f);
            node.Transform = new Transform3D(grip.Basis.Scaled(Vector3.One * keep * inv), grip.Origin);
            hand.AddChild(node);
            if (rig.Look.Variant == LookVariant.Ghost)
                CharMaterials.ForEachMesh(node, mi => mi.MaterialOverride = GhostFor(rig.Look));
            if (right) (rig.MainItem, rig.MainGrip) = (node, node.Transform); else (rig.OffItem, rig.OffGrip) = (node, node.Transform);
        }
        Put(mainHand, true);
        Put(offHand, false);
        if (stowed) Stow(rig, true);
    }

    /// <summary>
    /// Puts weapons away or takes them in hand again: a blade hangs at the left hip, a second one at the right, a shield, a bow and
    /// anything two-handed on the back. Staves, spears and tools stay in the hand: people walk and work with them.
    /// </summary>
    public static void Stow(CharacterRig rig, bool away)
    {
        if (rig.Stowed == away || rig.HandR is null || rig.HandL is null) return;
        rig.Stowed = away;
        var sk = rig.Skeleton;
        bool cape = rig.Look.AddOns.Contains("cape");
        // Model space of the rig at rest: Y up, Z forward, X to the character's left.
        void Hang(Node3D node, string bone, string anchor, Vector3 at, Vector3 blade, Vector3 flat)
        {
            int b = sk.FindBone(bone);
            if (b < 0) return;
            var rest = sk.GetBoneGlobalRest(b);
            Vector3 y = blade.Normalized(), x = y.Cross(flat).Normalized(), z = x.Cross(y).Normalized();
            float scale = node.Transform.Basis.Scale.X;
            var want = new Transform3D(new Basis(x, y, z).Scaled(Vector3.One * scale), rest.Origin + at);
            node.Reparent(AddOns.Attach(sk, bone, anchor), false);
            node.Transform = rest.AffineInverse() * want;
        }
        void One(Node3D? node, string id, bool right)
        {
            if (node is null || !GodotObject.IsInstanceValid(node) || ItemCatalog.Find(id) is not { } def) return;
            if (!away) { node.Reparent(right ? rig.HandR! : rig.HandL!, false); node.Transform = right ? rig.MainGrip : rig.OffGrip; return; }
            float girth = Mathf.Max(rig.Look.TorsoWidth, 1f), depth = (cape ? 0.2f : 0.16f) * Mathf.Max(rig.Look.TorsoDepth, 1f);
            if (def.Kind == ItemKind.Shield) Hang(node, "spine_03", "StowBack", new Vector3(0, -0.06f, -depth - 0.03f), Vector3.Up, Vector3.Back);
            else if (def.Kind != ItemKind.Weapon) return;
            else if (def.Ranged && !def.TwoHanded) Hang(node, "spine_03", "StowBack", new Vector3(0, -0.02f, -depth), new Vector3(0.45f, 0.9f, 0), Vector3.Forward);
            else if (def.TwoHanded) Hang(node, "spine_03", "StowBack", new Vector3(-0.2f * girth, 0.3f, -depth), new Vector3(0.5f, -0.86f, 0), Vector3.Forward);
            else if (def.Length > 1.3f) return;
            else
            {
                float side = right ? 1f : -1f;   // the right hand draws from the left hip
                Hang(node, "pelvis", right ? "StowHipL" : "StowHipR", new Vector3(side * 0.2f * girth, 0.06f, 0.05f), new Vector3(side * 0.1f, -0.86f, -0.5f), new Vector3(side, 0, 0));
            }
        }
        One(rig.MainItem, rig.MainId, true);
        One(rig.OffItem, rig.OffId, false);
    }
}
