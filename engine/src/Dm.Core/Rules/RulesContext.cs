using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.World;

namespace Dm.Core.Rules;

/// <summary>
/// Everything a rules procedure may read or change. Mechanics are pure functions of this object:
/// the same context + the same <see cref="Rng"/> state always produce the same results. No I/O, no clock.
/// </summary>
public sealed class RulesContext
{
    public Rulepack Rules { get; set; }
    /// <summary>All creatures the procedures may touch, by id.</summary>
    public IDictionary<string, Creature> Creatures { get; set; }
    public LocationMap Map { get; set; }
    public IBattlefield Field { get; set; }
    /// <summary>The "mechanics" random stream.</summary>
    public Rng Rng { get; set; }
    public Encounter? Encounter { get; set; }
    /// <summary>In-world time in minutes.</summary>
    public long WorldMinutes { get; set; }
    /// <summary>Append-only log of what happened; presentation and narration consume it.</summary>
    public List<GameEvent> Events { get; set; } = new();
    public long NextSeq { get; set; } = 1;

    public RulesContext(Rulepack rules, IDictionary<string, Creature> creatures, LocationMap map, Rng rng, IBattlefield? field = null)
    {
        Rules = rules;
        Creatures = creatures;
        Map = map;
        Rng = rng;
        Field = field ?? new GridBattlefield(map);
    }

    /// <summary>Convenience constructor: an open, bright, featureless floor of the given size (tests, theatre-of-mind fights).</summary>
    public static RulesContext CreateOpenField(Rulepack rules, IEnumerable<Creature> creatures, Rng rng, int width = 30, int height = 30)
    {
        var map = new LocationMap("open_field", width, height);
        for (int i = 0; i < map.Tiles.Length; i++) map.Tiles[i].Kind = TileKind.Floor;
        var dict = new Dictionary<string, Creature>();
        foreach (var c in creatures) dict[c.Id] = c;
        return new RulesContext(rules, dict, map, rng);
    }

    public Creature Get(string id) =>
        Creatures.TryGetValue(id, out var c) ? c : throw new KeyNotFoundException($"Unknown creature id '{id}'.");

    public Creature? Find(string? id) => id is not null && Creatures.TryGetValue(id, out var c) ? c : null;

    public void Add(Creature c) => Creatures[c.Id] = c;

    public GameEvent Emit(GameEvent e)
    {
        e.Seq = NextSeq++;
        e.WorldMinutes = WorldMinutes;
        if (Encounter is { Over: false } fight && e.Type is RuleEvents.AttackRolled or RuleEvents.DamageApplied or RuleEvents.Moved or RuleEvents.SpellCast or RuleEvents.SaveRolled or RuleEvents.HealApplied
            && (e.ActorId is null || fight.Find(e.ActorId) is not null))
            fight.LastStirRound = fight.Round;
        if (Encounter is { Over: false } open && e.Type == RuleEvents.AttackRolled && e.ActorId is not null && open.Find(e.ActorId) is { } striker) striker.GaveItselfAway = true;
        Events.Add(e);
        return e;
    }

    public GameEvent Emit(string type, string text, string? actorId = null, string? targetId = null) =>
        Emit(new GameEvent(type, text, actorId, targetId));

    /// <summary>Creatures present on the current map (same location id, or any when ids are blank), in stable id order.</summary>
    public IEnumerable<Creature> Present() =>
        Creatures.Values
            .Where(c => string.IsNullOrEmpty(c.LocationId) || string.IsNullOrEmpty(Map.Id) || c.LocationId == Map.Id)
            .OrderBy(c => c.Id, StringComparer.Ordinal);

    /// <summary>The living (or dying) creature occupying a cell; dead creatures do not block.</summary>
    public Creature? CreatureAt(GridPos p, string? ignoreId = null)
    {
        foreach (var c in Present())
            if (!c.Dead && c.Pos == p && c.Id != ignoreId && !(Encounter?.Find(c.Id)?.Fled ?? false)) return c;
        return null;
    }
}
