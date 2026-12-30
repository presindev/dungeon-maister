using Dm.Core.Director;

namespace Dm.Core.Tests.Director;

public class SelfQuoteTests
{
    private static readonly string[] Before =
    {
        "Your share's not in my pot, duck. It wants two living shareholders to own you as heir, and I'm only the one, however loud.",
    };

    [Theory]
    [InlineData("I can't hand you that on my own: it wants two living shareholders to own you heir, and I'm only the one, however loud.",
                "I can't hand you that on my own: it wants two living shareholders to own you heir.")]
    [InlineData("Off my hearth! It wants two living shareholders to own you as heir, and I'm only the one, however loud.", "Off my hearth! It wants two living shareholders to own you as heir, and I'm only the one, however loud.", true)]
    [InlineData("Barta's the other one, down at the moorings.", "Barta's the other one, down at the moorings.")]
    [InlineData("I'm only the one, duck.", "I'm only the one, duck.")]
    public void Nobody_says_the_same_words_twice(string line, string expected, bool asked = false) =>
        Assert.Equal(expected, SelfQuote.Trim(line, Before, asked ? "Say that again?" : "And who has a say here?"));

    [Fact]
    public void A_whole_old_sentence_goes_and_a_line_is_never_emptied()
    {
        Assert.Equal("Off my hearth, now!", SelfQuote.Trim("Off my hearth, now! " + "It wants two living shareholders to own you as heir, and I'm only the one, however loud.", Before, null));
        Assert.Equal(Before[0], SelfQuote.Trim(Before[0], Before, null));
        Assert.Equal("Pass the salt, will you.", SelfQuote.Trim("Pass the salt, will you.", System.Array.Empty<string>(), null));
    }
}
