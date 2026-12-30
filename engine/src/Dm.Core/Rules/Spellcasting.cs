using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules;

/// <summary>A request to cast a spell, in or out of combat.</summary>
public sealed class CastRequest
{
    public string CasterId { get; set; } = "";
    public string SpellId { get; set; } = "";
    /// <summary>Slot level to expend; null = the lowest available (or a free casting when one exists).</summary>
    public int? SlotLevel { get; set; }
    /// <summary>Chosen creatures (in order; repeats allowed for Magic Missile-style spells).</summary>
    public List<string> TargetIds { get; set; } = new();
    /// <summary>Chosen point: area origin, direction of a cone/line/cube, teleport destination, summon position.</summary>
    public GridPos? Point { get; set; }
    /// <summary>Skill chosen for Guidance-style spells.</summary>
    public string? Skill { get; set; }
    /// <summary>Cast as a Ritual (out of combat; +10 minutes, no slot).</summary>
    public bool Ritual { get; set; }
    /// <summary>Granted by an ability or item: no slot is spent and the spell need not be prepared (set by the engine, e.g. monster spell actions).</summary>
    public bool Free { get; set; }
    /// <summary>Out of combat: whoever is not an enemy lets the caster come close, so range and line of sight to them do not matter.</summary>
    public bool Gathered { get; set; }
    /// <summary>Cast at something the engine does not model (a rope, a mood, a far window): it is paid for and seen, and has no mechanical effect.</summary>
    public bool Narrative { get; set; }
    /// <summary>Metamagic option shaping this casting (see <see cref="Metamagic"/>); the caller has checked that it fits.</summary>
    public string? Metamagic { get; set; }
}

public sealed class CastPlan
{
    public SpellDef Spell = null!;
    public int SlotLevel;
    /// <summary>Resource pool spent instead of a slot ("" = at will), or null when a slot (or nothing, for cantrips) is used.</summary>
    public string? FreeResource;
    public bool UsesSlot;
    public List<Creature> Targets = new();
    public List<GridPos> Cells = new();
}

/// <summary>Casting spells (SRD 5.2.1 pp.104–106): slots, targeting, range and line of sight, concentration, upcasting.</summary>
public static class Spellcasting
{
    public static int MaxTargets(SpellDef spell, int slotLevel, int casterLevel = 1) =>
        spell.Targeting.Count + (spell.Targeting.CountPerTier ? EffectExecutor.CantripTier(casterLevel) - 1 : 0) + spell.Targeting.CountPerSlotLevel * Math.Max(0, slotLevel - spell.Level);

    /// <summary>Eldritch Spear: 30 feet more for each Warlock level.</summary>
    public static int BlastRange(Creature c, int feet) => c.HasFeature("eldritch_spear") ? feet + 30 * c.Level : feet;

    public static int LowestSlot(Creature c, int minLevel)
    {
        for (int l = Math.Max(1, minLevel); l <= 9; l++)
            if (c.SlotsLeft(l) > 0) return l;
        return 0;
    }

