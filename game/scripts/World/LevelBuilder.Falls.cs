using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.World;
using DmGame.Render;
using Godot;

namespace DmGame.World;

/// <summary>
/// Waterfalls: the map says where one comes down (object "waterfall", at the foot of the rock); here the rock gets a
/// channel, the water follows the ground to the lip, leaves it in a curve and breaks in the pool.
/// </summary>
public sealed partial class LevelBuilder
{
    private readonly record struct FallAxis(Vector2 Foot, Vector2 Dir);   // the middle of the foot of the rock; the way the water goes
    private List<FallAxis>? _falls;

    private List<FallAxis> Falls => _falls ??= _map.Objects.Where(o => o.Kind == "waterfall").Select(o =>
    {
        bool swap = (o.Rot & 1) == 1;
        float w = swap ? o.H : o.W, h = swap ? o.W : o.H, yaw = -Mathf.Pi / 2 * o.Rot;
        var dir = new Vector2(Mathf.Round(Mathf.Sin(yaw)), Mathf.Round(Mathf.Cos(yaw)));
        var mid = new Vector2(o.Pos.X + w * 0.5f, o.Pos.Y + h * 0.5f) * S;
        return new FallAxis(mid - dir * S * 0.5f, dir);
    }).ToList();

    /// <summary>How much the rock is worn down here by the water that runs over it.</summary>
    private float FallBed(float x, float z)
    {
        float worn = 0;
        foreach (var f in Falls)
        {
            var d = new Vector2(x, z) - f.Foot;
            float down = d.Dot(f.Dir), across = Mathf.Abs(d.Dot(new Vector2(-f.Dir.Y, f.Dir.X)));
            if (down > 1f || down < -24f) continue;
            across += 0.5f * Mathf.Sin(down * 0.55f);
            worn = Mathf.Max(worn, 1.5f * (1f - Mathf.SmoothStep(1.1f, 2.6f, across)) * (1f - Mathf.SmoothStep(-0.5f, 1f, down)));
        }
        return worn;
    }

