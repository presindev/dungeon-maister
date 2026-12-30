using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>A labelled number contributing to a total (shown in roll breakdowns).</summary>
public sealed record ModEntry(string Label, int Value);

/// <summary>The situation of a roll, used to decide which <see cref="Modifier"/>s apply.</summary>
public sealed class RollInfo
{
    public Ability? Ability { get; set; }
    public string? Skill { get; set; }
    public bool Melee { get; set; }
    public bool Ranged { get; set; }
    public bool Weapon { get; set; }
    public bool Spell { get; set; }
    public bool Unarmed { get; set; }
    public bool Sight { get; set; }
    public bool Hearing { get; set; }
    /// <summary>The save is made to avoid or end this condition.</summary>
    public string? VsCondition { get; set; }
    /// <summary>The other creature in the roll (attack target, or attacker for "attacked" modifiers).</summary>
    public string? OtherId { get; set; }
    /// <summary>That creature itself, where the roll has it at hand.</summary>
    public Creature? Other { get; set; }
}

/// <summary>A modifier together with where it comes from.</summary>
public readonly record struct SourcedModifier(Modifier Mod, ActiveEffect? Effect, string Label);

/// <summary>Derived statistics: everything computed from a <see cref="Creature"/> plus the <see cref="Rulepack"/>.</summary>
public static class Stats
{
    // ---------------- conditions ----------------

    /// <summary>Every condition the creature has, with the effect that causes it (implied conditions included; "exhaustion" when its level is above 0).</summary>
    public static IEnumerable<(ConditionDef Def, ActiveEffect? Effect)> Conditions(Rulepack rules, Creature c)
    {
        var seen = new HashSet<(string, string?)>();
        var stack = new Stack<(string Id, ActiveEffect? Effect, int Depth)>();
        foreach (var e in c.Effects)
            if (e.Condition is not null) stack.Push((e.Condition, e, 0));
        if (c.Exhaustion > 0) stack.Push(("exhaustion", null, 0));
        while (stack.Count > 0)
        {
            var (id, effect, depth) = stack.Pop();
            if (!rules.Conditions.TryGetValue(id, out var def)) continue;
            if (!seen.Add((id, effect?.Id))) continue;
            yield return (def, effect);
            if (depth < 4)
                foreach (var implied in def.Rules.Implies) stack.Push((implied, effect, depth + 1));
        }
    }

    public static List<string> ConditionIds(Rulepack rules, Creature c) =>
        Conditions(rules, c).Select(x => x.Def.Id).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToList();

    public static bool Has(Rulepack rules, Creature c, string conditionId) =>
        Conditions(rules, c).Any(x => x.Def.Id == conditionId);

    public static bool HasFlag(Rulepack rules, Creature c, Func<ConditionRules, bool> flag) =>
        Conditions(rules, c).Any(x => flag(x.Def.Rules));

    /// <summary>Incapacitated (directly or through Paralyzed, Stunned, Unconscious, Petrified): no actions, bonus actions or reactions.</summary>
    public static bool Incapacitated(Rulepack rules, Creature c) => HasFlag(rules, c, r => r.NoActions);

    /// <summary>Alive, above 0 HP and not incapacitated.</summary>
    public static bool CanAct(Rulepack rules, Creature c) => !c.Dead && c.Hp > 0 && !Incapacitated(rules, c);

    public static bool ImmuneToCondition(Rulepack rules, Creature c, string conditionId) =>
        c.ConditionImmunities.Contains(conditionId)
        || Conditions(rules, c).Any(x => x.Def.Rules.Immunities.Contains(conditionId))
        || Modifiers(rules, c).Any(m => m.Mod.Stat == ModStat.ConditionImmunity && m.Mod.Condition == conditionId);

    // ---------------- modifiers ----------------