    /// <summary>Quick test: could the creature cast this spell right now (knows it, can act, has a slot or free use, one-slot-per-turn rule)?</summary>
    public static bool CanCastNow(RulesContext ctx, Creature c, string spellId, out string? why, bool reaction = false, int? slotLevel = null)
    {
        why = null;
        if (!ctx.Rules.Spells.TryGetValue(spellId, out var spell)) { why = $"Unknown spell '{spellId}'."; return false; }
        if (!Stats.CastableSpells(c).Contains(spellId)) { why = $"{c.Name} does not have {spell.Name} prepared."; return false; }
        if (!Stats.CanAct(ctx.Rules, c)) { why = $"{c.Name} cannot act."; return false; }
        if (Stats.ArmorWithoutTraining(ctx.Rules, c)) { why = "Cannot cast spells in armor without training."; return false; }
        if (c.Form is not null) { why = $"{c.Name} cannot cast spells in the shape of a {c.Form.Name.ToLowerInvariant()}."; return false; }
        if (Rage.Active(c)) { why = $"{c.Name} cannot cast spells while raging."; return false; }
        if (spell.AfterHit is not null && AfterHitTarget(ctx, c, spell) is null) { why = $"{spell.Name} is cast right after a hit{(spell.AfterHit == "melee" ? " with a melee weapon or an unarmed strike" : " with a weapon")}."; return false; }
        if (reaction != (spell.CastingTime == "reaction")) { why = reaction ? $"{spell.Name} is not a reaction spell." : $"{spell.Name} is cast as a reaction."; return false; }
        if (spell.Level == 0) return true;
        if (slotLevel is null && FreeUse(c, spellId) is not null) return true;
        int slot = slotLevel ?? LowestSlot(c, spell.Level);
        if (slot < spell.Level || c.SlotsLeft(slot) <= 0) { why = $"No spell slot available for {spell.Name}."; return false; }
        if (ctx.Encounter is { Over: false } enc && enc.Turn.ActorId == c.Id && enc.Turn.SpellSlotSpent)
        { why = "Only one spell slot can be expended per turn."; return false; }
        return true;
    }

    /// <summary>Cost in copper of the Material component if the spell consumes it; null otherwise.</summary>
    public static long? ConsumedMaterialCp(SpellDef spell) =>
        spell.MaterialCostGp > 0 && spell.Material is not null && spell.Material.Contains("consume", StringComparison.OrdinalIgnoreCase)
            ? (long)Math.Round(spell.MaterialCostGp * 100) : null;

    /// <summary>The free-casting resource for a spell if one is usable now: "" (at will) or a pool id with uses left; null if none.</summary>
    public static string? FreeUse(Creature c, string spellId)
    {
        if (c.Effects.Exists(e => e.Key == spellId && e.Movable)) return "";   // moving the mark to a new quarry
        if (!c.FreeSpells.TryGetValue(spellId, out var res)) return null;
        if (res == "") return "";
        return c.ResourceLeft(res) > 0 ? res : null;
    }

    /// <summary>For spells cast right after a hit: the creature the caster has just hit this turn, if it still stands and the hit was of the right kind.</summary>
    public static Creature? AfterHitTarget(RulesContext ctx, Creature c, SpellDef spell)
    {
        if (ctx.Encounter is not { Over: false } enc || enc.Turn.ActorId != c.Id || enc.Turn.LastHitId is not { } id) return null;
        if (spell.AfterHit == "melee" ? !enc.Turn.LastHitMelee : !enc.Turn.LastHitWeapon) return null;
        return ctx.Find(id) is { Dead: false } t && Combat.Sides.InFight(ctx, t) ? t : null;
    }

    /// <summary>A marked creature has dropped: whoever marked it may move Hunter's Mark or Hex to a new one without spending a slot.</summary>
    internal static void QuarryFell(RulesContext ctx, string id)
    {
        foreach (var c in ctx.Creatures.Values)
            foreach (var e in c.Effects)
                if (e.Key is "hunters_mark" or "hex" && e.Modifiers.Exists(m => m.OtherId == id)) e.Movable = true;
    }

