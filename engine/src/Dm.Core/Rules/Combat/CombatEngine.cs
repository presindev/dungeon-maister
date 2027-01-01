using Dm.Core.Common;
using Dm.Core.Rules.Data;
using Dm.Core.Rules.Effects;

namespace Dm.Core.Rules.Combat;

/// <summary>
/// The turn-based combat engine (SRD 5.2.1 pp.13–18). Drive it with <see cref="StartEncounter"/>, then alternate
/// <see cref="GetLegalActions"/> / <see cref="Execute"/> for the creature in <see cref="Encounter.ActiveId"/> until
/// <see cref="Encounter.Over"/>. All state lives in the <see cref="RulesContext"/> (creatures + encounter), so a save
/// taken between any two commands resumes exactly.
/// </summary>
public static partial class CombatEngine
{
    /// <summary>
    /// Rolls Initiative (a Dexterity check; surprised creatures and Incapacitated ones have Disadvantage, Invisible ones
    /// Advantage), orders the combatants (ties: higher Dexterity, then id) and begins the first turn.
    /// </summary>
    public static Encounter StartEncounter(RulesContext ctx, IEnumerable<string> participantIds, IEnumerable<string>? surprisedIds = null,
        EncounterSettings? settings = null, string? encounterId = null)
    {
        var rules = ctx.Rules;
        var surprised = new HashSet<string>(surprisedIds ?? Enumerable.Empty<string>());
        var enc = new Encounter { Id = encounterId ?? $"enc_{ctx.WorldMinutes}_{ctx.NextSeq}", Settings = settings ?? new EncounterSettings() };
        foreach (var id in participantIds.Distinct().OrderBy(x => x, StringComparer.Ordinal))
        {
            var c = ctx.Get(id);
            if (c.Dead) continue;
            var t = new D20Test { Kind = "initiative", Label = "Initiative", Ability = Ability.Dex };
            t.AddMod("initiative", c.InitiativeBonusOverride ?? c.Mod(Ability.Dex));
            t.Collect(rules, c, ModStat.Initiative, new RollInfo { Ability = Ability.Dex });
            if (surprised.Contains(id)) t.Dis.Add("surprised");
            foreach (var (def, _) in Stats.Conditions(rules, c))
            {
                if (def.Rules.InitiativeDisadvantage) t.Dis.Add(def.Name);
                if (def.Rules.InitiativeAdvantage) t.Adv.Add(def.Name);
            }
            var r = Checks.Resolve(ctx, c, t);
            enc.Combatants.Add(new Combatant
            {
                CreatureId = id, Initiative = r.Total, Dex = c.Abilities.Dex, Side = Sides.Of(c), Surprised = surprised.Contains(id),
            });
            var ev = new GameEvent(RuleEvents.InitiativeRolled, $"{c.Name} rolls initiative: {r.Total}.", c.Id) { Data = r.ToJson() };
            ev.With("surprised", surprised.Contains(id));
            ctx.Emit(ev);
        }
        enc.Combatants = enc.Combatants
            .OrderByDescending(c => c.Initiative).ThenByDescending(c => c.Dex).ThenBy(c => c.CreatureId, StringComparer.Ordinal).ToList();
        ctx.Encounter = enc;
        ctx.Emit(new GameEvent(RuleEvents.CombatStarted, "Combat begins.")
            .With("encounter_id", enc.Id)
            .With("order", enc.Combatants.Select(c => new { id = c.CreatureId, initiative = c.Initiative, side = c.Side }).ToList()));
        foreach (var cb in enc.Combatants) MartialArts.Metabolism(ctx, ctx.Get(cb.CreatureId));
        ctx.Emit(new GameEvent(RuleEvents.RoundStarted, "Round 1.").With("round", 1));
        enc.ActiveIndex = 0;
        StartTurns(ctx);
        return enc;
    }

