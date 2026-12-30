using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Common;
using Dm.Core.World;
using Godot;
using DmGame.Render;

namespace DmGame.World;

// Cosmetic set-dressing for lived-in interiors. Everything here is derived from the map (object ids, cell
// coordinates, CosmeticSeed) and is presentation only: it never blocks a cell, never adds collision and never
// changes what the engine thinks is lit. Pieces sit on furniture tops, on wall faces, on the ceiling line or flat
// on the floor.
public sealed partial class LevelBuilder
{
    private static readonly HashSet<string> TableKinds = new()
    {
        "round_table", "table", "long_table", "desk", "bar_counter", "counter", "butcher_block", "map_table", "alchemy_table", "workbench", "market_stall",
    };
    private static readonly HashSet<string> SeatKinds = new() { "chair", "stool" };

    private bool DressesInterior => _theme.Family == "built" && !_map.Ambience.Outdoors && _theme.Wall.Thickness > 0.05f;

    private Node3D _dressRoot = null!;
    private int _dressLights;

    private void DressInterior()
    {
        if (!DressesInterior || _objectRoot == null) return;
        _dressRoot = new Node3D { Name = "Dressing" };
        _view.AddChild(_dressRoot);
        var occ = new Dictionary<int, MapObject>();
        foreach (var o in _map.Objects)
            foreach (var c in o.Cells()) if (_map.InBounds(c)) occ.TryAdd(_map.Index(c), o);

        SeatsFaceTables(occ);
        TableSettings(occ);
        HangingLanterns(occ);
        WallDecor(occ);
        TableRugs(occ);
        RoomMotes();
    }

    private string ZoneKindAt(int x, int y)
    {
        int z = T(x, y).Zone;
        return z >= 0 && z < _map.Zones.Count ? _map.Zones[z].Kind : "";
    }

    // ------------------------------------------------------------------ seats

    private void SeatsFaceTables(Dictionary<int, MapObject> occ)
    {
        foreach (var o in _map.Objects)
        {
            if (!SeatKinds.Contains(o.Kind) && o.Kind != "bench") continue;
            if (!_view.ObjectNodes.TryGetValue(o.Id, out var node)) continue;
            // nearest table cell among the 8 neighbours, orthogonal first
            MapObject? table = null; Vector2 dir = Vector2.Zero; int best = 99;
            foreach (var d in GridPos.Neighbours8)
            {
                int nx = o.Pos.X + d.X, ny = o.Pos.Y + d.Y;
                if (!In(nx, ny) || !occ.TryGetValue(ny * W + nx, out var t) || !TableKinds.Contains(t.Kind)) continue;
                int rank = Math.Abs(d.X) + Math.Abs(d.Y);
                if (rank < best) { best = rank; table = t; dir = new Vector2(d.X, d.Y); }
            }
            if (table == null) continue;
            if (o.Kind == "bench")
            {
                if (best != 1) continue;
                // a bench lies along the table: its long axis is perpendicular to the direction of the table
                node.Rotation = new Vector3(0, Mathf.Abs(dir.X) > 0.5f ? Mathf.Pi / 2 : 0f, 0);
                node.Position += new Vector3(dir.X, 0, dir.Y) * 0.35f;
                continue;
            }
            var to = dir.Normalized();
            float pull = table.Kind is "bar_counter" or "counter" ? 0.3f : best == 1 ? 0.5f : 0.38f;
            float wobble = (Hash.F(Hash.Str(o.Id) ^ _seed ^ 0xC4A1u) - 0.5f) * 0.5f;
            node.Position += new Vector3(to.X, 0, to.Y) * pull;
            // kit chairs face +Z; turn the seat towards the table with a little human untidiness
            node.Rotation = new Vector3(0, Mathf.Atan2(to.X, to.Y) + wobble, 0);
        }
    }

    // ------------------------------------------------------------------ table tops

