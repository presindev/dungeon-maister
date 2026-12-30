using Dm.Core.World;

namespace Dm.Core.Tests.World;

public class FireTests
{
    [Fact]
    public void Nobody_is_given_a_place_in_the_fire()
    {
        int fires = 0;
        for (ulong seed = 1; seed <= 25; seed++)
        {
            var spec = new LocationSpec { Id = "loc_camp", Name = "The camp", Kind = "camp", Size = "medium", Exits = { new ExitSpec { Id = "a", Label = "road", Kind = "road" } } };
            spec.Zones.Add(new ZoneSpec { Id = "camp", Name = "the camp", Kind = "camp", Size = "medium", Props = { "campfire", "tent" }, Occupants = { "guard", "commoner", "commoner" } });
            var (map, _) = WorldTestKit.Gen(spec, seed);
            foreach (var fire in map.Objects.Where(o => MapObject.IsOpenFire(o.Kind)))
            {
                fires++;
                Assert.DoesNotContain(map.Spawns, s => s.Pos == fire.Pos);
            }
        }
        Assert.True(fires >= 25, $"fires: {fires}");
    }
}
