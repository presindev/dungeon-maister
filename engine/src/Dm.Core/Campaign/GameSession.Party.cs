using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Rules.Data;
using Dm.Core.Story;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using RulesAttitude = Dm.Core.Rules.Attitude;

namespace Dm.Core.Campaign;

public enum RestKind { Short, Long }

public sealed partial class GameSession
{
    /// <summary>
    /// A Short Rest (1 hour) or Long Rest (8 hours) for the whole party. Refused in combat or with enemies in sight.
    /// Time passes: clocks that tick on a long rest tick, and a new day runs the faction turn.
    /// </summary>
    public CommandOutcome Rest(RestKind kind, IReadOnlyDictionary<string, RestChoices>? choices = null) => Run(_ => RestCore(kind, choices));

    internal string? RestCore(RestKind kind, IReadOnlyDictionary<string, RestChoices>? choices = null)
    {
        if (RequireExploration() is { } why) return why;
        if (PresentOthers().Any(c => !c.Dead && c.Attitude == RulesAttitude.Hostile && PartySees(c)))
            return Lang == "es" ? "No se puede descansar con enemigos a la vista." : "You cannot rest with enemies in sight.";
        int dayBefore = WorldTime.Day(Ctx.WorldMinutes);
        var party = State.Party.Where(p => p.LocationId == State.CurrentLocationId).ToList();
        var result = kind == RestKind.Long ? Resting.LongRest(Ctx, party, choices) : Resting.ShortRest(Ctx, party, choices);
        if (!result.Ok) return result.Error ?? "The party cannot rest now.";
        Story.Scene.WorldMinutes = Ctx.WorldMinutes;
        string ev = NewEventIdSafe();
        if (kind == RestKind.Long) Drama.OnTrigger(Story, ClockTriggers.LongRest, null, ev, "the party took a long rest");
        DayBoundary(dayBefore);
        CheckDeadlines();
        CheckEndings();
        State.ConversationWith = null;
        // Eight hours have gone by: the DM says what the world did meanwhile (who waited, what moved, what is due).
        if (kind == RestKind.Long && Options.DmAfterRest)
        {
            State.PendingBeats.RemoveAll(b => b.Kind is "after_rest" or InterruptTriggers.Portent);
            State.PendingBeats.Add(new BeatTrigger { Kind = "after_rest", Detail = WorldTime.Format(Ctx.WorldMinutes), Revision = State.Revision });
        }
        return null;
    }

    /// <summary>
    /// Lets time go by where the party stands (10 minutes to a day): effects expire, days turn, factions take their
    /// turns and clocks move. No recovery: that is what a rest is for. After two hours or more the DM says what the
    /// world did meanwhile (check <see cref="HasPendingBeats"/>).
    /// </summary>
    public CommandOutcome Wait(int minutes) => Run(_ =>
    {
        if (RequireExploration() is { } why) return why;
        if (minutes is < 10 or > WorldTime.MinutesPerDay) return Lang == "es" ? "Se puede esperar entre diez minutos y un día." : "You can wait between ten minutes and a day.";
        if (PresentOthers().Any(c => !c.Dead && c.Attitude == RulesAttitude.Hostile && PartySees(c)))
            return Lang == "es" ? "No se puede esperar con enemigos a la vista." : "You cannot wait with enemies in sight.";
        AdvanceTime(minutes, "waiting");
        CheckDeadlines();
        CheckEndings();
        State.ConversationWith = null;
        if (minutes >= 120 && Options.DmAfterRest && !State.PendingBeats.Any(b => b.Kind == "ending"))
        {
            // One telling for the hours gone by: the portent that came due shows inside it, not in a beat of its own.
            State.PendingBeats.RemoveAll(b => b.Kind is "time_passed" or InterruptTriggers.Portent);
            State.PendingBeats.Add(new BeatTrigger { Kind = "time_passed", Detail = $"{minutes / 60} hour(s); it is now {WorldTime.Format(Ctx.WorldMinutes)}", Revision = State.Revision });
        }
        return null;
    });

