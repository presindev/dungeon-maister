using System;
using System.Collections.Generic;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

public sealed partial class LevelBuilder
{
    /// <summary>Render layer for water surfaces (excluded from the planar reflection pass).</summary>
    public const uint WaterLayer = 1u << 1;

    private void BuildWater()
    {
        if (!_view.HasWater) return;
        var b = new MeshBuilder();
        float y = _view.WaterLevel;
        var done = new bool[W * H];
        for (int cy = 0; cy < H; cy++)
            for (int cx = 0; cx < W; cx++)
            {
                if (!WaterLike(cx, cy)) continue;
                // Cover the cell and its neighbours so the surface runs under sloped banks.
                for (int dy = -1; dy <= 1; dy++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int x = cx + dx, yy = cy + dy;
                        if (!In(x, yy) || done[yy * W + x]) continue;
                        done[yy * W + x] = true;
                        int i0 = b.AddRaw(new Vector3(x * S, y, yy * S), Vector3.Up, Colors.White, default);
                        int i1 = b.AddRaw(new Vector3((x + 1) * S, y, yy * S), Vector3.Up, Colors.White, default);
                        int i2 = b.AddRaw(new Vector3((x + 1) * S, y, (yy + 1) * S), Vector3.Up, Colors.White, default);
                        int i3 = b.AddRaw(new Vector3(x * S, y, (yy + 1) * S), Vector3.Up, Colors.White, default);
                        b.Tri(i0, i1, i2); b.Tri(i0, i2, i3);
                    }
            }
        if (b.IsEmpty) return;
        var art = _theme.Water;
        if (art.Frozen)
        {
            var ice = new ShaderMaterial { Shader = MaterialLibrary.Shader("ice") };
            ice.SetShaderParameter("noise_tex", ProcTextures.Noise);
            ice.SetShaderParameter("water_map", _waterMap);
            ice.SetShaderParameter("map_rect", new Vector4(0, 0, W * S, H * S));
            ice.SetShaderParameter("shallow_color", MaterialLibrary.ParseColor(art.Shallow, new Color(0.67f, 0.73f, 0.75f)));
            ice.SetShaderParameter("deep_color", MaterialLibrary.ParseColor(art.Deep, new Color(0.11f, 0.17f, 0.2f)));
            var ice_mi = AddMesh("Ice", b.ToMesh(ice), castShadow: false);
            ice_mi.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
            _view.WaterMesh = ice_mi;
            return;
        }
        var mat = new ShaderMaterial { Shader = MaterialLibrary.Shader("water") };
        mat.SetShaderParameter("ripple_tex", ProcTextures.WaterNormal);
        mat.SetShaderParameter("noise_tex", ProcTextures.Noise);
        mat.SetShaderParameter("shallow_color", MaterialLibrary.ParseColor(art.Shallow, new Color(0.25f, 0.56f, 0.54f)));
        mat.SetShaderParameter("deep_color", MaterialLibrary.ParseColor(art.Deep, new Color(0.05f, 0.18f, 0.24f)));
        mat.SetShaderParameter("foam_color", MaterialLibrary.ParseColor(art.Foam, Colors.White));
        mat.SetShaderParameter("clarity", art.Clarity);
        mat.SetShaderParameter("murk", art.Murk);
        mat.SetShaderParameter("foam_amount", art.FoamAmount);
        mat.SetShaderParameter("wave", art.Wave);
        mat.SetShaderParameter("flow", new Vector2(art.Flow.Length > 0 ? art.Flow[0] : 0.1f, art.Flow.Length > 1 ? art.Flow[1] : 0.04f));
        mat.SetShaderParameter("rain", RainOn);
        mat.RenderPriority = -5; // before particles and overlays
        var mi = AddMesh("Water", b.ToMesh(mat), castShadow: false);
        mi.Layers = WaterLayer;
        mi.GIMode = GeometryInstance3D.GIModeEnum.Disabled;
        _view.WaterMaterial = mat;
        _view.WaterMesh = mi;
        _view.SetupReflection();
    }

    // ------------------------------------------------------------------ bridges (Surface.Bridge tiles)

