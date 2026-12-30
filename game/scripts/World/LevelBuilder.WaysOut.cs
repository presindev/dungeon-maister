using System;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

/// <summary>
/// What marks a way out of an outdoor place: a pair of posts with a lantern where a road leaves, and stone pillars with
/// a barred iron gate where the way is locked. Purely for show: the map decides who may pass.
/// </summary>
public sealed partial class LevelBuilder
{
    private void BuildWaysOut()
    {
        if (!_map.Ambience.Outdoors) return;
        foreach (var e in _map.Exits)
        {
            if (e.Hidden || e.Cells.Count == 0) continue;
            if (_map.Objects.Any(o => o.State.TryGetValue("exit", out var id) && id == e.Id)) continue;   // stairs, a cave mouth: it has its own look
            var c = e.Cells[e.Cells.Count / 2];
            Vector3 outward = c.X <= 0 ? Vector3.Left : c.X >= W - 1 ? Vector3.Right : c.Y <= 0 ? Vector3.Forward : c.Y >= H - 1 ? Vector3.Back : Vector3.Zero;
            if (outward == Vector3.Zero) continue;
            var centre = Vector3.Zero;
            foreach (var p in e.Cells) centre += new Vector3((p.X + 0.5f) * S, 0, (p.Y + 0.5f) * S);
            centre = centre / e.Cells.Count + outward * S * 0.35f;
            centre.Y = _view.HeightAt(centre);
            var root = new Node3D { Name = "WayOut_" + e.Id, Transform = new Transform3D(new Basis(Vector3.Up, Mathf.Atan2(outward.X, outward.Z)), centre) };
            _view.AddChild(root);
            float half = Mathf.Max(e.Cells.Count, 1) * S * 0.5f + 0.15f;
            float Ground(float x) { var w = root.Transform * new Vector3(x, 0, 0); return _view.HeightAt(w) - centre.Y; }
            if (e.Locked) LockedGate(e, root, half, Ground);
            else Waymarks(e, root, half, Ground);
        }
    }

    private void Waymarks(MapExit e, Node3D root, float half, Func<float, float> ground)
    {
        var wood = new MeshBuilder(); var iron = new MeshBuilder(); var glow = new MeshBuilder();
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * half, y = ground(x);
            wood.Tint = Shade(0.85f + 0.2f * Hash.F(e.Cells[0].X + side, e.Cells[0].Y, 91));
            float tall = side < 0 ? 2.3f : 1.5f;
            wood.Box(new Vector3(x, y + tall * 0.5f - 0.2f, 0), new Vector3(0.16f, tall + 0.4f, 0.16f), 0.02f);
            if (side > 0) continue;
            // the taller post carries a lantern and a board pointing the way
            wood.Box(new Vector3(x + 0.28f, y + 2.12f, 0), new Vector3(0.62f, 0.08f, 0.08f), 0.012f);
            wood.Box(new Vector3(x, y + 1.6f, 0.22f), new Vector3(0.05f, 0.24f, 0.75f), 0.012f);
            float lx = x + 0.48f, ly = y + 1.78f;
            iron.Box(new Vector3(lx, ly + 0.17f, 0), new Vector3(0.2f, 0.03f, 0.2f)); iron.Box(new Vector3(lx, ly - 0.17f, 0), new Vector3(0.2f, 0.03f, 0.2f));
            iron.Beam(new Vector3(lx, ly + 0.18f, 0), new Vector3(lx, ly + 0.32f, 0), 0.012f, 0.012f, 4);
            foreach (int sx in new[] { -1, 1 }) foreach (int sz in new[] { -1, 1 }) iron.Box(new Vector3(lx + sx * 0.085f, ly, sz * 0.085f), new Vector3(0.02f, 0.32f, 0.02f));
            glow.Box(new Vector3(lx, ly, 0), new Vector3(0.12f, 0.24f, 0.12f), 0.02f);
        }
        var mesh = new ArrayMesh();
        wood.Commit(mesh, MaterialLibrary.Prop("wood_dark"));
        iron.Commit(mesh, MaterialLibrary.Prop("iron_dark"));
        glow.Commit(mesh, MaterialLibrary.Prop(_map.Ambience.TimeOfDay == "day" ? "glow:#a08a68:0.25" : "glow:#ffb054:3"));
        var posts = AddMesh("Posts", mesh, parent: root);
        _view.Signposts.Add((posts, root.Transform * new Vector3(-half, 0, 0)));
    }

    private void LockedGate(MapExit e, Node3D root, float half, Func<float, float> ground)
    {
        var stone = new MeshBuilder();
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * (half + 0.28f), y = ground(x);
            stone.Tint = Shade(1f);
            stone.Box(new Vector3(x, y + 1.15f, 0), new Vector3(0.56f, 2.9f, 0.56f), 0.04f);
            stone.Tint = Shade(0.88f);
            stone.Box(new Vector3(x, y + 2.68f, 0), new Vector3(0.72f, 0.18f, 0.72f), 0.04f);
            // a stub of wall on each side, sinking into the ground
            for (int k = 0; k < 3; k++)
            {
                float wx = side * (half + 0.56f + 0.35f + k * 0.7f), h = 1.7f - k * 0.45f + 0.12f * Hash.F(e.Cells[0].X + k, e.Cells[0].Y + side, 92), wy = ground(wx);
                stone.Tint = Shade(0.82f + 0.2f * Hash.F(k, side + 3, 93));
                stone.Box(new Vector3(wx, wy + h * 0.5f - 0.3f, 0), new Vector3(0.7f, h + 0.6f, 0.4f), 0.05f);
            }
        }
        AddMesh("Pillars", stone.ToMesh(MaterialLibrary.Prop("stone")), parent: root);

        float top = 2.15f, bottom = Mathf.Max(ground(-half * 0.5f), ground(half * 0.5f)) + 0.08f;
        var leaves = new Node3D[2];
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            var hinge = new Node3D { Name = i == 0 ? "LeafL" : "LeafR", Position = new Vector3(side * half, 0, 0) };
            root.AddChild(hinge);
            var iron = new MeshBuilder();
            float w = half - 0.02f;
            float X(float t) => -side * t * w;   // 0 at the hinge, 1 where the leaves meet
            foreach (float y in new[] { bottom + 0.1f, (bottom + top) * 0.5f, top - 0.12f }) iron.Beam(new Vector3(X(0), y, 0), new Vector3(X(1), y, 0), 0.03f, 0.03f, 6);
            int bars = Mathf.Max(3, Mathf.RoundToInt(w / 0.17f));
            for (int k = 0; k <= bars; k++)
            {
                float t = k / (float)bars, tip = top + 0.12f + 0.28f * (1f - t) * (1f - t);
                iron.Beam(new Vector3(X(t), bottom, 0), new Vector3(X(t), tip, 0), 0.018f, 0.018f, 5);
                iron.Beam(new Vector3(X(t), tip, 0), new Vector3(X(t), tip + 0.13f, 0), 0.032f, 0.002f, 5);
            }
            if (i == 0) iron.Box(new Vector3(X(0.97f), (bottom + top) * 0.5f, 0), new Vector3(0.24f, 0.3f, 0.12f), 0.02f);
            AddMesh("Bars", iron.ToMesh(MaterialLibrary.Prop("iron_dark")), parent: hinge);
            leaves[i] = hinge;
        }
        _view.ExitGates[e.Id] = (leaves[0], leaves[1]);
    }
}
