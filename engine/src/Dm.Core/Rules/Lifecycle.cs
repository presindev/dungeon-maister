using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>Adding, timing and removing <see cref="ActiveEffect"/>s (conditions, modifiers, lights, summons).</summary>
public static class Lifecycle
{
    public const int RoundsPerMinute = 10;

    /// <summary>Sets RoundsLeft/Anchor from a duration. "Until the end of X's next turn" applied during X's own turn skips the current turn's end.</summary>
    public static void SetDuration(RulesContext ctx, ActiveEffect e, DurationSpec? d, string? sourceId, string bearerId)
    {
        d ??= new DurationSpec(DurationUnit.Permanent);
        string? active = ctx.Encounter is { Over: false } enc ? enc.ActiveId : null;
        switch (d.Unit)
        {
            case DurationUnit.Permanent:
            case DurationUnit.Instant:
                e.RoundsLeft = null;
                break;
            case DurationUnit.Rounds:
                e.RoundsLeft = d.Amount; e.AnchorId = sourceId ?? bearerId; e.AnchorPhase = TurnPhase.Start;
                break;
            case DurationUnit.Minutes:
                e.RoundsLeft = d.Amount * RoundsPerMinute; e.AnchorId = sourceId ?? bearerId; e.AnchorPhase = TurnPhase.Start;
                break;
            case DurationUnit.Hours:
                e.RoundsLeft = d.Amount * 60 * RoundsPerMinute; e.AnchorId = sourceId ?? bearerId; e.AnchorPhase = TurnPhase.Start;
                break;
            case DurationUnit.SourceTurnStart:
                e.RoundsLeft = d.Amount; e.AnchorId = sourceId ?? bearerId; e.AnchorPhase = TurnPhase.Start;
                break;
            case DurationUnit.SourceTurnEnd:
                e.AnchorId = sourceId ?? bearerId; e.AnchorPhase = TurnPhase.End;
                e.RoundsLeft = d.Amount + (active == e.AnchorId ? 1 : 0);
                break;
            case DurationUnit.TargetTurnStart:
                e.RoundsLeft = d.Amount; e.AnchorId = bearerId; e.AnchorPhase = TurnPhase.Start;
                break;
            case DurationUnit.TargetTurnEnd:
                e.AnchorId = bearerId; e.AnchorPhase = TurnPhase.End;
                e.RoundsLeft = d.Amount + (active == bearerId ? 1 : 0);
                break;
        }
    }

    /// <summary>Attaches an effect. An existing effect with the same key (and same condition) from any source is replaced: the same effect never stacks.</summary>
    public static ActiveEffect Add(RulesContext ctx, Creature target, ActiveEffect e)
    {
        if (string.IsNullOrEmpty(e.Id)) e.Id = target.NewEffectId();
        if (string.IsNullOrEmpty(e.Label)) e.Label = e.Key;
        target.Effects.RemoveAll(x => x.Key == e.Key && x.Condition == e.Condition && (x.Summon is null) == (e.Summon is null));
        target.Effects.Add(e);
        if (e.Condition is not null)
        {
            string name = ctx.Rules.Conditions.TryGetValue(e.Condition, out var def) ? def.Name : e.Condition;
            ctx.Emit(new GameEvent(RuleEvents.ConditionApplied, $"{target.Name} is {name}.", e.SourceId, target.Id)
                .With("condition", e.Condition).With("key", e.Key).With("rounds", e.RoundsLeft).With("effect_id", e.Id));
            if (Stats.Incapacitated(ctx.Rules, target))
            {
                Concentration.End(ctx, target, "incapacitated");
                RemoveByKey(ctx, target, Rage.Key, "incapacitated");
                WildShape.Leave(ctx, target, "incapacitated");
            }
            CheckGrapples(ctx);
        }
        else
        {
            var ev = new GameEvent(RuleEvents.EffectApplied, $"{target.Name} gains {e.Label}.", e.SourceId, target.Id)
                .With("key", e.Key).With("label", e.Label).With("rounds", e.RoundsLeft).With("effect_id", e.Id);
            if (e.Bright > 0 || e.Dim > 0) ev.With("bright", e.Bright).With("dim", e.Dim);
            ctx.Emit(ev);
        }
        return e;
    }

    /// <summary>
    /// Applies a condition unless the target is immune. Returns the effect, or null when it had no effect.
    /// </summary>
    public static ActiveEffect? ApplyCondition(RulesContext ctx, Creature target, string conditionId, string key, string? sourceId,
        DurationSpec? duration = null, Action<ActiveEffect>? configure = null)
    {
        if (target.Dead) return null;
        if (conditionId == "exhaustion") { ChangeExhaustion(ctx, target, +1); return null; }
        if (Stats.ImmuneToCondition(ctx.Rules, target, conditionId))
        {
            ctx.Emit(new GameEvent(RuleEvents.EffectResisted, $"{target.Name} is immune to {conditionId}.", sourceId, target.Id)
                .With("reason", "immune").With("condition", conditionId).With("key", key));
            return null;
        }
        var e = new ActiveEffect { Key = key, Condition = conditionId, SourceId = sourceId, Label = conditionId };
        SetDuration(ctx, e, duration, sourceId, target.Id);
        configure?.Invoke(e);
        return Add(ctx, target, e);
    }