    /// <summary>All modifiers in force: features, lineage, and active effects.</summary>
    public static IEnumerable<SourcedModifier> Modifiers(Rulepack rules, Creature c)
    {
        foreach (var fid in c.Features)
            if (rules.Features.TryGetValue(fid, out var f) && f.Modifiers.Count > 0 && !Suspended(rules, c, fid))
                foreach (var m in f.Modifiers) yield return new SourcedModifier(m, null, m.Label ?? f.Name);
        if (c.SpeciesId is not null && c.LineageId is not null && rules.Species.TryGetValue(c.SpeciesId, out var sp))
        {
            var lin = sp.Lineages.Find(l => l.Id == c.LineageId);
            if (lin is not null)
                foreach (var m in lin.Modifiers) yield return new SourcedModifier(m, null, m.Label ?? lin.Name);
        }
        bool dodgeLost = false, dodgeChecked = false;
        foreach (var e in c.Effects)
        {
            if (e.Modifiers.Count == 0) continue;
            if (e.Key == "dodge")
            {
                // Dodge: benefits are lost while Incapacitated or at Speed 0 (SRD 5.2.1 Rules Glossary, Dodge).
                if (!dodgeChecked) { dodgeLost = HasFlag(rules, c, r => r.NoActions || r.SpeedZero); dodgeChecked = true; }
                if (dodgeLost) continue;
            }
            foreach (var m in e.Modifiers) yield return new SourcedModifier(m, e, m.Label ?? e.Label);
        }
    }

    /// <summary>Features that switch off with the bearer's state: Danger Sense while Incapacitated, Fast Movement in Heavy armor.</summary>
    private static bool Suspended(Rulepack rules, Creature c, string featureId) => featureId switch
    {
        "danger_sense" => HasFlag(rules, c, r => r.NoActions),
        "fast_movement" => c.Equipped.Armor is { } worn && rules.Armor.TryGetValue(worn, out var a) && a.Category == "heavy",
        _ => false,
    };

    public static bool WearingArmor(Creature c) => c.Equipped.Armor is not null;

    /// <summary>Does the modifier apply to a roll in this situation?</summary>
    public static bool Matches(Creature bearer, Modifier m, RollInfo info)
    {
        if (m.Abilities is { Count: > 0 } && (info.Ability is null || !m.Abilities.Contains(info.Ability.Value))) return false;
        if (m.Skills is { Count: > 0 } && !m.Skills.Contains("$skill") && (info.Skill is null || !m.Skills.Contains(info.Skill))) return false;
        if (m.Condition is not null && m.Stat == ModStat.Save && info.VsCondition != m.Condition) return false;
        if (m.OtherId is not null && m.OtherId != info.OtherId) return false;
        if (m.OtherTypes is { Count: > 0 } kinds && (info.Other is not { } other || !kinds.Any(other.IsType))) return false;
        if (!string.IsNullOrEmpty(m.When))
        {
            foreach (var raw in m.When.Split(','))
            {
                bool ok = raw.Trim() switch
                {
                    "melee" => info.Melee,
                    "ranged" => info.Ranged,
                    "weapon" => info.Weapon,
                    "spell" => info.Spell,
                    "unarmed" => info.Unarmed,
                    "armored" => WearingArmor(bearer),
                    "unarmored" => !WearingArmor(bearer),
                    "unshielded" => bearer.Equipped.Shield is null,
                    "sight" => info.Sight,
                    "hearing" => info.Hearing,
                    "" => true,
                    _ => false,
                };
                if (!ok) return false;
            }
        }
        return true;
    }

    /// <summary>The numeric value of a modifier for its bearer (Value + ValueFrom).</summary>
    public static int ValueOf(Creature bearer, Modifier m) => (m.Value ?? 0) + Named(bearer, m.ValueFrom);

    /// <summary>Resolves a named quantity: "proficiency", "level", "str_mod".."cha_mod", "wis_mod_min1".</summary>
    public static int Named(Creature c, string? name)
    {
        switch (name)
        {
            case null or "": return 0;
            case "proficiency": return c.ProficiencyBonus;
            case "level": return c.Level;
        }
        bool min1 = name.EndsWith("_min1", StringComparison.Ordinal);
        string core = min1 ? name[..^5] : name;
        if (core.EndsWith("_mod", StringComparison.Ordinal) && Enum.TryParse<Ability>(core[..^4], true, out var ab))
        {
            int mod = c.Mod(ab);
            return min1 ? Math.Max(1, mod) : mod;
        }
        return 0;
    }

    private static int SumFlat(Rulepack rules, Creature c, ModStat stat, RollInfo info) =>
        Modifiers(rules, c).Where(m => m.Mod.Stat == stat && m.Mod.Dice is null && Matches(c, m.Mod, info)).Sum(m => ValueOf(c, m.Mod));

    // ---------------- armor class ----------------