    private void TableSettings(Dictionary<int, MapObject> occ)
    {
        foreach (var o in _map.Objects)
        {
            if (o.Kind is not ("round_table" or "table")) continue;
            if (!_view.ObjectNodes.TryGetValue(o.Id, out var node)) continue;
            uint os = Hash.Str(o.Id) ^ _seed ^ 0x7AB1E5u;
            const float top = 0.8f;
            int k = 0;
            // a place setting towards every seat that stands at the table
            foreach (var d in GridPos.Neighbours8)
            {
                int nx = o.Pos.X + d.X, ny = o.Pos.Y + d.Y;
                if (!In(nx, ny) || !occ.TryGetValue(ny * W + nx, out var s) || !SeatKinds.Contains(s.Kind)) continue;
                var to = new Vector2(d.X, d.Y).Normalized();
                var world = new Vector3(to.X, 0, to.Y);
                var local = node.Transform.Basis.Inverse() * world;   // the table may have been rotated by the map
                var p = local * 0.42f + Vector3.Up * top;
                string piece = Hash.F(os ^ (uint)(k * 31 + 1)) < 0.6f ? "props/Table_Plate" : "props/Mug";
                AddKit(node, piece, p, Hash.F(os ^ (uint)(k * 31 + 2)) * Mathf.Tau, 1.05f);
                if (piece == "props/Table_Plate" && Hash.F(os ^ (uint)(k * 31 + 3)) < 0.55f)
                    AddKit(node, "props/Mug", p + new Vector3(-local.Z, 0, local.X) * 0.2f - local * 0.05f, Hash.F(os ^ (uint)(k * 31 + 4)) * Mathf.Tau, 1f);
                k++;
            }
            // a candle in the middle of most tables; only a few of them carry a real (small) light
            if (Hash.F(os ^ 0x51u) < 0.75f)
            {
                var candle = AddKit(node, "props/Candle_1", new Vector3(0.06f, top, -0.04f), 0, 1.2f);
                if (candle != null)
                {
                    var flame = Fx.Flame(0.16f, new Color(1f, 0.72f, 0.36f), _q, Hash.F(os ^ 0x52u) * 10f, smoke: false);
                    flame.Position = new Vector3(0.06f, top + 0.2f, -0.04f);
                    node.AddChild(flame);
                    if (_dressLights < 10)
                    {
                        _dressLights++;
                        var light = new OmniLight3D
                        {
                            Name = "CandleLight", LightColor = new Color(1f, 0.74f, 0.44f), LightEnergy = 0.9f, OmniRange = 4.2f, OmniAttenuation = 1.5f,
                            ShadowEnabled = false, LightSpecular = 0.3f, Position = new Vector3(0.06f, top + 0.45f, -0.04f),
                            DistanceFadeEnabled = true, DistanceFadeBegin = 45f, DistanceFadeLength = 12f,
                        };
                        node.AddChild(light);
                        _view.Lights.Add(new LevelView.LevelLight { ObjectId = "", Light = light, Fx = null, Energy = 0.9f, Flicker = true, Phase = Hash.F(os ^ 0x53u) * 100f, BasePos = light.Position, WantsShadow = false });
                    }
                }
            }
        }
    }

    private Node3D? AddKit(Node3D parent, string scene, Vector3 localPos, float yaw, float scale, bool shadow = false)
    {
        var n = InstanceKit(scene, scale, true, false, null);
        if (n == null) return null;
        n.Position += localPos; n.Rotation = new Vector3(0, yaw, 0);
        if (!shadow) SetShadows(n, false);
        parent.AddChild(n);
        return n;
    }

    // ------------------------------------------------------------------ hanging lanterns

