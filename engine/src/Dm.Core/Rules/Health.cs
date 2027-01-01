using System.Text.Json.Nodes;
using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>An amount of damage of one type, before the target's resistances.</summary>
public sealed record DamagePacket(int Amount, string Type);

public sealed class DamageOptions
{
    /// <summary>Damage added to the first damage an effect deals (a mark on the target: Hex, Hunter's Mark).</summary>
    public List<DamagePacket>? Extra { get; set; }
    public string? SourceId { get; set; }
    public string? Key { get; set; }
    public bool Crit { get; set; }
    /// <summary>A melee attacker chose to knock the target out instead of killing it (SRD 5.2.1 Rules Glossary).</summary>
    public bool KnockOut { get; set; }
    /// <summary>Taken off the total (Stone's Endurance).</summary>
    public int Reduce { get; set; }
    /// <summary>Halve the total after resistances (Uncanny Dodge), rounding down.</summary>
    public bool Halve { get; set; }
}

public sealed class DamageResult
{
    public string TargetId { get; set; } = "";
    /// <summary>Total damage after immunity, resistance and vulnerability.</summary>
    public int Total { get; set; }
    public int TempHpAbsorbed { get; set; }
    public int HpBefore { get; set; }
    public int HpAfter { get; set; }
    public bool Downed { get; set; }
    public bool Died { get; set; }
    public List<(string Type, int Rolled, int Final, string? Note)> Parts { get; set; } = new();
}

/// <summary>Hit points: damage, healing, temporary hit points, dropping to 0, death saves (SRD 5.2.1 pp.16–18).</summary>
public static class Health
{
    /// <summary>Monsters and NPCs die at 0 HP; player characters and companions fall Unconscious and make death saves (SRD 5.2.1 p.17).</summary>
    public static bool DiesAtZero(Creature c) => c.Kind is CreatureKind.Monster or CreatureKind.Npc;

