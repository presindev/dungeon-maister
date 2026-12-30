using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>The Monk's way of fighting: Martial Arts, Focus Points, Flurry of Blows, Open Hand Technique, Stunning Strike, Deflect Attacks (SRD 5.2.1 pp.49–52).</summary>
public static class MartialArts
{
    public const string Key = "martial_arts", Focus = "focus";

    /// <summary>Simple Melee weapons and Martial Melee weapons with the Light property.</summary>
    public static bool IsMonkWeapon(WeaponDef w) => !w.Ranged && (w.Category == "simple" || w.Has("light"));

    /// <summary>No armor, no shield, and nothing in hand but Monk weapons.</summary>
    public static bool Active(Rulepack rules, Creature c) =>
        c.HasFeature(Key) && c.Equipped.Armor is null && c.Equipped.Shield is null
        && new[] { c.Equipped.MainHand, c.Equipped.OffHand }.All(id => id is null || !rules.Weapons.TryGetValue(id, out var w) || IsMonkWeapon(w));

    public static DiceExpr Die(Rulepack rules, Creature c) =>
        new(1, rules.Features.TryGetValue(Key, out var f) ? f.ScaleAt("die", c.Level, 6) : 6, 0);

    /// <summary>The better of Strength and Dexterity.</summary>
    public static Ability Best(Creature c) => c.Mod(Ability.Dex) > c.Mod(Ability.Str) ? Ability.Dex : Ability.Str;

    public static int Dc(Creature c) => 8 + c.Mod(Ability.Wis) + c.ProficiencyBonus;

    internal static string? Problem(RulesContext ctx, Creature c, FeatureAction fa)
    {
        switch (fa.Handler)
        {
            case "bonus_strike" or "flurry":
                return Active(ctx.Rules, c) ? null : "Martial arts need no armor, no shield and only Monk weapons in hand.";
            case "stunning_strike":
                if (ctx.Encounter is not { Over: false } enc || enc.Turn.ActorId != c.Id || enc.Turn.LastHitMonkId is null) return "A Stunning Strike follows a hit with an Unarmed Strike or a Monk weapon.";
                return enc.Turn.StunTried ? "Stunning Strike can be tried only once per turn." : null;
            default: return null;
        }
    }

    /// <summary>Flurry of Blows: a second blow whose target has fallen goes to another enemy within reach.</summary>
    internal static void Redirect(RulesContext ctx, AttackRequest req, Creature attacker, Creature target)
    {
        if (req.Flurry is null || !target.Dead && target.Hp > 0) return;
        var next = Sides.EnemiesOf(ctx, attacker).Where(e => e.Hp > 0 && !e.Dead && Sides.InFight(ctx, e) && e.Pos.DistanceFeet(attacker.Pos) <= 5)
            .OrderBy(e => e.Hp).ThenBy(e => e.Id, StringComparer.Ordinal).FirstOrDefault();
        if (next is not null) req.TargetId = next.Id;
    }

    /// <summary>Open Hand Technique (Monk 3): each hit of a Flurry of Blows topples, pushes or addles.</summary>
    internal static void OpenHand(RulesContext ctx, Creature attacker, Creature target, string technique)
    {
        if (!attacker.HasFeature("open_hand_technique") || target.Dead || target.Hp <= 0) return;
        if (technique == "topple" && (Stats.Has(ctx.Rules, target, "prone") || Stats.ImmuneToCondition(ctx.Rules, target, "prone"))) technique = "addle";
        ctx.Emit(new GameEvent(RuleEvents.RiderApplied, $"{attacker.Name}: open hand, {technique}.", attacker.Id, target.Id).With("feature", "open_hand_technique").With("detail", technique));
        switch (technique)
        {
            case "addle":
                if (ctx.Encounter?.Find(target.Id) is { } cb) cb.ReactionUsed = true;   // until its next turn
                break;
            case "push":
                if (!Checks.SavingThrow(ctx, target, Ability.Str, Dc(attacker), new RollOptions { OtherId = attacker.Id, Key = "open_hand" }).Success)
                    EffectExecutor.ForcedMove(ctx, target, attacker.Pos, 15, toward: false);
                break;
            default:
                if (!Checks.SavingThrow(ctx, target, Ability.Dex, Dc(attacker), new RollOptions { OtherId = attacker.Id, Key = "open_hand", VsCondition = "prone" }).Success)
                    Lifecycle.ApplyCondition(ctx, target, "prone", "prone", attacker.Id);
                break;
        }
    }

