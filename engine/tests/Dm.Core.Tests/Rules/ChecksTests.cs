using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Tests.Rules;

public class ChecksTests
{
    private static Rulepack R => Kit.Rules;

    private static RulesContext With(Creature c, params int[] d20s)
    {
        var ctx = Kit.Ctx(1, c);
        ctx.Rng = Kit.D20(d20s);
        return ctx;
    }

    [Fact]
    public void AbilityCheck_AddsAbilityModifierAndProficiency()
    {
        var c = Kit.Pc("rogue", "halfling");                // Dex 17 (+3), Stealth with Expertise: +3 + 2×2 = +7
        var r = Checks.SkillCheck(With(c, 10), c, "stealth", 15);
        Assert.Equal(17, r.Total);
        Assert.True(r.Success);
        Assert.Equal(7, Stats.CheckBonus(R, c, Ability.Dex, "stealth").Total);
        Assert.Equal(c.Mod(Ability.Str), Stats.CheckBonus(R, c, Ability.Str, "athletics").Total - (c.SkillProficiencies.Contains("athletics") ? 2 : 0));
    }

    [Fact]
    public void Check_MeetsDc_Succeeds_BelowFails()
    {
        var c = Kit.Mon("commoner");                         // all 10s, no proficiency
        Assert.True(Checks.AbilityCheck(With(c, 12), c, Ability.Str, null, 12).Success);
        Assert.False(Checks.AbilityCheck(With(c, 11), c, Ability.Str, null, 12).Success);
    }

    [Fact]
    public void Natural20_DoesNotAutoSucceedAnAbilityCheck_NorNatural1AutoFail()
    {
        var c = Kit.Mon("commoner");
        Assert.False(Checks.AbilityCheck(With(c, 20), c, Ability.Str, null, 25).Success);
        Assert.True(Checks.AbilityCheck(With(c, 1), c, Ability.Str, null, 1).Success);
        Assert.False(Checks.SavingThrow(With(c, 20), c, Ability.Dex, 25).Success);
    }

    [Fact]
    public void AdvantageAndDisadvantage_TakeHigherLower_AndCancel()
    {
        var c = Kit.Mon("commoner");
        Assert.Equal(15, Checks.AbilityCheck(With(c, 4, 15), c, Ability.Str, null, null, new RollOptions { Advantage = true }).Total);
        Assert.Equal(4, Checks.AbilityCheck(With(c, 4, 15), c, Ability.Str, null, null, new RollOptions { Disadvantage = true }).Total);
        var both = Checks.AbilityCheck(With(c, 4, 15), c, Ability.Str, null, null, new RollOptions { Advantage = true, Disadvantage = true });
        Assert.Equal(4, both.Total);
        Assert.Equal(AdvantageState.Normal, both.Roll.Mode);
    }

    [Fact]
    public void SavingThrow_AddsProficiency_OnlyWhenProficient()
    {
        var f = Kit.Pc("fighter");                           // Str 17 (+3) proficient; Wis 12 (+1) not
        Assert.Equal(3 + 2, Stats.SaveBonus(R, f, Ability.Str).Total);
        Assert.Equal(1, Stats.SaveBonus(R, f, Ability.Wis).Total);
        Assert.Equal(10 + 5, Checks.SavingThrow(With(f, 10), f, Ability.Str, 15).Total);
    }

    [Fact]
    public void MonsterPrintedSaveAndSkillBonuses_OverrideComputedOnes()
    {
        var k = Kit.Mon("knight");
        foreach (var (ab, bonus) in R.Monster("knight").Saves)
            Assert.Equal(bonus, Stats.SaveBonus(R, k, Enum.Parse<Ability>(ab, true)).Total);
        var g = Kit.Mon("goblin_warrior");
        Assert.Equal(R.Monster("goblin_warrior").Skills["stealth"], Stats.CheckBonus(R, g, Ability.Dex, "stealth").Total);
    }

