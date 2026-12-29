using System.Collections.Generic;
using System.Linq;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.World;
using DmGame.UI.Models;

namespace DmGame.Game;

/// <summary>
/// The map the 3D client is allowed to build. Terrain and zones come from the session's map (unexplored ground is
/// covered by the fog of war); objects are only the public, non-hidden ones with public state; exits are only the
/// non-hidden ones. Hidden objects, traps that have not been found and contents are never copied, so they are
/// never instantiated. Creatures are not part of the map at all: they come from the view.
/// </summary>
public static class ClientMap
{
    static readonly HashSet<string> PublicState = new() { "open", "locked", "lit", "broken", "looted" };

    public static LocationMap Project(LocationMap map, SceneView view)
    {
        var seen = view.Objects.ToDictionary(o => o.Id);
        var copy = new LocationMap
        {
            Id = map.Id, Name = map.Name, Kind = map.Kind, Theme = map.Theme, Description = map.Description, Width = map.Width, Height = map.Height,
            Tiles = (Tile[])map.Tiles.Clone(), Zones = map.Zones, Ambience = map.Ambience, CosmeticSeed = map.CosmeticSeed, Explored = (bool[])view.Explored.Clone(),
        };
        foreach (var o in map.Objects)
        {
            if (o.Flag("hidden")) continue;
            if (seen.TryGetValue(o.Id, out var pub)) { copy.Objects.Add(pub); continue; }
            var c = new MapObject
            {
                Id = o.Id, Kind = o.Kind, Name = o.Name, Pos = o.Pos, W = o.W, H = o.H, Rot = o.Rot, BlocksMove = o.BlocksMove, BlocksSight = o.BlocksSight,
                Cover = o.Cover, LightRadius = o.LightRadius, LightColor = o.LightColor, Tags = o.Tags.Where(t => t != "trap").ToList(),
            };
            foreach (var (k, v) in o.State) if (PublicState.Contains(k)) c.State[k] = v;
            copy.Objects.Add(c);
        }
        foreach (var e in map.Exits) if (!e.Hidden) copy.Exits.Add(e);
        return copy;
    }

    public static MinimapVm Minimap(SceneView v, IReadOnlyList<float> cameraFootprint)
    {
        int n = v.Width * v.Height;
        var sight = new byte[n]; var terrain = new byte[n];
        for (int i = 0; i < n && i < v.Tiles.Length; i++)
        {
            sight[i] = (byte)(v.Visible[i] ? CellSight.Visible : v.Explored[i] ? CellSight.Explored : CellSight.Unexplored);
            var t = v.Tiles[i];
            string surface = t.Surface.ToString().ToLowerInvariant();
            terrain[i] = (byte)(t.Kind switch
            {
                TileKind.Wall or TileKind.Void => CellTerrain.Wall,
                TileKind.ShallowWater or TileKind.DeepWater => surface.Contains("ice") ? CellTerrain.Ice : CellTerrain.Water,
                TileKind.Floor => surface.Contains("ice") || surface.Contains("snow") ? CellTerrain.Ice : surface.Contains("road") || surface.Contains("cobble") || surface.Contains("path") ? CellTerrain.Road
                    : surface.Contains("wood") || surface.Contains("plank") ? CellTerrain.Wood : (t.Flags & TileFlags.Difficult) != 0 ? CellTerrain.Rough : CellTerrain.Floor,
                _ => CellTerrain.Wall,
            });
        }
        var markers = new List<MapMarkerVm>();
        foreach (var e in v.Exits) if (e.Cells.Count > 0) markers.Add(new MapMarkerVm(MarkerKind.Exit, e.Cells[0].X + 0.5f, e.Cells[0].Y + 0.5f, e.Label, e.Id));
        foreach (var o in v.Objects) if (o.Kind.Contains("door")) markers.Add(new MapMarkerVm(MarkerKind.Door, o.Pos.X + 0.5f, o.Pos.Y + 0.5f, "", o.Id));
        foreach (var c in v.Creatures) if (c.HpBand != "dead") markers.Add(new MapMarkerVm(c.Attitude == "hostile" ? MarkerKind.Hostile : MarkerKind.Npc, c.Pos.X + 0.5f, c.Pos.Y + 0.5f, c.Name, c.Id));
        GridPos lead = default;
        foreach (var p in v.Party)
        {
            markers.Add(new MapMarkerVm(p.IsPlayer ? MarkerKind.Protagonist : MarkerKind.Party, p.Sheet.Pos.X + 0.5f, p.Sheet.Pos.Y + 0.5f, p.Sheet.Name, p.Sheet.Id));
            if (p.IsLeader) lead = p.Sheet.Pos;
        }
        return new MinimapVm(v.LocationName, v.Width, v.Height, sight, terrain, markers, cameraFootprint, lead.X + 0.5f, lead.Y + 0.5f, Adapters.When(v.WorldMinutes));
    }
}