    /// <summary>Adds a creature to a running encounter (reinforcements); it rolls initiative and is inserted into the order.</summary>
    public static void Join(RulesContext ctx, string creatureId, bool surprised = false)
    {
        var enc = ctx.Encounter ?? throw new InvalidOperationException("No encounter.");
        if (enc.Find(creatureId) is not null) return;
        var c = ctx.Get(creatureId);
        var t = new D20Test { Kind = "initiative", Label = "Initiative", Ability = Ability.Dex };
        t.AddMod("initiative", c.InitiativeBonusOverride ?? c.Mod(Ability.Dex));
        t.Collect(ctx.Rules, c, ModStat.Initiative, new RollInfo { Ability = Ability.Dex });
        if (surprised) t.Dis.Add("surprised");
        var r = Checks.Resolve(ctx, c, t);
        var activeId = enc.ActiveId;
        enc.Combatants.Add(new Combatant { CreatureId = creatureId, Initiative = r.Total, Dex = c.Abilities.Dex, Side = Sides.Of(c), Surprised = surprised });
        enc.Combatants = enc.Combatants
            .OrderByDescending(x => x.Initiative).ThenByDescending(x => x.Dex).ThenBy(x => x.CreatureId, StringComparer.Ordinal).ToList();
        enc.ActiveIndex = Math.Max(0, enc.Combatants.FindIndex(x => x.CreatureId == activeId));
        var ev = new GameEvent(RuleEvents.InitiativeRolled, $"{c.Name} joins the fight: initiative {r.Total}.", c.Id) { Data = r.ToJson() };
        ctx.Emit(ev.With("surprised", surprised));
    }

    /// <summary>Feet of movement the active creature has left this turn.</summary>
    public static int MovementLeft(RulesContext ctx, Creature c)
    {
        var turn = ctx.Encounter?.Turn;
        if (turn is null || turn.ActorId != c.Id) return 0;
        if (turn.SpeedLocked) return 0;
        int speed = Stats.Speed(ctx.Rules, c);
        if (speed <= 0) return 0;
        return Math.Max(0, speed + turn.ExtraMovementFt - turn.MovementUsedFt);
    }

    // ------------------------------------------------------------------ turn flow

    private static bool Playable(RulesContext ctx, Creature c) =>
        !c.Dead && c.Hp > 0 && (Stats.CanAct(ctx.Rules, c) || Stats.Speed(ctx.Rules, c) > 0);

    private static void StartTurns(RulesContext ctx)
    {
        var enc = ctx.Encounter!;
        for (int guard = 0; guard < 10000; guard++)
        {
            if (CheckEnd(ctx)) return;
            var cb = enc.Combatants[enc.ActiveIndex];
            var c = ctx.Find(cb.CreatureId);
            if (c is null || c.Dead || cb.Fled || cb.Surrendered)
            {
                // Durations anchored on a creature that no longer acts still run out.
                Lifecycle.TickTurn(ctx, cb.CreatureId, TurnPhase.Start);
                Lifecycle.TickTurn(ctx, cb.CreatureId, TurnPhase.End);
                Advance(ctx);
                continue;
            }
            BeginTurn(ctx, cb, c);
            if (CheckEnd(ctx)) return;
            if (!Playable(ctx, c))
            {
                FinishTurn(ctx, c);
                Advance(ctx);
                continue;
            }
            return;
        }
        EndEncounter(ctx, "stalemate");
    }