    /// <summary>Armor Class with its breakdown (SRD 5.2.1 p.92 armor table; shields need training).</summary>
    public static (int Total, List<ModEntry> Parts) ArmorClassDetail(Rulepack rules, Creature c)
    {
        var parts = new List<ModEntry>();
        var info = new RollInfo();
        int dex = c.Mod(Ability.Dex);
        if (c.FixedAc is int fixedAc)
        {
            parts.Add(new ModEntry("stat block", fixedAc));
        }
        else
        {
            if (c.Equipped.Armor is not null && rules.Armor.TryGetValue(c.Equipped.Armor, out var armor))
            {
                parts.Add(new ModEntry(armor.Name, armor.BaseAc));
                int d = armor.DexCap is int cap ? Math.Min(dex, cap) : dex;
                if (d != 0) parts.Add(new ModEntry("Dex", d));
            }
            else
            {
                int baseAc = 10;
                string label = "unarmored";
                foreach (var m in Modifiers(rules, c))
                    if (m.Mod.Stat == ModStat.AcBase && Matches(c, m.Mod, info) && ValueOf(c, m.Mod) > baseAc)
                    { baseAc = ValueOf(c, m.Mod); label = m.Label; }
                parts.Add(new ModEntry(label, baseAc));
                if (dex != 0) parts.Add(new ModEntry("Dex", dex));
            }
            if (c.Equipped.Shield is not null && rules.Armor.TryGetValue(c.Equipped.Shield, out var shield) && c.ArmorTraining.Contains("shield"))
                parts.Add(new ModEntry(shield.Name, shield.AcBonus));
        }
        foreach (var m in Modifiers(rules, c))
            if (m.Mod.Stat == ModStat.Ac && Matches(c, m.Mod, info))
                parts.Add(new ModEntry(m.Label, ValueOf(c, m.Mod)));
        foreach (var m in Modifiers(rules, c))
            if (m.Mod.Stat == ModStat.AcMin && Matches(c, m.Mod, info) && ValueOf(c, m.Mod) - parts.Sum(p => p.Value) is > 0 and var lift)
                parts.Add(new ModEntry(m.Label, lift));
        return (parts.Sum(p => p.Value), parts);
    }

    public static int ArmorClass(Rulepack rules, Creature c) => ArmorClassDetail(rules, c).Total;

    /// <summary>True when the creature wears armor it lacks training with (Disadvantage on Str/Dex D20 Tests, no spellcasting).</summary>
    public static bool ArmorWithoutTraining(Rulepack rules, Creature c) =>
        c.Equipped.Armor is not null && rules.Armor.TryGetValue(c.Equipped.Armor, out var a) && !c.ArmorTraining.Contains(a.Category);

    // ---------------- speed, senses ----------------

    /// <summary>Current walking speed in feet: base + modifiers − 5 × Exhaustion, −10 in too-heavy armor, 0 under a Speed-0 condition.</summary>
    public static int Speed(Rulepack rules, Creature c)
    {
        if (HasFlag(rules, c, r => r.SpeedZero)) return 0;
        int speed = c.Speed + SumFlat(rules, c, ModStat.Speed, new RollInfo());
        if (c.Equipped.Armor is not null && rules.Armor.TryGetValue(c.Equipped.Armor, out var a) && a.StrengthRequired > 0 && c.Abilities.Str < a.StrengthRequired)
            speed -= 10;
        speed -= 5 * c.Exhaustion;
        return Math.Max(0, speed);
    }

    public static int Darkvision(Rulepack rules, Creature c)
    {
        int dv = c.Senses.TryGetValue("darkvision", out var s) ? s : 0;
        foreach (var m in Modifiers(rules, c))
            if (m.Mod.Stat == ModStat.Darkvision) dv = Math.Max(dv, ValueOf(c, m.Mod));
        return dv;
    }

    // ---------------- bonuses ----------------

