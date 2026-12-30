using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Gen;
using Xunit;

namespace Dm.Core.Tests.World;

public class OpenShrineTests
{
    static LocationSpec Spec(string description, string theme = "marble_temple") => new()
    {
        Id = "loc:shrine", Name = "the shrine", Kind = "temple", Theme = theme, Description = description,
        Zones = { new ZoneSpec { Id = "a", Name = "the shelf", Kind = "entrance" }, new ZoneSpec { Id = "b", Name = "the day half", Kind = "shrine" } },
        Exits = { new ExitSpec { Id = "path", Kind = "path" } },
    };

    [Theory]
    [InlineData("A shallow pillared shrine cut in pale rock.")]
    [InlineData("Seven columns, open to the sky, and a bowl for rain.")]
    [InlineData("Un altar sin techo entre olivos.")]
    public void A_shrine_told_as_under_the_sky_is_outdoors(string description)
    {
        for (uint seed = 1; seed <= 20; seed++)
        {
            var map = MapGenerator.Generate(Spec(description), new Rng(seed), WorldTestKit.Catalog, out _);
            Assert.True(map.Ambience.Outdoors);
            Assert.Equal("open_shrine", map.Theme);
            Assert.Contains(map.Zones, z => z.Id == "b");
        }
    }

    [Theory]
    [InlineData("A marble hall with an altar carved from stone.", "marble_temple")]
    [InlineData("A buried temple cut into the rock beneath the hill.", "marble_temple")]
    [InlineData("A chapel cut into the rock.", "dark_temple")]
    public void A_roofed_temple_stays_one(string description, string theme) =>
        Assert.False(MapGenerator.Generate(Spec(description, theme), new Rng(1), WorldTestKit.Catalog, out _).Ambience.Outdoors);
}
