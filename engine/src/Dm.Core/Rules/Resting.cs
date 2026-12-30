using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>Per-character decisions for a rest; omitted characters use sensible defaults.</summary>
public sealed class RestChoices
{
    /// <summary>Short Rest: Hit Dice to spend. Null = spend dice while more than a die's average is missing.</summary>
    public int? HitDice { get; set; }
    /// <summary>Wizard, Short Rest: slot levels to recover with Arcane Recovery. Null = automatic (highest first).</summary>
    public List<int>? ArcaneRecovery { get; set; }
    /// <summary>Long Rest (or Wizard Short Rest via Memorize Spell: one swap): the new list of prepared spells. Null = keep.</summary>
    public List<string>? PreparedSpells { get; set; }
    /// <summary>Long Rest: replace one weapon mastery: [old, new].</summary>
    public List<string>? SwapMastery { get; set; }
}

public sealed record RestResult(bool Ok, string? Error);

/// <summary>Short and Long Rests (SRD 5.2.1 Rules Glossary). Call when the rest completes uninterrupted; an interrupted Short Rest confers nothing, so simply do not call.</summary>
public static class Resting
{
    public const int ShortRestMinutes = 60;
    public const int LongRestMinutes = 480;
    public const int LongRestGapMinutes = 16 * 60;

    /// <summary>Why this creature cannot start the rest, or null.</summary>
    public static string? CannotRest(RulesContext ctx, Creature c, bool longRest)
    {
        if (c.Dead) return $"{c.Name} is dead.";
        if (ctx.Encounter is { Over: false }) return "Cannot rest during combat.";
        if (c.Hp < 1) return $"{c.Name} needs at least 1 Hit Point to start a rest.";
        if (longRest && ctx.WorldMinutes - c.LastLongRestEndMinutes < LongRestGapMinutes)
            return $"{c.Name} must wait 16 hours after a Long Rest before starting another.";
        return null;
    }

    /// <summary>A 1-hour Short Rest: spend Hit Dice, regain short-rest resources, Arcane Recovery, Memorize Spell.</summary>
    public static RestResult ShortRest(RulesContext ctx, IEnumerable<Creature> party, IReadOnlyDictionary<string, RestChoices>? choices = null)
    {
        var list = party.Where(c => !c.Dead).ToList();
        foreach (var c in list.Where(c => c.Hp >= 1))
            if (CannotRest(ctx, c, false) is { } why) return new RestResult(false, why);
        Lifecycle.AdvanceTime(ctx, ShortRestMinutes);
        foreach (var c in list)
        {
            if (c.Hp < 1) continue;   // a creature at 0 HP cannot start a rest; a Stable one wakes by itself after 1d4 hours
            var ch = choices is not null && choices.TryGetValue(c.Id, out var x) ? x : null;
            SpendHitDice(ctx, c, ch?.HitDice);
            foreach (var (id, pool) in c.Resources.OrderBy(k => k.Key, StringComparer.Ordinal))
            {
                if (pool.Recharge == "short_rest") Resources.Restore(ctx, c, id);
                else if (pool.ShortRestRegain > 0 && pool.Current < pool.Max) Resources.Restore(ctx, c, id, pool.ShortRestRegain);
            }
            if (c.HasFeature("arcane_recovery")) ArcaneRecovery(ctx, c, ch?.ArcaneRecovery);
            if (c.HasFeature("sorcerous_restoration")) Metamagic.Restore(ctx, c);
            if (c.HasFeature("memorize_spell") && ch?.PreparedSpells is { } prep)
            {
                // Memorize Spell: replace one prepared spell with another from the spellbook.
                var removed = c.PreparedSpells.Except(prep).ToList();
                var added = prep.Except(c.PreparedSpells).ToList();
                if (removed.Count == 1 && added.Count == 1 && c.Spellbook.Contains(added[0]) && ctx.Rules.Spells.ContainsKey(added[0]))
                    c.PreparedSpells[c.PreparedSpells.IndexOf(removed[0])] = added[0];
            }
        }
        ctx.Emit(new GameEvent(RuleEvents.RestFinished, "The party finishes a Short Rest.")
            .With("kind", "short").With("creatures", list.Select(c => c.Id).ToList()).With("minutes", ShortRestMinutes));
        return new RestResult(true, null);
    }

