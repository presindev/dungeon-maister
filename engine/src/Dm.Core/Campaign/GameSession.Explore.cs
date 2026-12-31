using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Story.Drama;
using Dm.Core.World;
using Dm.Core.World.Spatial;
using RulesAttitude = Dm.Core.Rules.Attitude;
using RulesSight = Dm.Core.Rules.Sight;
using WorldPathfinder = Dm.Core.World.Spatial.Pathfinder;

namespace Dm.Core.Campaign;

public sealed partial class GameSession
{
    private const int FeetPerMinuteWalking = 300;

    private string? RequireExploration()
    {
        if (State.Ended is not null) return "The adventure has ended.";
        if (Ctx.Encounter is { Over: false }) return "Not during combat.";
        return null;
    }

    internal bool Occupied(GridPos p, string? ignoreId = null) =>
        State.Creatures.Values.Any(c => c.LocationId == State.CurrentLocationId && !c.Dead && c.Pos == p && c.Id != ignoreId);

    /// <summary>
    /// Walks the party leader (or, in combat, the active creature) toward a cell along the shortest path. Outside
    /// combat the rest of the party trails behind in marching order, closed unlocked doors open on the way, and the
    /// walk stops as soon as something new and important comes into view; <see cref="CommandOutcome.StopReason"/>
    /// says why.
    /// </summary>
    public CommandOutcome MoveTo(GridPos cell) => Run(outcome =>
    {
        if (State.Ended is not null) return "The adventure has ended.";
        if (!State.Map.InBounds(cell)) return "That is off the map.";
        if (Ctx.Encounter is { Over: false } enc) return CombatMove(enc, cell);
        return ExploreMove(cell, outcome);
    });

    /// <summary>In irons, in a web, under somebody's hands: nobody strolls out of that. Setting off is trying to get loose, and the DM rules on it.</summary>
    private bool HeldFast(CommandOutcome outcome)
    {
        if (State.Leader.Speed <= 0 || Stats.Speed(Packs.Rules, State.Leader) > 0) return false;
        outcome.Escalate = Lang == "es" ? "Intento soltarme." : "I try to get loose.";
        return true;
    }

    private string? CombatMove(Encounter enc, GridPos cell)
    {
        if (enc.Pending is not null) return "A reaction is waiting for an answer.";
        var actor = Ctx.Find(enc.ActiveId);
        if (actor is null || !actor.PlayerControlled) return "It is not your turn.";
        int budget = CombatEngine.MovementLeft(Ctx, actor);
        if (budget <= 0) return "No movement left.";
        var path = WorldPathfinder.FindPath(Grid, actor.Pos, cell, new PathOptions { Occupied = p => Occupied(p, actor.Id) });
        if (!path.Found || path.Cells.Count == 0) return "No path there.";
        var trimmed = path.TrimToBudget(budget);
        if (trimmed.Cells.Count == 0) return "Not enough movement.";
        var r = CombatEngine.Execute(Ctx, CombatCommand.Move(actor.Id, trimmed.Cells));
        if (!r.Ok) return r.Error;
        TouchVisibility();
        UpdatePerception();
        AdvanceCombat();
        return null;
    }

    /// <summary>
    /// The player said they go somewhere in this same place: the party really walks there, by the rules of any walk
    /// (doors, traps, whoever comes into view). An unreachable spot leaves them where they are.
    /// </summary>
    public void WalkWithin(GridPos cell)
    {
        var talking = State.ConversationWith;
        ExploreMove(cell, new CommandOutcome(), told: true);
        if (talking is not null && Ctx.Find(talking) is { Dead: false } c && c.LocationId == State.CurrentLocationId && c.Pos.DistanceFeet(State.Leader.Pos) <= 15) State.ConversationWith = talking;
    }

