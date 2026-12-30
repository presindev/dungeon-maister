using System.Collections.Generic;
using Godot;

namespace DmGame.Actors;

public enum ItemKind { Weapon, Shield, Staff, Tool }

/// <summary>One holdable item. <see cref="Length"/> normalises the model's long axis (metres, 0 keeps the
/// source size); <see cref="Grip"/> is where the hand closes, as a fraction of the length from the handle end.</summary>
public sealed record ItemDef(string Id, string Path, ItemKind Kind, float Length, float Grip, bool Flip = false, float RollDeg = 0f,
    bool TwoHanded = false, bool Ranged = false, bool MetalBoost = false, Vector3 Offset = default, bool Raw = false);

/// <summary>Data table of held items and their grips. Add a row to add an item.</summary>
public static class ItemCatalog
{
    const string Leg = "res://assets/kits/characters/quaternius_legacy/weapons/";
    const string Kn = "res://assets/kits/characters/quaternius_legacy/knight/";
    const string Kw = "res://assets/kits/characters/kaykit_weapons/";
    const string Pr = "res://assets/kits/characters/quaternius_props/";
    const string Sk = "res://assets/kits/characters/kaykit_skeletons/items/";

    public static readonly Dictionary<string, ItemDef> Items = Build();

    static Dictionary<string, ItemDef> Build()
    {
        var list = new[]
        {
            new ItemDef("sword", Leg + "Sword.glb", ItemKind.Weapon, 0.95f, 0.11f, MetalBoost: true),
            new ItemDef("sword2", Leg + "Sword_2.glb", ItemKind.Weapon, 0.9f, 0.11f, MetalBoost: true),
            new ItemDef("sword_big", Leg + "Sword_Big.glb", ItemKind.Weapon, 1.15f, 0.12f, MetalBoost: true),
            new ItemDef("sword_golden", Leg + "Sword_Golden.glb", ItemKind.Weapon, 0.95f, 0.11f, MetalBoost: true),
            new ItemDef("claymore", Leg + "Sword_Big.glb", ItemKind.Weapon, 1.45f, 0.14f, TwoHanded: true, MetalBoost: true),
            new ItemDef("sword_bronze", Pr + "Sword_Bronze.gltf", ItemKind.Weapon, 0.95f, 0.1f),
            new ItemDef("dagger", Leg + "Dagger.glb", ItemKind.Weapon, 0.42f, 0.2f, MetalBoost: true),
            new ItemDef("dagger2", Leg + "Dagger_2.glb", ItemKind.Weapon, 0.42f, 0.2f, MetalBoost: true),
            new ItemDef("axe", Leg + "Axe.glb", ItemKind.Weapon, 0.85f, 0.14f, MetalBoost: true),
            new ItemDef("axe_small", Leg + "Axe_Small.glb", ItemKind.Weapon, 0.6f, 0.16f, MetalBoost: true),
            new ItemDef("axe_double", Leg + "Axe_Double.glb", ItemKind.Weapon, 1.25f, 0.2f, TwoHanded: true, MetalBoost: true),
            new ItemDef("axe_bronze", Pr + "Axe_Bronze.gltf", ItemKind.Weapon, 0.8f, 0.14f),
            new ItemDef("mace", Leg + "Hammer_Small.glb", ItemKind.Weapon, 0.7f, 0.14f, MetalBoost: true),
            new ItemDef("warhammer", Leg + "Hammer_Double.glb", ItemKind.Weapon, 1.2f, 0.2f, TwoHanded: true, MetalBoost: true),
            new ItemDef("club", Kn + "Club.glb", ItemKind.Weapon, 0.8f, 0.14f),
            new ItemDef("club_big", Kn + "Club.glb", ItemKind.Weapon, 1.15f, 0.16f),
            new ItemDef("morningstar", Kn + "Club.glb", ItemKind.Weapon, 0.95f, 0.14f),
            new ItemDef("spear", Leg + "Spear.glb", ItemKind.Weapon, 2.1f, 0.42f, MetalBoost: true),
            new ItemDef("spear_short", Leg + "Spear.glb", ItemKind.Weapon, 1.5f, 0.4f, MetalBoost: true),
            new ItemDef("scythe", Leg + "Scythe.glb", ItemKind.Weapon, 1.8f, 0.4f, TwoHanded: true, MetalBoost: true),
            new ItemDef("staff", Kw + "staff_A.gltf", ItemKind.Staff, 1.7f, 0.66f),
            new ItemDef("staff_b", Kw + "staff_B.gltf", ItemKind.Staff, 1.7f, 0.66f),
            new ItemDef("crook", "", ItemKind.Staff, 1.75f, 0.6f),
            new ItemDef("wand", Kw + "wand_A.gltf", ItemKind.Staff, 0.4f, 0.15f),
            new ItemDef("bow", Leg + "Bow_Wooden.glb", ItemKind.Weapon, 1.3f, 0.5f, Ranged: true),
            new ItemDef("shield_heater", Leg + "Shield_Heater.glb", ItemKind.Shield, 0.66f, 0.5f, MetalBoost: true),
            new ItemDef("shield_heater2", Leg + "Shield_Heater_2.glb", ItemKind.Shield, 0.66f, 0.5f, MetalBoost: true),
            new ItemDef("shield_round", Leg + "Shield_Round.glb", ItemKind.Shield, 0.66f, 0.5f, MetalBoost: true),
            new ItemDef("shield_round2", Leg + "Shield_Round_2.glb", ItemKind.Shield, 0.66f, 0.5f, MetalBoost: true),
            new ItemDef("shield_golden", Leg + "Shield_Celtic_Golden.glb", ItemKind.Shield, 0.66f, 0.5f, MetalBoost: true),
            new ItemDef("shield_wooden", Pr + "Shield_Wooden.gltf", ItemKind.Shield, 0.7f, 0.5f),
            new ItemDef("torch", Pr + "Torch_Metal.gltf", ItemKind.Tool, 0.55f, 0.25f),
            new ItemDef("mug", Pr + "Mug.gltf", ItemKind.Tool, 0f, 0.5f),
            new ItemDef("pickaxe", Pr + "Pickaxe_Bronze.gltf", ItemKind.Tool, 0.9f, 0.2f),
            new ItemDef("potion", Pr + "Potion_1.gltf", ItemKind.Tool, 0f, 0.4f),
            new ItemDef("skel_blade", Sk + "Skeleton_Blade.gltf", ItemKind.Weapon, 0f, 0.12f, Raw: true),
            new ItemDef("skel_axe", Sk + "Skeleton_Axe.gltf", ItemKind.Weapon, 0f, 0.14f, Raw: true),
            new ItemDef("skel_staff", Sk + "Skeleton_Staff.gltf", ItemKind.Staff, 0f, 0.5f, Raw: true),
            new ItemDef("skel_crossbow", Sk + "Skeleton_Crossbow.gltf", ItemKind.Weapon, 0f, 0.3f, Ranged: true, Raw: true),
            new ItemDef("skel_shield", Sk + "Skeleton_Shield_Large_A.gltf", ItemKind.Shield, 0f, 0.5f, Raw: true),
            new ItemDef("skel_shield_small", Sk + "Skeleton_Shield_Small_A.gltf", ItemKind.Shield, 0f, 0.5f, Raw: true),
        };
        var d = new Dictionary<string, ItemDef>();
        foreach (var i in list) d[i.Id] = i;
        return d;
    }

