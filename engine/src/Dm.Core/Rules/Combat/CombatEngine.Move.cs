using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.World;

namespace Dm.Core.Rules.Combat;

public static partial class CombatEngine
{
    /// <summary>Can <paramref name="mover"/> pass through the cell (terrain, objects, other creatures)? Allies may be passed; enemies only by Halfling Nimbleness (a size larger) or when they are down.</summary>
    public static bool CanEnter(RulesContext ctx, Creature mover, GridPos p)
    {
        if (!ctx.Map.IsWalkable(p)) return false;
        var other = ctx.CreatureAt(p, mover.Id);
        if (other is null) return true;
        if (!Sides.AreEnemies(ctx, mover, other)) return true;
        if (other.Hp <= 0 || Stats.Incapacitated(ctx.Rules, other)) return true;
        if (mover.HasFeature("halfling_nimbleness") && other.Size > mover.Size) return true;
        return Math.Abs((int)other.Size - (int)mover.Size) >= 2;
    }

    /// <summary>Feet of movement needed to step into a cell: 5, doubled by Difficult Terrain, +5 when crawling or dragging a grappled creature.</summary>
    public static int StepCost(RulesContext ctx, Creature mover, GridPos to, bool crawl)
    {
        int cost = GridPos.FeetPerCell;
        var tile = ctx.Map.TileOrVoid(to);
        if (tile.IsDifficult) cost += GridPos.FeetPerCell;
        // Another creature's space is Difficult Terrain unless it is an ally's (SRD 5.2.1 p.14).
        var other = ctx.CreatureAt(to, mover.Id);
        if (other is not null && Sides.AreEnemies(ctx, mover, other) && !tile.IsDifficult) cost += GridPos.FeetPerCell;
        if (crawl) cost += GridPos.FeetPerCell;
        if (Dragged(ctx, mover) is { } d && !(d.Size == Size.Tiny || (int)mover.Size - (int)d.Size >= 2)) cost += GridPos.FeetPerCell;
        return cost;
    }

    /// <summary>The creature this one is grappling, if any.</summary>
    private static Creature? Dragged(RulesContext ctx, Creature grappler) =>
        Sides.Participants(ctx).FirstOrDefault(c => !c.Dead && c.Effects.Any(e => e.Condition == "grappled" && e.SourceId == grappler.Id && e.EscapeDc is not null));

    private static string? DoMove(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        var rules = ctx.Rules;
        var turn = enc.Turn;
        bool prone = Stats.Has(rules, actor, "prone");
        bool crawl = prone && cmd.Option == "crawl";
        int speed = Stats.Speed(rules, actor);
        int left = MovementLeft(ctx, actor);
        if (cmd.Path.Count == 0 && cmd.Option != "stand") return "The path is empty.";
        if (speed <= 0 || turn.SpeedLocked) return $"{actor.Name}'s Speed is 0.";
        int standCost = 0;
        if (prone && !crawl)
        {
            // Standing up costs half your Speed (SRD 5.2.1 Rules Glossary, Prone).
            standCost = speed / 2;
            if (left < standCost) return "Not enough movement left to stand up.";
        }
        // Validate the whole path before changing anything.
        var pos = actor.Pos;
        int cost = standCost;
        var fearSources = Stats.Conditions(rules, actor).Where(x => x.Def.Rules.CannotApproachSource && x.Effect?.SourceId is not null)
            .Select(x => ctx.Find(x.Effect!.SourceId)).Where(s => s is not null && !s.Dead).ToList();
        for (int i = 0; i < cmd.Path.Count; i++)
        {
            var step = cmd.Path[i];
            if (!pos.IsAdjacentTo(step)) return $"Path step {step} is not adjacent to {pos}.";
            if (!CanEnter(ctx, actor, step)) return $"Cannot move through {step}.";
            foreach (var src in fearSources)
                if (step.DistanceTo(src!.Pos) < pos.DistanceTo(src.Pos) && ctx.Field.HasLineOfSight(pos, src.Pos))
                    return $"{actor.Name} is Frightened and cannot move closer to {src.Name}.";
            cost += StepCost(ctx, actor, step, crawl);
            pos = step;
        }
        if (cost > left) return $"Not enough movement: the path costs {cost} ft, {left} ft left.";
        if (cmd.Path.Count > 0 && ctx.CreatureAt(cmd.Path[^1], actor.Id) is not null) return "Cannot end movement in an occupied space.";

        if (prone && !crawl)
        {
            turn.MovementUsedFt += standCost;
            Lifecycle.RemoveCondition(ctx, actor, "prone", "stood_up");
            ctx.Emit(new GameEvent(RuleEvents.StoodUp, $"{actor.Name} stands up.", actor.Id).With("feet", standCost));
        }
        if (cmd.Path.Count > 0) WalkPath(ctx, enc, actor, cmd.Path, crawl);
        return null;
    }