    /// <summary>Spends Hit Dice: each heals die + Constitution modifier (minimum 1).</summary>
    public static int SpendHitDice(RulesContext ctx, Creature c, int? count)
    {
        if (!c.Resources.TryGetValue("hit_dice", out var pool)) return 0;
        var rolls = new List<int>();
        int healed = 0;
        int con = c.Mod(Ability.Con);
        int max = Stats.MaxHp(ctx.Rules, c);
        while (pool.Current > 0 && c.Hp < max)
        {
            if (count is int n ? rolls.Count >= n : max - c.Hp < (c.HitDie + 1) / 2 + con && rolls.Count > 0 || max - c.Hp <= Math.Max(1, con)) break;
            pool.Current--;
            int roll = ctx.Rng.Die(c.HitDie);
            rolls.Add(roll);
            int before = c.Hp;
            c.Hp = Math.Min(max, c.Hp + Math.Max(1, roll + con));
            healed += c.Hp - before;
        }
        if (rolls.Count > 0)
            ctx.Emit(new GameEvent(RuleEvents.HitDiceSpent, $"{c.Name} spends {rolls.Count} Hit Dice and regains {healed} HP.", c.Id)
                .With("dice", rolls).With("healed", healed).With("hit_dice_left", pool.Current).With("hp", c.Hp));
        return healed;
    }

    /// <summary>Arcane Recovery (SRD 5.2.1 p.78): recover slots with combined level ≤ half the Wizard level (round up), none of level 6+; once per Long Rest.</summary>
    public static List<int> ArcaneRecovery(RulesContext ctx, Creature c, List<int>? wanted = null)
    {
        var recovered = new List<int>();
        if (c.ResourceLeft("arcane_recovery") <= 0) return recovered;
        int budget = (c.Level + 1) / 2;
        var order = wanted ?? Enumerable.Range(1, 5).Reverse().SelectMany(l => Enumerable.Repeat(l, 4)).ToList();
        foreach (int level in order)
        {
            if (level is < 1 or > 5 || level > budget) continue;
            if (!c.Resources.TryGetValue(Creature.SlotKey(level), out var pool) || pool.Current >= pool.Max) continue;
            pool.Current++;
            budget -= level;
            recovered.Add(level);
        }
        if (recovered.Count > 0)
        {
            c.Resources["arcane_recovery"].Current--;
            ctx.Emit(new GameEvent(RuleEvents.FeatureUsed, $"{c.Name} recovers spell slots with Arcane Recovery.", c.Id)
                .With("feature", "arcane_recovery").With("name", "Arcane Recovery").With("slots", recovered));
        }
        return recovered;
    }

    /// <summary>
    /// An 8-hour Long Rest (4 hours for a creature with Trance still takes the party's 8): regain all HP and all Hit Dice,
    /// all resources, reduce Exhaustion by 1, end timed effects, Heroic Inspiration for the Resourceful.
    /// </summary>
    public static RestResult LongRest(RulesContext ctx, IEnumerable<Creature> party, IReadOnlyDictionary<string, RestChoices>? choices = null)
    {
        var list = party.Where(c => !c.Dead).ToList();
        foreach (var c in list)
            if (CannotRest(ctx, c, true) is { } why) return new RestResult(false, why);
        Lifecycle.AdvanceTime(ctx, LongRestMinutes);
        foreach (var c in list)
        {
            var ch = choices is not null && choices.TryGetValue(c.Id, out var x) ? x : null;
            // Timed effects (including Aid's raised maximum) are over after 8 hours; AdvanceTime removed them.
            c.TempHp = 0;
            int max = Stats.MaxHp(ctx.Rules, c);
            if (c.Hp < max) Health.Heal(ctx, c, max - c.Hp, null, "long_rest");
            foreach (var id in c.Resources.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList())
            {
                var pool = c.Resources[id];
                if (pool.Recharge is "long_rest" or "short_rest" && pool.Current < pool.Max) Resources.Restore(ctx, c, id);
            }
            if (c.Exhaustion > 0) Lifecycle.ChangeExhaustion(ctx, c, -1);
            c.DeathSaves = new DeathSaves();
            c.LastLongRestEndMinutes = ctx.WorldMinutes;
            if (!c.HeroicInspiration && c.Features.Any(f => ctx.Rules.Features.TryGetValue(f, out var fd) && fd.Grants?.HeroicInspirationOnLongRest == true))
            {
                c.HeroicInspiration = true;
                ctx.Emit(new GameEvent(RuleEvents.InspirationChanged, $"{c.Name} gains Heroic Inspiration.", c.Id).With("has", true).With("reason", "resourceful"));
            }
            if (ch?.PreparedSpells is { } prep) Prepare(ctx.Rules, c, prep);
            if (ch?.SwapMastery is { Count: 2 } swap && c.WeaponMasteries.Contains(swap[0]) && !c.WeaponMasteries.Contains(swap[1])
                && ctx.Rules.Weapons.TryGetValue(swap[1], out var w) && w.Mastery is not null && Stats.TrainedWith(c, w))
                c.WeaponMasteries[c.WeaponMasteries.IndexOf(swap[0])] = swap[1];
        }
        ctx.Emit(new GameEvent(RuleEvents.RestFinished, "The party finishes a Long Rest.")
            .With("kind", "long").With("creatures", list.Select(c => c.Id).ToList()).With("minutes", LongRestMinutes));
        return new RestResult(true, null);
    }