    [Fact]
    public void Exhaustion_SubtractsTwoPerLevel_AndFiveFeetOfSpeed()
    {
        var c = Kit.Mon("commoner");
        var ctx = With(c, 10);
        Lifecycle.ChangeExhaustion(ctx, c, 2);
        Assert.Equal(6, Checks.AbilityCheck(ctx, c, Ability.Str, null, null).Total);
        Assert.Equal(30 - 10, Stats.Speed(R, c));
        Lifecycle.ChangeExhaustion(ctx, c, 4);
        Assert.True(c.Dead);                                  // level 6 kills
    }

    [Fact]
    public void HalflingLuck_RerollsANaturalOne()
    {
        var c = Kit.Pc("rogue", "halfling");
        var r = Checks.AbilityCheck(With(c, 1, 14), c, Ability.Cha, null, null);
        Assert.Equal(14, r.Natural);
        Assert.Equal("luck", r.Rerolled);
    }

    [Fact]
    public void HeroicInspiration_RerollsAFailure_AndIsSpent()
    {
        var c = Kit.Mon("commoner");
        c.HeroicInspiration = true;
        var ctx = With(c, 3, 17);
        var r = Checks.AbilityCheck(ctx, c, Ability.Str, null, 10, new RollOptions { UseInspiration = true });
        Assert.True(r.Success);
        Assert.Equal("heroic_inspiration", r.Rerolled);
        Assert.False(c.HeroicInspiration);
        Assert.NotNull(ctx.Events.Last(RuleEvents.InspirationChanged));
    }

    [Fact]
    public void HeroicInspiration_IsKept_WhenTheRollAlreadySucceeds()
    {
        var c = Kit.Mon("commoner");
        c.HeroicInspiration = true;
        Assert.True(Checks.AbilityCheck(With(c, 15), c, Ability.Str, null, 10, new RollOptions { UseInspiration = true }).Success);
        Assert.True(c.HeroicInspiration);
    }

    [Theory]
    [InlineData("poisoned", Ability.Str, true)]
    [InlineData("frightened", Ability.Wis, true)]
    [InlineData("prone", Ability.Str, false)]
    public void Conditions_ImposeDisadvantageOnChecks(string condition, Ability ability, bool expected)
    {
        var c = Kit.Mon("commoner");
        var src = Kit.Mon("ogre").At(3, 0);
        var ctx = Kit.Ctx(1, c, src);
        Lifecycle.ApplyCondition(ctx, c, condition, "test", src.Id);
        ctx.Rng = Kit.D20(15, 5);
        var r = Checks.AbilityCheck(ctx, c, ability, null, null);
        Assert.Equal(expected ? 5 : 15, r.Total);
    }

    [Theory]
    [InlineData("paralyzed", Ability.Dex, true)]
    [InlineData("paralyzed", Ability.Str, true)]
    [InlineData("paralyzed", Ability.Wis, false)]
    [InlineData("stunned", Ability.Dex, true)]
    [InlineData("unconscious", Ability.Str, true)]
    public void Conditions_AutoFailStrengthAndDexteritySaves(string condition, Ability ability, bool autoFail)
    {
        var c = Kit.Mon("commoner");
        var ctx = Kit.Ctx(1, c);
        Lifecycle.ApplyCondition(ctx, c, condition, "test", null);
        ctx.Rng = Kit.D20(20);
        var r = Checks.SavingThrow(ctx, c, ability, 5);
        Assert.Equal(autoFail, r.AutoFail);
        Assert.Equal(!autoFail, r.Success);
    }

    [Fact]
    public void Restrained_HasDisadvantageOnDexSaves()
    {
        var c = Kit.Mon("commoner");
        var ctx = Kit.Ctx(1, c);
        Lifecycle.ApplyCondition(ctx, c, "restrained", "test", null);
        ctx.Rng = Kit.D20(18, 2);
        Assert.Equal(2, Checks.SavingThrow(ctx, c, Ability.Dex, 10).Total);
        Assert.Equal(0, Stats.Speed(R, c));
    }

