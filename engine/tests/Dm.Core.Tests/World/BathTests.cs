using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Xunit;

namespace Dm.Core.Tests.World;

public class BathTests
{
    static LocationSpec Spec(string kind, string name) => new()
    {
        Id = "loc:baths", Name = "the baths", Kind = "interior", Theme = "stone_interior",
        Zones =
        {
            new ZoneSpec { Id = "lobby", Name = "Lobby", Kind = "entrance", Size = "small" },
            new ZoneSpec { Id = "hot", Name = name, Kind = kind, Size = "large" },
            new ZoneSpec { Id = "store", Name = "Towel store", Kind = "storage", Size = "small" },
        },
        Exits = { new ExitSpec { Id = "street", Kind = "door" } },
    };

    [Theory]
    [InlineData("bath", "The great pool")]
    [InlineData("hall", "The hot room")]
    public void A_bath_hall_has_a_pool_one_can_walk_round(string kind, string name)
    {
        int pools = 0;
        for (uint seed = 1; seed <= 40; seed++)
        {
            var map = MapGenerator.Generate(Spec(kind, name), new Rng(seed), WorldTestKit.Catalog, out var report);
            var hot = map.Zones.FindIndex(z => z.Id == "hot");
            Assert.Equal("bath", map.Zones[hot].Kind);
            var water = Enumerable.Range(0, map.Tiles.Length).Where(i => map.Tiles[i].Kind is TileKind.ShallowWater or TileKind.DeepWater).ToList();
            if (water.Count == 0) continue;
            pools++;
            foreach (int i in water)
            {
                Assert.Equal(hot, map.Tiles[i].Zone);
                foreach (var d in GridPos.Neighbours8)   // dry floor between the pool and every wall
                    Assert.NotEqual(TileKind.Wall, map.Tiles[map.Index(new GridPos(i % map.Width, i / map.Width) + d)].Kind);
            }
        }
        Assert.True(pools >= 38, $"only {pools} of 40 bath halls got their pool");
    }

    [Fact]
    public void An_ordinary_hall_stays_dry()
    {
        var map = MapGenerator.Generate(Spec("hall", "The great hall"), new Rng(3), WorldTestKit.Catalog, out _);
        Assert.DoesNotContain(map.Tiles, t => t.Kind is TileKind.ShallowWater or TileKind.DeepWater);
    }
}