    /// <summary>Base bonus for an ability check with an optional skill (proficiency, expertise, stat-block override). Flat modifiers from effects are added by <see cref="Checks"/>.</summary>
    public static (int Total, List<ModEntry> Parts) CheckBonus(Rulepack rules, Creature c, Ability ability, string? skill, bool toolProficient = false)
    {
        var parts = new List<ModEntry>();
        if (skill is not null && c.SkillBonusOverrides.TryGetValue(skill, out int over) && rules.Skills.TryGetValue(skill, out var sd) && sd.Ability == ability)
        {
            parts.Add(new ModEntry($"{sd.Name} (stat block)", over));
            return (over, parts);
        }
        parts.Add(new ModEntry(ability.ToString(), c.Mod(ability)));
        if (skill is not null && c.Expertise.Contains(skill) && c.SkillProficiencies.Contains(skill))
            parts.Add(new ModEntry("expertise", c.ProficiencyBonus * 2));
        else if ((skill is not null && c.SkillProficiencies.Contains(skill)) || toolProficient)
            parts.Add(new ModEntry("proficiency", c.ProficiencyBonus));
        else if (skill is not null && c.HasFeature("jack_of_all_trades"))
            parts.Add(new ModEntry("Jack of All Trades", c.ProficiencyBonus / 2));
        return (parts.Sum(p => p.Value), parts);
    }

    public static (int Total, List<ModEntry> Parts) SaveBonus(Rulepack rules, Creature c, Ability ability)
    {
        var parts = new List<ModEntry>();
        string key = ability.ToString().ToLowerInvariant();
        if (c.SaveBonusOverrides.TryGetValue(key, out int over))
        {
            parts.Add(new ModEntry($"{ability} save (stat block)", over));
            return (over, parts);
        }
        parts.Add(new ModEntry(ability.ToString(), c.Mod(ability)));
        if (c.SaveProficiencies.Contains(ability)) parts.Add(new ModEntry("proficiency", c.ProficiencyBonus));
        return (parts.Sum(p => p.Value), parts);
    }

    /// <summary>Passive Perception: 10 + Wisdom (Perception) bonus, ±5 for Advantage/Disadvantage (SRD 5.2.1 Rules Glossary).</summary>
    public static int PassivePerception(Rulepack rules, Creature c)
    {
        var info = new RollInfo { Ability = Ability.Wis, Skill = "perception" };
        int extra = SumFlat(rules, c, ModStat.PassivePerception, info) + SumFlat(rules, c, ModStat.Check, info) - 2 * c.Exhaustion;
        bool adv = false, dis = HasFlag(rules, c, r => r.CheckDisadvantage && !r.OnlyWhileSourceVisible);
        foreach (var m in Modifiers(rules, c))
            if (m.Mod.Stat == ModStat.Check && m.Mod.Adv is { } a && Matches(c, m.Mod, info))
            { if (a == AdvantageState.Advantage) adv = true; else if (a == AdvantageState.Disadvantage) dis = true; }
        if (adv != dis) extra += adv ? 5 : -5;
        if (c.PassivePerceptionOverride is int ppo) return ppo + extra;
        return 10 + CheckBonus(rules, c, Ability.Wis, "perception").Total + extra;
    }

    public static Ability SpellAbility(Rulepack rules, Creature c)
    {
        if (c.SpellcastingAbility is { } a) return a;
        if (c.ClassId is not null && rules.Classes.TryGetValue(c.ClassId, out var cls) && cls.Spellcasting is { } sp) return sp.Ability;
        return Ability.Int;
    }

    /// <summary>Spell save DC = 8 + spellcasting ability modifier + Proficiency Bonus (SRD 5.2.1 p.104).</summary>
    public static int SpellSaveDc(Rulepack rules, Creature c) =>
        c.SpellSaveDcOverride ?? 8 + c.Mod(SpellAbility(rules, c)) + c.ProficiencyBonus + SumFlat(rules, c, ModStat.SpellDc, new RollInfo());

    /// <summary>Spell attack modifier = spellcasting ability modifier + Proficiency Bonus.</summary>
    public static int SpellAttackBonus(Rulepack rules, Creature c) =>
        c.SpellAttackOverride ?? c.Mod(SpellAbility(rules, c)) + c.ProficiencyBonus;

    public static int InitiativeBonus(Rulepack rules, Creature c) =>
        (c.InitiativeBonusOverride ?? c.Mod(Ability.Dex)) + SumFlat(rules, c, ModStat.Initiative, new RollInfo { Ability = Ability.Dex });

    /// <summary>HP maximum bonus from features and lineage (Dwarven Toughness); baked into <see cref="Creature.MaxHp"/> by the builder.</summary>
    public static int FeatureHpBonus(Rulepack rules, Creature c)
    {
        int bonus = 0;
        foreach (var m in Modifiers(rules, c))
        {
            if (m.Effect is not null) continue;
            if (m.Mod.Stat == ModStat.MaxHp) bonus += ValueOf(c, m.Mod);
            else if (m.Mod.Stat == ModStat.HpPerLevel) bonus += ValueOf(c, m.Mod) * c.Level;
        }
        return bonus;
    }

