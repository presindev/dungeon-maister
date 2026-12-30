using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Combat;

public static partial class CombatEngine
{
    /// <summary>
    /// Everything <paramref name="actorId"/> may do right now. Empty unless it is that creature's turn, or it has a
    /// pending reaction decision (then only Reaction options). Targets listed are valid at the creature's current position.
    /// </summary>
    public static List<LegalAction> GetLegalActions(RulesContext ctx, string actorId)
    {
        var list = new List<LegalAction>();
        var enc = ctx.Encounter;
        if (enc is null || enc.Over) return list;
        if (enc.Pending is { } pending)
        {
            if (pending.DeciderId != actorId) return list;
            foreach (var o in pending.Options) list.Add(new LegalAction { Type = CommandType.Reaction, Label = $"React: {o}", Cost = "reaction", Option = o });
            list.Add(new LegalAction { Type = CommandType.Reaction, Label = "Do not react", Cost = "free", Option = "decline" });
            return list;
        }
        if (enc.ActiveId != actorId || ctx.Find(actorId) is not { } me) return list;
        var rules = ctx.Rules;
        var turn = enc.Turn;
        bool canAct = Stats.CanAct(rules, me);
        bool action = !turn.ActionUsed || turn.ExtraActions > 0;
        bool bonus = !turn.BonusUsed;
        var foes = Sides.EnemiesOf(ctx, me).Where(f => !f.Dead).OrderBy(f => f.Id, StringComparer.Ordinal).ToList();
        var everyone = Sides.Participants(ctx).Where(c => !c.Dead && Sides.InFight(ctx, c)).OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        List<string> Within(IEnumerable<Creature> cs, int feet, bool los = true) =>
            cs.Where(c => c.Id != me.Id && me.Pos.DistanceFeet(c.Pos) <= feet && (!los || ctx.Field.HasLineOfSight(me.Pos, c.Pos))).Select(c => c.Id).ToList();

        list.Add(new LegalAction { Type = CommandType.EndTurn, Label = "End turn", Cost = "free" });
        int move = MovementLeft(ctx, me);
        bool prone = Stats.Has(rules, me, "prone");
        if (move > 0)
        {
            if (prone)
            {
                if (move >= Stats.Speed(rules, me) / 2) list.Add(new LegalAction { Type = CommandType.Move, Label = "Stand up", Cost = "movement", Option = "stand", MovementFt = move });
                list.Add(new LegalAction { Type = CommandType.Move, Label = "Crawl", Cost = "movement", Option = "crawl", MovementFt = move, NeedsPoint = true });
            }
            else list.Add(new LegalAction { Type = CommandType.Move, Label = "Move", Cost = "movement", MovementFt = move, NeedsPoint = true });
        }
        if (CanFlee(ctx, me)) list.Add(new LegalAction { Type = CommandType.Flee, Label = "Flee the fight", Cost = "free" });
        list.Add(new LegalAction { Type = CommandType.Surrender, Label = "Surrender", Cost = "free" });
        if (!canAct) return list;

        // ---- attacks
        bool attackOpen = action || turn.AttacksLeft > 0;
        if (me.Actions.Count > 0)
        {
            foreach (var a in me.Actions)
            {
                var step = turn.Multiattack.FirstOrDefault(s => s.Action == a.Id || s.Or.Contains(a.Id));
                bool usable = step is not null || action;
                if (!usable || PoolProblem(me, a) is not null) continue;
                switch (a.Kind)
                {
                    case MonsterActionKind.Multiattack when step is null:
                        list.Add(new LegalAction { Type = CommandType.Attack, Label = a.Name, ActionId = a.Id });
                        break;
                    case MonsterActionKind.Attack when a.Attack is { } at:
                    {
                        bool melee = at.Kind is AttackKind.MeleeWeapon or AttackKind.MeleeSpell;
                        int range = melee ? at.ReachFt : Math.Max(at.RangeFt, at.LongRangeFt);
                        list.Add(new LegalAction { Type = CommandType.Attack, Label = a.Name, Cost = step is not null ? "attack" : "action", ActionId = a.Id, RangeFt = range, TargetIds = Within(foes, range) });
                        break;
                    }
                    case MonsterActionKind.Special when a.Effects.Count > 0:
                        list.Add(new LegalAction { Type = CommandType.UseAction, Label = a.Name, Cost = step is not null ? "attack" : "action", ActionId = a.Id, RangeFt = a.RangeFt, Area = a.Area,
                            NeedsPoint = a.Area is { Origin: not "self" }, TargetIds = a.Area is null ? Within(foes, Math.Max(5, a.RangeFt)) : new() });
                        break;
                }
            }
        }
        if (me.Form is null && (attackOpen || LightExtraAvailable(ctx, me, turn)))
        {
            foreach (var st in me.Inventory)
            {
                if (!rules.Weapons.TryGetValue(st.ItemId, out var w)) continue;
                bool light = !attackOpen;
                if (light && (!w.Has("light") || (me.Equipped.MainHand != w.Id && me.Equipped.OffHand != w.Id))) continue;
                if (w.Ranged && w.Ammunition is not null && me.ItemCount(w.Ammunition) <= 0) continue;
                if (w.Has("two_handed") && me.Equipped.Shield is not null) continue;
                int range = w.Ranged ? w.Range?.Long ?? 0 : w.Has("thrown") && w.Range is not null ? w.Range.Long : w.Has("reach") ? 10 : 5;
                string cost = attackOpen ? (turn.AttacksLeft > 0 ? "attack" : "action")
                    : Stats.HasMastery(me, w) && w.Mastery == "nick" && !turn.NickUsed ? "free" : "bonus";
                if (cost == "bonus" && !bonus) continue;
                list.Add(new LegalAction { Type = CommandType.Attack, Label = $"Attack with {w.Name}", Cost = cost, WeaponId = w.Id, RangeFt = range, TargetIds = Within(foes, range) });
            }
            if (attackOpen)
            {
                var near = Within(foes, 5);
                list.Add(new LegalAction { Type = CommandType.Attack, Label = "Unarmed Strike", Cost = turn.AttacksLeft > 0 ? "attack" : "action", Option = "damage", RangeFt = 5, TargetIds = near });
                foreach (var (opt, label) in new[] { ("grapple", "Grapple"), ("shove_push", "Shove (push 5 ft)"), ("shove_prone", "Shove (knock Prone)") })
                    list.Add(new LegalAction { Type = CommandType.Attack, Label = label, Cost = turn.AttacksLeft > 0 ? "attack" : "action", Option = opt, RangeFt = 5,
                        TargetIds = near.Where(id => (int)ctx.Get(id).Size - (int)me.Size <= 1).ToList() });
            }
        }

        // ---- standard actions
        var bonusOptions = Stats.BonusActionOptions(rules, me).ToList();
        foreach (var (type, name) in new[] { (CommandType.Dash, "dash"), (CommandType.Disengage, "disengage"), (CommandType.Dodge, "dodge"), (CommandType.Hide, "hide") })
        {
            if (type == CommandType.Hide && !CanStayHidden(ctx, me, out _)) continue;
            string label = char.ToUpperInvariant(name[0]) + name[1..];
            if (action) list.Add(new LegalAction { Type = type, Label = label });
            if (bonus && bonusOptions.Contains(name)) list.Add(new LegalAction { Type = type, Label = label + " (Bonus Action)", Cost = "bonus", Bonus = true });
        }
        if (action)
        {
            var near = Within(foes, 5, los: false);
            if (near.Count > 0) list.Add(new LegalAction { Type = CommandType.Help, Label = "Help (distract an enemy)", TargetIds = near, RangeFt = 5 });
            var allies = everyone.Where(c => c.Id != me.Id && !Sides.AreEnemies(ctx, me, c)).Select(c => c.Id).ToList();
            if (allies.Count > 0 && me.SkillProficiencies.Count > 0) list.Add(new LegalAction { Type = CommandType.Help, Label = "Help (assist a check)", TargetIds = allies, Option = "check" });
            list.Add(new LegalAction { Type = CommandType.Search, Label = "Search" });
            list.Add(new LegalAction { Type = CommandType.Study, Label = "Study" });
            list.Add(new LegalAction { Type = CommandType.Influence, Label = "Influence", TargetIds = everyone.Where(c => c.Id != me.Id && c.Hp > 0).Select(c => c.Id).ToList() });
            list.Add(new LegalAction { Type = CommandType.Ready, Label = "Ready an attack" });
            list.Add(new LegalAction { Type = CommandType.Improvised, Label = "Improvise (ask the DM)" });
            if (me.Effects.Any(e => e.EscapeDc is not null)) list.Add(new LegalAction { Type = CommandType.Escape, Label = "Escape the grapple" });
            var dying = everyone.Where(c => Health.IsDying(c) && me.Pos.DistanceFeet(c.Pos) <= 5).Select(c => c.Id).ToList();
            if (dying.Count > 0) list.Add(new LegalAction { Type = CommandType.Stabilize, Label = "Stabilize (Medicine DC 10)", TargetIds = dying, RangeFt = 5 });
        }

        // ---- items
        foreach (var st in me.Inventory)
        {
            if (me.Form is not null || !rules.Gear.TryGetValue(st.ItemId, out var g) || g.Use is not { } use) continue;
            if (use.Effects.Count == 0 && use.Handler != "healers_kit") continue;
            bool fast = use.Cost == "action" && me.HasFeature("fast_hands") && bonus;
            bool ok = use.Cost switch { "action" => action, "bonus" => bonus, _ => true };
            if (!ok && !fast) continue;
            int reach = use.Effects.Any(e => e.Save is not null || e.Attack is not null) ? 20 : 5;
            var targets = use.Target == "creature" ? new[] { me.Id }.Concat(Within(everyone, reach)).ToList() : new List<string>();
            if (use.Handler == "healers_kit" && use.Effects.Count == 0) targets = targets.Where(id => Health.IsDying(ctx.Get(id))).ToList();
            if (use.Handler == "healers_kit" && targets.Count == 0) continue;
            list.Add(new LegalAction { Type = CommandType.Utilize, Label = $"Use {g.Name}", Cost = ok ? use.Cost : "bonus", Bonus = !ok, ItemId = g.Id, TargetIds = targets, RangeFt = reach });
        }

        // ---- spells
        foreach (var id in Stats.CastableSpells(me).OrderBy(x => x, StringComparer.Ordinal))
        {
            if (!rules.Spells.TryGetValue(id, out var sp) || sp.CastingTime is not ("action" or "bonus")) continue;
            string? meta = Metamagic.Ready(ctx, me, sp);
            string cost = sp.CastingTime == "bonus" || meta == Metamagic.Quickened ? "bonus" : "magic";
            if (CostProblem(turn, cost) is not null && !(cost == "magic" && turn.ExtraActions > 0 && !turn.MagicActionTaken)) continue;
            if (!Spellcasting.CanCastNow(ctx, me, id, out _)) continue;
            var la = new LegalAction { Type = CommandType.Magic, Label = $"Cast {sp.Name}", Cost = cost == "magic" ? "action" : "bonus", SpellId = id, RangeFt = sp.Touch ? 5 : sp.RangeFt };
            if (sp.Level > 0 && Spellcasting.FreeUse(me, id) is null || sp.Level > 0 && me.SlotsLeft(Spellcasting.LowestSlot(me, sp.Level)) > 0)
                for (int l = sp.Level; l <= 9; l++) if (me.SlotsLeft(l) > 0) la.SlotLevels.Add(l);
            var tg = sp.Targeting;
            switch (tg.Kind)
            {
                case "creature" when sp.AfterHit is not null:
                    if (Spellcasting.AfterHitTarget(ctx, me, sp) is not { } struck) continue;
                    la.MaxTargets = 1;
                    la.TargetIds = new List<string> { struck.Id };
                    break;
                case "creature":
                    la.MaxTargets = Spellcasting.MaxTargets(sp, la.SlotLevels.Count > 0 ? la.SlotLevels[0] : sp.Level, me.Level) + (meta == Metamagic.Twinned ? 1 : 0);
                    IEnumerable<Creature> pool = tg.Filter switch
                    {
                        "enemy" => foes,
                        "ally" => everyone.Where(c => !Sides.AreEnemies(ctx, me, c)),
                        "dead" => Sides.Participants(ctx).Where(c => c.Dead),
                        "other" => everyone.Where(c => c.Id != me.Id),
                        _ => everyone,
                    };
                    la.TargetIds = pool.Where(c => (c.Id == me.Id && tg.Filter != "other") || (me.Pos.DistanceFeet(c.Pos) <= la.RangeFt && ctx.Field.HasLineOfSight(me.Pos, c.Pos))).Select(c => c.Id).ToList();
                    if (la.TargetIds.Count == 0) continue;
                    break;
                case "area":
                    la.Area = tg.Area;
                    la.NeedsPoint = true;
                    break;
                case "point":
                    la.NeedsPoint = true;
                    break;
                case "self":
                    la.NeedsPoint = sp.Effects.Any(e => e.Type == EffectType.Teleport);
                    break;
            }
            list.Add(la);
        }

        // ---- class features and monster extras
        foreach (var fid in me.Features)
        {
            if (!rules.Features.TryGetValue(fid, out var f)) continue;
            foreach (var fa in f.Actions)
            {
                if (fa.Cost == "reaction" || CostProblem(turn, fa.Cost) is not null && !(fa.Cost == "action" && turn.ExtraActions > 0)) continue;
                if (fa.Resource is not null && me.ResourceLeft(fa.Resource) < fa.ResourceCost && !(fa.Handler == "rage" && Rage.Active(me))) continue;
                if (fa.Handler == "steady_aim" && turn.MovementUsedFt > 0) continue;
                if (fa.Handler == "action_surge" && turn.ActionSurgeUsed) continue;
                if (FeatureProblem(ctx, me, fa) is not null) continue;
                if (fa.Handler == "reckless_attack" && (turn.AttackRolled || me.Effects.Exists(e => e.Key == "reckless_attack"))) continue;
                var la = new LegalAction { Type = CommandType.UseFeature, Label = fa.Name, Cost = fa.Cost == "magic" ? "action" : fa.Cost, FeatureId = fid, ActionId = fa.Id, RangeFt = fa.RangeFt };
                if (fa.Target is "creature" or "ally" or "enemy")
                {
                    IEnumerable<Creature> pool = fa.Target == "enemy" ? foes : fa.Target == "ally" ? everyone.Where(c => !Sides.AreEnemies(ctx, me, c)) : everyone;
                    la.TargetIds = pool.Where(c => c.Id == me.Id ? fa.Target != "enemy" : me.Pos.DistanceFeet(c.Pos) <= Math.Max(5, fa.RangeFt) && ctx.Field.HasLineOfSight(me.Pos, c.Pos)).Where(c => fa.Handler != "bardic_inspiration" || c.Id != me.Id && c.Hp > 0 && Inspiration.Held(c) is null).Where(c => fa.Handler != "lay_on_hands" || c.Hp < Stats.MaxHp(rules, c)).Where(c => fa.Id != "lay_on_hands_cure" || Stats.Has(rules, c, "poisoned")).Select(c => c.Id).ToList();
                    if (fa.Handler == "stunning_strike") la.TargetIds = la.TargetIds.Where(id => id == turn.LastHitMonkId).ToList();
                    if (la.TargetIds.Count == 0) continue;
                }
                list.Add(la);
            }
        }
        foreach (var a in me.BonusActions)
        {
            if (!bonus || PoolProblem(me, a) is not null) continue;
            if (a.Kind == MonsterActionKind.Spell) list.Add(new LegalAction { Type = CommandType.UseAction, Label = a.Name, Cost = "bonus", ActionId = a.Id, SpellId = a.Spell, NeedsPoint = true, RangeFt = 60 });
            else if (a.Kind == MonsterActionKind.Special && a.Effects.Count > 0)
                list.Add(new LegalAction { Type = CommandType.UseAction, Label = a.Name, Cost = "bonus", ActionId = a.Id, RangeFt = a.RangeFt, TargetIds = Within(foes, Math.Max(5, a.RangeFt)) });
        }
        foreach (var s in Summons.Of(me))
        {
            string cost = s.Summon!.Spec.Cost;
            if (CostProblem(turn, cost) is not null) continue;
            var targets = foes.Where(f => Summons.SpotNear(ctx, s, f) is not null).Select(f => f.Id).ToList();
            if (targets.Count > 0) list.Add(new LegalAction { Type = CommandType.SummonAttack, Label = $"Attack with {s.Summon.Spec.Name}", Cost = cost, ActionId = s.Summon.Spec.Id, TargetIds = targets });
        }
        return list;
    }

    private static bool LightExtraAvailable(RulesContext ctx, Creature me, TurnState turn)
    {
        if (!turn.AttackActionTaken || turn.LightExtraAttackUsed || turn.LightWeaponsUsed.Count == 0) return false;
        foreach (var (hand, id) in new[] { ("main", me.Equipped.MainHand), ("off", me.Equipped.OffHand) })
        {
            if (id is null || !ctx.Rules.Weapons.TryGetValue(id, out var w) || !w.Has("light")) continue;
            if (turn.LightWeaponsUsed.Any(h => h != hand)) return true;
        }
        return false;
    }
}