    public static ItemDef? Find(string id) => string.IsNullOrEmpty(id) ? null : Items.GetValueOrDefault(id);

    public static Aabb TreeAabb(Node3D root)
    {
        bool any = false; Aabb acc = default;
        void Walk(Node n, Transform3D xf)
        {
            if (n is Node3D n3 && n != root) xf *= n3.Transform;
            if (n is MeshInstance3D mi && mi.Mesh != null)
            {
                var a = xf * mi.Mesh.GetAabb();
                acc = any ? acc.Merge(a) : a; any = true;
            }
            foreach (var c in n.GetChildren()) Walk(c, xf);
        }
        Walk(root, Transform3D.Identity);
        return acc;
    }

    /// <summary>A druid's staff: a grown thing, bent at the head, with a sprig still alive in the hook. Built, not modelled.</summary>
    static Node3D Crook()
    {
        var root = new Node3D { Name = "Item_crook" };
        var bark = CharMaterials.Flat(new Color(0.25f, 0.16f, 0.085f), 0.88f);
        var green = CharMaterials.Flat(new Color(0.26f, 0.4f, 0.12f), 0.75f);
        void Tube(Vector3 a, Vector3 b, float r0, float r1)
        {
            var y = (b - a).Normalized(); var x = y.Cross(Vector3.Back).Normalized();
            root.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { BottomRadius = r0, TopRadius = r1, Height = a.DistanceTo(b) * 1.1f, RadialSegments = 8, Rings = 1 }, MaterialOverride = bark, Transform = new Transform3D(new Basis(x, y, x.Cross(y)), (a + b) * 0.5f) });
        }
        var at = new Vector3(0, -1.02f, 0);
        for (int i = 1; i <= 9; i++)
        {
            var next = new Vector3(0.016f * Mathf.Sin(i * 1.9f), -1.02f + i * 0.175f, 0.014f * Mathf.Cos(i * 2.6f));
            Tube(at, next, 0.017f + i * 0.0008f, 0.018f + i * 0.0008f); at = next;
        }
        for (int i = 1; i <= 8; i++)
        {
            float a = i / 8f * 4.4f;
            var next = new Vector3(0.105f - 0.105f * Mathf.Cos(a) * (1f - i * 0.03f), 0.555f + 0.115f * Mathf.Sin(a), 0);
            Tube(at, next, 0.025f - i * 0.0014f, 0.024f - i * 0.0014f); at = next;
        }
        for (int i = 0; i < 7; i++)
            root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 7, Rings = 4 }, MaterialOverride = green, Position = new Vector3(0.1f + 0.045f * Mathf.Cos(i * 2.2f), 0.5f + 0.03f * i - 0.05f, 0.03f * Mathf.Sin(i * 1.7f)), Rotation = new Vector3(i, i * 1.3f, i * 2.1f), Scale = new Vector3(0.028f, 0.062f, 0.01f) });
        return root;
    }

    /// <summary>
    /// Instantiates an item normalised to "grip space": origin at the grip point, +Y along the blade/shaft (away
    /// from the pommel), X the wide axis, Z the thin axis (shield face). Returns null for unknown ids.
    /// </summary>
    public static Node3D? Instantiate(string id)
    {
        var def = Find(id);
        if (def == null) return null;
        if (id == "crook") return Crook();
        var scene = GD.Load<PackedScene>(def.Path);
        if (scene == null) return null;
        var model = scene.Instantiate<Node3D>();
        if (def.Raw)
        {
            var raw = new Node3D { Name = "Item_" + id };
            raw.AddChild(model);
            CharMaterials.ConvertAll(raw);
            return raw;
        }
        var bb = TreeAabb(model);
        // rotate the longest axis onto Y
        var size = bb.Size;
        Basis align = Basis.Identity;
        if (def.Kind != ItemKind.Shield && def.Length >= 0f)
        {
            if (size.Z > size.Y && size.Z >= size.X) align = new Basis(Vector3.Right, -Mathf.Pi / 2f);
            else if (size.X > size.Y && size.X > size.Z) align = new Basis(Vector3.Back, Mathf.Pi / 2f);
        }
        else if (def.Kind == ItemKind.Shield)
        {
            // thin axis must be Z
            if (size.Y < size.X && size.Y < size.Z) align = new Basis(Vector3.Right, Mathf.Pi / 2f);
            else if (size.X < size.Y && size.X < size.Z) align = new Basis(Vector3.Up, Mathf.Pi / 2f);
        }
        if (def.Flip) align = new Basis(Vector3.Right, Mathf.Pi) * align;
        if (def.RollDeg != 0f) align = new Basis(Vector3.Up, Mathf.DegToRad(def.RollDeg)) * align;
        var abb = new Transform3D(align, Vector3.Zero) * bb;
        float longLen = def.Kind == ItemKind.Shield ? Mathf.Max(abb.Size.X, abb.Size.Y) : abb.Size.Y;
        float scale = def.Length > 0f && longLen > 1e-5f ? def.Length / longLen : 1f;
        Vector3 grip = def.Kind == ItemKind.Shield
            ? abb.GetCenter()
            : new Vector3(abb.GetCenter().X, abb.Position.Y + abb.Size.Y * def.Grip, abb.GetCenter().Z);
        var pivot = new Node3D { Name = "Item_" + id };
        model.Transform = new Transform3D(align.Scaled(Vector3.One * scale), -(grip * scale) + def.Offset);
        // (Basis.Scaled scales in global space, which is what we want: uniform anyway)
        pivot.AddChild(model);
        CharMaterials.ConvertAll(pivot, def.MetalBoost ? "metalboost" : "", (m, src) =>
        {
            if (!def.MetalBoost || src == null) return;
            string n = src.ResourceName.ToLowerInvariant();
            if (n.Contains("steel") || n.Contains("metal") || n.Contains("iron") || n.Contains("silver"))
            { m.SetShaderParameter("metallic", 0.95f); m.SetShaderParameter("roughness", 0.32f); m.SetShaderParameter("forged", 1f); var c = m.GetShaderParameter("base_color").AsColor(); m.SetShaderParameter("base_color", c.Lerp(new Color(0.46f, 0.48f, 0.53f), 0.85f)); }
            else if (n.Contains("gold")) { m.SetShaderParameter("metallic", 1.0f); m.SetShaderParameter("roughness", 0.3f); }
            else m.SetShaderParameter("roughness", 0.75f);
        });
        return pivot;
    }
}
