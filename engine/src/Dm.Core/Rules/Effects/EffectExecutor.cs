using System.Text.Json.Serialization;
using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.World;

namespace Dm.Core.Rules.Effects;

/// <summary>Who and what is producing a list of effects: supplies the numbers the effects leave open.</summary>
public sealed class EffectContext
{
    public string? SourceId { get; set; }
    /// <summary>Spell, feature, item or action id ("dm" for improvised rulings). Becomes the key of lasting effects.</summary>
    public string Key { get; set; } = "effect";
    public string Label { get; set; } = "";
    /// <summary>DC for saves whose effect does not fix one.</summary>
    public int? SaveDc { get; set; }
    /// <summary>Bonus for attack-gated effects that do not fix one.</summary>
    public int? AttackBonus { get; set; }
    /// <summary>Ability modifier added by add_ability_mod.</summary>
    public int AbilityMod { get; set; }
    /// <summary>Slot level the spell was cast with, and the spell's own level (for upcast scaling).</summary>
    public int SlotLevel { get; set; }
    public int BaseLevel { get; set; }
    public bool IsSpell { get; set; }
    public bool IsCantrip { get; set; }
    /// <summary>Lasting effects end with this concentration group.</summary>
    public string? ConcentrationGroup { get; set; }
    /// <summary>Where the effect comes from (cover for saves, direction of pushes). Defaults to the source's position.</summary>
    public GridPos? OriginPos { get; set; }
    /// <summary>Chosen point (teleport destination, summon position).</summary>
    public GridPos? Point { get; set; }
    /// <summary>Skill chosen for "$skill" modifiers (Guidance).</summary>
    public string? SkillChoice { get; set; }
    /// <summary>Extra HP added to healing (Disciple of Life).</summary>
    public int HealBonus { get; set; }
    /// <summary>Creature ids that automatically succeed on saves and take no damage on a success (Sculpt Spells; DM rulings).</summary>
    public List<string> Protected { get; set; } = new();
    /// <summary>The effect rides on a critical hit (a smite): its damage dice are doubled.</summary>
    public bool Crit { get; set; }
    /// <summary>Range in feet of attack-gated effects (from the spell).</summary>
    public int RangeFt { get; set; }

    /// <summary>Heightened Spell: this creature has Disadvantage on its first save against the spell.</summary>
    public string? HeightenedId { get; set; }
    /// <summary>Empowered Spell: how many low damage dice are rolled again, once.</summary>
    public int Empowered { get; set; }

    /// <summary>The dice of the last damage roll, and who a leaping spell has already gone for.</summary>
    [JsonIgnore] internal List<int> LastDice { get; } = new();
    [JsonIgnore] internal HashSet<string> Struck { get; } = new();
    [JsonIgnore] internal Dictionary<Effect, List<DamagePacket>> SharedRolls { get; } = new();
}

/// <summary>
/// Executes the declarative effect vocabulary. One code path for spells, features, items, monster abilities and
/// DM-improvised rulings.
/// </summary>
public static partial class EffectExecutor
{
    /// <summary>Applies each effect to each target in order. Save-gated damage is rolled once and shared by all targets (SRD 5.2.1 p.16).</summary>
    public static void Apply(RulesContext ctx, EffectContext ectx, IEnumerable<Effect> effects, IEnumerable<Creature> targets)
    {
        var list = effects.ToList();
        foreach (var target in targets.ToList())
            foreach (var e in list)
                ApplyOne(ctx, ectx, e, target);
    }

    internal static int CantripTier(int level) => level >= 17 ? 4 : level >= 11 ? 3 : level >= 5 ? 2 : 1;

