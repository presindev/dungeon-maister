using Dm.Core.Campaign;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;
using Dm.Core.Common;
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
        var arms = ArmsOf(actor);
        var others = here.Where(c => c.Attitude != Rules.Attitude.Hostile).Select(c => c.Name).Concat(State.Party.Where(p => p.Id != actorId).Select(p => p.Name));
        string? last = CombatOrder.LastNamed(Story.Transcript.Items.Where(u => u.Kind == "player").TakeLast(12).Reverse().Select(u => u.Text), foes);
        if ((CombatOrder.Read(text, foes, arms, others, last) ?? OtherOrder(text, actor, foes, others, last)) is not { } order) return false;

        string? refused = null, short_ = null;
        if (order.Kind == "end") refused = Do(CombatCommand.EndTurn(actorId));
        else if (order.Kind == "dodge") refused = Do(CombatCommand.Simple(CommandType.Dodge, actorId));
        else if (order.Kind == "dash") refused = Do(CombatCommand.Simple(CommandType.Dash, actorId));
        else if (order.Kind == "disengage") refused = Do(CombatCommand.Simple(CommandType.Disengage, actorId));
        else if (order.Kind == "potion")
            refused = CombatEngine.GetLegalActions(_g.Ctx, actorId).FirstOrDefault(a => a.Type == CommandType.Utilize && a.ItemId == order.ItemId) is { } sip
                ? Do(sip.ToCommand(actorId, actorId)) : _g.Lang == "es" ? "Ahora mismo no puedes bebértela." : "You cannot drink it right now.";
        else if (order.Kind == "move") refused = WalkTo(_g.Ctx.Find(order.TargetId!)!, 5, false);
        else if (order.Kind == "spell") refused = CastTyped(order);
        else
        {
            refused = StrikeOrder(actor, order, out short_);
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

        string? WalkTo(Creature target, int reach, bool sight) => WalkUpTo(actor, target, reach, sight);

        bool MyTurn() => _g.Ctx.Encounter is { Over: false, Pending: null } now && now.ActiveId == actorId && !actor.IsDown;

        string? CastTyped(CombatOrder order)
        {
            var sp = Packs.Rules.Spells[order.SpellId!];
            bool es = _g.Lang == "es";
            // Out of slots or out of actions: said before a step is taken.
            if (!CombatEngine.GetLegalActions(_g.Ctx, actorId).Any(a => a.Type == CommandType.Magic && a.SpellId == sp.Id) && !Spellcasting.CanCastNow(_g.Ctx, actor, sp.Id, out var why))
                return why ?? (es ? "No puedes lanzarlo ahora." : "You cannot cast that now.");
            var targets = order.TargetIds.ToList();
            GridPos? point = null;
            if (order.TargetId is { } aim && _g.Ctx.Find(aim) is { } target)
            {
                bool fromSelf = sp.Targeting.Kind == "area" && sp.Targeting.Area?.Origin == "self";
                int range = fromSelf ? Math.Max(5, sp.Targeting.Area!.SizeFt) : sp.Touch ? 5 : sp.RangeFt;
                bool Within() => actor.Pos.DistanceFeet(target.Pos) <= range && _g.Ctx.Field.HasLineOfSight(actor.Pos, target.Pos);
                if (!Within() && WalkTo(target, range, true) is { } stopped) return stopped;
                if (!MyTurn()) return null;
                if (!Within()) return es ? $"{target.Name} queda fuera del alcance de ese conjuro este turno." : $"{target.Name} is out of that spell's range this turn.";
                if (sp.Targeting.Kind is "area" or "point")
                {
                    point = target.Pos;
                    targets.Clear();
                    if (sp.Targeting.Area is { } area && sp.Targeting.Kind == "area")
                    {
                        var caught = Areas.CreaturesIn(_g.Ctx, Areas.Cells(_g.Ctx, area, fromSelf ? actor.Pos : target.Pos, fromSelf ? target.Pos : null)).Where(c => !c.Dead).ToList();
                        if (sp.Targeting.ChooseCreatures) targets = caught.Where(c => Sides.AreEnemies(_g.Ctx, actor, c)).Select(c => c.Id).ToList();
                        // Nobody burns a friend by a slip of the pen: placed by hand, it goes where it is put.
                        else if (caught.FirstOrDefault(c => !Sides.AreEnemies(_g.Ctx, actor, c) && !(c.Id == actorId && fromSelf && !sp.Targeting.IncludeSelf)) is { } friend)
                            return friend.Id == actorId
                                ? es ? "Ahí te alcanzaría también a ti. Colócalo a mano si es lo que quieres." : "Cast there it would catch you as well. Place it by hand if that is what you want."
                                : es ? $"Ahí alcanzaría también a {friend.Name}. Colócalo a mano si es lo que quieres." : $"Cast there it would catch {friend.Name} as well. Place it by hand if that is what you want.";
                    }
                }
            }
            else if (targets.Count > 0 && targets[0] != actorId && _g.Ctx.Find(targets[0]) is { } friend)
            {
                int range = sp.Touch ? 5 : sp.RangeFt;
                if (actor.Pos.DistanceFeet(friend.Pos) > range && WalkTo(friend, range, true) is { } stopped) return stopped;
                if (!MyTurn()) return null;
            }
            return Do(CombatCommand.Cast(actorId, sp.Id, targets, point, order.Slot));
        }

        string? Do(CombatCommand command) => RunCommand(command);
    }

    private string? RunCommand(CombatCommand command)
    {
        var r = CombatEngine.Execute(_g.Ctx, command);
        if (!r.Ok) return r.Error ?? "That is not possible.";
        _g.InvalidateGrid();
        _g.TouchVisibility();
        _g.UpdatePerception();
        _g.AdvanceCombat();
        return null;
    }

    private string? WalkUpTo(Creature actor, Creature target, int reach, bool sight)
    {
        var path = WorldPathfinder.FindPathWithin(_g.Grid, actor.Pos, target.Pos, reach, new PathOptions { Occupied = p => _g.Occupied(p, actor.Id) }, requireLineOfSight: sight);
        var walk = path.Found ? path.TrimToBudget(CombatEngine.MovementLeft(_g.Ctx, actor)) : null;
        return walk is { Cells.Count: > 0 } ? RunCommand(CombatCommand.Move(actor.Id, walk.Cells)) : null;
    }

    /// <summary>Walks up if it must and strikes. Returns why not, if the rules refuse; <paramref name="short_"/> when the target stays out of reach.</summary>
    private string? StrikeOrder(Creature actor, CombatOrder order, out string? short_)
    {
        short_ = null;
        string actorId = actor.Id;
        string? refused = null;
        var enc = _g.Ctx.Encounter!;
        var target = _g.Ctx.Find(order.TargetId!)!;
        var weapon = order.WeaponId is null ? null : Packs.Rules.Weapons[order.WeaponId];
        bool open = enc.Turn.AttacksLeft > 0 || !enc.Turn.ActionUsed;
        int reach = weapon is null ? 5 : weapon.Ranged ? weapon.Range?.Long ?? 5 : weapon.Has("reach") ? 10 : 5;
        bool Near() => actor.Pos.DistanceFeet(target.Pos) <= reach && _g.Ctx.Field.HasLineOfSight(actor.Pos, target.Pos);
        if (open && !Near()) refused = WalkUpTo(actor, target, reach, true);
        // The way there may have ended the turn's business: a reaction to answer, a fall, the end of the fight.
        if (refused is null && _g.Ctx.Encounter is { Over: false, Pending: null } still && still.ActiveId == actorId && !actor.IsDown)
        {
            bool thrown = weapon is { Ranged: false } && weapon.Has("thrown") && actor.Pos.DistanceFeet(target.Pos) <= (weapon.Range?.Long ?? 0);
            if (Near() || thrown || !open)
                refused = RunCommand(new CombatCommand { Type = CommandType.Attack, ActorId = actorId, TargetId = target.Id, WeaponId = order.WeaponId, Option = order.WeaponId is null ? order.Option : null, KnockOut = order.KnockOut });
            else short_ = _g.Lang == "es" ? $"{target.Name} queda fuera de tu alcance este turno." : $"{target.Name} is out of your reach this turn.";
        }
        return refused;
    }

    /// <summary>
    /// The player said the blow and meant it, and that began the fight: when nobody was quicker, it is struck now, with the weapon they named,
    /// instead of leaving them to say it a second time. When somebody was quicker the moment has changed, and the choice is theirs again.
    /// </summary>
    private void StrikeAsDeclared(params string?[] saidNewestFirst)
    {
        if (_g.Ctx.Encounter is not { Over: false, Pending: null, Round: 1 } enc || enc.ActiveId != State.PlayerId || enc.Turn.ActionUsed || enc.Combatants.FirstOrDefault()?.CreatureId != State.PlayerId
            || _g.Ctx.Find(State.PlayerId) is not { IsDown: false } actor) return;
        var foes = _g.PresentOthers().Where(c => !c.Dead && !c.IsDown && c.Attitude == Rules.Attitude.Hostile && _g.PartySees(c) && enc.Find(c.Id) is not null)
            .Select(c => new CombatOrder.Foe(c.Id, c.Name, actor.Pos.DistanceFeet(c.Pos))).ToList();
        if (CombatOrder.Declared(saidNewestFirst, foes, ArmsOf(actor)) is { } order) StrikeOrder(actor, order, out _);
    }

    private List<CombatOrder.Arm> ArmsOf(Creature actor) => actor.Inventory.Where(i => Packs.Rules.Weapons.ContainsKey(i.ItemId)).Select(i => Packs.Rules.Weapons[i.ItemId])
        .Select(w => new CombatOrder.Arm(w.Id, w.Name, w.Ranged, actor.Equipped.MainHand == w.Id)).ToList();

    /// <summary>Spells, potions and moves in the words; the names are read in both languages.</summary>
    private CombatOrder? OtherOrder(string text, Creature actor, List<CombatOrder.Foe> foes, IEnumerable<string> others, string? last)
    {
        IReadOnlyList<string> Names(string kind, string id, string name) =>
            Packs.SpanishNames.TryGetValue(kind, out var es) && es.TryGetValue(id, out var local) ? new[] { name, local } : new[] { name };
        string Aim(SpellDef s) => s.Targeting.Kind switch
        {
            "creature" => s.Targeting.Filter == "ally" || s.Targeting.Filter != "enemy" && s.Role is "heal" or "buff" or "defense" ? "friend" : "foe",
            var k => k,
        };
        var spells = Stats.CastableSpells(actor).Where(Packs.Rules.Spells.ContainsKey).Select(id => Packs.Rules.Spells[id])
            .Where(s => s.CastingTime is "action" or "bonus" && s.Targeting.Kind is "creature" or "area" or "point" or "self" && s.Targeting.Filter != "dead")
            .Select(s => new CombatOrder.Spell(s.Id, Names("spells", s.Id, s.Name), Aim(s), Spellcasting.MaxTargets(s, s.Level, actor.Level), s.Targeting.AllowRepeat)).ToList();
        var potions = actor.Inventory.Where(i => i.Qty > 0 && Packs.Rules.Gear.TryGetValue(i.ItemId, out var g) && g.Kind == "potion")
            .Select(i => new CombatOrder.Potion(i.ItemId, Names("gear", i.ItemId, Packs.Rules.Gear[i.ItemId].Name))).ToList();
        var friends = State.Party.Where(p => !p.Dead).Select(p => new CombatOrder.Friend(p.Id, p.Name, p.Id == actor.Id)).ToList();
        return CombatOrder.ReadOther(text, foes, friends, spells, potions, others.Where(n => friends.All(f => f.Name != n)), last);
    }
}
