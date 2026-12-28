using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World;

public class MapValidatorTests
{
    private static (LocationMap Map, LocationSpec Spec) Good(string kind = "dungeon", ulong seed = 5)
    {
        var (map, report) = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        return (map, report.EffectiveSpec!);
    }

    private static MapObject Boulder(GridPos p) => new() { Id = "test_boulder", Kind = "boulder", Name = "boulder", Pos = p, BlocksMove = true };

    /// <summary>Two rooms joined by a one-cell-wide corridor; party on the left, exit on the right.</summary>
    private static LocationMap TwoRooms()
    {
        string[] rows =
        {
            "###############",
            "#....#####....#",
            "#....#####....#",
            "#.............#",
            "#....#####....#",
            "#....#####....#",
            "###############",
        };
        var map = new LocationMap("two_rooms", rows[0].Length, rows.Length);
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
                map.At(new GridPos(x, y)).Kind = rows[y][x] == '#' ? TileKind.Wall : TileKind.Floor;
        for (int k = 0; k < 4; k++) map.Spawns.Add(new SpawnPoint { Id = $"p{k}", Tag = "party", Pos = new GridPos(1 + k % 2, 2 + k / 2) });
        map.Exits.Add(new MapExit { Id = "out", Cells = { new GridPos(13, 3) } });
        return map;
    }

    [Fact]
    public void A_prop_blocking_a_one_wide_corridor_is_reported()
    {
        var map = TwoRooms();
        Assert.Empty(MapValidator.Validate(map));
        // Clutter in the corridor is fine; a boulder is not.
        map.Objects.Add(new MapObject { Id = "bones", Kind = "bones", Pos = new GridPos(7, 3) });
        Assert.Empty(MapValidator.Validate(map));
        map.Objects.Add(Boulder(new GridPos(8, 3)));
        var issues = MapValidator.Validate(map);
        Assert.Contains(issues, i => i.Contains("cut off") && i.Contains("chokepoint"));
        Assert.Contains(issues, i => i.Contains("exit out is unreachable"));
        // A boulder in the open room blocks nothing.
        map.Objects[^1].Pos = new GridPos(11, 2);
        Assert.Empty(MapValidator.Validate(map));
        // A closed door in the corridor is passable; a locked one gates the far side and must be flagged.
        var door = new MapObject { Id = "d", Kind = "door", Pos = new GridPos(8, 3), BlocksMove = true, BlocksSight = true, Tags = { "door" } };
        map.Objects.Add(door);
        Assert.Empty(MapValidator.Validate(map));
        door.SetFlag("locked", true);
        Assert.Contains(MapValidator.Validate(map), i => i.Contains("exit out") && i.Contains("not flagged"));
        map.Exits[0].Locked = true;
        Assert.Empty(MapValidator.Validate(map));
    }

    [Fact]
    public void Blocking_a_doorway_an_exit_or_a_spawn_is_reported()
    {
        var (map, spec) = Good();
        var door = map.Objects.First(o => o.Tags.Contains("door"));
        map.Objects.Add(Boulder(door.Pos));
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("doorway"));
        map.Objects.RemoveAt(map.Objects.Count - 1);

