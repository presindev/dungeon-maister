using Dm.Core.Campaign;
using Xunit;

namespace Dm.Core.Tests.Rules;

public class WrittenWeaponTests
{
    [Theory]
    [InlineData("Broad, pink, cheerful. A cooper's drawknife at his belt and a vault key on a bootlace round his neck.", "drawknife")]
    [InlineData("Fifty, wide-shouldered, frost-split cheeks, pruning hook across her back.", "pruning hook")]
    [InlineData("Near sixty, clean, unhurried. Carries three pens and no knife.", null)]
    [InlineData("A sword on one hip and an axe on the other.", null)]
    public void The_one_weapon_a_person_is_written_with_is_the_one_they_fight_with(string look, string? weapon)
    {
        var c = Kit.Mon("bandit");
        Assert.Equal(weapon, GameSession.WeaponTold(Kit.Rules, c, look));
        GameSession.ArmWith(Kit.Rules, c, GameSession.WeaponTold(Kit.Rules, c, look));
        if (weapon is not null) Assert.Contains(c.Actions, a => a.Attack is not null && a.Name.Equals(weapon, StringComparison.OrdinalIgnoreCase));
    }
}