    /// <summary>
    /// What the closing screen needs once <see cref="CampaignState.Ended"/> is set: the ending, its epilogue as the DM
    /// told it, what the party left open, and where every front stood. Null while the adventure is still running.
    /// </summary>
    public EndingSummary? EndingSummary()
    {
        if (State.Ended is not { } end) return null;
        var story = Story;
        var summary = new EndingSummary
        {
            EndingId = end.EndingId, Label = end.Label, Reason = end.Reason, Day = WorldTime.Day(end.WorldMinutes),
            Epilogue = end.Epilogue.ToList(), Aftermath = end.Aftermath.ToList(),
            LooseThreads = story.Trackers.Threads.Where(t => t.IsOpen && t.KnownToParty && !t.IsLooseEnd).Select(t => t.Title).ToList(),
            OpenPromises = story.Trackers.OpenPromises().Select(p => $"{story.Register.NameOf(p.By)} → {story.Register.NameOf(p.To)}: {p.Terms}").ToList(),
            Level = State.Player.Level, Turns = State.TurnCount, Checks = State.Rulings.Count(r => r.Resolution == "check"),
        };
        foreach (var c in story.Trackers.Clocks.Where(c => c.PortentsDelivered > 0 || c.IsFull))
            summary.Clocks.Add(new EndingClock { Id = c.Id, Name = c.Name, Segments = c.Segments, Filled = Math.Clamp(c.Filled, 0, c.Segments), Consequence = c.IsFull ? c.ConsequenceAtFull : "" });
        return summary;
    }

    /// <summary>Applies a pending level-up with the class defaults (or the given choices).</summary>
    public CommandOutcome LevelUp(string creatureId, LevelUpChoices? choices = null) => Run(_ =>
    {
        if (!IsPartyMember(creatureId)) return "Only party members level up.";
        var c = State.Creatures[creatureId];
        if (!Progression.CanLevelUp(Packs.Rules, c)) return $"{c.Name} has not earned a level yet.";
        if (Ctx.Encounter is { Over: false }) return "Not during combat.";
        var errors = Progression.LevelUp(Packs.Rules, c, choices ?? new LevelUpChoices(), Ctx);
        return errors.Count > 0 ? string.Join(" ", errors) : null;
    });

    /// <summary>Brings the whole party to a level with the class defaults: an adventure begun by experienced heroes, or a rehearsal of a class.</summary>
    public CommandOutcome RaiseParty(int level)
    {
        var last = new CommandOutcome { Ok = true };
        foreach (string id in State.PartyIds.ToList())
            while (State.Creatures[id] is { ClassId: not null } c && c.Level < Math.Min(level, Packs.Rules.Tables.XpThresholds.Count))
            {
                c.Xp = Math.Max(c.Xp, Packs.Rules.XpForLevel(c.Level + 1));
                last = LevelUp(id);
                if (!last.Ok) return last;
            }
        return last;
    }

    /// <summary>Changes equipment. Slots: main_hand, off_hand, shield, armor. A null item empties the slot. In combat it follows the action economy.</summary>
    public CommandOutcome Equip(string creatureId, string? itemId, string slot) => Run(_ =>
    {
        if (!IsPartyMember(creatureId)) return "Only party members can be equipped.";
        var c = State.Creatures[creatureId];
        if (c.Form is { } worn) return Lang == "es" ? $"{c.Name} no tiene manos ahora mismo." : $"{c.Name} has no hands in the shape of a {worn.Name.ToLowerInvariant()}.";
        if (Ctx.Encounter is { Over: false })
        {
            if (!c.PlayerControlled) return $"{c.Name} is not yours to command.";
            var r = CombatEngine.Execute(Ctx, new CombatCommand { Type = CommandType.Equip, ActorId = creatureId, ItemId = itemId, Option = slot });
            if (!r.Ok) return r.Error;
            AdvanceCombat();
            return null;
        }
        if (slot is not ("main_hand" or "off_hand" or "shield" or "armor")) return "Slots: main_hand, off_hand, shield, armor.";
        if (itemId is not null)
        {
            if (c.ItemCount(itemId) <= 0) return $"{c.Name} does not carry that.";
            bool weapon = Packs.Rules.Weapons.ContainsKey(itemId);
            bool armor = Packs.Rules.Armor.TryGetValue(itemId, out var a);
            bool isShield = armor && (a!.Id == "shield" || a.Category == "shield");
            if (slot is "main_hand" or "off_hand" && !weapon) return "Only a weapon goes in a hand.";
            if (slot == "shield" && !isShield) return "That is not a shield.";
            if (slot == "armor" && (!armor || isShield)) return "That is not body armor.";
        }
        string? previous;
        switch (slot)
        {
            case "main_hand": previous = c.Equipped.MainHand; c.Equipped.MainHand = itemId; break;
            case "off_hand": previous = c.Equipped.OffHand; c.Equipped.OffHand = itemId; break;
            case "shield": previous = c.Equipped.Shield; c.Equipped.Shield = itemId; break;
            default: previous = c.Equipped.Armor; c.Equipped.Armor = itemId; break;
        }
        Emit(new GameEvent(RuleEvents.EquipmentChanged, $"{c.Name} {(itemId is null ? $"puts away {previous}" : $"readies {itemId}")}.", c.Id)
            .With("slot", slot).With("item", itemId).With("previous", previous));
        return null;
    });