    /// <summary>
    /// Applies damage: immunity → 0, Resistance halves (round down), then Vulnerability doubles; temporary HP absorb first;
    /// handles 0 HP, massive damage, death-save failures, effects that end on damage and the Concentration save.
    /// </summary>
    public static DamageResult ApplyDamage(RulesContext ctx, Creature target, IEnumerable<DamagePacket> packets, DamageOptions? opts = null)
    {
        opts ??= new DamageOptions();
        var rules = ctx.Rules;
        var res = new DamageResult { TargetId = target.Id, HpBefore = target.Hp, HpAfter = target.Hp };
        if (target.Dead) return res;
        int total = 0;
        foreach (var p in packets)
        {
            int amount = Math.Max(0, p.Amount);
            string? note = null;
            if (Stats.IsImmune(rules, target, p.Type)) { amount = 0; note = "immune"; }
            else
            {
                if (Stats.IsResistant(rules, target, p.Type)) { amount /= 2; note = "resistant"; }
                if (Stats.IsVulnerable(rules, target, p.Type)) { amount *= 2; note = note is null ? "vulnerable" : "resistant+vulnerable"; }
            }
            res.Parts.Add((p.Type, p.Amount, amount, note));
            total += amount;
        }
        if (opts.Halve) total /= 2;
        total = Math.Max(0, total - opts.Reduce);
        res.Total = total;
        int maxHp = Stats.MaxHp(rules, target);
        bool wasAtZero = target.Hp <= 0;
        string? deathReason = null;
        bool knockedOut = false;
        if (total > 0)
        {
            int absorbed = Math.Min(target.TempHp, total);
            target.TempHp -= absorbed;
            res.TempHpAbsorbed = absorbed;
            int rem = total - absorbed;
            if (wasAtZero)
            {
                // Damage at 0 HP: a death save failure (two on a critical hit); damage ≥ HP maximum kills (SRD 5.2.1 p.18).
                if (rem >= maxHp) deathReason = "massive_damage";
                else if (rem > 0)
                {
                    target.Stable = false;
                    target.DeathSaves.Failures += opts.Crit ? 2 : 1;
                    if (target.DeathSaves.Failures >= 3) deathReason = "death_saves";
                }
            }
            else if (rem > 0)
            {
                int after = target.Hp - rem;
                if (after <= 0)
                {
                    int overflow = -after;
                    bool radiant = res.Parts.Any(x => x.Type == "radiant" && x.Final > 0);
                    if (target.HasFeature("undead_fortitude") && !radiant && !opts.Crit
                        && Checks.SavingThrow(ctx, target, Ability.Con, 5 + total, new RollOptions { Label = "Undead Fortitude", Key = "undead_fortitude" }).Success)
                    {
                        target.Hp = 1;
                    }
                    else if (opts.KnockOut)
                    {
                        target.Hp = 1;
                        knockedOut = true;
                    }
                    else if (overflow < maxHp && target.HasFeature("relentless_endurance") && target.ResourceLeft("relentless_endurance") > 0)
                    {
                        // Relentless Endurance (Orc, SRD 5.2.1 p.86): drop to 1 HP instead of 0, once per Long Rest.
                        target.Hp = 1;
                        Resources.Spend(ctx, target, "relentless_endurance", 1);
                    }
                    else if (overflow < maxHp && DiesAtZero(target) && ctx.Encounter is { Over: false } fight && fight.Find(target.Id)?.Side == Combat.Sides.Party)
                    {
                        // A friend who took the party's side falls senseless instead of dead (the DM's choice, SRD 5.2.1 p.17).
                        target.Hp = 1;
                        knockedOut = true;
                    }
                    else
                    {
                        target.Hp = 0;
                        if (overflow >= maxHp) deathReason = "massive_damage";
                        else if (DiesAtZero(target)) deathReason = "damage";
                        else res.Downed = true;
                    }
                }
                else target.Hp = after;
            }
        }
        res.HpAfter = target.Hp;
        res.Died = deathReason is not null;

        var parts = new JsonArray();
        foreach (var (type, rolled, final, note) in res.Parts)
        {
            var o = new JsonObject { ["type"] = type, ["rolled"] = rolled, ["final"] = final };
            if (note is not null) o["note"] = note;
            parts.Add(o);
        }
        string typeText = string.Join(" + ", res.Parts.Where(x => x.Final > 0).Select(x => $"{x.Final} {x.Type}"));
        var ev = new GameEvent(RuleEvents.DamageApplied,
            total > 0 ? $"{target.Name} takes {total} damage ({typeText})." : $"{target.Name} takes no damage.", opts.SourceId, target.Id)
            .With("amount", total).With("parts", (JsonNode)parts).With("temp_hp_absorbed", res.TempHpAbsorbed)
            .With("hp_before", res.HpBefore).With("hp_after", res.HpAfter).With("max_hp", maxHp).With("temp_hp_after", target.TempHp)
            .With("crit", opts.Crit).With("bloodied", target.Hp > 0 && target.Hp <= maxHp / 2)
            .With("downed", res.Downed || knockedOut).With("died", res.Died);
        if (opts.Key is not null) ev.With("key", opts.Key);
        ctx.Emit(ev);

        if (total > 0)
            foreach (var e in target.Effects.Where(e => e.EndsOnDamage).ToList())
                Lifecycle.Remove(ctx, target, e, "damage");
        // Pain may bring a creature back to its senses: the save is repeated with Advantage (Hideous Laughter).
        if (total > 0 && !res.Downed && deathReason is null)
            foreach (var e in target.Effects.Where(e => e.SaveEnds is { OnDamage: true }).ToList())
                if (Checks.SavingThrow(ctx, target, e.SaveEnds!.Ability ?? e.SaveAbility, e.SaveEnds.Dc ?? e.SaveDc,
                        new RollOptions { Advantage = true, Reason = "hurt", VsCondition = e.Condition, OtherId = e.SourceId, Key = e.Key }).Success)
                    Lifecycle.Remove(ctx, target, e, "saved");

        if (deathReason is not null || res.Downed || knockedOut) Spellcasting.QuarryFell(ctx, target.Id);
        // Dark One's Blessing (Fiend Patron 3): an enemy falls to the Warlock, or to anyone within 10 feet of them.
        if (!wasAtZero && (deathReason is not null || res.Downed || knockedOut))
            foreach (var w in ctx.Creatures.Values.Where(w => w.Hp > 0 && !w.Dead && w.Id != target.Id && w.HasFeature("dark_ones_blessing")).OrderBy(w => w.Id, StringComparer.Ordinal).ToList())
                if (Combat.Sides.AreEnemies(ctx, w, target) && (w.Id == opts.SourceId || w.Pos.DistanceFeet(target.Pos) <= 10))
                    GrantTempHp(ctx, w, Math.Max(1, w.Mod(Ability.Cha) + w.Level), "dark_ones_blessing");
        if (deathReason is not null) Kill(ctx, target, deathReason, opts.SourceId);
        else if (res.Downed)
        {
            target.DeathSaves = new DeathSaves();
            target.Stable = false;
            ctx.Emit(new GameEvent(RuleEvents.CreatureDowned, $"{target.Name} falls unconscious at 0 hit points.", opts.SourceId, target.Id).With("knocked_out", false));
            Lifecycle.ApplyCondition(ctx, target, "unconscious", "dying", null);
        }
        else if (knockedOut)
        {
            ctx.Emit(new GameEvent(RuleEvents.CreatureDowned, $"{target.Name} is knocked out.", opts.SourceId, target.Id).With("knocked_out", true));
            Lifecycle.ApplyCondition(ctx, target, "unconscious", "knocked_out", opts.SourceId, DurationSpec.Hours(1));   // they come round after a Short Rest
        }
        else if (total > 0 && target.Hp > 0)
        {
            // Damage absorbed by temporary hit points still forces the save.
            Concentration.CheckOnDamage(ctx, target, total);
        }
        return res;
    }