    private void BuildBridges()
    {
        var planks = new MeshBuilder(); var beams = new MeshBuilder();
        bool any = false;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (T(x, y).Surface != Surface.Bridge || !T(x, y).Walkable) continue;
                any = true;
                bool Deck(int ax, int ay) => In(ax, ay) && T(ax, ay).Surface == Surface.Bridge;
                bool Land(int ax, int ay) => K(ax, ay) == TileKind.Floor && T(ax, ay).Surface != Surface.Bridge;
                // The bridge runs along the axis that leads to more deck or land.
                int ns = (Deck(x, y - 1) || Land(x, y - 1) ? 1 : 0) + (Deck(x, y + 1) || Land(x, y + 1) ? 1 : 0);
                int ew = (Deck(x - 1, y) || Land(x - 1, y) ? 1 : 0) + (Deck(x + 1, y) || Land(x + 1, y) ? 1 : 0);
                bool alongX = ew > ns || (ew == ns && WaterLike(x, y - 1) | WaterLike(x, y + 1) | ChasmLike(x, y - 1) | ChasmLike(x, y + 1));
                float deckY = DeckHeight(x, y);
                var centre = new Vector3((x + 0.5f) * S, deckY, (y + 0.5f) * S);
                var xf = new Transform3D(alongX ? Basis.Identity : new Basis(Vector3.Up, Mathf.Pi / 2), centre);
                planks.Push(xf); beams.Push(xf);
                // planks across the walking direction (local X is along the bridge)
                const int N = 6;
                for (int i = 0; i < N; i++)
                {
                    float px = -S / 2 + (i + 0.5f) * S / N;
                    float wob = (R(x * 7 + i, y, 71) - 0.5f) * 0.03f;
                    float sh = 0.82f + 0.3f * R(x * 7 + i, y, 72);
                    planks.Tint = Shade(sh);
                    planks.Box(new Vector3(px, wob, 0), new Vector3(S / N - 0.025f, 0.07f, S * 0.94f + (R(x * 7 + i, y, 73) - 0.5f) * 0.1f), 0.012f);
                }
                beams.Tint = Shade(0.8f);
                for (int sgn = -1; sgn <= 1; sgn += 2)
                    beams.Box(new Vector3(0, -0.12f, sgn * S * 0.36f), new Vector3(S, 0.16f, 0.16f), 0.02f);
                // rails where the side is open water / chasm / void
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    int sx = alongX ? x : x + sgn, sy = alongX ? y + sgn : y;
                    if (Deck(sx, sy) || Land(sx, sy)) continue;
                    float z = sgn * S * 0.44f;
                    beams.Tint = Shade(0.85f);
                    beams.Box(new Vector3(-S * 0.42f, 0.5f, z), new Vector3(0.11f, 1.1f, 0.11f), 0.015f);
                    beams.Box(new Vector3(S * 0.42f, 0.5f, z), new Vector3(0.11f, 1.1f, 0.11f), 0.015f);
                    beams.Box(new Vector3(0, 0.95f, z), new Vector3(S, 0.09f, 0.07f), 0.012f);
                    beams.Box(new Vector3(0, 0.55f, z), new Vector3(S, 0.07f, 0.05f), 0.01f);
                }
                // piles into the water
                if (_overWater[y * W + x] && (x + y) % 2 == 0)
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                        beams.Cylinder(new Vector3(0, -2.4f, sgn * S * 0.36f), 0.1f, 0.09f, 2.3f, 8, false, false);
                planks.Pop(); beams.Pop();
            }
        if (!any) return;
        var mesh = new ArrayMesh();
        planks.Commit(mesh, MaterialLibrary.Prop("wood_old"));
        beams.Commit(mesh, MaterialLibrary.Prop("wood_dark"));
        AddMesh("Bridges", mesh);
    }

    /// <summary>Height of a bridge deck: level with the nearest bank, a little above the ground.</summary>
    private float DeckHeight(int x, int y)
    {
        float best = 0; bool found = false;
        for (int r = 1; r <= 6 && !found; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int ax = x + dx, ay = y + dy;
                    if (K(ax, ay) != TileKind.Floor || T(ax, ay).Surface == Surface.Bridge) continue;
                    float h = _view.FineH != null ? _view.GroundHeight((ax + 0.5f) * S, (ay + 0.5f) * S) : _view.CellY[ay * W + ax];
                    if (!found || h > best) best = h;
                    found = true;
                }
        return best + 0.14f;
    }
}
