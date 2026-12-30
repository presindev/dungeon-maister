using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Dragonborn, Gnome, Goliath and Tiefling (SRD 5.2.1 pp.84–86).</summary>
public class SpeciesTests
{
    private static Creature Pc(string species, string lineage, string cls = "fighter", int level = 1) => Kit.Pc(cls, species, level, "p", s => s.Lineage = lineage).At(5, 5);

    private static Creature Foe(string id = "f", int x = 6, int y = 5)
    {
        var f = Kit.Mon("ogre", id).At(x, y);
        f.MaxHp = f.Hp = 300; f.FixedAc = 1;
        return f;
    }

    private static CombatCommand Strike(Creature a, string target) => a.Kind == CreatureKind.Monster
        ? new() { Type = CommandType.Attack, ActorId = a.Id, TargetId = target, ActionId = a.Actions.First(x => x.Attack is not null).Id }
        : new() { Type = CommandType.Attack, ActorId = a.Id, TargetId = target, WeaponId = a.Equipped.MainHand };

    [Fact]
    public void EveryLineage_Builds_WithEveryClass()
    {
        foreach (var sp in Kit.Rules.Species.Values)
            foreach (var l in sp.Lineages)
                foreach (var cls in Kit.Rules.Classes.Keys)
                {
                    var c = Kit.Pc(cls, sp.Id, 5, "x", s => s.Lineage = l.Id);
                    Assert.All(l.Cantrips, s => Assert.Contains(s, c.Cantrips));
                    Assert.All(l.Traits, t => Assert.Contains(t, c.Features));
                    Assert.All(l.SpellsByLevel.Values, s => Assert.Contains(s, Stats.CastableSpells(c)));
                }
    }

    [Fact]
    public void ATieflingsOwnCantrips_DoNotTakeTheClerics()
    {
        int plain = Kit.Pc("cleric").Cantrips.Count;
        Assert.True(Pc("tiefling", "infernal", "cleric").Cantrips.Count >= plain + 2);
    }

    [Fact]
    public void Dragonborn_BreatheOnAllInTheCone_AndResistTheirOwnKind()
    {
        var d = Pc("dragonborn", "red");
        Assert.True(Stats.IsResistant(Kit.Rules, d, "fire"));
        var (a, b, far) = (Foe("a", 7), Foe("b", 8), Foe("c", 20));
        var ctx = Kit.Ctx(1, d, a, b, far);
        Kit.Fight(ctx, "p", "a", "b", "c");
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "p", FeatureId = "breath_fire", ActionId = "breath_weapon", TargetId = "a" });
        Assert.Equal(2, r.Events.Of(RuleEvents.SaveRolled).Count);
        Assert.True(a.Hp < 300 && b.Hp < 300 && far.Hp == 300);
        Assert.Equal(1, d.ResourceLeft("breath_weapon"));
        Assert.True(ctx.Encounter!.Turn.ActionUsed);
    }

    [Fact]
    public void Gnomes_AreSmall_AndHardToFool()
    {
        var g = Pc("gnome", "forest_gnome");
        Assert.Equal(Size.Small, g.Size);
        var ctx = Kit.Ctx(1, g);
        Assert.NotEmpty(Checks.SavingThrow(ctx, g, Ability.Wis, 12).AdvantageReasons);
        Assert.Empty(Checks.SavingThrow(ctx, g, Ability.Con, 12).AdvantageReasons);
    }

    [Theory]
    [InlineData("fire", "fire")]
    [InlineData("frost", "cold")]
    [InlineData("hill", "prone")]
    public void AGoliathsBlow_CarriesTheGiantsBoon_OncePerTurn(string giant, string sign)
    {
        for (ulong seed = 1; seed < 40; seed++)
        {
            var g = Pc("goliath", giant, level: 5); var f = Foe();
            var ctx = Kit.Ctx(seed, g, f);
            Kit.Fight(ctx, "p", "f");
            var one = Kit.Do(ctx, Strike(g, "f")).Events; var two = Kit.Do(ctx, Strike(g, "f")).Events;
            var all = one.Concat(two).ToList();
            if (all.Of(RuleEvents.DamageApplied).Count == 0) continue;
            Assert.Contains(sign, Json.Serialize(all));
            Assert.Equal(2, g.ResourceLeft("giant_ancestry"));
            return;
        }
        Assert.Fail("never hit");
    }

    [Theory]
    [InlineData("stone")]
    [InlineData("storm")]
    public void AGoliathAnswersABlow(string giant)
    {
        for (ulong seed = 1; seed < 40; seed++)
        {
            var g = Pc("goliath", giant); g.MaxHp = g.Hp = 90; var f = Foe();
            var ctx = Kit.Ctx(seed, g, f);
            Kit.Fight(ctx, "f", "p");
            var r = Kit.Do(ctx, Strike(f, "p"));
            if (r.Events.Of(RuleEvents.ReactionTaken).Count == 0) continue;
            Assert.Equal(1, g.ResourceLeft("giant_ancestry"));
            if (giant == "storm") Assert.True(f.Hp < 300);
            return;
        }
        Assert.Fail("never answered");
    }

    [Fact]
    public void TheCloudGiantsKin_StepsThroughTheAir_ForAUseOfTheirAncestry()
    {
        var g = Pc("goliath", "cloud");
        var ctx = Kit.Ctx(1, g, Foe("f", 12));
        Kit.Fight(ctx, "p", "f");
        Kit.Do(ctx, CombatCommand.Cast("p", "misty_step", null, new GridPos(5, 9)));
        Assert.Equal((new GridPos(5, 9), 1), (g.Pos, g.ResourceLeft("giant_ancestry")));
    }

    [Fact]
    public void ALineage_ComesFromTheWords_OrFromTheName()
    {
        Assert.Equal("silver", CampaignFactory.LineageFor(Kit.Rules, "dragonborn", "an old silver dragonborn with a limp", "Vess"));
        Assert.Equal("storm", CampaignFactory.LineageFor(Kit.Rules, "goliath", "kin of a storm giant", "Vess"));
        Assert.Null(CampaignFactory.LineageFor(Kit.Rules, "human", "", "Vess"));
        Assert.True(Enumerable.Range(0, 40).Select(i => CampaignFactory.LineageFor(Kit.Rules, "dragonborn", "", "Name" + i)).Distinct().Count() > 5);
        Assert.Equal(CampaignFactory.LineageFor(Kit.Rules, "dragonborn", "", "Vess"), CampaignFactory.LineageFor(Kit.Rules, "dragonborn", "", "Vess"));
    }
}
