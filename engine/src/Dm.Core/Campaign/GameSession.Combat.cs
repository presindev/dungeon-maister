using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Ai;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;

namespace Dm.Core.Campaign;

public sealed partial class GameSession
{
    /// <summary>The id of the creature the player must command now (the active one, or whoever must answer a reaction), or null.</summary>
    public string? ActorToCommand()
    {
        if (Ctx.Encounter is not { Over: false } enc) return null;
        string? id = enc.Pending?.DeciderId ?? enc.ActiveId;
        return id is not null && (Ctx.Find(id)?.PlayerControlled ?? false) ? id : null;
    }

    /// <summary>What the creature may do right now in combat (empty outside combat or when it is not its turn).</summary>
    public List<LegalAction> GetLegalActions(string? actorId = null)
    {
        if (Ctx.Encounter is not { Over: false } enc) return new List<LegalAction>();
        actorId ??= enc.ActiveId;
        if (actorId is null || Ctx.Find(actorId) is null) return new List<LegalAction>();
        // Never list a target the party cannot see, unless it is at arm's length and not hiding: what gores you in the dark can be struck at,
        // with the disadvantage the rules give. A hero stood seven rounds beside a boar in an unlit room with nothing to do but end her turn.
        var legal = CombatEngine.GetLegalActions(Ctx, actorId);
        var me = Ctx.Find(actorId)!;
        foreach (var a in legal)
            a.TargetIds.RemoveAll(id => Ctx.Find(id) is { } t && !IsPartyMember(t.Id) && !PartySees(t)
                && !(t.Pos.DistanceFeet(me.Pos) <= 10 && !Stats.ConditionIds(Packs.Rules, t).Contains("hidden")));
        return legal;
    }

    /// <summary>
    /// Executes one combat command for a player-controlled creature. The rules engine validates it; a refused
    /// command changes nothing. Afterwards any AI-controlled turns run until the player must act again.
    /// </summary>
    public CommandOutcome ExecuteCombat(CombatCommand command) => Run(_ =>
    {
        if (Ctx.Encounter is not { Over: false } enc) return "There is no fight.";
        var actor = Ctx.Find(command.ActorId);
        if (actor is null) return $"Unknown creature '{command.ActorId}'.";
        if (!actor.PlayerControlled) return $"{actor.Name} is not yours to command.";
        if (command.Type == CommandType.Improvised) return "Improvised actions go through the Dungeon Master: describe what you do.";
        var r = CombatEngine.Execute(Ctx, command);
        if (!r.Ok) return r.Error ?? "That is not possible.";
        InvalidateGrid();
        TouchVisibility();
        UpdatePerception();
        AdvanceCombat();
        return null;
    });

    /// <summary>Ends the active creature's turn, then lets everyone the player does not command take theirs.</summary>
    public CommandOutcome EndTurn() => Run(_ =>
    {
        if (Ctx.Encounter is not { Over: false } enc) return "There is no fight.";
        if (enc.Pending is not null) return "A reaction is waiting for an answer.";
        var actor = Ctx.Find(enc.ActiveId);
        if (actor is null || !actor.PlayerControlled) return "It is not your turn.";
        var r = CombatEngine.Execute(Ctx, CombatCommand.EndTurn(actor.Id));
        if (!r.Ok) return r.Error;
        AdvanceCombat();
        return null;
    });