    /// <summary>
    /// Rooms the map calls lit (base light bright or dim) get iron lanterns on chains wherever no mapped light is
    /// near, so a large room has pools of warm light instead of one bright spot and a dark rest.
    /// </summary>
    private void HangingLanterns(Dictionary<int, MapObject> occ)
    {
        if (_map.Ambience.BaseLight == "dark") return;
        var lit = new List<Vector2>();
        foreach (var o in _map.Objects) if (o.LightRadius >= 15) lit.Add(new Vector2(o.Pos.X + 0.5f, o.Pos.Y + 0.5f));   // candles and oven mouths do not light a room
        float hang = _theme.Wall.Height;
        int placed = 0;
        const int Pitch = 4;
        foreach (var z in _map.Zones)
        {
            if (z.W < 4 || z.H < 4) continue;
            int nxs = Math.Max(1, (z.W + 2) / Pitch), nys = Math.Max(1, (z.H + 2) / Pitch);
            for (int j = 0; j < nys; j++)
                for (int i = 0; i < nxs; i++)
                {
                    if (placed >= 16) return;
                    int cx = z.X + (int)((i + 0.5f) * z.W / nxs), cy = z.Y + (int)((j + 0.5f) * z.H / nys);
                    if (!In(cx, cy) || T(cx, cy).Kind != TileKind.Floor) continue;
                    var p = new Vector2(cx + 0.5f, cy + 0.5f);
                    if (lit.Any(l => l.DistanceTo(p) < 2.6f)) continue;
                    lit.Add(p);
                    placed++;
                    uint hs = Hash.U(cx, cy, _seed ^ 0x1A27u);
                    float drop = Mathf.Min(2.75f, hang - 0.35f) + (Hash.F(hs) - 0.5f) * 0.2f;
                    var mb = new MeshBuilder(); var glow = new MeshBuilder(); var wood = new MeshBuilder();
                    mb.Beam(new Vector3(0, hang + 0.6f, 0), new Vector3(0, drop + 0.42f, 0), 0.012f, 0.012f, 4, false);       // chain
                    mb.Cylinder(new Vector3(0, drop + 0.36f, 0), 0.19f, 0.05f, 0.1f, 6, false, true);                         // cap
                    mb.Cylinder(new Vector3(0, drop - 0.02f, 0), 0.15f, 0.15f, 0.03f, 6, true, true);                          // base
                    for (int s = 0; s < 4; s++)
                    {
                        float a = Mathf.Pi / 4 + s * Mathf.Pi / 2; var c = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.135f;
                        mb.Beam(c + Vector3.Up * drop, c + Vector3.Up * (drop + 0.36f), 0.012f, 0.012f, 4, false);
                    }
                    glow.Cylinder(new Vector3(0, drop + 0.02f, 0), 0.1f, 0.1f, 0.3f, 6, false, true);
                    wood.Box(new Vector3(0, hang + 0.6f, 0), new Vector3(0.14f, 0.14f, 3.2f));                                 // a stub of ceiling beam
                    var mesh = new ArrayMesh();
                    mb.Commit(mesh, MaterialLibrary.Prop("iron_dark"));
                    glow.Commit(mesh, MaterialLibrary.Prop("glow:#ffb65c:2.6"));
                    var holder = new Node3D { Name = $"HangLantern_{cx}_{cy}", Position = new Vector3((cx + 0.5f) * S, _view.CellY![cy * W + cx], (cy + 0.5f) * S) };
                    holder.AddChild(new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
                    float energy = 2.9f * LightEnergyScale;
                    var light = new OmniLight3D
                    {
                        Name = "Light", LightColor = new Color(1f, 0.83f, 0.62f), LightEnergy = energy, OmniRange = 11.5f, OmniAttenuation = 1.15f,
                        ShadowEnabled = false, ShadowBias = 0.06f, ShadowNormalBias = 1.2f, ShadowBlur = 1.8f, LightSpecular = LightEnergyScale < 1f ? 0.12f : 0.4f, LightSize = _q.OmniLightSize,
                        LightVolumetricFogEnergy = 2.2f, Position = new Vector3(0, drop - 0.12f, 0),
                        DistanceFadeEnabled = true, DistanceFadeBegin = 70f, DistanceFadeLength = 20f, DistanceFadeShadow = 45f,
                    };
                    holder.AddChild(light);
                    _dressRoot.AddChild(holder);
                    _view.Lights.Add(new LevelView.LevelLight { ObjectId = "", Light = light, Fx = null, Energy = energy, Flicker = true, Phase = Hash.F(hs ^ 7u) * 100f, BasePos = light.Position, WantsShadow = true });
                }
        }
    }

    // ------------------------------------------------------------------ wall decor

    private static readonly Dictionary<string, string[]> WallSets = new()
    {
        ["tavern_common_room"] = new[] { "banner", "shield", "bottles", "pegs", "banner2", "shelf" },
        ["kitchen"] = new[] { "bottles", "pegs", "shelf", "bottles" },
        ["storage"] = new[] { "shelf", "pegs", "rope" },
        ["cellar"] = new[] { "shelf", "rope", "bottles" },
        ["bedroom"] = new[] { "pegs", "shelf", "banner2" },
        ["dining_room"] = new[] { "banner", "shield", "banner2", "bottles" },
        ["hall"] = new[] { "banner", "shield", "banner2" },
        ["study"] = new[] { "books", "shelf", "banner2" },
        ["library"] = new[] { "books", "books", "shelf" },
        ["shop_floor"] = new[] { "shelf", "bottles", "pegs" },
        ["workshop"] = new[] { "pegs", "shelf", "rope" },
        ["entrance"] = new[] { "pegs", "banner2" },
        [""] = new[] { "shelf", "pegs", "banner2" },
    };

    private void WallDecor(Dictionary<int, MapObject> occ)
    {
        var inWall = new HashSet<int>();
        foreach (var o in _map.Objects)
            if (o.Tags.Contains("in_wall")) foreach (var c in o.Cells()) if (_map.InBounds(c)) inWall.Add(_map.Index(c));
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (!LiveWall(x, y) || inWall.Contains(y * W + x)) continue;
                for (int d = 0; d < 4; d++)
                {
                    int fx = x + Dirs[d].X, fy = y + Dirs[d].Y;
                    if (!In(fx, fy) || T(fx, fy).Kind != TileKind.Floor) continue;
                    if (_doorCells!.Contains(fy * W + fx)) continue;
                    occ.TryGetValue(fy * W + fx, out var here);
                    if (here != null && (here.Tags.Contains("wall_mounted") || here.Kind is "fireplace" or "wardrobe" or "bookshelf" or "pantry_shelf" or "cupboard" or "shelf" or "notice_board" or "weapon_rack" or "armor_stand" or "oven" or "forge")) continue;
                    // the wall must run straight here: neighbours along the wall are wall cells too
                    int lx = x + Dirs[(d + 1) % 4].X, ly = y + Dirs[(d + 1) % 4].Y, rx = x + Dirs[(d + 3) % 4].X, ry = y + Dirs[(d + 3) % 4].Y;
                    if (!LiveWall(lx, ly) && !LiveWall(rx, ry)) continue;
                    uint hs = Hash.U(x * 4 + d, y, _seed ^ 0xDEC0u);
                    bool nearBar = false;
                    for (int by = -1; by <= 1 && !nearBar; by++)
                        for (int bx = -1; bx <= 1; bx++)
                            if (In(fx + bx, fy + by) && occ.TryGetValue((fy + by) * W + fx + bx, out var nb) && nb.Kind is "bar_counter" or "keg") { nearBar = true; break; }
                    if (!nearBar && Hash.F(hs) > 0.34f) continue;
                    string zone = ZoneKindAt(fx, fy);
                    var set = WallSets.TryGetValue(zone, out var ws) ? ws : WallSets[""];
                    string pick = nearBar ? "bottles" : set[(int)(Hash.U(hs ^ 5u) % (uint)set.Length)];
                    bool tall = here != null && here.BlocksMove;   // furniture stands in front: keep decor above it
                    var holder = new Node3D { Name = $"WallDecor_{x}_{y}_{d}" };
                    holder.Position = new Vector3((x + 0.5f) * S + Dirs[d].X * (WallHalf + 0.012f), _view.CellY![fy * W + fx], (y + 0.5f) * S + Dirs[d].Y * (WallHalf + 0.012f));
                    holder.Rotation = new Vector3(0, YawFacingAwayFrom((d + 2) % 4), 0);
                    if (!BuildWallPiece(holder, pick, hs, tall)) { holder.Free(); continue; }
                    _dressRoot.AddChild(holder);
                    _view.CutProps.Add(new LevelView.CutProp { Node = holder, Sides = WallSides(x, y), BaseY = holder.Position.Y, Fade = true, Hide = true });
                }
            }
    }

