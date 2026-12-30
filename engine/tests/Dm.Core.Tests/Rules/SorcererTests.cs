using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Sorcerer (SRD 5.2.1 pp.64–70), Metamagic and the spells that came with it.</summary>
public class SorcererTests
{
    private static CombatCommand Use(string feature, string action) => new() { Type = CommandType.UseFeature, ActorId = "s", FeatureId = feature, ActionId = action };

    private static (RulesContext Ctx, Creature S, Creature Foe) Duel(ulong seed, int level, params string[] spells)
    {
        var s = Kit.Pc("sorcerer", "human", level, "s").At(5, 5);
        foreach (var id in spells) if (!Stats.CastableSpells(s).Contains(id)) s.AlwaysPrepared.Add(id);
        var f = Kit.Mon("ogre", "f").At(9, 5);
        f.MaxHp = f.Hp = 300; f.FixedAc = 5;
        var ctx = Kit.Ctx(seed, s, f);
        Kit.Fight(ctx, "s", "f");
        return (ctx, s, f);
    }

    [Fact]
    public void EveryLevelToFive_Builds_ForEverySpecies()
    {
        foreach (var species in Kit.Rules.Species.Keys)
            for (int level = 1; level <= 5; level++)
            {
                var c = Kit.Pc("sorcerer", species, level);
                Assert.Equal(new[] { 2, 4, 6, 7, 9 }[level - 1], c.PreparedSpells.Count);
                Assert.Equal(level < 2 ? 0 : level, c.ResourceLeft(Metamagic.Points));
                Assert.Equal(10 + c.Mod(Ability.Dex) + (level >= 3 ? c.Mod(Ability.Cha) : 0), Stats.ArmorClass(Kit.Rules, c));
            }
    }

    [Fact]
    public void MetamagicOptions_AreChosen()
    {
        var c = Kit.Pc("sorcerer", level: 2, tweak: s => { s.FeatureChoices["metamagic"] = Metamagic.Twinned; s.FeatureChoices["metamagic_second"] = Metamagic.Heightened; });
        Assert.True(c.HasFeature(Metamagic.Twinned) && c.HasFeature(Metamagic.Heightened));
        Assert.False(c.HasFeature(Metamagic.Quickened) || c.HasFeature(Metamagic.Empowered));
    }

    [Fact]
    public void InnateSorcery_RaisesTheDc_AndGivesAdvantage()
    {
        var (ctx, s, _) = Duel(3, 1);
        int dc = Stats.SpellSaveDc(Kit.Rules, s);
        Assert.True(Kit.Do(ctx, Use("innate_sorcery", "innate_sorcery")).Ok);
        Assert.Equal(dc + 1, Stats.SpellSaveDc(Kit.Rules, s));
        var r = Kit.Do(ctx, CombatCommand.Cast("s", "sorcerous_burst", new[] { "f" }));
        Assert.NotEmpty(r.Events.Last(RuleEvents.AttackRolled)!.Data["advantage"]!.AsArray());
    }

