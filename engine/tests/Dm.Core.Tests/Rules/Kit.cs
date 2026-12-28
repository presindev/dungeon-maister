using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Tests.Rules;

/// <summary>Shared fixtures for the rules tests: the real SRD rulepack, quick creatures, and dice forcing.</summary>
public static class Kit
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "rulepack", "srd-5.2.1"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("rulepack/srd-5.2.1 not found above " + AppContext.BaseDirectory);
    });

    private static readonly Lazy<Rulepack> Pack = new(() => Rulepack.LoadFrom(RulepackDir));

    public static string RulepackDir => Path.Combine(Root.Value, "rulepack", "srd-5.2.1");
    public static Rulepack Rules => Pack.Value;

    public static Creature Pc(string cls, string species = "human", int level = 1, string? id = null, Action<CharacterSpec>? tweak = null)
    {
        var spec = new CharacterSpec { Id = id ?? cls, Name = id ?? cls, Species = species, Class = cls, Level = level };
        tweak?.Invoke(spec);
        return CharacterBuilder.Create(Rules, spec);
    }

    public static Creature Mon(string template, string? id = null) => Rules.SpawnMonster(template, id ?? template);

    public static Creature At(this Creature c, int x, int y) { c.Pos = new GridPos(x, y); return c; }

    public static RulesContext Ctx(ulong seed, params Creature[] creatures) =>
        RulesContext.CreateOpenField(Rules, creatures, new Rng(seed), 30, 30);

    /// <summary>Starts an encounter in which the creatures act in the order given (initiative is forced by huge bonuses).</summary>
    public static Encounter Fight(RulesContext ctx, params string[] order)
    {
        for (int i = 0; i < order.Length; i++) ctx.Get(order[i]).InitiativeBonusOverride = 1000 - i * 50;
        return CombatEngine.StartEncounter(ctx, order, null, new EncounterSettings { AutoReactions = true });
    }

    /// <summary>An Rng whose next rolls are exactly the given (sides, value) sequence. Brute-forces a seed; keep sequences short.</summary>
    public static Rng Dice(params (int Sides, int Value)[] seq)
    {
        for (ulong seed = 1; seed < 5_000_000; seed++)
        {
            var rng = new Rng(seed);
            bool ok = true;
            foreach (var (sides, value) in seq)
                if (rng.Die(sides) != value) { ok = false; break; }
            if (ok) return new Rng(seed);
        }
        throw new InvalidOperationException("No seed found for the requested dice.");
    }

    /// <summary>An Rng whose next d20 rolls are the given values.</summary>
    public static Rng D20(params int[] values) => Dice(values.Select(v => (20, v)).ToArray());

    public static CommandResult Do(RulesContext ctx, CombatCommand cmd)
    {
        var r = CombatEngine.Execute(ctx, cmd);
        Assert.True(r.Ok, r.Error);
        return r;
    }

    public static GameEvent? Last(this IEnumerable<GameEvent> events, string type) => events.LastOrDefault(e => e.Type == type);
    public static List<GameEvent> Of(this IEnumerable<GameEvent> events, string type) => events.Where(e => e.Type == type).ToList();
}