    public static void Remove(RulesContext ctx, Creature bearer, ActiveEffect e, string reason)
    {
        if (!bearer.Effects.Remove(e)) return;
        if (e.Condition is not null)
        {
            ctx.Emit(new GameEvent(RuleEvents.ConditionRemoved, $"{bearer.Name} is no longer {e.Condition}.", null, bearer.Id)
                .With("condition", e.Condition).With("key", e.Key).With("reason", reason).With("effect_id", e.Id));
            // Unconscious: "When this condition ends, you remain Prone" (SRD 5.2.1 Rules Glossary).
            if (e.Condition == "unconscious" && !bearer.Dead && !Stats.Has(ctx.Rules, bearer, "prone"))
                ApplyCondition(ctx, bearer, "prone", "prone", null);
        }
        else
        {
            ctx.Emit(new GameEvent(RuleEvents.EffectRemoved, $"{e.Label} ends on {bearer.Name}.", null, bearer.Id)
                .With("key", e.Key).With("label", e.Label).With("reason", reason).With("effect_id", e.Id));
            if (e.Summon is not null)
                ctx.Emit(new GameEvent(RuleEvents.SummonChanged, $"{e.Summon.Spec.Name} vanishes.", bearer.Id)
                    .With("summon", e.Summon.Spec.Id).With("name", e.Summon.Spec.Name).With("state", "ended"));
            if (e.Modifiers.Any(m => m.Stat == ModStat.MaxHp))
                bearer.Hp = Math.Min(bearer.Hp, Stats.MaxHp(ctx.Rules, bearer));
        }
        if (e.Key == WildShape.Key) WildShape.Restored(ctx, bearer, reason);
        if (e.Key == "goodberry" && bearer.ItemCount("goodberry") is > 0 and var berries) bearer.RemoveItem("goodberry", berries);
        if (e.Key == "hidden")
            ctx.Emit(new GameEvent(RuleEvents.HiddenChanged, $"{bearer.Name} is no longer hidden.", bearer.Id).With("hidden", false).With("reason", reason));
        // When the last effect a concentration sustains is gone (expired, saved against, dispelled), the concentration ends with it.
        if (e.ConcentrationGroup is { } group && reason is not ("concentration" or "escalated")
            && !ctx.Creatures.Values.Any(c => c.Effects.Any(x => x.ConcentrationGroup == group))
            && ctx.Creatures.Values.OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault(c => c.Concentration?.GroupId == group) is { } caster)
            Concentration.End(ctx, caster, "effect_ended");
    }

    /// <summary>Removes every direct instance of a condition. Returns true if any was removed.</summary>
    public static bool RemoveCondition(RulesContext ctx, Creature bearer, string conditionId, string reason)
    {
        var list = bearer.Effects.Where(e => e.Condition == conditionId).ToList();
        foreach (var e in list) Remove(ctx, bearer, e, reason);
        return list.Count > 0;
    }

    public static void RemoveByKey(RulesContext ctx, Creature bearer, string key, string reason)
    {
        foreach (var e in bearer.Effects.Where(e => e.Key == key).ToList()) Remove(ctx, bearer, e, reason);
    }

    /// <summary>Decrements a single-use modifier; drops the modifier (and its effect, when emptied) at zero.</summary>
    public static void ConsumeUse(RulesContext ctx, Creature bearer, ActiveEffect effect, Modifier mod)
    {
        if (mod.Uses is null || !bearer.Effects.Contains(effect)) return;
        mod.Uses--;
        if (mod.Uses > 0) return;
        effect.Modifiers.Remove(mod);
        if (effect.Modifiers.Count == 0 && effect.Condition is null && effect.Summon is null && effect.Bright == 0 && effect.Dim == 0)
            Remove(ctx, bearer, effect, "used");
    }

