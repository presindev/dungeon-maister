using Dm.Core.World;
using Dm.Core.World.Gen;

namespace Dm.Core.Tests.World;

/// <summary>Seven stones in the story are seven stones on the ground.</summary>
public class ToldCountsTests
{
    [Theory]
    [InlineData("A hut, frosted cabbages, and seven stones white on one face and black on the other. Three of them stand sixty paces from their holes.", "standing_stone", 7, false)]
    [InlineData("Dewy grass with a row of boundary stones forty paces beyond where they belong.", "standing_stone", 5, true)]
    [InlineData("Cutters' graves, five in a row with the same year, and one raw mound.", "grave", 5, true)]
    [InlineData("A grave with a ladle hung on it, and five older unmarked mounds that someone keeps weeded.", "grave", 5, false)]
    [InlineData("Thirty tents, eleven carts, a mended axle, and a line of children being counted.", "cart", 11, false)]
    [InlineData("Thirty tents, eleven carts, a mended axle, and a line of children being counted.", "tent", 30, false)]
    [InlineData("Six vats, blue steam, two stools drawn close together.", "cauldron", 6, false)]
    [InlineData("Twenty-four barrels of pitch.", "barrel", 24, false)]
    [InlineData("Two hearths, soup pots, one very long table.", "cauldron", 0, false)]
    [InlineData("Two men and a cart.", "cart", 0, false)]
    [InlineData("One pair of stones turning, sacks to the rafters.", "sack", 0, false)]
    public void The_figure_is_read_from_the_description(string text, string kind, int count, bool line)
    {
        var told = ToldCounts.Read(text, kind);
        if (count == 0) Assert.Null(told);
        else Assert.Equal((count, line), told!.Value);
    }

    [Fact]
    public void The_stones_of_the_story_stand_on_the_ground_in_a_line()
    {
        int seven = 0, straight = 0, graves = 0;
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var spec = new LocationSpec { Id = "loc_holm", Name = "The holm", Kind = "village", Size = "large", Exits = { new ExitSpec { Id = "a", Label = "road", Kind = "road" } } };
            spec.Zones.Add(new ZoneSpec { Id = "holm", Name = "the holm", Kind = "farmyard", Size = "large", Props = { "standing_stone", "oven", "tent" }, Tags = { "boundary" }, Description = "A hut, frosted cabbages, and seven stones white on one face." });
            spec.Zones.Add(new ZoneSpec { Id = "graves", Name = "the graves", Kind = "graveyard", Size = "medium", Props = { "grave" }, Description = "Five graves, weeded." });
            var (map, report) = WorldTestKit.Gen(spec, seed);
            Assert.False(report.UsedFallback, $"seed {seed}");
            var stones = map.Objects.Where(o => o.Kind == "standing_stone").ToList();
            Assert.InRange(stones.Count, 1, 7);
            if (stones.Count == 7) seven++;
            if (Math.Min(stones.Max(o => o.Pos.X) - stones.Min(o => o.Pos.X), stones.Max(o => o.Pos.Y) - stones.Min(o => o.Pos.Y)) <= 4) straight++;
            if (map.Objects.Count(o => o.Kind == "grave") == 5) graves++;
        }
        Assert.True(seven >= 18, $"seven stones: {seven}/20");
        Assert.True(straight >= 14, $"in a line: {straight}/20");
        Assert.True(graves >= 16, $"five graves: {graves}/20");
    }
}
