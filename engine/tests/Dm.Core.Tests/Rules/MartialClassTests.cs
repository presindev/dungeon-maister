using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Barbarian, Ranger and Paladin (SRD 5.2.1 pp.28–30, 53–61).</summary>
public class MartialClassTests
{
    private static CombatCommand Use(string actor, string feature, string? action = null, string? target = null, string? option = null) =>
        new() { Type = CommandType.UseFeature, ActorId = actor, FeatureId = feature, ActionId = action ?? feature, TargetId = target, Option = option };
    private static CombatCommand Hit(string actor, string target, string weapon) => new() { Type = CommandType.Attack, ActorId = actor, TargetId = target, WeaponId = weapon };
    private static CombatCommand End(string actor) => new() { Type = CommandType.EndTurn, ActorId = actor };

    private static Creature Dummy(string id = "dummy", int hp = 200)
    {
        var c = Kit.Mon("ogre", id);
        c.MaxHp = c.Hp = hp; c.FixedAc = 5;
        return c;
    }

    private static int Damage(CommandResult r, string target) => r.Events.Of(RuleEvents.DamageApplied).Where(e => e.TargetId == target).Sum(e => (int)e.Data["amount"]!);

    [Theory]
    [InlineData("barbarian", 12, 13)]
    [InlineData("ranger", 10, 15)]
    [InlineData("paladin", 10, 18)]
    public void LevelOne_Golden(string cls, int die, int ac)
    {
        var c = Kit.Pc(cls);
        Assert.Equal(die, c.HitDie);
        Assert.Equal(die + c.Mod(Ability.Con), c.MaxHp);
        Assert.Equal(ac, Stats.ArmorClass(Kit.Rules, c));
        Assert.Equal(2, c.WeaponMasteries.Count);
    }

    [Theory]
    [InlineData("barbarian")]
    [InlineData("ranger")]
    [InlineData("paladin")]
    public void EveryLevelToFive_Builds_ForEverySpeciesAndBackground(string cls)
    {
        foreach (var species in Kit.Rules.Species.Keys)
            foreach (var bg in Kit.Rules.Backgrounds.Keys)
            {
                var c = Kit.Pc(cls, species, 5, "x", s => s.Background = bg);
                Assert.Equal(5, c.Level);
                Assert.Equal(2, Stats.AttacksPerAction(Kit.Rules, c));
                Assert.NotNull(c.SubclassId);
            }
    }

    [Fact]
    public void Rage_ResistsWeapons_HitsHarder_AndEndsWhenNotKeptUp()
    {
        var b = Kit.Pc("barbarian").At(5, 5); var o = Dummy().At(6, 5);
        var ctx = Kit.Ctx(3, b, o);
        Kit.Fight(ctx, b.Id, o.Id);
        Kit.Do(ctx, Use(b.Id, "rage"));
        Assert.Equal(1, b.ResourceLeft("rage"));
        Assert.True(Stats.IsResistant(Kit.Rules, b, "slashing"));
        Assert.False(Stats.IsResistant(Kit.Rules, b, "fire"));
        Kit.Do(ctx, Hit(b.Id, o.Id, "greataxe"));
        Kit.Do(ctx, End(b.Id)); Kit.Do(ctx, End(o.Id));
        Assert.True(Rage.Active(b));                 // attacked last turn: still raging
        Kit.Do(ctx, End(b.Id));
        Assert.False(Rage.Active(b));                // did nothing this turn: it is over
        Assert.Equal(1, b.ResourceLeft("rage"));
    }

    [Fact]
    public void Rage_CanBeKeptUpWithABonusAction_WithoutSpendingAUse()
    {
        var b = Kit.Pc("barbarian").At(5, 5); var o = Dummy().At(15, 15);
        var ctx = Kit.Ctx(3, b, o);
        Kit.Fight(ctx, b.Id, o.Id);
        Kit.Do(ctx, Use(b.Id, "rage")); Kit.Do(ctx, End(b.Id)); Kit.Do(ctx, End(o.Id));
        Kit.Do(ctx, Use(b.Id, "rage")); Kit.Do(ctx, End(b.Id));
        Assert.True(Rage.Active(b));
        Assert.Equal(1, b.ResourceLeft("rage"));
    }

    [Fact]
    public void Rage_IsRefusedInHeavyArmor_AndStopsSpells()
    {
        var b = Kit.Pc("barbarian").At(5, 5); var o = Dummy().At(6, 5);
        var ctx = Kit.Ctx(3, b, o);
        Kit.Fight(ctx, b.Id, o.Id);
        b.Equipped.Armor = "chain_mail";
        Assert.False(CombatEngine.Execute(ctx, Use(b.Id, "rage")).Ok);
        b.Equipped.Armor = null;
        b.AlwaysPrepared.Add("cure_wounds"); b.FreeSpells["cure_wounds"] = "";
        Assert.True(Spellcasting.CanCastNow(ctx, b, "cure_wounds", out _));
        Kit.Do(ctx, Use(b.Id, "rage"));
        Assert.False(Spellcasting.CanCastNow(ctx, b, "cure_wounds", out _));
    }

