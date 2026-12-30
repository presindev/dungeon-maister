using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>
/// The Sorcerer's Sorcery Points and Metamagic (SRD 5.2.1 pp.65–66). An option is made ready on the caster's turn at no
/// cost and is paid for by the next spell it fits; choosing it again puts it away.
/// </summary>
public static class Metamagic
{
    public const string Points = "sorcery_points";
    public const string Quickened = "quickened_spell", Twinned = "twinned_spell", Heightened = "heightened_spell", Empowered = "empowered_spell";

    public static int Cost(string option) => option is Quickened or Heightened ? 2 : 1;

    /// <summary>The Sorcery Points a new spell slot costs, or null when that level cannot be made (Creating Spell Slots table).</summary>
    public static int? SlotCost(int slotLevel, int sorcererLevel) => slotLevel switch
    {
        1 when sorcererLevel >= 2 => 2, 2 when sorcererLevel >= 3 => 3, 3 when sorcererLevel >= 5 => 5, _ => null,
    };

    public static bool Forces(SpellDef spell) => spell.Effects.Any(e => e.Save is not null);
    private static bool Deals(SpellDef spell) => spell.Effects.Any(e => e.Type == EffectType.Damage);

    /// <summary>Why this option cannot shape this spell now; null when it can.</summary>
    public static string? Problem(RulesContext ctx, Creature c, SpellDef spell, string option)
    {
        if (!c.HasFeature(option)) return $"{c.Name} does not know that Metamagic.";
        if (c.ResourceLeft(Points) < Cost(option)) return "Not enough Sorcery Points.";
        switch (option)
        {
            case Quickened:
                if (spell.CastingTime != "action") return $"{spell.Name} does not take an action: it cannot be quickened.";
                if (ctx.Encounter is { Over: false } enc && enc.Turn.ActorId == c.Id && enc.Turn.SpellSlotSpent) return "No spell can be quickened after a spell of level 1 or higher in the same turn.";
                return null;
            case Twinned: return spell.Level > 0 && spell.Targeting.CountPerSlotLevel > 0 ? null : $"{spell.Name} cannot take another target.";
            case Heightened: return Forces(spell) ? null : $"Nobody saves against {spell.Name}.";
            case Empowered: return Deals(spell) ? null : $"{spell.Name} deals no damage.";
            default: return $"'{option}' is not a Metamagic option.";
        }
    }

    /// <summary>The made-ready option if it fits this spell; otherwise null and the spell is cast plainly.</summary>
    public static string? Ready(RulesContext ctx, Creature c, SpellDef spell) =>
        ctx.Encounter is { Over: false } enc && enc.Turn.ActorId == c.Id && enc.Turn.Metamagic is { } m && Problem(ctx, c, spell, m) is null ? m : null;

    public static void Pay(RulesContext ctx, Creature c, string option)
    {
        Resources.Spend(ctx, c, Points, Cost(option));
        string name = ctx.Rules.Features.TryGetValue(option, out var f) ? f.Name : option;
        ctx.Emit(new GameEvent(RuleEvents.FeatureUsed, $"{c.Name} shapes the spell: {name}.", c.Id).With("feature", "metamagic").With("action", option).With("name", name)
            .With("resource", Points).With("resource_left", c.ResourceLeft(Points)));
    }

    /// <summary>Sorcerous Restoration (Sorcerer 5): once per Long Rest, a Short Rest returns up to half the level in points.</summary>
    public static void Restore(RulesContext ctx, Creature c)
    {
        if (c.ResourceLeft("sorcerous_restoration") <= 0 || !c.Resources.TryGetValue(Points, out var pool) || pool.Current >= pool.Max) return;
        Resources.Restore(ctx, c, Points, c.Level / 2);
        c.Resources["sorcerous_restoration"].Current--;
        ctx.Emit(new GameEvent(RuleEvents.FeatureUsed, $"{c.Name} regains Sorcery Points.", c.Id).With("feature", "sorcerous_restoration").With("name", "Sorcerous Restoration"));
    }
}