    /// <summary>Called at the start and end of <paramref name="turnOf"/>'s turn: repeat saves, then duration ticks, for every creature present.</summary>
    public static void TickTurn(RulesContext ctx, string turnOf, TurnPhase phase)
    {
        var self = ctx.Find(turnOf);
        if (self is not null && !self.Dead)
        {
            if (phase == TurnPhase.Start)
                foreach (var e in self.Effects.Where(e => e.TurnDamage is not null).ToList())
                {
                    if (!self.Effects.Contains(e)) continue;
                    Health.ApplyDamage(ctx, self, new[] { new DamagePacket(DiceExpr.Parse(e.TurnDamage!).Roll(ctx.Rng).Total, e.TurnDamageType ?? "force") }, new DamageOptions { SourceId = e.SourceId, Key = e.Key });
                    if (self.Dead) break;
                }
            if (phase == TurnPhase.Start && self.Hp > 0)
                foreach (var e in self.Effects.Where(e => e.TurnTempHp > 0).ToList()) Health.GrantTempHp(ctx, self, e.TurnTempHp, e.Key);
            foreach (var e in self.Effects.Where(e => e.SaveEnds is not null && e.SaveEnds.When == phase).ToList())
            {
                if (!self.Effects.Contains(e)) continue;
                var spec = e.SaveEnds!;
                var save = Checks.SavingThrow(ctx, self, spec.Ability ?? e.SaveAbility, spec.Dc ?? e.SaveDc,
                    new RollOptions { VsCondition = e.Condition, OtherId = e.SourceId, Key = e.Key, Label = $"{spec.Ability ?? e.SaveAbility} save to end {e.Label}" });
                if (save.Success) Remove(ctx, self, e, "saved");
                else if (spec.Escalate is { } esc)
                {
                    Remove(ctx, self, e, "escalated");
                    var src = ctx.Find(e.SourceId);
                    var ectx = new EffectContext
                    {
                        SourceId = e.SourceId, Key = e.Key, Label = e.Label, SaveDc = e.SaveDc,
                        ConcentrationGroup = e.ConcentrationGroup, OriginPos = src?.Pos ?? self.Pos,
                    };
                    EffectExecutor.ApplyOne(ctx, ectx, esc, self);
                }
            }
        }
        foreach (var c in ctx.Present().ToList())
        {
            foreach (var e in c.Effects.ToList())
            {
                if (!c.Effects.Contains(e)) continue;
                if (phase == TurnPhase.End && e.UntilEndOfTurn) { Remove(ctx, c, e, "expired"); continue; }
                if (e.RoundsLeft is null || e.AnchorPhase != phase) continue;
                string anchor = e.AnchorId ?? c.Id;
                bool tick = anchor == turnOf;
                // An anchor that is not in the fight ticks with the bearer instead.
                if (!tick && ctx.Encounter is { } enc && enc.Find(anchor) is null && c.Id == turnOf) tick = true;
                if (!tick) continue;
                e.RoundsLeft--;
                if (e.RoundsLeft <= 0) Remove(ctx, c, e, "expired");
            }
        }
    }

    /// <summary>Advances world time out of combat; timed effects lose 10 rounds per minute.</summary>
    public static void AdvanceTime(RulesContext ctx, int minutes)
    {
        if (minutes <= 0) return;
        ctx.WorldMinutes += minutes;
        foreach (var c in ctx.Creatures.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToList())
            foreach (var e in c.Effects.ToList())
            {
                if (e.UntilEndOfTurn) { Remove(ctx, c, e, "expired"); continue; }
                if (e.RoundsLeft is null) continue;
                e.RoundsLeft -= minutes * RoundsPerMinute;
                if (e.RoundsLeft <= 0) Remove(ctx, c, e, "expired");
            }
    }

    /// <summary>Ends grapples whose grappler is gone, Incapacitated or out of reach (SRD 5.2.1 Rules Glossary, Grappling).</summary>
    public static void CheckGrapples(RulesContext ctx)
    {
        foreach (var c in ctx.Present().ToList())
            foreach (var e in c.Effects.Where(e => e.EscapeDc is not null && !e.Rooted && e.SourceId is not null).ToList())
            {
                var g = ctx.Find(e.SourceId);
                bool ends = g is null || g.Dead || g.Hp <= 0 || Stats.Incapacitated(ctx.Rules, g) || g.Pos.DistanceFeet(c.Pos) > Math.Max(5, Attacks.MeleeReach(ctx.Rules, g));
                if (!ends) continue;
                // Conditions that ride on the grapple (same key and source) end with it.
                foreach (var linked in c.Effects.Where(x => x.Key == e.Key && x.SourceId == e.SourceId).ToList())
                    Remove(ctx, c, linked, "grapple_ended");
            }
    }

    public static void ChangeExhaustion(RulesContext ctx, Creature c, int delta)
    {
        if (delta > 0 && Stats.ImmuneToCondition(ctx.Rules, c, "exhaustion")) return;
        int before = c.Exhaustion;
        c.Exhaustion = Math.Clamp(c.Exhaustion + delta, 0, 6);
        if (c.Exhaustion == before) return;
        ctx.Emit(new GameEvent(RuleEvents.ExhaustionChanged, $"{c.Name} has Exhaustion level {c.Exhaustion}.", c.Id)
            .With("level", c.Exhaustion).With("delta", c.Exhaustion - before));
        if (c.Exhaustion >= 6) Health.Kill(ctx, c, "exhaustion", null);
    }
}