    /// <summary>Rolls the dice of a damage/heal/temp-HP effect including upcast and cantrip scaling; a critical hit doubles the dice.</summary>
    public static int RollAmount(RulesContext ctx, EffectContext ectx, Effect e, bool crit = false)
    {
        var source = ctx.Find(ectx.SourceId);
        int total = e.Amount ?? 0;
        int up = Math.Max(0, ectx.SlotLevel - ectx.BaseLevel);
        ectx.LastDice.Clear();
        if (e.Dice is not null)
        {
            var d = DiceExpr.Parse(e.Dice);
            if (e.Scaling?.Cantrip == true && source is not null) d = d with { Count = d.Count * CantripTier(source.Level) };
            if (crit) d = d.Critical();
            total += Roll(d);
            for (int i = 0, extra = 0; e.Bursts && i < ectx.LastDice.Count && extra < ectx.AbilityMod; i++)
                if (ectx.LastDice[i] == d.Sides) { extra++; total += Roll(d with { Count = 1, Modifier = 0 }); }
        }
        if (up > 0 && e.Scaling?.DicePerSlotLevel is { } per)
        {
            var d = DiceExpr.Parse(per);
            d = d with { Count = d.Count * up, Modifier = d.Modifier * up };
            if (crit) d = d.Critical();
            total += Roll(d);
        }
        if (ectx.Key == "eldritch_blast" && e.Type == EffectType.Damage && source is not null && source.HasFeature("agonizing_blast")) total += Math.Max(0, source.Mod(Ability.Cha));
        if (ectx.Key == "false_life" && e.Dice is not null && source is not null && source.HasFeature("fiendish_vigor") && up == 0)
        { var full = DiceExpr.Parse(e.Dice); return (e.Amount ?? 0) + full.Count * full.Sides + full.Modifier; }
        if (ectx.Empowered > 0 && e.Type == EffectType.Damage && e.Dice is not null)
        {
            // Empowered Spell: the lowest dice go back in the hand, those below the middle only; the new rolls stand.
            int sides = DiceExpr.Parse(e.Dice).Sides;
            foreach (int low in ectx.LastDice.Where(r => r * 2 <= sides).OrderBy(r => r).Take(ectx.Empowered).ToList())
            {
                int again = ctx.Rng.Die(sides);
                ectx.LastDice[ectx.LastDice.IndexOf(low)] = again;
                total += again - low;
            }
            ectx.Empowered = 0;
        }
        if (up > 0 && e.Scaling?.AmountPerSlotLevel is int flat) total += flat * up;
        if (e.AddAbilityMod || e.AmountFrom == "ability_mod") total += ectx.AbilityMod;
        else if (e.AmountFrom is not null && source is not null) total += Stats.Named(source, e.AmountFrom);
        return Math.Max(0, total);

        int Roll(DiceExpr d)
        {
            var r = d.Roll(ctx.Rng);
            ectx.LastDice.AddRange(r.Rolls);
            return r.Total;
        }
    }

    /// <summary>The damage type the caster picks for this target when the spell leaves it open.</summary>
    internal static string TypeFor(RulesContext ctx, Effect e, Creature target) =>
        e.DamageTypes is { Count: > 0 } open
            ? open.OrderBy(t => Stats.IsImmune(ctx.Rules, target, t) ? 3 : Stats.IsResistant(ctx.Rules, target, t) ? 2 : Stats.IsVulnerable(ctx.Rules, target, t) ? 0 : 1).First()
            : e.DamageType ?? "force";

    /// <summary>Chromatic Orb: matching dice send it on to the nearest enemy it has not touched yet.</summary>
    internal static void Leap(RulesContext ctx, EffectContext ectx, Effect e, Creature from)
    {
        ectx.Struck.Add(from.Id);
        if (e.LeapFt is not int feet || ectx.Struck.Count > Math.Max(1, ectx.SlotLevel) || ctx.Find(ectx.SourceId) is not { } caster) return;
        if (ectx.LastDice.Distinct().Count() == ectx.LastDice.Count) return;
        var next = Combat.Sides.Participants(ctx).Where(c => !c.Dead && c.Hp > 0 && !ectx.Struck.Contains(c.Id) && Combat.Sides.AreEnemies(ctx, caster, c) && c.Pos.DistanceFeet(from.Pos) <= feet)
            .OrderBy(c => c.Pos.DistanceFeet(from.Pos)).ThenBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        if (next is null) return;
        ctx.Emit(new GameEvent(RuleEvents.RiderApplied, $"{ectx.Label} leaps to {next.Name}.", caster.Id, next.Id).With("rider", "leap").With("name", ectx.Label).With("from", from.Id));
        Attacks.Enqueue(ctx, new AttackRequest { AttackerId = caster.Id, TargetId = next.Id, Source = AttackSource.Effect, Effect = e, EffectCtx = ectx });
    }

    private static bool Eligible(RulesContext ctx, EffectContext ectx, Effect e, Creature target)
    {
        string? reason = null;
        if (e.CreatureTypes is { Count: > 0 } && !e.CreatureTypes.Any(target.IsType)) reason = "wrong_type";
        else if (e.ExceptCreatureTypes is { Count: > 0 } && e.ExceptCreatureTypes.Any(target.IsType)) reason = "wrong_type";
        else if (e.MaxSize is { } max && target.Size > max) reason = "too_large";
        if (reason is null) return true;
        if (e.Quiet) return false;
        ctx.Emit(new GameEvent(RuleEvents.EffectResisted, $"{target.Name} is unaffected by {ectx.Label}.", ectx.SourceId, target.Id)
            .With("reason", reason).With("key", ectx.Key));
        return false;
    }