    /// <summary>Validates a cast without changing anything. Returns problems (empty = legal) and the resolved plan.</summary>
    public static List<string> Validate(RulesContext ctx, CastRequest req, out CastPlan plan)
    {
        plan = new CastPlan();
        var p = new List<string>();
        var c = ctx.Find(req.CasterId);
        if (c is null) { p.Add($"Unknown caster '{req.CasterId}'."); return p; }
        if (!ctx.Rules.Spells.TryGetValue(req.SpellId, out var spell)) { p.Add($"Unknown spell '{req.SpellId}'."); return p; }
        plan.Spell = spell;
        bool inCombat = ctx.Encounter is { Over: false };
        if (req.Ritual)
        {
            if (!spell.Ritual) p.Add($"{spell.Name} is not a ritual.");
            if (inCombat) p.Add("Rituals cannot be cast in combat.");
            bool known = Stats.CastableSpells(c).Contains(spell.Id) || (c.HasFeature("ritual_adept") && c.Spellbook.Contains(spell.Id));
            if (!known) p.Add($"{c.Name} cannot cast {spell.Name} as a ritual.");
            if (!Stats.CanAct(ctx.Rules, c)) p.Add($"{c.Name} cannot act.");
            plan.SlotLevel = spell.Level;
        }
        else if (req.Free)
        {
            if (!Stats.CanAct(ctx.Rules, c)) p.Add($"{c.Name} cannot act.");
            plan.SlotLevel = Math.Max(spell.Level, req.SlotLevel ?? spell.Level);
            plan.FreeResource = "";
        }
        else
        {
            if (!CanCastNow(ctx, c, spell.Id, out var why, reaction: spell.CastingTime == "reaction", slotLevel: req.SlotLevel)) p.Add(why!);
            if (inCombat && spell.CastingTime is not ("action" or "bonus" or "reaction")) p.Add($"{spell.Name} takes too long to cast in combat.");
            if (spell.Level == 0) plan.SlotLevel = 0;
            else if (req.SlotLevel is null && FreeUse(c, spell.Id) is { } free) { plan.FreeResource = free; plan.SlotLevel = spell.Level; }
            else { plan.SlotLevel = req.SlotLevel ?? LowestSlot(c, spell.Level); plan.UsesSlot = true; }
        }
        // A costly Material component that the spell consumes is paid for in coin (see README, Deviations).
        if (ConsumedMaterialCp(spell) is long cp && cp > 0 && !req.Free && c.Kind != CreatureKind.Monster && c.CoinsCp < cp)
            p.Add($"{spell.Name} consumes a component worth {spell.MaterialCostGp:0} GP, which {c.Name} cannot afford.");
        if (p.Count > 0 || req.Narrative) return p;

        var tg = spell.Targeting;
        int range = spell.Touch ? 5 : spell.RangeFt;
        if (spell.Id == "eldritch_blast") range = BlastRange(c, range);
        // Spare the Dying's Cantrip Upgrade doubles its range at levels 5, 11 and 17 (SRD 5.2.1 p.163).
        if (spell.Handler == "spare_the_dying") range *= c.Level >= 17 ? 8 : c.Level >= 11 ? 4 : c.Level >= 5 ? 2 : 1;
        switch (tg.Kind)
        {
            case "self":
                plan.Targets.Add(c);
                if (spell.Effects.Any(e => e.Type == EffectType.Teleport))
                {
                    int feet = spell.Effects.First(e => e.Type == EffectType.Teleport).Feet ?? 30;
                    if (req.Point is not { } dest) p.Add("Choose a destination point.");
                    else if (c.Pos.DistanceFeet(dest) > feet) p.Add($"Destination is beyond {feet} feet.");
                    else if (!ctx.Map.IsWalkable(dest) || ctx.CreatureAt(dest, c.Id) is not null) p.Add("Destination is not an unoccupied space.");
                    else if (!ctx.Field.HasLineOfSight(c.Pos, dest)) p.Add("Destination is not visible.");
                }
                break;
            case "creature" when spell.AfterHit is not null:
            {
                var struck = AfterHitTarget(ctx, c, spell);
                if (struck is null) p.Add($"{spell.Name} is cast right after a hit.");
                else if (req.TargetIds.Any(id => id != struck.Id)) p.Add($"{spell.Name} falls on the creature just hit, {struck.Name}.");
                else plan.Targets.Add(struck);
                break;
            }
            case "creature":
            {
                int max = MaxTargets(spell, plan.SlotLevel, c.Level) + (req.Metamagic == Metamagic.Twinned ? 1 : 0);
                if (req.TargetIds.Count == 0) { p.Add("Choose a target."); break; }
                if (req.TargetIds.Count > max) p.Add($"{spell.Name} can target at most {max} creature(s) at this level.");
                if (!tg.AllowRepeat && req.TargetIds.Distinct().Count() != req.TargetIds.Count) p.Add("Each target must be different.");
                foreach (var id in req.TargetIds)
                {
                    var t = ctx.Find(id);
                    if (t is null) { p.Add($"Unknown target '{id}'."); continue; }
                    if (tg.Filter == "dead")
                    {
                        if (!t.Dead) p.Add($"{t.Name} is not dead.");
                        else if (spell.Id == "revivify" && t.DiedAtWorldMinutes is long died && ctx.WorldMinutes - died > 1) p.Add($"{t.Name} died more than a minute ago.");
                    }
                    else if (t.Dead) p.Add($"{t.Name} is dead.");
                    if (tg.Filter == "other" && t.Id == c.Id) p.Add($"{spell.Name} cannot target yourself.");
                    if (tg.Filter == "ally" && t.Id != c.Id && Combat.Sides.AreEnemies(ctx, c, t)) p.Add($"{t.Name} is not willing.");
                    bool atHand = t.Id == c.Id || req.Gathered && !Combat.Sides.AreEnemies(ctx, c, t);
                    if (!atHand && c.Pos.DistanceFeet(t.Pos) > range) p.Add($"{t.Name} is out of range ({range} ft).");
                    else if (!atHand && !ctx.Field.HasLineOfSight(c.Pos, t.Pos)) p.Add($"No clear path to {t.Name}.");
                    else plan.Targets.Add(t);
                }
                break;
            }
            case "area":
            {
                var area = tg.Area!;
                GridPos origin;
                GridPos? toward = null;
                if (area.Origin == "self")
                {
                    origin = c.Pos;
                    toward = req.Point ?? (req.TargetIds.Count > 0 ? ctx.Find(req.TargetIds[0])?.Pos : null);
                    if (toward is null && area.Shape is AreaShape.Cone or AreaShape.Line or AreaShape.Cube) p.Add("Choose a direction (point).");
                }
                else
                {
                    if (req.Point is not { } pt) { p.Add("Choose a point."); break; }
                    origin = pt;
                    if (c.Pos.DistanceFeet(pt) > range) p.Add($"Point is out of range ({range} ft).");
                    else if (!ctx.Field.HasLineOfSight(c.Pos, pt)) p.Add("No clear path to that point.");
                }
                if (p.Count > 0) break;
                plan.Cells = Areas.Cells(ctx, area, origin, toward);
                var inArea = Areas.CreaturesIn(ctx, plan.Cells);
                if (area.Origin == "self" && !tg.IncludeSelf) inArea.RemoveAll(x => x.Id == c.Id);
                if (tg.ChooseCreatures)
                {
                    if (req.TargetIds.Count > 0 && area.Origin != "self") inArea.RemoveAll(x => !req.TargetIds.Contains(x.Id));
                    else inArea.RemoveAll(x => !Combat.Sides.AreEnemies(ctx, c, x));
                }
                plan.Targets = inArea;
                break;
            }
            case "point":
                if (req.Point is not { } point) p.Add("Choose a point.");
                else if (c.Pos.DistanceFeet(point) > range) p.Add($"Point is out of range ({range} ft).");
                else if (!ctx.Field.HasLineOfSight(c.Pos, point)) p.Add("No clear path to that point.");
                break;
        }
        return p;
    }