    /// <summary>Current hit point maximum: the stored maximum plus timed changes (Aid).</summary>
    public static int MaxHp(Rulepack rules, Creature c)
    {
        int max = c.MaxHp;
        foreach (var e in c.Effects)
            foreach (var m in e.Modifiers)
                if (m.Stat == ModStat.MaxHp) max += ValueOf(c, m);
        return Math.Max(0, max);
    }

    public static int CritRange(Rulepack rules, Creature c, RollInfo info)
    {
        int range = 20;
        foreach (var m in Modifiers(rules, c))
            if (m.Mod.Stat == ModStat.CritRange && Matches(c, m.Mod, info)) range = Math.Min(range, ValueOf(c, m.Mod));
        return range;
    }

    // ---------------- damage adjustment ----------------

    private static bool TypeMatch(string? listed, string type) => listed == "all" || string.Equals(listed, type, StringComparison.OrdinalIgnoreCase);

    public static bool IsImmune(Rulepack rules, Creature c, string type) =>
        c.Immunities.Any(t => TypeMatch(t, type))
        || Conditions(rules, c).Any(x => x.Def.Rules.Immunities.Any(t => TypeMatch(t, type)))
        || Modifiers(rules, c).Any(m => m.Mod.Stat == ModStat.Immunity && TypeMatch(m.Mod.DamageType, type));

    public static bool IsResistant(Rulepack rules, Creature c, string type) =>
        c.Resistances.Any(t => TypeMatch(t, type))
        || Conditions(rules, c).Any(x => x.Def.Rules.Resistances.Any(t => TypeMatch(t, type)))
        || Modifiers(rules, c).Any(m => m.Mod.Stat == ModStat.Resistance && TypeMatch(m.Mod.DamageType, type));

    public static bool IsVulnerable(Rulepack rules, Creature c, string type) =>
        c.Vulnerabilities.Any(t => TypeMatch(t, type))
        || Modifiers(rules, c).Any(m => m.Mod.Stat == ModStat.Vulnerability && TypeMatch(m.Mod.DamageType, type));

    // ---------------- weapons, actions, spells ----------------

    public static bool TrainedWith(Creature c, WeaponDef w)
    {
        if (c.WeaponTraining.Contains(w.Category) || c.WeaponTraining.Contains(w.Id) || !w.Ranged && c.HasFeature("pact_of_the_blade")) return true;
        if (w.Category == "martial" && w.Has("light") && c.WeaponTraining.Contains("martial_light")) return true;
        return w.Category == "martial" && c.WeaponTraining.Contains("martial_finesse_or_light") && (w.Has("finesse") || w.Has("light"));
    }

    /// <summary>The creature can use this weapon's mastery property (has chosen it and is trained).</summary>
    public static bool HasMastery(Creature c, WeaponDef w) => w.Mastery is not null && c.WeaponMasteries.Contains(w.Id) && TrainedWith(c, w);

    /// <summary>Attacks per Attack action (Extra Attack).</summary>
    public static int AttacksPerAction(Rulepack rules, Creature c)
    {
        int n = 1;
        foreach (var fid in c.Features)
            if (rules.Features.TryGetValue(fid, out var f) && f.Grants?.AttacksPerAction is int k) n = Math.Max(n, k);
        return n;
    }

    /// <summary>Standard actions the creature may take as a Bonus Action (Cunning Action, Nimble Escape).</summary>
    public static IEnumerable<string> BonusActionOptions(Rulepack rules, Creature c)
    {
        var set = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var fid in c.Features)
            if (rules.Features.TryGetValue(fid, out var f) && f.Grants is { } g)
                foreach (var o in g.BonusActionOptions) set.Add(o);
        foreach (var a in c.BonusActions)
            if (a.Kind == MonsterActionKind.Options)
                foreach (var o in a.Options) set.Add(o);
        return set;
    }

    /// <summary>All spells the creature can currently cast (cantrips, prepared, always prepared, slot-free).</summary>
    public static List<string> CastableSpells(Creature c) =>
        c.Cantrips.Concat(c.PreparedSpells).Concat(c.AlwaysPrepared).Concat(c.FreeSpells.Keys).Distinct().ToList();
}