    /// <summary>
    /// Nobody swims by accident: a walk keeps out of deep water. What stands in it or at its edge (the stump of a bridge, a
    /// moored boat) is gone up to on this side. A place beyond it is a thing to attempt: a click hands the words to the DM,
    /// and when the DM has already ruled on the crossing (<paramref name="told"/>) the party is taken over.
    /// </summary>
    private string? ExploreMove(GridPos cell, CommandOutcome outcome, bool told = false)
    {
        var leader = State.Leader;
        if (leader.IsDown) return "Nobody in the party can walk.";
        if (leader.Pos == cell) return null;
        if (!told && HeldFast(outcome)) return null;
        // Outside combat people step aside: only hostile creatures block the way. Nobody ends a walk inside another's cell.
        bool Blocks(GridPos p) => State.Creatures.Values.Any(c => c.LocationId == State.CurrentLocationId && !c.Dead && c.Pos == p
                                                                  && !State.PartyIds.Contains(c.Id) && c.Attitude == Attitude.Hostile);
        bool Taken(GridPos p) => Occupied(p) && !State.Party.Any(m => m.Pos == p) || State.Map.ObjectsAt(p).Any(Burns);   // nobody walks into the fire
        bool Deep(GridPos p) => State.Map.TileOrVoid(p).Kind == World.TileKind.DeepWater;
        var options = new PathOptions { Occupied = Blocks, ThroughClosedDoors = true, AllowDeepWater = Deep(leader.Pos) };
        if (!options.AllowDeepWater && !WorldPathfinder.FindPath(Grid, leader.Pos, cell, options).Found && !WorldPathfinder.FindPathAdjacent(Grid, leader.Pos, cell, options).Found)
        {
            var swim = new PathOptions { Occupied = Blocks, ThroughClosedDoors = true };
            var over = WorldPathfinder.FindPath(Grid, leader.Pos, cell, swim);
            if (over.Found && over.Cells.Any(Deep))
            {
                var bank = over.Cells.TakeWhile(p => !Deep(p)).Append(leader.Pos).MinBy(p => p.DistanceTo(cell));
                if (Deep(cell) && bank.DistanceTo(cell) <= 3) { if (bank == leader.Pos) return null; cell = bank; }
                else if (TakeFerry(cell, outcome, told, out var ferryError)) return ferryError;
                else if (told) options = swim;
                else
                {
                    int z = State.Map.TileOrVoid(cell).Zone;
                    string name = z >= 0 && z < State.Map.Zones.Count ? State.Map.Zones[z].Name : "";
                    outcome.Escalate = Lang == "es" ? $"Intento cruzar el agua{(name.Length > 0 ? $" hacia {name}" : "")}." : $"I try to cross the water{(name.Length > 0 ? $" to {name}" : "")}.";
                    return null;
                }
            }
            else options = swim;
        }
        var path = Taken(cell) ? PathResult.NotFound : WorldPathfinder.FindPath(Grid, leader.Pos, cell, options);
        if (!path.Found)
        {
            // An occupied or blocked target: walk next to it instead.
            path = GridPos.Neighbours8.Select(d => cell + d).Where(p => Grid.InBounds(p) && !OnFurniture(p) && !Taken(p))
                .Select(p => WorldPathfinder.FindPath(Grid, leader.Pos, p, options))
                .Where(x => x.Found).OrderBy(x => x.CostFeet).FirstOrDefault() ?? WorldPathfinder.FindPathAdjacent(Grid, leader.Pos, cell, options);
            if (!path.Found) return "No path there.";
        }
        var followers = State.Party.Where(m => m.Id != leader.Id && !m.IsDown && m.LocationId == State.CurrentLocationId).ToList();
        foreach (var down in followers.Append(leader).Where(m => Stats.ConditionIds(Packs.Rules, m).Contains("prone")).ToList())
        {
            Lifecycle.RemoveCondition(Ctx, down, "prone", "stood_up");
            Emit(new GameEvent(RuleEvents.StoodUp, $"{down.Name} stands up.", down.Id).With("feet", 0));
        }
        var walked = new Dictionary<string, List<GridPos>> { [leader.Id] = new() };
        var starts = new Dictionary<string, GridPos> { [leader.Id] = leader.Pos };
        foreach (var f in followers) { walked[f.Id] = new(); starts[f.Id] = f.Pos; }
        State.ConversationWith = null;
        int feet = 0;
        foreach (var step in path.Cells)
        {
            if (Grid.HasClosedDoor(step))
            {
                var door = State.Map.ObjectsAt(step).FirstOrDefault(MapGrid.IsDoor);
                if (door is null || door.Flag("locked")) { outcome.StopReason = "blocked"; break; }
                SetObjectFlag(door, "open", true, leader.Id);
            }
            if (Blocks(step)) { outcome.StopReason = "blocked"; break; }
            var previous = leader.Pos;
            // A party member standing in the way swaps places with the leader.
            var swap = State.Party.FirstOrDefault(m => m.Id != leader.Id && m.Pos == step && m.LocationId == State.CurrentLocationId);
            leader.Pos = step;
            walked[leader.Id].Add(step);
            feet += Grid.EnterCostFeet(step);
            if (swap is not null) { swap.Pos = previous; walked.TryAdd(swap.Id, new()); walked[swap.Id].Add(previous); }
            var ahead = previous;
            var aheadCreature = leader;
            foreach (var f in followers)
            {
                var was = f.Pos;
                if (f.Pos.DistanceTo(aheadCreature.Pos) > 1 && f.Pos != ahead && State.Map.IsWalkable(ahead) && !Occupied(ahead, f.Id))
                {
                    f.Pos = ahead;
                    walked[f.Id].Add(ahead);
                }
                ahead = was;
                aheadCreature = f;
            }
            UpdatePerception();
            string? stop = CheckSurroundings(leader, greeted: !told);
            if (stop is not null) { outcome.StopReason = stop; break; }
        }
        // Stopped inside somebody's cell (passing a bystander when the walk ended): step back to the last free one.
        var trail = walked[leader.Id];
        var origin = starts[leader.Id];
        while (trail.Count > 0 && State.Creatures.Values.Any(c => c.Id != leader.Id && c.LocationId == State.CurrentLocationId && !c.Dead && c.Pos == leader.Pos))
        {
            trail.RemoveAt(trail.Count - 1);
            leader.Pos = trail.Count > 0 ? trail[^1] : origin;
        }
        // Whoever came to a stop on a bed, a bench or in the fire steps beside it.
        foreach (var f in followers.Where(f => walked[f.Id].Count > 0 && OnFurniture(f.Pos)))
        {
            var beside = GridPos.Neighbours8.Select(d => f.Pos + d).Where(p => Grid.InBounds(p) && State.Map.IsWalkable(p) && !Deep(p) && !OnFurniture(p) && !Occupied(p, f.Id)
                && WorldPathfinder.FindPath(Grid, f.Pos, p, options) is { Found: true, Cells.Count: 1 }).OrderBy(p => p.DistanceTo(leader.Pos)).ToList();
            if (beside.Count == 0) continue;
            f.Pos = beside[0];
            walked[f.Id].Add(beside[0]);
        }
        foreach (var (id, cells) in walked)
        {
            if (cells.Count == 0) continue;
            var c = State.Creatures[id];
            Emit(new GameEvent(RuleEvents.Moved, $"{c.Name} moves {cells.Count * GridPos.FeetPerCell} feet.", id)
                .With("from", starts[id]).With("to", c.Pos).With("path", cells).With("feet", cells.Count * GridPos.FeetPerCell).With("mode", "walk"));
        }
        State.MoveFeetCarry += feet;
        if (State.MoveFeetCarry >= FeetPerMinuteWalking)
        {
            int minutes = State.MoveFeetCarry / FeetPerMinuteWalking;
            State.MoveFeetCarry %= FeetPerMinuteWalking;
            int dayBefore = Dm.Core.Story.WorldTime.Day(Ctx.WorldMinutes);
            Lifecycle.AdvanceTime(Ctx, minutes);
            DayBoundary(dayBefore);
        }
        CheckDeadlines();
        return null;
    }