        map.Objects.Add(Boulder(map.Spawns.First(s => s.ReservedFor == null && s.Tag != "party").Pos));
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("spawn"));
        map.Objects.RemoveAt(map.Objects.Count - 1);

        var forest = Good("forest");
        forest.Map.Objects.Add(Boulder(forest.Map.Exits[0].Cells[0]));
        Assert.Contains(MapValidator.Validate(forest.Map, forest.Spec), i => i.Contains("exit"));
    }

    [Fact]
    public void Missing_zones_occupants_and_exits_are_reported_against_the_spec()
    {
        var spec = WorldTestKit.Spec("dungeon", "medium", ("a", "entrance"), ("b", "hall"));
        spec.Zones[1].Occupants.Add("ogre");
        spec.Exits.Add(new ExitSpec { Id = "out", Kind = "door", Side = "n" });
        var (map, report) = WorldTestKit.Gen(spec, 3);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));

        var extra = Json.Clone(report.EffectiveSpec!);
        extra.Zones.Add(new ZoneSpec { Id = "ghost_zone", Kind = "room" });
        extra.Zones[1].Occupants.Add("nobody");
        extra.Exits.Add(new ExitSpec { Id = "ghost_exit" });
        var issues = MapValidator.Validate(map, extra);
        Assert.Contains(issues, i => i.Contains("'ghost_zone' is missing"));
        Assert.Contains(issues, i => i.Contains("'nobody'"));
        Assert.Contains(issues, i => i.Contains("'ghost_exit' is missing"));

        map.Spawns.Single(s => s.ReservedFor == "ogre").ZoneId = "a";
        Assert.Contains(MapValidator.Validate(map, report.EffectiveSpec), i => i.Contains("'ogre' is not in zone 'b'"));
    }

    [Fact]
    public void An_unflagged_locked_door_on_the_only_route_is_reported_and_a_flag_clears_it()
    {
        var spec = WorldTestKit.Spec("dungeon", "medium", ("a", "entrance"), ("b", "hall"), ("v", "treasury"));
        spec.Zones[2].Tags.Add("locked");
        var (map, report) = WorldTestKit.Gen(spec, 3);
        var vault = map.Zones.Find(z => z.Id == "v")!;
        Assert.Contains("behind_locked_door", vault.Tags);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        vault.Tags.Clear();
        Assert.Contains(MapValidator.Validate(map, report.EffectiveSpec), i => i.Contains("zone v") && i.Contains("not flagged"));
        foreach (var d in map.Objects.Where(o => o.Flag("locked"))) d.SetFlag("locked", false);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
    }

    [Fact]
    public void Party_spawn_requirements_are_checked()
    {
        var (map, spec) = Good();
        var party = map.Spawns.Where(s => s.Tag == "party").ToList();
        map.Spawns.Remove(party[0]);
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("party spawn points"));
        map.Spawns.Add(party[0]);
        // Wall the party in.
        foreach (var s in party)
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    var p = new GridPos(s.Pos.X + dx, s.Pos.Y + dy);
                    if (map.InBounds(p) && !party.Any(q => q.Pos == p)) map.At(p).Kind = TileKind.Wall;
                }
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("free cells near the party"));
    }

    [Fact]
    public void Structural_corruption_is_reported_without_throwing()
    {
        var (map, spec) = Good();
        map.Tiles[10].Zone = 999;
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("zone index"));
        map.Tiles[10].Zone = -1;
        map.Objects.Add(new MapObject { Id = "far", Kind = "rock", Pos = new GridPos(-5, 3), BlocksMove = true });
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("outside the map"));
        map.Objects.RemoveAt(map.Objects.Count - 1);
        map.Exits.Clear();
        Assert.Contains(MapValidator.Validate(map, spec), i => i.Contains("no exits"));
        Assert.Contains(MapValidator.Validate(new LocationMap("x", 10, 10) { Tiles = new Tile[3] }), i => i.Contains("tiles length"));
    }

    // ------------------------------------------------------------------ spatial services on generated maps

    [Theory]
    [MemberData(nameof(MapGeneratorTests.Kinds), MemberType = typeof(MapGeneratorTests))]
    public void Pathfinder_reaches_every_exit_zone_and_reserved_spawn(string kind)
    {
        for (ulong seed = 1; seed <= 5; seed++)
        {
            var spec = WorldTestKit.RandomSpec(kind, "medium", seed + 300);
            var (map, _) = WorldTestKit.Gen(spec, seed);
            var grid = MapGrid.Build(map);
            var options = new PathOptions { ThroughClosedDoors = true, ThroughLockedDoors = true };
            var start = map.Spawns.First(s => s.Tag == "party").Pos;
            foreach (var exit in map.Exits)
                Assert.True(exit.Cells.Any(c => c == start || Pathfinder.FindPath(grid, start, c, options).Found), $"{kind}/{seed}: no path to exit {exit.Id}");
            foreach (var spawn in map.Spawns.Where(s => s.ReservedFor != null))
                Assert.True(Pathfinder.FindPath(grid, start, spawn.Pos, options).Found, $"{kind}/{seed}: no path to {spawn.ReservedFor}");
            foreach (var zone in map.Zones)
                Assert.True(WorldTestKit.ZoneCells(map, zone.Id).Any(c => c == start || Pathfinder.FindPath(grid, start, c, options).Found), $"{kind}/{seed}: no path into zone {zone.Id}");
        }
    }

    [Theory]
    [MemberData(nameof(MapGeneratorTests.Kinds), MemberType = typeof(MapGeneratorTests))]
    public void Describer_sight_and_light_work_on_generated_maps(string kind)
    {
        var (map, _) = WorldTestKit.Gen(WorldTestKit.Spec(kind), 12);
        var viewer = map.Spawns.First(s => s.Tag == "party").Pos;
        var visible = Sight.FieldOfView(map, viewer, 60);
        Assert.Contains(viewer, visible);
        Assert.True(visible.Count > 8);
        Assert.True(Sight.MarkExplored(map, visible) > 0);
        string text = MapDescriber.Describe(map, viewer, visible);
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.Contains(map.Name, text);
        var levels = LightModel.ComputeAll(map, new[] { (viewer, 20) });
        Assert.Equal(LightLevel.Bright, levels[map.Index(viewer)]);
    }

    // ------------------------------------------------------------------ ASCII

    [Fact]
    public void Ascii_render_has_one_row_per_map_row_and_a_legend()
    {
        var (map, _) = Good();
        string text = MapAscii.Render(map);
        var lines = text.TrimEnd('\n').Split('\n');
        Assert.Equal(map.Height + 1, lines.Length);
        Assert.StartsWith("Legend:", lines[^1]);
        Assert.All(lines.Take(map.Height), l => Assert.True(l.Length <= map.Width));
        Assert.Equal(4, text.Take(text.IndexOf("Legend", StringComparison.Ordinal)).Count(c => c == '@'));
        Assert.Contains("# wall", lines[^1]);
        Assert.Contains("+ door", lines[^1]);
        Assert.Contains("@ party spawn", lines[^1]);
    }

    [Fact]
    public void Ascii_markers_overlay_and_options_trim_output()
    {
        var (map, _) = Good();
        var cell = map.Spawns.First(s => s.Tag == "party").Pos;
        string text = MapAscii.Render(map, new Dictionary<GridPos, char> { [cell] = 'X', [new GridPos(-3, 0)] = 'Q' }, legend: false, spawns: false);
        var lines = text.TrimEnd('\n').Split('\n');
        Assert.Equal(map.Height, lines.Length);
        Assert.Equal('X', lines[cell.Y][cell.X]);
        Assert.DoesNotContain('@', text);
        Assert.DoesNotContain('Q', text);
        string zones = MapAscii.Render(map, zones: true);
        foreach (var z in map.Zones) Assert.Contains($"Zone {z.Id} [{z.Kind}]", zones);
    }

    [Fact]
    public void Ascii_shows_terrain_of_outdoor_maps()
    {
        var spec = WorldTestKit.Spec("forest");
        spec.Features.Add("river");
        spec.Features.Add("bridge");
        string text = MapAscii.Render(WorldTestKit.Gen(spec, 5).Map);
        Assert.Contains('%', text);
        Assert.Contains('T', text);
        Assert.Contains('W', text);
        Assert.Contains('~', text);
        Assert.Contains("thicket", text);
    }
}