    /// <summary>Builds one wall piece in a frame whose +Z points into the room and whose origin is on the wall face at floor level.</summary>
    private bool BuildWallPiece(Node3D holder, string pick, uint hs, bool high)
    {
        float lift = high ? 0.35f : 0f;
        switch (pick)
        {
            case "banner":
            case "banner2":
            {
                var n = InstanceKit(pick == "banner" ? "props/Banner_1" : "props/Banner_2", 1.15f, false, false, null);
                if (n == null) return false;
                n.Position = new Vector3(0, 2.55f, 0.06f);
                SetShadows(n, false);
                holder.AddChild(n);
                return true;
            }
            case "shield":
            {
                var n = InstanceKit("props/Shield_Wooden", 1.1f, false, false, null);
                if (n == null) return false;
                n.Position = new Vector3(0, 1.9f + lift, 0.07f);
                n.Rotation = new Vector3(0, 0, (Hash.F(hs ^ 9u) - 0.5f) * 0.2f);
                SetShadows(n, false);
                holder.AddChild(n);
                return true;
            }
            case "bottles":
            case "shelf":
            case "books":
            {
                string scene = pick == "bottles" ? "props/Shelf_Small_Bottles" : Hash.F(hs ^ 11u) < 0.5f ? "props/Shelf_Simple" : "props/Shelf_Arch";
                var n = InstanceKit(scene, 1.2f, false, false, null);
                if (n == null) return false;
                n.Position = new Vector3(0, 1.5f + lift, 0.17f);
                SetShadows(n, false);
                holder.AddChild(n);
                if (pick != "bottles")
                {
                    // something on the shelf: a few books, a small bottle group, a pot
                    string[] onShelf = pick == "books" ? new[] { "props/BookGroup_Small_1", "props/BookGroup_Small_2", "props/Book_Stack_1", "props/BookGroup_Small_3" }
                        : new[] { "props/SmallBottles_1", "props/Pot_1", "props/BookGroup_Small_2", "props/Vase_2", "props/Mug" };
                    var item = InstanceKit(onShelf[(int)(Hash.U(hs ^ 13u) % (uint)onShelf.Length)], 0.9f, true, false, null);
                    if (item != null) { item.Position += new Vector3((Hash.F(hs ^ 14u) - 0.5f) * 0.4f, 1.56f + lift, 0.2f); SetShadows(item, false); holder.AddChild(item); }
                }
                return true;
            }
            case "pegs":
            {
                var n = InstanceKit("props/Peg_Rack", 1.15f, false, false, null);
                if (n == null) return false;
                n.Position = new Vector3(0, 1.75f + lift * 0.5f, 0.05f);
                SetShadows(n, false);
                holder.AddChild(n);
                return true;
            }
            case "rope":
            {
                var n = InstanceKit(Hash.F(hs ^ 15u) < 0.5f ? "props/Rope_1" : "props/Rope_3", 1.1f, false, false, null);
                if (n == null) return false;
                n.Position = new Vector3(0, 1.6f + lift, 0.1f);
                n.Rotation = new Vector3(Mathf.Pi / 2, 0, 0);
                SetShadows(n, false);
                holder.AddChild(n);
                return true;
            }
        }
        return false;
    }