    /// <summary>Walks a validated path step by step, resolving Opportunity Attacks and readied attacks; pauses if a reaction decision becomes pending.</summary>
    private static void WalkPath(RulesContext ctx, Encounter enc, Creature actor, List<GridPos> path, bool crawl)
    {
        var rules = ctx.Rules;
        var turn = enc.Turn;
        bool ownTurn = turn.ActorId == actor.Id;
        var from = actor.Pos;
        var walked = new List<GridPos>();
        int spent = 0;

        void Flush()
        {
            if (walked.Count == 0) return;
            ctx.Emit(new GameEvent(RuleEvents.Moved, $"{actor.Name} moves {walked.Count * GridPos.FeetPerCell} feet.", actor.Id)
                .With("from", from).With("to", actor.Pos).With("path", walked.ToList()).With("feet", spent).With("mode", "walk"));
            from = actor.Pos;
            walked.Clear();
            spent = 0;
        }

        for (int i = 0; i < path.Count; i++)
        {
            var step = path[i];
            if (actor.Dead || actor.Hp <= 0 || Stats.Speed(rules, actor) <= 0) break;
            if (!actor.Pos.IsAdjacentTo(step) || !CanEnter(ctx, actor, step)) break;
            int cost = StepCost(ctx, actor, step, crawl);
            if (ownTurn && cost > MovementLeft(ctx, actor)) break;

            // Opportunity Attacks: leaving an enemy's reach without Disengage (SRD 5.2.1 Rules Glossary).
            // "Agile"-style traits (Rat, Bat…): the creature never provokes Opportunity Attacks.
            if (!(ownTurn && turn.Disengaged) && !actor.HasFeature("agile") && !actor.HasFeature("flyby"))
            {
                foreach (var foe in Sides.EnemiesOf(ctx, actor).ToList())
                {
                    var fcb = enc.Find(foe.Id);
                    if (fcb is null || fcb.ReactionUsed || foe.Hp <= 0 || !Stats.CanAct(rules, foe)) continue;
                    // A creature being dragged by the mover goes with it: it is not left behind.
                    if (foe.Effects.Any(e => e.Condition == "grappled" && e.SourceId == actor.Id && e.EscapeDc is not null)) continue;
                    int reach = Attacks.MeleeReach(rules, foe);
                    if (foe.Pos.DistanceFeet(actor.Pos) > reach || foe.Pos.DistanceFeet(step) <= reach) continue;
                    if (!Sight.CanSee(ctx, foe, actor)) continue;
                    if (foe.PlayerControlled && !enc.Settings.AutoOpportunityAttacks) continue;
                    var req = Attacks.BestMeleeAttack(ctx, foe, actor);
                    if (req is null) continue;
                    Flush();
                    req.Opportunity = true;
                    fcb.ReactionUsed = true;
                    ctx.Emit(new GameEvent(RuleEvents.ReactionTaken, $"{foe.Name} makes an Opportunity Attack against {actor.Name}.", foe.Id, actor.Id)
                        .With("reaction", "opportunity_attack").With("auto", true));
                    Attacks.ResolveNow(ctx, req);
                    if (enc.Pending is not null)
                    {
                        enc.PendingMove = new PendingMove { ActorId = actor.Id, Remaining = path.Skip(i).ToList() };
                        return;
                    }
                    if (actor.Dead || actor.Hp <= 0 || Stats.Speed(rules, actor) <= 0) break;
                }
                if (actor.Dead || actor.Hp <= 0 || Stats.Speed(rules, actor) <= 0) break;
            }

            var dragged = Dragged(ctx, actor);
            var vacated = actor.Pos;
            actor.Pos = step;
            if (ownTurn) turn.MovementUsedFt += cost;
            spent += cost;
            walked.Add(step);
            if (dragged is not null && ctx.CreatureAt(vacated, dragged.Id) is null)
            {
                var dfrom = dragged.Pos;
                dragged.Pos = vacated;
                ctx.Emit(new GameEvent(RuleEvents.Moved, $"{dragged.Name} is dragged along.", dragged.Id)
                    .With("from", dfrom).With("to", vacated).With("path", new[] { vacated }).With("feet", 0).With("mode", "forced"));
            }

            // Readied attacks: an enemy waiting for someone to come into reach or range.
            foreach (var foe in Sides.EnemiesOf(ctx, actor).ToList())
            {
                var fcb = enc.Find(foe.Id);
                if (fcb?.Readied is not { } ready || fcb.ReactionUsed || !Stats.CanAct(rules, foe)) continue;
                if (ready.TargetId is not null && ready.TargetId != actor.Id) continue;
                var req = ReadiedRequest(ctx, foe, actor, ready);
                if (req is null) continue;
                Flush();
                fcb.ReactionUsed = true;
                fcb.Readied = null;
                req.Readied = true;
                ctx.Emit(new GameEvent(RuleEvents.ReactionTaken, $"{foe.Name} releases a readied attack against {actor.Name}.", foe.Id, actor.Id)
                    .With("reaction", "readied_attack").With("auto", true));
                Attacks.ResolveNow(ctx, req);
                if (enc.Pending is not null)
                {
                    enc.PendingMove = new PendingMove { ActorId = actor.Id, Remaining = path.Skip(i + 1).ToList() };
                    Flush();
                    return;
                }
            }
        }
        Flush();
    }

