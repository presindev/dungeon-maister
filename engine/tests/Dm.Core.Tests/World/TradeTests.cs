using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Xunit;

namespace Dm.Core.Tests.World;

public class TradeTests
{
    [Theory]
    [InlineData("interior", "workshop", "the hammer floor", "hammer_mill", "trip_hammer")]
    [InlineData("interior", "room", "the wheel house", "mill", "waterwheel")]
    [InlineData("interior", "laboratory", "the dye house", "dye_house", "dye_vat")]
    [InlineData("village", "workshop", "the corn mill", "mill", "millstones")]
    [InlineData("interior", "workshop", "el molino", "mill", "millstones")]
    [InlineData("interior", "workshop", "the cooper's shop", "workshop", "workbench")]
    public void A_room_named_for_a_trade_has_its_gear(string kind, string asked, string name, string purpose, string gear) =>
        Check(kind, asked, name, purpose, gear);

    [Theory]
    [InlineData("camp", "kiln_yard", "charcoal_clamp")]
    [InlineData("swamp", "salt_works", "salt_pan")]
    [InlineData("village", "salt_works", "salt_heap")]
    [InlineData("forest", "kiln_yard", "charcoal_clamp")]
    public void Open_air_trades_can_be_asked_for(string kind, string purpose, string gear) => Check(kind, purpose, "the yard", purpose, gear);

    private static void Check(string kind, string asked, string name, string purpose, string gear)
    {
        var spec = new LocationSpec
        {
            Id = "loc:trade", Name = "a place of work", Kind = kind,
            Zones = { new ZoneSpec { Id = "z", Name = name, Kind = asked, Size = "medium" } },
            Exits = { new ExitSpec { Id = "out", Kind = kind == "interior" ? "door" : "path" } },
        };
        for (uint seed = 1; seed <= 12; seed++)
        {
            var map = MapGenerator.Generate(spec, new Rng(seed), WorldTestKit.Catalog, out _);
            var zone = map.Zones.Single(z => z.Id == "z");
            Assert.Equal(purpose, zone.Kind);
            Assert.Contains(map.Objects, o => o.Kind == gear);
        }
    }
}