    public static void Kill(RulesContext ctx, Creature c, string reason, string? killerId)
    {
        if (c.Dead) return;
        c.Dead = true;
        c.Hp = 0;
        c.Stable = false;
        c.DiedAtWorldMinutes = ctx.WorldMinutes;
        Concentration.End(ctx, c, "dead");
        WildShape.Leave(ctx, c, "dead");
        c.Effects.Clear();
        ctx.Emit(new GameEvent(RuleEvents.CreatureDied, $"{c.Name} dies.", killerId, c.Id).With("reason", reason));
        Lifecycle.CheckGrapples(ctx);
        // Effects that end when their source dies (Turn Undead).
        foreach (var other in ctx.Creatures.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToList())
            foreach (var e in other.Effects.Where(e => e.SourceId == c.Id && e.Key == "turn_undead").ToList())
                Lifecycle.Remove(ctx, other, e, "source_dead");
    }

    /// <summary>Restores hit points up to the maximum; a creature at 0 HP wakes up (SRD 5.2.1 p.17). Returns the HP actually regained.</summary>
    public static int Heal(RulesContext ctx, Creature target, int amount, string? sourceId = null, string? key = null)
    {
        if (target.Dead || amount <= 0) return 0;
        int max = Stats.MaxHp(ctx.Rules, target);
        int before = target.Hp;
        target.Hp = Math.Min(max, target.Hp + amount);
        int gained = target.Hp - before;
        var ev = new GameEvent(RuleEvents.HealApplied, $"{target.Name} regains {gained} hit points.", sourceId, target.Id)
            .With("amount", gained).With("hp_before", before).With("hp_after", target.Hp).With("max_hp", max).With("from_zero", before <= 0 && gained > 0);
        if (key is not null) ev.With("key", key);
        ctx.Emit(ev);
        if (gained > 0)
        {
            if (before <= 0)
            {
                target.DeathSaves = new DeathSaves();
                target.Stable = false;
            }
            Lifecycle.RemoveByKey(ctx, target, "dying", "healed");
            Lifecycle.RemoveByKey(ctx, target, "knocked_out", "healed");
        }
        return gained;
    }

    /// <summary>Temporary hit points do not stack: the larger amount is kept (SRD 5.2.1 p.18).</summary>
    public static void GrantTempHp(RulesContext ctx, Creature target, int amount, string? key = null)
    {
        if (target.Dead || amount <= 0) return;
        if (amount > target.TempHp) target.TempHp = amount;
        var ev = new GameEvent(RuleEvents.TempHpGained, $"{target.Name} has {target.TempHp} temporary hit points.", null, target.Id)
            .With("amount", amount).With("temp_hp_after", target.TempHp);
        if (key is not null) ev.With("key", key);
        ctx.Emit(ev);
    }

