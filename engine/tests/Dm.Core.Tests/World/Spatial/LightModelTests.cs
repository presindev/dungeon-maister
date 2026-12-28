using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Spatial;

namespace Dm.Core.Tests.World.Spatial;

public class LightModelTests
{
    private static GridPos P(int x, int y) => new(x, y);

    private static AsciiMap Dark(params string[] rows)
    {
        var m = new AsciiMap(rows);
        m.Map.Ambience.BaseLight = "dark";
        return m;
    }

    [Fact]
    public void Torch_BrightWithinRadius_DimToDouble_DarkBeyond()
    {
        var m = Dark("*...........");
        for (int x = 0; x < 12; x++)
        {
            var expected = x <= 4 ? LightLevel.Bright : x <= 8 ? LightLevel.Dim : LightLevel.Dark;
            Assert.Equal(expected, LightModel.LevelAt(m.Map, P(x, 0)));
        }
    }

    [Fact]
    public void Torch_LightSpreadsDiagonallyByGridDistance()
    {
        var map = AsciiMap.Open(12, 12);
        map.Ambience.BaseLight = "dark";
        map.Objects.Add(new MapObject { Id = "t", Kind = "torch", Pos = P(0, 0), LightRadius = 10 });
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(map, P(2, 2)));
        Assert.Equal(LightLevel.Dim, LightModel.LevelAt(map, P(4, 3)));
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(map, P(5, 0)));
    }

    [Fact]
    public void Wall_BlocksTorchLight_ButTheWallFaceIsLit()
    {
        var m = Dark("*.#..");
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(1, 0)));
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(2, 0)));
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(3, 0)));
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(4, 0)));
    }

    [Fact]
    public void ClosedDoor_BlocksLight_OpenDoorLetsItThrough()
    {
        var m = Dark("*D.");
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(2, 0)));
        m.Map.Objects.First(o => o.Kind == "door").SetFlag("open", true);
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(2, 0)));
    }

    [Fact]
    public void UnlitOrBrokenTorch_ShedsNoLight_ExplicitlyLitDoes()
    {
        var m = Dark("o...");
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(1, 0)));
        var torch = m.Map.Objects[0];
        Assert.False(LightModel.IsLit(torch));
        torch.SetFlag("lit", true);
        Assert.True(LightModel.IsLit(torch));
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(1, 0)));
        torch.SetFlag("broken", true);
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(1, 0)));
    }

    [Fact]
    public void CarriedLight_IlluminatesAroundTheCarrier()
    {
        var m = Dark("......#..");
        var carried = new[] { (P(0, 0), 10) };
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(0, 0), carried));
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(2, 0), carried));
        Assert.Equal(LightLevel.Dim, LightModel.LevelAt(m.Map, P(3, 0), carried));
        Assert.Equal(LightLevel.Dim, LightModel.LevelAt(m.Map, P(4, 0), carried));
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(5, 0), carried));
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(0, 0)));
        // A zero-radius "light" is ignored; a far one behind the wall does not reach.
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(1, 0), new[] { (P(0, 0), 0), (P(8, 0), 40) }));
    }

    [Fact]
    public void BaseLight_AppliesEverywhere_AndBrightestSourceWins()
    {
        var bright = new AsciiMap("....");
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(bright.Map, P(3, 0)));

        var dim = new AsciiMap("*.........");
        dim.Map.Ambience.BaseLight = "dim";
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(dim.Map, P(4, 0)));
        Assert.Equal(LightLevel.Dim, LightModel.LevelAt(dim.Map, P(5, 0)));
        Assert.Equal(LightLevel.Dim, LightModel.LevelAt(dim.Map, P(9, 0)));
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(dim.Map, P(20, 0))); // out of bounds
    }

    [Fact]
    public void OutdoorSkyLight_IsAtBestDimUnderARoof()
    {
        var m = new AsciiMap("...");
        m.Map.Ambience.Outdoors = true;
        m.Map.At(P(1, 0)).Flags |= TileFlags.Roofed;
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(0, 0)));
        Assert.Equal(LightLevel.Dim, LightModel.LevelAt(m.Map, P(1, 0)));
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(1, 0), new[] { (P(0, 0), 20) }));

        m.Map.Ambience.BaseLight = "dark";
        Assert.Equal(LightLevel.Dark, LightModel.LevelAt(m.Map, P(1, 0)));
        m.Map.Ambience.BaseLight = "bright";
        m.Map.Ambience.Outdoors = false;
        Assert.Equal(LightLevel.Bright, LightModel.LevelAt(m.Map, P(1, 0))); // indoors the roof flag is irrelevant
    }

    [Theory]
    [InlineData(401UL, "dark")]
    [InlineData(402UL, "dim")]
    public void ComputeAll_AgreesWithLevelAt(ulong seed, string baseLight)
    {
        const int w = 16, h = 12;
        var map = AsciiMap.Random(seed, w, h, 20);
        map.Ambience.BaseLight = baseLight;
        map.Objects.Add(new MapObject { Id = "brazier", Kind = "brazier", Pos = P(4, 4), W = 2, H = 1, LightRadius = 10 });
        map.Objects.Add(new MapObject { Id = "candle", Kind = "candle", Pos = P(12, 8), LightRadius = 5 });
        var carried = new[] { (P(9, 2), 20) };
        var all = LightModel.ComputeAll(map, carried);
        Assert.Equal(w * h, all.Length);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                Assert.Equal(LightModel.LevelAt(map, P(x, y), carried), all[y * w + x]);
        Assert.Contains(LightLevel.Bright, all);
        Assert.Contains(LightModel.Parse(baseLight), all);
    }

    [Fact]
    public void Keys_RoundTrip()
    {
        Assert.Equal("dark", LightLevel.Dark.ToKey());
        Assert.Equal("dim", LightLevel.Dim.ToKey());
        Assert.Equal("bright", LightLevel.Bright.ToKey());
        Assert.Equal(LightLevel.Dim, LightModel.Parse(" Dim "));
        Assert.Equal(LightLevel.Dark, LightModel.Parse("dark"));
        Assert.Equal(LightLevel.Bright, LightModel.Parse(null));
        Assert.True(LightLevel.Bright > LightLevel.Dim && LightLevel.Dim > LightLevel.Dark);
    }
}
