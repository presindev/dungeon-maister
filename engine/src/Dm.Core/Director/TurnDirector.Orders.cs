using Dm.Core.Campaign;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.World.Spatial;
using WorldPathfinder = Dm.Core.World.Spatial.Pathfinder;

namespace Dm.Core.Director;

public sealed partial class TurnDirector
{
    /// <summary>
    /// Plain fighting words are carried out by the rules engine, as the buttons would: it walks up if it must, rolls, and the enemies
    /// take their turns when this one ends. No model is asked. Returns false when the words are not such an order.
    /// </summary>
    private bool TryCombatOrder(TurnInput input, string text, string sha, Action<TurnUpdate> emit, TurnTrace trace)
    {
        if (_g.Ctx.Encounter is not { Over: false, Pending: null } enc || _g.ActorToCommand() is not { } actorId || _g.Ctx.Find(actorId) is not { } actor) return false;
        var here = _g.PresentOthers().Where(c => !c.Dead && _g.PartySees(c)).ToList();
        var foes = here.Where(c => c.Attitude == Rules.Attitude.Hostile && !c.IsDown).Select(c => new CombatOrder.Foe(c.Id, c.Name, actor.Pos.DistanceFeet(c.Pos))).ToList();
        var arms = actor.Inventory.Where(i => Packs.Rules.Weapons.ContainsKey(i.ItemId)).Select(i => Packs.Rules.Weapons[i.ItemId])
            .Select(w => new CombatOrder.Arm(w.Id, w.Name, w.Ranged, actor.Equipped.MainHand == w.Id)).ToList();
        var others = here.Where(c => c.Attitude != Rules.Attitude.Hostile).Select(c => c.Name).Concat(State.Party.Where(p => p.Id != actorId).Select(p => p.Name));
        string? last = CombatOrder.LastNamed(Story.Transcript.Items.Where(u => u.Kind == "player").TakeLast(12).Reverse().Select(u => u.Text), foes);
        if (CombatOrder.Read(text, foes, arms, others, last) is not { } order) return false;

        string? refused = null, short_ = null;
        if (order.Kind == "end") refused = Do(CombatCommand.EndTurn(actorId));
        else if (order.Kind == "dodge") refused = Do(CombatCommand.Simple(CommandType.Dodge, actorId));
        else
        {
            var target = _g.Ctx.Find(order.TargetId!)!;
            var weapon = order.WeaponId is null ? null : Packs.Rules.Weapons[order.WeaponId];
            bool open = enc.Turn.AttacksLeft > 0 || !enc.Turn.ActionUsed;
            int reach = weapon is null ? 5 : weapon.Ranged ? weapon.Range?.Long ?? 5 : weapon.Has("reach") ? 10 : 5;
            bool Near() => actor.Pos.DistanceFeet(target.Pos) <= reach && _g.Ctx.Field.HasLineOfSight(actor.Pos, target.Pos);
            if (open && !Near())
            {
                var path = WorldPathfinder.FindPathWithin(_g.Grid, actor.Pos, target.Pos, reach, new PathOptions { Occupied = p => _g.Occupied(p, actorId) }, requireLineOfSight: true);
                var walk = path.Found ? path.TrimToBudget(CombatEngine.MovementLeft(_g.Ctx, actor)) : null;
                if (walk is { Cells.Count: > 0 }) refused = Do(CombatCommand.Move(actorId, walk.Cells));
            }
            // The way there may have ended the turn's business: a reaction to answer, a fall, the end of the fight.
            if (refused is null && _g.Ctx.Encounter is { Over: false, Pending: null } still && still.ActiveId == actorId && !actor.IsDown)
            {
                bool thrown = weapon is { Ranged: false } && weapon.Has("thrown") && actor.Pos.DistanceFeet(target.Pos) <= (weapon.Range?.Long ?? 0);
                if (Near() || thrown || !open)
                    refused = Do(new CombatCommand { Type = CommandType.Attack, ActorId = actorId, TargetId = target.Id, WeaponId = order.WeaponId, Option = order.WeaponId is null ? order.Option : null, KnockOut = order.KnockOut });
                else short_ = _g.Lang == "es" ? $"{target.Name} queda fuera de tu alcance este turno." : $"{target.Name} is out of your reach this turn.";
            }
        }

        trace.Path = "order";
        RecordPlayer(text, null);
        var result = new TurnResult { RequestId = input.RequestId ?? "", Ok = true, Task = "combat_order", Resolution = refused is null ? "auto_success" : "impossible" };
        if ((refused ?? short_) is { } why)
        {
            result.Narration.Add(why);
            emit(TurnUpdate.Of(TurnUpdateKind.Narration, why));
        }
        Commit(result, sha, emit, trace, null, null, "order");
        return true;

        string? Do(CombatCommand command)
        {
            var r = CombatEngine.Execute(_g.Ctx, command);
            if (!r.Ok) return r.Error ?? "That is not possible.";
            _g.InvalidateGrid();
            _g.TouchVisibility();
            _g.UpdatePerception();
            _g.AdvanceCombat();
            return null;
        }
    }
}
