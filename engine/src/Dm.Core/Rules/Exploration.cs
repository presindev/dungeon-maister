using Dm.Core.Common;
using Dm.Core.Rules.Data;

namespace Dm.Core.Rules;

public sealed record GroupCheckResult(bool Success, int Successes, int Failures, List<D20Result> Rolls);
public sealed record TravelResult(double Miles, int Minutes, string Pace);

/// <summary>Out-of-combat procedures: group checks, noticing hidden creatures, travel.</summary>
public static class Exploration
{
    /// <summary>Group check (SRD 5.2.1 Gameplay Toolbox): everyone rolls; the group succeeds if at least half the members succeed.</summary>
    public static GroupCheckResult GroupCheck(RulesContext ctx, IEnumerable<Creature> group, string skill, int dc, RollOptions? opts = null)
    {
        var rolls = group.Select(c => Checks.SkillCheck(ctx, c, skill, dc, opts is null ? null : Json.Clone(opts))).ToList();
        int ok = rolls.Count(r => r.Success);
        return new GroupCheckResult(rolls.Count > 0 && ok * 2 >= rolls.Count, ok, rolls.Count - ok, rolls);
    }

    /// <summary>Rolls Dexterity (Stealth) for a creature trying to go unnoticed outside combat and returns the total to compare with passive Perception.</summary>
    public static D20Result Sneak(RulesContext ctx, Creature sneaker, string? pace = null)
    {
        var opts = new RollOptions();
        if (pace is "fast" or "normal") { opts.Disadvantage = true; opts.Reason = $"{pace} travel pace"; }
        return Checks.SkillCheck(ctx, sneaker, "stealth", null, opts);
    }

    /// <summary>The observers whose passive Perception meets or beats the stealth total (they notice the sneaker). Blinded/unconscious observers notice nothing.</summary>
    public static List<Creature> Noticers(RulesContext ctx, int stealthTotal, IEnumerable<Creature> observers, string? pace = null)
    {
        int paceMod = pace == "fast" ? -5 : pace == "slow" ? 5 : 0;   // Disadvantage/Advantage on a passive score is −5/+5
        return observers.Where(o => !o.Dead && o.Hp > 0 && !Stats.Has(ctx.Rules, o, "unconscious")
            && Stats.PassivePerception(ctx.Rules, o) + paceMod >= stealthTotal).ToList();
    }

    /// <summary>Does the whole sneaking group get past the observers? Each sneaker rolls; returns who was noticed and by whom.</summary>
    public static Dictionary<string, List<string>> SneakPast(RulesContext ctx, IEnumerable<Creature> sneakers, IEnumerable<Creature> observers, string? pace = null)
    {
        var seen = new Dictionary<string, List<string>>();
        var obs = observers.ToList();
        foreach (var s in sneakers)
        {
            var roll = Sneak(ctx, s, pace);
            var by = Noticers(ctx, roll.Total, obs).Select(o => o.Id).ToList();
            if (by.Count > 0) seen[s.Id] = by;
        }
        return seen;
    }

    /// <summary>Distance covered at a travel pace (SRD 5.2.1 p.192, "Travel Pace") and the world time it takes; advances the clock.</summary>
    public static TravelResult Travel(RulesContext ctx, string paceId, int minutes)
    {
        var pace = ctx.Rules.Tables.TravelPaces.Find(p => p.Id == paceId) ?? throw new ArgumentException($"Unknown travel pace '{paceId}'.");
        double miles = pace.FeetPerMinute * (double)minutes / 5280.0;
        if (minutes % 60 == 0) miles = pace.MilesPerHour * (minutes / 60);
        Lifecycle.AdvanceTime(ctx, minutes);
        return new TravelResult(miles, minutes, pace.Id);
    }

    /// <summary>Minutes needed to cover a distance at a pace (hour-table figures).</summary>
    public static int TravelMinutes(Rulepack rules, string paceId, double miles)
    {
        var pace = rules.Tables.TravelPaces.Find(p => p.Id == paceId) ?? throw new ArgumentException($"Unknown travel pace '{paceId}'.");
        return (int)Math.Ceiling(miles / pace.MilesPerHour * 60);
    }
}