    /// <summary>Stunning Strike (Monk 5): Stunned on a failed Constitution save; slowed and open to the next attack on a success.</summary>
    internal static void Stun(RulesContext ctx, Creature attacker, Creature target)
    {
        var until = new DurationSpec(DurationUnit.SourceTurnStart);
        if (!Checks.SavingThrow(ctx, target, Ability.Con, Dc(attacker), new RollOptions { OtherId = attacker.Id, Key = "stunning_strike", VsCondition = "stunned" }).Success)
        {
            Lifecycle.ApplyCondition(ctx, target, "stunned", "stunning_strike", attacker.Id, until);
            return;
        }
        var e = new ActiveEffect { Key = "stunning_strike", Label = "Stunning Strike", SourceId = attacker.Id };
        e.Modifiers.Add(new Modifier { Stat = ModStat.Speed, Value = -Stats.Speed(ctx.Rules, target) / 2, Label = "Stunning Strike" });
        e.Modifiers.Add(new Modifier { Stat = ModStat.Attacked, Adv = AdvantageState.Advantage, Uses = 1, Label = "Stunning Strike" });
        Lifecycle.SetDuration(ctx, e, until, attacker.Id, target.Id);
        Lifecycle.Add(ctx, target, e);
    }

    /// <summary>The reactions Deflect Attacks (Monk 3) allows: turn the blow aside, or also throw it back for a Focus Point.</summary>
    internal static IEnumerable<string> Deflections(RulesContext ctx, AttackRequest req, Attacks.Profile p, Creature attacker, Creature target)
    {
        if (!target.HasFeature("deflect_attacks")) yield break;
        var types = p.Damage.Select(d => d.Type).Append(req.Effect?.DamageType);
        if (!types.Any(t => t is "bludgeoning" or "piercing" or "slashing")) yield break;
        bool back = req.Effect is null && target.ResourceLeft(Focus) > 0 && target.Pos.DistanceFeet(attacker.Pos) <= (p.Melee ? 5 : 60) && Sight.CanSee(ctx, target, attacker);
        // left to themselves, they keep the last point for something better
        bool thrifty = target.ResourceLeft(Focus) < 2;
        if (back && !thrifty) yield return "deflect_and_return";
        yield return "deflect_attacks";
        if (back && thrifty) yield return "deflect_and_return";
    }

    internal static int Deflected(RulesContext ctx, Creature c) => ctx.Rng.Die(10) + c.Mod(Ability.Dex) + c.Level;

    /// <summary>The blow was turned aside entirely: it goes back to whoever dealt it.</summary>
    internal static void Return(RulesContext ctx, Creature monk, Creature attacker, string damageType)
    {
        Resources.Spend(ctx, monk, Focus, 1);
        if (Checks.SavingThrow(ctx, attacker, Ability.Dex, Dc(monk), new RollOptions { OtherId = monk.Id, Key = "deflect_attacks" }).Success) return;
        var die = Die(ctx.Rules, monk);
        int amount = die.Roll(ctx.Rng).Total + die.Roll(ctx.Rng).Total + monk.Mod(Ability.Dex);
        Health.ApplyDamage(ctx, attacker, new[] { new DamagePacket(Math.Max(0, amount), damageType) }, new DamageOptions { SourceId = monk.Id, Key = "deflect_attacks" });
    }

    /// <summary>Uncanny Metabolism (Monk 2): used by itself at the start of a fight when half the Focus Points or half the Hit Points are gone.</summary>
    internal static void Metabolism(RulesContext ctx, Creature c)
    {
        const string id = "uncanny_metabolism";
        if (!c.HasFeature(id) || c.ResourceLeft(id) <= 0 || c.Hp <= 0 || !c.Resources.TryGetValue(Focus, out var pool)) return;
        if (pool.Current * 2 > pool.Max && c.Hp * 2 > Stats.MaxHp(ctx.Rules, c)) return;
        Resources.Spend(ctx, c, id, 1);
        ctx.Emit(new GameEvent(RuleEvents.FeatureUsed, $"{c.Name} draws breath: Uncanny Metabolism.", c.Id).With("feature", id).With("name", "Uncanny Metabolism"));
        if (pool.Current < pool.Max) Resources.Restore(ctx, c, Focus, pool.Max - pool.Current);
        Health.Heal(ctx, c, Die(ctx.Rules, c).Roll(ctx.Rng).Total + c.Level, c.Id, id);
    }
}