    /// <summary>
    /// Looks at what the party now perceives. Returns a stop reason when the walk should halt: a hostile came into
    /// view, a trap was spotted or sprung, or someone wants a word.
    /// </summary>
    /// <param name="greeted">Whether somebody with something to say may stop the walk. Not when the DM has told where it ends: the party
    /// is taken there, or the picture and the next answer would have them still standing where they set out.</param>
    private string? CheckSurroundings(Creature leader, bool greeted = true)
    {
        string? stop = null;
        // Traps: a hidden trap within 10 feet may be spotted with passive Perception; stepping on an unspotted one springs it.
        foreach (var o in State.Map.Objects)
        {
            if (!o.Tags.Contains("trap") || o.Flag("broken") || o.Flag("sprung") || o.Flag("disarmed")) continue;
            bool spotted = o.Flag("spotted");
            int dc = o.Number("dc", 13);
            foreach (var m in State.Party)
            {
                if (m.IsDown || m.LocationId != State.CurrentLocationId) continue;
                bool onIt = o.Cells().Contains(m.Pos);
                if (!spotted && !onIt && m.Pos.DistanceFeet(o.Pos) <= 10 && Stats.PassivePerception(Packs.Rules, m) >= dc)
                {
                    o.SetFlag("spotted", true);
                    o.SetFlag("hidden", false);
                    spotted = true;
                    Emit(new GameEvent(SessionEvents.TrapSpotted, $"{m.Name} spots {o.Name}.", m.Id).With("object_id", o.Id).With("pos", o.Pos));
                    stop ??= "trap_spotted";
                }
                else if (!spotted && onIt)
                {
                    SpringTrap(o, m);
                    stop = "trap_triggered";
                    break;
                }
            }
        }
        // Hostiles coming into view.
        var newHostiles = new List<Creature>();
        foreach (var c in PresentOthers())
        {
            if (c.Dead || c.Attitude != RulesAttitude.Hostile || State.NoticedHostiles.Contains(c.Id) || !PartySees(c)) continue;
            State.NoticedHostiles.Add(c.Id);
            newHostiles.Add(c);
        }
        if (newHostiles.Count > 0)
        {
            stop ??= "hostile_sighted";
            // Do they notice the party? Unhidden travellers are noticed by anyone who can see them.
            var noticers = newHostiles.Where(h => Stats.CanAct(Packs.Rules, h) && State.Party.Any(m => !m.IsDown && RulesSight.CanSee(Ctx, h, m))).ToList();
            if (noticers.Count > 0 && !State.PendingBeats.Any(b => b.Kind == "hostile_noticed"))
                State.PendingBeats.Add(new BeatTrigger { Kind = "hostile_noticed", EntityIds = noticers.Select(n => n.Id).ToList(), Revision = State.Revision });
        }
        // Someone who has not met the party this scene and is close enough to speak first.
        if (stop is null && greeted)
            foreach (var c in PresentOthers())
            {
                if (c.Dead || c.Attitude == RulesAttitude.Hostile || State.MetThisScene.Contains(c.Id)) continue;
                if (c.Pos.DistanceFeet(leader.Pos) > 20 || !PartySees(c) || !Stats.CanAct(Packs.Rules, c)) continue;
                State.MetThisScene.Add(c.Id);
                if (Story.Bible.Npc(c.Id) is null) continue;   // only people with wants of their own start conversations
                var decision = Drama.MayInterrupt(Story, InterruptTriggers.NpcGoal);
                if (!decision.Allowed || State.PendingBeats.Any(b => b.Kind == InterruptTriggers.NpcGoal)) continue;
                State.PendingBeats.Add(new BeatTrigger { Kind = InterruptTriggers.NpcGoal, Detail = "notices the party and may speak first", EntityIds = { c.Id }, Revision = State.Revision });
                stop = "npc_addresses";
                break;
            }
        return stop;
    }

