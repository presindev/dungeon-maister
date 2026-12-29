using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World;

public class MapGeneratorTests
{
    private static WorldCatalog Cat => WorldTestKit.Catalog;
    public static IEnumerable<object[]> Kinds() => WorldTestKit.KindData();

    // ------------------------------------------------------------------ determinism

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Same_spec_and_seed_give_identical_serialised_maps(string kind)
    {
        foreach (ulong seed in new ulong[] { 1, 99 })
        {
            var a = WorldTestKit.Gen(WorldTestKit.RandomSpec(kind, "medium", seed), seed).Map;
            var b = WorldTestKit.Gen(WorldTestKit.RandomSpec(kind, "medium", seed), seed).Map;
            Assert.Equal(Json.Serialize(a), Json.Serialize(b));
        }
    }

    [Fact]
    public void Generation_takes_exactly_two_draws_from_the_callers_stream()
    {
        foreach (string kind in new[] { "dungeon", "forest", "tavern" })
        {
            var rng = new Rng(5);
            MapGenerator.Generate(WorldTestKit.Spec(kind), rng, Cat);
            Assert.Equal(2, rng.Draws);
        }
    }

    [Fact]
    public void The_input_spec_is_not_modified()
    {
        var spec = new LocationSpec { Id = "x", Kind = "Dungeon", Features = { "volcano" } };
        string before = Json.Serialize(spec);
        WorldTestKit.Gen(spec, 3);
        Assert.Equal(before, Json.Serialize(spec));
    }

    // ------------------------------------------------------------------ variety

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Different_seeds_give_structurally_different_layouts(string kind)
    {
        var spec = WorldTestKit.Spec(kind);
        var prints = new HashSet<string>();
        for (ulong seed = 1; seed <= 50; seed++) prints.Add(MapValidator.Fingerprint(WorldTestKit.Gen(spec, seed).Map));
        Assert.True(prints.Count >= 45, $"{kind}: only {prints.Count}/50 distinct layouts");
    }

    [Fact]
    public void Fingerprint_ignores_cosmetics_but_sees_structure()
    {
        var map = WorldTestKit.Gen(WorldTestKit.Spec("dungeon"), 8).Map;
        string before = MapValidator.Fingerprint(map);
        map.Tiles[0].Variant ^= 0x55;
        map.Objects.RemoveAll(o => o.Kind == "cobweb");
        Assert.Equal(before, MapValidator.Fingerprint(map));
        var zoneCell = WorldTestKit.ZoneCells(map, map.Zones[0].Id);
        foreach (var c in zoneCell) map.At(c).Kind = TileKind.Wall;
        Assert.NotEqual(before, MapValidator.Fingerprint(map));
    }