    /// <summary>Applies one effect (with its attack/save gate and riders) to one target.</summary>
    public static void ApplyOne(RulesContext ctx, EffectContext ectx, Effect e, Creature target)
    {
        var source = ctx.Find(ectx.SourceId);
        if (!Eligible(ctx, ectx, e, target)) return;

        if (e.Attack is not null)
        {
            // Attack-gated effects are resolved by the attack pipeline (cover, reactions such as Shield, critical hits).
            var req = new AttackRequest
            {
                AttackerId = ectx.SourceId ?? "", TargetId = target.Id, Source = AttackSource.Effect, Effect = e, EffectCtx = ectx,
                Origin = e.Attack.Kind == AttackKind.MeleeSpell ? ectx.Point : null,
            };
            Attacks.Enqueue(ctx, req);
            return;
        }

        bool saved = false;
        if (e.Save is { } save)
        {
            var ability = save.Ability;
            if (save.Or is { } alt && Stats.SaveBonus(ctx.Rules, target, alt).Total > Stats.SaveBonus(ctx.Rules, target, ability).Total) ability = alt;
            int dc = save.Dc ?? ectx.SaveDc ?? 10;
            var opts = new RollOptions { VsCondition = e.Condition, OtherId = ectx.SourceId, Key = ectx.Key };
            if (ability == Ability.Dex && !save.IgnoreCover)
            {
                var cover = Sight.Cover(ctx, ectx.OriginPos ?? source?.Pos ?? target.Pos, target, ectx.SourceId);
                if (Sight.CoverBonus(cover) > 0) { opts.Bonus = Sight.CoverBonus(cover); opts.BonusLabel = "cover"; }
            }
            if (save.AdvantageInFight && ctx.Encounter is { Over: false }) { opts.Advantage = true; opts.Reason = "in a fight"; }
            if (ectx.HeightenedId == target.Id) { opts.Disadvantage = true; opts.Reason = "heightened"; ectx.HeightenedId = null; }
            if (ectx.Protected.Contains(target.Id)) { opts.AutoSucceed = true; opts.AutoSucceedReason = "protected"; }
            // Sleep: creatures that don't sleep (Trance) or are immune to Exhaustion automatically succeed (SRD 5.2.1 p.163).
            if (ectx.Key == "sleep" && (target.HasFeature("trance") || Stats.ImmuneToCondition(ctx.Rules, target, "exhaustion")))
            { opts.AutoSucceed = true; opts.AutoSucceedReason = "does not sleep"; }
            saved = Checks.SavingThrow(ctx, target, ability, dc, opts).Success;
        }

        ApplyBody(ctx, ectx, e, target, saved, crit: false);
        if (e.Save is not null && !saved && e.OnFail is not null)
            foreach (var r in e.OnFail) ApplyOne(ctx, ectx, r, target);
    }

    private static void TurnDamage(EffectContext ectx, Effect e, ActiveEffect a)
    {
        if (e.TurnDamage is null) return;
        var d = DiceExpr.Parse(e.TurnDamage);
        int up = Math.Max(0, ectx.SlotLevel - ectx.BaseLevel);
        if (up > 0 && e.Scaling?.DicePerSlotLevel is { } per) d = d with { Count = d.Count + DiceExpr.Parse(per).Count * up };
        a.TurnDamage = d.ToString();
        a.TurnDamageType = e.TurnDamageType ?? "force";
    }

