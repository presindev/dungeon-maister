using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Ai;
using Dm.Core.Rules.Combat;

namespace Dm.Core.Tests.Rules;

public class SimulationTests
{
    internal static (RulesContext Ctx, Encounter Enc) Setup(ulong seed, int level, string[] monsters)
    {
        var party = new[]
        {
            Kit.Pc("fighter", "human", level, "pc_fighter").At(10, 14),
            Kit.Pc("rogue", "halfling", level, "pc_rogue").At(10, 16),
            Kit.Pc("cleric", "dwarf", level, "pc_cleric").At(8, 15),
            Kit.Pc("wizard", "elf", level, "pc_wizard").At(7, 13),
        };
        var all = party.ToList();
        for (int i = 0; i < monsters.Length; i++)
            all.Add(Kit.Rules.SpawnMonster(monsters[i], $"m{i}_{monsters[i]}").At(18 + i % 3, 11 + i * 2 % 9));
        var ctx = Kit.Ctx(seed, all.ToArray());
        var enc = CombatEngine.StartEncounter(ctx, all.Select(c => c.Id));
        return (ctx, enc);
    }

    internal static void AssertSane(RulesContext ctx)
    {
        var cells = new HashSet<GridPos>();
        foreach (var c in ctx.Creatures.Values)
        {
            Assert.True(c.Hp >= 0, $"{c.Id} has negative HP");
            Assert.True(c.Hp <= Stats.MaxHp(ctx.Rules, c), $"{c.Id} has HP above maximum");
            Assert.True(c.TempHp >= 0);
            Assert.True(ctx.Map.InBounds(c.Pos), $"{c.Id} is off the map");
            foreach (var (id, pool) in c.Resources) Assert.True(pool.Current >= 0 && pool.Current <= pool.Max, $"{c.Id} resource {id} = {pool.Current}/{pool.Max}");
            if (c.Dead) continue;
            if (ctx.Encounter?.Find(c.Id) is { Fled: true }) continue;
            Assert.True(cells.Add(c.Pos), $"two creatures share {c.Pos}");
            if (c.Hp > 0) Assert.True(c.DeathSaves.Successes == 0 && c.DeathSaves.Failures == 0, $"{c.Id} is up but has death saves");
            if (c.Concentration is not null) Assert.True(c.Hp > 0, $"{c.Id} concentrates at 0 HP");
        }
    }

    internal static int Run(RulesContext ctx, Encounter enc)
    {
        int turns = 0;
        while (!enc.Over)
        {
            Assert.True(++turns < 3000, "fight does not end");
            string active = enc.ActiveId;
            long before = enc.TurnCounter;
            TacticalAi.TakeTurn(ctx, active);
            Assert.True(enc.Over || enc.TurnCounter != before || enc.ActiveId != active, $"{active}'s turn did not end");
            AssertSane(ctx);
        }
        return turns;
    }

    [Fact]
    public void HundredSeeds_FourPcsVersusGoblins_AllFinishCleanly()
    {
        int wins = 0;
        for (ulong seed = 1; seed <= 100; seed++)
        {
            var (ctx, enc) = Setup(seed, 1, new[] { "goblin_warrior", "goblin_warrior", "goblin_minion", "goblin_minion", "goblin_warrior" });
            Run(ctx, enc);
            Assert.True(enc.Over);
            Assert.Contains(enc.Outcome, new[] { "victory", "defeat", "ended" });
            Assert.True(enc.Round <= enc.Settings.MaxRounds);
            if (enc.Outcome == "victory") wins++;
            Assert.Contains(ctx.Events, e => e.Type == RuleEvents.CombatEnded);
        }
        // Four level-1 characters against a moderate goblin band should usually win; a collapse would point to broken AI or rules.
        Assert.InRange(wins, 55, 100);
    }

    [Fact]
    public void SameSeed_SameFight_EventForEvent()
    {
        string Play()
        {
            var (ctx, enc) = Setup(4242, 3, new[] { "goblin_boss", "goblin_warrior", "goblin_warrior", "hobgoblin_warrior", "wolf" });
            Run(ctx, enc);
            return Json.Serialize(ctx.Events);
        }
        Assert.Equal(Play(), Play());
    }

    [Theory]
    [InlineData(3, new[] { "ogre", "goblin_warrior", "goblin_warrior" })]
    [InlineData(5, new[] { "owlbear", "bugbear_warrior", "hobgoblin_captain" })]
    [InlineData(2, new[] { "skeleton", "skeleton", "zombie", "ghoul" })]
    [InlineData(4, new[] { "cultist_fanatic", "cultist", "cultist", "cultist", "priest_acolyte" })]
    [InlineData(5, new[] { "wight", "shadow", "shadow", "ogre_zombie" })]
    [InlineData(1, new[] { "giant_spider", "giant_rat", "giant_rat", "swarm_of_rats" })]
    [InlineData(3, new[] { "bandit_captain", "bandit", "bandit", "bandit", "scout", "spy" })]
    [InlineData(4, new[] { "dire_wolf", "worg", "gnoll_warrior", "gnoll_warrior" })]
    [InlineData(2, new[] { "animated_armor", "stirge", "stirge", "giant_centipede", "constrictor_snake" })]
    [InlineData(5, new[] { "knight", "berserker", "priest", "guard_captain" })]
    public void MixedEncounters_TwentySeedsEach_FinishCleanly(int level, string[] monsters)
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var (ctx, enc) = Setup(seed * 7919, level, monsters);
            Run(ctx, enc);
            Assert.True(enc.Over);
        }
    }

    [Fact]
    public void EveryMonsterTemplate_CanFightAFighter_WithoutErrors()
    {
        foreach (var id in Kit.Rules.Monsters.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var pc = Kit.Pc("fighter", "human", 3, "pc").At(10, 10);
            var m = Kit.Rules.SpawnMonster(id, "mon").At(14, 10);
            var ctx = Kit.Ctx(99, pc, m);
            var enc = CombatEngine.StartEncounter(ctx, new[] { "pc", "mon" });
            Run(ctx, enc);
            Assert.True(enc.Over, id);
        }
    }
}
