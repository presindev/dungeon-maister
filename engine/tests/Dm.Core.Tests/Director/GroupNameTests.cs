using Dm.Core.Director;
using Xunit;

namespace Dm.Core.Tests.Director;

public class GroupNameTests
{
    [Theory]
    [InlineData("The Crews of Hononea", true)]
    [InlineData("the boatmen", true)]
    [InlineData("the river folk", true)]
    [InlineData("the Warden of Crows", false)]
    [InlineData("the abbess", false)]
    [InlineData("the well-keeper", false)]
    [InlineData("Grag Vorkas", false)]
    public void A_group_under_one_name_takes_a_plural_verb(string name, bool many) => Assert.Equal(many, EffectOps.IsMany(name));
}
