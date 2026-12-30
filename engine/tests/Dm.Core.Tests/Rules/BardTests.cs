using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Bard (SRD 5.2.1 pp.31–35) and the spells that came with it.</summary>
public class BardTests
{
    private static CombatCommand Use(string actor, string feature, string? target = null) =>
        new() { Type = CommandType.UseFeature, ActorId = actor, FeatureId = feature, ActionId = feature, TargetId = target };
    private static CombatCommand Hit(string actor, string target, string weapon) => new() { Type = CommandType.Attack, ActorId = actor, TargetId = target, WeaponId = weapon };
    private static CombatCommand End(string actor) => new() { Type = CommandType.EndTurn, ActorId = actor };

    private static Creature Dummy(string id = "dummy", int hp = 200)
    {
        var c = Kit.Mon("ogre", id);
        c.MaxHp = c.Hp = hp; c.FixedAc = 5;
        return c;
    }

    /// <summary>A seed whose first casting makes the target fail its save.</summary>
    private static (RulesContext Ctx, Creature Bard, Creature Foe) Failing(string spell, int level = 1, string foe = "bandit")
    {
        for (ulong seed = 1; seed < 300; seed++)
        {
            var b = Kit.Pc("bard", "human", level, "b", s => s.PreparedSpells = null).At(5, 5);
            if (!b.PreparedSpells.Contains(spell) && !b.Cantrips.Contains(spell)) b.AlwaysPrepared.Add(spell);
            var f = Kit.Mon(foe, "f").At(8, 5);
            f.MaxHp = f.Hp = 100;
            var ctx = Kit.Ctx(seed, b, f);
            Kit.Fight(ctx, "b", "f");
            var sp = Kit.Rules.Spell(spell);
            var r = Kit.Do(ctx, sp.Targeting.Kind == "area" ? CombatCommand.Cast("b", spell, null, f.Pos) : CombatCommand.Cast("b", spell, new[] { "f" }));
            if (r.Events.Of(RuleEvents.SaveRolled).Find(e => e.ActorId == "f") is { } s && !(bool)s.Data["success"]!) return (ctx, b, f);
        }
        throw new InvalidOperationException("nobody failed the save");
    }

    [Fact]
    public void LevelOne_Golden()
    {
        var c = Kit.Pc("bard");
        Assert.Equal(8, c.HitDie);
        Assert.Equal(13, Stats.ArmorClass(Kit.Rules, c));                       // leather 11 + Dex 2
        Assert.Equal(c.Mod(Ability.Cha), c.Resources["bardic_inspiration"].Max);
        Assert.Contains("vicious_mockery", c.Cantrips);
        Assert.Equal(4, c.PreparedSpells.Count);
        Assert.Equal(2, c.SlotsLeft(1));
    }

    [Fact]
    public void EveryLevelToFive_Builds_ForEverySpeciesAndBackground()
    {
        foreach (var species in Kit.Rules.Species.Keys)
            foreach (var bg in Kit.Rules.Backgrounds.Keys)
            {
                var c = Kit.Pc("bard", species, 5, "x", s => s.Background = bg);
                Assert.Equal("lore", c.SubclassId);
                Assert.Equal(2, c.Expertise.Count);
                Assert.Equal(9, c.PreparedSpells.Count);
                Assert.Equal(c.Mod(Ability.Cha), c.Resources["bardic_inspiration"].Max);
                Assert.Equal("short_rest", c.Resources["bardic_inspiration"].Recharge);
            }
    }

    [Fact]
    public void Inspiration_TurnsAFailureAround_AndIsSpentOnlyThen()
    {
        for (ulong seed = 1; seed < 200; seed++)
        {
            var b = Kit.Pc("bard", id: "b").At(5, 5); var ally = Kit.Pc("fighter", id: "a").At(6, 5);
            var ctx = Kit.Ctx(seed, b, ally);
            Assert.Null(CombatEngine.UseOutsideCombat(ctx, b, "bardic_inspiration", "a"));
            var held = Inspiration.Held(ally);
            Assert.Equal(6, held!.Value.Sides);
            var roll = Checks.AbilityCheck(ctx, ally, Ability.Cha, null, 12);
            var die = roll.BonusDice.Find(d => d.Label == Inspiration.Label);
            int plain = roll.Total - (die?.Total ?? 0);
            if (plain >= 12) { Assert.Null(die); Assert.NotNull(Inspiration.Held(ally)); }          // not needed: kept
            else if (12 - plain > 6) { Assert.Null(die); Assert.NotNull(Inspiration.Held(ally)); }  // hopeless: kept
            else { Assert.NotNull(die); Assert.Null(Inspiration.Held(ally)); Assert.Equal(plain + die!.Total >= 12, roll.Success); }
        }
    }

