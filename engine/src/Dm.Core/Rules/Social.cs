using Dm.Core.Common;
using Dm.Core.Rules.Data;

namespace Dm.Core.Rules;

public sealed record InfluenceResult(string Outcome, bool Complies, D20Result? Check);

/// <summary>Social interaction: the Influence action and attitudes (SRD 5.2.1 Rules Glossary: Influence, Friendly, Hostile, Indifferent).</summary>
public static class Social
{
    public static readonly string[] InfluenceSkills = { "deception", "intimidation", "performance", "persuasion", "animal_handling" };

    /// <summary>DC of an Influence check: 15 or the target's Intelligence score, whichever is higher.</summary>
    public static int InfluenceDc(Creature target) => Math.Max(15, target.Abilities.Int);

    /// <summary>
    /// Resolves an Influence attempt. <paramref name="stance"/> is the DM's judgement of the request: "willing" (complies, no roll),
    /// "unwilling" (refuses, no roll) or "hesitant" (ability check; Advantage if the target is Friendly, Disadvantage if Hostile).
    /// The engine never changes the target's behaviour or attitude itself: the outcome is a fact for the DM to narrate.
    /// </summary>
    public static InfluenceResult Influence(RulesContext ctx, Creature actor, Creature target, string skill, string stance, RollOptions? opts = null)
    {
        if (!InfluenceSkills.Contains(skill)) throw new ArgumentException($"'{skill}' is not an Influence skill.");
        D20Result? check = null;
        bool complies;
        switch (stance)
        {
            case "willing": complies = true; break;
            case "unwilling": complies = false; break;
            case "hesitant":
            {
                opts ??= new RollOptions();
                if (target.Attitude == Attitude.Friendly) { opts.Advantage = true; opts.Reason = "Friendly attitude"; }
                else if (target.Attitude == Attitude.Hostile) { opts.Disadvantage = true; opts.Reason = "Hostile attitude"; }
                opts.OtherId = target.Id;
                check = Checks.SkillCheck(ctx, actor, skill, InfluenceDc(target), opts);
                complies = check.Success;
                break;
            }
            default: throw new ArgumentException("Stance must be willing, unwilling or hesitant.");
        }
        ctx.Emit(new GameEvent(RuleEvents.InfluenceResolved,
                complies ? $"{target.Name} is swayed by {actor.Name}." : $"{target.Name} is not swayed by {actor.Name}.", actor.Id, target.Id)
            .With("skill", skill).With("stance", stance).With("attitude", target.Attitude).With("success", complies)
            .With("dc", check is null ? null : InfluenceDc(target)).With("total", check?.Total));
        return new InfluenceResult(stance, complies, check);
    }
}
