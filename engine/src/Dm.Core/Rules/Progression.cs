using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Rules;

/// <summary>Choices for a level-up; anything left null uses the class defaults.</summary>
public sealed class LevelUpChoices
{
    public string? Subclass { get; set; }
    /// <summary>Ability Score Improvement: one ability (+2) or two (+1 each).</summary>
    public List<Ability>? Asi { get; set; }
    /// <summary>Feat taken instead of the Ability Score Improvement (must exist in the rulepack).</summary>
    public string? Feat { get; set; }
    public List<string>? NewCantrips { get; set; }
    public List<string>? NewPreparedSpells { get; set; }
    public List<string>? NewSpellbookSpells { get; set; }
    public List<string>? WeaponMasteries { get; set; }
    public Dictionary<string, string> FeatureChoices { get; set; } = new();
}

/// <summary>Experience points and level advancement (SRD 5.2.1 pp.23–24).</summary>
public static class Progression
{
    /// <summary>XP for the enemies the winning side defeated (dead, at 0 HP or surrendered), split evenly among the winners still alive.</summary>
    public static (int Total, int Each, List<Creature> Recipients) EncounterXp(RulesContext ctx, Encounter enc)
    {
        string? winner = enc.WinningSide;
        int total = 0;
        var recipients = new List<Creature>();
        foreach (var cb in enc.Combatants)
        {
            var c = ctx.Find(cb.CreatureId);
            if (c is null) continue;
            if (cb.Side == winner)
            {
                if (!c.Dead && c.Kind is CreatureKind.Pc or CreatureKind.Companion) recipients.Add(c);
            }
            else if (cb.Side != Sides.Neutral && !cb.Bystander && (c.Dead || c.Hp <= 0 || cb.Surrendered || Stats.Has(ctx.Rules, c, "unconscious")))
                total += c.XpValue;
        }
        int each = recipients.Count == 0 ? 0 : total / recipients.Count;
        return (total, each, recipients);
    }

    public static void AwardXp(RulesContext ctx, Creature c, int amount)
    {
        if (amount <= 0) return;
        c.Xp += amount;
        ctx.Emit(new GameEvent(RuleEvents.XpAwarded, $"{c.Name} gains {amount} XP.", c.Id)
            .With("amount", amount).With("total", c.Xp).With("level_available", ctx.Rules.LevelForXp(c.Xp)));
    }

    /// <summary>True when the character's XP total qualifies for a higher level than it has.</summary>
    public static bool CanLevelUp(Rulepack rules, Creature c) => c.ClassId is not null && rules.LevelForXp(c.Xp) > c.Level;

    /// <summary>Fixed hit points gained per level after the first: half the Hit Die + 1, plus the Constitution modifier (minimum 1). SRD 5.2.1 p.23.</summary>
    public static int FixedHpPerLevel(int hitDie, int conMod) => Math.Max(1, hitDie / 2 + 1 + conMod);

    /// <summary>Hit points the next level brings from features (Dwarven Toughness, Draconic Resilience), tried on a copy; ability increases are left out.</summary>
    public static int FeatureHpAtNextLevel(Rulepack rules, Creature c)
    {
        var copy = System.Text.Json.JsonSerializer.Deserialize<Creature>(System.Text.Json.JsonSerializer.Serialize(c, Common.Json.Options), Common.Json.Options)!;
        return LevelUp(rules, copy).Count > 0 ? 0 : Stats.FeatureHpBonus(rules, copy) - Stats.FeatureHpBonus(rules, c);
    }

    /// <summary>
    /// Advances a character one level: hit points (fixed value), proficiency bonus, class and subclass features,
    /// spell slots, cantrips and prepared spells, resource maximums. Returns problems (and changes nothing) if the choices are illegal.
    /// </summary>
    public static List<string> LevelUp(Rulepack rules, Creature c, LevelUpChoices? choices = null, RulesContext? ctx = null)
    {
        choices ??= new LevelUpChoices();
        var problems = new List<string>();
        if (c.ClassId is null || !rules.Classes.TryGetValue(c.ClassId, out var cls)) { problems.Add($"{c.Name} has no class."); return problems; }
        int newLevel = c.Level + 1;
        if (newLevel > 20) { problems.Add("Level 20 is the maximum."); return problems; }
        if (cls.Levels.All(l => l.Level != newLevel)) { problems.Add($"The rulepack has no {cls.Name} data for level {newLevel}."); return problems; }
        if (newLevel == cls.SubclassLevel && choices.Subclass is not null && cls.Subclasses.All(s => s.Id != choices.Subclass))
            problems.Add($"Unknown {cls.Name} subclass '{choices.Subclass}'.");
        if (choices.Asi is { } asi && (asi.Count is < 1 or > 2 || asi.Distinct().Count() != asi.Count)) problems.Add("Ability Score Improvement takes one ability (+2) or two different abilities (+1 each).");
        if (choices.Feat is not null && (!rules.Features.TryGetValue(choices.Feat, out var feat) || feat.Kind != "feat")) problems.Add($"Unknown feat '{choices.Feat}'.");
        if (problems.Count > 0) return problems;

        WildShape.GiveBack(c);   // one grows in one's own body
        int hpBonusBefore = Stats.FeatureHpBonus(rules, c);
        int conBefore = c.Mod(Ability.Con);
        int maxBefore = c.MaxHp;
        c.Level = newLevel;
        c.ProficiencyBonus = rules.ProficiencyForLevel(newLevel);
        var gained = new List<string>();
        var build = new CharacterBuilder.Context(rules, c, cls, choices.FeatureChoices, new List<string>()) { LevelUp = choices };
        foreach (var fid in cls.FeaturesAt(newLevel)) { build.Gain(fid); gained.Add(fid); }
        if (newLevel == cls.SubclassLevel && c.SubclassId is null && cls.Subclasses.Count > 0)
            c.SubclassId = choices.Subclass ?? cls.Subclasses[0].Id;
        var sub = cls.Subclasses.Find(s => s.Id == c.SubclassId);
        if (sub is not null)
        {
            if (sub.Features.TryGetValue(newLevel.ToString(), out var sf))
                foreach (var fid in sf) { build.Gain(fid); gained.Add(fid); }
            if (sub.AlwaysPrepared.TryGetValue(newLevel.ToString(), out var ap))
                foreach (var s in ap) if (!c.AlwaysPrepared.Contains(s)) c.AlwaysPrepared.Add(s);
        }
        build.ApplyLineageSpells();
        build.UpdateSpellcasting();
        build.UpdateWeaponMasteries(choices.WeaponMasteries);
        build.RefreshResources();

        int con = c.Mod(Ability.Con);
        int gain = FixedHpPerLevel(cls.HitDie, con);
        gain += (con - conBefore) * (newLevel - 1);               // a Constitution increase is retroactive
        gain += Stats.FeatureHpBonus(rules, c) - hpBonusBefore;   // per-level bonuses (Dwarven Toughness)
        c.MaxHp = maxBefore + gain;
        c.Hp = Math.Min(c.MaxHp, c.Hp + gain);
        ctx?.Emit(new GameEvent(RuleEvents.LevelUp, $"{c.Name} reaches level {newLevel}.", c.Id)
            .With("level", newLevel).With("hp_gained", gain).With("max_hp", c.MaxHp).With("features", gained));
        return problems;
    }
}