    /// <summary>Replaces the prepared list after a Long Rest. Returns problems; changes nothing if there are any.</summary>
    public static List<string> Prepare(Rulepack rules, Creature c, List<string> spells)
    {
        var p = new List<string>();
        if (c.ClassId is null || !rules.Classes.TryGetValue(c.ClassId, out var cls) || cls.Spellcasting is not { } sc) { p.Add($"{c.Name} does not prepare spells."); return p; }
        int limit = sc.Prepared[Math.Clamp(c.Level - 1, 0, sc.Prepared.Count - 1)];
        int maxLevel = sc.Slots[Math.Clamp(c.Level - 1, 0, sc.Slots.Count - 1)].Count;
        var wanted = spells.Distinct().Where(s => !c.AlwaysPrepared.Contains(s)).ToList();
        if (wanted.Count > limit) p.Add($"{c.Name} can prepare {limit} spells.");
        foreach (var s in wanted)
        {
            if (!rules.Spells.TryGetValue(s, out var def)) { p.Add($"Unknown spell '{s}'."); continue; }
            if (def.Level < 1 || def.Level > maxLevel || !def.Classes.Contains(cls.Id)) p.Add($"{def.Name} cannot be prepared by a level {c.Level} {cls.Name}.");
            else if (sc.Spellbook && !c.Spellbook.Contains(s)) p.Add($"{def.Name} is not in the spellbook.");
        }
        if (p.Count == 0) c.PreparedSpells = wanted;
        return p;
    }
}

/// <summary>Using items outside combat, and looking after the dying.</summary>
public static class Items
{
    /// <summary>Uses a consumable or usable item outside an encounter. Returns an error or null.</summary>
    public static string? Use(RulesContext ctx, Creature actor, string itemId, Creature? target = null)
    {
        if (!ctx.Rules.Gear.TryGetValue(itemId, out var item)) return $"'{itemId}' is not a usable item.";
        if (actor.ItemCount(itemId) <= 0) return $"{actor.Name} has no {item.Name}.";
        if (item.Use is not { } use) return $"{item.Name} has no defined use; ask the DM to adjudicate it.";
        target ??= actor;
        if (use.Effects.Count == 0)
        {
            if (use.Handler != "healers_kit") return $"{item.Name} needs the DM to adjudicate its use.";
            if (!Health.IsDying(target)) return $"{target.Name} is not dying.";
        }
        Combat.CombatEngine.UseItem(ctx, actor, item, target);
        return null;
    }

    /// <summary>After a fight: recover half of the ammunition spent, rounded down (SRD 5.2.1 p.89, Ammunition).</summary>
    public static int RecoverAmmunition(Creature c, string ammunitionId, int spent)
    {
        int back = spent / 2;
        c.AddItem(ammunitionId, back);
        return back;
    }

    /// <summary>A Stable creature at 0 HP regains 1 HP after 1d4 hours (SRD 5.2.1 p.17). Returns the hours rolled.</summary>
    public static int RecoverStable(RulesContext ctx, Creature c)
    {
        if (c.Dead || c.Hp > 0 || !c.Stable) return 0;
        int hours = ctx.Rng.Die(4);
        Health.Heal(ctx, c, 1, null, "stable_recovery");
        return hours;
    }
}