    /// <summary>Answers a pending reaction prompt (Shield, Uncanny Dodge…): an option id from the prompt, or null to decline.</summary>
    public CommandOutcome AnswerReaction(string? option) => Run(_ =>
    {
        if (Ctx.Encounter is not { Over: false, Pending: { } pending } enc) return "No reaction is pending.";
        if (!(Ctx.Find(pending.DeciderId)?.PlayerControlled ?? false)) return "That reaction is not yours to decide.";
        if (option is not null && option != "decline" && !pending.Options.Contains(option)) return $"'{option}' is not one of: {string.Join(", ", pending.Options)}.";
        var r = CombatEngine.Execute(Ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = pending.DeciderId, Option = option ?? "decline" });
        if (!r.Ok) return r.Error;
        TouchVisibility();
        AdvanceCombat();
        return null;
    });

    /// <summary>Convenience: accept the first offered reaction, or decline.</summary>
    public CommandOutcome AnswerReaction(bool accept) =>
        AnswerReaction(accept ? Ctx.Encounter?.Pending?.Options.FirstOrDefault(o => o != "decline") : "decline");

    /// <summary>
    /// People who take no part in a fight, and those lying senseless in it, do not hold a doorway against it. When they alone stand between whose turn it is and
    /// everybody they could strike, those on the shortest way get out of it, to the nearest free floor beside.
    /// </summary>
    private void LetThemAtEachOther(Encounter enc, Creature active)
    {
        if (active.IsDown || enc.Find(active.Id) is null) return;
        var idle = Ctx.Present().Where(c => !c.Dead && c.Id != active.Id && (enc.Find(c.Id) is null || c.IsDown)).ToList();
        if (idle.Count == 0) return;
        var foes = enc.Combatants.Select(cb => Ctx.Find(cb.CreatureId)).OfType<Creature>().Where(c => !c.IsDown && Sides.InFight(Ctx, c) && Sides.AreEnemies(Ctx, active, c)).ToList();
        if (foes.Count == 0) return;

        GridPos? Beside(Pathfinder.Field way) => way.Cost.Where(k => Ctx.CreatureAt(k.Key, active.Id) is null && foes.Any(f => f.Pos.DistanceFeet(k.Key) <= GridPos.FeetPerCell && Ctx.Field.HasLineOfSight(k.Key, f.Pos)))
            .OrderBy(k => k.Value).ThenBy(k => k.Key.Y).ThenBy(k => k.Key.X).Select(k => (GridPos?)k.Key).FirstOrDefault();

        if (Beside(Pathfinder.Flood(Ctx, active, 100000)) is not null) return;
        // The same floor without them: is it they who are in the way?
        T Without<T>(List<Creature> gone, Func<T> look)
        {
            var places = gone.Select(c => c.LocationId).ToList();
            foreach (var c in gone) c.LocationId = "elsewhere";
            try { return look(); }
            finally { for (int i = 0; i < gone.Count; i++) gone[i].LocationId = places[i]; }
        }
        var route = Without(idle, () =>
        {
            var open = Pathfinder.Flood(Ctx, active, 100000);
            return Beside(open) is { } goal ? open.PathTo(goal) : null;
        });
        if (route is null) return;
        var way = route.ToHashSet();
        foreach (var c in idle.Where(c => way.Contains(c.Pos)))
        {
            var from = c.Pos;
            GridPos? Spot(Pathfinder.Field floor) => floor.Cost.Where(k => !way.Contains(k.Key) && Ctx.CreatureAt(k.Key, c.Id) is null && !State.Map.ObjectsAt(k.Key).Any(o => o.Kind == "door"))
                .OrderBy(k => k.Value).ThenBy(k => k.Key.Y).ThenBy(k => k.Key.X).Select(k => (GridPos?)k.Key).FirstOrDefault();
            // By themselves where they can go; else past whoever is fighting there, pushed or dragged.
            var others = Ctx.Present().Where(o => o.Id != c.Id).ToList();
            if ((Spot(Pathfinder.Flood(Ctx, c, 100000)) ?? Spot(Without(others, () => Pathfinder.Flood(Ctx, c, 100000)))) is not { } to) continue;
            c.Pos = to;
            Ctx.Emit(new GameEvent(RuleEvents.Moved, c.IsDown ? $"{c.Name} is dragged out of the way." : $"{c.Name} scrambles out of the way.", c.Id).With("from", from).With("to", to).With("path", new List<GridPos> { to }));
        }
        InvalidateGrid();
    }

    /// <summary>
    /// Runs the tactical AI for every creature the player does not command until a player-controlled creature must
    /// act or answer a reaction, or the fight ends. Deterministic; bounded.
    /// </summary>
    internal void AdvanceCombat()
    {
        int guard = 0;
        while (Ctx.Encounter is { Over: false } enc && guard++ < 400)
        {
            if (enc.Pending is { } pending)
            {
                var decider = Ctx.Find(pending.DeciderId);
                if (decider is not null && decider.PlayerControlled) break;
                // An AI creature's reaction prompt: take the first option.
                var rr = CombatEngine.Execute(Ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = pending.DeciderId, Option = pending.Options.FirstOrDefault() ?? "decline" });
                if (!rr.Ok) CombatEngine.Execute(Ctx, new CombatCommand { Type = CommandType.Reaction, ActorId = pending.DeciderId, Option = "decline" });
                continue;
            }
            string? activeId = enc.ActiveId;
            var active = Ctx.Find(activeId);
            if (active is null) break;
            LetThemAtEachOther(enc, active);
            if (active.PlayerControlled)
            {
                // A player-controlled creature that cannot act (dying, stunned) has its turn passed for it.
                if (Stats.CanAct(Packs.Rules, active)) break;
                var pass = CombatEngine.Execute(Ctx, CombatCommand.EndTurn(active.Id));
                if (!pass.Ok) break;
                continue;
            }
            long before = enc.TurnCounter;
            TacticalAi.TakeTurn(Ctx, active.Id);
            InvalidateGrid();
            if (Ctx.Encounter is { Over: false } still && still.TurnCounter == before && still.Pending is null && still.ActiveId == activeId)
            {
                // The AI did not end its turn (should not happen); end it so the fight cannot stall.
                var end = CombatEngine.Execute(Ctx, CombatCommand.EndTurn(active.Id));
                if (!end.Ok) break;
            }
        }
        TouchVisibility();
        UpdatePerception();
        QueueCombatFlavour();
    }

    /// <summary>Looks at fresh events for a meaningful beat (first blood, a kill, a bloodied leader) worth one DM flavour line.</summary>
    private void QueueCombatFlavour()
    {
        if (!Options.CombatFlavour || Ctx.Encounter is not { Over: false }) return;
        string? beat = null;
        var ids = new List<string>();
        foreach (var e in Ctx.Events)
        {
            if (e.Type == RuleEvents.CreatureDied && !State.FlavourGiven.Contains("kill")) { beat = "kill"; ids.Add(e.TargetId ?? e.ActorId ?? ""); }
            else if (e.Type == RuleEvents.CreatureDowned && e.TargetId is { } t && IsPartyMember(t) && !State.FlavourGiven.Contains("ally_down")) { beat ??= "ally_down"; ids.Add(t); }
            else if (e.Type == RuleEvents.DamageApplied && !State.FlavourGiven.Contains("first_blood") && e.Get<int>("amount") > 0) { beat ??= "first_blood"; ids.Add(e.TargetId ?? ""); }
        }
        if (beat is null) return;
        State.FlavourGiven.Add(beat);
        if (State.PendingBeats.Any(b => b.Kind == "combat_flavour")) return;
        State.PendingBeats.Add(new BeatTrigger { Kind = "combat_flavour", Detail = beat, EntityIds = ids.Where(i => i.Length > 0).Distinct().ToList(), Facts = CombatFacts(), Revision = State.Revision });
    }

    /// <summary>The blows of this command as the engine resolved them, last ones first to be kept.</summary>
    private List<string> CombatFacts() => Ctx.Events
        .Where(e => e.Type is RuleEvents.AttackRolled or RuleEvents.DamageApplied or RuleEvents.CreatureDowned or RuleEvents.CreatureDied || e.Type == RuleEvents.MasteryApplied && e.Get<string>("mastery") == "graze")
        .Select(e => e.Type == RuleEvents.MasteryApplied ? "That blow was no clean hit, but it did touch: it grazed and hurt. It did not miss altogether." : e.Text).TakeLast(8).ToList();
}