/// <summary>Concentration (SRD 5.2.1 Rules Glossary): one effect at a time; ends on a new one, on Incapacitated, death or a failed Constitution save.</summary>
public static class Concentration
{
    /// <summary>Begins concentrating on <paramref name="key"/>, ending any previous concentration. Returns the group id to stamp on sustained effects.</summary>
    public static string Start(RulesContext ctx, Creature caster, string key)
    {
        End(ctx, caster, "replaced");
        string group = $"{caster.Id}:{key}:{++caster.NextEffectSeq}";
        caster.Concentration = new ConcentrationState { Key = key, GroupId = group };
        ctx.Emit(new GameEvent(RuleEvents.ConcentrationStarted, $"{caster.Name} concentrates on {key}.", caster.Id).With("key", key));
        return group;
    }

    public static void End(RulesContext ctx, Creature caster, string reason)
    {
        if (caster.Concentration is not { } con) return;
        caster.Concentration = null;
        ctx.Emit(new GameEvent(RuleEvents.ConcentrationEnded, $"{caster.Name} stops concentrating on {con.Key}.", caster.Id)
            .With("key", con.Key).With("reason", reason));
        foreach (var c in ctx.Creatures.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToList())
            foreach (var e in c.Effects.Where(e => e.ConcentrationGroup == con.GroupId).ToList())
                Lifecycle.Remove(ctx, c, e, "concentration");
    }

    /// <summary>The DC of the Constitution save to keep concentrating after taking damage: 10 or half the damage, whichever is higher, up to 30.</summary>
    public static int SaveDc(int damage) => Math.Min(30, Math.Max(10, damage / 2));

    public static void CheckOnDamage(RulesContext ctx, Creature c, int damage)
    {
        if (c.Concentration is null || damage <= 0 || c.Dead) return;
        var save = Checks.SavingThrow(ctx, c, Ability.Con, SaveDc(damage), new RollOptions { Label = "Constitution save to maintain Concentration", Advantage = c.HasFeature("eldritch_mind"), Reason = c.HasFeature("eldritch_mind") ? "Eldritch Mind" : null, Key = "concentration" });
        if (!save.Success) End(ctx, c, "damage");
    }
}

/// <summary>The Barbarian's Rage (SRD 5.2.1 p.28). It lasts until the end of the next turn and is kept up by attacking, by forcing a save or with a Bonus Action.</summary>
public static class Rage
{
    public const string Key = "rage";

    private static readonly HashSet<string> PrimalSkills = new() { "acrobatics", "intimidation", "perception", "stealth", "survival" };

    public static bool Active(Creature c) => c.Effects.Exists(e => e.Key == Key);

    public static void Begin(RulesContext ctx, Creature c)
    {
        Concentration.End(ctx, c, "rage");
        int damage = ctx.Rules.Features.TryGetValue(Key, out var f) ? f.ScaleAt("damage", c.Level, 2) : 2;
        var str = new List<Ability> { Ability.Str };
        var e = new ActiveEffect { Key = Key, Label = "Rage", SourceId = c.Id };
        foreach (var type in new[] { "bludgeoning", "piercing", "slashing" })
            e.Modifiers.Add(new Modifier { Stat = ModStat.Resistance, DamageType = type, Label = "Rage" });
        e.Modifiers.Add(new Modifier { Stat = ModStat.Damage, Value = damage, Abilities = str, Label = "Rage" });
        e.Modifiers.Add(new Modifier { Stat = ModStat.Check, Adv = AdvantageState.Advantage, Abilities = str, Label = "Rage" });
        e.Modifiers.Add(new Modifier { Stat = ModStat.Save, Adv = AdvantageState.Advantage, Abilities = str, Label = "Rage" });
        Lifecycle.SetDuration(ctx, e, new DurationSpec(DurationUnit.TargetTurnEnd), c.Id, c.Id);
        Lifecycle.Add(ctx, c, e);
    }

    /// <summary>On the barbarian's own turn: the rage now lasts until the end of their next turn.</summary>
    public static void Extend(RulesContext ctx, Creature c)
    {
        if (ctx.Encounter is not { Over: false } enc || enc.ActiveId != c.Id) return;
        foreach (var e in c.Effects) if (e.Key == Key) e.RoundsLeft = 2;   // the end of this turn and the end of the next
    }

    /// <summary>Primal Knowledge (Barbarian 3): while raging, some skills can be used with Strength.</summary>
    public static Ability CheckAbility(Creature c, Ability ability, string? skill) =>
        skill is not null && PrimalSkills.Contains(skill) && c.HasFeature("primal_knowledge") && Active(c) && c.Mod(Ability.Str) >= c.Mod(ability) ? Ability.Str : ability;
}