    // ------------------------------------------------------------------ validity sweep

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Two_hundred_random_specs_per_size_are_all_valid(string kind)
    {
        int fallbacks = 0, total = 0;
        foreach (string size in new[] { "small", "medium", "large" })
        {
            for (ulong seed = 1; seed <= 200; seed++)
            {
                var spec = WorldTestKit.RandomSpec(kind, size, seed);
                var (map, report) = WorldTestKit.Gen(spec, seed * 31 + 7);
                total++;
                Assert.True(report.Ok, $"{kind}/{size}/{seed}: {string.Join("; ", report.RemainingIssues)}");
                var issues = MapValidator.Validate(map, report.EffectiveSpec);
                Assert.True(issues.Count == 0, $"{kind}/{size}/{seed}: {string.Join("; ", issues)}");
                Assert.Equal(kind, map.Kind);
                Assert.Equal(map.Width * map.Height, map.Tiles.Length);
                if (report.UsedFallback) fallbacks++;
            }
        }
        Assert.True(fallbacks <= total / 50, $"{kind}: {fallbacks}/{total} maps needed the fallback layout");
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Default_specs_never_need_retries_often(string kind)
    {
        int attempts = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var (_, report) = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed);
            Assert.False(report.UsedFallback, $"{kind}/{seed} fell back: {string.Join(" | ", report.RejectedAttempts)}");
            attempts += report.Attempts;
        }
        Assert.True(attempts <= 60, $"{kind}: {attempts} attempts for 40 maps");
    }

    // ------------------------------------------------------------------ guarantees

    private static LocationSpec StorySpec(string kind)
    {
        var spec = new LocationSpec { Id = "story", Name = "The Place", Kind = kind, Size = "medium" };
        spec.Zones.Add(new ZoneSpec { Id = "start", Name = "Way In", Kind = "entrance", Size = "small" });
        spec.Zones.Add(new ZoneSpec { Id = "mid", Name = "Middle", Kind = "storage", Occupants = { "npc_quartermaster" }, Props = { "chest", "lever" } });
        spec.Zones.Add(new ZoneSpec { Id = "goal", Name = "The End", Kind = "boss_chamber", Size = "large", Occupants = { "boss_ogre", "minion_1", "minion_2" } });
        spec.Exits.Add(new ExitSpec { Id = "in", Kind = "door", Side = "s", Label = "The way in" });
        spec.Exits.Add(new ExitSpec { Id = "down", Kind = "stairs_down", ZoneId = "goal", ToLocationId = "level_2" });
        return spec;
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Requested_zones_occupants_and_exits_always_exist(string kind)
    {
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var (map, report) = WorldTestKit.Gen(StorySpec(kind), seed);
            Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
            foreach (string id in new[] { "start", "mid", "goal" })
            {
                var zone = map.Zones.Find(z => z.Id == id);
                Assert.NotNull(zone);
                Assert.True(WorldTestKit.ZoneCells(map, id).Count >= 6, $"{kind}/{seed}: zone {id} too small");
            }
            Assert.Equal("The End", map.Zones.Find(z => z.Id == "goal")!.Name);
            foreach (string who in new[] { "npc_quartermaster", "boss_ogre", "minion_1", "minion_2" })
            {
                var spawn = map.Spawns.Single(s => s.ReservedFor == who);
                string zoneId = who == "npc_quartermaster" ? "mid" : "goal";
                Assert.Equal(zoneId, spawn.ZoneId);
                Assert.Equal(zoneId, map.ZoneAt(spawn.Pos)?.Id);
                Assert.True(map.IsWalkable(spawn.Pos));
            }
            Assert.Equal("boss", map.Spawns.Single(s => s.ReservedFor == "boss_ogre").Tag);
            var down = map.Exits.Single(e => e.Id == "down");
            Assert.Equal("level_2", down.ToLocationId);
            Assert.Equal("goal", map.ZoneAt(down.Cells[0])?.Id);
            Assert.Contains(map.Objects, o => o.Kind == "stairs_down" && o.State.GetValueOrDefault("exit") == "down");
            Assert.Equal("The way in", map.Exits.Single(e => e.Id == "in").Label);
        }
    }

    [Theory]
    [InlineData("dungeon")] [InlineData("crypt")] [InlineData("mine")] [InlineData("cave")] [InlineData("ruin")]
    public void Requested_props_are_placed_in_their_zone(string kind)
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var (map, _) = WorldTestKit.Gen(StorySpec(kind), seed);
            int mid = WorldTestKit.ZoneIndex(map, "mid");
            Assert.Contains(map.Objects, o => o.Kind == "lever" && map.Tiles[map.Index(o.Pos)].Zone == mid);
            Assert.Contains(map.Objects, o => o.Kind == "chest" && map.Tiles[map.Index(o.Pos)].Zone == mid);
        }
    }

    [Theory]
    [InlineData("dungeon", 30)] [InlineData("crypt", 30)] [InlineData("cave", 26)] [InlineData("temple", 30)] [InlineData("mine", 30)]
    public void Goal_zones_lie_farther_from_the_arrival_than_ordinary_ones(string kind, int atLeast)
    {
        int farther = 0, runs = 40;
        for (ulong seed = 1; seed <= (ulong)runs; seed++)
        {
            var (map, _) = WorldTestKit.Gen(StorySpec(kind), seed);
            var arrival = map.Exits.Single(e => e.Id == "in").Cells[0];
            var grid = MapGrid.Build(map);
            var options = new PathOptions { ThroughClosedDoors = true, ThroughLockedDoors = true };
            int Walk(string zone) => Pathfinder.FindPathAdjacent(grid, arrival, map.Zones.Find(z => z.Id == zone)!.Center, options) is { Found: true } p ? p.CostFeet : map.Zones.Find(z => z.Id == zone)!.Center.DistanceFeet(arrival);
            if (Walk("goal") > Walk("mid")) farther++;
        }
        Assert.True(farther >= atLeast, $"{kind}: goal farther than the middle zone in only {farther}/{runs} maps");
    }

    [Theory]
    [InlineData("dungeon")] [InlineData("cave")] [InlineData("forest")] [InlineData("village")] [InlineData("ruin")] [InlineData("swamp")] [InlineData("sewer")]
    public void Edge_exits_open_on_the_requested_side(string kind)
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var spec = WorldTestKit.Spec(kind);
            spec.Exits.Add(new ExitSpec { Id = "north", Kind = "path", Side = "north" });
            spec.Exits.Add(new ExitSpec { Id = "east", Kind = "path", Side = "e" });
            spec.Exits.Add(new ExitSpec { Id = "south", Kind = "path", Side = "S" });
            spec.Exits.Add(new ExitSpec { Id = "west", Kind = "path", Side = "left" });
            var (map, report) = WorldTestKit.Gen(spec, seed);
            Assert.False(report.UsedFallback);
            Assert.All(map.Exits.Single(e => e.Id == "north").Cells, c => Assert.Equal(0, c.Y));
            Assert.All(map.Exits.Single(e => e.Id == "south").Cells, c => Assert.Equal(map.Height - 1, c.Y));
            Assert.All(map.Exits.Single(e => e.Id == "west").Cells, c => Assert.Equal(0, c.X));
            Assert.All(map.Exits.Single(e => e.Id == "east").Cells, c => Assert.Equal(map.Width - 1, c.X));
        }
    }

    [Theory]
    [InlineData("tavern", "s")] [InlineData("manor", "n")] [InlineData("house", "e")] [InlineData("tower", "w")] [InlineData("shop", "s")]
    public void Building_street_doors_face_the_requested_side(string kind, string side)
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var spec = WorldTestKit.Spec(kind);
            spec.Exits.Add(new ExitSpec { Id = "front", Kind = "door", Side = side });
            var (map, _) = WorldTestKit.Gen(spec, seed);
            var exit = map.Exits.Single(e => e.Id == "front");
            var door = map.Objects.Single(o => o.State.GetValueOrDefault("exit") == "front");
            Assert.Contains("door", door.Tags);
            GridPos outward = side switch { "n" => new(0, -1), "s" => new(0, 1), "e" => new(1, 0), _ => new(-1, 0) };
            Assert.Contains(door.Pos + outward, exit.Cells);
            // The doorstep is outside: not roofed, no zone; behind the door is a room.
            Assert.Equal(-1, map.Tiles[map.Index(door.Pos + outward)].Zone);
            Assert.True(map.Tiles[map.Index(door.Pos - outward)].Zone >= 0);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Party_arrives_as_a_cluster_of_four_next_to_the_first_exit(string kind)
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var (map, _) = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed);
            var party = map.Spawns.Where(s => s.Tag == "party").ToList();
            Assert.Equal(4, party.Count);
            var arrival = map.Exits[0].Cells;
            foreach (var s in party)
            {
                Assert.True(arrival.Min(c => c.DistanceTo(s.Pos)) <= 8, $"{kind}/{seed}: party spawn {s.Pos} is far from the arrival exit");
                Assert.True(map.IsWalkable(s.Pos));
            }
        }
    }

    // ------------------------------------------------------------------ odd specs

    [Fact]
    public void Unknown_keys_are_dropped_and_reported_not_invented()
    {
        var spec = new LocationSpec
        {
            Id = "odd", Kind = "space_station", Theme = "neon", Size = "gigantic", TimeOfDay = "teatime", Weather = "meteor shower",
            Features = { "river", "black_hole", "chasm" },
            Zones =
            {
                new ZoneSpec { Id = "a", Kind = "holodeck", Props = { "laser_turret", "chest", "door" }, Size = "colossal" },
                new ZoneSpec { Id = "a", Kind = "storage" },
            },
            Exits = { new ExitSpec { Id = "e", Kind = "airlock", Side = "upwards", ZoneId = "nowhere" } },
        };
        var (map, report) = WorldTestKit.Gen(spec, 11);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        Assert.Equal("dungeon", map.Kind);
        Assert.Contains("location_kind:space_station", report.DroppedKeys);
        Assert.Contains("theme:neon", report.DroppedKeys);
        Assert.Contains("feature:black_hole", report.DroppedKeys);
        Assert.Contains("feature:river", report.DroppedKeys);          // exists, but not for dungeons
        Assert.Contains("zone_kind:holodeck", report.DroppedKeys);
        Assert.Contains("prop:laser_turret", report.DroppedKeys);
        Assert.Contains("prop:door", report.DroppedKeys);
        Assert.Contains("exit_kind:airlock", report.DroppedKeys);
        Assert.Contains("size:gigantic", report.DroppedKeys);
        Assert.DoesNotContain(map.Objects, o => Cat.FindObjectKind(o.Kind) == null);
        Assert.Equal(new[] { "a", "a_2" }, report.EffectiveSpec!.Zones.Select(z => z.Id));
        Assert.Equal("room", report.EffectiveSpec.Zones[0].Kind);
        Assert.Equal(new[] { "chasm" }, report.EffectiveSpec.Features);
        Assert.Equal("day", map.Ambience.TimeOfDay);
        Assert.Contains(report.Warnings, w => w.Contains("Duplicate zone id"));
    }

    [Fact]
    public void Empty_and_null_filled_specs_still_produce_a_playable_map()
    {
        var blank = WorldTestKit.Gen(new LocationSpec(), 1);
        Assert.Empty(MapValidator.Validate(blank.Map, blank.Report.EffectiveSpec));
        var nulls = new LocationSpec { Id = null!, Name = null!, Kind = null!, Size = null!, Features = null!, Zones = null!, Exits = null!, Mood = null!, TimeOfDay = null!, Weather = null!, Description = null! };
        var (map, report) = WorldTestKit.Gen(nulls, 2);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        var holes = new LocationSpec { Kind = "forest", Zones = { null!, new ZoneSpec { Id = null!, Kind = null!, Props = null!, Occupants = null!, Tags = null!, Size = null! } }, Exits = { null!, new ExitSpec { Id = null!, Kind = null!, Side = null! } }, Features = { null!, "" } };
        var third = WorldTestKit.Gen(holes, 3);
        Assert.Empty(MapValidator.Validate(third.Map, third.Report.EffectiveSpec));
        Assert.Throws<ArgumentNullException>(() => MapGenerator.Generate(new LocationSpec(), null!, Cat));
    }

    [Theory]
    [InlineData("dungeon")] [InlineData("forest")] [InlineData("tavern")] [InlineData("village")] [InlineData("cave")]
    public void A_spec_with_far_too_many_zones_degrades_to_the_grid_layout(string kind)
    {
        var spec = WorldTestKit.Spec(kind, "small");
        for (int i = 0; i < 40; i++) spec.Zones.Add(new ZoneSpec { Id = $"z{i}", Kind = "storage", Occupants = { $"guard_{i}" } });
        for (int i = 0; i < 6; i++) spec.Exits.Add(new ExitSpec { Id = $"e{i}", Kind = "door", Side = "n" });
        var (map, report) = WorldTestKit.Gen(spec, 5);
        Assert.True(report.UsedFallback);
        Assert.Equal("fallback", report.Family);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        Assert.Equal(40, map.Zones.Count(z => z.Id.StartsWith('z')));
        Assert.Equal(40, map.Spawns.Count(s => s.ReservedFor != null));
        Assert.Equal(6, map.Exits.Count);
        Assert.Contains(report.Warnings, w => w.Contains("simple grid layout"));
    }

    [Theory]
    [InlineData("dungeon")] [InlineData("tavern")] [InlineData("forest")] [InlineData("cave")] [InlineData("village")]
    public void A_crowd_of_occupants_makes_the_zone_grow_instead_of_failing(string kind)
    {
        var spec = WorldTestKit.Spec(kind, "small");
        var zone = new ZoneSpec { Id = "crowd", Kind = "storage", Size = "small" };
        for (int i = 0; i < 30; i++) zone.Occupants.Add($"goblin_{i}");
        zone.Occupants.Add("goblin_0"); // duplicate
        spec.Zones.Add(zone);
        var (map, report) = WorldTestKit.Gen(spec, 9);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        Assert.Equal(30, map.Spawns.Count(s => s.ReservedFor != null && s.ZoneId == "crowd"));
        Assert.Equal(30, map.Spawns.Where(s => s.ReservedFor != null).Select(s => s.Pos).Distinct().Count());
    }

    [Fact]
    public void Twenty_zones_in_a_small_dungeon_enlarge_the_map_and_say_so()
    {
        var spec = WorldTestKit.Spec("dungeon", "small");
        for (int i = 0; i < 20; i++) spec.Zones.Add(new ZoneSpec { Id = $"z{i}", Kind = "barracks", Size = "large" });
        var (map, report) = WorldTestKit.Gen(spec, 4);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        Assert.True(map.Width > 30);
        Assert.Contains(report.Warnings, w => w.Contains("enlarged") || w.Contains("shrunk") || w.Contains("grid layout"));
    }

    [Fact]
    public void Sizes_scale_the_map()
    {
        int Area(string size) => Enumerable.Range(1, 10).Sum(s => { var m = WorldTestKit.Gen(WorldTestKit.Spec("dungeon", size), (ulong)s).Map; return m.Width * m.Height; });
        int small = Area("small"), medium = Area("medium"), large = Area("large");
        Assert.True(small < medium && medium < large, $"{small} {medium} {large}");
    }

    [Fact]
    public void Themes_are_kept_when_valid_and_defaulted_otherwise()
    {
        var spec = WorldTestKit.Spec("forest");
        spec.Theme = "Pine Forest";
        Assert.Equal("pine_forest", WorldTestKit.Gen(spec, 1).Map.Theme);
        spec.Theme = "bone_crypt";
        Assert.Equal("wild_forest", WorldTestKit.Gen(spec, 1).Map.Theme);
        spec.Theme = null;
        Assert.Equal("wild_forest", WorldTestKit.Gen(spec, 1).Map.Theme);
    }

    // ------------------------------------------------------------------ doors, locks, secrets

    [Theory]
    [InlineData("dungeon")] [InlineData("temple")] [InlineData("manor")] [InlineData("crypt")]
    public void Locked_and_secret_zones_get_gated_doors_and_are_flagged(string kind)
    {
        int lockedSeen = 0, secretSeen = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var spec = WorldTestKit.Spec(kind, "medium", ("hall", "hall"), ("store", "storage"), ("vault", "treasury"), ("hide", "study"));
            spec.Zones[2].Tags.Add("locked");
            spec.Zones[3].Tags.Add("secret");
            var (map, report) = WorldTestKit.Gen(spec, seed);
            Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
            if (report.UsedFallback) continue;
            var vault = map.Zones.Find(z => z.Id == "vault")!;
            var hide = map.Zones.Find(z => z.Id == "hide")!;
            if (vault.Tags.Contains("behind_locked_door")) lockedSeen++;
            if (hide.Tags.Contains("behind_locked_door")) secretSeen++;
            Assert.Contains(map.Objects, o => o.Tags.Contains("door") && o.Flag("locked"));
            Assert.Contains(map.Objects, o => o.Kind == "secret_door" && o.Flag("hidden"));
            // Nothing else became unreachable.
            Assert.DoesNotContain("behind_locked_door", map.Zones.Find(z => z.Id == "hall")!.Tags);
        }
        Assert.True(lockedSeen >= 10, $"locked vault gated in {lockedSeen}/12");
        Assert.True(secretSeen >= 10, $"secret study gated in {secretSeen}/12");
    }

    [Theory]
    [InlineData("dungeon")] [InlineData("crypt")] [InlineData("temple")] [InlineData("sewer")] [InlineData("mine")]
    public void Doors_sit_in_doorways_between_solid_walls(string kind)
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed).Map;
            var doors = map.Objects.Where(o => o.Tags.Contains("door") && !o.Tags.Contains("exit")).ToList();
            Assert.NotEmpty(doors);
            foreach (var d in doors)
            {
                foreach (var c in d.Cells())
                {
                    Assert.Equal(TileKind.Floor, map.Tiles[map.Index(c)].Kind);
                    bool ns = !WorldTestKit.IsWallLike(map, new GridPos(c.X, c.Y - 1)) && !WorldTestKit.IsWallLike(map, new GridPos(c.X, c.Y + 1));
                    bool ew = !WorldTestKit.IsWallLike(map, new GridPos(c.X - 1, c.Y)) && !WorldTestKit.IsWallLike(map, new GridPos(c.X + 1, c.Y));
                    Assert.True(ns || ew, $"{kind}/{seed}: door {d.Id} at {c} does not connect two sides");
                }
                Assert.False(d.Flag("open"));
            }
        }
    }

    [Fact]
    public void Rooms_layouts_contain_loops_not_just_a_tree()
    {
        int loops = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("dungeon", "large"), seed).Map;
            // Cyclomatic check on the walkable graph with room interiors collapsed: E - V + 1 > 0 on corridor+door cells.
            int v = 0, e = 0;
            var zoneNodes = new HashSet<int>();
            for (int i = 0; i < map.Tiles.Length; i++)
            {
                if (!map.Tiles[i].Walkable) continue;
                var p = new GridPos(i % map.Width, i / map.Width);
                int zi = map.Tiles[i].Zone;
                if (zi >= 0) { zoneNodes.Add(zi); }
                else v++;
                foreach (var d in new[] { new GridPos(1, 0), new GridPos(0, 1) })
                {
                    var n = p + d;
                    if (!map.InBounds(n) || !map.Tiles[map.Index(n)].Walkable) continue;
                    int zn = map.Tiles[map.Index(n)].Zone;
                    if (zi >= 0 && zn == zi) continue;
                    e++;
                }
            }
            v += zoneNodes.Count;
            if (e - v + 1 > 0) loops++;
        }
        Assert.True(loops >= 16, $"only {loops}/20 large dungeons have a loop");
    }

    [Fact]
    public void Room_shapes_vary_within_a_dungeon_family()
    {
        // A non-rectangular room has fewer floor cells than its bounding box.
        int shaped = 0, total = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("temple", "large"), seed).Map;
            foreach (var z in map.Zones)
            {
                total++;
                if (WorldTestKit.ZoneCells(map, z.Id).Count < z.W * z.H) shaped++;
            }
        }
        Assert.True(shaped * 5 >= total, $"only {shaped}/{total} rooms are not plain rectangles");
        Assert.True(shaped < total, "every room is irregular; plain rooms should exist too");
    }

    // ------------------------------------------------------------------ features

    private static LocationMap WithFeature(string kind, string feature, ulong seed, string size = "medium")
    {
        var spec = WorldTestKit.Spec(kind, size);
        spec.Features.Add(feature);
        var (map, report) = WorldTestKit.Gen(spec, seed);
        Assert.Empty(MapValidator.Validate(map, report.EffectiveSpec));
        Assert.Empty(report.DroppedKeys);
        return map;
    }

    [Theory]
    [InlineData("forest")] [InlineData("village")] [InlineData("road")]
    public void River_is_deep_and_spans_the_map_with_a_bridge_on_the_route(string kind)
    {
        int bridged = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WithFeature(kind, "river", seed);
            Assert.True(map.Tiles.Count(t => t.Kind == TileKind.DeepWater) >= Math.Min(map.Width, map.Height) - 6, $"{kind}/{seed}");
            if (map.Tiles.Any(t => t.Surface == Surface.Bridge)) bridged++;
        }
        Assert.True(bridged >= 5, $"{kind}: bridges in only {bridged}/10 river maps");
    }

    [Theory]
    [InlineData("dungeon", "chasm")] [InlineData("cave", "chasm")] [InlineData("dungeon", "lava_fissure")] [InlineData("cave", "lava_fissure")]
    public void Chasms_and_fissures_cut_a_chamber_and_are_bridged(string kind, string feature)
    {
        int seen = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var map = WithFeature(kind, feature, seed, "large");
            int chasm = map.Tiles.Count(t => t.Kind == TileKind.Chasm);
            if (chasm == 0) continue;
            seen++;
            Assert.Contains(map.Tiles, t => t.Surface == Surface.Bridge && t.Kind == TileKind.Floor);
            if (feature == "lava_fissure")
            {
                Assert.All(map.Tiles.Where(t => t.Kind == TileKind.Chasm), t => Assert.True(t.Surface == Surface.Lava && (t.Flags & TileFlags.Hazard) != 0));
                Assert.Contains(map.Objects, o => o.Kind == "lava_vent" && o.LightRadius > 0);
            }
        }
        Assert.True(seen >= 10, $"{feature} appeared in only {seen}/12 {kind} maps");
    }

    [Theory]
    [InlineData("forest", "pond", TileKind.ShallowWater)]
    [InlineData("forest", "lake_shore", TileKind.DeepWater)]
    [InlineData("dungeon", "flooded", TileKind.ShallowWater)]
    [InlineData("cave", "underground_stream", TileKind.ShallowWater)]
    [InlineData("cave", "pools", TileKind.ShallowWater)]
    [InlineData("forest", "stream", TileKind.ShallowWater)]
    public void Water_features_put_water_on_the_map(string kind, string feature, TileKind expected)
    {
        int seen = 0;
        for (ulong seed = 1; seed <= 10; seed++)
            if (WithFeature(kind, feature, seed).Tiles.Count(t => t.Kind == expected) >= 3) seen++;
        Assert.True(seen >= 8, $"{feature}: water in only {seen}/10 maps");
    }

    [Theory]
    [InlineData("camp", "palisade", "palisade_stake", 12)]
    [InlineData("forest", "campfire", "campfire", 1)]
    [InlineData("forest", "standing_stones", "standing_stone", 4)]
    [InlineData("forest", "graveyard", "grave", 4)]
    [InlineData("village", "market_stalls", "market_stall", 2)]
    [InlineData("village", "crop_fields", "crop_row", 4)]
    [InlineData("dungeon", "statues", "statue", 2)]
    [InlineData("dungeon", "webs", "cobweb", 3)]
    [InlineData("cave", "crystals", "crystal", 2)]
    [InlineData("cave", "mushrooms", "mushroom_cluster", 3)]
    [InlineData("ruin", "rubble", "rubble", 5)]
    [InlineData("dungeon", "traps", "pressure_plate", 0)]
    [InlineData("tavern", "well", "well", 1)]
    public void Object_features_place_their_objects(string kind, string feature, string objectKind, int atLeast)
    {
        int ok = 0;
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var map = WithFeature(kind, feature, seed);
            if (map.Objects.Count(o => o.Kind == objectKind) >= atLeast) ok++;
            if (feature == "traps")
            {
                var traps = map.Objects.Where(o => o.Tags.Contains("trap")).ToList();
                Assert.NotEmpty(traps);
                Assert.All(traps, t => Assert.True(t.Flag("hidden") && t.Flag("armed") && !t.BlocksMove));
            }
        }
        Assert.True(ok >= 7, $"{feature}: {objectKind} x{atLeast} in only {ok}/8 {kind} maps");
    }

    [Fact]
    public void Cliff_raises_a_plateau_with_rock_faces_and_ramps()
    {
        int seen = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WithFeature("forest", "cliff", seed, "large");
            if (!map.Tiles.Any(t => t.Elevation == 2 && t.Walkable)) continue;
            seen++;
            Assert.Contains(map.Tiles, t => t.Kind == TileKind.Wall && t.Surface == Surface.Rock && t.Elevation == 2);
            Assert.Contains(map.Tiles, t => t.Elevation == 1 && t.Walkable);
        }
        Assert.True(seen >= 8, $"plateau in only {seen}/10 maps");
    }

    [Fact]
    public void Fog_features_obscure_cells_and_raise_ambient_fog()
    {
        var map = WithFeature("swamp", "thick_fog", 3);
        Assert.All(map.Tiles.Where(t => t.Walkable), t => Assert.True((t.Flags & TileFlags.LightlyObscured) != 0));
        Assert.True(map.Ambience.Fog >= 0.8);
        var bank = WithFeature("forest", "fog_bank", 3);
        int obscured = bank.Tiles.Count(t => (t.Flags & TileFlags.LightlyObscured) != 0);
        Assert.InRange(obscured, 10, bank.Tiles.Length - 10);
    }

    // ------------------------------------------------------------------ light and ambience

    [Theory]
    [InlineData("dungeon")] [InlineData("crypt")] [InlineData("temple")] [InlineData("sewer")] [InlineData("manor")]
    public void Indoor_maps_are_not_uniformly_dark(string kind)
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed).Map;
            Assert.False(map.Ambience.Outdoors);
            var lights = map.Objects.Where(LightModel.IsLit).ToList();
            Assert.True(lights.Count >= 3, $"{kind}/{seed}: {lights.Count} lights");
            var levels = LightModel.ComputeAll(map, null);
            int lit = 0, walkable = 0;
            for (int i = 0; i < levels.Length; i++)
            {
                if (!map.Tiles[i].Walkable) continue;
                walkable++;
                if (levels[i] != LightLevel.Dark) lit++;
            }
            Assert.True(lit * 4 >= walkable, $"{kind}/{seed}: only {lit}/{walkable} cells have any light");
        }
    }

    [Fact]
    public void Wall_torches_hang_on_floor_cells_next_to_a_wall()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("dungeon"), seed).Map;
            foreach (var t in map.Objects.Where(o => o.Kind == "torch_wall"))
            {
                Assert.True(map.Tiles[map.Index(t.Pos)].Walkable);
                Assert.Contains(GridPos.Orthogonal, d => WorldTestKit.IsWallLike(map, t.Pos + d));
            }
        }
    }

    [Fact]
    public void A_zone_tagged_dark_has_no_lit_light_sources()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var spec = WorldTestKit.Spec("dungeon", "medium", ("a", "entrance"), ("b", "shrine"), ("c", "hall"));
            spec.Zones[1].Tags.Add("dark");
            var map = WorldTestKit.Gen(spec, seed).Map;
            int b = WorldTestKit.ZoneIndex(map, "b");
            Assert.DoesNotContain(map.Objects, o => LightModel.IsLit(o) && map.Tiles[map.Index(o.Pos)].Zone == b);
        }
    }

    [Theory]
    [InlineData("forest", "day", "bright", true)]
    [InlineData("forest", "night", "dark", true)]
    [InlineData("village", "dusk", "dim", true)]
    [InlineData("dungeon", "day", "dark", false)]
    [InlineData("tavern", "day", "bright", false)]
    [InlineData("tavern", "night", "dim", false)]
    [InlineData("cave", "night", "dark", false)]
    public void Ambience_follows_kind_and_time_of_day(string kind, string time, string light, bool outdoors)
    {
        var spec = WorldTestKit.Spec(kind);
        spec.TimeOfDay = time;
        spec.Weather = "rain";
        spec.Mood = "Eerie";
        var map = WorldTestKit.Gen(spec, 2).Map;
        Assert.Equal(light, map.Ambience.BaseLight);
        Assert.Equal(outdoors, map.Ambience.Outdoors);
        Assert.Equal(time, map.Ambience.TimeOfDay);
        Assert.Equal("rain", map.Ambience.Weather);
        Assert.Equal("eerie", map.Ambience.Mood);
        Assert.Equal(Cat.LocationKinds[kind].SoundBed, map.Ambience.SoundBed);
    }

    [Fact]
    public void Indoor_floors_are_roofed_and_village_streets_are_not()
    {
        var dungeon = WorldTestKit.Gen(WorldTestKit.Spec("dungeon"), 3).Map;
        Assert.All(dungeon.Tiles.Where(t => t.Walkable), t => Assert.True((t.Flags & TileFlags.Roofed) != 0));
        var village = WorldTestKit.Gen(WorldTestKit.Spec("village"), 3).Map;
        int tavern = village.Zones.FindIndex(z => z.Kind == "tavern_common_room");
        int square = village.Zones.FindIndex(z => z.Kind == "well_square");
        Assert.All(village.Tiles.Where(t => t.Zone == tavern && t.Walkable), t => Assert.True((t.Flags & TileFlags.Roofed) != 0));
        Assert.All(village.Tiles.Where(t => t.Zone == square || (t.Zone < 0 && t.Walkable && t.Surface == Surface.Cobble)), t => Assert.True((t.Flags & TileFlags.Roofed) == 0));
        var forest = WorldTestKit.Gen(WorldTestKit.Spec("forest"), 3).Map;
        Assert.DoesNotContain(forest.Tiles, t => (t.Flags & TileFlags.Roofed) != 0);
    }

    // ------------------------------------------------------------------ props and structure

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Objects_are_catalog_kinds_with_unique_ids_inside_the_map(string kind)
    {
        var map = WorldTestKit.Gen(WorldTestKit.RandomSpec(kind, "large", 17), 17).Map;
        Assert.Equal(map.Objects.Count, map.Objects.Select(o => o.Id).Distinct().Count());
        Assert.Equal(map.Spawns.Count, map.Spawns.Select(s => s.Id).Distinct().Count());
        foreach (var o in map.Objects)
        {
            var def = Cat.FindObjectKind(o.Kind);
            Assert.NotNull(def);
            Assert.NotEmpty(o.Name);
            Assert.NotEmpty(o.Description);
            Assert.DoesNotContain("{", o.Description);
            Assert.All(o.Cells(), c => Assert.True(map.InBounds(c)));
            if (def!.Tags.Contains("in_wall")) Assert.All(o.Cells(), c => Assert.Equal(TileKind.Wall, map.Tiles[map.Index(c)].Kind));
            else if (o.Kind != "lava_vent" && o.Kind != "bridge") Assert.All(o.Cells(), c => Assert.True(map.Tiles[map.Index(c)].Walkable, $"{o.Kind} at {c} is not on walkable ground"));
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Ground_objects_never_overlap(string kind)
    {
        var map = WorldTestKit.Gen(WorldTestKit.RandomSpec(kind, "medium", 23), 23).Map;
        var taken = new Dictionary<GridPos, string>();
        foreach (var o in map.Objects)
        {
            var def = Cat.FindObjectKind(o.Kind)!;
            if (def.Tags.Contains("wall_mounted") || def.Tags.Contains("in_wall") || def.Tags.Contains("floor_cover") || def.Tags.Contains("overhead") || o.Kind == "bridge") continue;
            foreach (var c in o.Cells())
            {
                Assert.False(taken.ContainsKey(c), $"{o.Kind} overlaps {taken.GetValueOrDefault(c)} at {c}");
                taken[c] = o.Kind;
            }
        }
    }

    [Fact]
    public void Zone_purposes_bring_their_signature_furniture()
    {
        var expect = new (string Kind, string Zone, string[] Objects)[]
        {
            ("tavern", "tavern_common_room", new[] { "bar_counter", "fireplace", "round_table" }),
            ("dungeon", "boss_chamber", new[] { "brazier" }),
            ("temple", "shrine", new[] { "altar" }),
            ("village", "smithy", new[] { "forge", "anvil" }),
            ("village", "well_square", new[] { "well" }),
            ("camp", "camp", new[] { "campfire", "tent" }),
            ("crypt", "crypt", new[] { "sarcophagus" }),
            ("manor", "library", new[] { "bookshelf" }),
            ("shop", "shop_floor", new[] { "shop_counter" }),
        };
        foreach (var (kind, zoneKind, objects) in expect)
        {
            int ok = 0;
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var map = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed).Map;
                var zones = Enumerable.Range(0, map.Zones.Count).Where(i => map.Zones[i].Kind == zoneKind).ToHashSet();
                if (objects.All(k => map.Objects.Any(o => o.Kind == k && zones.Contains(map.Tiles[map.Index(o.Pos)].Zone)))) ok++;
            }
            Assert.True(ok >= 9, $"{kind}/{zoneKind}: signature props in only {ok}/10 maps");
        }
    }

    [Fact]
    public void Furniture_placed_against_walls_touches_a_wall()
    {
        int against = 0, total = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("manor"), seed).Map;
            foreach (var o in map.Objects.Where(o => o.Kind is "bookshelf" or "wardrobe" or "fireplace" or "desk"))
            {
                total++;
                if (o.Cells().Any(c => GridPos.Orthogonal.Any(d => WorldTestKit.IsWallLike(map, c + d)))) against++;
            }
        }
        Assert.True(total > 20);
        Assert.True(against >= total * 9 / 10, $"{against}/{total} wall furniture pieces touch a wall");
    }

    [Fact]
    public void Chairs_stand_next_to_tables()
    {
        int near = 0, total = 0;
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("tavern"), seed).Map;
            var tables = map.Objects.Where(o => o.Kind is "round_table" or "table" or "long_table" or "desk").SelectMany(o => o.Cells()).ToList();
            foreach (var chair in map.Objects.Where(o => o.Kind == "chair"))
            {
                total++;
                if (tables.Any(t => t.DistanceTo(chair.Pos) <= 2)) near++;
            }
        }
        Assert.True(total > 20);
        Assert.True(near >= total * 8 / 10, $"{near}/{total} chairs are by a table");
    }

    [Theory]
    [InlineData("forest")] [InlineData("swamp")] [InlineData("camp")] [InlineData("road")]
    public void Wilderness_has_trees_paths_and_a_thicket_border_with_exit_gaps(string kind)
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec(kind), seed).Map;
            Assert.True(map.Objects.Count(o => o.Tags.Contains("tree")) >= 8, $"{kind}/{seed}: too few trees");
            var exitCells = map.Exits.SelectMany(e => e.Cells).ToHashSet();
            int borderOpen = 0;
            for (int x = 0; x < map.Width; x++)
                foreach (int y in new[] { 0, map.Height - 1 })
                    if (map.Tiles[y * map.Width + x].Kind == TileKind.Floor && !exitCells.Contains(new GridPos(x, y))) borderOpen++;
            for (int y = 0; y < map.Height; y++)
                foreach (int x in new[] { 0, map.Width - 1 })
                    if (map.Tiles[y * map.Width + x].Kind == TileKind.Floor && !exitCells.Contains(new GridPos(x, y))) borderOpen++;
            Assert.Equal(0, borderOpen);
            Assert.All(exitCells, c => Assert.True(c.X == 0 || c.Y == 0 || c.X == map.Width - 1 || c.Y == map.Height - 1));
        }
    }

    [Fact]
    public void Villages_have_walled_buildings_with_doors_and_a_road()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("village"), seed).Map;
            Assert.True(map.Tiles.Count(t => t.Kind == TileKind.Floor && t.Surface is Surface.Cobble or Surface.Dirt) >= 30);
            Assert.True(map.Objects.Count(o => o.Kind == "window") >= 3);
            foreach (var zone in map.Zones.Where(z => z.Kind is "house" or "tavern_common_room" or "smithy"))
            {
                // Bounding ring of an indoor zone is wall except for its door.
                int gaps = 0;
                for (int x = zone.X - 1; x <= zone.X + zone.W; x++)
                    for (int y = zone.Y - 1; y <= zone.Y + zone.H; y++)
                    {
                        bool ring = x == zone.X - 1 || y == zone.Y - 1 || x == zone.X + zone.W || y == zone.Y + zone.H;
                        if (ring && map.Tiles[y * map.Width + x].Kind != TileKind.Wall) gaps++;
                    }
                Assert.Equal(1, gaps);
            }
        }
    }

    [Fact]
    public void Interiors_are_surrounded_by_void_and_windows_face_outside()
    {
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("manor"), seed).Map;
            Assert.Equal(TileKind.Void, map.Tiles[0].Kind);
            Assert.True(map.Tiles.Count(t => t.Kind == TileKind.Void) > map.Width * 2);
            var windows = map.Objects.Where(o => o.Kind == "window").ToList();
            Assert.NotEmpty(windows);
            foreach (var w in windows)
                Assert.Contains(GridPos.Orthogonal, d => map.TileOrVoid(w.Pos + d).Kind == TileKind.Void && map.TileOrVoid(w.Pos - d).Kind == TileKind.Floor);
        }
    }

    [Fact]
    public void Towers_are_round()
    {
        var map = WorldTestKit.Gen(WorldTestKit.Spec("tower"), 3).Map;
        // The corners of the building's bounding box are void in a round footprint.
        int x0 = map.Width, y0 = map.Height, x1 = 0, y1 = 0;
        for (int i = 0; i < map.Tiles.Length; i++)
        {
            if (map.Tiles[i].Kind != TileKind.Wall) continue;
            x0 = Math.Min(x0, i % map.Width); x1 = Math.Max(x1, i % map.Width);
            y0 = Math.Min(y0, i / map.Width); y1 = Math.Max(y1, i / map.Width);
        }
        Assert.Equal(TileKind.Void, map.Tiles[y0 * map.Width + x0].Kind);
        Assert.Equal(TileKind.Void, map.Tiles[y1 * map.Width + x1].Kind);
    }

    [Fact]
    public void Ruins_are_open_to_the_sky_with_broken_walls_and_vegetation()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("ruin"), seed).Map;
            Assert.True(map.Ambience.Outdoors);
            Assert.DoesNotContain(map.Tiles, t => (t.Flags & TileFlags.Roofed) != 0);
            Assert.Contains(map.Tiles, t => t.Kind == TileKind.Floor && (t.Flags & TileFlags.Difficult) != 0);
            Assert.Contains(map.Tiles, t => t.Kind == TileKind.Floor && t.Surface is Surface.Grass or Surface.TallGrass);
            Assert.Contains(map.Tiles, t => t.Kind == TileKind.Wall && t.Surface != Surface.Leaves);
            Assert.Contains(map.Objects, o => o.Tags.Contains("tree") || o.Kind == "bush");
        }
    }

    [Fact]
    public void Caves_are_organic_not_rectangular()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("cave", "large"), seed).Map;
            // Count wall/floor transitions along rows: organic caves have many, in many distinct columns.
            var columns = new HashSet<int>();
            for (int y = 1; y < map.Height - 1; y++)
                for (int x = 1; x < map.Width - 1; x++)
                    if (map.Tiles[y * map.Width + x].Walkable != map.Tiles[y * map.Width + x + 1].Walkable) columns.Add(x);
            Assert.True(columns.Count >= map.Width / 2, $"seed {seed}: transitions in {columns.Count} columns");
            Assert.DoesNotContain(map.Objects, o => o.Tags.Contains("door") && !o.Tags.Contains("exit"));
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Zone_bounds_cover_exactly_their_cells_and_cosmetics_are_set(string kind)
    {
        var map = WorldTestKit.Gen(WorldTestKit.Spec(kind), 6).Map;
        foreach (var zone in map.Zones)
        {
            var cells = WorldTestKit.ZoneCells(map, zone.Id);
            Assert.NotEmpty(cells);
            Assert.Equal(cells.Min(c => c.X), zone.X);
            Assert.Equal(cells.Min(c => c.Y), zone.Y);
            Assert.Equal(cells.Max(c => c.X) - zone.X + 1, zone.W);
            Assert.Equal(cells.Max(c => c.Y) - zone.Y + 1, zone.H);
            Assert.NotEmpty(zone.Name);
            Assert.NotEmpty(zone.Description);
        }
        Assert.True(map.Tiles.Select(t => t.Variant).Distinct().Count() > 20);
        Assert.NotEqual(0UL, map.CosmeticSeed);
        Assert.Equal(map.Tiles.Length, map.Explored.Length);
        Assert.DoesNotContain(true, map.Explored);
        Assert.NotEmpty(map.Theme);
    }

    [Fact]
    public void Ambient_spawn_points_exist_for_encounters_and_avoid_the_party()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var map = WorldTestKit.Gen(WorldTestKit.Spec("dungeon"), seed).Map;
            var monsters = map.Spawns.Where(s => s.Tag is "monster" or "guard").ToList();
            Assert.NotEmpty(monsters);
            var party = map.Spawns.Where(s => s.Tag == "party").Select(s => s.Pos).ToList();
            Assert.All(monsters, m => Assert.True(party.Min(p => p.DistanceTo(m.Pos)) >= 2));
        }
    }

    [Theory]
    [InlineData("dungeon", "water_channel")]
    [InlineData("dungeon", "underground_stream")]
    [InlineData("crypt", "flooded")]
    [InlineData("cave", "pools")]
    [InlineData("temple", "water_channel")]
    public void Indoor_objects_never_stand_on_or_hang_over_water(string kind, string feature)
    {
        int water = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var spec = WorldTestKit.Spec(kind, "medium", ("a", "hall"), ("b", "storage"), ("c", "guard_post"), ("d", "shrine"));
            spec.Features.Add(feature);
            var (map, _) = WorldTestKit.Gen(spec, seed);
            foreach (var o in map.Objects)
            {
                if (o.Kind is "boat" or "lily_pads" or "stepping_stones" or "reeds" or "dock_post" or "fishing_net" or "bridge" or "rope_bridge" || o.Tags.Contains("in_wall") || o.Tags.Contains("door")) continue;
                foreach (var c in o.Cells())
                {
                    if (!map.InBounds(c)) continue;
                    var t = map.Tiles[map.Index(c)];
                    Assert.False(t.Kind is TileKind.ShallowWater or TileKind.DeepWater, $"{o.Kind} at {c.X},{c.Y} stands on {t.Kind} (seed {seed})");
                }
            }
            foreach (var t in map.Tiles) if (t.Kind is TileKind.ShallowWater or TileKind.DeepWater) water++;
        }
        Assert.True(water > 0, "the feature produced no water at all, so the test proved nothing");
    }
    [Fact]
    public void A_boat_requested_in_a_lakeside_camp_is_moored_on_the_water()
    {
        int afloat = 0, boats = 0;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var spec = WorldTestKit.Spec("camp", "large", ("a", "camp"), ("b", "storage"));
            spec.Zones[0].Props.Add("boat");
            spec.Features.Add("lake_shore");
            var (map, _) = WorldTestKit.Gen(spec, seed);
            foreach (var o in map.Objects)
            {
                if (o.Kind != "boat") continue;
                boats++;
                bool wet = true, shore = false;
                foreach (var c in o.Cells())
                {
                    if (!map.InBounds(c) || map.Tiles[map.Index(c)].Kind is not (TileKind.ShallowWater or TileKind.DeepWater)) { wet = false; continue; }
                    foreach (var d in GridPos.Orthogonal)
                    {
                        var n = c + d;
                        if (map.InBounds(n) && map.Tiles[map.Index(n)].Walkable && map.Tiles[map.Index(n)].Kind is not (TileKind.ShallowWater or TileKind.DeepWater)) shore = true;
                    }
                }
                if (wet && shore) afloat++;
            }
        }
        Assert.True(boats >= 20, $"only {boats} boats were placed in 30 maps");
        // A camp far from the shore keeps its boat hauled out on land; most camps reach the water.
        Assert.True(afloat * 10 >= boats * 6, $"only {afloat} of {boats} boats were moored on water touching the shore");
    }
}