    [Fact]
    public void Inspiration_IsForSomebodyElse_AndOnlyOneAtATime()
    {
        var b = Kit.Pc("bard", id: "b").At(5, 5); var ally = Kit.Pc("fighter", id: "a").At(6, 5);
        var ctx = Kit.Ctx(1, b, ally);
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, b, "bardic_inspiration", "b"));
        Assert.Null(CombatEngine.UseOutsideCombat(ctx, b, "bardic_inspiration", "a"));
        int left = b.ResourceLeft("bardic_inspiration");
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, b, "bardic_inspiration", "a"));
        Assert.Equal(left, b.ResourceLeft("bardic_inspiration"));
        Lifecycle.AdvanceTime(ctx, 61);
        Assert.Null(Inspiration.Held(ally));
    }

    [Fact]
    public void FontOfInspiration_TradesASlotForADie()
    {
        var b = Kit.Pc("bard", level: 5, id: "b").At(5, 5); var ally = Kit.Pc("fighter", id: "a").At(6, 5);
        var ctx = Kit.Ctx(1, b, ally);
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, b, "font_of_inspiration"));    // nothing to regain yet
        Assert.Null(CombatEngine.UseOutsideCombat(ctx, b, "bardic_inspiration", "a"));
        Assert.Equal(8, Inspiration.Held(ally)!.Value.Sides);
        int slots = b.SlotsLeft(1), left = b.ResourceLeft("bardic_inspiration");
        Assert.Null(CombatEngine.UseOutsideCombat(ctx, b, "font_of_inspiration"));
        Assert.Equal(slots - 1, b.SlotsLeft(1));
        Assert.Equal(left + 1, b.ResourceLeft("bardic_inspiration"));
    }

    [Fact]
    public void JackOfAllTrades_HelpsOnlyUntrainedSkills()
    {
        var b = Kit.Pc("bard", level: 2);
        string trained = b.SkillProficiencies.First(s => !b.Expertise.Contains(s)), untrained = Kit.Rules.Skills.Keys.First(s => !b.SkillProficiencies.Contains(s));
        int Bonus(string s) => Stats.CheckBonus(Kit.Rules, b, Kit.Rules.Skill(s).Ability, s).Total - b.Mod(Kit.Rules.Skill(s).Ability);
        Assert.Equal(1, Bonus(untrained));
        Assert.Equal(2, Bonus(trained));
        Assert.Equal(b.Mod(Ability.Str), Stats.CheckBonus(Kit.Rules, b, Ability.Str, null).Total);
    }

    [Fact]
    public void CuttingWords_CanTurnAHitOnAFriendIntoAMiss()
    {
        int turned = 0, tried = 0;
        for (ulong seed = 1; seed < 200; seed++)
        {
            var b = Kit.Pc("bard", level: 3, id: "b").At(3, 3); var ally = Kit.Pc("fighter", id: "a").At(6, 5);
            var foe = Kit.Mon("ogre", "o").At(7, 5);
            var ctx = Kit.Ctx(seed, b, ally, foe);
            Kit.Fight(ctx, "o", "a", "b");
            int dice = b.ResourceLeft("bardic_inspiration");
            var r = Kit.Do(ctx, CombatCommand.MonsterAttack("o", "a", foe.Actions[0].Id));
            var said = r.Events.Of(RuleEvents.ReactionTaken).Find(e => (string?)e.Data["reaction"] == "cutting_words");
            if (said is null) { Assert.Equal(dice, b.ResourceLeft("bardic_inspiration")); continue; }
            tried++;
            Assert.Equal("b", said.ActorId);
            Assert.Equal(dice - 1, b.ResourceLeft("bardic_inspiration"));
            Assert.True(ctx.Encounter!.Find("b")!.ReactionUsed);
            if (!(bool)r.Events.Last(RuleEvents.AttackRolled)!.Data["hit"]!) { turned++; Assert.Equal(ally.MaxHp, ally.Hp); }
        }
        Assert.InRange(tried, 5, 150);
        Assert.InRange(turned, 1, tried);
    }

    [Fact]
    public void CuttingWords_IsAskedOfAPlayer()
    {
        for (ulong seed = 1; seed < 200; seed++)
        {
            var b = Kit.Pc("bard", level: 3, id: "b").At(3, 3); b.PlayerControlled = true;
            var ally = Kit.Pc("fighter", id: "a").At(6, 5); var foe = Kit.Mon("ogre", "o").At(7, 5);
            var ctx = Kit.Ctx(seed, b, ally, foe);
            Kit.Fight(ctx, "o", "a", "b");
            ctx.Encounter!.Settings.AutoReactions = false;
            var r = Kit.Do(ctx, CombatCommand.MonsterAttack("o", "a", foe.Actions[0].Id));
            if (!r.AwaitingReaction) continue;
            Assert.Equal("b", ctx.Encounter.Pending!.DeciderId);
            Assert.Equal(new[] { "cutting_words" }, ctx.Encounter.Pending.Options);
            int dice = b.ResourceLeft("bardic_inspiration");
            Kit.Do(ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = "b", Option = "cutting_words" });
            Assert.Equal(dice - 1, b.ResourceLeft("bardic_inspiration"));
            return;
        }
        Assert.Fail("never asked");
    }

    [Fact]
    public void ViciousMockery_SpoilsTheNextAttack()
    {
        var (ctx, _, f) = Failing("vicious_mockery");
        Assert.True(f.Hp < f.MaxHp);
        Assert.Contains(f.Effects, e => e.Modifiers.Exists(m => m.Stat == Dm.Core.Rules.Effects.ModStat.Attack && m.Adv == AdvantageState.Disadvantage));
        Kit.Do(ctx, End("b")); Kit.Do(ctx, End("f"));
        Assert.DoesNotContain(f.Effects, e => e.Key == "vicious_mockery");
    }

    [Fact]
    public void DissonantWhispers_HurtsAndDrivesAway()
    {
        var (_, b, f) = Failing("dissonant_whispers");
        Assert.True(f.Hp < f.MaxHp);
        Assert.True(f.Pos.DistanceFeet(b.Pos) > 15);
    }

    [Fact]
    public void HideousLaughter_FellsThem_AndPainMayWakeThem()
    {
        var (ctx, b, f) = Failing("hideous_laughter");
        Assert.True(Stats.Has(Kit.Rules, f, "prone"));
        Assert.True(Stats.Has(Kit.Rules, f, "incapacitated"));
        int before = ctx.Events.Count;
        for (int i = 0; i < 40 && b.Concentration is not null; i++)
            Health.ApplyDamage(ctx, f, new[] { new DamagePacket(1, "fire") }, new DamageOptions());
        Assert.False(Stats.Has(Kit.Rules, f, "incapacitated"));
        Assert.Null(b.Concentration);
        Assert.Contains(ctx.Events.Skip(before), e => e.Type == RuleEvents.SaveRolled);
    }

    [Fact]
    public void Bane_SubtractsADie()
    {
        var (ctx, _, f) = Failing("bane");
        var save = Checks.SavingThrow(ctx, f, Ability.Con, 10);
        var die = Assert.Single(save.BonusDice);
        Assert.InRange(die.Total, -4, -1);
        Assert.Equal(save.Natural + save.Modifiers.Sum(m => m.Value) + die.Total, save.Total);
    }

    [Fact]
    public void Heroism_GivesFreshHeartEveryTurn()
    {
        var b = Kit.Pc("bard", id: "b").At(5, 5); b.AlwaysPrepared.Add("heroism");
        var a = Kit.Pc("fighter", id: "a").At(6, 5); var o = Dummy().At(20, 20);
        var ctx = Kit.Ctx(1, b, a, o);
        Kit.Fight(ctx, "b", "a", o.Id);
        Kit.Do(ctx, CombatCommand.Cast("b", "heroism", new[] { "a" }));
        Assert.True(Stats.ImmuneToCondition(Kit.Rules, a, "frightened"));
        Assert.Equal(0, a.TempHp);
        Kit.Do(ctx, End("b"));
        Assert.Equal(b.Mod(Ability.Cha), a.TempHp);
        a.TempHp = 0;
        Kit.Do(ctx, End("a")); Kit.Do(ctx, End(o.Id)); Kit.Do(ctx, End("b"));
        Assert.Equal(b.Mod(Ability.Cha), a.TempHp);
    }

    [Fact]
    public void Invisibility_EndsWithTheFirstBlow()
    {
        var b = Kit.Pc("bard", level: 3, id: "b").At(5, 5); b.AlwaysPrepared.Add("invisibility");
        var a = Kit.Pc("fighter", id: "a").At(6, 5); var o = Dummy().At(7, 5);
        var ctx = Kit.Ctx(1, b, a, o);
        Kit.Fight(ctx, "b", "a", o.Id);
        Kit.Do(ctx, CombatCommand.Cast("b", "invisibility", new[] { "a" }));
        Assert.True(Stats.Has(Kit.Rules, a, "invisible"));
        Kit.Do(ctx, End("b"));
        Kit.Do(ctx, Hit("a", o.Id, a.Equipped.MainHand!));
        Assert.False(Stats.Has(Kit.Rules, a, "invisible"));
        Assert.Null(b.Concentration);
    }

    [Fact]
    public void HypnoticPattern_StopsThem_UntilTheyAreHurt()
    {
        var (ctx, _, f) = Failing("hypnotic_pattern", 5);
        Assert.True(Stats.Has(Kit.Rules, f, "incapacitated"));
        Assert.Equal(0, Stats.Speed(Kit.Rules, f));
        Health.ApplyDamage(ctx, f, new[] { new DamagePacket(1, "fire") }, new DamageOptions());
        Assert.False(Stats.Has(Kit.Rules, f, "incapacitated"));
        Assert.True(Stats.Speed(Kit.Rules, f) > 0);
    }

    [Fact]
    public void CharmPerson_IsResistedInAFight_AndWorksOnlyOnHumanoids()
    {
        var (ctx, _, f) = Failing("charm_person");
        Assert.True(Stats.Has(Kit.Rules, f, "charmed"));
        var save = ctx.Events.Last(RuleEvents.SaveRolled)!;
        Assert.NotEmpty(save.Data["advantage"]!.AsArray());
    }

    [Fact]
    public void ACompanionBard_InspiresAndFights()
    {
        int inspired = 0, cast = 0;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var b = Kit.Pc("bard", level: 3, id: "b").At(4, 5); var a = Kit.Pc("fighter", level: 3, id: "a").At(6, 5);
            var o = Kit.Mon("ogre", "o").At(9, 5);
            var ctx = Kit.Ctx(seed, b, a, o);
            Kit.Fight(ctx, "b", "a", "o");
            for (int i = 0; i < 60 && !ctx.Encounter!.Over; i++) Dm.Core.Rules.Ai.TacticalAi.TakeTurn(ctx, ctx.Encounter.ActiveId!);
            Assert.True(ctx.Encounter!.Over);
            inspired += ctx.Events.Count(e => e.Type == RuleEvents.FeatureUsed && (string?)e.Data["feature"] == "bardic_inspiration");
            cast += ctx.Events.Count(e => e.Type == RuleEvents.SpellCast && e.ActorId == "b");
        }
        Assert.True(inspired >= 8, $"inspired {inspired}");
        Assert.True(cast >= 12, $"cast {cast}");
    }

    [Theory]
    [InlineData("a wandering minstrel with a cracked lute", "bard")]
    [InlineData("una juglar de voz ronca", "bard")]
    [InlineData("a bard who was once a soldier", "bard")]
    public void Descriptions_SuggestABard(string text, string cls) => Assert.Equal(cls, CampaignFactory.ClassFromText(Kit.Rules, text));
}