    [Fact]
    public void RecklessAttack_IsDeclaredBeforeTheFirstAttack_AndCutsBothWays()
    {
        var b = Kit.Pc("barbarian", level: 5).At(5, 5); var o = Dummy().At(6, 5);
        var ctx = Kit.Ctx(4, b, o);
        Kit.Fight(ctx, b.Id, o.Id);
        Kit.Do(ctx, Use(b.Id, "reckless_attack"));
        var r = Kit.Do(ctx, Hit(b.Id, o.Id, "greataxe"));
        Assert.Equal("advantage", (string)r.Events.Last(RuleEvents.AttackRolled)!.Data["roll"]!["mode"]!);
        Kit.Do(ctx, End(b.Id));
        var back = Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = o.Id, TargetId = b.Id, ActionId = o.Actions.First(a => a.Kind == MonsterActionKind.Attack && a.Attack!.ReachFt >= 5).Id });
        Assert.Equal("advantage", (string)back.Events.Last(RuleEvents.AttackRolled)!.Data["roll"]!["mode"]!);
        Kit.Do(ctx, End(o.Id));
        Assert.DoesNotContain(b.Effects, e => e.Key == "reckless_attack");
        Kit.Do(ctx, Hit(b.Id, o.Id, "greataxe"));
        Assert.False(CombatEngine.Execute(ctx, Use(b.Id, "reckless_attack")).Ok);
    }

    [Fact]
    public void Frenzy_AddsDiceOnce_WhenRecklessAndRaging()
    {
        var b = Kit.Pc("barbarian", level: 5).At(5, 5); var o = Dummy().At(6, 5);
        o.FixedAc = -20;
        var ctx = Kit.Ctx(5, b, o);
        Kit.Fight(ctx, b.Id, o.Id);
        Kit.Do(ctx, Use(b.Id, "rage")); Kit.Do(ctx, Use(b.Id, "reckless_attack"));
        var hits = new[] { Kit.Do(ctx, Hit(b.Id, o.Id, "greataxe")), Kit.Do(ctx, Hit(b.Id, o.Id, "greataxe")) };
        Assert.Equal(1, hits.Sum(h => h.Events.Of(RuleEvents.RiderApplied).Count(e => (string)e.Data["feature"]! == "frenzy")));
    }

    [Fact]
    public void FastMovement_IsLostInHeavyArmor()
    {
        var b = Kit.Pc("barbarian", level: 5);
        Assert.Equal(40, Stats.Speed(Kit.Rules, b));
        b.Equipped.Armor = "chain_mail"; b.Abilities.Str = 18;
        Assert.Equal(30, Stats.Speed(Kit.Rules, b));
    }

    [Fact]
    public void PrimalKnowledge_UsesStrength_OnlyWhileRaging()
    {
        var b = Kit.Pc("barbarian", level: 3).At(5, 5); var o = Dummy().At(15, 5);
        var ctx = Kit.Ctx(3, b, o);
        Assert.Equal(Ability.Dex, Checks.SkillCheck(ctx, b, "stealth", 10).Ability);
        Kit.Fight(ctx, b.Id, o.Id);
        Kit.Do(ctx, Use(b.Id, "rage"));
        Assert.Equal(Ability.Str, Checks.SkillCheck(ctx, b, "stealth", 10).Ability);
    }

    [Fact]
    public void HuntersMark_AddsForceDamage_AndMovesForFree_WhenTheQuarryFalls()
    {
        var r = Kit.Pc("ranger").At(5, 5); var a = Dummy("a", 1).At(6, 5); var b = Dummy("b").At(6, 6);
        a.FixedAc = b.FixedAc = -20;
        var ctx = Kit.Ctx(3, r, a, b);
        Kit.Fight(ctx, r.Id, a.Id, b.Id);
        Kit.Do(ctx, CombatCommand.Cast(r.Id, "hunters_mark", new[] { "a" }));
        Assert.Equal(1, r.ResourceLeft("favored_enemy"));
        Assert.Equal(2, r.SlotsLeft(1));
        var hit = Kit.Do(ctx, Hit(r.Id, "a", "scimitar"));
        Assert.Contains(hit.Events.Last(RuleEvents.DamageApplied)!.Data["parts"]!.AsArray(), p => (string)p!["type"]! == "force");
        Assert.True(a.Dead);
        Assert.NotNull(r.Concentration);
        Kit.Do(ctx, End(r.Id)); Kit.Do(ctx, End(b.Id));
        Kit.Do(ctx, CombatCommand.Cast(r.Id, "hunters_mark", new[] { "b" }));
        Assert.Equal(1, r.ResourceLeft("favored_enemy"));
        Assert.Single(r.Effects, e => e.Key == "hunters_mark");
        Assert.Contains(Kit.Do(ctx, Hit(r.Id, "b", "scimitar")).Events.Last(RuleEvents.DamageApplied)!.Data["parts"]!.AsArray(), p => (string)p!["type"]! == "force");
    }

    [Fact]
    public void ColossusSlayer_OnlyHurtsTheWounded_OncePerTurn()
    {
        var r = Kit.Pc("ranger", level: 5).At(5, 5); var o = Dummy().At(6, 5);
        o.FixedAc = -20;
        var ctx = Kit.Ctx(8, r, o);
        Kit.Fight(ctx, r.Id, o.Id);
        bool Slayer(CommandResult x) => x.Events.Of(RuleEvents.RiderApplied).Any(e => (string)e.Data["feature"]! == "hunters_prey");
        Assert.False(Slayer(Kit.Do(ctx, Hit(r.Id, o.Id, "shortsword"))));   // unhurt
        Assert.True(Slayer(Kit.Do(ctx, Hit(r.Id, o.Id, "shortsword"))));
        Assert.False(Slayer(Kit.Do(ctx, Hit(r.Id, o.Id, "scimitar"))));     // once per turn
    }

    [Fact]
    public void EnsnaringStrike_NeedsAHit_ThenRestrains_AndBitesEachTurn()
    {
        for (ulong seed = 1; seed < 60; seed++)
        {
            var r = Kit.Pc("ranger").At(5, 5); var o = Dummy().At(10, 5);
            var ctx = Kit.Ctx(seed, r, o);
            Kit.Fight(ctx, r.Id, o.Id);
            Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast(r.Id, "ensnaring_strike", new[] { o.Id })).Ok);
            Kit.Do(ctx, Hit(r.Id, o.Id, "longbow"));
            if (ctx.Encounter!.Turn.LastHitId is null) continue;
            Kit.Do(ctx, CombatCommand.Cast(r.Id, "ensnaring_strike", new[] { o.Id }));
            if (!Stats.Has(Kit.Rules, o, "restrained")) { Assert.Null(r.Concentration); continue; }
            int before = o.Hp;
            Kit.Do(ctx, End(r.Id));
            Assert.InRange(before - o.Hp, 1, 6);
            Assert.True(Stats.Has(Kit.Rules, o, "restrained"));   // the archer is far away: vines are not a grapple
            Kit.Do(ctx, new CombatCommand { Type = CommandType.Escape, ActorId = o.Id });
            return;
        }
        Assert.Fail("No seed ensnared the target.");
    }

    [Fact]
    public void DivineSmite_OnlyAfterAMeleeHit_AndBurnsUndeadMore()
    {
        var p = Kit.Pc("paladin", level: 2).At(5, 5); var z = Kit.Mon("zombie", "z").At(6, 5);
        z.MaxHp = z.Hp = 100; z.FixedAc = -20;
        var ctx = Kit.Ctx(3, p, z);
        Kit.Fight(ctx, p.Id, z.Id);
        Assert.DoesNotContain(CombatEngine.GetLegalActions(ctx, p.Id), a => a.SpellId == "divine_smite");
        Kit.Do(ctx, Hit(p.Id, z.Id, "longsword"));
        Assert.Contains(CombatEngine.GetLegalActions(ctx, p.Id), a => a.SpellId == "divine_smite" && a.TargetIds.SequenceEqual(new[] { "z" }));
        var smite = Kit.Do(ctx, CombatCommand.Cast(p.Id, "divine_smite", new[] { z.Id }));
        Assert.Equal(2, smite.Events.Of(RuleEvents.DamageApplied).Count);   // 2d8, and 1d8 more for the undead
        Assert.InRange(Damage(smite, "z"), 3, 48);
        Assert.Equal(0, p.ResourceLeft("paladins_smite"));
        Assert.Equal(2, p.SlotsLeft(1));                                      // the free casting came first
    }

    [Fact]
    public void DivineSmite_OnTheLiving_SaysNothingAboutUndead()
    {
        var p = Kit.Pc("paladin", level: 2).At(5, 5); var o = Dummy().At(6, 5);
        o.FixedAc = -20;
        var ctx = Kit.Ctx(3, p, o);
        Kit.Fight(ctx, p.Id, o.Id);
        Kit.Do(ctx, Hit(p.Id, o.Id, "longsword"));
        var smite = Kit.Do(ctx, CombatCommand.Cast(p.Id, "divine_smite", new[] { o.Id }));
        Assert.Single(smite.Events.Of(RuleEvents.DamageApplied));
        Assert.Empty(smite.Events.Of(RuleEvents.EffectResisted));
    }

    [Fact]
    public void SearingSmite_KeepsBurning_UntilTheSave()
    {
        var p = Kit.Pc("paladin").At(5, 5); var o = Dummy("o", 400).At(6, 5);
        o.FixedAc = -20;
        var ctx = Kit.Ctx(3, p, o);
        Kit.Fight(ctx, p.Id, o.Id);
        Kit.Do(ctx, Hit(p.Id, o.Id, "longsword"));
        Kit.Do(ctx, CombatCommand.Cast(p.Id, "searing_smite", new[] { o.Id }));
        int before = o.Hp;
        var turn = Kit.Do(ctx, End(p.Id));
        Assert.InRange(before - o.Hp, 1, 6);
        Assert.Contains(turn.Events, e => e.Type == RuleEvents.SaveRolled && e.ActorId == "o");
        for (int i = 0; i < 40 && o.Effects.Exists(e => e.Key == "searing_smite"); i++) Kit.Do(ctx, End(ctx.Encounter!.ActiveId!));
        Assert.DoesNotContain(o.Effects, e => e.Key == "searing_smite");
    }

    [Fact]
    public void LayOnHands_HealsFromThePool_AndCuresPoison()
    {
        var p = Kit.Pc("paladin", level: 3).At(5, 5); var f = Kit.Pc("fighter", level: 3).At(6, 5); var o = Dummy().At(15, 15);
        var ctx = Kit.Ctx(3, p, f, o);
        Kit.Fight(ctx, p.Id, f.Id, o.Id);
        Assert.False(CombatEngine.Execute(ctx, Use(p.Id, "lay_on_hands", target: f.Id)).Ok);   // unhurt
        f.Hp = f.MaxHp - 7;
        Kit.Do(ctx, Use(p.Id, "lay_on_hands", target: f.Id));
        Assert.Equal(f.MaxHp, f.Hp);
        Assert.Equal(8, p.ResourceLeft("lay_on_hands"));
        Kit.Do(ctx, End(p.Id)); Kit.Do(ctx, End(f.Id)); Kit.Do(ctx, End(o.Id));
        Lifecycle.ApplyCondition(ctx, f, "poisoned", "venom", null);
        Kit.Do(ctx, Use(p.Id, "lay_on_hands", "lay_on_hands_cure", f.Id));
        Assert.False(Stats.Has(Kit.Rules, f, "poisoned"));
        Assert.Equal(3, p.ResourceLeft("lay_on_hands"));
    }

    [Theory]
    [InlineData("barbarian")]
    [InlineData("ranger")]
    [InlineData("paladin")]
    public void CompanionAi_UsesTheClass_AndFightsEnd(string cls)
    {
        var seen = new HashSet<string>();
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var c = Kit.Pc(cls, level: 3).At(8, 14); var f = Kit.Pc("fighter", level: 3).At(8, 16);
            var foes = new[] { Kit.Mon("bandit", "e1").At(16, 14), Kit.Mon("ogre", "e2").At(16, 16), Kit.Mon("wolf", "e3").At(17, 15) };
            var ctx = Kit.Ctx(seed, new[] { c, f }.Concat(foes).ToArray());
            CombatEngine.StartEncounter(ctx, new[] { c.Id, f.Id }.Concat(foes.Select(x => x.Id)).ToArray(), null, new EncounterSettings { AutoReactions = true });
            for (int i = 0; i < 2000 && !ctx.Encounter!.Over; i++)
            {
                var cmd = Dm.Core.Rules.Ai.TacticalAi.Decide(ctx, ctx.Encounter.ActiveId!);
                if (cmd.ActorId == c.Id) seen.Add(cmd.SpellId ?? cmd.ActionId ?? cmd.Type.ToString());
                Assert.True(CombatEngine.Execute(ctx, cmd).Ok);
            }
            Assert.True(ctx.Encounter!.Over);
        }
        foreach (var must in cls switch { "barbarian" => new[] { "rage", "reckless_attack" }, "ranger" => new[] { "hunters_mark" }, _ => new[] { "divine_smite" } })
            Assert.Contains(must, seen);
    }

    [Theory]
    [InlineData("ranger: mudflat guide with a boat-hook, once a temple guard", "ranger")]
    [InlineData("a stranger who guards the bridge", "fighter")]
    [InlineData("a paladin sworn to the river", "paladin")]
    [InlineData("una cazadora de los pantanos", "ranger")]
    [InlineData("un bárbaro del norte", "barbarian")]
    [InlineData("fighter: a failed scholar", "fighter")]
    public void ClassFromText_TakesTheNamedClass(string text, string expected) => Assert.Equal(expected, CampaignFactory.ClassFromText(Kit.Rules, text));
}