    private static EffectContext BuildContext(RulesContext ctx, Creature c, SpellDef spell, int slotLevel, CastRequest? req, GridPos? origin)
    {
        var ability = Stats.SpellAbility(ctx.Rules, c);
        var ectx = new EffectContext
        {
            SourceId = c.Id, Key = spell.Id, Label = spell.Name,
            SaveDc = Stats.SpellSaveDc(ctx.Rules, c), AttackBonus = Stats.SpellAttackBonus(ctx.Rules, c), AbilityMod = c.Mod(ability),
            SlotLevel = slotLevel, BaseLevel = spell.Level, IsSpell = true, IsCantrip = spell.Level == 0,
            OriginPos = origin ?? c.Pos, Point = req?.Point, SkillChoice = req?.Skill, RangeFt = spell.Touch ? 5 : spell.Id == "eldritch_blast" ? BlastRange(c, spell.RangeFt) : spell.RangeFt,
        };
        if (req?.Metamagic == Metamagic.Empowered) ectx.Empowered = Math.Max(1, c.Mod(Ability.Cha));
        // Disciple of Life (Life Domain 3): +2 + slot level to healing from spells cast with a slot.
        if (c.HasFeature("disciple_of_life") && slotLevel >= 1 && spell.Effects.Any(e => e.Type == EffectType.Heal))
            ectx.HealBonus = 2 + slotLevel;
        return ectx;
    }