    public static bool IsDying(Creature c) => !c.Dead && c.Hp <= 0 && !c.Stable && !DiesAtZero(c);

    /// <summary>
    /// A Death Saving Throw (SRD 5.2.1 p.17): 10+ succeeds; three successes → Stable, three failures → dead;
    /// a natural 1 counts as two failures, a natural 20 restores 1 HP.
    /// </summary>
    public static D20Result? DeathSave(RulesContext ctx, Creature c)
    {
        if (!IsDying(c)) return null;
        var t = new D20Test { Kind = "death_save", Label = "Death Saving Throw", Target = 10 };
        t.Collect(ctx.Rules, c, Effects.ModStat.Save, new RollInfo());
        var r = Checks.Resolve(ctx, c, t);
        string outcome = "continue";
        if (r.Natural == 20)
        {
            outcome = "revived";
        }
        else if (r.Natural == 1) c.DeathSaves.Failures += 2;
        else if (r.Total >= 10) c.DeathSaves.Successes++;
        else c.DeathSaves.Failures++;
        if (outcome != "revived")
        {
            if (c.DeathSaves.Failures >= 3) outcome = "dead";
            else if (c.DeathSaves.Successes >= 3) outcome = "stable";
        }
        ctx.Emit(new GameEvent(RuleEvents.DeathSaveRolled, $"{c.Name} rolls a death save: {r.Total}.", c.Id)
            .With("natural", r.Natural).With("total", r.Total).With("success", r.Total >= 10 && r.Natural != 1)
            .With("successes", Math.Min(3, c.DeathSaves.Successes)).With("failures", Math.Min(3, c.DeathSaves.Failures)).With("outcome", outcome));
        if (outcome == "revived") Heal(ctx, c, 1, null, "death_save");
        else if (outcome == "dead") Kill(ctx, c, "death_saves", null);
        else if (outcome == "stable") Stabilize(ctx, c, null);
        return r;
    }

    /// <summary>Makes a dying creature Stable: it stays Unconscious at 0 HP but stops making death saves.</summary>
    public static void Stabilize(RulesContext ctx, Creature c, string? helperId)
    {
        if (c.Dead || c.Hp > 0) return;
        c.Stable = true;
        c.DeathSaves = new DeathSaves();
        ctx.Emit(new GameEvent(RuleEvents.CreatureStabilized, $"{c.Name} is stable.", helperId, c.Id));
    }

    /// <summary>Falling: 1d6 Bludgeoning per 10 feet (max 20d6); Prone on landing unless no damage was taken (SRD 5.2.1 Rules Glossary).</summary>
    public static DamageResult Fall(RulesContext ctx, Creature c, int feet)
    {
        int dice = Math.Min(20, feet / 10);
        ctx.Emit(new GameEvent(RuleEvents.Fell, $"{c.Name} falls {feet} feet.", null, c.Id).With("feet", feet).With("dice", dice));
        if (dice <= 0) return new DamageResult { TargetId = c.Id, HpBefore = c.Hp, HpAfter = c.Hp };
        int dmg = new DiceExpr(dice, 6, 0).Roll(ctx.Rng).Total;
        // Slow Fall (Monk 4): a Reaction takes five times the level off the damage.
        int softened = 0;
        if (c.HasFeature("slow_fall") && Stats.CanAct(ctx.Rules, c) && ctx.Encounter?.Find(c.Id) is not { ReactionUsed: true })
        {
            softened = 5 * c.Level;
            if (ctx.Encounter?.Find(c.Id) is { } cb) cb.ReactionUsed = true;
            ctx.Emit(new GameEvent(RuleEvents.ReactionTaken, $"{c.Name} reacts: slow fall.", c.Id).With("reaction", "slow_fall").With("auto", true));
        }
        var res = ApplyDamage(ctx, c, new[] { new DamagePacket(dmg, "bludgeoning") }, new DamageOptions { Key = "fall", Reduce = softened });
        if (res.Total > 0 && !c.Dead) Lifecycle.ApplyCondition(ctx, c, "prone", "prone", null);
        return res;
    }
}
