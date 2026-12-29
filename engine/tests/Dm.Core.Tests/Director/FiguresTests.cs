using System.Text.Json.Nodes;
using Dm.Core.Director;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

public class FiguresTests
{
    private const string Hero = "pc:mara_voss";

    [Theory]
    [InlineData("The count comes to 89.", 89)]
    [InlineData("Twenty-two people and forty-one oxen.", 22)]
    [InlineData("a hundred and eleven heads", 111)]
    [InlineData("cuarenta y un bueyes", 41)]
    [InlineData("Son veintidós, capitana.", 22)]
    [InlineData("ciento once cabezas", 111)]
    public void Numbers_are_read_in_words_and_digits(string text, int expected) =>
        Assert.Contains(Figures.Find(text), f => f.Value == expected);

    [Theory]
    [InlineData("She is one of them and he is another.")]
    [InlineData("Nineteen winters ago the gate gave way.")]
    [InlineData("It is four hundred paces along the towpath.")]
    [InlineData("By dawn of day 5 it must be gone, at 10:20 or so.")]
    [InlineData("Twenty or thirty of them, and a hundred geese.")]
    [InlineData("Three men, two sledges, twelve stools.")]
    [InlineData("Once más, y una vez nada.")]
    public void Ordinary_speech_needs_no_record(string text) =>
        Assert.Null(Figures.FirstOffRecord(text, new HashSet<int>()));

    [Fact]
    public void A_count_must_be_on_record()
    {
        var record = Figures.OnRecord(new[] { "The hamlet has 58, the barge families 31, the caravan 22: 111 together, 89 without the caravan." });
        Assert.Null(Figures.FirstOffRecord("Eighty-nine without us, and a hundred and eleven with.", record));
        Assert.Equal(78, Figures.FirstOffRecord("That leaves seventy-eight heads on the night.", record)!.Value);
        Assert.DoesNotContain(78, Figures.OnRecord(new[] { "campfire [obj_78] at (78,14), 78 ft away" }));
        Assert.Equal(33, Figures.FirstOffRecord("Treinta y tres cabezas, ni una más.", record)!.Value);
    }

    [Fact]
    public async Task The_dm_is_given_the_adventures_figures_and_may_not_work_out_new_ones()
    {
        using var h = await StartAsync();
        var s = h.Session;
        string prompt = s.PreviewPrompt("I ask how many heads there are.");
        Assert.Contains("# Figures on record", prompt);
        Assert.Contains("111 together, 89 without the caravan", prompt);

        var wrong = PlanObject("She counts on her fingers.", "none", "ask_dm", Hero);
        ((JsonArray)wrong["speech"]!).Add(new JsonObject { ["speaker_id"] = "npc:barge_mother", ["text"] = "Seventy-eight heads without the caravan, child, and that is too few." });
        var right = PlanObject("She counts on her fingers.", "none", "ask_dm", Hero);
        ((JsonArray)right["speech"]!).Add(new JsonObject { ["speaker_id"] = "npc:barge_mother", ["text"] = "Eighty-nine heads without the caravan, child, and that is too few." });
        h.Model.Enqueue(wrong.ToJsonString());
        h.Model.Enqueue(right.ToJsonString());
        var r = Result(await h.Text("I ask how many heads there are."));
        Assert.True(r.Ok, r.Error);
        Assert.Contains("FIGURE_NOT_ON_RECORD", r.Rejections);
        Assert.Contains(r.Speech, l => l.Text.Contains("Eighty-nine"));
        Assert.Contains("nowhere on record", h.Model.Requests.Last().User);
    }
}