    /// <summary>
    /// Casts a spell: validates, spends the slot or free use, starts concentration, then executes the spell's effects.
    /// Action economy (Magic action, Bonus Action) is the caller's concern. Returns problems if it was illegal (nothing changed).
    /// </summary>
    public static List<string> Cast(RulesContext ctx, CastRequest req)
    {
        var problems = Validate(ctx, req, out var plan);
        if (problems.Count > 0) return problems;
        var c = ctx.Get(req.CasterId);
        var spell = plan.Spell;
        Pay(ctx, c, plan, req.Ritual);
        if (ConsumedMaterialCp(spell) is long cp && !req.Free && c.Kind != CreatureKind.Monster) c.CoinsCp -= cp;
        if (req.Ritual) Lifecycle.AdvanceTime(ctx, 10);

        var tg = spell.Targeting;
        GridPos? origin = tg.Kind == "area" && tg.Area!.Origin == "point" ? req.Point : c.Pos;
        var ectx = BuildContext(ctx, c, spell, plan.SlotLevel, req, origin);
        var ev = new GameEvent(RuleEvents.SpellCast, $"{c.Name} casts {spell.Name}" + (plan.SlotLevel > spell.Level ? $" at level {plan.SlotLevel}." : "."), c.Id, plan.Targets.Count == 1 ? plan.Targets[0].Id : null)
            .With("spell", spell.Id).With("name", spell.Name).With("slot_level", plan.SlotLevel)
            .With("targets", plan.Targets.Select(t => t.Id).ToList()).With("components", spell.Components)
            .With("concentration", spell.Concentration).With("free_cast", !plan.UsesSlot && spell.Level > 0);
        if (req.Metamagic == Metamagic.Heightened) ectx.HeightenedId = plan.Targets.Where(t => Combat.Sides.AreEnemies(ctx, c, t)).OrderByDescending(t => t.Hp).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault()?.Id;
        if (req.Metamagic is not null) ev.With("metamagic", req.Metamagic);
        if (req.Point is { } pt) ev.With("point", pt);
        if (spell.Material is not null) ev.With("material", spell.Material);
        if (spell.MaterialCostGp > 0) ev.With("material_cost_gp", spell.MaterialCostGp);
        if (plan.Cells.Count > 0) ev.With("cells", plan.Cells);
        ctx.Emit(ev);

        // Casting a spell with a Verbal component ends hiding (SRD 5.2.1 Rules Glossary, Hide).
        if (spell.Verbal) Lifecycle.RemoveByKey(ctx, c, "hidden", "cast_spell");
        Lifecycle.RemoveByKey(ctx, c, "invisibility", "cast_spell");
        if (req.Narrative) return problems;
        if (spell.AfterHit is not null) ectx.Crit = ctx.Encounter?.Turn.LastHitCrit ?? false;
        // A mark moved to a new quarry keeps the time it had left.
        int? timeLeft = c.Effects.Find(e => e.Key == spell.Id && e.Movable)?.RoundsLeft;
        if (spell.Concentration) ectx.ConcentrationGroup = Concentration.Start(ctx, c, spell.Id);

        // Spells that only work on certain kinds of creature (Hold Person: Humanoids) fizzle on the others.
        var affected = plan.Targets;
        if (tg.CreatureTypes is { Count: > 0 } types)
        {
            affected = new List<Creature>();
            foreach (var t in plan.Targets)
            {
                if (types.Any(t.IsType)) { affected.Add(t); continue; }
                ctx.Emit(new GameEvent(RuleEvents.EffectResisted, $"{spell.Name} has no effect on {t.Name}.", c.Id, t.Id).With("key", spell.Id).With("reason", "wrong_type"));
            }
        }
        if (spell.Handler == "spare_the_dying")
            foreach (var t in plan.Targets) if (t.Hp <= 0 && !t.Dead) Health.Stabilize(ctx, t, c.Id);
        EffectExecutor.Apply(ctx, ectx, spell.Effects, plan.Targets.Count > 0 || tg.Kind is "creature" or "area" ? affected : new List<Creature> { c });

        // Vines that found no hold wither at once: nothing is left to concentrate on.
        if (spell is { AfterHit: not null, Concentration: true } && !ctx.Creatures.Values.Any(x => x.Effects.Exists(e => e.ConcentrationGroup == ectx.ConcentrationGroup)))
            Concentration.End(ctx, c, "effect_ended");
        if (timeLeft is int left && c.Effects.Find(e => e.Key == spell.Id) is { } moved) moved.RoundsLeft = left;

        // A summon that can attack immediately does so against the first chosen creature within 5 feet of it.
        if (spell.Effects.Any(e => e.Type == EffectType.Summon))
        {
            var summon = c.Effects.FirstOrDefault(e => e.Summon is not null && e.Key == spell.Id + ":summon");
            var target = req.TargetIds.Count > 0 ? ctx.Find(req.TargetIds[0]) : summon is null || ctx.Encounter is not { Over: false } ? null
                : Combat.Sides.EnemiesOf(ctx, c).Where(f => !f.Dead && f.Hp > 0 && f.Pos.DistanceFeet(summon.Summon!.Pos) <= 5)
                    .OrderBy(f => f.Pos.DistanceFeet(summon.Summon!.Pos)).ThenBy(f => f.Id, StringComparer.Ordinal).FirstOrDefault();
            if (summon is not null && target is not null) Summons.Attack(ctx, c, summon, target);
        }
        if (spell.Handler == "goodberry")
        {
            var berries = new ActiveEffect { Key = spell.Id, Label = spell.Name, SourceId = c.Id };
            Lifecycle.SetDuration(ctx, berries, DurationSpec.Hours(24), c.Id, c.Id);
            Lifecycle.Add(ctx, c, berries);
            c.AddItem("goodberry", 10);
        }
        return problems;
    }