    private void BuildFalls()
    {
        if (_theme.Family != "outdoor") return;
        uint n = 0;
        foreach (var f in Falls)
        {
            var across = new Vector2(-f.Dir.Y, f.Dir.X);
            float Ground(float s, float w) { var p = f.Foot + f.Dir * s + across * w; return _view.GroundHeight(p.X, p.Y); }
            float Bed(float s) => Mathf.Max(Ground(s, 0), Mathf.Max(Ground(s, -0.6f), Ground(s, 0.6f)));

            // the way down: along the bed, never uphill, and off the lip in a curve
            const float step = 0.22f, from = -17f;
            float top = Bed(-3f), lip = -3f;
            for (float s = -3f; s < 2f; s += 0.1f) { if (Bed(s) < top - 0.9f) break; lip = s; }
            var line = new List<(float S, float Y)>();
            float y = Bed(from) + 0.1f, water = _view.WaterLevel;
            for (float s = from; s <= lip; s += step) { y = Mathf.Lerp(y, Bed(s) + 0.12f, 0.5f); line.Add((s, y)); }
            float y0 = line[^1].Y, s0 = line[^1].S; int lipAt = line.Count - 1;
            const float run = 2.3f;
            for (float t = 0.04f; t < 3f; t += 0.045f)
            {
                float s = s0 + run * t, fall = Mathf.Max(y0 - 4.9f * t * t, Ground(s, 0) + 0.12f);
                line.Add((s, Mathf.Max(fall, water - 0.15f)));
                if (fall <= water) break;
            }
            float landing = line[^1].S;

            var sheet = new MeshBuilder(); var veil = new MeshBuilder();
            const int cols = 12;
            foreach (var (b, ahead, wide) in new[] { (sheet, 0f, 1f), (veil, 0.22f, 0.8f) })
            {
                float along = 0;
                for (int i = b == veil ? lipAt : 0; i < line.Count; i++)
                {
                    var (s, py) = line[i];
                    if (i > 0) along += new Vector2(s - line[i - 1].S, py - line[i - 1].Y).Length();
                    float drop = Mathf.Clamp((y0 - py) / Mathf.Max(0.5f, y0 - water), 0f, 1f);
                    float half = Mathf.Lerp(1.55f, 2.15f, drop) * wide, white = i < lipAt - 4 ? 0.12f : Mathf.Lerp(0.3f, 1f, Mathf.Sqrt(drop));
                    var next = line[Math.Min(i + 1, line.Count - 1)]; var prev = line[Math.Max(i - 1, 0)];
                    var tan = new Vector2(next.S - prev.S, next.Y - prev.Y).Normalized();
                    var normal = new Vector3(f.Dir.X * -tan.Y, tan.X, f.Dir.Y * -tan.Y);
                    float cover = i == 0 ? 0f : b == veil ? 0.75f * Mathf.SmoothStep(0f, 0.25f, drop) : 1f;
                    for (int c = 0; c <= cols; c++)
                    {
                        float u = c * 2f / cols - 1f, bend = u * u;
                        var p = f.Foot + f.Dir * (s + ahead * drop - bend * 0.55f * drop) + across * (u * half);
                        b.AddRaw(new Vector3(p.X, py - bend * 0.3f * (1f - drop), p.Y), normal, new Color(white, 0, 0, cover), default, new Vector2(u, along));
                    }
                    int rows = b.V.Count / (cols + 1);
                    if (rows < 2) continue;
                    int r1 = (rows - 1) * (cols + 1), r0 = r1 - cols - 1;
                    for (int c = 0; c < cols; c++) { b.Tri(r0 + c, r0 + c + 1, r1 + c + 1); b.Tri(r0 + c, r1 + c + 1, r1 + c); }
                }
            }
            bool ice = _theme.Water.Frozen;
            ShaderMaterial Water(float speed, float seed, Vector2 stretch)
            {
                var m = new ShaderMaterial { Shader = MaterialLibrary.Shader("waterfall") };
                m.SetShaderParameter("noise_tex", ProcTextures.Noise);
                m.SetShaderParameter("water_color", MaterialLibrary.ParseColor(_theme.Water.Shallow, new Color(0.3f, 0.55f, 0.58f)).Lerp(Colors.White, 0.12f));
                m.SetShaderParameter("speed", speed); m.SetShaderParameter("seed", seed); m.SetShaderParameter("stretch", ice ? new Vector2(stretch.X * 0.5f, stretch.Y * 0.2f) : stretch); m.SetShaderParameter("frozen", ice ? 1f : 0f);
                return m;
            }
            void Add(string name, MeshBuilder b, Material m)
            {
                if (b.IsEmpty) return;
                var mi = AddMesh(name + n, b.ToMesh(m), castShadow: false);
                mi.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
            }
            Add("Fall", sheet, Water(1f, 0.13f * n, new Vector2(0.42f, 0.07f)));
            Add("FallVeil", veil, Water(1.18f, 0.57f + 0.13f * n, new Vector2(0.8f, 0.09f)));
            n++;
            if (ice) continue;

            // foam rings running out over the pool, spray and a standing mist
            var foam = new MeshBuilder(); var heart = f.Foot + f.Dir * (landing + 0.25f);
            const int rings = 7, spokes = 28;
            for (int r = 0; r <= rings; r++)
                for (int k = 0; k <= spokes; k++)
                {
                    float d = r * 3.8f / rings, a = Mathf.Tau * k / spokes;
                    var p = heart + across * (Mathf.Cos(a) * d * 1.25f) + f.Dir * (Mathf.Sin(a) * d);
                    foam.AddRaw(new Vector3(p.X, water + 0.035f, p.Y), Vector3.Up, new Color(0.95f - 0.75f * r / rings, 0, 0, Mathf.Pow(1f - r / (float)rings, 1.3f) * 0.95f), default, Vector2.Zero);
                }
            for (int r = 0; r < rings; r++)
                for (int k = 0; k < spokes; k++) { int i0 = r * (spokes + 1) + k, i1 = i0 + spokes + 1; foam.Tri(i0, i0 + 1, i1 + 1); foam.Tri(i0, i1 + 1, i1); }
            var pool = Water(1f, 0f, Vector2.One); pool.SetShaderParameter("churn", 1f);
            Add("FallFoam", foam, pool);
            var spray = Fx.Spray(1.7f, _q, Hash.F(_seed ^ n));
            spray.Position = new Vector3(heart.X, water + 0.1f, heart.Y); spray.Rotation = new Vector3(0, Mathf.Atan2(f.Dir.X, f.Dir.Y), 0);
            _view.AddChild(spray);
            var mist = Fx.Mist(new Vector3(2.2f, 0.8f, 2.2f), new Color(0.86f, 0.93f, 0.96f, 0.16f), _q, 10, 0.4f);
            mist.Position = new Vector3(heart.X, water + 1.1f, heart.Y);
            _view.AddChild(mist);
        }
    }
}
