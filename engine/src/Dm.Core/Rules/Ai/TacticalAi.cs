using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Ai;

/// <summary>
/// Deterministic utility AI for monsters, NPCs and companions. It never rolls dice and reads only public state, so the
/// same situation always yields the same command. Behaviour is steered by <see cref="Tactics"/> on the combatant
/// (set by the DM) or on the creature: "aggressive" (default), "defensive", "protect:&lt;id&gt;", "capture",
/// "flee_when_bloodied", plus <see cref="Tactics.FleeBelowHpPct"/>.
/// </summary>
public static class TacticalAi
{
    /// <summary>Plays the creature's whole turn (and answers any reaction prompts addressed to it). Returns every event produced.</summary>
    public static List<GameEvent> TakeTurn(RulesContext ctx, string actorId)
    {
        var events = new List<GameEvent>();
        var enc = ctx.Encounter;
        if (enc is null) return events;
        long turnNo = enc.TurnCounter;
        for (int i = 0; i < 40 && !enc.Over; i++)
        {
            if (enc.Pending is { } pend)
            {
                // Reaction prompts raised during this turn: an AI answers for AI deciders. A prompt addressed to a
                // player-controlled creature (asked only when automatic reactions are off) is the player's to answer:
                // the turn pauses here and resumes after the answer.
                if (ctx.Find(pend.DeciderId) is { PlayerControlled: true }) break;
                var rr = CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = pend.DeciderId, Option = pend.Options.FirstOrDefault() });
                events.AddRange(rr.Events);
                if (!rr.Ok) break;
                continue;
            }
            if (enc.TurnCounter != turnNo || enc.ActiveId != actorId) break;
            var cmd = Decide(ctx, actorId);
            var res = CombatEngine.Execute(ctx, cmd);
            if (!res.Ok)
            {
                // A rejected idea must never stall the fight: end the turn instead.
                res = CombatEngine.Execute(ctx, CombatCommand.EndTurn(actorId));
                events.AddRange(res.Events);
                break;
            }
            events.AddRange(res.Events);
        }
        if (!enc.Over && enc.Pending is null && enc.TurnCounter == turnNo && enc.ActiveId == actorId)
            events.AddRange(CombatEngine.Execute(ctx, CombatCommand.EndTurn(actorId)).Events);
        return events;
    }

    private sealed record Option(double Score, CombatCommand Command, List<GridPos>? MoveFirst = null);

    /// <summary>The next single command for the active creature (or its reaction answer).</summary>
    public static CombatCommand Decide(RulesContext ctx, string actorId)
    {
        var enc = ctx.Encounter!;
        if (enc.Pending is { } pend && pend.DeciderId == actorId)
            return new CombatCommand { Type = CommandType.Reaction, ActorId = actorId, Option = pend.Options.FirstOrDefault() };
        var me = ctx.Get(actorId);
        var rules = ctx.Rules;
        var turn = enc.Turn;
        var end = CombatCommand.EndTurn(actorId);
        if (enc.ActiveId != actorId) return end;
        var cb = enc.Find(actorId)!;
        var tactics = me.Tactics;
        string mode = !string.IsNullOrEmpty(cb.Tactics) ? cb.Tactics : !string.IsNullOrEmpty(tactics.Mode) ? tactics.Mode : "aggressive";
        bool canAct = Stats.CanAct(rules, me);
        int moveLeft = CombatEngine.MovementLeft(ctx, me);
        bool prone = Stats.Has(rules, me, "prone");
        int maxHp = Math.Max(1, Stats.MaxHp(rules, me));

        var foes = Sides.EnemiesOf(ctx, me).Where(f => !f.IsDown && !f.Effects.Any(e => e.Key == "hidden"))
            .OrderBy(f => f.Id, StringComparer.Ordinal).ToList();
        if (foes.Count == 0) return end;

        // ---- running away
        bool flee = (mode == "flee_when_bloodied" && me.Hp <= maxHp / 2) || (tactics.FleeBelowHpPct > 0 && me.Hp * 100 <= tactics.FleeBelowHpPct * maxHp);
        if (flee)
        {
            if (CombatEngine.CanFlee(ctx, me)) return new CombatCommand { Type = CommandType.Flee, ActorId = actorId };
            if (prone && moveLeft >= Stats.Speed(rules, me) / 2) return new CombatCommand { Type = CommandType.Move, ActorId = actorId, Option = "stand" };
            bool threatened = foes.Any(f => f.Pos.DistanceFeet(me.Pos) <= Attacks.MeleeReach(rules, f) && Stats.CanAct(rules, f));
            if (canAct && threatened && !turn.Disengaged)
            {
                if (!turn.BonusUsed && Stats.BonusActionOptions(rules, me).Contains("disengage")) return CombatCommand.Simple(CommandType.Disengage, actorId, bonus: true);
                if (!turn.ActionUsed) return CombatCommand.Simple(CommandType.Disengage, actorId);
            }
            if (moveLeft >= 5)
            {
                var away = Retreat(ctx, me, foes, moveLeft);
                if (away.Count > 0) return CombatCommand.Move(actorId, away);
            }
            if (canAct && !turn.ActionUsed && !threatened && moveLeft < 5 && !turn.Dashed()) return CombatCommand.Simple(CommandType.Dash, actorId);
            // Cornered: fight on with whatever is in reach (fall through), otherwise end the turn.
        }

        if (prone && moveLeft >= Stats.Speed(rules, me) / 2 && !flee)
            return new CombatCommand { Type = CommandType.Move, ActorId = actorId, Option = "stand" };

        if (!canAct)
            return end;

        var options = new List<Option>();
        var flood = Pathfinder.Flood(ctx, me, moveLeft, prone);
        bool knockOut = mode == "capture";

        // ---- unfinished Multiattack / Extra Attack
        if (turn.Multiattack.Count > 0)
        {
            foreach (var step in turn.Multiattack)
                foreach (var id in new[] { step.Action }.Concat(step.Or))
                {
                    var a = me.Actions.FirstOrDefault(x => x.Id == id);
                    if (a is null) continue;
                    if (a.Kind == MonsterActionKind.Attack) AddMonsterAttack(ctx, me, a, foes, flood, options, knockOut, 0);
                    else if (a.Kind == MonsterActionKind.Special) AddSpecial(ctx, me, a, foes, options);
                }
            return Pick(ctx, me, options, foes, moveLeft, flood, end, allowApproach: true) ?? end;
        }

        bool actionFree = !turn.ActionUsed || turn.ExtraActions > 0;
        bool attacking = turn.AttacksLeft > 0;

        // ---- Steady Aim (Rogue 3): worth the Bonus Action when a shot is lined up and nobody is in the rogue's face
        if (actionFree && !attacking && !turn.BonusUsed && turn.MovementUsedFt == 0 && me.HasFeature("steady_aim")
            && me.Inventory.Select(i => rules.Weapons.GetValueOrDefault(i.ItemId)).Any(w => w is { Ranged: true } && (w.Ammunition is null || me.ItemCount(w.Ammunition) > 0)
                && foes.Any(t => me.Pos.DistanceFeet(t.Pos) <= w.Range!.Normal && ctx.Field.HasLineOfSight(me.Pos, t.Pos)))
            && !foes.Any(t => t.Pos.DistanceFeet(me.Pos) <= 5))
            return new CombatCommand { Type = CommandType.UseFeature, ActorId = actorId, FeatureId = "steady_aim", ActionId = "steady_aim" };
        // ---- Stunning Strike (Monk 5): right after the hit, on somebody worth the point
        if (me.HasFeature("stunning_strike") && !turn.StunTried && me.ResourceLeft(MartialArts.Focus) > 0
            && ctx.Find(turn.LastHitMonkId) is { Dead: false, Hp: >= 12 } struck && !Stats.Has(rules, struck, "stunned") && Sides.AreEnemies(ctx, me, struck) && me.Pos.DistanceFeet(struck.Pos) <= 5)
            return new CombatCommand { Type = CommandType.UseFeature, ActorId = actorId, FeatureId = "stunning_strike", ActionId = "stunning_strike", TargetId = struck.Id };
        if (BeforeAttacking(ctx, me, foes, turn, actionFree && !attacking) is { } first) return first;
        if (actionFree || attacking)
        {
            if (actionFree && !attacking)
            {
                AddHeals(ctx, me, options, bonusOnly: false);
                AddSpells(ctx, me, foes, options, turn, bonusOnly: false);
                foreach (var a in me.Actions)
                {
                    if (a.Recharge is not null || a.UsesPerDay is not null) { if (me.ResourceLeft("action:" + a.Id) <= 0) continue; }
                    switch (a.Kind)
                    {
                        case MonsterActionKind.Attack: AddMonsterAttack(ctx, me, a, foes, flood, options, knockOut, 0); break;
                        case MonsterActionKind.Multiattack: AddMultiattack(ctx, me, a, foes, flood, options); break;
                        case MonsterActionKind.Special: AddSpecial(ctx, me, a, foes, options); break;
                    }
                }
                AddFeatureActions(ctx, me, foes, options, turn, wantBonus: false);
                // A beam or a storm already in the sky costs the action to bring down again.
                foreach (var s in Summons.Of(me).Where(s => s.Summon!.Spec.Cost == "action"))
                    foreach (var t in foes.Where(f => f.Hp > 0 && Summons.SpotNear(ctx, s, f) is not null))
                    {
                        var under = Summons.Struck(ctx, me, s.Summon!, t.Pos);
                        int against = under.Count(c => Sides.AreEnemies(ctx, me, c));
                        options.Add(new Option(9.0 * against - 12 * (under.Count - against), new CombatCommand { Type = CommandType.SummonAttack, ActorId = actorId, TargetId = t.Id, ActionId = s.Summon!.Spec.Id }));
                    }
            }
            if (me.Actions.All(a => a.Kind != MonsterActionKind.Attack && a.Kind != MonsterActionKind.Multiattack))
                AddWeaponAttacks(ctx, me, foes, flood, options, knockOut, lightExtra: false);
            // Defensive creatures hold their ground: they only use what works from where they stand.
            if (mode == "defensive") options.RemoveAll(o => o.MoveFirst is { Count: > 0 });
            if (options.Count > 0 || attacking)
            {
                var pick = Pick(ctx, me, options, foes, moveLeft, flood, null, allowApproach: mode != "defensive");
                if (pick is not null) return pick;
            }
            // Nothing useful in reach even after moving: close the distance, Dash if that is all the action is good for.
            if (!attacking)
            {
                var approach = Approach(ctx, me, foes, moveLeft, mode);
                if (approach.Count > 0) return CombatCommand.Move(actorId, approach);
                if (actionFree && mode != "defensive" && !foes.Any(f => f.Pos.DistanceFeet(me.Pos) <= 5) && FarFromFoes(ctx, me, foes))
                    return CombatCommand.Simple(CommandType.Dash, actorId);
                if (actionFree && mode == "defensive") return CombatCommand.Simple(CommandType.Dodge, actorId);
            }
        }

        // ---- Action Surge: when the action is spent and an enemy is still within reach
        if (turn.ActionUsed && turn.ExtraActions == 0 && turn.AttacksLeft == 0 && !turn.ActionSurgeUsed && me.HasFeature("action_surge") && me.ResourceLeft("action_surge") > 0
            && foes.Any(t => t.Pos.DistanceFeet(me.Pos) <= Attacks.MeleeReach(rules, me)))
            return new CombatCommand { Type = CommandType.UseFeature, ActorId = actorId, FeatureId = "action_surge", ActionId = "action_surge" };

        // ---- bonus action
        if (!turn.BonusUsed)
        {
            var bonus = new List<Option>();
            AddHeals(ctx, me, bonus, bonusOnly: true);
            AddSpells(ctx, me, foes, bonus, turn, bonusOnly: true);
            // A sorcerer with points to spare throws a second spell in the same breath.
            if (turn.ActionUsed && !turn.SpellSlotSpent && me.HasFeature(Metamagic.Quickened) && me.ResourceLeft(Metamagic.Points) >= Metamagic.Cost(Metamagic.Quickened))
            {
                var quick = new List<Option>();
                AddSpells(ctx, me, foes, quick, turn, bonusOnly: false);
                foreach (var o in quick.Where(o => ctx.Rules.Spells[o.Command.SpellId!].Role == "damage")) { o.Command.Metamagic = Metamagic.Quickened; bonus.Add(o with { Score = o.Score - 1 }); }
            }
            AddFeatureActions(ctx, me, foes, bonus, turn, wantBonus: true);
            AddWeaponAttacks(ctx, me, foes, flood, bonus, knockOut, lightExtra: true);
            foreach (var s in Summons.Of(me))
            {
                var t = foes.Where(f => Summons.SpotNear(ctx, s, f) is not null).OrderBy(f => f.Hp).ThenBy(f => f.Id, StringComparer.Ordinal).FirstOrDefault();
                if (t is not null && s.Summon!.Spec.Cost == "bonus")
                    bonus.Add(new Option(8, new CombatCommand { Type = CommandType.SummonAttack, ActorId = actorId, TargetId = t.Id, ActionId = s.Summon.Spec.Id }));
            }
            foreach (var a in me.BonusActions)
            {
                if ((a.Recharge is not null || a.UsesPerDay is not null) && me.ResourceLeft("action:" + a.Id) <= 0) continue;
                if (a.Kind == MonsterActionKind.Spell && a.Spell == "spiritual_weapon" && !Summons.Of(me).Any() && me.Concentration is null)
                {
                    var t = foes.OrderBy(f => f.Pos.DistanceFeet(me.Pos)).ThenBy(f => f.Id, StringComparer.Ordinal).First();
                    var spot = FreeCellNear(ctx, t.Pos, me.Pos, 60);
                    if (spot is not null) bonus.Add(new Option(9, new CombatCommand { Type = CommandType.UseAction, ActorId = actorId, ActionId = a.Id, Point = spot }));
                }
                else if (a.Kind == MonsterActionKind.Special && a.Effects.Count > 0) AddSpecial(ctx, me, a, foes, bonus);
            }
            var pickB = Pick(ctx, me, bonus.Where(o => o.MoveFirst is null).ToList(), foes, moveLeft, flood, null, allowApproach: false);
            if (pickB is not null) return pickB;
        }

        // ---- movement bought with Dash (or left over when nothing was in reach): keep closing in
        if (turn.ExtraMovementFt > 0 && moveLeft >= 5 && !flee)
        {
            var onward = Approach(ctx, me, foes, moveLeft, mode);
            if (onward.Count > 0) return CombatCommand.Move(actorId, onward);
        }

        // ---- a spear thrown from afar: whoever fights hand to hand closes in behind it instead of standing there
        if (turn.ActionUsed && moveLeft >= 5 && !flee && mode != "defensive" && !mode.StartsWith("protect:", StringComparison.Ordinal) && ThrowsOnlyToOpen(me))
        {
            var closer = Approach(ctx, me, foes, moveLeft, mode);
            if (closer.Count > 0) return CombatCommand.Move(actorId, closer);
        }

        // ---- leftover movement: skirmishers back off if they can do it safely; protectors return to their ward
        if (mode.StartsWith("protect:", StringComparison.Ordinal) && moveLeft >= 5 && ctx.Find(mode[8..]) is { Dead: false } ward && ward.Pos.DistanceTo(me.Pos) > 1)
        {
            var back = Pathfinder.Toward(ctx, me, p => p.DistanceTo(ward.Pos) <= 1, moveLeft, prone);
            if (back.Count > 0 && !LeavesReach(ctx, me, foes, back, turn)) return CombatCommand.Move(actorId, back);
        }
        return end;
    }

    // ------------------------------------------------------------------ choosing

    private static CombatCommand? Pick(RulesContext ctx, Creature me, List<Option> options, List<Creature> foes, int moveLeft, Pathfinder.Field flood,
        CombatCommand? fallback, bool allowApproach)
    {
        var best = options
            .OrderByDescending(o => o.Score)
            .ThenBy(o => o.MoveFirst?.Count ?? 0)
            .ThenBy(o => o.Command.TargetId ?? o.Command.TargetIds.FirstOrDefault() ?? "", StringComparer.Ordinal)
            .ThenBy(o => o.Command.WeaponId ?? o.Command.ActionId ?? o.Command.SpellId ?? "", StringComparer.Ordinal)
            .FirstOrDefault(o => o.Score > 0);
        if (best is null)
        {
            if (!allowApproach) return fallback;
            var cbMode = ctx.Encounter?.Find(me.Id)?.Tactics;
            string mode = !string.IsNullOrEmpty(cbMode) ? cbMode : !string.IsNullOrEmpty(me.Tactics.Mode) ? me.Tactics.Mode : "aggressive";
            var approach = Approach(ctx, me, foes, moveLeft, mode);
            return approach.Count > 0 ? CombatCommand.Move(me.Id, approach) : fallback;
        }
        return best.MoveFirst is { Count: > 0 } path ? CombatCommand.Move(me.Id, path) : best.Command;
    }

    private static double HitChance(RulesContext ctx, Creature target, int bonus) =>
        Math.Clamp((21 + bonus - Stats.ArmorClass(ctx.Rules, target)) / 20.0, 0.05, 0.95);

    private static double SaveFailChance(RulesContext ctx, Creature target, Ability ability, int dc) =>
        Math.Clamp((dc - 1 - Stats.SaveBonus(ctx.Rules, target, ability).Total) / 20.0, 0.05, 0.95);

    /// <summary>Value of dealing <paramref name="expected"/> damage to a target: finishing blows and wounded or dangerous targets are worth more.</summary>
    private static double DamageValue(Creature target, double expected)
    {
        double v = Math.Min(expected, target.Hp + 2);
        if (expected >= target.Hp) v += 4;
        if (target.Concentration is not null) v += 1.5;
        return v + (1.0 - (double)target.Hp / Math.Max(1, target.MaxHp));
    }

    /// <summary>A cell from which the target is within <paramref name="rangeFt"/> (and visible, for ranged), cheapest first; null if none this turn.</summary>
    private static List<GridPos>? PathIntoRange(RulesContext ctx, Creature me, Creature target, int rangeFt, bool needLos, Pathfinder.Field flood, int? keepAwayFt = null)
    {
        bool Good(GridPos p) => p.DistanceFeet(target.Pos) <= rangeFt && (!needLos || ctx.Field.HasLineOfSight(p, target.Pos));
        if (Good(me.Pos)) return new List<GridPos>();
        GridPos? best = null;
        foreach (var (cell, cost) in flood.Cost)
        {
            if (cell == me.Pos || !Good(cell) || ctx.CreatureAt(cell, me.Id) is not null) continue;
            if (best is null || (cost, cell.Y, cell.X).CompareTo((flood.Cost[best.Value], best.Value.Y, best.Value.X)) < 0) best = cell;
        }
        return best is null ? null : flood.PathTo(best.Value);
    }

    private static void AddMonsterAttack(RulesContext ctx, Creature me, MonsterAction a, List<Creature> foes, Pathfinder.Field flood, List<Option> options, bool knockOut, double bias)
    {
        if (a.Attack is not { } at) return;
        bool melee = at.Kind is AttackKind.MeleeWeapon or AttackKind.MeleeSpell;
        int range = melee ? at.ReachFt : Math.Max(at.RangeFt, at.LongRangeFt);
        double avg = a.Damage.Sum(d => DiceExpr.Parse(d.Dice).Average) + (a.OnHit?.Count > 0 ? 2 : 0);
        bool adjacentFoe = foes.Any(f => f.Pos.DistanceFeet(me.Pos) <= 5 && Stats.CanAct(ctx.Rules, f));
        foreach (var t in foes)
        {
            var path = PathIntoRange(ctx, me, t, range, true, flood);
            if (path is null) continue;
            double chance = HitChance(ctx, t, at.Bonus ?? 0);
            if (!melee && (adjacentFoe && path.Count == 0)) chance *= 0.6;                           // ranged attack in melee: Disadvantage
            if (!melee && me.Pos.DistanceFeet(t.Pos) > at.RangeFt && path.Count == 0) chance *= 0.6;   // long range
            double score = DamageValue(t, chance * avg) + bias - path.Count * 0.01 - (LeavesReach(ctx, me, foes, path, ctx.Encounter!.Turn) ? 4 : 0);
            options.Add(new Option(score, new CombatCommand { Type = CommandType.Attack, ActorId = me.Id, TargetId = t.Id, ActionId = a.Id, KnockOut = knockOut && melee }, path.Count > 0 ? path : null));
        }
    }

    private static void AddMultiattack(RulesContext ctx, Creature me, MonsterAction multi, List<Creature> foes, Pathfinder.Field flood, List<Option> options)
    {
        // Value a Multiattack as the sum of its steps against the best target each could reach now or after moving.
        var probe = new List<Option>();
        double total = 0;
        List<GridPos>? firstPath = null;
        foreach (var step in multi.Sequence)
        {
            probe.Clear();
            foreach (var id in new[] { step.Action }.Concat(step.Or))
            {
                var a = me.Actions.FirstOrDefault(x => x.Id == id);
                if (a is null) continue;
                if (a.Kind == MonsterActionKind.Attack) AddMonsterAttack(ctx, me, a, foes, flood, probe, false, 0);
                else if (a.Kind == MonsterActionKind.Special) AddSpecial(ctx, me, a, foes, probe);
            }
            var best = probe.OrderByDescending(o => o.Score).ThenBy(o => o.MoveFirst?.Count ?? 0).FirstOrDefault();
            if (best is null) continue;
            total += best.Score * step.Count;
            firstPath ??= best.MoveFirst ?? new List<GridPos>();
        }
        if (total <= 0 || firstPath is null) return;
        options.Add(new Option(total + 0.5, new CombatCommand { Type = CommandType.Attack, ActorId = me.Id, ActionId = multi.Id }, firstPath.Count > 0 ? firstPath : null));
    }

    private static void AddSpecial(RulesContext ctx, Creature me, MonsterAction a, List<Creature> foes, List<Option> options)
    {
        if (a.Effects.Count == 0) return;
        if ((a.Recharge is not null || a.UsesPerDay is not null) && me.ResourceLeft("action:" + a.Id) <= 0) return;
        double perTarget = a.Effects.Sum(e => EffectValue(e));
        if (a.Area is { } area)
        {
            foreach (var t in foes)
            {
                GridPos origin = area.Origin == "self" ? me.Pos : t.Pos;
                if (area.Origin != "self" && me.Pos.DistanceFeet(t.Pos) > a.RangeFt) continue;
                var cells = Areas.Cells(ctx, area, origin, t.Pos);
                var hit = Areas.CreaturesIn(ctx, cells).Where(c => c.Id != me.Id).ToList();
                int enemies = hit.Count(c => Sides.AreEnemies(ctx, me, c)), friends = hit.Count - enemies;
                double score = (enemies - 1.5 * friends) * perTarget * 0.6;
                if (enemies >= 1) options.Add(new Option(score, new CombatCommand { Type = CommandType.UseAction, ActorId = me.Id, ActionId = a.Id, TargetId = t.Id, Point = t.Pos }));
            }
            return;
        }
        foreach (var t in foes)
        {
            if (me.Pos.DistanceFeet(t.Pos) > Math.Max(5, a.RangeFt) || !ctx.Field.HasLineOfSight(me.Pos, t.Pos)) continue;
            if (a.Effects.Any(e => e.Type == EffectType.Condition && e.Condition is not null && Stats.Has(ctx.Rules, t, e.Condition))) continue;
            options.Add(new Option(DamageValue(t, perTarget * 0.6), new CombatCommand { Type = CommandType.UseAction, ActorId = me.Id, ActionId = a.Id, TargetId = t.Id }));
        }
    }

    /// <summary>Rough worth of one effect on one target, in hit points of damage.</summary>
    private static double EffectValue(Effect e, int slotLevel = 0, int baseLevel = 0, int cantripTier = 1)
    {
        double v = 0;
        switch (e.Type)
        {
            case EffectType.Damage:
            {
                double avg = e.Dice is not null && DiceExpr.TryParse(e.Dice, out var d) ? d.Average : 0;
                if (e.Scaling?.Cantrip == true && e.Dice is not null && DiceExpr.TryParse(e.Dice, out var cd)) avg = cd.Average * cantripTier;
                if (e.Scaling?.DicePerSlotLevel is { } per && slotLevel > baseLevel && DiceExpr.TryParse(per, out var pd)) avg += pd.Average * (slotLevel - baseLevel);
                v = avg + (e.Amount ?? 0);
                break;
            }
            case EffectType.Condition:
                v = e.Condition switch { "paralyzed" or "stunned" or "unconscious" => 14, "restrained" or "blinded" or "frightened" => 7, "incapacitated" => 9, "prone" or "poisoned" or "grappled" => 4, _ => 3 };
                break;
            case EffectType.Modify: v = 3; break;
            case EffectType.Move: v = 1; break;
        }
        foreach (var r in e.OnHit ?? new()) v += EffectValue(r, slotLevel, baseLevel, cantripTier);
        foreach (var r in e.OnFail ?? new()) v += EffectValue(r, slotLevel, baseLevel, cantripTier) * 0.8;
        return v;
    }

    private static void AddWeaponAttacks(RulesContext ctx, Creature me, List<Creature> foes, Pathfinder.Field flood, List<Option> options, bool knockOut, bool lightExtra)
    {
        var rules = ctx.Rules;
        if (me.Form is not null) return;
        var turn = ctx.Encounter!.Turn;
        // The Attack action is worth all its blows when weighed against a spell.
        int swings = !lightExtra && turn.AttacksLeft == 0 ? Stats.AttacksPerAction(ctx.Rules, me) : 1;
        if (lightExtra)
        {
            // The Light property's extra attack with the other hand (Bonus Action, or free with Nick).
            if (!turn.AttackActionTaken || turn.LightExtraAttackUsed || turn.LightWeaponsUsed.Count == 0) return;
            foreach (var (hand, id) in new[] { ("main", me.Equipped.MainHand), ("off", me.Equipped.OffHand) })
            {
                if (id is null || !rules.Weapons.TryGetValue(id, out var lw) || !lw.Has("light") || lw.Ranged) continue;
                if (!turn.LightWeaponsUsed.Any(h => h != hand) && !(me.Equipped.MainHand == me.Equipped.OffHand)) continue;
                foreach (var t in foes.Where(f => f.Pos.DistanceFeet(me.Pos) <= 5))
                {
                    var p = Attacks.BuildProfile(ctx, new AttackRequest { AttackerId = me.Id, TargetId = t.Id, Source = AttackSource.Weapon, WeaponId = id, NoAbilityDamage = true }, me);
                    double exp = HitChance(ctx, t, p.Bonus.Sum(b => b.Value)) * p.Damage.Sum(d => d.Dice.Average);
                    options.Add(new Option(DamageValue(t, exp) + 0.2, new CombatCommand { Type = CommandType.Attack, ActorId = me.Id, TargetId = t.Id, WeaponId = id }));
                }
            }
            return;
        }
        bool adjacentFoe = foes.Any(f => f.Pos.DistanceFeet(me.Pos) <= 5 && Stats.CanAct(rules, f));
        var seen = new HashSet<string>();
        foreach (var st in me.Inventory.OrderBy(s => s.ItemId, StringComparer.Ordinal))
        {
            if (!rules.Weapons.TryGetValue(st.ItemId, out var w) || !seen.Add(w.Id)) continue;
            if (w.Ranged && w.Ammunition is not null && me.ItemCount(w.Ammunition) <= 0) continue;
            if (w.Has("two_handed") && me.Equipped.Shield is not null) continue;
            if (w.Has("loading") && turn.LoadingFired) continue;
            bool equipped = me.Equipped.MainHand == w.Id || me.Equipped.OffHand == w.Id;
            foreach (bool thrown in w.Ranged ? new[] { false } : w.Has("thrown") ? new[] { false, true } : new[] { false })
            {
                if (thrown && me.ItemCount(w.Id) <= 1 && equipped && me.Inventory.Count(i => rules.Weapons.ContainsKey(i.ItemId)) <= 1) continue;   // do not throw the only weapon away
                bool ranged = w.Ranged || thrown;
                int range = w.Ranged ? w.Range!.Normal : thrown ? w.Range!.Normal : w.Has("reach") ? 10 : 5;
                foreach (var t in foes)
                {
                    List<GridPos>? path;
                    if (thrown)
                    {
                        if (me.Pos.DistanceFeet(t.Pos) <= 5 || me.Pos.DistanceFeet(t.Pos) > range || !ctx.Field.HasLineOfSight(me.Pos, t.Pos)) continue;
                        path = new List<GridPos>();
                    }
                    else path = PathIntoRange(ctx, me, t, range, ranged, flood);
                    if (path is null) continue;
                    var p = Attacks.BuildProfile(ctx, new AttackRequest { AttackerId = me.Id, TargetId = t.Id, Source = AttackSource.Weapon, WeaponId = w.Id, Thrown = thrown }, me);
                    double chance = HitChance(ctx, t, p.Bonus.Sum(b => b.Value));
                    if (ranged && adjacentFoe && path.Count == 0) chance *= 0.6;
                    double exp = chance * p.Damage.Sum(d => d.Dice.Average);
                    if (me.HasFeature("sneak_attack") && (w.Has("finesse") || w.Ranged)) exp += chance * 2;
                    exp *= swings;
                    double score = DamageValue(t, exp) + (equipped ? 0.3 : 0) - path.Count * 0.01 - (thrown ? 0.5 : 0) - (LeavesReach(ctx, me, foes, path, turn) ? 4 : 0);
                    options.Add(new Option(score, new CombatCommand { Type = CommandType.Attack, ActorId = me.Id, TargetId = t.Id, WeaponId = w.Id, Option = thrown ? "thrown" : null, KnockOut = knockOut && !ranged },
                        path.Count > 0 ? path : null));
                }
            }
        }
        if (seen.Count == 0)
            foreach (var t in foes)
            {
                var path = PathIntoRange(ctx, me, t, 5, false, flood);
                if (path is null) continue;
                var fists = Attacks.BuildProfile(ctx, new AttackRequest { AttackerId = me.Id, TargetId = t.Id, Source = AttackSource.Unarmed }, me);
                double exp = HitChance(ctx, t, fists.Bonus.Sum(b => b.Value)) * Math.Max(1, fists.Damage.Sum(d => d.Dice.Average)) * swings;
                options.Add(new Option(DamageValue(t, exp), new CombatCommand { Type = CommandType.Attack, ActorId = me.Id, TargetId = t.Id, Option = "damage", KnockOut = knockOut }, path.Count > 0 ? path : null));
            }
    }

    private static void AddHeals(RulesContext ctx, Creature me, List<Option> options, bool bonusOnly)
    {
        var rules = ctx.Rules;
        var allies = Sides.AlliesOf(ctx, me).Append(me).Where(a => !a.Dead && Sides.InFight(ctx, a)).DistinctBy(a => a.Id).OrderBy(a => a.Id, StringComparer.Ordinal).ToList();
        double Need(Creature a)
        {
            if (Health.IsDying(a)) return 30;
            if (a.Hp <= 0) return a.Stable ? 12 : 0;
            int max = Math.Max(1, Stats.MaxHp(rules, a));
            return a.Hp * 2 <= max ? 10.0 * (max - a.Hp) / max + 2 : 0;
        }
        foreach (var id in Stats.CastableSpells(me).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!rules.Spells.TryGetValue(id, out var sp) || sp.Role != "heal" || sp.Targeting.Filter == "dead") continue;
            if (sp.Handler == "spare_the_dying" && !bonusOnly && Spellcasting.CanCastNow(ctx, me, id, out _))
            {
                int reach = sp.RangeFt * (me.Level >= 5 ? 2 : 1);
                var dying = allies.Where(a => Health.IsDying(a) && me.Pos.DistanceFeet(a.Pos) <= reach && ctx.Field.HasLineOfSight(me.Pos, a.Pos)).OrderBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
                if (dying is not null) options.Add(new Option(14, CombatCommand.Cast(me.Id, id, new[] { dying.Id })));
                continue;
            }
            if (!sp.Effects.Any(e => e.Type == EffectType.Heal)) continue;
            if ((sp.CastingTime == "bonus") != bonusOnly || sp.CastingTime == "reaction") continue;
            if (!Spellcasting.CanCastNow(ctx, me, id, out _)) continue;
            int range = sp.Touch ? 5 : sp.RangeFt;
            var inRange = allies.Where(a => Need(a) > 0 && (a.Id == me.Id || (me.Pos.DistanceFeet(a.Pos) <= range && ctx.Field.HasLineOfSight(me.Pos, a.Pos)))).OrderByDescending(Need).ThenBy(a => a.Id, StringComparer.Ordinal).ToList();
            if (inRange.Count == 0) continue;
            int n = Math.Min(inRange.Count, Math.Max(1, sp.Targeting.Count));
            if (sp.Targeting.Count > 2 && inRange.Count < 2) continue;   // keep mass heals for when they matter
            options.Add(new Option(inRange.Take(n).Sum(Need) - sp.Level * 0.5, CombatCommand.Cast(me.Id, id, inRange.Take(n).Select(a => a.Id))));
        }
        // Potions: a Bonus Action; for oneself when Bloodied, or poured into a dying ally within reach.
        if (bonusOnly && me.Form is null)
            foreach (var st in me.Inventory.OrderBy(s => s.ItemId, StringComparer.Ordinal))
            {
                if (!rules.Gear.TryGetValue(st.ItemId, out var g) || g.Use is not { Cost: "bonus" } use || !use.Effects.Any(e => e.Type == EffectType.Heal)) continue;
                var t = allies.Where(a => Need(a) > 0 && (a.Id == me.Id || (Health.IsDying(a) && me.Pos.DistanceFeet(a.Pos) <= 5))).OrderByDescending(Need).ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
                if (t is not null) options.Add(new Option(Need(t) - 1, new CombatCommand { Type = CommandType.Utilize, ActorId = me.Id, ItemId = g.Id, TargetId = t.Id }));
            }
    }

    private static void AddSpells(RulesContext ctx, Creature me, List<Creature> foes, List<Option> options, TurnState turn, bool bonusOnly)
    {
        var rules = ctx.Rules;
        int tier = me.Level >= 17 ? 4 : me.Level >= 11 ? 3 : me.Level >= 5 ? 2 : 1;
        int dc = Stats.SpellSaveDc(rules, me), atk = Stats.SpellAttackBonus(rules, me);
        bool adjacentFoe = foes.Any(f => f.Pos.DistanceFeet(me.Pos) <= 5 && Stats.CanAct(rules, f));
        var allies = Sides.AlliesOf(ctx, me).Append(me).Where(a => !a.Dead && a.Hp > 0).DistinctBy(a => a.Id).OrderBy(a => a.Id, StringComparer.Ordinal).ToList();
        foreach (var id in Stats.CastableSpells(me).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!rules.Spells.TryGetValue(id, out var sp) || sp.Role is "heal" or "utility") continue;
            if (sp.CastingTime == "reaction" || (sp.CastingTime == "bonus") != bonusOnly) continue;
            if (sp.Concentration && me.Concentration is not null) continue;
            if (!Spellcasting.CanCastNow(ctx, me, id, out _)) continue;
            bool free = sp.Level == 0 || Spellcasting.FreeUse(me, id) is not null;
            int slot = sp.Level == 0 ? 0 : free ? sp.Level : Spellcasting.LowestSlot(me, sp.Level);
            double cost = free ? 0 : 1.5 + slot;                 // a slot is a resource: leveled spells must beat cantrips by a margin
            int range = sp.Touch ? 5 : sp.RangeFt;
            var tg = sp.Targeting;
            double Per(Creature t)
            {
                double v = 0;
                foreach (var e in sp.Effects)
                {
                    if (e.CreatureTypes is { Count: > 0 } types && !types.Any(t.IsType)) continue;
                    if (e.Type == EffectType.Condition && e.Condition is not null && (Stats.Has(rules, t, e.Condition) || Stats.ImmuneToCondition(rules, t, e.Condition))) continue;
                    double raw = EffectValue(e, slot, sp.Level, tier);
                    if (e.Attack is not null) v += raw * HitChance(ctx, t, atk) * (e.Attack.Kind == AttackKind.RangedSpell && adjacentFoe ? 0.6 : 1);
                    else if (e.Save is { } sv) v += raw * (sv.OnSuccess == SaveSuccess.Half ? 0.5 + 0.5 * SaveFailChance(ctx, t, sv.Ability, dc) : SaveFailChance(ctx, t, sv.Ability, dc));
                    else v += raw;
                }
                return v;
            }
            if (sp.AfterHit is not null)
            {
                // A smite or snare on the creature just hit: worth it when the target will survive long enough to matter.
                if (Spellcasting.AfterHitTarget(ctx, me, sp) is { } struck)
                {
                    double v = sp.Effects.Any(e => e.Condition is { } cond && (Stats.Has(rules, struck, cond) || Stats.ImmuneToCondition(rules, struck, cond))) ? 0 : Per(struck);
                    if (v > 0) options.Add(new Option(DamageValue(struck, v) - cost * 0.5, CombatCommand.Cast(me.Id, id, new[] { struck.Id })));
                }
                continue;
            }
            switch (sp.Role)
            {
                case "damage" or "control" when tg.Kind == "creature":
                {
                    int max = Spellcasting.MaxTargets(sp, Math.Max(slot, sp.Level), me.Level);
                    var inRange = foes.Where(f => me.Pos.DistanceFeet(f.Pos) <= range && ctx.Field.HasLineOfSight(me.Pos, f.Pos))
                        .Select(f => (f, v: Per(f))).Where(x => x.v > 0).OrderByDescending(x => DamageValue(x.f, x.v)).ThenBy(x => x.f.Id, StringComparer.Ordinal).ToList();
                    if (inRange.Count == 0) break;
                    List<string> targets;
                    double score;
                    if (tg.AllowRepeat)
                    {
                        // Darts/rays: focus the best target.
                        targets = Enumerable.Repeat(inRange[0].f.Id, max).ToList();
                        score = DamageValue(inRange[0].f, inRange[0].v * max);
                    }
                    else
                    {
                        var take = inRange.Take(max).ToList();
                        targets = take.Select(x => x.f.Id).ToList();
                        score = take.Sum(x => DamageValue(x.f, x.v));
                    }
                    options.Add(new Option(score - cost, CombatCommand.Cast(me.Id, id, targets)));
                    break;
                }
                case "damage" or "control" when tg.Kind == "area" && tg.Area is { } area:
                {
                    foreach (var t in foes)
                    {
                        GridPos origin = area.Origin == "self" ? me.Pos : t.Pos;
                        if (area.Origin != "self" && (me.Pos.DistanceFeet(t.Pos) > range || !ctx.Field.HasLineOfSight(me.Pos, t.Pos))) continue;
                        if (area.Origin == "self" && me.Pos.DistanceFeet(t.Pos) > area.SizeFt + 5) continue;
                        var cells = Areas.Cells(ctx, area, origin, t.Pos);
                        var hit = Areas.CreaturesIn(ctx, cells).Where(c => c.Id != me.Id || area.Origin != "self").ToList();
                        double score = 0;
                        int enemies = 0;
                        foreach (var c in hit)
                        {
                            if (Sides.AreEnemies(ctx, me, c)) { if (c.Hp > 0) { score += DamageValue(c, Per(c)); enemies++; } }
                            else score -= 2.5 * Per(c) + 4;
                        }
                        if (enemies == 0) continue;
                        if (sp.Level > 0 && enemies < 2 && !free) score -= 3;     // do not waste area slots on one target
                        options.Add(new Option(score - cost, CombatCommand.Cast(me.Id, id, null, t.Pos)));
                    }
                    break;
                }
                case "damage" when tg.Kind == "point" && sp.Effects.Any(e => e.Type == EffectType.Summon):
                {
                    if (Summons.Of(me).Any()) break;
                    var t = foes.OrderBy(f => f.Pos.DistanceFeet(me.Pos)).ThenBy(f => f.Id, StringComparer.Ordinal).First();
                    var spot = FreeCellNear(ctx, t.Pos, me.Pos, range);
                    if (spot is not null) options.Add(new Option(9 - cost * 0.5, CombatCommand.Cast(me.Id, id, null, spot)));
                    break;
                }
                case "buff" or "defense" when tg.Kind is "creature" or "self":
                {
                    if (sp.Level == 0) break;                         // Guidance and friends are not combat moves
                    if (ctx.Encounter!.Round > 2) break;              // buffs are opening moves
                    string key = sp.Id;
                    var pool = tg.Kind == "self" ? new List<Creature> { me }
                        : allies.Where(a => (a.Id == me.Id || (me.Pos.DistanceFeet(a.Pos) <= range && ctx.Field.HasLineOfSight(me.Pos, a.Pos))) && !a.Effects.Any(e => e.Key == key)).ToList();
                    if (sp.Id == "mage_armor") pool = pool.Where(a => a.Equipped.Armor is null && a.FixedAc is null && a.Id == me.Id).ToList();
                    if (sp.Id == "false_life") pool = pool.Where(a => a.TempHp == 0).ToList();
                    if (pool.Count == 0) break;
                    int max = tg.Kind == "self" ? 1 : Spellcasting.MaxTargets(sp, Math.Max(slot, sp.Level), me.Level);
                    var take = pool.OrderByDescending(a => a.Kind == CreatureKind.Pc ? 1 : 0).ThenBy(a => a.Id, StringComparer.Ordinal).Take(max).ToList();
                    double score = 3.5 * take.Count + (sp.Concentration ? 1 : 0) + (take.Count >= 2 ? 3 : 0);
                    options.Add(new Option(score - cost, CombatCommand.Cast(me.Id, id, tg.Kind == "self" ? null : take.Select(a => a.Id))));
                    break;
                }
            }
        }
    }

    /// <summary>What martial heroes do before they swing: rage, throw caution away, light the sacred weapon, mark a quarry.</summary>
    private static CombatCommand? BeforeAttacking(RulesContext ctx, Creature me, List<Creature> foes, TurnState turn, bool attackAhead)
    {
        if (!attackAhead || me.ClassId is null) return null;
        var rules = ctx.Rules;
        int nearest = foes.Min(f => f.Pos.DistanceFeet(me.Pos));
        CombatCommand Use(string feature, string action) => new() { Type = CommandType.UseFeature, ActorId = me.Id, FeatureId = feature, ActionId = action };
        if (!turn.BonusUsed && me.HasFeature("rage") && !Rage.Active(me) && me.ResourceLeft("rage") > 0 && nearest <= Stats.Speed(rules, me) + 5
            && !(me.Equipped.Armor is { } worn && rules.Armor.TryGetValue(worn, out var a) && a.Category == "heavy"))
            return Use("rage", "rage");
        if (!turn.ActionUsed && me.ResourceLeft("breath_weapon") > 0 && me.Features.Find(f => f.StartsWith("breath_", StringComparison.Ordinal)) is { } breath)
        {
            // worth it for two or more, when no friend stands in the way
            var cone = new AreaSpec { Shape = AreaShape.Cone, SizeFt = 15, Origin = "self" };
            foreach (var f in foes.Where(f => f.Pos.DistanceFeet(me.Pos) <= 15 && ctx.Field.HasLineOfSight(me.Pos, f.Pos)).OrderBy(f => f.Id, StringComparer.Ordinal))
            {
                var hit = Areas.CreaturesIn(ctx, Areas.Cells(ctx, cone, me.Pos, f.Pos)).Where(c => c.Id != me.Id).ToList();
                if (hit.Count >= 2 && hit.All(c => Sides.AreEnemies(ctx, me, c)))
                    return new CombatCommand { Type = CommandType.UseFeature, ActorId = me.Id, FeatureId = breath, ActionId = "breath_weapon", TargetId = f.Id };
            }
        }
        // A druid keeps the shape for when the magic has run out, or is already at work and the enemy is close.
        if (!turn.BonusUsed && me.HasFeature(WildShape.Key) && me.Form is null && me.ResourceLeft(WildShape.Key) > 0 && nearest <= 30
            && (Spellcasting.LowestSlot(me, 1) == 0 || me.Concentration is not null && nearest <= 10 && !Summons.Of(me).Any(s => s.Summon!.Spec.Cost == "action"))
            && WildShape.Fighting(ctx, me, Sides.AlliesOf(ctx, me).Any(a => a.Id != me.Id && !a.IsDown)) is { } shape)
            return Use(WildShape.Key, shape.Id);
        if (!turn.BonusUsed && me.Form is null && me.Cantrips.Contains("shillelagh") && nearest <= Stats.Speed(rules, me) && !me.Effects.Exists(e => e.Key == "shillelagh")
            && me.Equipped.MainHand is "quarterstaff" or "club" && Spellcasting.CanCastNow(ctx, me, "shillelagh", out _))
            return CombatCommand.Cast(me.Id, "shillelagh");
        bool strong = me.Equipped.MainHand is { } hand && rules.Weapons.TryGetValue(hand, out var w) && !w.Ranged && !(w.Has("finesse") && me.Mod(Ability.Dex) > me.Mod(Ability.Str));
        // Recklessness is for a barbarian who can take the blows: healthy, and not surrounded.
        if (strong && me.HasFeature("reckless_attack") && !turn.AttackRolled && !me.Effects.Exists(e => e.Key == "reckless_attack") && nearest <= 5
            && me.Hp * 2 > Stats.MaxHp(rules, me) && foes.Count(f => f.Pos.DistanceFeet(me.Pos) <= 5) <= 2)
            return Use("reckless_attack", "reckless_attack");
        if (strong && me.HasFeature("sacred_weapon") && me.ResourceLeft("channel_divinity") > 0 && !me.Effects.Exists(e => e.Key == "sacred_weapon") && nearest <= 5 && foes.Sum(f => f.Hp) >= 15)
            return Use("sacred_weapon", "sacred_weapon");
        foreach (string mark in new[] { "hunters_mark", "hex" })
        {
            if (turn.BonusUsed || !Stats.CastableSpells(me).Contains(mark) || !Spellcasting.CanCastNow(ctx, me, mark, out _)
                || me.Concentration is not null && !me.Effects.Exists(e => e.Key == mark && e.Movable)) continue;
            var quarry = foes.Where(f => f.Pos.DistanceFeet(me.Pos) <= 90 && ctx.Field.HasLineOfSight(me.Pos, f.Pos) && (Spellcasting.FreeUse(me, mark) is not null || f.Hp >= 10))
                .OrderBy(f => f.Pos.DistanceFeet(me.Pos)).ThenByDescending(f => f.Hp).ThenBy(f => f.Id, StringComparer.Ordinal).FirstOrDefault();
            if (quarry is not null) return CombatCommand.Cast(me.Id, mark, new[] { quarry.Id });
        }
        return null;
    }

    private static void AddFeatureActions(RulesContext ctx, Creature me, List<Creature> foes, List<Option> options, TurnState turn, bool wantBonus)
    {
        var rules = ctx.Rules;
        int maxHp = Math.Max(1, Stats.MaxHp(rules, me));
        foreach (var fid in me.Features)
        {
            if (!rules.Features.TryGetValue(fid, out var f)) continue;
            foreach (var fa in f.Actions)
            {
                if ((fa.Cost == "bonus") != wantBonus && fa.Cost != "free") continue;
                if (fa.Cost == "reaction") continue;
                if (fa.Resource is not null && me.ResourceLeft(fa.Resource) < fa.ResourceCost) continue;
                var cmd = new CombatCommand { Type = CommandType.UseFeature, ActorId = me.Id, FeatureId = fid, ActionId = fa.Id };
                switch (fa.Handler)
                {
                    case "rage":
                        if (Rage.Active(me) && !turn.AttackRolled) options.Add(new Option(3, cmd));   // nobody in reach this turn: keep the fury up
                        break;
                    case "lay_on_hands":
                    {
                        var hurt = Sides.AlliesOf(ctx, me).Append(me).Where(a => !a.Dead && (Health.IsDying(a) || a.Hp > 0 && a.Hp * 2 <= Stats.MaxHp(rules, a)) && me.Pos.DistanceFeet(a.Pos) <= 5)
                            .OrderByDescending(a => Health.IsDying(a)).ThenBy(a => a.Hp).ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
                        if (hurt is null) break;
                        cmd.TargetId = hurt.Id;
                        // One point is enough to wake a dying friend; the rest stays in the pool for the next one.
                        if (Health.IsDying(hurt)) cmd.Option = Math.Max(1, me.ResourceLeft("lay_on_hands") / 2).ToString();
                        options.Add(new Option(Health.IsDying(hurt) ? 28 : 9, cmd));
                        break;
                    }
                    case "bardic_inspiration":
                    {
                        // To whoever is about to need it: a fighter beside an enemy first, the hero before the rest.
                        var friend = Sides.AlliesOf(ctx, me).Where(a => a.Id != me.Id && !a.IsDown && Inspiration.Held(a) is null && me.Pos.DistanceFeet(a.Pos) <= fa.RangeFt && ctx.Field.HasLineOfSight(me.Pos, a.Pos))
                            .OrderByDescending(a => foes.Any(f => f.Pos.DistanceFeet(a.Pos) <= 5)).ThenByDescending(a => a.Kind == CreatureKind.Pc).ThenBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
                        if (friend is null) break;
                        cmd.TargetId = friend.Id;
                        options.Add(new Option(4, cmd));
                        break;
                    }
                    case "second_wind":
                        if (me.Hp * 2 <= maxHp) options.Add(new Option(8 + 10.0 * (maxHp - me.Hp) / maxHp, cmd));
                        break;
                    case "divine_spark":
                    {
                        var dying = Sides.AlliesOf(ctx, me).Where(a => Health.IsDying(a) && me.Pos.DistanceFeet(a.Pos) <= 30 && ctx.Field.HasLineOfSight(me.Pos, a.Pos)).OrderBy(a => a.Id, StringComparer.Ordinal).FirstOrDefault();
                        if (dying is not null) { cmd.TargetId = dying.Id; cmd.Option = "heal"; options.Add(new Option(25, cmd)); }
                        break;
                    }
                    case "turn_undead":
                    {
                        int n = foes.Count(t => t.IsType("undead") && me.Pos.DistanceFeet(t.Pos) <= 30 && ctx.Field.HasLineOfSight(me.Pos, t.Pos) && !Stats.Has(rules, t, "frightened"));
                        if (n >= 2 || (n == 1 && foes.Count == 1)) options.Add(new Option(8.0 * n, cmd));
                        break;
                    }
                    case "preserve_life":
                    {
                        var hurt = Sides.AlliesOf(ctx, me).Append(me).Where(a => !a.Dead && a.Hp > 0 && a.Hp * 2 <= Stats.MaxHp(rules, a) && me.Pos.DistanceFeet(a.Pos) <= 30).ToList();
                        if (hurt.Count >= 2) options.Add(new Option(7.0 * hurt.Count, cmd));
                        break;
                    }
                    case "bonus_strike" or "flurry":
                    {
                        // A flurry for whoever will still be standing after one blow; the plain strike costs nothing.
                        if (MartialArts.Problem(ctx, me, fa) is not null) break;
                        var near = foes.Where(t => t.Hp > 0 && t.Pos.DistanceFeet(me.Pos) <= 5).OrderBy(t => t.Hp).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault();
                        if (near is null || fa.Handler == "flurry" && (fa.Id != "flurry_of_blows" || near.Hp < 6 && foes.Count < 2)) break;
                        cmd.TargetId = near.Id;
                        options.Add(new Option(fa.Handler == "flurry" ? 7 : 5, cmd));
                        break;
                    }
                    case "lands_aid":
                    {
                        // in a fight the shapes matter more: only for a cluster, or when somebody hurt stands among them
                        var best = foes.Where(t => t.Hp > 0 && me.Pos.DistanceFeet(t.Pos) <= fa.RangeFt && ctx.Field.HasLineOfSight(me.Pos, t.Pos))
                            .Select(t => (t, n: foes.Count(o => o.Hp > 0 && o.Pos.DistanceFeet(t.Pos) <= 10), hurt: Sides.AlliesOf(ctx, me).Append(me).Any(a => !a.Dead && a.Hp * 2 <= Stats.MaxHp(rules, a) && a.Pos.DistanceFeet(t.Pos) <= 10)))
                            .OrderByDescending(x => x.n * 5 + (x.hurt ? 8 : 0)).ThenBy(x => x.t.Id, StringComparer.Ordinal).FirstOrDefault();
                        if (best.t is null || best.n < 2 && !best.hurt) break;
                        cmd.TargetId = best.t.Id;
                        options.Add(new Option(best.n * 5 + (best.hurt ? 8 : 0), cmd));
                        break;
                    }
                    case "adrenaline_rush":
                        break;   // used by Approach via Dash logic only when needed; the AI keeps it simple
                }
            }
        }
        // The action-surge option above must be reachable when no action is free; the caller only asks for non-bonus options while one is.
    }

    // ------------------------------------------------------------------ movement helpers

    private static bool FarFromFoes(RulesContext ctx, Creature me, List<Creature> foes) =>
        foes.All(f => f.Pos.DistanceFeet(me.Pos) > 5);

    /// <summary>Would walking this path leave the reach of an enemy that could punish it?</summary>
    private static bool LeavesReach(RulesContext ctx, Creature me, List<Creature> foes, List<GridPos> path, TurnState turn)
    {
        if (turn.Disengaged || path.Count == 0) return false;
        var endPos = path[^1];
        return foes.Any(f => Stats.CanAct(ctx.Rules, f) && f.Pos.DistanceFeet(me.Pos) <= Attacks.MeleeReach(ctx.Rules, f) && f.Pos.DistanceFeet(endPos) > Attacks.MeleeReach(ctx.Rules, f));
    }

    /// <summary>Path towards the fight: next to the nearest enemy (or the ward for protectors); defensive creatures hold their ground.</summary>
    private static List<GridPos> Approach(RulesContext ctx, Creature me, List<Creature> foes, int moveLeft, string mode)
    {
        if (moveLeft < 5 || mode == "defensive") return new List<GridPos>();
        bool prone = Stats.Has(ctx.Rules, me, "prone");
        if (foes.Any(f => f.Pos.DistanceTo(me.Pos) <= 1)) return new List<GridPos>();
        // Protectors only go after enemies that threaten their ward (within 30 ft of it); otherwise they stay beside it.
        if (mode.StartsWith("protect:", StringComparison.Ordinal) && ctx.Find(mode[8..]) is { Dead: false } ward)
        {
            foes = foes.Where(f => f.Pos.DistanceFeet(ward.Pos) <= 30).ToList();
            if (foes.Count == 0)
                return ward.Pos.DistanceTo(me.Pos) <= 1 ? new List<GridPos>() : Pathfinder.Toward(ctx, me, p => p.DistanceTo(ward.Pos) <= 1, moveLeft, prone);
        }
        bool rangedOnly = PrefersRange(ctx, me);
        if (rangedOnly)
        {
            // Shooters walk until they have a line of sight within 60 ft, not into melee.
            return Pathfinder.Toward(ctx, me, p => foes.Any(f => p.DistanceFeet(f.Pos) <= 60 && p.DistanceFeet(f.Pos) > 5 && ctx.Field.HasLineOfSight(p, f.Pos)), moveLeft, prone);
        }
        return Pathfinder.Toward(ctx, me, p => foes.Any(f => p.DistanceTo(f.Pos) <= 1), moveLeft, prone);
    }

    /// <summary>Has a melee attack, and its only ranged attacks are that weapon thrown.</summary>
    private static bool ThrowsOnlyToOpen(Creature me)
    {
        var attacks = me.Actions.Where(a => a.Kind == MonsterActionKind.Attack).ToList();
        var ranged = attacks.Where(a => a.Attack is { Kind: AttackKind.RangedWeapon or AttackKind.RangedSpell }).ToList();
        return ranged.Count > 0 && ranged.Count < attacks.Count && ranged.All(a => a.Id.EndsWith("_thrown", StringComparison.Ordinal));
    }

    private static bool PrefersRange(RulesContext ctx, Creature me)
    {
        if (me.Actions.Count > 0)
            return me.Actions.Where(a => a.Kind == MonsterActionKind.Attack).All(a => a.Attack is { Kind: AttackKind.RangedWeapon or AttackKind.RangedSpell })
                && me.Actions.Any(a => a.Kind == MonsterActionKind.Attack);
        if (me.Equipped.MainHand is { } mh && ctx.Rules.Weapons.TryGetValue(mh, out var w) && w.Ranged && (w.Ammunition is null || me.ItemCount(w.Ammunition) > 0)) return true;
        return me.Equipped.MainHand is null && me.Cantrips.Any(c => ctx.Rules.Spells.TryGetValue(c, out var s) && s.Role == "damage" && s.RangeFt >= 30)
            || (me.ClassId == "wizard");
    }

    /// <summary>Path that ends as far from the enemies as the movement allows (towards an exit or map edge when one is reachable).</summary>
    private static List<GridPos> Retreat(RulesContext ctx, Creature me, List<Creature> foes, int moveLeft)
    {
        bool prone = Stats.Has(ctx.Rules, me, "prone");
        var flood = Pathfinder.Flood(ctx, me, moveLeft, prone);
        GridPos best = me.Pos;
        (int, int, int, int) bestKey = (Key(me.Pos), 0, -me.Pos.Y, -me.Pos.X);
        int Key(GridPos p)
        {
            bool edge = p.X == 0 || p.Y == 0 || p.X == ctx.Map.Width - 1 || p.Y == ctx.Map.Height - 1 || ctx.Map.Exits.Any(e => e.Cells.Contains(p));
            int nearest = foes.Min(f => f.Pos.DistanceTo(p));
            return (edge ? 1000 : 0) + nearest;
        }
        foreach (var (cell, cost) in flood.Cost)
        {
            if (cell == me.Pos || ctx.CreatureAt(cell, me.Id) is not null) continue;
            var key = (Key(cell), -cost, -cell.Y, -cell.X);
            if (key.CompareTo(bestKey) > 0) { best = cell; bestKey = key; }
        }
        return best == me.Pos ? new List<GridPos>() : flood.PathTo(best) ?? new List<GridPos>();
    }

    /// <summary>A free walkable cell adjacent to <paramref name="around"/> within range of <paramref name="from"/>.</summary>
    private static GridPos? FreeCellNear(RulesContext ctx, GridPos around, GridPos from, int rangeFt)
    {
        foreach (var p in GridPos.Neighbours8.Select(d => new GridPos(around.X + d.X, around.Y + d.Y)).OrderBy(p => p.DistanceTo(from)).ThenBy(p => p.Y).ThenBy(p => p.X))
            if (ctx.Map.InBounds(p) && ctx.Map.IsWalkable(p) && ctx.CreatureAt(p) is null && from.DistanceFeet(p) <= rangeFt && ctx.Field.HasLineOfSight(from, p)) return p;
        return null;
    }

    private static bool Dashed(this TurnState turn) => turn.ExtraMovementFt > 0;
}
