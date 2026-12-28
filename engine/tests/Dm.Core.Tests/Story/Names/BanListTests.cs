using Dm.Core.Story.Names;

namespace Dm.Core.Tests.Story.Names;

public class BanListTests
{
    internal static readonly Lazy<BanList> Shared = new(() => BanList.Load(Path.Combine(TestPaths.NamesDir, "banlist.json")));
    private static BanList Ban => Shared.Value;

    [Fact]
    public void Loads_with_version_and_generous_content()
    {
        Assert.Equal("banlist_v1", Ban.Version);
        Assert.True(Ban.Count >= 200);
        foreach (string cat in new[] { "person_name", "place_name", "establishment", "role", "phrase" })
            Assert.Contains(Ban.Entries, e => e.Category == cat && e.Tokens.Count >= 10);
    }

    [Theory]
    [InlineData("Elara")]
    [InlineData("Elias")]
    [InlineData("Mara")]
    [InlineData("Lyra")]
    [InlineData("Kael")]
    [InlineData("Thorne")]
    [InlineData("Whispering Woods")]
    [InlineData("Shadowfen")]
    [InlineData("Eldoria")]
    [InlineData("Silverbrook")]
    [InlineData("the Prancing Pony")]
    [InlineData("a lighthouse keeper")]
    [InlineData("the chosen one")]
    [InlineData("an ancient evil")]
    public void Known_favourites_are_caught(string text)
    {
        Assert.NotEmpty(Ban.FindViolations($"They spoke of {text} again."));
    }

    [Fact]
    public void Match_is_case_and_spacing_insensitive()
    {
        var v = Assert.Single(Ban.FindViolations("deep in the whispering  WOODS, they camped"));
        Assert.Equal("Whispering Woods", v.Token);
        Assert.Equal("place_name", v.Category);
        Assert.Equal("whispering  WOODS", "deep in the whispering  WOODS, they camped".Substring(v.Index, v.Length));
        Assert.NotEmpty(Ban.FindViolations("ELARA waits."));
        Assert.NotEmpty(Ban.FindViolations("Whispering\nWoods"));
    }

    [Fact]
    public void One_word_personal_names_only_count_when_capitalised()
    {
        Assert.Empty(Ban.FindViolations("El subastador mira a la gente."));
        Assert.NotEmpty(Ban.FindViolations("El subastador llama a Mira."));
    }

    [Fact]
    public void Match_is_accent_folded()
    {
        Assert.NotEmpty(Ban.FindViolations("La hechicera Élara y su hermano Elías."));
        Assert.Equal(2, Ban.FindViolations("La hechicera Élara y su hermano Elías.").Count);
        Assert.NotEmpty(Ban.FindViolations("Dragon’s Rest")); // typographic apostrophe
    }

    [Theory]
    [InlineData("Maranda runs the mill")]
    [InlineData("Tamara and Kaelsson")]
    [InlineData("the elaraine flower")]
    [InlineData("Thornes? No: thorned hedges")]
    [InlineData("woods that whisper")]
    [InlineData("Silverbrooks")]
    public void Word_boundaries_are_respected(string text)
    {
        Assert.Empty(Ban.FindViolations(text));
    }

    [Fact]
    public void Possessive_still_matches()
    {
        var v = Assert.Single(Ban.FindViolations("That is Elara's coat."));
        Assert.Equal("Elara", v.Token);
        Assert.Equal(8, v.Index);
        Assert.Equal(5, v.Length);
    }

    [Fact]
    public void Common_word_names_only_count_when_capitalised()
    {
        Assert.Empty(Ban.FindViolations("a raven sat on the rowan tree, to vex the cat"));
        var hits = Ban.FindViolations("the smith, Raven, and her son Rowan");
        Assert.Equal(2, hits.Count);
        Assert.All(hits, h => Assert.Equal("person_name_common_word", h.Category));
    }

    [Fact]
    public void Multiple_violations_are_all_returned_in_order()
    {
        var hits = Ban.FindViolations("Lyra met Kael in Eldoria, at the Rusty Tankard.");
        Assert.Equal(new[] { "Lyra", "Kael", "Eldoria", "Rusty Tankard" }, hits.Select(h => h.Token).ToArray());
        Assert.True(hits.Zip(hits.Skip(1)).All(p => p.First.Index < p.Second.Index));
    }

    [Fact]
    public void Empty_and_null_text_are_clean()
    {
        Assert.Empty(Ban.FindViolations(""));
        Assert.Empty(Ban.FindViolations(null));
        Assert.True(Ban.IsClean("A funeral in the marsh town is interrupted by a bailiff."));
        Assert.Empty(BanList.Empty.FindViolations("Elara"));
    }

    [Fact]
    public void From_json_requires_a_version_and_supports_custom_lists()
    {
        Assert.Throws<FormatException>(() => BanList.FromJson("{ \"entries\": [] }"));
        var b = BanList.FromJson("{ \"version\": \"t1\", \"entries\": [ { \"category\": \"x\", \"tokens\": [\"Señor Niebla\", \"zog\"] } ] }");
        Assert.Equal("t1", b.Version);
        Assert.Single(b.FindViolations("el senor  niebla llegó"));
        Assert.Empty(b.FindViolations("zoggy"));
        Assert.Single(b.FindViolations("(zog)"));
    }
}
