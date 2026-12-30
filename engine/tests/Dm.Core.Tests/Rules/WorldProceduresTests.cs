using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Ai;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Rests, exploration, social interaction, items, the AI's tactics and save/restore.</summary>
public class WorldProceduresTests
{
    private static Rulepack R => Kit.Rules;
    private static GridPos P(int x, int y) => new(x, y);

    // ------------------------------------------------------------ rests

    [Fact]
    public void ShortRest_SpendsHitDice_AndRestoresShortRestResources()
    {
        var f = Kit.Pc("fighter", "human", 5, "f");
        var ctx = Kit.Ctx(1, f);
        f.Hp = 10;
        f.Resources["second_wind"].Current = 0;
        f.Resources["action_surge"].Current = 0;
        ctx.Rng = Kit.Dice((10, 6), (10, 4));
        var res = Resting.ShortRest(ctx, new[] { f }, new Dictionary<string, RestChoices> { ["f"] = new() { HitDice = 2 } });
        Assert.True(res.Ok);
        Assert.Equal(10 + 6 + 4 + 2 * f.Mod(Ability.Con), f.Hp);
        Assert.Equal(3, f.ResourceLeft("hit_dice"));
        Assert.Equal(1, f.ResourceLeft("second_wind"));      // one use back on a Short Rest
        Assert.Equal(1, f.ResourceLeft("action_surge"));
        Assert.Equal(60, ctx.WorldMinutes);
        Assert.Equal("short", ctx.Events.Last(RuleEvents.RestFinished)!.Get<string>("kind"));
        Assert.Equal(2, ctx.Events.Last(RuleEvents.HitDiceSpent)!.Data["dice"]!.AsArray().Count);
    }

    [Fact]
    public void ShortRest_ClericRegainsOneChannelDivinity_WizardUsesArcaneRecovery()
    {
        var c = Kit.Pc("cleric", "human", 3, "c"); var w = Kit.Pc("wizard", "human", 3, "w");
        var ctx = Kit.Ctx(1, c, w);
        c.Resources["channel_divinity"].Current = 0;
        w.Resources["spell_slot_2"].Current = 0;
        int l1 = c.SlotsLeft(1); c.Resources["spell_slot_1"].Current = 0;
        Resting.ShortRest(ctx, new[] { c, w });
        Assert.Equal(1, c.ResourceLeft("channel_divinity"));
        Assert.Equal(0, c.SlotsLeft(1));                      // spell slots need a Long Rest
        Assert.Equal(1, w.SlotsLeft(2));                      // Arcane Recovery: level 3 → 2 slot levels
        Assert.Equal(0, w.ResourceLeft("arcane_recovery"));
        Assert.True(l1 > 0);
    }

    [Fact]
    public void LongRest_RestoresEverything_AllHitDice_AndReducesExhaustion()
    {
        var c = Kit.Pc("cleric", "human", 5, "c");
        var ctx = Kit.Ctx(1, c);
        c.Hp = 3; c.Exhaustion = 2; c.TempHp = 4;
        foreach (var r in c.Resources.Values) r.Current = 0;
        var res = Resting.LongRest(ctx, new[] { c });
        Assert.True(res.Ok);
        Assert.Equal(c.MaxHp, c.Hp);
        Assert.Equal(1, c.Exhaustion);
        Assert.Equal(5, c.ResourceLeft("hit_dice"));          // 2024: all Hit Dice return
        Assert.Equal((4, 3, 2), (c.SlotsLeft(1), c.SlotsLeft(2), c.SlotsLeft(3)));
        Assert.Equal(2, c.ResourceLeft("channel_divinity"));
        Assert.Equal(480, ctx.WorldMinutes);
        Assert.True(c.HeroicInspiration);                     // Human: Resourceful
    }

    [Fact]
    public void LongRest_NeedsOneHitPoint_AndSixteenHoursBetweenRests()
    {
        var f = Kit.Pc("fighter", "human", 1, "f");
        var ctx = Kit.Ctx(1, f);
        Assert.True(Resting.LongRest(ctx, new[] { f }).Ok);
        var again = Resting.LongRest(ctx, new[] { f });
        Assert.False(again.Ok);
        Assert.Contains("16 hours", again.Error);
        Lifecycle.AdvanceTime(ctx, 16 * 60);
        f.Hp = 0;
        Assert.False(Resting.LongRest(ctx, new[] { f }).Ok);
        f.Hp = 1;
        Assert.True(Resting.LongRest(ctx, new[] { f }).Ok);
    }