    private static void BeginTurn(RulesContext ctx, Combatant cb, Creature c)
    {
        var enc = ctx.Encounter!;
        enc.TurnCounter++;
        enc.Turn = new TurnState { ActorId = c.Id };
        cb.ReactionUsed = false;
        cb.Readied = null;
        ctx.Emit(new GameEvent(RuleEvents.TurnStarted, $"{c.Name}'s turn.", c.Id)
            .With("round", enc.Round).With("speed", Stats.Speed(ctx.Rules, c)).With("can_act", Stats.CanAct(ctx.Rules, c)));
        Lifecycle.TickTurn(ctx, c.Id, TurnPhase.Start);
        if (c.Dead) return;
        // Recharge X–6 abilities roll at the start of the turn.
        foreach (var a in c.Actions.Concat(c.BonusActions))
        {
            if (a.Recharge is not int min) continue;
            if (!c.Resources.TryGetValue("action:" + a.Id, out var pool) || pool.Current > 0) continue;
            int roll = ctx.Rng.Die(6);
            bool ok = roll >= min;
            if (ok) pool.Current = pool.Max;
            ctx.Emit(new GameEvent(RuleEvents.RechargeRolled, $"{c.Name} rolls to recharge {a.Name}: {roll}.", c.Id)
                .With("ability", a.Id).With("roll", roll).With("recharged", ok));
        }
        if (Health.IsDying(c)) Health.DeathSave(ctx, c);
    }

    private static void FinishTurn(RulesContext ctx, Creature c)
    {
        var enc = ctx.Encounter!;
        Lifecycle.TickTurn(ctx, c.Id, TurnPhase.End);
        ctx.Emit(new GameEvent(RuleEvents.TurnEnded, $"{c.Name}'s turn ends.", c.Id).With("round", enc.Round));
    }

    private static void Advance(RulesContext ctx)
    {
        var enc = ctx.Encounter!;
        enc.ActiveIndex++;
        if (enc.ActiveIndex >= enc.Combatants.Count)
        {
            enc.ActiveIndex = 0;
            enc.Round++;
            if (enc.Round > enc.Settings.MaxRounds || enc.Round - Math.Max(1, enc.LastStirRound) > EncounterSettings.StillRounds) { EndEncounter(ctx, "stalemate"); return; }
            ctx.Emit(new GameEvent(RuleEvents.RoundStarted, $"Round {enc.Round}.").With("round", enc.Round));
        }
    }

