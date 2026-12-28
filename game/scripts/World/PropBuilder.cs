using System;
using System.Collections.Generic;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

/// <summary>
/// Scratch pad for one procedural prop: one <see cref="MeshBuilder"/> per material key, fire/glow points and
/// extra child nodes. Local frame: origin at the footprint centre on the ground, +Z is the front, Y up.
/// </summary>
public sealed class PropBuilder
{
    public readonly uint Seed;
    /// <summary>Footprint in metres before rotation (W along X, D along Z).</summary>
    public readonly float W, D;
    public readonly QualityPreset Q;
    public MapObject? Object;
    public string? Arg;
    public ThemeKit? Theme;
    public bool Indoor;
    public readonly List<(Vector3 Pos, float Size, string Fx)> Fires = new();
    public readonly List<Node3D> Extras = new();
    private readonly Dictionary<string, MeshBuilder> _parts = new();
    private readonly List<string> _order = new();

    public PropBuilder(uint seed, float w, float d, QualityPreset q) { Seed = seed; W = w; D = d; Q = q; }

    public MeshBuilder M(string material)
    {
        if (!_parts.TryGetValue(material, out var b)) { _parts[material] = b = new MeshBuilder(); _order.Add(material); }
        return b;
    }

    /// <summary>Deterministic 0..1 value for this prop.</summary>
    public float R(int salt) => Hash.F(Seed ^ (uint)(salt * 0x9E3779B1));
    public float Range(float a, float b, int salt) => Mathf.Lerp(a, b, R(salt));
    public bool Is(string arg) => string.Equals(Arg, arg, StringComparison.OrdinalIgnoreCase);
    public string StateOf(string key, string fallback = "") => Object != null && Object.State.TryGetValue(key, out var v) ? v : fallback;

    public void Fire(Vector3 pos, float size = 1f, string fx = "fire") => Fires.Add((pos, size, fx));

    public Node3D Finish(string name)
    {
        var root = new Node3D { Name = "Proc_" + name };
        var mesh = new ArrayMesh();
        foreach (var key in _order) _parts[key].Commit(mesh, MaterialLibrary.Prop(key));
        if (mesh.GetSurfaceCount() > 0)
            root.AddChild(new MeshInstance3D { Name = "Mesh", Mesh = mesh, GIMode = GeometryInstance3D.GIModeEnum.Static });
        foreach (var e in Extras) root.AddChild(e);
        return root;
    }
}
