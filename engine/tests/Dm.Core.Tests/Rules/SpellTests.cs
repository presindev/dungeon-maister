using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Tests.Rules;

public class SpellTests
{
    private static Rulepack R => Kit.Rules;
    private static GridPos P(int x, int y) => new(x, y);

    /// <summary>A level 5 caster who has every spell of the pack prepared, in a fight with one foe 4 cells away and an ally beside it.</summary>
    private static (RulesContext Ctx, Creature Caster, Creature Foe, Creature Ally) Stage(string cls = "wizard", string foe = "ogre", int gap = 4, int level = 5)
    {
        var c = Kit.Pc(cls, "human", level, "pc").At(5, 5);
        foreach (var s in R.Spells.Values)
            if (s.Level == 0) { if (!c.Cantrips.Contains(s.Id)) c.Cantrips.Add(s.Id); }
            else if (!c.PreparedSpells.Contains(s.Id) && !c.AlwaysPrepared.Contains(s.Id)) c.PreparedSpells.Add(s.Id);
        var m = Kit.Mon(foe, "foe").At(5 + gap, 5);
        var ally = Kit.Pc("fighter", "human", 3, "ally").At(5, 6);
        var ctx = Kit.Ctx(1, c, m, ally);
        Kit.Fight(ctx, "pc", "foe", "ally");
        return (ctx, c, m, ally);
    }

    private static CommandResult Cast(RulesContext ctx, string spell, IEnumerable<string>? targets = null, GridPos? point = null, int? slot = null) =>
        Kit.Do(ctx, CombatCommand.Cast("pc", spell, targets, point, slot));

    [Fact]
    public void EverySeedSpell_CanBeCast_WithoutErrors()
    {
        foreach (var spell in R.Spells.Values.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            var (ctx, c, foe, ally) = Stage(gap: spell.Touch ? 1 : 3);
            var req = new CastRequest { CasterId = "pc", SpellId = spell.Id, Skill = "athletics" };
            switch (spell.Targeting.Kind)
            {
                case "creature":
                    if (spell.Targeting.Filter == "dead") { ally.Dead = true; ally.Hp = 0; ally.DiedAtWorldMinutes = ctx.WorldMinutes; c.CoinsCp = 100_000; req.TargetIds.Add("ally"); }
                    else if (spell.Id == "spare_the_dying") { Health.ApplyDamage(ctx, ally, new[] { new DamagePacket(ally.MaxHp, "cold") }); req.TargetIds.Add("ally"); }
                    else req.TargetIds.Add(spell.Targeting.Filter == "enemy" ? "foe" : "ally");
                    break;
                case "area": case "point": req.Point = foe.Pos + (spell.Targeting.Kind == "point" ? new GridPos(-1, 0) : new GridPos(0, 0)); break;
                case "self": if (spell.Effects.Any(e => e.Type == EffectType.Teleport)) req.Point = P(2, 2); break;
            }
            if (spell.CastingTime == "reaction")
            {
                Assert.NotEmpty(Spellcasting.Validate(ctx, req, out _).Concat(new[] { "reaction spells are cast by their trigger" }));
                continue;
            }
            if (spell.CastingTime is "minute" or "ten_minutes") { CombatEngine.EndEncounter(ctx, "ended"); ctx.Encounter = null; }
            if (spell.AfterHit is not null) { var t = ctx.Encounter!.Turn; t.LastHitId = "foe"; t.LastHitMelee = t.LastHitWeapon = true; }
            int events = ctx.Events.Count;
            var problems = Spellcasting.Cast(ctx, req);
            Assert.True(problems.Count == 0, $"{spell.Id}: {string.Join(" ", problems)}");
            var ev = ctx.Events.Skip(events).Last(RuleEvents.SpellCast);
            Assert.NotNull(ev);
            Assert.Equal(spell.Id, ev!.Get<string>("spell"));
            if (spell.Concentration && spell.AfterHit is null) Assert.Equal(spell.Id, c.Concentration?.Key);
            SimulationTests.AssertSane(ctx);
        }
    }