    private void SpringTrap(MapObject trap, Creature victim)
    {
        trap.SetFlag("sprung", true);
        trap.SetFlag("hidden", false);
        trap.SetFlag("spotted", true);
        var (nuisance, _, dcNuisance, _) = Packs.Policy.ImprovisedDamage(PartyLevel);
        Emit(new GameEvent(SessionEvents.TrapTriggered, $"{victim.Name} springs {trap.Name}.", victim.Id).With("object_id", trap.Id).With("pos", trap.Pos));
        var effect = new Rules.Effects.Effect
        {
            Type = Rules.Effects.EffectType.Damage, Dice = nuisance, DamageType = trap.State.TryGetValue("damage_type", out var dt) ? dt : "piercing",
            Save = new Rules.Effects.SaveSpec { Ability = Ability.Dex, OnSuccess = Rules.Effects.SaveSuccess.Half },
        };
        Rules.Effects.EffectExecutor.Apply(Ctx, new Rules.Effects.EffectContext { Key = "trap", Label = trap.Name, SaveDc = trap.Number("dc", dcNuisance), OriginPos = trap.Pos }, new[] { effect }, new[] { victim });
        Drama.Observe(Story, DramaSignal.Of(SignalKind.Discovery));
    }

    internal void SetObjectFlag(MapObject o, string key, bool value, string? actorId)
    {
        o.SetFlag(key, value);
        InvalidateGrid();
        TouchVisibility();
        Emit(new GameEvent(SessionEvents.ObjectChanged, $"{o.Name}: {key} = {(value ? "yes" : "no")}.", actorId, o.Id)
            .With("object_id", o.Id).With("state", new Dictionary<string, string> { [key] = value ? "true" : "false" }));
    }