    [Fact]
    public void DwarvenResilience_And_Brave_GiveAdvantageOnTheirSaves()
    {
        var d = Kit.Pc("fighter", "dwarf");
        var r = Checks.SavingThrow(With(d, 3, 16), d, Ability.Con, 10, new RollOptions { VsCondition = "poisoned" });
        Assert.Equal(16, r.Natural);
        Assert.Equal(3, Checks.SavingThrow(With(d, 3, 16), d, Ability.Con, 10).Natural);
        var h = Kit.Pc("fighter", "halfling");
        Assert.Equal(16, Checks.SavingThrow(With(h, 3, 16), h, Ability.Wis, 10, new RollOptions { VsCondition = "frightened" }).Natural);
        var e = Kit.Pc("fighter", "elf");
        Assert.Equal(16, Checks.SavingThrow(With(e, 3, 16), e, Ability.Wis, 10, new RollOptions { VsCondition = "charmed" }).Natural);
    }

    [Fact]
    public void ArmorWithoutTraining_DisadvantageOnStrAndDexTests()
    {
        var w = Kit.Pc("wizard");
        w.AddItem("chain_mail");
        w.Equipped.Armor = "chain_mail";
        Assert.True(Stats.ArmorWithoutTraining(R, w));
        Assert.Equal(4, Checks.AbilityCheck(With(w, 16, 4), w, Ability.Dex, null, null).Natural);
        Assert.Equal(16, Checks.AbilityCheck(With(w, 16, 4), w, Ability.Int, null, null).Natural);
    }

    [Fact]
    public void HeavyArmor_StealthDisadvantage_AndSpeedPenaltyBelowStrength()
    {
        var f = Kit.Pc("fighter");                           // Chain Mail: Stealth Disadvantage, Str 13
        Assert.Equal(4, Checks.SkillCheck(With(f, 16, 4), f, "stealth", null).Natural);
        Assert.Equal(30, Stats.Speed(R, f));
        f.Abilities.Str = 10;
        Assert.Equal(20, Stats.Speed(R, f));                  // Strength below the armor's requirement: −10 ft
    }

    [Fact]
    public void ToolAndSkillProficiencyTogether_GiveAdvantage()
    {
        var r = Kit.Pc("rogue");                             // Sleight of Hand (Criminal) + Thieves' Tools
        var res = Checks.AbilityCheck(With(r, 3, 15), r, Ability.Dex, "sleight_of_hand", 15, new RollOptions { ToolId = "thieves_tools" });
        Assert.Equal(15, res.Natural);
        Assert.Contains("skill and tool proficiency", res.AdvantageReasons);
        // Tool alone: proficiency bonus applies without a skill.
        var only = Checks.AbilityCheck(With(r, 10), r, Ability.Dex, null, null, new RollOptions { ToolId = "thieves_tools" });
        Assert.Equal(10 + r.Mod(Ability.Dex) + 2, only.Total);
    }

