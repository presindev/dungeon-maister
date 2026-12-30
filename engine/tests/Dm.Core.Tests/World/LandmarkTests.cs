using Dm.Core.Common;
using Dm.Core.World;

namespace Dm.Core.Tests.World;

/// <summary>A place told as a harbour has one: piers to walk out on and a ship lying at them.</summary>
public class LandmarkTests
{
    static LocationSpec Place(string kind, string feature, params string[] zones)
    {
        var s = new LocationSpec { Id = "loc_mark", Name = "The place", Kind = kind, Size = "medium", Features = { feature }, Exits = { new ExitSpec { Id = "a", Label = "road", Kind = "road", Side = "s" } } };
        for (int i = 0; i < zones.Length; i++) s.Zones.Add(new ZoneSpec { Id = $"z{i}_{zones[i]}", Name = zones[i], Kind = zones[i], Size = "medium" });
        return s;
    }

    /// <summary>Every cell the party can walk to from where it arrives.</summary>
    static HashSet<GridPos> Reach(LocationMap m)
    {
        var seen = new HashSet<GridPos> { m.Spawns.First(s => s.Tag == "party").Pos };
        var queue = new Queue<GridPos>(seen);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var d in GridPos.Orthogonal)
                if (m.InBounds(c + d) && (m.IsWalkable(c + d) || m.ObjectsAt(c + d).Any(o => o.Tags.Contains("door"))) && m.At(c + d).Kind != TileKind.DeepWater && seen.Add(c + d)) queue.Enqueue(c + d);
        }
        return seen;
    }

    [Theory]
    [InlineData("village")] [InlineData("road")] [InlineData("camp")]
    public void A_harbour_has_a_pier_to_walk_out_on_and_a_ship_beside_it(string kind)
    {
        int ships = 0, byDock = 0;
        for (ulong seed = 1; seed <= 30; seed++)
        {
            var (map, report) = WorldTestKit.Gen(Place(kind, "harbour", kind == "village" ? "dock" : "camp", kind == "village" ? "market" : "clearing"), seed);
            Assert.False(report.UsedFallback, $"seed {seed}: {string.Join("; ", report.RejectedAttempts)}");
            var pier = map.Objects.FirstOrDefault(o => o.Kind == "pier");
            Assert.True(pier is not null, $"seed {seed}: no pier; {string.Join("; ", report.Warnings)}");
            Assert.Equal(Surface.Bridge, map.At(pier!.Pos).Surface);
            Assert.Contains(pier.Pos, Reach(map));
            foreach (var s in map.Objects.Where(o => o.Kind == "ship"))
            {
                ships++;
                Assert.All(s.Cells(), c => Assert.Contains(map.At(c).Kind, new[] { TileKind.ShallowWater, TileKind.DeepWater }));
                Assert.Contains(s.Cells(), c => GridPos.Orthogonal.Any(d => map.InBounds(c + d) && map.At(c + d).Surface == Surface.Bridge));
            }
            if (map.Zones.Find(z => z.Kind == "dock") is { } dock)
            {
                bool near = false;   // from the dock's own ground onto the planks
                for (int y = dock.Y - 6; y < dock.Y + dock.H + 6; y++)
                    for (int x = dock.X - 6; x < dock.X + dock.W + 6; x++) near |= map.InBounds(new GridPos(x, y)) && map.At(new GridPos(x, y)).Surface == Surface.Bridge;
                if (near) byDock++;
            }
        }
        Assert.True(ships >= 24, $"ships: {ships}/30");
        if (kind == "village") Assert.True(byDock >= 24, $"pier by the dock: {byDock}/30");
    }

    [Theory]
    [InlineData("forest")] [InlineData("camp")] [InlineData("road")] [InlineData("swamp")]
    public void A_waterfall_comes_down_a_rock_face_into_a_pool_that_runs_off(string kind)
    {
        for (ulong seed = 1; seed <= 25; seed++)
        {
            var (map, report) = WorldTestKit.Gen(Place(kind, "waterfall", "camp", "clearing"), seed);
            Assert.False(report.UsedFallback, $"seed {seed}: {string.Join("; ", report.RejectedAttempts)}");
            var fall = Assert.Single(map.Objects, o => o.Kind == "waterfall");
            var behind = fall.Rot switch { 0 => new GridPos(0, -1), 1 => new GridPos(1, 0), 2 => new GridPos(0, 1), _ => new GridPos(-1, 0) };
            Assert.All(fall.Cells(), c =>
            {
                Assert.Equal(TileKind.DeepWater, map.At(c).Kind);
                Assert.Equal((TileKind.Wall, Surface.Rock), (map.At(c + behind).Kind, map.At(c + behind).Surface));
            });
            // the water leaves: it touches the edge of the map somewhere
            var wet = new HashSet<GridPos> { fall.Pos }; var queue = new Queue<GridPos>(wet); bool out_ = false;
            while (queue.Count > 0)
            {
                var c = queue.Dequeue(); out_ |= c.X == 0 || c.Y == 0 || c.X == map.Width - 1 || c.Y == map.Height - 1;
                foreach (var d in GridPos.Neighbours8)
                    if (map.InBounds(c + d) && (map.At(c + d).Kind is TileKind.ShallowWater or TileKind.DeepWater || map.At(c + d).Surface == Surface.Bridge) && wet.Add(c + d)) queue.Enqueue(c + d);
            }
            Assert.True(out_ || report.Warnings.Any(w => w.Contains("no way out")), $"seed {seed}: the stream ends inside the map");
        }
    }

    [Theory]
    [InlineData("road")] [InlineData("camp")] [InlineData("forest")]
    public void A_quarry_steps_down_to_its_floor_and_every_zone_can_be_walked_to(string kind)
    {
        for (ulong seed = 1; seed <= 25; seed++)
        {
            var (map, report) = WorldTestKit.Gen(Place(kind, "quarry", "quarry_floor", "camp"), seed);
            Assert.False(report.UsedFallback, $"seed {seed}: {string.Join("; ", report.RejectedAttempts)}");
            var reach = Reach(map);
            var pit = map.Zones.Find(z => z.Kind == "quarry_floor")!;
            Assert.Contains(reach, c => map.At(c).Zone == map.Zones.IndexOf(pit));
            Assert.Contains(map.Tiles, t => t.Elevation == 4 && t.Walkable);
            Assert.True(map.Tiles.Count(t => (t.Flags & TileFlags.Ledge) != 0) > 20, $"seed {seed}: hardly a step");
            foreach (var c in reach)   // no wall of a step that one could walk up
                foreach (var d in GridPos.Orthogonal)
                    if (reach.Contains(c + d)) Assert.True(Math.Abs(map.At(c).Elevation - map.At(c + d).Elevation) <= 1, $"seed {seed}: {c} to {c + d}");
            Assert.All(map.Tiles, t => Assert.True((t.Flags & TileFlags.Ledge) == 0 || !t.Walkable && !t.BlocksSight));
        }
    }

    [Theory]
    [InlineData("road", "The Weeping Cascada", "waterfall")] [InlineData("camp", "La cantera vieja", "crane|ledge")] [InlineData("village", "El puerto de Lodo", "pier")]
    public void A_place_named_after_one_has_it(string kind, string name, string expected)
    {
        var spec = Place(kind, "well", kind == "camp" ? "quarry_floor" : "clearing"); spec.Name = name; spec.Features.Clear();
        var (map, _) = WorldTestKit.Gen(spec, 11);
        if (expected.Contains("ledge")) Assert.Contains(map.Tiles, x => (x.Flags & TileFlags.Ledge) != 0);
        Assert.Contains(map.Objects, o => expected.Split('|').Contains(o.Kind));
    }

    [Theory]
    [InlineData("camp")] [InlineData("road")] [InlineData("forest")]
    public void A_fallen_bridge_leaves_two_banks_and_the_story_far_bank_is_across_the_water(string kind)
    {
        int apart = 0, stumps = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var spec = Place(kind, "broken_bridge", "clearing", "camp", "clearing");
            spec.Zones[0].Name = "The bridge landing"; spec.Zones[2].Name = "The far bank";
            if (seed % 2 == 0) spec.Exits[0].Label = "hill path down from the fallen bridge";
            if (seed % 4 < 2) spec.Features.Add("waterfall");
            var (map, report) = WorldTestKit.Gen(spec, seed);
            Assert.False(report.UsedFallback, $"seed {seed}: {string.Join("; ", report.RejectedAttempts)}");
            Assert.Contains(map.Objects, o => o.Kind == "broken_bridge");
            Assert.DoesNotContain(map.Objects, o => o.Kind == "bridge" && map.At(o.Pos).Surface == Surface.Bridge);
            var landing = Dry(map, map.Zones[0].Center); var far = map.Zones[2].Center;
            if (!landing.Contains(far) && landing.Contains(map.Zones[1].Center)) apart++;
            var decks = Enumerable.Range(0, map.Tiles.Length).Where(i => map.Tiles[i].Surface == Surface.Bridge).Select(i => new GridPos(i % map.Width, i / map.Width)).ToList();
            if (decks.Count == 8 && decks.Count(landing.Contains) == 4) stumps++;
        }
        Assert.True(apart >= 36, $"banks apart: {apart}/40");
        Assert.True(stumps >= 36, $"stumps: {stumps}/40");
    }

    [Theory]
    [InlineData("road")] [InlineData("camp")] [InlineData("village")]
    public void A_ferry_lies_at_the_near_landing_and_its_other_berth_is_at_the_far_one(string kind)
    {
        int good = 0;
        var why = new List<string>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var spec = Place(kind, "ferry", kind == "village" ? "market" : "clearing", kind == "village" ? "house" : "camp", "clearing");
            spec.Zones[0].Name = "The ferry landing"; spec.Zones[2].Name = "The far bank";
            var (map, report) = WorldTestKit.Gen(spec, seed);
            Assert.False(report.UsedFallback, $"seed {seed}: {string.Join("; ", report.RejectedAttempts)}");
            var raft = Assert.Single(map.Objects, o => o.Kind == "ferry");
            Assert.Single(map.Objects, o => o.Kind == "ferry_cable");
            Assert.DoesNotContain(map.Objects, o => o.Kind is "broken_bridge");
            var landing = Dry(map, map.Zones[0].Center);
            var shift = new GridPos(raft.Number("to_x"), raft.Number("to_y")) - raft.Pos;
            bool near = raft.Cells().Any(c => GridPos.Orthogonal.Any(d => landing.Contains(c + d)));
            bool far = raft.Cells().Any(c => GridPos.Orthogonal.Any(d => map.InBounds(c + shift + d) && map.At(c + shift + d).Surface == Surface.Bridge && !landing.Contains(c + shift + d)));
            bool afloat = raft.Cells().All(c => map.At(c).Kind == TileKind.DeepWater && map.At(c + shift).Kind == TileKind.DeepWater);
            if (near && far && afloat && !landing.Contains(map.Zones[2].Center)) good++;
            else why.Add($"{seed}: near {near} far {far} afloat {afloat}");
        }
        Assert.True(good >= 36, $"{good}/40 " + string.Join("; ", why));
    }

    [Fact]
    public void A_village_can_lose_its_bridge()
    {
        for (ulong seed = 1; seed <= 25; seed++)
        {
            var (map, report) = WorldTestKit.Gen(Place("village", "broken_bridge", "market", "house", "house"), seed);
            Assert.False(report.UsedFallback, $"seed {seed}: {string.Join("; ", report.RejectedAttempts)}");
            Assert.Contains(map.Objects, o => o.Kind == "broken_bridge");
        }
    }

    /// <summary>What can be reached from a place without swimming.</summary>
    static HashSet<GridPos> Dry(LocationMap m, GridPos from)
    {
        var seen = new HashSet<GridPos> { from };
        var queue = new Queue<GridPos>(seen);
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var d in GridPos.Orthogonal)
                if (m.InBounds(c + d) && m.At(c + d).Walkable && m.At(c + d).Kind != TileKind.DeepWater && seen.Add(c + d)) queue.Enqueue(c + d);
        }
        return seen;
    }
}