    private static readonly Dictionary<string, string> VerbAliases = new()
    {
        ["shut"] = "close", ["search"] = "loot", ["take"] = "loot", ["extinguish"] = "douse", ["put_out"] = "douse", ["look"] = "examine", ["inspect"] = "examine",
        ["ignite"] = "light", ["use"] = "open",
    };

    /// <summary>
    /// A deterministic verb on a map object: open/close, loot (contents move to the leader's pack), light/douse,
    /// read, examine. Anything locked, trapped or outside this list is not resolved here:
    /// <see cref="CommandOutcome.Escalate"/> then carries the free-text attempt to submit to the DM.
    /// </summary>
    public CommandOutcome Interact(string objectId, string verb) => Run(outcome =>
    {
        if (RequireExploration() is { } why && Ctx.Encounter is null) return why;
        var o = State.Map.FindObject(objectId);
        if (o is null || o.Flag("hidden") || !(State.SeenObjects.TryGetValue(State.CurrentLocationId, out var seen) && seen.Contains(o.Id)))
            return "There is no such thing here.";
        var actor = Ctx.Encounter is { Over: false } enc ? Ctx.Find(enc.ActiveId) ?? State.Leader : State.Leader;
        if (actor.IsDown || !actor.PlayerControlled && Ctx.Encounter is { Over: false }) return "It is not your turn.";
        verb = (verb ?? "").Trim().ToLowerInvariant().Replace(' ', '_');
        if (VerbAliases.TryGetValue(verb, out var canonical)) verb = canonical;
        var def = Packs.Catalog.FindObjectKind(o.Kind);
        bool isDoor = MapGrid.IsDoor(o);
        bool isContainer = def?.Container == true || o.Contents.Count > 0 || o.Tags.Contains("container");
        int dist = o.Cells().Min(c => c.DistanceTo(actor.Pos));
        string escalate(string phrase) => Lang == "es" ? $"Intento {phrase} ({o.Name})." : $"I try to {phrase} ({o.Name}).";

        if (verb is "examine")
        {
            outcome.Narration.Add(o.Description.Length > 0 ? o.Description : o.Name);
            return null;
        }
        if (verb is "read")
        {
            if (dist > 2) return "Too far away to read.";
            string text = o.State.TryGetValue("text", out var t) && t.Length > 0 ? t : o.Description;
            if (text.Length == 0) { outcome.Escalate = escalate(Lang == "es" ? "leer lo que pone" : "read it"); return null; }
            outcome.Narration.Add(text);
            return null;
        }
        if (dist > 1) return "Too far away. Move next to it first.";
        if (o.Tags.Contains("trap") && !o.Flag("sprung") && !o.Flag("disarmed"))
        {
            outcome.Escalate = escalate(Lang == "es" ? $"{verb} con cuidado" : $"{verb} it carefully");
            return null;
        }
        switch (verb)
        {
            case "open":
                if (!isDoor && !isContainer) { outcome.Escalate = escalate("open it"); return null; }
                if (o.Flag("locked")) { outcome.Escalate = escalate(Lang == "es" ? "abrir la cerradura" : "get it open; it is locked"); return null; }
                if (o.Flag("open")) return "It is already open.";
                if (Ctx.Encounter is { Over: false })
                {
                    var r = CombatEngine.Execute(Ctx, new CombatCommand { Type = CommandType.Utilize, ActorId = actor.Id, TargetId = o.Id, Option = "open" });
                    if (!r.Ok) return r.Error;
                    InvalidateGrid(); TouchVisibility(); UpdatePerception(); AdvanceCombat();
                    return null;
                }
                SetObjectFlag(o, "open", true, actor.Id);
                UpdatePerception();
                CheckSurroundings(actor);
                return null;
            case "close":
                if (!isDoor && !isContainer) return "That cannot be closed.";
                if (!o.Flag("open")) return "It is already closed.";
                if (isDoor && o.Cells().Any(c => Occupied(c))) return "Someone is standing in the way.";
                SetObjectFlag(o, "open", false, actor.Id);
                UpdatePerception();
                return null;
            case "loot":
                if (!isContainer) { outcome.Escalate = escalate(Lang == "es" ? "registrarlo" : "search it"); return null; }
                if (o.Flag("locked")) { outcome.Escalate = escalate(Lang == "es" ? "abrir la cerradura" : "get it open; it is locked"); return null; }
                if (Ctx.Encounter is { Over: false }) return "Not during combat.";
                if (!o.Flag("open") && (def?.Verbs.Contains("open") ?? false)) SetObjectFlag(o, "open", true, actor.Id);
                if (o.Contents.Count == 0 || o.Flag("looted"))
                {
                    o.SetFlag("looted", true);
                    outcome.Narration.Add(Lang == "es" ? "No hay nada de valor dentro." : "Nothing of use inside.");
                    return null;
                }
                foreach (var (itemId, qty) in o.Contents.OrderBy(k => k.Key, StringComparer.Ordinal).ToList())
                {
                    if (itemId == "coins_cp")
                    {
                        actor.CoinsCp += qty;
                        Emit(new GameEvent(SessionEvents.CoinsTransferred, $"{actor.Name} takes {FormatCoins(qty)}.", actor.Id).With("cp", qty).With("from", o.Id).With("to", actor.Id));
                        outcome.Narration.Add(Lang == "es" ? $"{actor.Name} recoge {FormatCoins(qty)}." : $"{actor.Name} takes {FormatCoins(qty)}.");
                    }
                    else
                    {
                        actor.AddItem(itemId, qty);
                        string name = Packs.Rules.Items.TryGetValue(itemId, out var item) ? item.Name : itemId;
                        Emit(new GameEvent(SessionEvents.ItemTransferred, $"{actor.Name} takes {name}.", actor.Id)
                            .With("item_id", itemId).With("name", name).With("qty", qty).With("from", o.Id).With("to", actor.Id));
                        outcome.Narration.Add(Lang == "es" ? $"{actor.Name} recoge {name}{(qty > 1 ? $" ×{qty}" : "")}." : $"{actor.Name} takes {name}{(qty > 1 ? $" ×{qty}" : "")}.");
                    }
                }
                o.Contents.Clear();
                o.SetFlag("looted", true);
                Emit(new GameEvent(SessionEvents.ObjectChanged, $"{o.Name} has been emptied.", actor.Id, o.Id).With("object_id", o.Id).With("state", new Dictionary<string, string> { ["looted"] = "true" }));
                return null;
            case "light":
            case "douse":
                if (o.LightRadius <= 0) { outcome.Escalate = escalate(verb == "light" ? "set it alight" : "put it out"); return null; }
                bool lit = LightModel.IsLit(o);
                if (verb == "light" && lit) return "It is already lit.";
                if (verb == "douse" && !lit) return "It is not lit.";
                SetObjectFlag(o, "lit", verb == "light", actor.Id);
                UpdatePerception();
                return null;
            case "cross" or "board" when o.Kind == "ferry" && Ferry() is { } ferry:
                if (TakeFerry(ferry.Here.Any(l => l.DistanceTo(actor.Pos) <= 2) ? ferry.There[0] : ferry.Here[0], outcome, told: false, out var ferryError)) return ferryError;
                outcome.Escalate = escalate(verb);
                return null;
            default:
                outcome.Escalate = escalate(verb.Replace('_', ' '));
                return null;
        }
    });