    /// <summary>Uses a consumable or usable rulepack item (a potion, a healer's kit) on the user or on a target within reach.</summary>
    public CommandOutcome UseItem(string creatureId, string itemId, string? targetId = null) => Run(outcome =>
    {
        if (!IsPartyMember(creatureId)) return "Only party members use items this way.";
        var c = State.Creatures[creatureId];
        var target = targetId is null ? c : Ctx.Find(targetId);
        if (target is null || target.LocationId != State.CurrentLocationId) return "That target is not here.";
        if (Ctx.Encounter is { Over: false })
        {
            if (!c.PlayerControlled) return $"{c.Name} is not yours to command.";
            var r = CombatEngine.Execute(Ctx, new CombatCommand { Type = CommandType.Utilize, ActorId = creatureId, ItemId = itemId, TargetId = target.Id });
            if (!r.Ok) return r.Error;
            AdvanceCombat();
            return null;
        }
        if (target.Id != c.Id && target.Pos.DistanceFeet(c.Pos) > 5 && !IsPartyMember(target.Id)) return $"{target.Name} is out of reach.";
        string? error = Items.Use(Ctx, c, itemId, target);
        if (error is null) return null;
        if (c.ItemCount(itemId) > 0 && Packs.Rules.Items.TryGetValue(itemId, out var item))
        {
            // The item exists but has no fixed mechanical use: that is a question for the DM.
            outcome.Escalate = Lang == "es" ? $"Uso {item.Name}." : $"I use my {item.Name}.";
            return null;
        }
        return error;
    });

    /// <summary>Hands rulepack items from one party member to another.</summary>
    public CommandOutcome Give(string fromId, string toId, string itemId, int qty = 1) => Run(_ =>
    {
        if (!IsPartyMember(fromId) || !IsPartyMember(toId)) return "Both must be party members. Giving to anyone else is something to tell the DM.";
        if (Ctx.Encounter is { Over: false }) return "Not during combat.";
        var from = State.Creatures[fromId];
        var to = State.Creatures[toId];
        if (qty <= 0) return "Give at least one.";
        if (itemId == "coins_cp")
        {
            if (from.CoinsCp < qty) return $"{from.Name} does not have that much.";
            from.CoinsCp -= qty; to.CoinsCp += qty;
            Emit(new GameEvent(SessionEvents.CoinsTransferred, $"{from.Name} gives {FormatCoins(qty)} to {to.Name}.", fromId, toId).With("cp", qty).With("from", fromId).With("to", toId));
            return null;
        }
        if (Ids.Is(itemId, Ids.Item))
        {
            if (Story.Facts.LiveValue(itemId, Predicates.HeldBy) != fromId) return $"{from.Name} does not hold that.";
            CanonWriter.SetState(Story, itemId, Predicates.HeldBy, toId, null, NewEventIdSafe());
        }
        else
        {
            if (from.ItemCount(itemId) < qty) return $"{from.Name} does not have {qty} of that.";
            Unequip(from, itemId, qty);
            from.RemoveItem(itemId, qty);
            to.AddItem(itemId, qty);
        }
        string name = ItemName(itemId);
        Emit(new GameEvent(SessionEvents.ItemTransferred, $"{from.Name} gives {name} to {to.Name}.", fromId, toId)
            .With("item_id", itemId).With("name", name).With("qty", qty).With("from", fromId).With("to", toId));
        return null;
    });

    /// <summary>Puts a living party member at the head of the marching order.</summary>
    public CommandOutcome SetLeader(string creatureId) => Run(_ =>
    {
        if (!IsPartyMember(creatureId)) return "Only a party member can lead.";
        State.PartyIds.Remove(creatureId);
        State.PartyIds.Insert(0, creatureId);
        return null;
    });

    internal string ItemName(string itemId)
    {
        if (Packs.Rules.Items.TryGetValue(itemId, out var item)) return item.Name;
        return Story.Register.Get(itemId)?.Name ?? itemId;
    }

    /// <summary>Clears equipment slots that would point at items no longer carried.</summary>
    internal static void Unequip(Creature c, string itemId, int removing)
    {
        if (c.ItemCount(itemId) - removing > 0) return;
        if (c.Equipped.MainHand == itemId) c.Equipped.MainHand = null;
        if (c.Equipped.OffHand == itemId) c.Equipped.OffHand = null;
        if (c.Equipped.Shield == itemId) c.Equipped.Shield = null;
        if (c.Equipped.Armor == itemId) c.Equipped.Armor = null;
    }
}
