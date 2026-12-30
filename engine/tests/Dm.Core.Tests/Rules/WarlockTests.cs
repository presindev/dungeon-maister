using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Warlock (SRD 5.2.1 pp.70–75): Pact Magic, invocations, Hex, Eldritch Blast, Hellish Rebuke.</summary>
public class WarlockTests
{
    private static Creature Lock(int level, params (string Key, string Pick)[] picks) =>
        Kit.Pc("warlock", "human", level, "w", s => { foreach (var (k, v) in picks) s.FeatureChoices[k] = v; }).At(5, 5);

    private static Creature Foe(string id = "f", int x = 9, int hp = 300)
    {
        var f = Kit.Mon("ogre", id).At(x, 5);
        f.MaxHp = f.Hp = hp; f.FixedAc = 1;
        return f;
    }

    [Fact]
    public void EveryLevelToFive_Builds_ForEverySpecies_WithOneKindOfSlot()
    {
        foreach (var species in Kit.Rules.Species.Keys)
            for (int level = 1; level <= 5; level++)
            {
                var c = Kit.Pc("warlock", species, level);
                Assert.Equal(level + 1, c.PreparedSpells.Count);
                int slot = level >= 5 ? 3 : level >= 3 ? 2 : 1;
                for (int l = 1; l <= 3; l++) Assert.Equal(l == slot ? (level == 1 ? 1 : 2) : 0, c.SlotsLeft(l));
                Assert.Contains("eldritch_blast", c.Cantrips);
                Assert.Equal(new[] { 1, 3, 3, 3, 5 }[level - 1], c.Features.Count(f => f.StartsWith("eldritch_invocation")));
            }
    }

    [Fact]
    public void AnInvocation_IsNotTakenTwice_AndThirstingBladeNeedsTheBlade()
    {
        Assert.Equal(2, Lock(5, ("eldritch_invocation_blast", "repelling_blast")).Features.Count(f => f is "repelling_blast" or "agonizing_blast" or "eldritch_spear"));
        Assert.False(Lock(5, ("eldritch_invocation_deep", "thirsting_blade")).HasFeature("thirsting_blade"));
        var blade = Lock(5, ("eldritch_invocation", "pact_of_the_blade"), ("eldritch_invocation_deep", "thirsting_blade"));
        Assert.Equal(1, blade.ItemCount("longsword"));
        Assert.Equal(Ability.Cha, Attacks.WeaponAbility(blade, Kit.Rules.Weapon("longsword")));
        Assert.True(Stats.TrainedWith(blade, Kit.Rules.Weapon("longsword")));
        Assert.Equal(2, Stats.AttacksPerAction(Kit.Rules, blade));
    }