    public static string FormatCoins(long cp)
    {
        long gp = cp / 100, sp = cp % 100 / 10, c = cp % 10;
        var parts = new List<string>();
        if (gp > 0) parts.Add($"{gp} gp");
        if (sp > 0) parts.Add($"{sp} sp");
        if (c > 0 || parts.Count == 0) parts.Add($"{c} cp");
        return string.Join(", ", parts);
    }

    /// <summary>
    /// Leaves through an exit the party has found. The destination map is generated on first visit and kept; the
    /// party is placed at the matching exit; time passes; the old scene closes and a new one opens. Call
    /// <see cref="PendingDmBeatsAsync"/> afterwards: the DM describes the arrival.
    /// </summary>
    public CommandOutcome UseExit(string exitId) => Run(outcome =>
    {
        if (RequireExploration() is { } why) return why;
        var exit = State.Map.Exits.FirstOrDefault(e => e.Id == exitId);
        if (exit is null || exit.Hidden) return "There is no such way out.";
        if (!exit.Cells.Any(c => State.Map.InBounds(c) && State.Map.Explored[State.Map.Index(c)])) return "You have not found that way yet.";
        if (exit.ToLocationId is not { Length: > 0 } dest || Story.Bible.Location(dest) is null) return "That way leads nowhere you can go.";
        var leader = State.Leader;
        if (HeldFast(outcome)) return null;
        if (exit.Cells.Min(c => c.DistanceTo(leader.Pos)) > 2)
        {
            var target = exit.Cells.OrderBy(c => c.DistanceTo(leader.Pos)).First();
            string? moveError = ExploreMove(target, outcome);
            if (moveError is not null) return moveError;
            if (outcome.StopReason is not null || outcome.Escalate is not null) return null;   // something interrupted the walk; the party has not left
            if (exit.Cells.Min(c => c.DistanceTo(State.Leader.Pos)) > 2) return "The way out is not reachable from here.";
        }
        if (exit.Locked)
        {
            outcome.Escalate = Lang == "es" ? $"Intento abrirme paso por {exit.Label}, que está cerrado." : $"I try to get through {exit.Label}; it is locked.";
            return null;
        }
        if (PresentOthers().Any(c => !c.Dead && c.Attitude == RulesAttitude.Hostile && PartySees(c) && Stats.CanAct(Packs.Rules, c)))
        {
            outcome.Escalate = Lang == "es" ? $"Intento escapar por {exit.Label} con enemigos a la vista." : $"I try to slip away through {exit.Label} with enemies in sight.";
            return null;
        }
        State.Pending.Question = null;
        TravelTo(dest, exit.Id, DefaultTravelMinutes);
        CreateCheckpointSafe($"Arrived at {State.Map.Name}");
        return null;
    });

    private void CreateCheckpointSafe(string label) => _checkpointAfterCommit = label;
    private string? _checkpointAfterCommit;
}