    /// <summary>The body of an effect after its gate: <paramref name="saved"/> = the target succeeded on the save (if any).</summary>
    internal static DamageResult? ApplyBody(RulesContext ctx, EffectContext ectx, Effect e, Creature target, bool saved, bool crit, DamageOptions? dopts = null, bool half = false)
    {
        var source = ctx.Find(ectx.SourceId);
        var recipient = e.ApplyTo == "self" && source is not null ? source : target;
        crit |= ectx.Crit;
        bool potent = ectx.IsCantrip && source is not null && source.HasFeature("potent_cantrip");
        switch (e.Type)
        {
            case EffectType.Damage:
            {
                bool isProtected = ectx.Protected.Contains(target.Id);
                if (saved)
                {
                    if (isProtected) return null;
                    if (e.Save!.OnSuccess == SaveSuccess.None && !potent) return null;
                    half = true;
                }
                List<DamagePacket> packets;
                if (e.Save is not null && e.Attack is null && ectx.SharedRolls.TryGetValue(e, out var shared)) packets = shared;
                else
                {
                    packets = new List<DamagePacket> { new(RollAmount(ctx, ectx, e, crit), TypeFor(ctx, e, target)) };
                    if (e.Save is not null && e.Attack is null) ectx.SharedRolls[e] = packets;
                }
                if (half) packets = packets.Select(p => p with { Amount = p.Amount / 2 }).ToList();
                dopts ??= new DamageOptions();
                if (dopts.Extra is { Count: > 0 } extra) packets = packets.Concat(extra).ToList();
                dopts.SourceId = ectx.SourceId; dopts.Key = ectx.Key; dopts.Crit = crit;
                // Magic Missile is blocked by the Shield spell (SRD 5.2.1 p.161).
                if (ectx.Key == "magic_missile" && recipient.Effects.Any(x => x.Key == "shield")) return null;
                var done = Health.ApplyDamage(ctx, recipient, packets, dopts);
                if (e.Drain && source is { Dead: false } && done.Total > 1) Health.Heal(ctx, source, done.Total / 2, source.Id, ectx.Key);
                return done;
            }
            case EffectType.Heal:
                if (saved) return null;
                Health.Heal(ctx, recipient, RollAmount(ctx, ectx, e) + ectx.HealBonus, ectx.SourceId, ectx.Key);
                return null;
            case EffectType.TempHp:
                if (saved) return null;
                Health.GrantTempHp(ctx, recipient, RollAmount(ctx, ectx, e), ectx.Key);
                return null;
            case EffectType.Condition:
                if (saved || e.Condition is null) return null;
                Lifecycle.ApplyCondition(ctx, recipient, e.Condition, ectx.Key, ectx.SourceId, e.Duration, a =>
                {
                    a.Label = string.IsNullOrEmpty(ectx.Label) ? e.Condition : $"{e.Condition} ({ectx.Label})";
                    a.SaveEnds = e.SaveEnds;
                    a.SaveAbility = e.Save?.Ability ?? e.SaveEnds?.Ability ?? Ability.Con;
                    a.SaveDc = e.Save?.Dc ?? e.SaveEnds?.Dc ?? ectx.SaveDc ?? 10;
                    a.EndsOnDamage = e.EndsOnDamage;
                    a.EscapeDc = e.EscapeBySaveDc ? a.SaveDc : e.EscapeDc;
                    a.Rooted = e.EscapeBySaveDc;
                    TurnDamage(ectx, e, a);
                    // Someone knocked down stays down on their own account: it is not what the caster concentrates on.
                    a.ConcentrationGroup = e.Condition == "prone" && e.Duration is null ? null : ectx.ConcentrationGroup;
                });
                return null;
            case EffectType.RemoveCondition:
                if (!saved && e.Condition is not null) Lifecycle.RemoveCondition(ctx, recipient, e.Condition, "removed");
                return null;
            case EffectType.Modify:
            {
                if (saved || recipient.Dead) return null;
                int up = Math.Max(0, ectx.SlotLevel - ectx.BaseLevel);
                var a = new ActiveEffect
                {
                    Key = ectx.Key, Label = e.Label ?? ectx.Label, SourceId = ectx.SourceId, ConcentrationGroup = ectx.ConcentrationGroup,
                    EndsOnDamage = e.EndsOnDamage, SaveEnds = e.SaveEnds,
                    SaveAbility = e.Save?.Ability ?? e.SaveEnds?.Ability ?? Ability.Con, SaveDc = e.Save?.Dc ?? e.SaveEnds?.Dc ?? ectx.SaveDc ?? 10,
                };
                foreach (var m in e.Modifiers ?? new())
                {
                    var copy = m.Clone();
                    if (copy.Skills is not null && ectx.SkillChoice is not null)
                        copy.Skills = copy.Skills.Select(s => s == "$skill" ? ectx.SkillChoice : s).ToList();
                    if (copy.OtherId == "$target") copy.OtherId = target.Id;
                    if (up > 0 && e.Scaling?.AmountPerSlotLevel is int per && copy.Value is int v) copy.Value = v + per * up;
                    a.Modifiers.Add(copy);
                }
                TurnDamage(ectx, e, a);
                if (e.TurnTempHp) a.TurnTempHp = Math.Max(1, ectx.AbilityMod);
                Lifecycle.SetDuration(ctx, a, e.Duration, ectx.SourceId, recipient.Id);
                // The same effect key keeps separate entries for modifiers, lights and conditions (see Lifecycle.Add).
                Lifecycle.Add(ctx, recipient, a);
                return null;
            }
            case EffectType.Move:
                if (!saved) ForcedMove(ctx, recipient, ectx.OriginPos ?? source?.Pos ?? recipient.Pos, e.Feet ?? 0, e.Direction == "toward");
                return null;
            case EffectType.Teleport:
                if (!saved && ectx.Point is { } dest) Teleport(ctx, recipient, dest);
                return null;
            case EffectType.Light:
            {
                if (saved) return null;
                var a = new ActiveEffect
                {
                    Key = ectx.Key + ":light", Label = e.Label ?? (string.IsNullOrEmpty(ectx.Label) ? "light" : ectx.Label), SourceId = ectx.SourceId,
                    Bright = e.Bright ?? 0, Dim = e.Dim ?? 0, ConcentrationGroup = ectx.ConcentrationGroup,
                };
                Lifecycle.SetDuration(ctx, a, e.Duration, ectx.SourceId, recipient.Id);
                Lifecycle.Add(ctx, recipient, a);
                return null;
            }
            case EffectType.Summon:
            {
                if (source is null || e.Summon is null) return null;
                var a = new ActiveEffect
                {
                    Key = ectx.Key + ":summon", Label = e.Summon.Name, SourceId = source.Id, ConcentrationGroup = ectx.ConcentrationGroup,
                    Summon = new SummonState { Spec = e.Summon, Pos = ectx.Point ?? source.Pos, SlotLevel = ectx.SlotLevel, BaseLevel = ectx.BaseLevel },
                };
                Lifecycle.SetDuration(ctx, a, e.Duration, source.Id, source.Id);
                Lifecycle.Add(ctx, source, a);
                ctx.Emit(new GameEvent(RuleEvents.SummonChanged, $"{e.Summon.Name} appears.", source.Id)
                    .With("summon", e.Summon.Id).With("name", e.Summon.Name).With("pos", a.Summon.Pos).With("state", "created"));
                return null;
            }
            case EffectType.RestoreResource:
                if (!saved && e.Resource is not null) Resources.Restore(ctx, recipient, e.Resource, e.Amount);
                return null;
            case EffectType.Revive:
                if (recipient.Dead)
                {
                    recipient.Dead = false;
                    recipient.DiedAtWorldMinutes = null;
                    recipient.DeathSaves = new DeathSaves();
                    recipient.Stable = false;
                    recipient.Hp = Math.Clamp(e.Amount ?? 1, 1, Math.Max(1, Stats.MaxHp(ctx.Rules, recipient)));
                    ctx.Emit(new GameEvent(RuleEvents.CreatureRevived, $"{recipient.Name} returns to life.", ectx.SourceId, recipient.Id).With("hp", recipient.Hp));
                }
                return null;
        }
        return null;
    }