    private static void Pay(RulesContext ctx, Creature c, CastPlan plan, bool ritual)
    {
        if (ritual || plan.Spell.Level == 0) return;
        if (plan.FreeResource is not null)
        {
            if (plan.FreeResource != "") Resources.Spend(ctx, c, plan.FreeResource, 1);
            return;
        }
        Resources.Spend(ctx, c, Creature.SlotKey(plan.SlotLevel), 1);
        if (ctx.Encounter is { Over: false } enc && enc.Turn.ActorId == c.Id) enc.Turn.SpellSlotSpent = true;
    }

    /// <summary>Casts a self-targeted reaction spell (Shield) without further validation; the caller has checked <see cref="CanCastNow"/>.</summary>
    public static void CastReaction(RulesContext ctx, Creature c, string spellId, Creature? at = null)
    {
        at ??= c;
        var spell = ctx.Rules.Spell(spellId);
        var plan = new CastPlan { Spell = spell };
        if (FreeUse(c, spellId) is { } free) { plan.FreeResource = free; plan.SlotLevel = spell.Level; }
        else { plan.SlotLevel = LowestSlot(c, spell.Level); plan.UsesSlot = true; }
        Pay(ctx, c, plan, false);
        ctx.Emit(new GameEvent(RuleEvents.SpellCast, $"{c.Name} casts {spell.Name}.", c.Id, at.Id == c.Id ? null : at.Id)
            .With("spell", spell.Id).With("name", spell.Name).With("slot_level", plan.SlotLevel).With("targets", new[] { at.Id })
            .With("components", spell.Components).With("concentration", false).With("free_cast", !plan.UsesSlot));
        var ectx = BuildContext(ctx, c, spell, plan.SlotLevel, null, c.Pos);
        EffectExecutor.Apply(ctx, ectx, spell.Effects, new[] { at });
    }
}

