using Dm.Core.Director;
using Xunit;

namespace Dm.Core.Tests.Director;

/// <summary>What typing over the open roll card means.</summary>
public class GoAheadTests
{
    [Theory]
    [InlineData("yes", true)]
    [InlineData("Yes. We attack them both, now.", true)]
    [InlineData("Yes, I go through with it: I cut him down.", true)]
    [InlineData("Sí, a por ellos.", true)]
    [InlineData("Adelante, salto.", true)]
    [InlineData("no", false)]
    [InlineData("Yes, but first I shout a warning.", null)]
    [InlineData("Yes? What would happen if I fail?", null)]
    [InlineData("Sí, pero antes me quito la armadura.", null)]
    [InlineData("Si me acerco, ¿me ven?", null)]
    [InlineData("Yes, let's leave this place.", null)]
    [InlineData("I look for another way round.", null)]
    public void A_clear_yes_rolls_and_a_changed_plan_does_not(string text, bool? expected) => Assert.Equal(expected, TurnDirector.ReadGoAhead(text));
}
