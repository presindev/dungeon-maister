using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

public class HealthTests
{
    private static Rulepack R => Kit.Rules;
    private static DamagePacket[] Dmg(int n, string type = "slashing") => new[] { new DamagePacket(n, type) };

    [Fact]
    public void Resistance_Halves_Vulnerability_Doubles_Immunity_Negates()
    {
        var sk = Kit.Mon("skeleton");                       // vulnerable bludgeoning, immune poison
        var ctx = Kit.Ctx(1, sk);
        Assert.Equal(6, Health.ApplyDamage(ctx, sk, Dmg(3, "bludgeoning")).Total);
        Assert.Equal(0, Health.ApplyDamage(ctx, sk, Dmg(9, "poison")).Total);
        var dwarf = Kit.Pc("fighter", "dwarf");
        var c2 = Kit.Ctx(1, dwarf);
        Assert.Equal(3, Health.ApplyDamage(c2, dwarf, Dmg(7, "poison")).Total);   // halved, rounded down
    }

    [Fact]
    public void ResistanceAndVulnerability_OrderIsResistThenDouble()
    {
        var c = Kit.Mon("commoner");
        c.Hp = c.MaxHp = 100;
        c.Resistances.Add("fire");
        c.Vulnerabilities.Add("fire");
        var ctx = Kit.Ctx(1, c);
        // SRD 5.2.1 p.17: resistance (halve) is applied before vulnerability (double): 25 → 12 → 24.
        Assert.Equal(24, Health.ApplyDamage(ctx, c, Dmg(25, "fire")).Total);
    }

    [Fact]
    public void TemporaryHitPoints_AbsorbFirst_AndDoNotStack()
    {
        var f = Kit.Pc("fighter");
        var ctx = Kit.Ctx(1, f);
        Health.GrantTempHp(ctx, f, 5);
        Health.GrantTempHp(ctx, f, 3);                       // lower: keep 5
        Assert.Equal(5, f.TempHp);
        var res = Health.ApplyDamage(ctx, f, Dmg(7));
        Assert.Equal(5, res.TempHpAbsorbed);
        Assert.Equal(0, f.TempHp);
        Assert.Equal(f.MaxHp - 2, f.Hp);
        Health.Heal(ctx, f, 50);
        Assert.Equal(f.MaxHp, f.Hp);                         // healing never exceeds the maximum
    }

    [Fact]
    public void Monster_DiesAtZero_PlayerCharacter_FallsUnconscious()
    {
        var g = Kit.Mon("goblin_warrior");
        var f = Kit.Pc("fighter");
        var ctx = Kit.Ctx(1, g, f);
        Assert.True(Health.ApplyDamage(ctx, g, Dmg(10)).Died);
        Assert.True(g.Dead);
        var res = Health.ApplyDamage(ctx, f, Dmg(f.MaxHp + 3));
        Assert.True(res.Downed);
        Assert.False(f.Dead);
        Assert.Equal(0, f.Hp);
        Assert.True(Stats.Has(R, f, "unconscious"));
        Assert.True(Stats.Has(R, f, "prone"));               // Unconscious implies Prone and Incapacitated
        Assert.False(Stats.CanAct(R, f));
        Assert.True(Health.IsDying(f));
    }

    [Fact]
    public void MassiveDamage_KillsOutright()
    {
        var f = Kit.Pc("fighter");                           // 12 HP: 24 damage leaves 12 over = maximum → instant death
        var ctx = Kit.Ctx(1, f);
        Health.ApplyDamage(ctx, f, Dmg(23));
        Assert.False(f.Dead);
        var g = Kit.Pc("fighter", "human", 1, "g");
        var c2 = Kit.Ctx(1, g);
        Health.ApplyDamage(c2, g, Dmg(24));
        Assert.True(g.Dead);
        Assert.Equal("massive_damage", c2.Events.Last(RuleEvents.CreatureDied)!.Get<string>("reason"));
    }

    private static (RulesContext, Creature) Dying()
    {
        var f = Kit.Pc("fighter");
        var ctx = Kit.Ctx(1, f);
        Health.ApplyDamage(ctx, f, Dmg(f.MaxHp));
        return (ctx, f);
    }

    [Fact]
    public void DeathSaves_ThreeSuccesses_Stabilise()
    {
        var (ctx, f) = Dying();
        ctx.Rng = Kit.D20(10, 15, 12);
        Health.DeathSave(ctx, f); Health.DeathSave(ctx, f);
        Assert.Equal(2, f.DeathSaves.Successes);
        Health.DeathSave(ctx, f);
        Assert.True(f.Stable);
        Assert.False(Health.IsDying(f));
        Assert.Equal(0, f.Hp);
        Assert.Equal("stable", ctx.Events.Last(RuleEvents.DeathSaveRolled)!.Get<string>("outcome"));
    }