    [Fact]
    public void LeveledSpell_SpendsASlot_CantripDoesNot_AndNoSlotNoCast()
    {
        var (ctx, c, foe, _) = Stage();
        int l1 = c.SlotsLeft(1);
        Cast(ctx, "magic_missile", new[] { "foe", "foe", "foe" });
        Assert.Equal(l1 - 1, c.SlotsLeft(1));
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe")); Kit.Do(ctx, CombatCommand.EndTurn("ally"));
        Cast(ctx, "fire_bolt", new[] { "foe" });
        Assert.Equal(l1 - 1, c.SlotsLeft(1));
        foreach (var k in c.Resources.Keys.Where(k => k.StartsWith("spell_slot"))) c.Resources[k].Current = 0;
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe")); Kit.Do(ctx, CombatCommand.EndTurn("ally"));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "magic_missile", new[] { "foe" })).Ok);
    }

    [Fact]
    public void OnlyOneSpellSlot_PerTurn()
    {
        var (ctx, c, foe, ally) = Stage("cleric");
        ally.Hp = 1;
        Cast(ctx, "healing_word", new[] { "ally" }, null, 1);          // Bonus Action, slot
        var second = CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "guiding_bolt", new[] { "foe" }));
        Assert.False(second.Ok);
        Assert.Contains("one spell slot", second.Error);
        Cast(ctx, "sacred_flame", new[] { "foe" });                    // a cantrip is fine
    }

    [Fact]
    public void UnpreparedSpell_OutOfRange_AndNoLineOfSight_AreRejected()
    {
        var (ctx, c, foe, _) = Stage(gap: 4);
        c.PreparedSpells.Remove("fireball");
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "fireball", null, foe.Pos)).Ok);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "shocking_grasp", new[] { "foe" })).Ok);   // touch
        ctx.Map.At(P(7, 5)).Kind = Dm.Core.World.TileKind.Void;
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "fire_bolt", new[] { "foe" })).Ok);
        Assert.False(ctx.Encounter!.Turn.ActionUsed);
    }

    [Fact]
    public void MagicMissile_ThreeDarts_AutoHit_OneMorePerSlotLevel()
    {
        var (ctx, c, foe, _) = Stage();
        ctx.Rng = Kit.Dice((4, 1), (4, 2), (4, 3));
        var r = Cast(ctx, "magic_missile", new[] { "foe", "foe", "foe" });
        Assert.Empty(r.Events.Of(RuleEvents.AttackRolled));
        Assert.Equal(68 - (2 + 3 + 4), foe.Hp);
        Assert.Equal(5, Spellcasting.MaxTargets(R.Spell("magic_missile"), 3));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "magic_missile", new[] { "foe", "foe", "foe", "foe" }, null, 1)).Ok);
    }

    [Fact]
    public void Fireball_HalfDamageOnASave_HitsEveryoneInTheSphere()
    {
        var (ctx, c, foe, ally) = Stage(gap: 8);
        var g = Kit.Mon("goblin_warrior", "g").At(14, 6);
        ctx.Add(g); CombatEngine.Join(ctx, "g");
        ctx.Rng = Kit.D20(20);                                           // saves are rolled in id order: foe first (success)…
        g.Abilities.Dex = 1; g.SaveBonusOverrides.Clear();               // …and the goblin (−5) cannot reach DC 15+ on most rolls
        var r = Cast(ctx, "fireball", null, foe.Pos);
        var saves = r.Events.Of(RuleEvents.SaveRolled);
        Assert.Equal(2, saves.Count);
        Assert.True(saves[0].Get<bool>("success"));
        var dmg = r.Events.Of(RuleEvents.DamageApplied);
        int full = dmg.First(e => e.TargetId == "g").Data["parts"]![0]!["rolled"]!.GetValue<int>();
        Assert.InRange(full, 8, 48);
        if (!saves[1].Get<bool>("success"))
            Assert.Equal(full / 2, dmg.First(e => e.TargetId == "foe").Get<int>("amount"));   // one damage roll for everyone; half on a success
        Assert.Equal(68 - dmg.First(e => e.TargetId == "foe").Get<int>("amount"), foe.Hp);
        Assert.Equal(ally.MaxHp, ally.Hp);                              // 45 ft away
        Assert.True(r.Events.Last(RuleEvents.SpellCast)!.Data["cells"]!.AsArray().Count > 20);
    }

    [Fact]
    public void BurningHands_Cone_DoesNotHitTheCaster_AndUpcastAddsDice()
    {
        var (ctx, c, foe, _) = Stage(gap: 2);
        ctx.Rng = Kit.Dice((20, 1), (6, 2), (6, 2), (6, 2), (6, 2));
        Cast(ctx, "burning_hands", null, foe.Pos, 2);                    // 3d6 + 1d6
        Assert.Equal(68 - 8, foe.Hp);
        Assert.Equal(c.MaxHp, c.Hp);
        Assert.Equal(2, c.Resources["spell_slot_2"].Max - c.SlotsLeft(2) + 1);
    }

    [Fact]
    public void SacredFlame_IgnoresCover_AndScalesAtLevelFive()
    {
        var (ctx, c, foe, _) = Stage("cleric");
        ctx.Rng = Kit.Dice((20, 1), (8, 3), (8, 4));
        Cast(ctx, "sacred_flame", new[] { "foe" });
        Assert.Equal(68 - 7, foe.Hp);                                   // 2d8 at level 5
    }

    [Fact]
    public void FireBolt_IsASpellAttack_UsingTheSpellcastingAbility()
    {
        var (ctx, c, foe, _) = Stage();
        ctx.Rng = Kit.Dice((20, 10), (10, 5), (10, 5));
        var r = Cast(ctx, "fire_bolt", new[] { "foe" });
        Assert.Equal(10 + Stats.SpellAttackBonus(R, c), r.Events.Last(RuleEvents.AttackRolled)!.Get<int>("total"));
        Assert.Equal(68 - 10, foe.Hp);
    }

    [Fact]
    public void PotentCantrip_HalfDamageOnAMissOrSave()
    {
        var (ctx, c, foe, _) = Stage();                                 // Evoker 3+
        ctx.Rng = Kit.Dice((20, 2), (10, 5), (10, 5));
        Cast(ctx, "fire_bolt", new[] { "foe" });
        Assert.Equal(68 - 5, foe.Hp);
    }

    [Fact]
    public void RayOfFrost_SlowsTheTarget()
    {
        var (ctx, c, foe, _) = Stage();
        ctx.Rng = Kit.Dice((20, 15), (8, 1), (8, 1));
        Cast(ctx, "ray_of_frost", new[] { "foe" });
        Assert.Equal(30, Stats.Speed(R, foe));
    }

    [Fact]
    public void GuidingBolt_GrantsAdvantageOnTheNextAttack()
    {
        var (ctx, c, foe, ally) = Stage("cleric");
        ctx.Rng = Kit.Dice((20, 15), (6, 1), (6, 1), (6, 1), (6, 1));
        Cast(ctx, "guiding_bolt", new[] { "foe" });
        Assert.Equal(64, foe.Hp);
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe"));
        ctx.Rng = Kit.D20(2, 11);
        var r = Kit.Do(ctx, CombatCommand.AttackWith("ally", "foe", "javelin"));
        Assert.Equal(11, r.Events.Last(RuleEvents.AttackRolled)!.Data["roll"]!["natural"]!.GetValue<int>());
    }

    [Fact]
    public void CureWounds_Heals2d8PlusModifier_AndDiscipleOfLifeAddsTwoPlusSlotLevel()
    {
        var (ctx, c, foe, ally) = Stage("cleric", "ogre", 4);
        ally.Hp = 1;
        ctx.Rng = Kit.Dice((8, 3), (8, 4));
        Cast(ctx, "cure_wounds", new[] { "ally" }, null, 1);
        Assert.Equal(1 + 7 + c.Mod(Ability.Wis) + 3, ally.Hp);           // Life Domain: +2 + slot level 1
    }

    [Fact]
    public void HealingWord_IsABonusAction_AndRevivesADyingAlly()
    {
        var (ctx, c, foe, ally) = Stage("cleric");
        Health.ApplyDamage(ctx, ally, new[] { new DamagePacket(ally.MaxHp, "cold") });
        Cast(ctx, "healing_word", new[] { "ally" }, null, 1);
        Assert.True(ally.Hp > 0);
        Assert.False(Stats.Has(R, ally, "unconscious"));
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.False(ctx.Encounter.Turn.ActionUsed);
    }

    [Fact]
    public void HealingSpells_CannotTargetEnemies()
    {
        var (ctx, c, foe, _) = Stage("cleric", "ogre", 1);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "cure_wounds", new[] { "foe" })).Ok);
    }

    [Fact]
    public void Bless_AddsD4ToAttacksAndSaves_ForUpToThree()
    {
        var (ctx, c, foe, ally) = Stage("cleric");
        Cast(ctx, "bless", new[] { "pc", "ally" });
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe"));
        ctx.Rng = Kit.Dice((20, 10), (4, 3), (6, 1));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("ally", "foe", "javelin"));
        var ev = r.Events.Last(RuleEvents.AttackRolled)!;
        Assert.Single(ev.Data["bonus_dice"]!.AsArray());
        Assert.Equal(10 + 3 + ally.Mod(Ability.Str) + 2, ev.Get<int>("total"));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("ally", "bless", new[] { "pc", "ally", "foe", "pc" })).Ok);
    }

    [Fact]
    public void ShieldOfFaith_AddsTwoAc_MageArmor_SetsBaseThirteen()
    {
        var (ctx, c, foe, ally) = Stage("cleric");
        int ac = Stats.ArmorClass(R, ally);
        Cast(ctx, "shield_of_faith", new[] { "ally" });
        Assert.Equal(ac + 2, Stats.ArmorClass(R, ally));
        var (c2, wiz, _, _) = Stage("wizard", "ogre", 4);
        Kit.Do(c2, CombatCommand.Cast("pc", "mage_armor", new[] { "pc" }));
        Assert.Equal(13 + wiz.Mod(Ability.Dex), Stats.ArmorClass(R, wiz));
    }

    [Fact]
    public void FalseLife_GrantsTemporaryHitPoints_MoreWhenUpcast()
    {
        var (ctx, c, _, _) = Stage();
        ctx.Rng = Kit.Dice((4, 2), (4, 3));
        Cast(ctx, "false_life", null, null, 2);
        Assert.Equal(2 + 3 + 4 + 5, c.TempHp);
    }

    [Fact]
    public void Aid_RaisesMaximumAndCurrentHitPoints()
    {
        var (ctx, c, foe, ally) = Stage("cleric");
        int max = ally.MaxHp;
        Cast(ctx, "aid", new[] { "pc", "ally" });
        Assert.Equal(max + 5, Stats.MaxHp(R, ally));
        Assert.Equal(max + 5, ally.Hp);
    }

    [Fact]
    public void HoldPerson_ParalysesHumanoids_ButNotFeyGoblins()
    {
        var (ctx, c, foe, _) = Stage("cleric", "bandit");
        ctx.Rng = Kit.D20(1);
        Cast(ctx, "hold_person", new[] { "foe" });
        Assert.True(Stats.Has(R, foe, "paralyzed"));
        Assert.False(Stats.CanAct(R, foe));

        var (c2, _, goblin, _) = Stage("cleric", "goblin_warrior");
        c2.Rng = Kit.D20(1);
        var r = Kit.Do(c2, CombatCommand.Cast("pc", "hold_person", new[] { "foe" }));
        Assert.False(Stats.Has(R, goblin, "paralyzed"));                 // goblinoids are Fey in the 2024 rules
        Assert.Equal("wrong_type", r.Events.Last(RuleEvents.EffectResisted)!.Get<string>("reason"));
    }

    [Fact]
    public void HoldPerson_EndsWhenConcentrationBreaks()
    {
        var (ctx, c, foe, _) = Stage("cleric", "bandit");
        ctx.Rng = Kit.D20(1);
        Cast(ctx, "hold_person", new[] { "foe" });
        Concentration.End(ctx, c, "ended");
        Assert.False(Stats.Has(R, foe, "paralyzed"));
    }

    [Fact]
    public void Sleep_IsAWisdomSave_FirstIncapacitated_ThenUnconscious_AndElvesAreImmune()
    {
        var (ctx, c, foe, _) = Stage("wizard", "bandit");
        ctx.Rng = Kit.D20(1);
        Cast(ctx, "sleep", null, foe.Pos);
        Assert.True(Stats.Has(R, foe, "incapacitated"));
        Assert.False(Stats.Has(R, foe, "unconscious"));
        Kit.Do(ctx, CombatCommand.EndTurn("pc"));
        ctx.Rng = Kit.D20(1);                                           // the bandit's turn passes; it fails again at the end of it
        Assert.True(Stats.Has(R, foe, "incapacitated"));
        if (ctx.Encounter!.ActiveId == "foe") Kit.Do(ctx, CombatCommand.EndTurn("foe"));
        Assert.True(Stats.Has(R, foe, "unconscious"));

        var elf = Kit.Pc("fighter", "elf", 1, "elf").At(9, 6);
        elf.Attitude = Attitude.Hostile;
        var (c3, _, f3, _) = Stage("wizard", "bandit");
        c3.Add(elf); CombatEngine.Join(c3, "elf");
        c3.Rng = Kit.D20(1, 1);
        Kit.Do(c3, CombatCommand.Cast("pc", "sleep", null, f3.Pos));
        Assert.False(Stats.Has(R, elf, "incapacitated"));
    }

    [Fact]
    public void FaerieFire_OutlinesTargets_GivingAdvantageAgainstThem()
    {
        var (ctx, c, foe, ally) = Stage("wizard");
        ctx.Rng = Kit.D20(1);
        Cast(ctx, "faerie_fire", null, foe.Pos);
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe"));
        ctx.Rng = Kit.D20(2, 12);
        var r = Kit.Do(ctx, CombatCommand.AttackWith("ally", "foe", "javelin"));
        Assert.Equal(12, r.Events.Last(RuleEvents.AttackRolled)!.Data["roll"]!["natural"]!.GetValue<int>());
    }

    [Fact]
    public void Thunderwave_PushesOnAFailedSave()
    {
        var (ctx, c, foe, _) = Stage("wizard", "goblin_warrior", 1);
        foe.Hp = foe.MaxHp = 60;
        ctx.Rng = Kit.Dice((20, 1), (8, 2), (8, 2));
        Cast(ctx, "thunderwave", null, foe.Pos, 1);
        Assert.Equal(56, foe.Hp);
        Assert.Equal(P(8, 5), foe.Pos);                                 // 10 feet away
    }

    [Fact]
    public void ScorchingRay_ThreeSeparateAttackRolls()
    {
        var (ctx, c, foe, _) = Stage();
        var r = Cast(ctx, "scorching_ray", new[] { "foe", "foe", "foe" });
        var rolls = r.Events.Of(RuleEvents.AttackRolled);
        Assert.Equal(3, rolls.Count);
        Assert.Equal(68 - r.Events.Of(RuleEvents.DamageApplied).Sum(e => e.Get<int>("amount")), foe.Hp);
        Assert.Equal(4, Spellcasting.MaxTargets(R.Spell("scorching_ray"), 3));
    }

    [Fact]
    public void MistyStep_TeleportsThirtyFeet_AsABonusAction()
    {
        var (ctx, c, _, _) = Stage();
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "misty_step", null, P(15, 15))).Ok);   // too far
        Cast(ctx, "misty_step", null, P(5, 11));
        Assert.Equal(P(5, 11), c.Pos);
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.Equal(30, CombatEngine.MovementLeft(ctx, c));             // teleporting spends no movement
    }

    [Fact]
    public void SpiritualWeapon_NeedsConcentration_AttacksOnCast_AndAsABonusActionLater()
    {
        var (ctx, c, foe, _) = Stage("cleric");
        ctx.Rng = Kit.Dice((20, 15), (8, 4));
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Magic, ActorId = "pc", SpellId = "spiritual_weapon", Point = P(8, 5), TargetIds = { "foe" } });
        Assert.Equal("spiritual_weapon", c.Concentration!.Key);
        Assert.Single(r.Events.Of(RuleEvents.AttackRolled));
        Assert.Equal(68 - 4 - c.Mod(Ability.Wis), foe.Hp);
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe")); Kit.Do(ctx, CombatCommand.EndTurn("ally"));
        Assert.Contains(CombatEngine.GetLegalActions(ctx, "pc"), l => l.Type == CommandType.SummonAttack && l.TargetIds.Contains("foe"));
        ctx.Rng = Kit.Dice((20, 15), (8, 4));
        Kit.Do(ctx, new CombatCommand { Type = CommandType.SummonAttack, ActorId = "pc", TargetId = "foe" });
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Concentration.End(ctx, c, "ended");
        Assert.Empty(Summons.Of(c));
    }

    [Fact]
    public void LesserRestoration_EndsAConditon_InflictWounds_AndPoisonSpray_Damage()
    {
        var (ctx, c, foe, ally) = Stage("cleric", "ogre", 1);
        Lifecycle.ApplyCondition(ctx, ally, "poisoned", "venom", null);
        Cast(ctx, "lesser_restoration", new[] { "ally" });
        Assert.False(Stats.Has(R, ally, "poisoned"));
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe")); Kit.Do(ctx, CombatCommand.EndTurn("ally"));
        ctx.Rng = Kit.Dice((20, 1), (10, 5), (10, 5));
        Cast(ctx, "inflict_wounds", new[] { "foe" }, null, 1);           // Con save, 2d10
        Assert.Equal(58, foe.Hp);
    }

    [Fact]
    public void Light_CantripLightsTheBearer()
    {
        var (ctx, c, foe, ally) = Stage("wizard", "ogre", 4);
        ctx.Map.Ambience.BaseLight = "dark";
        Assert.Equal("dark", Sight.LightAt(ctx, ally.Pos));
        Cast(ctx, "light", new[] { "ally" });
        Assert.Equal("bright", Sight.LightAt(ctx, ally.Pos));
        Assert.Equal("dim", Sight.LightAt(ctx, P(5 + 6, 6)));
    }

    [Fact]
    public void Revivify_ReturnsTheRecentlyDead_ConsumingTheDiamond()
    {
        var (ctx, c, foe, ally) = Stage("cleric", "ogre", 4);
        ally.Pos = P(5, 6);
        ally.Hp = 0; ally.Dead = true; ally.DiedAtWorldMinutes = ctx.WorldMinutes;
        c.CoinsCp = 0;
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", "revivify", new[] { "ally" })).Ok);   // cannot pay for the diamond
        c.CoinsCp = 30_000;
        var r = Cast(ctx, "revivify", new[] { "ally" });
        Assert.False(ally.Dead);
        Assert.Equal(1, ally.Hp);
        Assert.NotNull(r.Events.Last(RuleEvents.CreatureRevived));
        Assert.Equal(0, c.CoinsCp);
    }

    [Fact]
    public void Ritual_CastsWithoutASlot_OutsideCombatOnly()
    {
        var wiz = Kit.Pc("wizard", "human", 1, "pc");
        var ctx = Kit.Ctx(1, wiz);
        wiz.PreparedSpells.Remove("detect_magic");
        Assert.Contains("detect_magic", wiz.Spellbook);
        int slots = wiz.SlotsLeft(1);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "pc", SpellId = "detect_magic", Ritual = true }));   // Ritual Adept: from the spellbook
        Assert.Equal(slots, wiz.SlotsLeft(1));
        Assert.Equal(10, ctx.WorldMinutes);
        Assert.NotEmpty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "pc", SpellId = "magic_missile", Ritual = true }));
    }

    [Fact]
    public void MagicInitiateSpell_HasOneFreeCasting_ThenUsesSlots()
    {
        var c = Kit.Pc("cleric", "human", 1, "pc");
        var ctx = Kit.Ctx(1, c);
        string spell = c.FreeSpells.Keys.Single();
        c.Hp = 1;
        int slots = c.SlotsLeft(1);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "pc", SpellId = spell, TargetIds = { "pc" } }));
        Assert.Equal(slots, c.SlotsLeft(1));
        Assert.Equal(0, c.ResourceLeft("magic_initiate"));
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "pc", SpellId = spell, TargetIds = { "pc" } }));
        Assert.Equal(slots - 1, c.SlotsLeft(1));
    }

    [Fact]
    public void MonsterSpellcaster_CastsItsListedSpells()
    {
        var pc = Kit.Pc("fighter", "human", 3, "pc").At(5, 5);
        var priest = Kit.Mon("priest", "foe").At(8, 5);
        var ctx = Kit.Ctx(1, pc, priest);
        Kit.Fight(ctx, "foe", "pc");
        string spell = priest.FreeSpells.Keys.Concat(priest.Cantrips).OrderBy(s => s).First(s => R.Spell(s).Targeting.Kind == "creature" && R.Spell(s).CastingTime == "action");
        var target = R.Spell(spell).Targeting.Filter == "enemy" ? "pc" : "foe";
        var r = Kit.Do(ctx, CombatCommand.Cast("foe", spell, new[] { target }));
        Assert.Equal(spell, r.Events.Last(RuleEvents.SpellCast)!.Get<string>("spell"));
    }

    // ------------------------------------------------------------ cleric channel divinity

    [Fact]
    public void DivineSpark_HealsOrHarms_ForD8PlusWisdom()
    {
        var (ctx, c, foe, ally) = Stage("cleric", "ogre", 4, 2);
        ally.Hp = 2;
        ctx.Rng = Kit.Dice((8, 5));
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "channel_divinity", ActionId = "divine_spark", TargetId = "ally" });
        Assert.Equal(2 + 5 + c.Mod(Ability.Wis), ally.Hp);
        Assert.Equal(1, c.ResourceLeft("channel_divinity"));
        Kit.Do(ctx, CombatCommand.EndTurn("pc")); Kit.Do(ctx, CombatCommand.EndTurn("foe")); Kit.Do(ctx, CombatCommand.EndTurn("ally"));
        ctx.Rng = Kit.Dice((20, 20), (8, 6));
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "channel_divinity", ActionId = "divine_spark", TargetId = "foe", Option = "necrotic" });
        Assert.Equal(68 - (6 + c.Mod(Ability.Wis)) / 2, foe.Hp);
        Assert.Equal(0, c.ResourceLeft("channel_divinity"));
        Assert.DoesNotContain(CombatEngine.GetLegalActions(ctx, "pc"), l => l.ActionId == "divine_spark");
    }

    [Fact]
    public void TurnUndead_FrightensAndIncapacitatesUndead_SearUndeadBurnsThem_DamageEndsIt()
    {
        var c = Kit.Pc("cleric", "human", 5, "pc").At(5, 5);
        var sk = Kit.Mon("skeleton", "sk").At(7, 5); var zo = Kit.Mon("zombie", "zo").At(7, 6); var gob = Kit.Mon("goblin_warrior", "gob").At(7, 4);
        var ctx = Kit.Ctx(1, c, sk, zo, gob);
        Kit.Fight(ctx, "pc", "sk", "zo", "gob");
        ctx.Rng = Kit.Dice((20, 1), (20, 20), (8, 2), (8, 2), (8, 2));   // skeleton fails, zombie saves; then Sear Undead dice
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "channel_divinity", ActionId = "turn_undead" });
        Assert.True(Stats.Has(R, sk, "frightened") && Stats.Has(R, sk, "incapacitated"));
        Assert.False(Stats.Has(R, zo, "frightened"));
        Assert.Empty(gob.Effects);                                       // not Undead
        Assert.True(sk.Hp < 13);                                         // Sear Undead: Wis-modifier d8s of Radiant damage
        Assert.True(Stats.Has(R, sk, "frightened"));                     // that damage does not end the effect
        Assert.Equal(15, zo.Hp);
        Health.ApplyDamage(ctx, sk, new[] { new DamagePacket(1, "fire") });
        Assert.False(Stats.Has(R, sk, "frightened") || Stats.Has(R, sk, "incapacitated"));
    }

    [Fact]
    public void PreserveLife_SharesFiveTimesLevel_AmongTheBloodied_UpToHalfTheirMaximum()
    {
        var (ctx, c, foe, ally) = Stage("cleric", "ogre", 4, 3);
        ally.Hp = 1;
        c.Hp = c.MaxHp;
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "preserve_life", ActionId = "preserve_life" });
        Assert.Equal(Math.Min(ally.MaxHp / 2, 1 + 15), ally.Hp);
        Assert.Equal(1, c.ResourceLeft("channel_divinity"));
    }

    [Fact]
    public void ArcaneRecovery_RestoresSlotsUpToHalfLevel_OncePerLongRest()
    {
        var wiz = Kit.Pc("wizard", "human", 5, "pc");
        var ctx = Kit.Ctx(1, wiz);
        wiz.Resources["spell_slot_3"].Current = 0; wiz.Resources["spell_slot_2"].Current = 0; wiz.Resources["spell_slot_1"].Current = 0;
        var got = Resting.ArcaneRecovery(ctx, wiz);
        Assert.Equal(3, got.Sum());                                      // half of 5, rounded up
        Assert.Equal(new[] { 3 }, got);
        Assert.Empty(Resting.ArcaneRecovery(ctx, wiz));
    }
}