    [Fact]
    public void QuickenedSpell_TakesTheBonusAction_AndThenOnlyCantrips()
    {
        var (ctx, s, _) = Duel(1, 5, "scorching_ray", "fireball");
        int points = s.ResourceLeft(Metamagic.Points);
        Assert.True(Kit.Do(ctx, Use(Metamagic.Quickened, Metamagic.Quickened)).Ok);
        Assert.Equal(points, s.ResourceLeft(Metamagic.Points));                              // paid only when cast
        Assert.Equal("bonus", CombatEngine.GetLegalActions(ctx, "s").Single(a => a.SpellId == "fireball").Cost);
        Assert.True(Kit.Do(ctx, CombatCommand.Cast("s", "fireball", null, new GridPos(9, 5))).Ok);
        Assert.Equal(points - 2, s.ResourceLeft(Metamagic.Points));
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.False(ctx.Encounter.Turn.ActionUsed);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("s", "scorching_ray", new[] { "f", "f", "f" })).Ok);
        Assert.True(Kit.Do(ctx, CombatCommand.Cast("s", "sorcerous_burst", new[] { "f" })).Ok);
    }

    [Fact]
    public void AnOptionThatDoesNotFit_StaysReady_AndCostsNothing()
    {
        var (ctx, s, _) = Duel(1, 5, "misty_step");
        Assert.True(Kit.Do(ctx, Use(Metamagic.Empowered, Metamagic.Empowered)).Ok);
        Assert.True(Kit.Do(ctx, CombatCommand.Cast("s", "misty_step", null, new GridPos(5, 7))).Ok);
        Assert.Equal(5, s.ResourceLeft(Metamagic.Points));
        Assert.Equal(Metamagic.Empowered, ctx.Encounter!.Turn.Metamagic);
        Assert.True(Kit.Do(ctx, Use(Metamagic.Empowered, Metamagic.Empowered)).Ok);          // put away again
        Assert.Null(ctx.Encounter.Turn.Metamagic);
    }

    [Fact]
    public void EmpoweredSpell_OnlyHelpsOnAverage_TwinnedTakesOneMore_HeightenedMakesSavingHarder()
    {
        int plain = 0, more = 0;
        for (ulong seed = 1; seed <= 150; seed++)
            foreach (bool strong in new[] { false, true })
            {
                var (ctx, _, f) = Duel(seed, 5, "fireball");
                var cast = CombatCommand.Cast("s", "fireball", null, new GridPos(9, 5));
                if (strong) cast.Metamagic = Metamagic.Empowered;
                Assert.True(Kit.Do(ctx, cast).Ok);
                if (strong) more += 300 - f.Hp; else plain += 300 - f.Hp;
            }
        Assert.True(more > plain, $"{more} should beat {plain}");

        var s = Kit.Pc("sorcerer", level: 3, id: "s", tweak: x => { x.FeatureChoices["metamagic"] = Metamagic.Twinned; x.FeatureChoices["metamagic_second"] = Metamagic.Heightened; }).At(5, 5);
        s.AlwaysPrepared.Add("charm_person");
        var a = Kit.Mon("bandit", "a").At(8, 5); var b = Kit.Mon("bandit", "b").At(8, 6);
        var two = Kit.Ctx(1, s, a, b);
        Kit.Fight(two, "s", "a", "b");
        Assert.False(CombatEngine.Execute(two, CombatCommand.Cast("s", "charm_person", new[] { "a", "b" }, slotLevel: 1)).Ok);
        Assert.True(Kit.Do(two, Use(Metamagic.Twinned, Metamagic.Twinned)).Ok);
        Assert.Equal(2, CombatEngine.GetLegalActions(two, "s").Single(x => x.SpellId == "charm_person").MaxTargets);
        Assert.Equal(2, Kit.Do(two, CombatCommand.Cast("s", "charm_person", new[] { "a", "b" }, slotLevel: 1)).Events.Of(RuleEvents.SaveRolled).Count);

        s.Resources[Metamagic.Points].Current = 3;
        var hard = Kit.Ctx(1, s, a, b);
        Kit.Fight(hard, "s", "a", "b");
        var cmd = CombatCommand.Cast("s", "command", new[] { "a" }); cmd.Metamagic = Metamagic.Heightened;
        var save = Kit.Do(hard, cmd).Events.Last(RuleEvents.SaveRolled)!;
        Assert.NotEmpty(save.Data["disadvantage"]!.AsArray());
    }

    [Fact]
    public void FontOfMagic_TurnsSlotsAndPointsIntoEachOther()
    {
        var s = Kit.Pc("sorcerer", level: 3, id: "s").At(5, 5);
        var ctx = Kit.Ctx(1, s);
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, s, "slot_to_points"));             // nothing spent yet
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, s, "points_to_slot"));
        s.Resources[Creature.SlotKey(2)].Current = 0;
        Assert.Null(CombatEngine.UseOutsideCombat(ctx, s, "points_to_slot"));                // three points: a level 2 slot
        Assert.Equal((1, 0), (s.SlotsLeft(2), s.ResourceLeft(Metamagic.Points)));
        Assert.Null(CombatEngine.UseOutsideCombat(ctx, s, "slot_to_points"));
        Assert.Equal((3, 1), (s.SlotsLeft(1), s.ResourceLeft(Metamagic.Points)));
    }

    [Fact]
    public void SorcerousRestoration_WorksOncePerLongRest()
    {
        var s = Kit.Pc("sorcerer", level: 5, id: "s").At(5, 5);
        var ctx = Kit.Ctx(1, s);
        s.Resources[Metamagic.Points].Current = 0;
        Resting.ShortRest(ctx, new[] { s });
        Assert.Equal(2, s.ResourceLeft(Metamagic.Points));
        Resting.ShortRest(ctx, new[] { s });
        Assert.Equal(2, s.ResourceLeft(Metamagic.Points));
    }

    [Fact]
    public void SorcerousBurst_PicksATypeThatHurts_AndEightsRollOn()
    {
        bool burst = false;
        for (ulong seed = 1; seed < 80; seed++)
        {
            var (ctx, _, f) = Duel(seed, 1);
            f.Resistances.Add("fire"); f.Immunities.Add("lightning");
            var hit = Kit.Do(ctx, CombatCommand.Cast("s", "sorcerous_burst", new[] { "f" })).Events.Last(RuleEvents.DamageApplied);
            if (hit is null) continue;
            Assert.Contains("cold", hit.Text + Dm.Core.Common.Json.Serialize(hit.Data));
            burst |= 300 - f.Hp > 16;                                                        // more than a critical 2d8 can show
        }
        Assert.True(burst);
    }

    [Fact]
    public void ChromaticOrb_LeapsOnce_WhenDiceMatch()
    {
        int leaps = 0;
        for (ulong seed = 1; seed < 80; seed++)
        {
            var (ctx, _, _) = Duel(seed, 1, "chromatic_orb");
            foreach (var (id, y) in new[] { ("g", 7), ("h", 3) })
            {
                var other = Kit.Mon("ogre", id).At(9, y);
                other.FixedAc = 1;
                ctx.Creatures[id] = other;
            }
            Kit.Fight(ctx, "s", "f", "g", "h");
            var r = Kit.Do(ctx, CombatCommand.Cast("s", "chromatic_orb", new[] { "f" }));
            int n = r.Events.Of(RuleEvents.RiderApplied).Count(e => e.Data["rider"]?.ToString() == "leap");
            Assert.True(n <= 1);
            leaps += n;
        }
        Assert.True(leaps > 5, $"{leaps} leaps");
    }
}