    /// <summary>The attack a readied creature would make against <paramref name="target"/> right now, or null if it is not in reach/range.</summary>
    private static AttackRequest? ReadiedRequest(RulesContext ctx, Creature foe, Creature target, ReadiedAction ready)
    {
        int feet = foe.Pos.DistanceFeet(target.Pos);
        if (ready.ActionId is not null)
        {
            var a = foe.Actions.FirstOrDefault(x => x.Id == ready.ActionId && x.Kind == MonsterActionKind.Attack);
            if (a?.Attack is null) return null;
            bool melee = a.Attack.Kind is Effects.AttackKind.MeleeWeapon or Effects.AttackKind.MeleeSpell;
            if (melee ? feet > a.Attack.ReachFt : feet > a.Attack.RangeFt || !ctx.Field.HasLineOfSight(foe.Pos, target.Pos)) return null;
            return new AttackRequest { AttackerId = foe.Id, TargetId = target.Id, Source = AttackSource.Monster, ActionId = a.Id };
        }
        if (ready.WeaponId is not null && ctx.Rules.Weapons.TryGetValue(ready.WeaponId, out var w))
        {
            if (w.Ranged)
            {
                if (w.Range is null || feet > w.Range.Normal || !ctx.Field.HasLineOfSight(foe.Pos, target.Pos)) return null;
                if (w.Ammunition is not null && foe.ItemCount(w.Ammunition) <= 0) return null;
            }
            else if (feet > (w.Has("reach") ? 10 : 5)) return null;
            return new AttackRequest { AttackerId = foe.Id, TargetId = target.Id, Source = AttackSource.Weapon, WeaponId = w.Id };
        }
        return feet <= 5 ? new AttackRequest { AttackerId = foe.Id, TargetId = target.Id, Source = AttackSource.Unarmed } : null;
    }

