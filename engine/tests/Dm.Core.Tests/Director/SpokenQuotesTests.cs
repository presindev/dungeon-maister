using Dm.Core.Story.Text;
using Xunit;

namespace Dm.Core.Tests.Director;

public class SpokenQuotesTests
{
    [Theory]
    [InlineData("\"No. I won't hit them.\"", "No. I won't hit them.")]
    [InlineData("“Ven aquí.”", "Ven aquí.")]
    [InlineData("«Ven aquí.»", "Ven aquí.")]
    [InlineData("\"Go,\" she said, \"now.\"", "\"Go,\" she said, \"now.\"")]
    [InlineData("Plain words.", "Plain words.")]
    public void One_wrapping_pair_goes_and_the_rest_stays(string said, string shown) => Assert.Equal(shown, TextNorm.StripOuterQuotes(said));
}
