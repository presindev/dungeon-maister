using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>The Monk, levels 1–5, and the Warrior of the Open Hand (SRD 5.2.1 pp.49–52).</summary>
public class MonkTests
{
    private static Creature Monk(int level) => Kit.Pc("monk", "human", level, "m").At(5, 5);

    private static Creature Foe(string id = "f", int x = 6, int hp = 300, int ac = 1)
    {
        var f = Kit.Mon("ogre", id).At(x, 5);
        f.MaxHp = f.Hp = hp; f.FixedAc = ac;
        return f;
    }

    private static CombatCommand Use(string feature, string action, string? target = null) =>
        new() { Type = CommandType.UseFeature, ActorId = "m", FeatureId = feature, ActionId = action, TargetId = target };

    private static CombatCommand Punch(string target) => new() { Type = CommandType.Attack, ActorId = "m", TargetId = target, Option = "damage" };

    [Fact]
    public void LevelOne_IsArmoredByWits_AndLevelFive_IsFast()
    {
        var m = Monk(1);
        Assert.Equal(10 + m.Mod(Ability.Dex) + m.Mod(Ability.Wis), Stats.ArmorClass(Kit.Rules, m));
        Assert.Equal(m.Speed, Stats.Speed(Kit.Rules, m));
        var five = Monk(5);
        Assert.Equal(five.Speed + 10, Stats.Speed(Kit.Rules, five));
        Assert.Equal(5, five.ResourceLeft("focus"));
        Assert.Equal(8, MartialArts.Die(Kit.Rules, five).Sides);
        Assert.Equal(6, MartialArts.Die(Kit.Rules, m).Sides);
    }

    [Fact]
    public void AShield_OrArmor_SpoilsTheArt()
    {
        var m = Monk(5);
        Assert.True(MartialArts.Active(Kit.Rules, m));
        int ac = Stats.ArmorClass(Kit.Rules, m);
        m.Equipped.Shield = "shield";
        Assert.False(MartialArts.Active(Kit.Rules, m));
        Assert.True(Stats.ArmorClass(Kit.Rules, m) < ac);
        Assert.Equal(m.Speed, Stats.Speed(Kit.Rules, m));
        m.Equipped.Shield = null; m.Equipped.MainHand = "greatsword";
        Assert.False(MartialArts.Active(Kit.Rules, m));
    }

    [Fact]
    public void BareHands_StrikeWithDexterity_AndAgainAsABonusAction()
    {
        var m = Monk(1); var f = Foe();
        var ctx = Kit.Ctx(3, m, f);
        Kit.Fight(ctx, "m", "f");
        var r = Kit.Do(ctx, Punch("f"));
        Assert.Contains("Dex", Json.Serialize(r.Events.Of(RuleEvents.AttackRolled)));
        Assert.Single(Kit.Do(ctx, Use("martial_arts", "bonus_strike", "f")).Events.Of(RuleEvents.AttackRolled));
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.True(f.Hp < 300 - 1 - m.Mod(Ability.Dex));
    }

    [Fact]
    public void AFlurry_IsTwoBlows_ForAPoint_AndTheOpenHandTopples()
    {
        bool toppled = false;
        for (ulong seed = 1; seed < 30 && !toppled; seed++)
        {
            var m = Monk(3); var f = Foe();
            var ctx = Kit.Ctx(seed, m, f);
            Kit.Fight(ctx, "m", "f");
            var r = Kit.Do(ctx, Use("monks_focus", "flurry_of_blows", "f"));
            Assert.Equal(2, r.Events.Of(RuleEvents.AttackRolled).Count);
            Assert.Equal(2, m.ResourceLeft("focus"));
            toppled = Stats.Has(Kit.Rules, f, "prone");
        }
        Assert.True(toppled);
    }

    [Fact]
    public void AFlurrysSecondBlow_FindsAnotherEnemy_WhenTheFirstFalls()
    {
        var m = Monk(2); var weak = Foe("a", 6, hp: 1); var next = Foe("b", 4);
        var ctx = Kit.Ctx(3, m, weak, next);
        Kit.Fight(ctx, "m", "a", "b");
        Kit.Do(ctx, Use("monks_focus", "flurry_of_blows", "a"));
        Assert.True(weak.Dead);
        Assert.True(next.Hp < 300);
    }

    [Fact]
    public void TheOpenHand_PushesAndAddles()
    {
        bool pushed = false;
        for (ulong seed = 1; seed < 30 && !pushed; seed++)
        {
            var m = Monk(3); var f = Foe();
            var ctx = Kit.Ctx(seed, m, f);
            Kit.Fight(ctx, "m", "f");
            Kit.Do(ctx, Use("open_hand_technique", "flurry_push", "f"));
            pushed = f.Pos.DistanceFeet(m.Pos) >= 20;
        }
        Assert.True(pushed);
        var m2 = Monk(3); var f2 = Foe();
        var c2 = Kit.Ctx(3, m2, f2);
        Kit.Fight(c2, "m", "f");
        Kit.Do(c2, Use("open_hand_technique", "flurry_addle", "f"));
        Assert.True(c2.Encounter!.Find("f")!.ReactionUsed);
    }