    /// <summary>Ends the encounter when at most one side still has a creature that is up and fighting. Returns true if it is over.</summary>
    public static bool CheckEnd(RulesContext ctx)
    {
        var enc = ctx.Encounter;
        if (enc is null || enc.Over) return true;
        var sides = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var cb in enc.Combatants)
        {
            if (cb.Side == Sides.Neutral || cb.Fled || cb.Surrendered) continue;
            var c = ctx.Find(cb.CreatureId);
            if (c is null || c.IsDown) continue;
            sides.Add(cb.Side);
        }
        if (sides.Count > 1) return false;
        enc.WinningSide = sides.Count == 1 ? sides.First() : null;
        bool partyInvolved = enc.Combatants.Any(c => c.Side == Sides.Party);
        string outcome = enc.WinningSide == Sides.Party ? "victory" : partyInvolved ? "defeat" : "ended";
        EndEncounter(ctx, outcome);
        return true;
    }

    /// <summary>Ends the encounter now (the DM may also call this: a truce, a scene change). Awards XP for defeated enemies on a victory.</summary>
    public static void EndEncounter(RulesContext ctx, string outcome)
    {
        var enc = ctx.Encounter;
        if (enc is null || enc.Over) return;
        enc.Over = true;
        enc.Outcome = outcome;
        enc.Pending = null;
        enc.PendingMove = null;
        enc.AttackQueue.Clear();
        int xpTotal = 0, each = 0;
        var recipients = new List<Creature>();
        if (outcome == "victory" && enc.Settings.AwardXp)
        {
            (xpTotal, each, recipients) = Progression.EncounterXp(ctx, enc);
            enc.XpAwarded = xpTotal;
        }
        ctx.Emit(new GameEvent(RuleEvents.CombatEnded, $"Combat ends: {outcome}.")
            .With("outcome", outcome).With("winning_side", enc.WinningSide).With("rounds", enc.Round)
            .With("xp_total", xpTotal).With("xp_each", each).With("recipients", recipients.Select(r => r.Id).ToList()));
        foreach (var r in recipients) Progression.AwardXp(ctx, r, each);
    }

    // ------------------------------------------------------------------ command dispatch

    /// <summary>
    /// Validates and executes one command. Illegal commands change nothing and return <c>Ok = false</c> with a reason.
    /// When a player's reaction is needed mid-command the result has <c>AwaitingReaction</c>; answer with a Reaction command.
    /// </summary>
    public static CommandResult Execute(RulesContext ctx, CombatCommand cmd)
    {
        var enc = ctx.Encounter;
        if (enc is null) return CommandResult.Fail("There is no encounter.");
        if (enc.Over) return CommandResult.Fail("The encounter is over.");
        int start = ctx.Events.Count;
        string? err;
        if (enc.Pending is { } pending)
        {
            if (cmd.Type != CommandType.Reaction) return CommandResult.Fail($"Waiting for {pending.DeciderId}'s reaction decision.");
            if (cmd.ActorId != pending.DeciderId) return CommandResult.Fail($"The reaction decision belongs to {pending.DeciderId}.");
            string? choice = cmd.Option is null or "decline" or "" ? null : cmd.Option;
            if (choice is not null && !pending.Options.Contains(choice)) return CommandResult.Fail($"'{choice}' is not one of the offered reactions.");
            Attacks.ResolvePending(ctx, choice);
            err = null;
        }
        else
        {
            if (cmd.Type == CommandType.Reaction) return CommandResult.Fail("No reaction decision is pending.");
            if (cmd.ActorId != enc.ActiveId) return CommandResult.Fail($"It is not {cmd.ActorId}'s turn.");
            var actor = ctx.Find(cmd.ActorId);
            if (actor is null) return CommandResult.Fail($"Unknown creature '{cmd.ActorId}'.");
            if (enc.Turn.Commands >= 100 && cmd.Type != CommandType.EndTurn) return CommandResult.Fail("Too many commands this turn; end the turn.");
            err = Dispatch(ctx, enc, actor, cmd);
            if (err is null) enc.Turn.Commands++;
        }
        if (err is not null) return CommandResult.Fail(err);

        Attacks.RunQueue(ctx);
        if (enc.Pending is null && enc.PendingMove is { } pm)
        {
            enc.PendingMove = null;
            var mover = ctx.Find(pm.ActorId);
            if (mover is not null && !mover.Dead && mover.Hp > 0) WalkPath(ctx, enc, mover, pm.Remaining, crawl: Stats.Has(ctx.Rules, mover, "prone"));
        }
        if (enc.Pending is null)
        {
            Lifecycle.CheckGrapples(ctx);
            RecheckHidden(ctx);
            if (!CheckEnd(ctx))
            {
                var active = ctx.Find(enc.ActiveId);
                bool endNow = cmd.Type is CommandType.EndTurn or CommandType.Flee or CommandType.Surrender && enc.Pending is null;
                if (endNow && cmd.ActorId != enc.Turn.ActorId) endNow = false;
                if (active is null || endNow || active.Dead || active.Hp <= 0 || (enc.Find(active.Id) is { } acb && (acb.Fled || acb.Surrendered)))
                {
                    if (active is not null) FinishTurn(ctx, active);
                    if (!CheckEnd(ctx)) { Advance(ctx); if (!enc.Over) StartTurns(ctx); }
                }
            }
        }
        var result = new CommandResult { Ok = true, AwaitingReaction = enc.Pending is not null, EncounterOver = enc.Over };
        for (int i = start; i < ctx.Events.Count; i++) result.Events.Add(ctx.Events[i]);
        return result;
    }

    private static string? Dispatch(RulesContext ctx, Encounter enc, Creature actor, CombatCommand cmd)
    {
        bool canAct = Stats.CanAct(ctx.Rules, actor);
        switch (cmd.Type)
        {
            case CommandType.EndTurn: return null;
            case CommandType.Move: return DoMove(ctx, enc, actor, cmd);
            case CommandType.Surrender:
                enc.Find(actor.Id)!.Surrendered = true;
                ctx.Emit(new GameEvent(RuleEvents.CreatureLeftCombat, $"{actor.Name} surrenders.", actor.Id).With("how", "surrendered"));
                return null;
            case CommandType.Flee: return DoFlee(ctx, enc, actor);
        }
        if (!canAct) return $"{actor.Name} cannot take actions.";
        if (WildShape.Barred(actor, cmd) is { } barred) return barred;
        return cmd.Type switch
        {
            CommandType.Attack => DoAttack(ctx, enc, actor, cmd),
            CommandType.Dash or CommandType.Disengage or CommandType.Dodge or CommandType.Hide => DoStandard(ctx, enc, actor, cmd),
            CommandType.Help => DoHelp(ctx, enc, actor, cmd),
            CommandType.Search or CommandType.Study => DoSearchStudy(ctx, enc, actor, cmd),
            CommandType.Influence => DoInfluence(ctx, enc, actor, cmd),
            CommandType.Utilize => DoUtilize(ctx, enc, actor, cmd),
            CommandType.Magic => DoMagic(ctx, enc, actor, cmd),
            CommandType.Ready => DoReady(ctx, enc, actor, cmd),
            CommandType.UseFeature => DoFeature(ctx, enc, actor, cmd),
            CommandType.UseAction => DoMonsterAction(ctx, enc, actor, cmd),
            CommandType.SummonAttack => DoSummonAttack(ctx, enc, actor, cmd),
            CommandType.Escape => DoEscape(ctx, enc, actor, cmd),
            CommandType.Stabilize => DoStabilize(ctx, enc, actor, cmd),
            CommandType.Equip => DoEquip(ctx, enc, actor, cmd),
            CommandType.Improvised => DoImprovised(ctx, enc, actor, cmd),
            _ => $"Unsupported command {cmd.Type}.",
        };
    }

    // ------------------------------------------------------------------ costs

    /// <summary>Null when the cost can be paid; otherwise why not.</summary>
    private static string? CostProblem(TurnState turn, string cost, bool magic = false) => cost switch
    {
        "action" or "magic" when turn.ActionUsed => "The action has already been used this turn.",
        "action" or "magic" when (magic || cost == "magic") && turn.ActionSurgeUsed && turn.MagicActionTaken => "Action Surge cannot grant a second Magic action.",
        "bonus" when turn.BonusUsed => "The Bonus Action has already been used this turn.",
        "action" or "magic" or "bonus" or "free" => null,
        _ => $"Unknown cost '{cost}'.",
    };

    private static void Pay(TurnState turn, string cost, bool magic = false)
    {
        if (cost is "action" or "magic")
        {
            if (turn.ExtraActions > 0 && !turn.ActionUsed) turn.ExtraActions--; else turn.ActionUsed = true;
            if (magic || cost == "magic") turn.MagicActionTaken = true;
            // A new action ends any unfinished Attack action / Multiattack.
            turn.AttacksLeft = 0;
            turn.Multiattack.Clear();
            turn.LoadingFired = false;
        }
        else if (cost == "bonus") turn.BonusUsed = true;
    }

    /// <summary>Cost of a standard action for this actor: the Bonus Action when requested and allowed by a feature, else the action.</summary>
    private static string? StandardCost(RulesContext ctx, Creature actor, CombatCommand cmd, string option, out string cost)
    {
        cost = "action";
        if (!cmd.Bonus) return null;
        if (!Stats.BonusActionOptions(ctx.Rules, actor).Contains(option)) return $"{actor.Name} cannot {option} as a Bonus Action.";
        cost = "bonus";
        return null;
    }

    private static void Used(RulesContext ctx, Creature actor, string action, string cost, string? targetId = null, string? detail = null) =>
        ctx.Emit(new GameEvent(RuleEvents.ActionUsed, $"{actor.Name} takes the {char.ToUpperInvariant(action[0]) + action[1..]} action.", actor.Id, targetId)
            .With("action", action).With("cost", cost).With("detail", detail));
}