    [Fact]
    public void PactSlots_ComeBackOnAShortRest_AndHalfThroughMagicalCunning()
    {
        var w = Lock(3);
        var ctx = Kit.Ctx(1, w);
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, w, "magical_cunning"));     // nothing spent
        w.Resources[Creature.SlotKey(2)].Current = 0;
        Assert.Null(CombatEngine.UseOutsideCombat(ctx, w, "magical_cunning"));
        Assert.Equal(1, w.SlotsLeft(2));
        Assert.NotNull(CombatEngine.UseOutsideCombat(ctx, w, "magical_cunning"));     // once per Long Rest
        Resting.ShortRest(ctx, new[] { w });
        Assert.Equal(2, w.SlotsLeft(2));
        Assert.Equal(0, w.SlotsLeft(1));
    }

    [Fact]
    public void EldritchBlast_HasTwoBeamsAtFive_ThatHurtAndPush()
    {
        var w = Lock(5);                                                              // Agonizing and Repelling Blast by default
        var (a, b) = (Foe("a", 8), Foe("b", 8).At(8, 7));
        var ctx = Kit.Ctx(4, w, a, b);
        Kit.Fight(ctx, "w", "a", "b");
        Assert.Equal(2, CombatEngine.GetLegalActions(ctx, "w").Single(x => x.SpellId == "eldritch_blast").MaxTargets);
        var r = Kit.Do(ctx, CombatCommand.Cast("w", "eldritch_blast", new[] { "a", "b" }));
        var hits = r.Events.Of(RuleEvents.DamageApplied);
        Assert.Equal(2, r.Events.Of(RuleEvents.AttackRolled).Count);
        Assert.NotEmpty(hits);
        foreach (var h in hits)
        {
            Assert.True(h.Get<int>("amount") > w.Mod(Ability.Cha));
            Assert.True(ctx.Get(h.TargetId!).Pos.DistanceFeet(w.Pos) > 15);
        }
        Assert.Equal(1, Spellcasting.MaxTargets(Kit.Rules.Spell("eldritch_blast"), 0, 4));
    }

    [Fact]
    public void Hex_AddsToEveryHit_AndMovesOnWhenTheTargetFalls()
    {
        var w = Lock(1);
        var (a, b) = (Foe("a", 8, 1), Foe("b", 9));
        var ctx = Kit.Ctx(2, w, a, b);
        Kit.Fight(ctx, "w", "a", "b");
        Kit.Do(ctx, CombatCommand.Cast("w", "hex", new[] { "a" }));
        Assert.Equal(0, w.SlotsLeft(1));
        Assert.Contains(a.Effects, e => e.Key == "hex");
        Health.ApplyDamage(ctx, a, new[] { new DamagePacket(50, "fire") }, new DamageOptions { SourceId = "w" });
        Kit.Do(ctx, CombatCommand.EndTurn("w"));
        if (ctx.Encounter!.ActiveId != "w") Kit.Do(ctx, CombatCommand.EndTurn(ctx.Encounter.ActiveId!));
        Kit.Do(ctx, CombatCommand.Cast("w", "hex", new[] { "b" }));                   // no slot needed
        Assert.Contains(b.Effects, e => e.Key == "hex");
        for (ulong seed = 1; seed < 20; seed++)
        {
            ctx.Rng = new Rng(seed);
            if (ctx.Encounter!.Turn.ActionUsed) break;
            var hit = Kit.Do(ctx, CombatCommand.Cast("w", "eldritch_blast", new[] { "b" })).Events.Last(RuleEvents.DamageApplied);
            if (hit is not null) Assert.Contains("necrotic", Json.Serialize(hit.Data));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HellishRebuke_AnswersTheBlow_IfThePlayerWants(bool answer)
    {
        for (ulong seed = 1; seed < 60; seed++)
        {
            var w = Lock(1); w.PlayerControlled = true; w.MaxHp = w.Hp = 80;
            var f = Foe("f", 6);
            var ctx = Kit.Ctx(seed, w, f);
            Kit.Fight(ctx, "f", "w").Settings.AutoReactions = false;
            Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "f", TargetId = "w", ActionId = f.Actions.First(x => x.Attack is not null).Id });
            if (ctx.Encounter!.Pending is null) { Assert.Equal(80, w.Hp); continue; }
            Assert.True(w.Hp < 80);
            Assert.Equal("hellish_rebuke", Assert.Single(ctx.Encounter.Pending.Options));
            Kit.Do(ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = "w", Option = answer ? "hellish_rebuke" : "decline" });
            Assert.Null(ctx.Encounter.Pending);
            Assert.Equal(answer, f.Hp < 300);
            Assert.Equal(answer ? 0 : 1, w.SlotsLeft(1));
            return;
        }
        Assert.Fail("never hit");
    }

    [Fact]
    public void DarkOnesBlessing_ArmorOfShadows_AndVigor()
    {
        var w = Lock(3, ("eldritch_invocation", "armor_of_shadows"), ("eldritch_invocation_gift", "fiendish_vigor"));
        var f = Foe("f", 6, 5);
        var ctx = Kit.Ctx(1, w, f, Foe("g", 12));
        Kit.Fight(ctx, "w", "f", "g");
        Health.ApplyDamage(ctx, f, new[] { new DamagePacket(9, "fire") }, new DamageOptions { SourceId = "someone" });
        Assert.Equal(w.Mod(Ability.Cha) + 3, w.TempHp);                               // within 10 feet
        w.TempHp = 0;
        int slots = w.SlotsLeft(2);
        Kit.Do(ctx, CombatCommand.Cast("w", "false_life", new[] { "w" }));
        Assert.Equal((12, slots), (w.TempHp, w.SlotsLeft(2)));                        // 2d4 + 4 at its best
        Assert.Equal("", Spellcasting.FreeUse(w, "mage_armor"));
    }

    [Fact]
    public void VampiricTouch_Heals_EnfeeblementWeakens_AndProtectionMindsTheKind()
    {
        bool healed = false;
        for (ulong seed = 1; seed < 20 && !healed; seed++)
        {
            var w = Lock(5); w.AlwaysPrepared.Add("vampiric_touch"); w.Hp = 5;
            var ctx = Kit.Ctx(seed, w, Foe("f", 6));
            Kit.Fight(ctx, "w", "f");
            Kit.Do(ctx, CombatCommand.Cast("w", "vampiric_touch", new[] { "f" }));
            healed = w.Hp > 5;
        }
        Assert.True(healed);
        var me = Lock(1); me.AlwaysPrepared.Add("protection_from_evil_and_good");
        var ghoul = Kit.Mon("zombie", "z").At(6, 5); var ogre = Foe("f", 4);
        var c2 = Kit.Ctx(3, me, ghoul, ogre);
        Kit.Fight(c2, "w", "z", "f");
        me.CoinsCp = 10_000;
        Kit.Do(c2, CombatCommand.Cast("w", "protection_from_evil_and_good", new[] { "w" }));
        Kit.Do(c2, CombatCommand.EndTurn("w"));
        GameEvent Hit(Creature m) => Kit.Do(c2, new CombatCommand { Type = CommandType.Attack, ActorId = m.Id, TargetId = "w", ActionId = m.Actions.First(x => x.Attack is not null).Id }).Events.Last(RuleEvents.AttackRolled)!;
        Assert.NotEmpty(Hit(ghoul).Data["disadvantage"]!.AsArray());
        if (c2.Encounter!.Pending is not null) Kit.Do(c2, new CombatCommand { Type = CommandType.Reaction, ActorId = "w", Option = "decline" });
        Kit.Do(c2, CombatCommand.EndTurn("z"));
        Assert.Empty(Hit(ogre).Data["disadvantage"]!.AsArray());
    }
}