    /// <summary>Pushes or pulls a creature cell by cell in a straight line; stops at walls and occupied cells. Never provokes Opportunity Attacks.</summary>
    public static int ForcedMove(RulesContext ctx, Creature c, GridPos from, int feet, bool toward)
    {
        int steps = feet / GridPos.FeetPerCell;
        if (steps <= 0 || c.Dead) return 0;
        var start = c.Pos;
        var path = new List<GridPos>();
        // A straight line: the direction is fixed by where the creature stands relative to the source of the push or pull.
        double dx = c.Pos.X - from.X, dy = c.Pos.Y - from.Y;
        if (toward) { dx = -dx; dy = -dy; }
        double len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1e-9) { dx = 1; dy = 0; len = 1; }
        dx /= len; dy /= len;
        for (int i = 0; i < steps; i++)
        {
            GridPos? best = null;
            double bestDot = 0.7;   // within 45° of the line
            foreach (var d in GridPos.Neighbours8)
            {
                var n = c.Pos + d;
                if (toward && (n == from || n.DistanceTo(from) >= c.Pos.DistanceTo(from) && c.Pos.DistanceTo(from) <= 1)) continue;
                if (!ctx.Map.IsWalkable(n) || ctx.CreatureAt(n, c.Id) is not null) continue;
                double dot = (d.X * dx + d.Y * dy) / Math.Sqrt(d.X * d.X + d.Y * d.Y);
                if (dot > bestDot + 1e-9) { best = n; bestDot = dot; }
            }
            if (best is null) break;
            c.Pos = best.Value;
            path.Add(best.Value);
        }
        if (path.Count == 0) return 0;
        ctx.Emit(new GameEvent(RuleEvents.Moved, $"{c.Name} is moved {path.Count * 5} feet.", c.Id)
            .With("from", start).With("to", c.Pos).With("path", path).With("feet", 0).With("mode", "forced"));
        Lifecycle.CheckGrapples(ctx);
        return path.Count * GridPos.FeetPerCell;
    }

    private static double Euclid(GridPos a, GridPos b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    public static void Teleport(RulesContext ctx, Creature c, GridPos dest)
    {
        var from = c.Pos;
        c.Pos = dest;
        ctx.Emit(new GameEvent(RuleEvents.Moved, $"{c.Name} teleports.", c.Id)
            .With("from", from).With("to", dest).With("path", new[] { dest }).With("feet", 0).With("mode", "teleport"));
        Lifecycle.CheckGrapples(ctx);
    }

    /// <summary>
    /// Validates a proposed list of effects against the rules data and the current state WITHOUT changing anything.
    /// Used for the DM's improvised rulings before they are executed. Returns problems; empty = acceptable.
    /// </summary>
    public static List<string> Validate(RulesContext ctx, string? sourceId, IEnumerable<Effect>? effects, IEnumerable<string>? targetIds = null, GridPos? point = null)
    {
        var p = new List<string>();
        var rules = ctx.Rules;
        if (sourceId is not null && ctx.Find(sourceId) is null) p.Add($"Unknown source creature '{sourceId}'.");
        foreach (var id in targetIds ?? Enumerable.Empty<string>())
            if (ctx.Find(id) is null) p.Add($"Unknown target creature '{id}'.");
        var list = effects?.ToList() ?? new List<Effect>();
        if (list.Count == 0) p.Add("No effects given.");
        if (list.Count > 12) p.Add("Too many effects (max 12).");
        void Walk(Effect e)
        {
            p.AddRange(ValidateShape(e));
            if (e.Dice is not null && DiceExpr.TryParse(e.Dice, out var d) && d.Max > 400) p.Add($"Dice '{e.Dice}' are out of bounds.");
            if (e.Amount is > 400 or < 0) p.Add("Amount is out of bounds (0–400).");
            if (e.Type == EffectType.Damage && e.DamageType is not null && rules.Tables.DamageTypes.Count > 0 && !rules.Tables.DamageTypes.Contains(e.DamageType))
                p.Add($"Unknown damage type '{e.DamageType}'.");
            if (e.Condition is not null && !rules.Conditions.ContainsKey(e.Condition)) p.Add($"Unknown condition '{e.Condition}'.");
            if (e.Feet is > 120) p.Add("Movement over 120 feet is out of bounds.");
            if (e.Type == EffectType.Teleport)
            {
                if (point is not { } dest) p.Add("Teleport needs a destination point.");
                else if (!ctx.Map.IsWalkable(dest) || ctx.CreatureAt(dest) is not null) p.Add("Teleport destination is blocked.");
            }
            if (e.Type == EffectType.Summon && point is null) p.Add("Summon needs a point.");
            if (e.Type == EffectType.RestoreResource && e.Resource is not null && sourceId is not null && targetIds is not null
                && !targetIds.Any(id => ctx.Find(id)?.Resources.ContainsKey(e.Resource) == true) && ctx.Find(sourceId)?.Resources.ContainsKey(e.Resource) != true)
                p.Add($"No target has a resource '{e.Resource}'.");
            foreach (var m in e.Modifiers ?? new())
            {
                if (m.Value is > 20 or < -1000) p.Add($"Modifier value {m.Value} is out of bounds.");
                if (m.Condition is not null && !rules.Conditions.ContainsKey(m.Condition)) p.Add($"Unknown condition '{m.Condition}'.");
                foreach (var s in m.Skills ?? new()) if (s != "$skill" && !rules.Skills.ContainsKey(s)) p.Add($"Unknown skill '{s}'.");
            }
            foreach (var r in e.OnHit ?? new()) Walk(r);
            foreach (var r in e.OnFail ?? new()) Walk(r);
            if (e.SaveEnds?.Escalate is { } esc) Walk(esc);
        }
        foreach (var e in list) Walk(e);
        return p.Distinct().ToList();
    }
}