    // ------------------------------------------------------------------ rugs and air

    private void TableRugs(Dictionary<int, MapObject> occ)
    {
        var rugCells = new HashSet<int>();
        foreach (var o in _map.Objects)
            if (o.Tags.Contains("floor_cover")) foreach (var c in o.Cells()) if (_map.InBounds(c)) rugCells.Add(_map.Index(c));
        foreach (var o in _map.Objects)
        {
            bool hearth = o.Kind == "fireplace";
            if (o.Kind != "round_table" && o.Kind != "bed" && !hearth) continue;
            uint os = Hash.Str(o.Id) ^ _seed ^ 0x2096u;
            if (!hearth && Hash.F(os) > (o.Kind == "bed" ? 0.6f : 0.45f)) continue;
            if (!_view.ObjectNodes.TryGetValue(o.Id, out var node)) continue;
            if (rugCells.Contains(_map.Index(o.Pos))) continue;
            var pb = new PropBuilder(os, hearth ? 2.6f : 3.0f, hearth ? 1.8f : 3.0f, _q) { Arg = hearth || Hash.F(os ^ 3u) < 0.35f ? "fur" : null, Theme = _theme, Indoor = true };
            ProcProps.Build("rug", pb);
            var rug = pb.Finish("rug");
            SetShadows(rug, false);
            var centre = node.Position;
            if (hearth)
            {
                // in front of the hearth: the fireplace stands with its back to the nearest wall
                for (int d = 0; d < 4; d++)
                    if (IsSolid(o.Pos.X + Dirs[d].X, o.Pos.Y + Dirs[d].Y)) { centre -= new Vector3(Dirs[d].X, 0, Dirs[d].Y) * (S * 0.95f); break; }
                rug.Rotation = new Vector3(0, Hash.F(os ^ 4u) < 0.5f ? 0 : Mathf.Pi / 2, 0);
            }
            else rug.Rotation = new Vector3(0, (Hash.F(os ^ 4u) - 0.5f) * 0.5f, 0);
            rug.Position = new Vector3(centre.X, _view.GroundHeight(centre.X, centre.Z) + 0.004f, centre.Z);
            _dressRoot.AddChild(rug);
        }
    }

    /// <summary>Slow dust in the air of the larger rooms; it only shows where light catches it.</summary>
    private void RoomMotes()
    {
        int n = 0;
        foreach (var z in _map.Zones)
        {
            if (z.W * z.H < 30 || n >= 6) continue;
            n++;
            var motes = Fx.Motes(Mathf.Min(z.W, z.H) * S * 0.42f, 2.2f, new Color(1f, 0.86f, 0.62f), _q, 26, R(z.X, z.Y, 71) * 10f, 0.9f);
            motes.Position = new Vector3((z.X + z.W * 0.5f) * S, 0.5f, (z.Y + z.H * 0.5f) * S);
            _dressRoot.AddChild(motes);
        }
    }
}
