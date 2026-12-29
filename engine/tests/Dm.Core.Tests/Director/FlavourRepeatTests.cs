using Dm.Core.Director;
using Xunit;

namespace Dm.Core.Tests.Director;

public class FlavourRepeatTests
{
    const string Told = "Isolde's blade sings through the wet air and bites true, and for a heartbeat the gorge mist seems to hold its breath above the grey bridge.";

    [Fact]
    public void The_same_image_reworded_is_a_repeat() =>
        Assert.True(TurnDirector.SaysTheSame(Told, "Isolde's blade sings through the wet air and bites true, and the gorge mist seems to hold its breath above the bridge."));

    [Fact]
    public void A_new_image_is_not() =>
        Assert.False(TurnDirector.SaysTheSame(Told, "The guard's shield rings once on the frozen stones and rolls to a stop against the lodge step."));
}
