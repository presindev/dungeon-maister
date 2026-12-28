using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;
using Dm.Core.World;

namespace Dm.Core.Tests.Rules;

public class CombatTests
{
    private static Rulepack R => Kit.Rules;
    private static GridPos P(int x, int y) => new(x, y);
    private static List<GridPos> Line(int x0, int x1, int y) =>
        (x1 >= x0 ? Enumerable.Range(x0, x1 - x0 + 1) : Enumerable.Range(x1, x0 - x1 + 1).Reverse()).Select(x => new GridPos(x, y)).ToList();
    private static CombatCommand End(string id) => CombatCommand.EndTurn(id);
    private static GameEvent Atk(CommandResult r) => r.Events.Last(RuleEvents.AttackRolled)!;

    /// <summary>A cleric (no Savage Attacker, mace 1d6+2, attack +4) next to a target.</summary>
    private static (RulesContext Ctx, Creature Pc, Creature Foe) Duel(string foe = "goblin_warrior", string cls = "cleric", int level = 1, int gap = 1, string species = "human")
    {
        var pc = Kit.Pc(cls, species, level, "pc").At(5, 5);
        var m = Kit.Mon(foe, "foe").At(5 + gap, 5);
        var ctx = Kit.Ctx(1, pc, m);
        Kit.Fight(ctx, "pc", "foe");
        return (ctx, pc, m);
    }

    // ------------------------------------------------------------ flow

    [Fact]
    public void Initiative_OrdersByTotal_ThenDexterity_ThenId()
    {
        var a = Kit.Mon("commoner", "a"); var b = Kit.Mon("commoner", "b").At(1, 0); var c = Kit.Mon("goblin_warrior", "c").At(2, 0);
        a.Attitude = b.Attitude = Attitude.Friendly;
        var ctx = Kit.Ctx(1, a, b, c);
        ctx.Rng = Kit.D20(10, 10, 8);                         // rolled in id order: a, b, c (goblin Dex +2 → 10)
        var enc = CombatEngine.StartEncounter(ctx, new[] { "c", "b", "a" });
        Assert.Equal(new[] { "c", "a", "b" }, enc.Combatants.Select(x => x.CreatureId));   // tie at 10: Dex 14 first, then ids
        Assert.Equal("c", enc.ActiveId);
        Assert.Equal(1, enc.Round);
    }

    [Fact]
    public void Surprise_IsDisadvantageOnInitiative_Only()
    {
        var a = Kit.Pc("cleric", "human", 1, "a"); var g = Kit.Mon("goblin_warrior", "g").At(3, 0);
        var ctx = Kit.Ctx(1, a, g);
        ctx.Rng = Kit.D20(15, 3, 1);
        var enc = CombatEngine.StartEncounter(ctx, new[] { "a", "g" }, surprisedIds: new[] { "a" });
        var ev = ctx.Events.Of(RuleEvents.InitiativeRolled).First(e => e.ActorId == "a");
        Assert.True(ev.Get<bool>("surprised"));
        Assert.Equal(3, ev.Data["roll"]!["natural"]!.GetValue<int>());
        // The surprised creature still takes its turn in round 1.
        while (enc.ActiveId != "a") Kit.Do(ctx, End(enc.ActiveId));
        Assert.Equal(1, enc.Round);
        Assert.Contains(CombatEngine.GetLegalActions(ctx, "a"), l => l.Type == CommandType.Attack);
    }