    [Fact]
    public void DeathSaves_ThreeFailures_Kill()
    {
        var (ctx, f) = Dying();
        ctx.Rng = Kit.D20(9, 5, 2);
        Health.DeathSave(ctx, f); Health.DeathSave(ctx, f); Health.DeathSave(ctx, f);
        Assert.True(f.Dead);
        Assert.Equal("death_saves", ctx.Events.Last(RuleEvents.CreatureDied)!.Get<string>("reason"));
    }

    [Fact]
    public void DeathSave_Natural1_CountsTwice_Natural20_RevivesWithOneHp()
    {
        var (ctx, f) = Dying();
        ctx.Rng = Kit.D20(1);
        Health.DeathSave(ctx, f);
        Assert.Equal(2, f.DeathSaves.Failures);
        ctx.Rng = Kit.D20(20);
        Health.DeathSave(ctx, f);
        Assert.Equal(1, f.Hp);
        Assert.False(Stats.Has(R, f, "unconscious"));
        Assert.Equal(0, f.DeathSaves.Failures);
    }

    [Fact]
    public void DamageAtZeroHp_IsADeathSaveFailure_TwoOnACrit()
    {
        var (ctx, f) = Dying();
        Health.ApplyDamage(ctx, f, Dmg(1));
        Assert.Equal(1, f.DeathSaves.Failures);
        Health.ApplyDamage(ctx, f, Dmg(1), new DamageOptions { Crit = true });
        Assert.True(f.Dead);
    }

    [Fact]
    public void Healing_ADyingCreature_WakesIt_AndClearsDeathSaves()
    {
        var (ctx, f) = Dying();
        ctx.Rng = Kit.D20(5);
        Health.DeathSave(ctx, f);
        Health.Heal(ctx, f, 4);
        Assert.Equal(4, f.Hp);
        Assert.Equal(0, f.DeathSaves.Failures);
        Assert.False(Stats.Has(R, f, "unconscious"));
        Assert.True(Stats.Has(R, f, "prone"));               // it was lying down
        Assert.True(ctx.Events.Last(RuleEvents.HealApplied)!.Get<bool>("from_zero"));
    }

    [Fact]
    public void Stabilize_StopsDeathSaves_AndStableCreatureRecoversLater()
    {
        var (ctx, f) = Dying();
        Health.Stabilize(ctx, f, null);
        Assert.Null(Health.DeathSave(ctx, f));
        int hours = Items.RecoverStable(ctx, f);
        Assert.InRange(hours, 1, 4);
        Assert.Equal(1, f.Hp);
    }

    [Fact]
    public void KnockOut_LeavesTheTargetAtOneHp_Unconscious()
    {
        var g = Kit.Mon("goblin_warrior");
        var ctx = Kit.Ctx(1, g);
        Health.ApplyDamage(ctx, g, Dmg(30), new DamageOptions { KnockOut = true });
        Assert.False(g.Dead);
        Assert.Equal(1, g.Hp);
        Assert.True(Stats.Has(R, g, "unconscious"));
    }

    [Fact]
    public void UndeadFortitude_SavesTheZombie_UnlessRadiantOrCrit()
    {
        var z = Kit.Mon("zombie");
        var ctx = Kit.Ctx(1, z);
        ctx.Rng = Kit.D20(20);
        Health.ApplyDamage(ctx, z, Dmg(15));                 // DC 5 + 15 = 20; Con +3 → 23
        Assert.Equal(1, z.Hp);
        ctx.Rng = Kit.D20(20);
        Health.ApplyDamage(ctx, z, Dmg(5, "radiant"));
        Assert.True(z.Dead);
        var z2 = Kit.Mon("zombie", "z2");
        var c2 = Kit.Ctx(1, z2);
        c2.Rng = Kit.D20(20);
        Health.ApplyDamage(c2, z2, Dmg(15), new DamageOptions { Crit = true });
        Assert.True(z2.Dead);
    }

    [Fact]
    public void RelentlessEndurance_DropsToOneHp_OncePerLongRest()
    {
        var o = Kit.Pc("fighter", "orc");
        var ctx = Kit.Ctx(1, o);
        Health.ApplyDamage(ctx, o, Dmg(o.MaxHp + 2));
        Assert.Equal(1, o.Hp);
        Assert.Equal(0, o.ResourceLeft("relentless_endurance"));
        Health.ApplyDamage(ctx, o, Dmg(5));
        Assert.Equal(0, o.Hp);
    }