    [Fact]
    public void PatientDefense_AndStepOfTheWind()
    {
        var m = Monk(2); var ctx = Kit.Ctx(1, m, Foe());
        Kit.Fight(ctx, "m", "f");
        Kit.Do(ctx, Use("monks_focus", "patient_defense"));
        Assert.True(ctx.Encounter!.Turn.Disengaged);
        Assert.Contains(m.Effects, e => e.Key == "dodge");
        var n = Monk(2); ctx = Kit.Ctx(1, n, Foe());
        Kit.Fight(ctx, "m", "f");
        Kit.Do(ctx, Use("monks_focus", "step_of_the_wind"));
        Assert.Equal(Stats.Speed(Kit.Rules, n), ctx.Encounter!.Turn.ExtraMovementFt);
    }

    [Fact]
    public void AStunningStrike_FollowsAHit_OncePerTurn()
    {
        bool stunned = false, shaken = false;
        for (ulong seed = 1; seed < 60 && !(stunned && shaken); seed++)
        {
            var m = Monk(5); var f = Foe();
            var ctx = Kit.Ctx(seed, m, f);
            Kit.Fight(ctx, "m", "f");
            Assert.False(CombatEngine.Execute(ctx, Use("stunning_strike", "stunning_strike", "f")).Ok);
            Kit.Do(ctx, Punch("f"));
            if (f.Hp == 300) continue;
            Kit.Do(ctx, Use("stunning_strike", "stunning_strike", "f"));
            Assert.Equal(4, m.ResourceLeft("focus"));
            if (Stats.Has(Kit.Rules, f, "stunned")) stunned = true;
            else { shaken = true; Assert.Equal(f.Speed - f.Speed / 2, Stats.Speed(Kit.Rules, f)); }
            Kit.Do(ctx, Punch("f"));
            Assert.False(CombatEngine.Execute(ctx, Use("stunning_strike", "stunning_strike", "f")).Ok);
        }
        Assert.True(stunned && shaken);
    }

    [Fact]
    public void ABlow_IsTurnedAside_AndThrownBack()
    {
        bool returned = false;
        for (ulong seed = 1; seed < 80 && !returned; seed++)
        {
            var m = Monk(5); var f = Foe();
            var ctx = Kit.Ctx(seed, f, m);
            Kit.Fight(ctx, "f", "m");
            var blow = new CombatCommand { Type = CommandType.Attack, ActorId = "f", TargetId = "m", ActionId = f.Actions.First(a => a.Attack is not null).Id };
            var r = Kit.Do(ctx, blow);
            if (r.Events.Of(RuleEvents.ReactionTaken).Count == 0) continue;
            Assert.True(ctx.Encounter!.Find("m")!.ReactionUsed);
            if (m.ResourceLeft("focus") == 4) { returned = true; Assert.Equal(Stats.MaxHp(Kit.Rules, m), m.Hp); }
        }
        Assert.True(returned);
    }

    [Fact]
    public void ASpentMonk_DrawsBreath_WhenAFightBegins_OncePerDay()
    {
        var m = Monk(4); m.Hp = 5; m.Resources["focus"].Current = 0;
        var ctx = Kit.Ctx(1, m, Foe());
        Kit.Fight(ctx, "m", "f");
        Assert.Equal((4, 0), (m.ResourceLeft("focus"), m.ResourceLeft("uncanny_metabolism")));
        Assert.True(m.Hp >= 10);
    }

    [Fact]
    public void AMonk_FallsSoftly()
    {
        var m = Monk(4); var ctx = Kit.Ctx(1, m);
        Health.Fall(ctx, m, 30);
        Assert.Equal(Stats.MaxHp(Kit.Rules, m), m.Hp);
        Assert.False(Stats.Has(Kit.Rules, m, "prone"));
    }

    [Fact]
    public void LeftToThemselves_AMonkUsesTheWholeArt()
    {
        var m = Monk(5); var ctx = Kit.Ctx(2, m, Foe("a", 6, 60, 12), Foe("b", 8, 60, 12));
        Kit.Fight(ctx, "m", "a", "b");
        var seen = new List<GameEvent>();
        for (int i = 0; i < 12 && ctx.Encounter is { Over: false } enc && enc.ActiveId == "m"; i++)
            seen.AddRange(Kit.Do(ctx, Dm.Core.Rules.Ai.TacticalAi.Decide(ctx, "m")).Events);
        Assert.True(seen.Of(RuleEvents.AttackRolled).Count >= 3, string.Join(" / ", seen.Select(e => e.Text)));
        Assert.True(m.ResourceLeft("focus") < 5);
    }
}
