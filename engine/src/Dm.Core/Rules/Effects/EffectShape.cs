using Dm.Core.Common;

namespace Dm.Core.Rules.Effects;

public static partial class EffectExecutor
{
    /// <summary>
    /// Structural validation of one effect (and its nested riders): are the fields its type needs present and sane?
    /// Does not look at the game state; see <see cref="Validate"/> for that. Returns human-readable problems.
    /// </summary>
    public static List<string> ValidateShape(Effect e, int depth = 0)
    {
        var p = new List<string>();
        string t = Json.Serialize(e.Type).Trim('"');
        if (depth > 3) { p.Add($"{t}: effects are nested too deeply."); return p; }
        bool hasAmount = e.Dice is not null || e.Amount is not null || e.AmountFrom is not null || e.AddAbilityMod;
        if (e.Dice is not null && !DiceExpr.TryParse(e.Dice, out _)) p.Add($"{t}: invalid dice '{e.Dice}'.");
        if (e.ApplyTo is not (null or "target" or "self")) p.Add($"{t}: apply_to must be 'target' or 'self'.");
        if (e.Attack is not null && e.Save is not null) p.Add($"{t}: an effect cannot have both an attack and a save; nest one in on_hit/on_fail.");
        if (e.OnHit is { Count: > 0 } && e.Attack is null) p.Add($"{t}: on_hit needs an attack.");
        if (e.OnFail is { Count: > 0 } && e.Save is null) p.Add($"{t}: on_fail needs a save.");
        if (e.Save is { Dc: < 1 or > 40 }) p.Add($"{t}: save dc out of range.");
        bool timed = e.Duration is not null && e.Duration.Unit != DurationUnit.Instant && e.Duration.Amount > 0;
        switch (e.Type)
        {
            case EffectType.Damage:
                if (!hasAmount) p.Add("damage: needs dice or amount.");
                if (string.IsNullOrEmpty(e.DamageType)) p.Add("damage: needs damage_type.");
                break;
            case EffectType.Heal:
            case EffectType.TempHp:
                if (!hasAmount) p.Add($"{t}: needs dice or amount.");
                break;
            case EffectType.Condition:
                if (string.IsNullOrEmpty(e.Condition)) p.Add("condition: needs condition.");
                if (!timed && e.Condition != "prone") p.Add("condition: needs a non-instant duration (only prone may omit it).");
                break;
            case EffectType.RemoveCondition:
                if (string.IsNullOrEmpty(e.Condition)) p.Add("remove_condition: needs condition.");
                break;
            case EffectType.Modify:
                if (e.Modifiers is not { Count: > 0 } && e.TurnDamage is null) p.Add("modify: needs modifiers.");
                if (!timed) p.Add("modify: needs a non-instant duration.");
                break;
            case EffectType.Move:
                if (e.Feet is not > 0) p.Add("move: needs feet > 0.");
                if (e.Direction is not ("away" or "toward")) p.Add("move: direction must be 'away' or 'toward'.");
                break;
            case EffectType.Teleport:
                if (e.Feet is not > 0) p.Add("teleport: needs feet > 0.");
                break;
            case EffectType.Light:
                if ((e.Bright ?? 0) <= 0 && (e.Dim ?? 0) <= 0) p.Add("light: needs bright or dim radius.");
                if (!timed) p.Add("light: needs a non-instant duration.");
                break;
            case EffectType.Summon:
                if (e.Summon is null || string.IsNullOrEmpty(e.Summon.Id)) p.Add("summon: needs summon.id.");
                else if (e.Summon.Attack is null) p.Add("summon: needs summon.attack.");
                else p.AddRange(ValidateShape(e.Summon.Attack, depth + 1));
                if (!timed) p.Add("summon: needs a non-instant duration.");
                break;
            case EffectType.RestoreResource:
                if (string.IsNullOrEmpty(e.Resource)) p.Add("restore_resource: needs resource.");
                break;
            case EffectType.Revive:
                break;
        }
        if (e.TurnDamage is not null && !DiceExpr.TryParse(e.TurnDamage, out _)) p.Add($"{t}: invalid turn_damage '{e.TurnDamage}'.");
        if (e.TurnDamage is not null && string.IsNullOrEmpty(e.TurnDamageType)) p.Add($"{t}: turn_damage needs turn_damage_type.");
        foreach (var m in e.Modifiers ?? new())
        {
            if (m.Dice is not null && !DiceExpr.TryParse(m.Dice, out _)) p.Add($"{t}: invalid modifier dice '{m.Dice}'.");
            if (m.Value is null && m.Dice is null && m.Adv is null && m.ValueFrom is null
                && m.Stat is not (ModStat.Resistance or ModStat.Immunity or ModStat.Vulnerability or ModStat.ConditionImmunity))
                p.Add($"{t}: modifier on {m.Stat} has no value, dice or adv.");
        }
        foreach (var r in e.OnHit ?? new()) p.AddRange(ValidateShape(r, depth + 1));
        foreach (var r in e.OnFail ?? new()) p.AddRange(ValidateShape(r, depth + 1));
        if (e.SaveEnds?.Escalate is { } esc) p.AddRange(ValidateShape(esc, depth + 1));
        return p;
    }
}