    [Fact]
    public void Bloodied_IsHalfHitPointsOrFewer()
    {
        var o = Kit.Mon("ogre");                             // 68 HP
        o.Hp = 35;
        Assert.False(o.Bloodied);
        o.Hp = 34;
        Assert.True(o.Bloodied);
    }

    [Theory]
    [InlineData(5, 10)]
    [InlineData(21, 10)]
    [InlineData(22, 11)]
    [InlineData(40, 20)]
    [InlineData(90, 30)]
    public void ConcentrationDc_IsTenOrHalfDamage_CappedAtThirty(int damage, int dc) => Assert.Equal(dc, Concentration.SaveDc(damage));

    [Fact]
    public void Concentration_BreaksOnAFailedSave_AndWhenIncapacitated()
    {
        var c = Kit.Pc("cleric", "human", 3);
        var ally = Kit.Pc("fighter", "human", 1, "ally").At(1, 0);
        var ctx = Kit.Ctx(1, c, ally);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = c.Id, SpellId = "bless", TargetIds = { "ally" } }));
        Assert.Equal("bless", c.Concentration!.Key);
        ctx.Rng = Kit.D20(19);
        Health.ApplyDamage(ctx, c, Dmg(4));
        Assert.NotNull(c.Concentration);                    // saved
        ctx.Rng = Kit.D20(2);
        Health.ApplyDamage(ctx, c, Dmg(4));
        Assert.Null(c.Concentration);
        Assert.DoesNotContain(ally.Effects, e => e.Key == "bless");
        Assert.Equal("damage", ctx.Events.Last(RuleEvents.ConcentrationEnded)!.Get<string>("reason"));

        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = c.Id, SpellId = "bless", TargetIds = { "ally" } }));
        Lifecycle.ApplyCondition(ctx, c, "stunned", "test", null);
        Assert.Null(c.Concentration);
        Assert.DoesNotContain(ally.Effects, e => e.Key == "bless");
    }

    [Fact]
    public void Concentration_SaveIsStillForced_WhenTempHpAbsorbEverything()
    {
        var c = Kit.Pc("cleric");
        var ctx = Kit.Ctx(1, c);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = c.Id, SpellId = "bless", TargetIds = { c.Id } }));
        Health.GrantTempHp(ctx, c, 10);
        ctx.Rng = Kit.D20(1);
        Health.ApplyDamage(ctx, c, Dmg(4));
        Assert.Equal(c.MaxHp, c.Hp);
        Assert.Null(c.Concentration);
    }

    [Fact]
    public void Falling_DealsD6PerTenFeet_AndKnocksProne()
    {
        var f = Kit.Pc("fighter", "human", 5);
        var ctx = Kit.Ctx(1, f);
        ctx.Rng = Kit.Dice((6, 4), (6, 2), (6, 6));
        var res = Health.Fall(ctx, f, 35);
        Assert.Equal(12, res.Total);
        Assert.True(Stats.Has(R, f, "prone"));
        var g = Kit.Pc("fighter", "human", 1, "g");
        Assert.Equal(0, Health.Fall(Kit.Ctx(1, g), g, 5).Total);
        Assert.False(Stats.Has(R, g, "prone"));
    }

    [Fact]
    public void DamageEvent_ReportsPartsAndState()
    {
        var o = Kit.Mon("ogre");
        var ctx = Kit.Ctx(1, o);
        Health.ApplyDamage(ctx, o, new[] { new DamagePacket(30, "slashing"), new DamagePacket(6, "fire") }, new DamageOptions { SourceId = "x", Key = "test" });
        var ev = ctx.Events.Last(RuleEvents.DamageApplied)!;
        Assert.Equal(36, ev.Get<int>("amount"));
        Assert.Equal(68, ev.Get<int>("hp_before"));
        Assert.Equal(32, ev.Get<int>("hp_after"));
        Assert.True(ev.Get<bool>("bloodied"));
        Assert.Equal(2, ev.Data["parts"]!.AsArray().Count);
        Assert.Equal(o.Id, ev.TargetId);
    }

    [Fact]
    public void PetrifiedCreature_ResistsEverything()
    {
        var o = Kit.Mon("ogre");
        var ctx = Kit.Ctx(1, o);
        Lifecycle.ApplyCondition(ctx, o, "petrified", "test", null);
        Assert.Equal(5, Health.ApplyDamage(ctx, o, Dmg(10, "force")).Total);
        Assert.True(Stats.ImmuneToCondition(R, o, "poisoned"));
    }
}