    private static string? DoFlee(RulesContext ctx, Encounter enc, Creature actor)
    {
        if (!CanFlee(ctx, actor)) return "Cannot leave the fight from here: reach a map edge or exit, or get out of the enemies' sight (60+ ft).";
        enc.Find(actor.Id)!.Fled = true;
        ctx.Emit(new GameEvent(RuleEvents.CreatureLeftCombat, $"{actor.Name} flees.", actor.Id).With("how", "fled"));
        return null;
    }

    /// <summary>A creature can leave the fight from a map edge or exit cell, or when no enemy that is up has line of sight to it within 60 feet.</summary>
    public static bool CanFlee(RulesContext ctx, Creature actor)
    {
        var p = actor.Pos;
        if (p.X == 0 || p.Y == 0 || p.X == ctx.Map.Width - 1 || p.Y == ctx.Map.Height - 1) return true;
        if (ctx.Map.Exits.Any(e => e.Cells.Contains(p))) return true;
        return !Sides.EnemiesOf(ctx, actor).Any(f => f.Hp > 0 && f.Pos.DistanceFeet(p) <= 60 && ctx.Field.HasLineOfSight(f.Pos, p));
    }

    /// <summary>
    /// Hidden creatures are found as soon as an enemy has an unobstructed view of them (line of sight, less than
    /// three-quarters cover, and enough light or Darkvision). Project policy for "an enemy finds you" (SRD 5.2.1 Hide).
    /// </summary>
    public static void RecheckHidden(RulesContext ctx)
    {
        foreach (var c in Sides.Participants(ctx).ToList())
        {
            var hidden = c.Effects.FirstOrDefault(e => e.Key == "hidden");
            if (hidden is null) continue;
            if (!CanStayHidden(ctx, c, out _)) Lifecycle.Remove(ctx, c, hidden, "seen");
        }
    }

    /// <summary>True when no enemy has a clear view of the creature (the precondition for hiding and for staying hidden).</summary>
    public static bool CanStayHidden(RulesContext ctx, Creature c, out string? seenBy)
    {
        seenBy = null;
        bool heavilyObscured = (ctx.Map.TileOrVoid(c.Pos).Flags & TileFlags.HeavilyObscured) != 0;
        string light = Sight.LightAt(ctx, c.Pos);
        foreach (var foe in Sides.EnemiesOf(ctx, c))
        {
            if (foe.Hp <= 0 || Stats.HasFlag(ctx.Rules, foe, r => r.CannotSee)) continue;
            int feet = foe.Pos.DistanceFeet(c.Pos);
            if (foe.Senses.TryGetValue("blindsight", out int bs) && feet <= bs) { seenBy = foe.Name; return false; }
            if (heavilyObscured) continue;
            if (light == "dark" && Stats.Darkvision(ctx.Rules, foe) < feet) continue;
            if (!ctx.Field.HasLineOfSight(foe.Pos, c.Pos)) continue;
            var cover = ctx.Field.CoverBetween(foe.Pos, c.Pos);
            if (cover >= CoverLevel.ThreeQuarters) continue;
            // Naturally Stealthy (Halfling): a creature at least one size larger in the way is enough.
            if (c.HasFeature("naturally_stealthy")
                && GridBattlefield.Between(foe.Pos, c.Pos).Select(p => ctx.CreatureAt(p)).Any(o => o is not null && o.Id != foe.Id && o.Size > c.Size))
                continue;
            seenBy = foe.Name;
            return false;
        }
        return true;
    }
}