    [Fact]
    public void LongRest_EndsTimedEffects_AndAllowsRepreparingSpells()
    {
        var c = Kit.Pc("cleric", "human", 3, "c");
        var ctx = Kit.Ctx(1, c);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "c", SpellId = "aid", TargetIds = { "c" } }));
        Assert.Equal(c.MaxHp + 5, Stats.MaxHp(R, c));
        var want = new List<string> { "guiding_bolt", "detect_magic" };
        Resting.LongRest(ctx, new[] { c }, new Dictionary<string, RestChoices> { ["c"] = new() { PreparedSpells = want } });
        Assert.Equal(c.MaxHp, Stats.MaxHp(R, c));             // Aid lasts 8 hours
        Assert.Equal(c.MaxHp, c.Hp);
        Assert.Equal(want, c.PreparedSpells);
        Assert.NotEmpty(Resting.Prepare(R, c, new List<string> { "fireball" }));
        Assert.Equal(want, c.PreparedSpells);
    }

    [Fact]
    public void Resting_IsRefusedDuringCombat()
    {
        var f = Kit.Pc("fighter", "human", 1, "f"); var g = Kit.Mon("goblin_warrior", "g").At(5, 5);
        var ctx = Kit.Ctx(1, f, g);
        Kit.Fight(ctx, "f", "g");
        Assert.False(Resting.ShortRest(ctx, new[] { f }).Ok);
    }

    // ------------------------------------------------------------ exploration

    [Fact]
    public void GroupCheck_SucceedsWhenAtLeastHalfSucceed()
    {
        var a = Kit.Mon("commoner", "a"); var b = Kit.Mon("commoner", "b"); var c = Kit.Mon("commoner", "c"); var d = Kit.Mon("commoner", "d");
        var ctx = Kit.Ctx(1, a, b, c, d);
        ctx.Rng = Kit.D20(15, 3, 12, 2);
        var half = Exploration.GroupCheck(ctx, new[] { a, b, c, d }, "stealth", 10);
        Assert.True(half.Success);
        Assert.Equal((2, 2), (half.Successes, half.Failures));
        ctx.Rng = Kit.D20(15, 3, 4, 2);
        Assert.False(Exploration.GroupCheck(ctx, new[] { a, b, c, d }, "stealth", 10).Success);
    }

    [Fact]
    public void PassivePerception_VersusStealth()
    {
        var rogue = Kit.Pc("rogue", "halfling", 1, "r");
        var guard = Kit.Mon("guard", "g");
        var ctx = Kit.Ctx(1, rogue, guard);
        int passive = Stats.PassivePerception(R, guard);
        Assert.Single(Exploration.Noticers(ctx, passive, new[] { guard }));        // ties go to the observer
        Assert.Empty(Exploration.Noticers(ctx, passive + 1, new[] { guard }));
        Lifecycle.ApplyCondition(ctx, guard, "unconscious", "asleep", null);
        Assert.Empty(Exploration.Noticers(ctx, 1, new[] { guard }));
        ctx.Rng = Kit.D20(1, 1);
        Lifecycle.RemoveCondition(ctx, guard, "unconscious", "removed");
        var seen = Exploration.SneakPast(ctx, new[] { rogue }, new[] { guard }, "slow");
        Assert.Equal(seen.ContainsKey("r"), ctx.Events.Last(RuleEvents.CheckRolled)!.Get<int>("total") <= passive);
    }

    [Theory]
    [InlineData("fast", 60, 4.0)]
    [InlineData("normal", 60, 3.0)]
    [InlineData("slow", 120, 4.0)]
    public void TravelPace_Golden(string pace, int minutes, double miles)
    {
        var ctx = Kit.Ctx(1);
        var t = Exploration.Travel(ctx, pace, minutes);        // SRD 5.2.1 "Travel Pace": 4 / 3 / 2 miles per hour
        Assert.Equal(miles, t.Miles, 3);
        Assert.Equal(minutes, ctx.WorldMinutes);
        Assert.Equal(60, Exploration.TravelMinutes(R, "normal", 3));
    }

    [Fact]
    public void AdvanceTime_ExpiresMinuteDurations()
    {
        var c = Kit.Pc("cleric", "human", 1, "c");
        var ctx = Kit.Ctx(1, c);
        Assert.Empty(Spellcasting.Cast(ctx, new CastRequest { CasterId = "c", SpellId = "shield_of_faith", TargetIds = { "c" } }));   // 10 minutes
        Lifecycle.AdvanceTime(ctx, 9);
        Assert.Contains(c.Effects, e => e.Key == "shield_of_faith");
        Lifecycle.AdvanceTime(ctx, 1);
        Assert.DoesNotContain(c.Effects, e => e.Key == "shield_of_faith");
        Assert.Null(c.Concentration);
    }

    // ------------------------------------------------------------ social

    [Theory]
    [InlineData("willing", true, false)]
    [InlineData("unwilling", false, false)]
    [InlineData("hesitant", true, true)]
    public void Influence_WillingAndUnwillingNeedNoRoll(string stance, bool complies, bool rolled)
    {
        var bard = Kit.Pc("rogue", "human", 1, "r"); var guard = Kit.Mon("guard", "g");
        var ctx = Kit.Ctx(1, bard, guard);
        ctx.Rng = Kit.D20(20, 20);
        var res = Social.Influence(ctx, bard, guard, "persuasion", stance);
        Assert.Equal(complies, res.Complies);
        Assert.Equal(rolled, res.Check is not null);
        Assert.Equal(stance, ctx.Events.Last(RuleEvents.InfluenceResolved)!.Get<string>("stance"));
    }

    [Fact]
    public void Influence_DcIsFifteenOrIntelligence_AttitudeGivesAdvantageOrDisadvantage()
    {
        var pc = Kit.Pc("rogue", "human", 1, "r"); var guard = Kit.Mon("guard", "g");
        var ctx = Kit.Ctx(1, pc, guard);
        Assert.Equal(15, Social.InfluenceDc(guard));
        guard.Abilities.Int = 18;
        Assert.Equal(18, Social.InfluenceDc(guard));
        guard.Attitude = Attitude.Friendly;
        ctx.Rng = Kit.D20(3, 17);
        Assert.Equal(17, Social.Influence(ctx, pc, guard, "persuasion", "hesitant").Check!.Natural);
        guard.Attitude = Attitude.Hostile;
        ctx.Rng = Kit.D20(3, 17);
        Assert.Equal(3, Social.Influence(ctx, pc, guard, "persuasion", "hesitant").Check!.Natural);
        Assert.Equal(Attitude.Hostile, guard.Attitude);        // the engine reports; the DM decides what changes
        Assert.Throws<ArgumentException>(() => Social.Influence(ctx, pc, guard, "arcana", "hesitant"));
    }

    // ------------------------------------------------------------ items

    [Fact]
    public void Items_PotionOutsideCombat_HealersKitStabilises_AmmunitionHalfRecovered()
    {
        var f = Kit.Pc("fighter", "human", 1, "f"); var ally = Kit.Pc("rogue", "human", 1, "a");
        var ctx = Kit.Ctx(1, f, ally);
        f.AddItem("potion_of_healing"); f.Hp = 1;
        ctx.Rng = Kit.Dice((4, 4), (4, 4));
        Assert.Null(Items.Use(ctx, f, "potion_of_healing"));
        Assert.Equal(11, f.Hp);
        Assert.NotNull(Items.Use(ctx, f, "potion_of_healing"));   // none left
        Assert.NotNull(Items.Use(ctx, f, "healers_kit", ally));   // not dying
        Health.ApplyDamage(ctx, ally, new[] { new DamagePacket(ally.MaxHp, "cold") });
        Assert.Null(Items.Use(ctx, f, "healers_kit", ally));
        Assert.True(ally.Stable);
        int arrows = ally.ItemCount("arrow");
        Assert.Equal(3, Items.RecoverAmmunition(ally, "arrow", 7));
        Assert.Equal(arrows + 3, ally.ItemCount("arrow"));
    }

    // ------------------------------------------------------------ AI tactics

    private static (RulesContext, Creature, Creature) AiDuel(string monster, Action<Creature>? tweak = null, int gap = 3)
    {
        var pc = Kit.Pc("fighter", "human", 3, "pc").At(10, 10);
        var m = Kit.Mon(monster, "m").At(10 + gap, 10);
        tweak?.Invoke(m);
        var ctx = Kit.Ctx(7, pc, m);
        Kit.Fight(ctx, "m", "pc");
        return (ctx, pc, m);
    }

    [Fact]
    public void Ai_Aggressive_ClosesAndAttacks()
    {
        var (ctx, pc, m) = AiDuel("ogre");
        var ev = TacticalAi.TakeTurn(ctx, "m");
        Assert.True(m.Pos.DistanceTo(pc.Pos) <= 1);
        Assert.NotNull(ev.Last(RuleEvents.AttackRolled));
        Assert.Equal("pc", ctx.Encounter!.ActiveId);
    }

    [Fact]
    public void Ai_FleeWhenBloodied_RunsInsteadOfFighting()
    {
        var (ctx, pc, m) = AiDuel("goblin_warrior", g => { g.Tactics.Mode = "flee_when_bloodied"; g.Hp = 4; }, 1);
        int before = m.Pos.DistanceTo(pc.Pos);
        var ev = TacticalAi.TakeTurn(ctx, "m");
        Assert.DoesNotContain(ev, e => e.Type == RuleEvents.AttackRolled && e.ActorId == "m");
        Assert.True(m.Pos.DistanceTo(pc.Pos) > before || ctx.Encounter!.Find("m")!.Fled);
        Assert.Contains(ev, e => e.Type == RuleEvents.ActionUsed && e.Get<string>("action") == "disengage");   // Nimble Escape
    }

    [Fact]
    public void Ai_FleeBelowHpPct_LeavesTheFightAtTheMapEdge()
    {
        var (ctx, pc, m) = AiDuel("bandit", g => { g.Tactics.FleeBelowHpPct = 50; g.Hp = 3; g.Pos = P(29, 10); }, 0);
        pc.Pos = P(20, 10);
        var ev = TacticalAi.TakeTurn(ctx, "m");
        Assert.True(ctx.Encounter!.Find("m")!.Fled);
        Assert.True(ctx.Encounter.Over);
    }

    [Fact]
    public void Ai_Capture_KnocksOutInsteadOfKilling()
    {
        var pc = Kit.Pc("fighter", "human", 3, "pc").At(10, 10);
        var m = Kit.Mon("bandit", "m").At(11, 10);
        m.Hp = 1;
        var ctx = Kit.Ctx(3, pc, m);
        Kit.Fight(ctx, "pc", "m");
        ctx.Encounter!.Find("pc")!.Tactics = "capture";
        for (int i = 0; i < 6 && !Stats.Has(R, m, "unconscious") && !m.Dead; i++)
        {
            TacticalAi.TakeTurn(ctx, "pc");
            if (!ctx.Encounter.Over && ctx.Encounter.ActiveId == "m") Kit.Do(ctx, CombatCommand.EndTurn("m"));
        }
        Assert.False(m.Dead);
        Assert.Equal(1, m.Hp);
        Assert.True(Stats.Has(R, m, "unconscious"));
    }

    [Fact]
    public void Ai_Capture_TurnsToWhoeverStillStands_AndTheFightEndsWhenNobodyDoes()
    {
        var down = Kit.Pc("fighter", "human", 1, "a").At(10, 10);
        var up = Kit.Pc("fighter", "human", 1, "b").At(12, 10);
        var m = Kit.Mon("guard", "m").At(11, 10);
        var ctx = Kit.Ctx(5, down, up, m);
        Kit.Fight(ctx, "m", "a", "b");
        ctx.Encounter!.Find("m")!.Tactics = "capture";
        Health.ApplyDamage(ctx, down, new[] { new DamagePacket(99, "bludgeoning") }, new DamageOptions { SourceId = "m", KnockOut = true });
        Assert.True(down.KnockedOut && down.IsDown && down.Hp == 1);
        var ev = TacticalAi.TakeTurn(ctx, "m");
        Assert.Equal("b", ev.Last(RuleEvents.AttackRolled)!.TargetId);
        Assert.False(ctx.Encounter.Over);
        Health.ApplyDamage(ctx, up, new[] { new DamagePacket(99, "bludgeoning") }, new DamageOptions { SourceId = "m", KnockOut = true });
        Assert.True(CombatEngine.CheckEnd(ctx));
        Assert.Equal("defeat", ctx.Encounter.Outcome);
        Lifecycle.AdvanceTime(ctx, 60);
        Assert.False(up.IsDown);
        Assert.False(Stats.Has(R, up, "unconscious"));
    }

    [Fact]
    public void Ai_SpearThrower_ClosesInAfterThrowing()
    {
        var (ctx, pc, m) = AiDuel("guard", null, 10);   // 50 ft: too far to reach this turn, near enough to throw
        int before = m.Pos.DistanceTo(pc.Pos);
        var ev = TacticalAi.TakeTurn(ctx, "m");
        Assert.NotNull(ev.Last(RuleEvents.AttackRolled));
        Assert.True(m.Pos.DistanceTo(pc.Pos) <= before - 5, $"{before} to {m.Pos.DistanceTo(pc.Pos)}");
    }

    [Fact]
    public void Ai_Defensive_HoldsPosition_AndDodgesWhenNothingIsInReach()
    {
        var (ctx, pc, m) = AiDuel("guard", g => g.Tactics.Mode = "defensive", 6);
        m.Actions.RemoveAll(a => a.Attack is { Kind: Dm.Core.Rules.Effects.AttackKind.RangedWeapon });
        m.Actions.RemoveAll(a => a.Id.EndsWith("_thrown"));
        var start = m.Pos;
        var ev = TacticalAi.TakeTurn(ctx, "m");
        Assert.Equal(start, m.Pos);
        Assert.Contains(m.Effects, e => e.Key == "dodge");
    }

    [Fact]
    public void Ai_Protect_ReturnsToItsWard()
    {
        var ward = Kit.Mon("noble", "ward").At(5, 5);
        var guard = Kit.Mon("guard", "m").At(9, 5);
        var pc = Kit.Pc("fighter", "human", 1, "pc").At(25, 25);
        var ctx = Kit.Ctx(1, ward, guard, pc);
        Kit.Fight(ctx, "m", "ward", "pc");
        guard.Tactics.Mode = "protect:ward";
        guard.Actions.Clear();                                   // nothing to do but return
        guard.Inventory.Clear(); guard.Equipped.MainHand = null;
        TacticalAi.TakeTurn(ctx, "m");
        Assert.True(guard.Pos.DistanceTo(ward.Pos) <= 4);
    }

    [Fact]
    public void Ai_HealsADyingAlly_BeforeAttacking()
    {
        var cleric = Kit.Pc("cleric", "human", 3, "c").At(5, 5);
        var ally = Kit.Pc("fighter", "human", 3, "a").At(7, 5);
        var foe = Kit.Mon("ogre", "foe").At(8, 5);
        var ctx = Kit.Ctx(2, cleric, ally, foe);
        Kit.Fight(ctx, "c", "a", "foe");
        Health.ApplyDamage(ctx, ally, new[] { new DamagePacket(ally.MaxHp, "cold") });
        var ev = TacticalAi.TakeTurn(ctx, "c");
        Assert.True(ally.Hp > 0);
        Assert.Contains(ev, e => e.Type == RuleEvents.HealApplied && e.TargetId == "a");
    }

    [Fact]
    public void Ai_WizardPrefersFireball_WhenEnemiesCluster()
    {
        var wiz = Kit.Pc("wizard", "human", 5, "w").At(3, 10);
        var foes = Enumerable.Range(0, 4).Select(i => Kit.Mon("hobgoblin_warrior", "h" + i).At(14 + i % 2, 10 + i / 2)).ToArray();
        var ctx = Kit.Ctx(2, new[] { wiz }.Concat(foes).ToArray());
        Kit.Fight(ctx, new[] { "w" }.Concat(foes.Select(f => f.Id)).ToArray());
        var ev = TacticalAi.TakeTurn(ctx, "w");
        Assert.Equal("fireball", ev.Last(RuleEvents.SpellCast)!.Get<string>("spell"));
    }

    [Fact]
    public void Ai_goes_round_a_fire_to_reach_its_target()
    {
        var me = Kit.Mon("hobgoblin_warrior", "m").At(8, 10);
        var foe = Kit.Pc("fighter", "human", 1, "f").At(12, 10);
        var ctx = Kit.Ctx(2, me, foe);
        ctx.Map.Objects.Add(new Dm.Core.World.MapObject { Id = "obj:fire", Kind = "campfire", Pos = P(10, 10) });
        var way = Dm.Core.Rules.Ai.Pathfinder.Toward(ctx, me, p => p.DistanceTo(foe.Pos) <= 1, 30);
        Assert.Equal(3, way.Count);
        Assert.DoesNotContain(P(10, 10), way);
        Assert.False(Dm.Core.Rules.Ai.Pathfinder.Flood(ctx, me, 30).Cost.ContainsKey(P(10, 10)));
    }

    [Fact]
    public void Ai_Decide_IsDeterministic_AndNeverRollsDice()
    {
        var (ctx, _, _) = AiDuel("goblin_boss");
        long draws = ctx.Rng.Draws;
        var a = Json.Serialize(TacticalAi.Decide(ctx, "m"));
        var b = Json.Serialize(TacticalAi.Decide(ctx, "m"));
        Assert.Equal(a, b);
        Assert.Equal(draws, ctx.Rng.Draws);
    }

    [Fact]
    public void Pathfinder_RoutesAroundWalls()
    {
        var pc = Kit.Pc("fighter", "human", 1, "pc").At(5, 5);
        var ctx = Kit.Ctx(1, pc);
        for (int y = 0; y < 30; y++) if (y != 12) ctx.Map.At(P(8, y)).Kind = Dm.Core.World.TileKind.Void;
        var flood = Pathfinder.Flood(ctx, pc, 30);
        Assert.DoesNotContain(P(9, 5), flood.Cost.Keys);          // straight through the wall is impossible within 30 ft
        var path = Pathfinder.Toward(ctx, pc, p => p == P(10, 5), 30);
        Assert.Equal(6, path.Count);
        Assert.All(path, p => Assert.True(ctx.Map.IsWalkable(p)));
        var full = Pathfinder.Toward(ctx, pc, p => p == P(10, 5), 1000);
        Assert.Contains(P(8, 12), full);
        Assert.Equal(P(10, 5), full[^1]);
    }

    // ------------------------------------------------------------ save / restore

    private sealed class Snapshot
    {
        public Dictionary<string, Creature> Creatures { get; set; } = new();
        public Encounter? Encounter { get; set; }
        public Rng Rng { get; set; } = new();
        public long WorldMinutes { get; set; }
        public long NextSeq { get; set; }
        public Dm.Core.World.LocationMap? Map { get; set; }
    }

    private static string Save(RulesContext ctx) => Json.Serialize(new Snapshot
    {
        Creatures = ctx.Creatures.ToDictionary(k => k.Key, v => v.Value), Encounter = ctx.Encounter, Rng = ctx.Rng, WorldMinutes = ctx.WorldMinutes, NextSeq = ctx.NextSeq,
    });

    private static RulesContext Load(string json, RulesContext template)
    {
        var s = Json.Deserialize<Snapshot>(json);
        return new RulesContext(R, s.Creatures, template.Map, s.Rng) { Encounter = s.Encounter, WorldMinutes = s.WorldMinutes, NextSeq = s.NextSeq };
    }

    [Fact]
    public void MidCombat_SaveAndRestore_ContinuesIdentically()
    {
        var (live, enc) = SimulationTests.Setup(77, 3, new[] { "goblin_boss", "goblin_warrior", "cultist_fanatic", "wolf", "skeleton" });
        // Play 7 turns, snapshot in the middle of the fight (conditions, concentration, slots and initiative all in flight).
        for (int i = 0; i < 7 && !enc.Over; i++) TacticalAi.TakeTurn(live, enc.ActiveId);
        Assert.False(enc.Over);
        string snap = Save(live);
        Assert.Equal(snap, Save(Load(snap, live)));               // lossless round-trip
        var restored = Load(snap, live);
        int mark = live.Events.Count;
        SimulationTests.Run(live, enc);
        SimulationTests.Run(restored, restored.Encounter!);
        Assert.Equal(Json.Serialize(live.Events.Skip(mark).Select(e => new { e.Type, e.ActorId, e.TargetId, e.Text, e.Data })),
                     Json.Serialize(restored.Events.Select(e => new { e.Type, e.ActorId, e.TargetId, e.Text, e.Data })));
        Assert.Equal(Save(live), Save(restored));
    }

    [Fact]
    public void SaveAndRestore_WhileAReactionIsPending()
    {
        var wiz = Kit.Pc("wizard", "human", 1, "pc").At(5, 5);
        wiz.PlayerControlled = true;
        var foe = Kit.Mon("goblin_warrior", "foe").At(6, 5);
        var ctx = Kit.Ctx(1, wiz, foe);
        foe.InitiativeBonusOverride = 1000;
        CombatEngine.StartEncounter(ctx, new[] { "foe", "pc" });
        ctx.Rng = Kit.Dice((20, Stats.ArmorClass(R, wiz) - 4 + 2), (6, 3));
        Assert.True(CombatEngine.Execute(ctx, CombatCommand.MonsterAttack("foe", "pc", "scimitar")).AwaitingReaction);
        var restored = Load(Save(ctx), ctx);
        Assert.NotNull(restored.Encounter!.Pending);
        var r = Kit.Do(restored, new CombatCommand { Type = CommandType.Reaction, ActorId = "pc", Option = "shield" });
        Assert.False(r.Events.Last(RuleEvents.AttackRolled)!.Get<bool>("hit"));
        Assert.Null(restored.Encounter.Pending);
    }
}