    [Fact]
    public void Guidance_AddsD4ToAChosenSkill_AndBlessToSaves()
    {
        var c = Kit.Pc("cleric");
        var ally = Kit.Pc("fighter", "human", 1, "ally").At(1, 0);
        var ctx = Kit.Ctx(1, c, ally);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = c.Id, SpellId = "guidance", TargetIds = { "ally" }, Skill = "athletics" }));
        ctx.Rng = Kit.Dice((20, 10), (4, 3));
        var r = Checks.SkillCheck(ctx, ally, "athletics", null);
        Assert.Single(r.BonusDice);
        Assert.Equal(10 + Stats.CheckBonus(R, ally, Ability.Str, "athletics").Total + 3, r.Total);
        Assert.Empty(Checks.SkillCheck(ctx, ally, "stealth", null).BonusDice);
        // Bless replaces Guidance as the caster's concentration.
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = c.Id, SpellId = "bless", TargetIds = { "ally", c.Id } }));
        Assert.DoesNotContain(ally.Effects, e => e.Key == "guidance");
        Assert.Single(Checks.SavingThrow(ctx, ally, Ability.Wis, 10).BonusDice);
    }

    [Fact]
    public void TacticalMind_SpendsSecondWindOnlyWhenItTurnsFailureIntoSuccess()
    {
        var f = Kit.Pc("fighter", "human", 2);
        var ctx = Kit.Ctx(1, f);
        int bonus = Stats.CheckBonus(R, f, Ability.Int, "arcana").Total;
        ctx.Rng = Kit.Dice((20, 10), (10, 1));
        var fail = Checks.SkillCheck(ctx, f, "arcana", 10 + bonus + 5, new RollOptions { UseTacticalMind = true });
        Assert.False(fail.Success);
        Assert.Equal(2, f.ResourceLeft("second_wind"));        // still failed: the use is not expended
        ctx.Rng = Kit.Dice((20, 10), (10, 6));
        var ok = Checks.SkillCheck(ctx, f, "arcana", 10 + bonus + 5, new RollOptions { UseTacticalMind = true });
        Assert.True(ok.Success);
        Assert.Equal(1, f.ResourceLeft("second_wind"));
    }

    [Fact]
    public void PassivePerception_IsTenPlusTheCheckBonus()
    {
        var r = Kit.Pc("rogue");
        Assert.Equal(10 + Stats.CheckBonus(R, r, Ability.Wis, "perception").Total, Stats.PassivePerception(R, r));
        Assert.Equal(R.Monster("goblin_warrior").PassivePerception, Stats.PassivePerception(R, Kit.Mon("goblin_warrior")));
    }

    [Fact]
    public void Thaumaturge_AddsWisdomToArcanaAndReligion()
    {
        var c = Kit.Pc("cleric", "human", 1, null, s => s.FeatureChoices["divine_order"] = "thaumaturge");
        Assert.Contains("thaumaturge", c.Features);
        Assert.DoesNotContain("heavy", c.ArmorTraining);
        int baseBonus = c.Mod(Ability.Int) + (c.SkillProficiencies.Contains("religion") ? 2 : 0);
        Assert.Equal(10 + baseBonus + Math.Max(1, c.Mod(Ability.Wis)), Checks.SkillCheck(With(c, 10), c, "religion", null).Total);
        Assert.Equal(10 + c.Mod(Ability.Int) + (c.SkillProficiencies.Contains("history") ? 2 : 0), Checks.SkillCheck(With(c, 10), c, "history", null).Total);
    }

    [Fact]
    public void RemarkableAthlete_And_Alert_AffectInitiative()
    {
        var rogue = Kit.Pc("rogue");                         // Criminal → Alert: +PB to Initiative
        Assert.Equal(rogue.Mod(Ability.Dex) + 2, Stats.InitiativeBonus(R, rogue));
        var champ = Kit.Pc("fighter", "human", 3);
        Assert.Contains(Stats.Modifiers(R, champ), m => m.Mod.Stat == ModStat.Initiative && m.Mod.Adv == AdvantageState.Advantage);
    }

    [Fact]
    public void BlindedCreature_AutoFailsSightChecks()
    {
        var c = Kit.Mon("commoner");
        var ctx = Kit.Ctx(1, c);
        Lifecycle.ApplyCondition(ctx, c, "blinded", "test", null);
        Assert.True(Checks.SkillCheck(ctx, c, "perception", 5, new RollOptions { Sight = true }).AutoFail);
        Assert.False(Checks.SkillCheck(ctx, c, "perception", 5, new RollOptions { Hearing = true }).AutoFail);
    }

    [Fact]
    public void CheckEvents_CarryTheFullBreakdown()
    {
        var c = Kit.Pc("rogue");
        var ctx = With(c, 12);
        Checks.SkillCheck(ctx, c, "stealth", 15);
        var ev = ctx.Events.Last(RuleEvents.CheckRolled)!;
        Assert.Equal("stealth", ev.Get<string>("skill"));
        Assert.Equal(15, ev.Get<int>("dc"));
        Assert.Equal(12, ev.Data["roll"]!["natural"]!.GetValue<int>());
        Assert.True(ev.Data["modifiers"]!.AsArray().Count >= 2);
        Assert.Equal(c.Id, ev.ActorId);
    }
}