/// <summary>Persistent controllable effects such as Spiritual Weapon.</summary>
public static class Summons
{
    public static IEnumerable<ActiveEffect> Of(Creature owner) => owner.Effects.Where(e => e.Summon is not null);

    /// <summary>Cells the summon could move to (within its move distance, walkable) from which it is within 5 ft of the target.</summary>
    public static GridPos? SpotNear(RulesContext ctx, ActiveEffect summon, Creature target)
    {
        var s = summon.Summon!;
        if (s.Spec.AreaFt > 0) return s.Pos.DistanceFeet(target.Pos) <= s.Spec.MoveFt ? target.Pos : null;   // it comes down on their head
        if (s.Pos.DistanceFeet(target.Pos) <= 5) return s.Pos;
        GridPos? best = null;
        int bestDist = int.MaxValue;
        foreach (var d in GridPos.Neighbours8.Prepend(new GridPos(0, 0)))
        {
            var p = target.Pos + d;
            if (!ctx.Map.InBounds(p) || ctx.Map.TileOrVoid(p).BlocksSight) continue;
            int dist = s.Pos.DistanceFeet(p);
            if (dist > s.Spec.MoveFt) continue;
            if (dist < bestDist) { best = p; bestDist = dist; }
        }
        return best;
    }

    /// <summary>The summon's attack against a creature within 5 feet of it.</summary>
    public static bool Attack(RulesContext ctx, Creature owner, ActiveEffect summon, Creature target)
    {
        var s = summon.Summon!;
        if (s.Spec.Attack is null || s.Pos.DistanceFeet(target.Pos) > Math.Max(5, s.Spec.AreaFt)) return false;
        var ability = Stats.SpellAbility(ctx.Rules, owner);
        string key = summon.Key.EndsWith(":summon", StringComparison.Ordinal) ? summon.Key[..^7] : summon.Key;
        var ectx = new EffectContext
        {
            SourceId = owner.Id, Key = key, Label = s.Spec.Name, SaveDc = Stats.SpellSaveDc(ctx.Rules, owner),
            AttackBonus = Stats.SpellAttackBonus(ctx.Rules, owner), AbilityMod = owner.Mod(ability),
            SlotLevel = s.SlotLevel, BaseLevel = s.BaseLevel, IsSpell = true, OriginPos = s.Pos, Point = s.Pos,
        };
        ctx.Emit(new GameEvent(RuleEvents.SummonChanged, $"{s.Spec.Name} strikes.", owner.Id, target.Id)
            .With("summon", s.Spec.Id).With("name", s.Spec.Name).With("pos", s.Pos).With("state", "strikes"));
        foreach (var t in s.Spec.AreaFt == 0 ? new List<Creature> { target } : Struck(ctx, owner, s, s.Pos))
            EffectExecutor.ApplyOne(ctx, ectx, s.Spec.Attack, t);
        return true;
    }

    /// <summary>Everybody a wide summon would strike standing there: friend and foe, unless the caster chooses.</summary>
    public static List<Creature> Struck(RulesContext ctx, Creature owner, SummonState s, GridPos at) =>
        Combat.Sides.Participants(ctx).Where(t => !t.Dead && Combat.Sides.InFight(ctx, t) && t.Pos.DistanceFeet(at) <= s.Spec.AreaFt && (!s.Spec.Spares || Combat.Sides.AreEnemies(ctx, owner, t)))
            .OrderBy(t => t.Id, StringComparer.Ordinal).ToList();

    public static void Move(RulesContext ctx, Creature owner, ActiveEffect summon, GridPos to)
    {
        var s = summon.Summon!;
        if (s.Pos == to) return;
        s.Pos = to;
        ctx.Emit(new GameEvent(RuleEvents.SummonChanged, $"{s.Spec.Name} moves.", owner.Id)
            .With("summon", s.Spec.Id).With("name", s.Spec.Name).With("pos", to).With("state", "moved"));
    }
}