    [Fact]
    public void Commands_OutOfTurn_OrAfterTheEnd_AreRejected()
    {
        var (ctx, pc, foe) = Duel();
        Assert.False(CombatEngine.Execute(ctx, End("foe")).Ok);
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = "pc" }).Ok);
        Assert.Empty(CombatEngine.GetLegalActions(ctx, "foe"));
        CombatEngine.EndEncounter(ctx, "ended");
        Assert.False(CombatEngine.Execute(ctx, End("pc")).Ok);
    }

    [Fact]
    public void Rounds_Advance_AndTurnEventsAreEmitted()
    {
        var (ctx, _, _) = Duel(gap: 10);
        var r = Kit.Do(ctx, End("pc"));
        Assert.NotNull(r.Events.Last(RuleEvents.TurnEnded));
        Assert.Equal("foe", ctx.Encounter!.ActiveId);
        r = Kit.Do(ctx, End("foe"));
        Assert.Equal(2, ctx.Encounter.Round);
        Assert.Equal(2, r.Events.Last(RuleEvents.RoundStarted)!.Get<int>("round"));
    }

    // ------------------------------------------------------------ movement

    [Fact]
    public void Move_SpendsFiveFeetPerCell_AndRejectsOverlongPaths()
    {
        var (ctx, pc, _) = Duel(gap: 15);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Move("pc", Line(6, 12, 5))).Ok);   // 35 ft > Speed 30
        Assert.Equal(P(5, 5), pc.Pos);
        var r = Kit.Do(ctx, CombatCommand.Move("pc", Line(6, 9, 5)));
        Assert.Equal(P(9, 5), pc.Pos);
        Assert.Equal(20, r.Events.Last(RuleEvents.Moved)!.Get<int>("feet"));
        Assert.Equal(10, CombatEngine.MovementLeft(ctx, pc));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { P(11, 5) })).Ok);   // not adjacent
        Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(10, 6), P(11, 7) }));                        // diagonals cost 5 ft
        Assert.Equal(0, CombatEngine.MovementLeft(ctx, pc));
    }

    [Fact]
    public void DifficultTerrain_CostsDouble_AndWallsBlock()
    {
        var (ctx, pc, _) = Duel(gap: 15);
        ctx.Map.At(P(6, 5)).Flags |= TileFlags.Difficult;
        ctx.Map.At(P(7, 5)).Flags |= TileFlags.Difficult;
        ctx.Map.At(P(5, 6)).Kind = TileKind.Void;
        Kit.Do(ctx, CombatCommand.Move("pc", Line(6, 7, 5)));
        Assert.Equal(10, CombatEngine.MovementLeft(ctx, pc));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { P(6, 6), P(5, 6) })).Ok);
    }

    [Fact]
    public void CannotEndInAnOccupiedSpace_ButAlliesCanBePassed()
    {
        var pc = Kit.Pc("cleric", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("rogue", "human", 1, "ally").At(6, 5);
        var foe = Kit.Mon("goblin_warrior", "foe").At(15, 5);
        var ctx = Kit.Ctx(1, pc, ally, foe);
        Kit.Fight(ctx, "pc", "ally", "foe");
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { P(6, 5) })).Ok);
        Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(6, 5), P(7, 5) }));
        Assert.Equal(P(7, 5), pc.Pos);
    }

    [Fact]
    public void EnemySpace_BlocksMovement_ExceptForHalflingNimbleness()
    {
        var human = Kit.Pc("cleric", "human", 1, "pc").At(5, 5);
        var ogre = Kit.Mon("ogre", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, human, ogre);
        Kit.Fight(ctx, "pc", "foe");
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { P(6, 5), P(7, 5) })).Ok);

        var half = Kit.Pc("rogue", "halfling", 1, "pc").At(5, 5);
        var ogre2 = Kit.Mon("ogre", "foe").At(6, 5);
        var c2 = Kit.Ctx(1, half, ogre2);
        Kit.Fight(c2, "pc", "foe");
        ogre2.Actions.Clear();                                // no opportunity attack to muddy the test
        Kit.Do(c2, CombatCommand.Move("pc", new[] { P(6, 5), P(7, 5) }));
        Assert.Equal(P(7, 5), half.Pos);
        Assert.Equal(15, CombatEngine.MovementLeft(c2, half));   // the hostile space is Difficult Terrain
    }

    [Fact]
    public void StandingUp_CostsHalfSpeed_CrawlingCostsDouble()
    {
        var (ctx, pc, _) = Duel(gap: 15);
        Lifecycle.ApplyCondition(ctx, pc, "prone", "prone", null);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Move, ActorId = "pc", Option = "crawl", Path = { P(6, 5) } });
        Assert.Equal(20, CombatEngine.MovementLeft(ctx, pc));
        Assert.True(Stats.Has(R, pc, "prone"));
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Move, ActorId = "pc", Option = "stand" });
        Assert.False(Stats.Has(R, pc, "prone"));
        Assert.Equal(5, CombatEngine.MovementLeft(ctx, pc));
        Assert.NotNull(r.Events.Last(RuleEvents.StoodUp));
    }

    [Fact]
    public void SpeedZero_Conditions_PreventMovement_ButStunnedDoesNot()
    {
        var (ctx, pc, _) = Duel(gap: 15);
        Lifecycle.ApplyCondition(ctx, pc, "restrained", "t", null);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Move("pc", new[] { P(6, 5) })).Ok);
        Lifecycle.RemoveCondition(ctx, pc, "restrained", "removed");
        Lifecycle.ApplyCondition(ctx, pc, "stunned", "t", null);
        Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(6, 5) }));        // 2024: Stunned no longer zeroes Speed
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "mace")).Ok);
    }

    [Fact]
    public void Dash_AddsSpeed_Once()
    {
        var (ctx, pc, _) = Duel(gap: 20);
        Kit.Do(ctx, CombatCommand.Simple(CommandType.Dash, "pc"));
        Assert.Equal(60, CombatEngine.MovementLeft(ctx, pc));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Simple(CommandType.Dash, "pc")).Ok);
    }

    // ------------------------------------------------------------ opportunity attacks

    [Fact]
    public void LeavingReach_ProvokesAnOpportunityAttack_UsingTheReaction()
    {
        var (ctx, pc, foe) = Duel();
        ctx.Rng = Kit.Dice((20, 18), (6, 4));
        var r = Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(4, 5), P(3, 5) }));
        Assert.Equal("opportunity_attack", r.Events.Last(RuleEvents.ReactionTaken)!.Get<string>("reaction"));
        Assert.True(Atk(r).Get<bool>("hit"));
        Assert.True(pc.Hp < pc.MaxHp);
        Assert.True(ctx.Encounter!.Find("foe")!.ReactionUsed);
        Assert.Equal(P(3, 5), pc.Pos);
        // Reaction returns at the start of the goblin's own turn.
        Kit.Do(ctx, End("pc"));
        Assert.False(ctx.Encounter.Find("foe")!.ReactionUsed);
    }

    [Fact]
    public void MovingWithinReach_DoesNotProvoke()
    {
        var (ctx, pc, _) = Duel();
        var r = Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(5, 4), P(6, 4) }));
        Assert.Empty(r.Events.Of(RuleEvents.AttackRolled));
    }

    [Fact]
    public void Disengage_PreventsOpportunityAttacks()
    {
        var (ctx, pc, _) = Duel();
        Kit.Do(ctx, CombatCommand.Simple(CommandType.Disengage, "pc"));
        var r = Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(4, 5), P(3, 5) }));
        Assert.Empty(r.Events.Of(RuleEvents.AttackRolled));
    }

    [Fact]
    public void ForcedMovement_And_Teleportation_NeverProvoke()
    {
        // Shove (push): the goblin is moved out of an ally's reach without an opportunity attack.
        var pc = Kit.Pc("fighter", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("cleric", "human", 1, "ally").At(6, 4);
        var foe = Kit.Mon("goblin_warrior", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, ally, foe);
        Kit.Fight(ctx, "pc", "ally", "foe");
        ctx.Rng = Kit.D20(1);
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "pc", TargetId = "foe", Option = "shove_push" });
        Assert.Equal(P(7, 5), foe.Pos);
        Assert.Empty(r.Events.Of(RuleEvents.AttackRolled));
        Assert.Equal("forced", r.Events.Last(RuleEvents.Moved)!.Get<string>("mode"));

        // Misty Step out of melee.
        var wiz = Kit.Pc("wizard", "human", 3, "wiz").At(5, 5);
        wiz.PreparedSpells.Add("misty_step");
        var g = Kit.Mon("goblin_warrior", "g").At(6, 5);
        var c2 = Kit.Ctx(1, wiz, g);
        Kit.Fight(c2, "wiz", "g");
        var r2 = Kit.Do(c2, CombatCommand.Cast("wiz", "misty_step", null, P(1, 5)));
        Assert.Equal(P(1, 5), wiz.Pos);
        Assert.Empty(r2.Events.Of(RuleEvents.AttackRolled));
        Assert.Equal("teleport", r2.Events.Last(RuleEvents.Moved)!.Get<string>("mode"));
    }

    // ------------------------------------------------------------ attack rolls

    [Theory]
    [InlineData(11, true)]     // 11 + 4 = 15 meets AC 15
    [InlineData(10, false)]
    public void AttackRoll_HitsWhenTotalMeetsArmorClass(int natural, bool hit)
    {
        var (ctx, pc, foe) = Duel();
        ctx.Rng = Kit.Dice((20, natural), (6, 3));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "mace"));
        var ev = Atk(r);
        Assert.Equal(natural + 4, ev.Get<int>("total"));
        Assert.Equal(15, ev.Get<int>("ac"));
        Assert.Equal(hit, ev.Get<bool>("hit"));
        Assert.Equal(hit ? 10 - 5 : 10, foe.Hp);                // 1d6 (3) + Str 2
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "mace")).Ok);   // one attack per Attack action at level 1
    }

    [Fact]
    public void Natural20_AlwaysHits_AndDoublesTheDamageDice()
    {
        var (ctx, pc, foe) = Duel("ogre");
        foe.FixedAc = 40;
        ctx.Rng = Kit.Dice((20, 20), (6, 3), (6, 5));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "mace"));
        Assert.True(Atk(r).Get<bool>("crit"));
        Assert.Equal(68 - (3 + 5 + 2), foe.Hp);                 // 2d6 + 2: the modifier is not doubled
    }

    [Fact]
    public void Natural1_AlwaysMisses()
    {
        var (ctx, pc, foe) = Duel("ogre");
        foe.FixedAc = 2;
        ctx.Rng = Kit.D20(1);
        Assert.False(Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "mace"))).Get<bool>("hit"));
    }

    [Fact]
    public void RangedAttack_InMelee_HasDisadvantage_AndSpendsAmmunition()
    {
        var (ctx, pc, foe) = Duel("goblin_warrior", "rogue");
        ctx.Rng = Kit.D20(18, 2);
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow"));
        Assert.Equal(2, Atk(r).Data["roll"]!["natural"]!.GetValue<int>());
        Assert.Equal(19, pc.ItemCount("arrow"));
        Assert.Equal("shortbow", pc.Equipped.MainHand);         // drawing the weapon is part of the attack
    }

    [Fact]
    public void RangedAttack_LongRange_Disadvantage_BeyondIt_Illegal_NoAmmo_Illegal()
    {
        var pc = Kit.Pc("rogue", "human", 1, "pc").At(1, 1);
        var foe = Kit.Mon("ogre", "foe").At(20, 1);            // 95 ft: beyond 80, within 320
        var ctx = RulesContext.CreateOpenField(R, new[] { pc, foe }, new Rng(1), 80, 10);
        Kit.Fight(ctx, "pc", "foe");
        ctx.Rng = Kit.D20(18, 2);
        var ev = Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow")));
        Assert.Contains("long range", ev.Data["disadvantage"]!.AsArray().Select(x => x!.GetValue<string>()));
        Kit.Do(ctx, End("pc")); Kit.Do(ctx, End("foe"));
        foe.Pos = P(70, 1);                                    // 345 ft
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow")).Ok);
        foe.Pos = P(10, 1);
        pc.RemoveItem("arrow", pc.ItemCount("arrow"));
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow")).Ok);
    }

    [Fact]
    public void ProneTarget_AdvantageWithinFiveFeet_DisadvantageFromRange()
    {
        var (ctx, pc, foe) = Duel("ogre");
        Lifecycle.ApplyCondition(ctx, foe, "prone", "prone", null);
        ctx.Rng = Kit.D20(3, 17);
        Assert.Equal(17, Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "mace"))).Data["roll"]!["natural"]!.GetValue<int>());

        var (c2, pc2, foe2) = Duel("ogre", "rogue", 1, 6);
        Lifecycle.ApplyCondition(c2, foe2, "prone", "prone", null);
        c2.Rng = Kit.D20(3, 17);
        Assert.Equal(3, Atk(Kit.Do(c2, CombatCommand.AttackWith("pc", "foe", "shortbow"))).Data["roll"]!["natural"]!.GetValue<int>());
    }

    [Fact]
    public void Cover_AddsToArmorClass_AndTotalCoverBlocks()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue", 1, 6);
        ctx.Map.Objects.Add(new MapObject { Id = "crate", Kind = "crate", Name = "Crate", Pos = P(8, 5), Cover = CoverLevel.Half });
        ctx.Rng = Kit.Dice((20, 5), (6, 1));
        var ev = Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow")));
        Assert.Equal("half", ev.Get<string>("cover"));
        Assert.Equal(13, ev.Get<int>("ac"));
        Kit.Do(ctx, End("pc")); Kit.Do(ctx, End("foe"));
        ctx.Map.Objects[0].Cover = CoverLevel.ThreeQuarters;
        ctx.Rng = Kit.Dice((20, 5), (6, 1));
        Assert.Equal(16, Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow"))).Get<int>("ac"));
        Kit.Do(ctx, End("pc")); Kit.Do(ctx, End("foe"));
        ctx.Map.At(P(8, 5)).Kind = TileKind.Void;
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow")).Ok);
    }

    [Fact]
    public void Dodge_ImposesDisadvantage_UntilTheDodgersNextTurn()
    {
        var (ctx, pc, foe) = Duel();
        Kit.Do(ctx, CombatCommand.Simple(CommandType.Dodge, "pc"));
        Kit.Do(ctx, End("pc"));
        ctx.Rng = Kit.D20(19, 2);
        var ev = Atk(Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", foe.Actions.First(a => a.Kind == MonsterActionKind.Attack && a.Attack!.Kind == AttackKind.MeleeWeapon).Id)));
        Assert.Equal(2, ev.Data["roll"]!["natural"]!.GetValue<int>());
        Kit.Do(ctx, End("foe"));
        Assert.DoesNotContain(pc.Effects, e => e.Key == "dodge");
    }

    [Fact]
    public void Help_GivesTheNextAllyAttackAdvantage_NotTheHelper()
    {
        var pc = Kit.Pc("cleric", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("rogue", "human", 1, "ally").At(7, 5);
        var foe = Kit.Mon("ogre", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, ally, foe);
        Kit.Fight(ctx, "pc", "ally", "foe");
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Help, ActorId = "pc", TargetId = "foe" });
        Kit.Do(ctx, End("pc"));
        ctx.Rng = Kit.D20(4, 16);
        var ev = Atk(Kit.Do(ctx, CombatCommand.AttackWith("ally", "foe", "shortsword")));
        Assert.Equal(16, ev.Data["roll"]!["natural"]!.GetValue<int>());
        Assert.DoesNotContain(foe.Effects, e => e.Key == "help");           // consumed
    }

    [Fact]
    public void HelpWithACheck_RequiresProficiencyInTheSkill()
    {
        var pc = Kit.Pc("cleric", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("rogue", "human", 1, "ally").At(6, 5);
        var foe = Kit.Mon("ogre", "foe").At(15, 5);
        var ctx = Kit.Ctx(1, pc, ally, foe);
        Kit.Fight(ctx, "pc", "ally", "foe");
        string lacking = R.Skills.Keys.OrderBy(k => k).First(k => !pc.SkillProficiencies.Contains(k));
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Help, ActorId = "pc", TargetId = "ally", Skill = lacking }).Ok);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Help, ActorId = "pc", TargetId = "ally", Skill = "insight" });
        ctx.Rng = Kit.D20(3, 15);
        Assert.Equal(15, Checks.SkillCheck(ctx, ally, "insight", null).Natural);
    }

    [Fact]
    public void PackTactics_GivesAdvantage_WhenAnAllyIsAdjacentToTheTarget()
    {
        var pc = Kit.Pc("cleric", "human", 1, "pc").At(5, 5);
        var w1 = Kit.Mon("wolf", "w1").At(6, 5); var w2 = Kit.Mon("wolf", "w2").At(4, 5);
        var ctx = Kit.Ctx(1, pc, w1, w2);
        Kit.Fight(ctx, "w1", "w2", "pc");
        ctx.Rng = Kit.D20(2, 3);
        var ev = Atk(Kit.Do(ctx, CombatCommand.MonsterAttack("w1", "pc", "bite")));
        Assert.Contains("Pack Tactics", ev.Data["advantage"]!.AsArray().Select(x => x!.GetValue<string>()));
    }

    // ------------------------------------------------------------ hiding

    [Fact]
    public void Hide_NeedsCover_ThenGrantsAdvantage_AndAttackingReveals()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue", 2, 6);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Simple(CommandType.Hide, "pc", bonus: true)).Ok);   // in plain sight
        ctx.Map.Objects.Add(new MapObject { Id = "wall", Kind = "low_wall", Name = "Low wall", Pos = P(6, 5), Cover = CoverLevel.ThreeQuarters });
        ctx.Rng = Kit.D20(15);
        var r = Kit.Do(ctx, CombatCommand.Simple(CommandType.Hide, "pc", bonus: true));                           // Cunning Action
        Assert.True(r.Events.Last(RuleEvents.HiddenChanged)!.Get<bool>("hidden"));
        Assert.True(Stats.Has(R, pc, "invisible"));
        ctx.Rng = Kit.Dice((20, 2), (20, 14), (6, 1), (6, 1));
        var ev = Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow")));
        Assert.Equal(14, ev.Data["roll"]!["natural"]!.GetValue<int>());
        Assert.DoesNotContain(pc.Effects, e => e.Key == "hidden");
    }

    [Fact]
    public void Hide_FailsBelowDc15()
    {
        var (ctx, pc, _) = Duel("ogre", "cleric", 1, 6);
        ctx.Map.Objects.Add(new MapObject { Id = "wall", Kind = "low_wall", Name = "Low wall", Pos = P(6, 5), Cover = CoverLevel.ThreeQuarters });
        ctx.Rng = Kit.D20(10, 10);
        var r = Kit.Do(ctx, CombatCommand.Simple(CommandType.Hide, "pc"));
        Assert.False(r.Events.Last(RuleEvents.HiddenChanged)!.Get<bool>("hidden"));
    }

    [Fact]
    public void Search_FindsAHiddenEnemy_WhenPerceptionBeatsItsStealth()
    {
        var (ctx, pc, foe) = Duel("goblin_warrior", "cleric", 1, 6);
        Lifecycle.ApplyCondition(ctx, foe, "invisible", "hidden", foe.Id, null, e => e.StealthTotal = 12);
        ctx.Map.Objects.Add(new MapObject { Id = "wall", Kind = "low_wall", Name = "Low wall", Pos = P(10, 5), Cover = CoverLevel.ThreeQuarters });
        ctx.Rng = Kit.D20(15);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Search, ActorId = "pc" });
        Assert.DoesNotContain(foe.Effects, e => e.Key == "hidden");
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Search, ActorId = "pc", Skill = "arcana" }).Ok);
    }

    // ------------------------------------------------------------ grapple & shove

    [Fact]
    public void Grapple_IsResolvedByTheTargetsSave_AndCanBeEscaped()
    {
        var (ctx, pc, foe) = Duel("goblin_warrior", "fighter");
        ctx.Rng = Kit.D20(1);
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "pc", TargetId = "foe", Option = "grapple" });
        var save = r.Events.Last(RuleEvents.SaveRolled)!;
        Assert.Equal(8 + pc.Mod(Ability.Str) + 2, save.Get<int>("dc"));
        Assert.Empty(r.Events.Of(RuleEvents.AttackRolled));
        Assert.True(Stats.Has(R, foe, "grappled"));
        Assert.Equal(0, Stats.Speed(R, foe));
        Kit.Do(ctx, End("pc"));
        Assert.Contains(CombatEngine.GetLegalActions(ctx, "foe"), l => l.Type == CommandType.Escape);
        ctx.Rng = Kit.D20(20);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Escape, ActorId = "foe" });
        Assert.False(Stats.Has(R, foe, "grappled"));
    }

    [Fact]
    public void Grapple_EndsWhenTheGrapplerIsIncapacitated_AndTargetIsDraggedAlong()
    {
        var (ctx, pc, foe) = Duel("goblin_warrior", "fighter");
        ctx.Rng = Kit.D20(1);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "pc", TargetId = "foe", Option = "grapple" });
        Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(4, 5), P(3, 5) }));
        Assert.Equal(P(4, 5), foe.Pos);                         // dragged
        Assert.Equal(10, CombatEngine.MovementLeft(ctx, pc));   // each foot costs one extra
        Lifecycle.ApplyCondition(ctx, pc, "stunned", "t", null);
        Lifecycle.CheckGrapples(ctx);
        Assert.False(Stats.Has(R, foe, "grappled"));
    }

    [Fact]
    public void Shove_KnocksProne_OnAFailedSave_AndSizeLimitsApply()
    {
        var (ctx, pc, foe) = Duel("goblin_warrior", "fighter");
        ctx.Rng = Kit.D20(2);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "pc", TargetId = "foe", Option = "shove_prone" });
        Assert.True(Stats.Has(R, foe, "prone"));
        var (c2, _, giant) = Duel("ogre", "rogue", 1, 1, "halfling");   // Small vs Large: two sizes larger
        Assert.False(CombatEngine.Execute(c2, new CombatCommand { Type = CommandType.Attack, ActorId = "pc", TargetId = "foe", Option = "grapple" }).Ok);
    }

    [Fact]
    public void UnarmedStrike_DealsOnePlusStrength()
    {
        var (ctx, pc, foe) = Duel("ogre", "fighter");
        ctx.Rng = Kit.D20(15);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Attack, ActorId = "pc", TargetId = "foe" });
        Assert.Equal(68 - (1 + pc.Mod(Ability.Str)), foe.Hp);
    }

    // ------------------------------------------------------------ light weapons, masteries

    private static (RulesContext, Creature, Creature) DualWielder(string main, string off, string[] masteries, string? style = null, int level = 1)
    {
        var pc = Kit.Pc("fighter", "human", level, "pc", s =>
        {
            s.Background = "criminal";                          // no Savage Attacker
            s.WeaponMasteries = masteries.Concat(new[] { "longbow", "javelin", "flail" }).Distinct().Take(3).ToList();
            if (style is not null) s.FeatureChoices["fighting_style"] = style;
        }).At(5, 5);
        foreach (var w in new[] { main, off }.Distinct()) pc.AddItem(w, 2);
        pc.Equipped.MainHand = main; pc.Equipped.OffHand = off; pc.Equipped.Shield = null;
        var foe = Kit.Mon("ogre", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, foe);
        Kit.Fight(ctx, "pc", "foe");
        return (ctx, pc, foe);
    }

    [Fact]
    public void LightWeapons_ExtraAttack_IsABonusAction_WithoutAbilityModifier()
    {
        var (ctx, pc, foe) = DualWielder("shortsword", "handaxe", new[] { "greatsword" });
        ctx.Rng = Kit.Dice((20, 15), (6, 4));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        Assert.Equal(68 - 4 - pc.Mod(Ability.Str), foe.Hp);
        int before = foe.Hp;
        ctx.Rng = Kit.Dice((20, 15), (6, 5));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "handaxe"));
        Assert.Equal(before - 5, foe.Hp);                       // no ability modifier
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword")).Ok);
    }

    [Fact]
    public void TwoWeaponFightingStyle_AddsTheModifierToTheExtraAttack()
    {
        var (ctx, pc, foe) = DualWielder("shortsword", "handaxe", new[] { "greatsword" }, "two_weapon_fighting");
        ctx.Rng = Kit.Dice((20, 15), (6, 4));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        int before = foe.Hp;
        ctx.Rng = Kit.Dice((20, 15), (6, 5));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "handaxe"));
        Assert.Equal(before - 5 - pc.Mod(Ability.Str), foe.Hp);
    }

    [Fact]
    public void Nick_MovesTheExtraAttackIntoTheAttackAction_OncePerTurn()
    {
        var (ctx, pc, foe) = DualWielder("shortsword", "scimitar", new[] { "scimitar" });
        ctx.Rng = Kit.Dice((20, 15), (6, 4));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        ctx.Rng = Kit.Dice((20, 15), (6, 4));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "scimitar"));
        Assert.False(ctx.Encounter!.Turn.BonusUsed);            // Nick: no Bonus Action spent
        Assert.True(ctx.Encounter.Turn.NickUsed);
        // It does not add a third attack: the Light extra attack has been made.
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword")).Ok);
    }

    [Fact]
    public void Mastery_Vex_GivesAdvantageOnTheNextAttackAgainstThatTarget()
    {
        var (ctx, pc, foe) = DualWielder("shortsword", "shortsword", new[] { "shortsword" }, null, 5);
        ctx.Rng = Kit.Dice((20, 15), (6, 4));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        Assert.Equal("vex", r.Events.Last(RuleEvents.MasteryApplied)!.Get<string>("mastery"));
        ctx.Rng = Kit.Dice((20, 2), (20, 13), (6, 1));
        Assert.Equal(13, Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"))).Data["roll"]!["natural"]!.GetValue<int>());
    }

    private static (RulesContext, Creature, Creature) Armed(string weapon, string foe = "ogre", int level = 1, string? style = null, string background = "criminal")
    {
        var pc = Kit.Pc("fighter", "human", level, "pc", s =>
        {
            s.Background = background;
            s.WeaponMasteries = new[] { weapon, "longbow", "javelin", "flail" }.Distinct().Take(3).ToList();
            if (style is not null) s.FeatureChoices["fighting_style"] = style;
        }).At(5, 5);
        if (pc.ItemCount(weapon) == 0) pc.AddItem(weapon);
        pc.Equipped.MainHand = weapon; pc.Equipped.OffHand = null; pc.Equipped.Shield = null;
        var m = Kit.Mon(foe, "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, m);
        Kit.Fight(ctx, "pc", "foe");
        return (ctx, pc, m);
    }

    [Fact]
    public void Mastery_Graze_DealsAbilityModifierDamageOnAMiss()
    {
        var (ctx, pc, foe) = Armed("greatsword");
        ctx.Rng = Kit.D20(2);
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "greatsword"));
        Assert.False(Atk(r).Get<bool>("hit"));
        Assert.Equal(68 - pc.Mod(Ability.Str), foe.Hp);
        Assert.Equal("graze", r.Events.Last(RuleEvents.MasteryApplied)!.Get<string>("mastery"));
    }

    [Fact]
    public void Mastery_Push_MovesALargeOrSmallerTargetTenFeet()
    {
        var (ctx, pc, foe) = Armed("warhammer");
        ctx.Rng = Kit.Dice((20, 15), (8, 4));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "warhammer"));
        Assert.Equal(P(8, 5), foe.Pos);
    }

    [Fact]
    public void Mastery_Sap_GivesDisadvantageOnTheTargetsNextAttack()
    {
        var (ctx, pc, foe) = Armed("longsword");
        ctx.Rng = Kit.Dice((20, 15), (10, 4));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longsword"));   // versatile, two hands: 1d10
        Assert.Equal(68 - 4 - pc.Mod(Ability.Str), foe.Hp);
        Kit.Do(ctx, End("pc"));
        ctx.Rng = Kit.D20(19, 3);
        Assert.Equal(3, Atk(Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", "greatclub"))).Data["roll"]!["natural"]!.GetValue<int>());
    }

    [Fact]
    public void Mastery_Slow_ReducesSpeedByTenFeet()
    {
        var (ctx, pc, foe) = Armed("javelin");
        ctx.Rng = Kit.Dice((20, 15), (6, 4));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "javelin"));
        Assert.Equal(30, Stats.Speed(R, foe));                  // Ogre 40 − 10
        Kit.Do(ctx, End("pc")); Kit.Do(ctx, End("foe"));
        Assert.Equal(40, Stats.Speed(R, foe));                  // until the start of the attacker's next turn
    }

    [Fact]
    public void Mastery_Topple_ForcesAConSave_OrProne()
    {
        var (ctx, pc, foe) = Armed("maul");
        ctx.Rng = Kit.Dice((20, 15), (6, 2), (6, 2), (20, 1));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "maul"));
        Assert.Equal(8 + pc.Mod(Ability.Str) + 2, r.Events.Last(RuleEvents.SaveRolled)!.Get<int>("dc"));
        Assert.True(Stats.Has(R, foe, "prone"));
    }

    [Fact]
    public void Mastery_Cleave_HitsASecondAdjacentEnemy_WithoutAbilityModifier()
    {
        var pc = Kit.Pc("fighter", "human", 1, "pc", s => { s.Background = "criminal"; s.WeaponMasteries = new() { "greataxe", "longbow", "flail" }; }).At(5, 5);
        pc.AddItem("greataxe"); pc.Equipped.MainHand = "greataxe";
        var a = Kit.Mon("ogre", "a").At(6, 5); var b = Kit.Mon("ogre", "b").At(6, 6);
        var ctx = Kit.Ctx(1, pc, a, b);
        Kit.Fight(ctx, "pc", "a", "b");
        ctx.Rng = Kit.Dice((20, 15), (12, 7), (20, 15), (12, 5));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "a", "greataxe"));
        Assert.Equal(2, r.Events.Of(RuleEvents.AttackRolled).Count);
        Assert.Equal(68 - 7 - pc.Mod(Ability.Str), a.Hp);
        Assert.Equal(68 - 5, b.Hp);
    }

    [Fact]
    public void Mastery_RequiresHavingChosenTheWeapon()
    {
        var (ctx, pc, foe) = Armed("greatsword");
        pc.WeaponMasteries.Remove("greatsword");
        ctx.Rng = Kit.D20(2);
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "greatsword"));
        Assert.Equal(68, foe.Hp);
    }

    // ------------------------------------------------------------ fighter

    [Fact]
    public void ExtraAttack_TwoAttacksPerAction_ActionSurge_TwoMore()
    {
        var (ctx, pc, foe) = Armed("longsword", "ogre", 5);
        for (int i = 0; i < 2; i++) { ctx.Rng = Kit.D20(2); Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longsword")); }
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "longsword")).Ok);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "action_surge", ActionId = "action_surge" });
        Assert.Equal(0, pc.ResourceLeft("action_surge"));
        for (int i = 0; i < 2; i++) { ctx.Rng = Kit.D20(2); Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longsword")); }
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.AttackWith("pc", "foe", "longsword")).Ok);
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "action_surge", ActionId = "action_surge" }).Ok);
    }

    [Fact]
    public void ActionSurge_CannotGrantASecondMagicAction()
    {
        var pc = Kit.Pc("fighter", "human", 2, "pc", s => s.Background = "acolyte").At(5, 5);   // Magic Initiate: Sacred Flame
        var foe = Kit.Mon("ogre", "foe").At(8, 5);
        var ctx = Kit.Ctx(1, pc, foe);
        Kit.Fight(ctx, "pc", "foe");
        string cantrip = pc.Cantrips.First(c => R.Spell(c).Role == "damage");
        Kit.Do(ctx, CombatCommand.Cast("pc", cantrip, new[] { "foe" }));
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "action_surge", ActionId = "action_surge" });
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.Cast("pc", cantrip, new[] { "foe" })).Ok);
        Kit.Do(ctx, CombatCommand.Simple(CommandType.Dodge, "pc"));                             // any other action is fine
    }

    [Fact]
    public void SecondWind_HealsD10PlusLevel_AsABonusAction()
    {
        var (ctx, pc, _) = Armed("longsword", "ogre", 3);
        pc.Hp = 5;
        ctx.Rng = Kit.Dice((10, 7));
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "second_wind", ActionId = "second_wind" });
        Assert.Equal(5 + 7 + 3, pc.Hp);
        Assert.Equal(1, pc.ResourceLeft("second_wind"));
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.Equal("second_wind", r.Events.Last(RuleEvents.FeatureUsed)!.Get<string>("feature"));
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "second_wind", ActionId = "second_wind" }).Ok);
    }

    [Fact]
    public void TacticalShift_SecondWindGrantsHalfSpeedMovementWithoutOpportunityAttacks()
    {
        var (ctx, pc, _) = Armed("longsword", "ogre", 5);
        pc.Hp = 5;
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "second_wind", ActionId = "second_wind" });
        Assert.Equal(45, CombatEngine.MovementLeft(ctx, pc));
        var r = Kit.Do(ctx, CombatCommand.Move("pc", new[] { P(4, 5), P(3, 5) }));
        Assert.Empty(r.Events.Of(RuleEvents.AttackRolled));
    }

    [Fact]
    public void ImprovedCritical_CritsOnNineteen()
    {
        var (ctx, pc, foe) = Armed("longsword", "ogre", 3);
        ctx.Rng = Kit.Dice((20, 19), (10, 3), (10, 4));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longsword"));
        Assert.True(Atk(r).Get<bool>("crit"));
        Assert.Equal(68 - 7 - pc.Mod(Ability.Str), foe.Hp);
    }

    [Fact]
    public void GreatWeaponFighting_TreatsOnesAndTwosAsThrees()
    {
        var (ctx, pc, foe) = Armed("greatsword", "ogre", 1, "great_weapon_fighting");
        ctx.Rng = Kit.Dice((20, 15), (6, 1), (6, 2));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "greatsword"));
        Assert.Equal(68 - 6 - pc.Mod(Ability.Str), foe.Hp);
    }

    [Fact]
    public void SavageAttacker_RollsWeaponDiceTwice_OncePerTurn()
    {
        var (ctx, pc, foe) = Armed("longsword", "ogre", 5, null, "soldier");
        ctx.Rng = Kit.Dice((20, 15), (10, 2), (10, 9));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longsword"));
        Assert.Equal(68 - 9 - pc.Mod(Ability.Str), foe.Hp);
        int before = foe.Hp;
        ctx.Rng = Kit.Dice((20, 15), (10, 2), (10, 9));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longsword"));
        Assert.Equal(before - 2 - pc.Mod(Ability.Str), foe.Hp);
    }

    [Fact]
    public void Archery_AddsTwoToRangedAttacks_Defense_AddsOneToArmoredAc()
    {
        var archer = Kit.Pc("fighter", "human", 1, "pc", s => { s.EquipmentPackage = "b"; s.FeatureChoices["fighting_style"] = "archery"; s.Background = "criminal"; }).At(5, 5);
        var foe = Kit.Mon("ogre", "foe").At(12, 5);
        var ctx = Kit.Ctx(1, archer, foe);
        Kit.Fight(ctx, "pc", "foe");
        ctx.Rng = Kit.Dice((20, 10), (8, 1));
        Assert.Equal(10 + archer.Mod(Ability.Dex) + 2 + 2, Atk(Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "longbow"))).Get<int>("total"));
        var def = Kit.Pc("fighter");
        Assert.Equal(17, Stats.ArmorClass(R, def));
        def.Equipped.Armor = null;
        Assert.Equal(10 + def.Mod(Ability.Dex), Stats.ArmorClass(R, def));
    }

    // ------------------------------------------------------------ rogue

    [Fact]
    public void SneakAttack_NeedsAdvantageOrAnAdjacentAlly_AndFinesseOrRanged()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue");
        ctx.Rng = Kit.Dice((20, 15), (6, 3));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        Assert.Empty(r.Events.Of(RuleEvents.RiderApplied));     // alone, no advantage

        var rogue = Kit.Pc("rogue", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("cleric", "human", 1, "ally").At(7, 5);
        var ogre = Kit.Mon("ogre", "foe").At(6, 5);
        var c2 = Kit.Ctx(1, rogue, ally, ogre);
        Kit.Fight(c2, "pc", "ally", "foe");
        c2.Rng = Kit.Dice((20, 15), (6, 3), (6, 5));
        var r2 = Kit.Do(c2, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        Assert.Equal("sneak_attack", r2.Events.Last(RuleEvents.RiderApplied)!.Get<string>("feature"));
        Assert.Equal(68 - 3 - rogue.Mod(Ability.Dex) - 5, ogre.Hp);
    }

    [Fact]
    public void SneakAttack_OncePerTurn_ButAgainOnAnOpportunityAttack()
    {
        var rogue = Kit.Pc("rogue", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("cleric", "human", 1, "ally").At(7, 5);
        var ogre = Kit.Mon("ogre", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, rogue, ally, ogre);
        Kit.Fight(ctx, "pc", "ally", "foe");
        rogue.Equipped.OffHand = "dagger";
        ctx.Rng = Kit.Dice((20, 15), (6, 3), (6, 5));
        Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortsword"));
        ctx.Rng = Kit.Dice((20, 15), (4, 3));
        var second = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "dagger"));   // Nick or Bonus Action extra attack
        Assert.Empty(second.Events.Of(RuleEvents.RiderApplied));
        Kit.Do(ctx, End("pc")); Kit.Do(ctx, End("ally"));
        // The ogre walks away on its own turn: the rogue's opportunity attack can Sneak Attack again.
        ctx.Rng = Kit.Dice((20, 15), (6, 3), (6, 5));
        var r = Kit.Do(ctx, CombatCommand.Move("foe", new[] { P(6, 6), P(6, 7), P(6, 8) }));
        Assert.Single(r.Events.Of(RuleEvents.RiderApplied));
    }

    [Fact]
    public void SteadyAim_GivesAdvantage_AndLocksSpeed()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue", 3, 6);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "steady_aim", ActionId = "steady_aim" });
        Assert.Equal(0, CombatEngine.MovementLeft(ctx, pc));
        ctx.Rng = Kit.Dice((20, 2), (20, 12), (6, 1), (6, 1), (6, 1));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "shortbow"));
        Assert.Equal(12, Atk(r).Data["roll"]!["natural"]!.GetValue<int>());
        Assert.Single(r.Events.Of(RuleEvents.RiderApplied));    // advantage enables Sneak Attack
        // Not after moving.
        var (c2, _, _) = Duel("ogre", "rogue", 3, 6);
        Kit.Do(c2, CombatCommand.Move("pc", new[] { P(4, 5) }));
        Assert.False(CombatEngine.Execute(c2, new CombatCommand { Type = CommandType.UseFeature, ActorId = "pc", FeatureId = "steady_aim", ActionId = "steady_aim" }).Ok);
    }

    [Fact]
    public void CunningAction_DashAsBonus_OnlyForThoseWhoHaveIt()
    {
        var (ctx, pc, _) = Duel("ogre", "rogue", 2, 10);
        Kit.Do(ctx, CombatCommand.Simple(CommandType.Dash, "pc", bonus: true));
        Assert.Equal(60, CombatEngine.MovementLeft(ctx, pc));
        Assert.False(ctx.Encounter!.Turn.ActionUsed);
        var (c2, _, _) = Duel("ogre", "cleric", 2, 10);
        Assert.False(CombatEngine.Execute(c2, CombatCommand.Simple(CommandType.Dash, "pc", bonus: true)).Ok);
    }

    [Fact]
    public void UncannyDodge_HalvesTheDamageOfAHit()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue", 5);
        Kit.Do(ctx, End("pc"));
        ctx.Rng = Kit.Dice((20, 18), (8, 5), (8, 4));
        var r = Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", "greatclub"));   // 2d8+4 = 13 → 6
        Assert.Equal("uncanny_dodge", r.Events.Last(RuleEvents.ReactionTaken)!.Get<string>("reaction"));
        Assert.Equal(pc.MaxHp - 6, pc.Hp);
    }

    [Fact]
    public void CunningStrike_Trip_CostsOneSneakDie_AndKnocksProne()
    {
        var rogue = Kit.Pc("rogue", "human", 5, "pc").At(5, 5);
        var ally = Kit.Pc("cleric", "human", 1, "ally").At(7, 5);
        var foe = Kit.Mon("ogre", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, rogue, ally, foe);
        Kit.Fight(ctx, "pc", "ally", "foe");
        ctx.Rng = Kit.Dice((20, 15), (6, 3), (6, 2), (6, 2), (20, 1));
        var cmd = CombatCommand.AttackWith("pc", "foe", "shortsword");
        cmd.CunningStrike = "trip";
        var r = Kit.Do(ctx, cmd);
        Assert.Equal("2d6", r.Events.Last(RuleEvents.RiderApplied)!.Get<string>("dice"));   // 3d6 − 1d6
        Assert.True(Stats.Has(R, foe, "prone"));
    }

    [Fact]
    public void FastHands_UsesAnItemAsABonusAction_AndPotionsAreBonusActionsForEveryone()
    {
        var (ctx, pc, _) = Duel("ogre", "rogue", 3, 6);
        pc.AddItem("potion_of_healing", 2);
        pc.Hp = 3;
        ctx.Rng = Kit.Dice((4, 2), (4, 3));
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Utilize, ActorId = "pc", ItemId = "potion_of_healing" });
        Assert.Equal(3 + 2 + 3 + 2, pc.Hp);
        Assert.True(ctx.Encounter!.Turn.BonusUsed);
        Assert.False(ctx.Encounter.Turn.ActionUsed);
        Assert.Equal(1, pc.ItemCount("potion_of_healing"));
        Assert.Equal("potion_of_healing", r.Events.Last(RuleEvents.ItemUsed)!.Get<string>("item"));
    }

    // ------------------------------------------------------------ monsters

    [Fact]
    public void Multiattack_RunsItsSequence_ThenStops()
    {
        var pc = Kit.Pc("fighter", "human", 5, "pc").At(5, 5);
        var cap = Kit.Mon("bandit_captain", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, cap);
        Kit.Fight(ctx, "foe", "pc");
        var multi = cap.Actions.First(a => a.Kind == MonsterActionKind.Multiattack);
        int total = multi.Sequence.Sum(s => s.Count);
        Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", multi.Id));
        string atk = multi.Sequence[0].Action;
        for (int i = 0; i < total; i++) { ctx.Rng = Kit.D20(2); Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", multi.Sequence.Count > 1 && i >= multi.Sequence[0].Count ? multi.Sequence[1].Action : atk)); }
        Assert.False(CombatEngine.Execute(ctx, CombatCommand.MonsterAttack("foe", "pc", atk)).Ok);
    }

    [Fact]
    public void Recharge_RollsAtTurnStart_AndRestoresOnAHighRoll()
    {
        var pc = Kit.Pc("fighter", "human", 3, "pc").At(5, 5);
        var sp = Kit.Mon("giant_spider", "foe").At(9, 5);
        var ctx = Kit.Ctx(1, pc, sp);
        Kit.Fight(ctx, "foe", "pc");
        ctx.Rng = Kit.D20(1);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.UseAction, ActorId = "foe", ActionId = "web", TargetId = "pc" });
        Assert.True(Stats.Has(R, pc, "restrained"));
        Assert.Equal(0, sp.ResourceLeft("action:web"));
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.UseAction, ActorId = "foe", ActionId = "web", TargetId = "pc" }).Ok);
        Kit.Do(ctx, End("foe"));
        ctx.Rng = Kit.Dice((6, 5));
        var r = Kit.Do(ctx, End("pc"));
        var ev = r.Events.Last(RuleEvents.RechargeRolled)!;
        Assert.True(ev.Get<bool>("recharged"));
        Assert.Equal(1, sp.ResourceLeft("action:web"));
    }

    [Fact]
    public void BloodiedFury_And_Frenzy_GiveAdvantageWhileBloodied()
    {
        var pc = Kit.Pc("cleric", "human", 3, "pc").At(5, 5);
        var boar = Kit.Mon("boar", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, boar);
        Kit.Fight(ctx, "foe", "pc");
        ctx.Rng = Kit.D20(5);
        Assert.Empty(Atk(Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", "gore"))).Data["advantage"]!.AsArray());
        Kit.Do(ctx, End("foe")); Kit.Do(ctx, End("pc"));
        boar.Hp = boar.MaxHp / 2;
        ctx.Rng = Kit.D20(5, 6);
        Assert.Contains("Bloodied", Atk(Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", "gore"))).Data["advantage"]!.AsArray().Select(x => x!.GetValue<string>()));
        var berserker = Kit.Mon("berserker", "b");
        var c2 = Kit.Ctx(1, berserker);
        berserker.Hp = 10;
        Assert.Contains("Bloodied Frenzy", Checks.SavingThrow(c2, berserker, Ability.Wis, 10).AdvantageReasons);
    }

    [Fact]
    public void Ghoul_Claw_ParalysesOnAFailedSave_AndTheSaveRepeatsAtTurnEnd()
    {
        var pc = Kit.Pc("fighter", "human", 3, "pc").At(5, 5);
        var gh = Kit.Mon("ghoul", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, pc, gh);
        Kit.Fight(ctx, "foe", "pc");
        ctx.Rng = Kit.Dice((20, 19), (6, 3), (20, 1));
        Kit.Do(ctx, CombatCommand.MonsterAttack("foe", "pc", "claw"));
        Assert.True(Stats.Has(R, pc, "paralyzed"));
        ctx.Rng = Kit.D20(20);
        var r = Kit.Do(ctx, End("foe"));       // the fighter cannot act: its turn passes, the save repeats at its end
        Assert.False(Stats.Has(R, pc, "paralyzed"));
        Assert.Equal("foe", ctx.Encounter!.ActiveId);
        Assert.Equal(2, ctx.Encounter.Round);
    }

    [Fact]
    public void HitsOnAParalyzedTargetWithinFiveFeet_AreCriticals()
    {
        var (ctx, pc, foe) = Duel("ogre");
        Lifecycle.ApplyCondition(ctx, foe, "paralyzed", "t", null);
        ctx.Rng = Kit.Dice((20, 9), (20, 12), (6, 3), (6, 5));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("pc", "foe", "mace"));
        Assert.True(Atk(r).Get<bool>("crit"));
    }

    // ------------------------------------------------------------ ready, reactions

    [Fact]
    public void ReadiedAttack_TriggersWhenAnEnemyComesIntoReach()
    {
        var (ctx, pc, foe) = Duel("goblin_warrior", "cleric", 1, 4);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Ready, ActorId = "pc", WeaponId = "mace" });
        Kit.Do(ctx, End("pc"));
        ctx.Rng = Kit.Dice((20, 15), (6, 6));
        var r = Kit.Do(ctx, CombatCommand.Move("foe", Line(8, 6, 5)));
        Assert.Equal("readied_attack", r.Events.Last(RuleEvents.ReactionTaken)!.Get<string>("reaction"));
        Assert.Equal(10 - 8, foe.Hp);
        Assert.True(ctx.Encounter!.Find("pc")!.ReactionUsed);
    }

    [Fact]
    public void Shield_IsOfferedToAPlayer_AndTurnsTheHitIntoAMiss()
    {
        var wiz = Kit.Pc("wizard", "human", 1, "pc").At(5, 5);
        wiz.PlayerControlled = true;
        var foe = Kit.Mon("goblin_warrior", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, wiz, foe);
        for (int i = 0; i < 2; i++) ctx.Get(new[] { "foe", "pc" }[i]).InitiativeBonusOverride = 1000 - i * 50;
        CombatEngine.StartEncounter(ctx, new[] { "foe", "pc" });
        int ac = Stats.ArmorClass(R, wiz);
        ctx.Rng = Kit.Dice((20, ac - 4 + 2), (6, 3));           // goblin +4: total = AC + 2 → Shield (+5) would stop it
        var r = CombatEngine.Execute(ctx, CombatCommand.MonsterAttack("foe", "pc", "scimitar"));
        Assert.True(r.Ok && r.AwaitingReaction);
        Assert.Equal("pc", ctx.Encounter!.Pending!.DeciderId);
        Assert.Contains("shield", r.Events.Last(RuleEvents.ReactionOffered)!.Data["options"]!.AsArray().Select(x => x!.GetValue<string>()));
        Assert.False(CombatEngine.Execute(ctx, End("foe")).Ok);                      // the engine waits for the answer
        Assert.Contains(CombatEngine.GetLegalActions(ctx, "pc"), l => l.Option == "shield");
        var r2 = Kit.Do(ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = "pc", Option = "shield" });
        Assert.False(Atk(r2).Get<bool>("hit"));
        Assert.Equal(wiz.MaxHp, wiz.Hp);
        Assert.Equal(ac + 5, Stats.ArmorClass(R, wiz));
        Assert.True(ctx.Encounter.Find("pc")!.ReactionUsed);
    }

    [Fact]
    public void Shield_Declined_TheHitLands()
    {
        var wiz = Kit.Pc("wizard", "human", 1, "pc").At(5, 5);
        wiz.PlayerControlled = true;
        var foe = Kit.Mon("goblin_warrior", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, wiz, foe);
        foe.InitiativeBonusOverride = 1000;
        CombatEngine.StartEncounter(ctx, new[] { "foe", "pc" });
        ctx.Rng = Kit.Dice((20, Stats.ArmorClass(R, wiz) - 4 + 2), (6, 3));
        Assert.True(CombatEngine.Execute(ctx, CombatCommand.MonsterAttack("foe", "pc", "scimitar")).AwaitingReaction);
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = "pc", Option = "decline" });
        Assert.True(Atk(r).Get<bool>("hit"));
        Assert.True(wiz.Hp < wiz.MaxHp);
        Assert.Equal(2, wiz.SlotsLeft(1) + wiz.ResourceLeft("magic_initiate") - 1);   // nothing spent
    }

    // ------------------------------------------------------------ dying in combat, endings

    [Fact]
    public void DyingCharacter_RollsDeathSavesAtTurnStart_AndCanBeStabilizedWithinFiveFeet()
    {
        var pc = Kit.Pc("cleric", "human", 1, "pc").At(5, 5);
        var ally = Kit.Pc("fighter", "human", 1, "ally").At(8, 5);
        var foe = Kit.Mon("goblin_warrior", "foe").At(20, 20);
        var ctx = Kit.Ctx(1, pc, ally, foe);
        Kit.Fight(ctx, "ally", "pc", "foe");
        Health.ApplyDamage(ctx, pc, new[] { new DamagePacket(pc.MaxHp, "slashing") });
        Assert.False(CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Stabilize, ActorId = "ally", TargetId = "pc" }).Ok);   // 15 ft away (errata: within 5 ft)
        ctx.Rng = Kit.D20(12);
        var r = Kit.Do(ctx, End("ally"));
        Assert.NotNull(r.Events.Last(RuleEvents.DeathSaveRolled));
        Assert.Equal(1, pc.DeathSaves.Successes);
        Assert.Equal("foe", ctx.Encounter!.ActiveId);           // the dying cleric's turn passed by itself
        Kit.Do(ctx, End("foe"));
        Kit.Do(ctx, CombatCommand.Move("ally", Line(7, 6, 5)));
        ctx.Rng = Kit.D20(15);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Stabilize, ActorId = "ally", TargetId = "pc" });
        Assert.True(pc.Stable);
    }

    [Fact]
    public void Victory_EndsTheEncounter_AndSplitsXp()
    {
        var a = Kit.Pc("cleric", "human", 1, "a").At(5, 5); var b = Kit.Pc("fighter", "human", 1, "b").At(5, 6);
        var foe = Kit.Mon("goblin_warrior", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, a, b, foe);
        Kit.Fight(ctx, "a", "b", "foe");
        foe.Hp = 1;
        ctx.Rng = Kit.Dice((20, 19), (6, 3));
        var r = Kit.Do(ctx, CombatCommand.AttackWith("a", "foe", "mace"));
        Assert.True(r.EncounterOver);
        Assert.Equal("victory", ctx.Encounter!.Outcome);
        var ev = r.Events.Last(RuleEvents.CombatEnded)!;
        Assert.Equal(50, ev.Get<int>("xp_total"));
        Assert.Equal(25, ev.Get<int>("xp_each"));
        Assert.Equal((25, 25), (a.Xp, b.Xp));
        Assert.Equal(2, r.Events.Of(RuleEvents.XpAwarded).Count);
    }

    [Fact]
    public void Defeat_WhenThePartyIsDown_Flee_And_Surrender_EndFights()
    {
        var (ctx, pc, foe) = Duel();
        Kit.Do(ctx, End("pc"));
        Health.ApplyDamage(ctx, pc, new[] { new DamagePacket(pc.MaxHp, "slashing") });
        var r = Kit.Do(ctx, End("foe"));
        Assert.Equal("defeat", ctx.Encounter!.Outcome);
        Assert.Equal(0, pc.Xp);

        var (c2, _, _) = Duel();
        Kit.Do(c2, End("pc"));
        var s = Kit.Do(c2, new CombatCommand { Type = CommandType.Surrender, ActorId = "foe" });
        Assert.Equal("victory", c2.Encounter!.Outcome);
        Assert.Equal(50, c2.Get("pc").Xp);                      // a surrendered enemy is a defeated enemy

        var (c3, _, g3) = Duel(gap: 3);
        Kit.Do(c3, End("pc"));
        Assert.False(CombatEngine.Execute(c3, new CombatCommand { Type = CommandType.Flee, ActorId = "foe" }).Ok);   // in plain sight, mid-map
        g3.Pos = P(29, 5);
        Kit.Do(c3, new CombatCommand { Type = CommandType.Flee, ActorId = "foe" });
        Assert.True(c3.Encounter!.Over);
        Assert.Equal(0, c3.Get("pc").Xp);                       // it got away
    }

    [Fact]
    public void Reinforcements_CanJoinARunningEncounter()
    {
        var (ctx, pc, foe) = Duel(gap: 6);
        var late = Kit.Mon("wolf", "late").At(20, 20);
        ctx.Add(late);
        CombatEngine.Join(ctx, "late");
        Assert.Equal(3, ctx.Encounter!.Combatants.Count);
        Assert.Equal("pc", ctx.Encounter.ActiveId);
        foe.Hp = 0; foe.Dead = true;
        Kit.Do(ctx, End("pc"));
        Assert.False(ctx.Encounter.Over);                       // the wolf still fights
        Assert.Equal("late", ctx.Encounter.ActiveId);
    }

    // ------------------------------------------------------------ legal actions, improvised

    [Fact]
    public void LegalActions_ListWhatTheActiveCreatureCanDo()
    {
        var (ctx, pc, foe) = Duel("ogre", "cleric", 3);
        var legal = CombatEngine.GetLegalActions(ctx, "pc");
        Assert.Contains(legal, l => l.Type == CommandType.Attack && l.WeaponId == "mace" && l.TargetIds.Contains("foe"));
        Assert.Contains(legal, l => l.Type == CommandType.Magic && l.SpellId == "sacred_flame" && l.TargetIds.Contains("foe"));
        Assert.Contains(legal, l => l.Type == CommandType.Magic && l.SpellId == "cure_wounds" && l.SlotLevels.SequenceEqual(new[] { 1, 2 }));
        Assert.Contains(legal, l => l.Type == CommandType.UseFeature && l.ActionId == "turn_undead");
        Assert.Contains(legal, l => l.Type == CommandType.Move && l.MovementFt == 30);
        Assert.Contains(legal, l => l.Type == CommandType.EndTurn);
        foreach (var t in new[] { CommandType.Dash, CommandType.Dodge, CommandType.Disengage, CommandType.Help, CommandType.Search, CommandType.Ready, CommandType.Improvised })
            Assert.Contains(legal, l => l.Type == t);
        // Every listed single-target attack really executes.
        var atk = legal.First(l => l.Type == CommandType.Attack && l.WeaponId == "mace");
        Kit.Do(ctx, atk.ToCommand("pc", "foe"));
        var after = CombatEngine.GetLegalActions(ctx, "pc");
        Assert.DoesNotContain(after, l => l.Type == CommandType.Attack && l.Cost == "action");
        Assert.DoesNotContain(after, l => l.Type == CommandType.Dash && !l.Bonus);
        Assert.Contains(after, l => l.Type == CommandType.Magic && l.SpellId == "healing_word");   // bonus action still open
    }

    [Fact]
    public void ImprovisedAction_RunsACheckThenDeclaredEffects()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue");
        var cmd = new CombatCommand
        {
            Type = CommandType.Improvised, ActorId = "pc", Cost = "action", Label = "kick the brazier over", TargetIds = { "foe" },
            Check = new ImprovisedCheck { Ability = Ability.Dex, Skill = "acrobatics", Dc = 12 }, Dc = 13,
            Effects =
            {
                new Effect { Type = EffectType.Damage, Dice = "2d6", DamageType = "fire", Save = new SaveSpec { Ability = Ability.Dex, OnSuccess = SaveSuccess.Half } },
                new Effect { Type = EffectType.Condition, Condition = "prone", Save = new SaveSpec { Ability = Ability.Dex } },
            },
        };
        ctx.Rng = Kit.Dice((20, 15), (20, 2), (6, 4), (6, 4), (20, 2));
        var r = Kit.Do(ctx, cmd);
        Assert.True(r.Events.Last(RuleEvents.ImprovisedResolved)!.Get<bool>("check_success"));
        Assert.Equal(60, foe.Hp);
        Assert.True(Stats.Has(R, foe, "prone"));
        Assert.True(ctx.Encounter!.Turn.ActionUsed);
    }

    [Fact]
    public void ImprovisedAction_FailedCheck_DoesNothing_AndBadEffectsAreRejected()
    {
        var (ctx, pc, foe) = Duel("ogre", "rogue");
        var bad = new CombatCommand { Type = CommandType.Improvised, ActorId = "pc", TargetIds = { "foe" }, Effects = { new Effect { Type = EffectType.Damage, Dice = "2x6", DamageType = "fire" } } };
        Assert.False(CombatEngine.Execute(ctx, bad).Ok);
        bad.Effects[0] = new Effect { Type = EffectType.Condition, Condition = "sparkly" };
        Assert.False(CombatEngine.Execute(ctx, bad).Ok);
        bad.Effects[0] = new Effect { Type = EffectType.Damage, Dice = "2d6", DamageType = "fire" };
        bad.TargetIds[0] = "nobody";
        Assert.False(CombatEngine.Execute(ctx, bad).Ok);
        Assert.False(ctx.Encounter!.Turn.ActionUsed);

        var cmd = new CombatCommand
        {
            Type = CommandType.Improvised, ActorId = "pc", Cost = "bonus", TargetIds = { "foe" }, Check = new ImprovisedCheck { Ability = Ability.Str, Dc = 25 },
            Effects = { new Effect { Type = EffectType.Damage, Dice = "2d6", DamageType = "fire" } },
        };
        ctx.Rng = Kit.D20(5);
        Kit.Do(ctx, cmd);
        Assert.Equal(68, foe.Hp);
        Assert.True(ctx.Encounter.Turn.BonusUsed);
    }

    [Fact]
    public void Influence_InCombat_UsesTheAction()
    {
        var (ctx, pc, foe) = Duel("bandit", "rogue");
        ctx.Rng = Kit.D20(19, 19);
        var r = Kit.Do(ctx, new CombatCommand { Type = CommandType.Influence, ActorId = "pc", TargetId = "foe", Skill = "intimidation", Option = "hesitant" });
        var ev = r.Events.Last(RuleEvents.InfluenceResolved)!;
        Assert.Equal(15, ev.Get<int>("dc"));
        Assert.Equal("hostile", ev.Get<string>("attitude"));
        Assert.True(ctx.Encounter!.Turn.ActionUsed);
    }

    [Fact]
    public void Equip_SwapsWeapons_ShieldTakesTheAction()
    {
        var (ctx, pc, _) = Duel("ogre", "cleric", 1, 6);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Equip, ActorId = "pc", Option = "main_hand", ItemId = null });
        Assert.Null(pc.Equipped.MainHand);
        Assert.False(ctx.Encounter!.Turn.ActionUsed);
        int ac = Stats.ArmorClass(R, pc);
        Kit.Do(ctx, new CombatCommand { Type = CommandType.Equip, ActorId = "pc", Option = "shield", ItemId = null });
        Assert.Equal(ac - 2, Stats.ArmorClass(R, pc));
        Assert.True(ctx.Encounter.Turn.ActionUsed);
    }
}
