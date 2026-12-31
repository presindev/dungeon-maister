using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules;
using DmGame.Actors;
using DmGame.Actors.Vfx;
using DmGame.Audio;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

/// <summary>
/// Plays committed engine events in order: walking, blows with their hit moment, damage numbers, conditions,
/// deaths, spells, doors, item and XP toasts, combat banners, sounds. It never decides anything: every number and
/// outcome is read from the event.
/// </summary>
public sealed class EventPlayer(WorldScene world)
{
    int _round = 1;
    string _turnOwner = "";
    string? _lastCaster;
    /// <summary>Automation hook: called at the hit moment of an attack (to take a mid-swing screenshot).</summary>
    public Func<Task>? OnHitMoment { get; set; }

    GameHud Hud => world.Hud;
    AudioDirector Audio => world.Audio;

    static int Int(JsonObject d, string key, int fallback = 0) { try { return d[key] is { } n ? n.GetValue<int>() : fallback; } catch { return fallback; } }
    static bool Flag(JsonObject d, string key) { try { return d[key] is { } n && n.GetValue<bool>(); } catch { return false; } }
    static string Str(JsonObject d, string key, string fallback = "") { try { return d[key] is { } n ? n.GetValue<string>() : fallback; } catch { return fallback; } }
    static GridPos? Pos(JsonNode? n) { try { return n is JsonObject o && o["x"] is { } x && o["y"] is { } y ? new GridPos(x.GetValue<int>(), y.GetValue<int>()) : null; } catch { return null; } }

    static List<GridPos> PathOf(GameEvent e)
    {
        var list = new List<GridPos>();
        if (e.Data["path"] is JsonArray arr) foreach (var n in arr) if (Pos(n) is { } p) list.Add(p);
        if (list.Count == 0) { if (Pos(e.Data["from"]) is { } f) list.Add(f); if (Pos(e.Data["to"]) is { } t) list.Add(t); }
        else if (Pos(e.Data["from"]) is { } from && list[0] != from) list.Insert(0, from);
        return list;
    }

    ActorView? Actor(string? id) => id != null && world.Actors.TryGetValue(id, out var a) ? a : null;

    string Name(string? id)
    {
        if (id is null) return "";
        var v = world.View;
        return v.Party.FirstOrDefault(p => p.Sheet.Id == id)?.Sheet.Name ?? v.Creatures.FirstOrDefault(c => c.Id == id)?.Name ?? Actor(id)?.DisplayName ?? "";
    }

    Task Wait(float seconds) => Motion.Wait(world, seconds);

    /// <summary>Plays one batch. <paramref name="after"/> is the view after the events (used to create actors that appear in it).</summary>
    public async Task Play(IReadOnlyList<GameEvent> events, SceneView after)
    {
        if (events.Count == 0 || world.Level == null) return;
        if (after.LocationId != world.View.LocationId) return;   // travelled: the new place is shown by the view sync
        try
        {
            // Anyone who shows up during these events starts where their first step starts.
            var firstFrom = new Dictionary<string, GridPos>();
            foreach (var e in events) if (e.Type == RuleEvents.Moved && e.ActorId is { } id && !firstFrom.ContainsKey(id) && Pos(e.Data["from"]) is { } f) firstFrom[id] = f;
            foreach (var c in after.Creatures)
                if (!world.Actors.ContainsKey(c.Id)) world.EnsureActor(c.Id, c.Name, ActorLooks.For(c), firstFrom.GetValueOrDefault(c.Id, c.Pos), c.Attitude);
            foreach (var p in after.Party)
                if (!world.Actors.ContainsKey(p.Sheet.Id)) world.EnsureActor(p.Sheet.Id, p.Sheet.Name, ActorLooks.ForParty(p), firstFrom.GetValueOrDefault(p.Sheet.Id, p.Sheet.Pos), "party");
            bool combatNow = world.View.Combat is not null || events.Any(e => e.Type == RuleEvents.CombatStarted);
            if (!combatNow) world.UpdateFog(after);

            for (int i = 0; i < events.Count; i++)
            {
                var e = events[i];
                if (!e.Public) continue;
                bool inCombat = world.View.Combat is not null || _combatLive;
                if (inCombat) Log(e);
                switch (e.Type)
                {
                    case RuleEvents.Moved:
                    {
                        if (!inCombat)
                        {
                            var group = new List<GameEvent> { e };
                            while (i + 1 < events.Count && events[i + 1].Type == RuleEvents.Moved) group.Add(events[++i]);
                            await Task.WhenAll(group.Select(m => Move(m, false)));
                        }
                        else await Move(e, true);
                        break;
                    }
                    case RuleEvents.AttackRolled:
                    {
                        var damage = new List<GameEvent>();
                        for (int j = i + 1; j < events.Count; j++)
                        {
                            var n = events[j];
                            if (n.Type is RuleEvents.AttackRolled or RuleEvents.TurnStarted or RuleEvents.TurnEnded or RuleEvents.SpellCast or RuleEvents.Moved) break;
                            if (n.Type == RuleEvents.DamageApplied && n.TargetId == e.TargetId) damage.Add(n);
                        }
                        foreach (var d in damage) _handled.Add(d.Seq);
                        await Attack(e, damage);
                        break;
                    }
                    case RuleEvents.DamageApplied:
                        if (_handled.Remove(e.Seq)) { if (inCombat) { } break; }
                        Sfx(e);
                        Actor(e.TargetId)?.PlayHit();
                        Float(e);
                        await Wait(0.35f);
                        break;
                    case RuleEvents.HealApplied:
                        Sfx(e);
                        Actor(e.TargetId)?.Flash(new Color(0.4f, 1f, 0.6f), 0.6f);
                        Float(e);
                        await Wait(0.3f);
                        break;
                    case RuleEvents.SaveRolled:
                    case RuleEvents.EffectResisted:
                        Float(e);
                        await Wait(0.25f);
                        break;
                    case RuleEvents.CheckRolled:
                        break;   // the presenter shows the roll itself (and the event text carries the DC, which the player may have switched off)
                    case RuleEvents.ConditionApplied:
                    case RuleEvents.ConditionRemoved:
                    {
                        string cond = Str(e.Data, "condition").ToLowerInvariant();
                        if (ActorConditions.Known.Contains(cond)) Actor(e.TargetId)?.SetConditionVisual(cond, e.Type == RuleEvents.ConditionApplied);
                        if (cond == "prone") Actor(e.TargetId)?.SetProne(e.Type == RuleEvents.ConditionApplied);
                        Sfx(e);
                        Float(e);
                        await Wait(0.25f);
                        break;
                    }
                    case RuleEvents.CreatureDowned:
                    case RuleEvents.CreatureDied:
                    {
                        var a = Actor(e.TargetId);
                        if (a is { IsDead: false })
                        {
                            Sfx(e);
                            string kind = world.KindOf(e.TargetId ?? "");
                            _ = a.Die(kind is "zombie" or "ghoul" or "shadow" || kind.StartsWith("skeleton", StringComparison.Ordinal));
                            if (!world.IsParty(e.TargetId ?? "")) Hud.World.RemoveNameplate(e.TargetId!);
                            await Wait(0.7f);
                        }
                        break;
                    }
                    case RuleEvents.CreatureRevived:
                    case RuleEvents.CreatureStabilized:
                        if (e.Type == RuleEvents.CreatureRevived) Actor(e.TargetId)?.Revive();
                        Note(e.TargetId, e.Type == RuleEvents.CreatureRevived ? (Loc.Language == "es" ? "En pie" : "Up again") : (Loc.Language == "es" ? "Estable" : "Stable"));
                        break;
                    case RuleEvents.DeathSaveRolled:
                        Note(e.ActorId, (Loc.Language == "es" ? "Salvación de muerte " : "Death save ") + Int(e.Data, "natural"));
                        Audio.PlaySfx("heartbeat");
                        await Wait(0.6f);
                        break;
                    case RuleEvents.SpellCast:
                        await Cast(e);
                        break;
                    case RuleEvents.ActionUsed:
                    {
                        string action = Str(e.Data, "action");
                        if (action is not ("attack" or "")) { Note(e.ActorId, Loc.Has("combat.action." + action) ? Loc.T("combat.action." + action) : Title(action)); Sfx(e); await Wait(0.35f); }
                        break;
                    }
                    case RuleEvents.FeatureUsed:
                    case RuleEvents.ItemUsed:
                    case RuleEvents.ImprovisedResolved:
                    {
                        string name = Str(e.Data, "name", Str(e.Data, "label"));
                        if (name.Length > 0) Note(e.ActorId, name);
                        Sfx(e);
                        if (Str(e.Data, "action") == "breath_weapon" && Actor(e.ActorId) is { } dragon) { await Breathe(dragon, e, events, i); break; }
                        if (Str(e.Data, "action") == "lands_aid" && Actor(e.TargetId ?? e.ActorId) is { } amid)
                            VfxLibrary.Play(amid.GetParent(), "vines", new VfxParams { Origin = amid.GlobalPosition, Target = amid.GlobalPosition, Color = new Color(1f, 0.8f, 0.35f), Scale = 1.5f });
                        if (e.Type == RuleEvents.ItemUsed && Actor(e.ActorId) is { } drinker) _ = drinker.PlayAction(ActionKind.Drink);
                        await Wait(0.45f);
                        break;
                    }
                    case RuleEvents.ShapeChanged:
                    {
                        string form = Str(e.Data, "form");
                        string kind = Str(e.Data, "state") == "taken" ? ActorLooks.ForBeast(form)
                            : (after.Party.Find(p => p.Sheet.Id == e.ActorId) ?? world.View.Party.Find(p => p.Sheet.Id == e.ActorId)) is { } self ? ActorLooks.ForOwnBody(self) : "";
                        Sfx(e);
                        var hook = OnHitMoment; OnHitMoment = null;
                        if (kind.Length > 0 && e.ActorId is { } who) await world.ChangeShape(who, kind);
                        if (hook != null) await ShotAfter(hook, 0.12f);
                        await Wait(0.6f);
                        break;
                    }
                    case RuleEvents.SummonChanged:
                    {
                        string kind = Str(e.Data, "summon"), owner = e.ActorId ?? "";
                        if (Str(e.Data, "state") == "ended") { world.EndSummon(owner, kind); Sfx(e); break; }
                        if (Pos(e.Data["pos"]) is not { } at) break;
                        Sfx(e, world.Level?.CellToWorld(at));
                        switch (Str(e.Data, "state"))
                        {
                            case "created": world.Summon(owner, kind, at); await Wait(0.5f); break;
                            case "moved": if (world.Level is { } l) world.Rig.FocusOn(l.CellToWorld(at), 0.35f); await world.MoveSummon(owner, kind, at); break;
                            case "strikes":
                            {
                                var hook = OnHitMoment; OnHitMoment = null;
                                world.SummonStrikes(owner, kind, at, Actor(e.TargetId));
                                if (hook != null) await ShotAfter(hook, 0.12f);
                                await Wait(0.3f);
                                break;
                            }
                        }
                        break;
                    }
                    case RuleEvents.ReactionTaken:
                        // a spell cast as a reaction shows its own name a moment later
                        if (!events.Skip(i + 1).Take(3).Any(n => n.Type == RuleEvents.SpellCast && n.ActorId == e.ActorId)) Note(e.ActorId, Title(Str(e.Data, "reaction")));
                        await Wait(0.3f);
                        break;
                    case RuleEvents.StoodUp:
                        Actor(e.ActorId)?.SetProne(false);
                        break;
                    case RuleEvents.CombatStarted:
                        _combatLive = true; _round = 1;
                        Hud.Log.SetModel(new CombatLogVm(new List<CombatLogEntryVm>()));
                        Hud.Banner.Play(new CombatBannerVm(Loc.Language == "es" ? "¡Combate!" : "Combat!", Loc.Language == "es" ? "Tirad iniciativa" : "Roll for initiative", "start"), 1.3f);
                        Audio.PlayStinger("danger");
                        Audio.SetMusicMood("combat", 0.7f);
                        foreach (var a in world.Actors.Values) if (!a.IsDead) a.InCombat = true;
                        await Wait(1.3f);
                        break;
                    case RuleEvents.RoundStarted:
                        _round = Int(e.Data, "round", _round);
                        break;
                    case RuleEvents.TurnStarted:
                    {
                        _turnOwner = Name(e.ActorId);
                        _lastCaster = null;
                        if (Hud.Mode == HudMode.Combat) Hud.Initiative.Advance(e.ActorId ?? "", _round);
                        if (Actor(e.ActorId) is { } a && !a.IsDead)
                        {
                            world.Rig.FocusOn(a.GlobalPosition, 0.45f);
                            bool mine = world.IsParty(e.ActorId!);
                            if (mine) { Hud.Banner.Play(new CombatBannerVm(_turnOwner, Loc.Language == "es" ? "Tu turno" : "Your turn", "turn"), 0.8f); UiServices.PlaySound("combat.turn"); }
                            await Wait((mine ? 0.5f : 0.45f) * world.App.Settings.EnemyTurnScale);
                        }
                        break;
                    }
                    case RuleEvents.CombatEnded:
                    {
                        _combatLive = false;
                        string outcome = Str(e.Data, "outcome");
                        bool won = outcome == "victory", lost = outcome == "defeat";
                        int xp = Int(e.Data, "xp_each");
                        Hud.Banner.Play(new CombatBannerVm(won ? (Loc.Language == "es" ? "Victoria" : "Victory") : lost ? (Loc.Language == "es" ? "Derrota" : "Defeat") : (Loc.Language == "es" ? "El combate termina" : "The fight is over"),
                            xp > 0 ? $"+{xp} XP" : "", won ? "victory" : lost ? "defeat" : "turn"), 1.8f);
                        Audio.SetMusicMood(won ? "victory" : lost ? "defeat" : "explore_calm", 0.5f);
                        foreach (var a in world.Actors.Values) a.InCombat = false;
                        world.Rig.Recenter();
                        await Wait(1.6f);
                        break;
                    }
                    case SessionEvents.Milestone:
                        Hud.Toasts.Push(new ToastVm(ToastKind.Thread, Loc.Language == "es" ? "Hito de la historia" : "Story milestone", Str(e.Data, "reason")));
                        Audio.PlayStinger("quest");
                        break;
                    case RuleEvents.XpAwarded:
                        if (world.View.PlayerId == e.ActorId || world.View.Party.Count == 1)
                        {
                            Hud.Toasts.Push(new ToastVm(ToastKind.Info, $"+{Int(e.Data, "amount")} XP", Adapters.Notice(e.Text)));
                            if (Actor(e.ActorId) is { } a) Hud.Floating.Spawn(a.AimPoint + Vector3.Up * 0.6f, new FloatingTextVm(FloatingTextKind.Xp, Int(e.Data, "amount")));
                            Audio.PlaySfx("xp.gain");
                        }
                        break;
                    case RuleEvents.LevelUp:
                        Audio.PlayStinger("level_up");
                        break;
                    case RuleEvents.InspirationChanged:
                        if (Flag(e.Data, "has")) { Hud.Toasts.Push(new ToastVm(ToastKind.Inspiration, Loc.Language == "es" ? "Inspiración heroica" : "Heroic Inspiration", Str(e.Data, "reason"))); Audio.PlayStinger("quest"); }
                        break;
                    case RuleEvents.RestFinished:
                        Hud.Toasts.Push(new ToastVm(ToastKind.Info, Adapters.Notice(e.Text)));
                        break;
                    case SessionEvents.ObjectChanged:
                    {
                        string id = Str(e.Data, "object_id", e.TargetId ?? "");
                        if (e.Data["state"] is JsonObject state && world.Level is { } level)
                        {
                            if (state["open"] is { } open) { level.SetDoorOpen(id, open.GetValue<string>() == "true"); if (Actor(e.ActorId) is { } who) _ = who.PlayAction(ActionKind.Interact); }
                            if (state["lit"] is { } lit) level.SetObjectLit(id, lit.GetValue<string>() == "true");
                        }
                        Sfx(e, world.Level?.ObjectNode(id)?.GlobalPosition);
                        await Wait(0.25f);
                        break;
                    }
                    case SessionEvents.FerryCrossed: await Ferry(e); break;
                    case SessionEvents.ItemTransferred:
                    {
                        string to = Str(e.Data, "to");
                        int qty = Int(e.Data, "qty", 1);
                        if (world.IsParty(to)) { Hud.Toasts.Push(new ToastVm(ToastKind.Item, Str(e.Data, "name") + (qty > 1 ? $" ×{qty}" : ""), Adapters.Notice(e.Text))); if (Actor(to) is { } taker) _ = taker.PlayAction(ActionKind.PickUp); }
                        else Hud.Toasts.Push(new ToastVm(ToastKind.Info, Adapters.Notice(e.Text)));
                        Sfx(e);
                        break;
                    }
                    case SessionEvents.CoinsTransferred:
                        Hud.Toasts.Push(new ToastVm(ToastKind.Item, Adapters.Notice(e.Text)));
                        Sfx(e);
                        break;
                    case SessionEvents.AttitudeChanged:
                    {
                        string to = Str(e.Data, "to");
                        Note(e.ActorId ?? e.TargetId, Loc.Has("world.attitude." + to) ? Loc.T("world.attitude." + to) : Title(to));
                        if (to == "hostile") Audio.PlayStinger("danger");
                        break;
                    }
                    case SessionEvents.CompanionJoined:
                    case SessionEvents.CompanionLeft:
                        Hud.Toasts.Push(new ToastVm(ToastKind.Info, Adapters.Notice(e.Text)));
                        Audio.PlayStinger("quest");
                        break;
                    case SessionEvents.TrapTriggered:
                        world.Rig.Shake(0.5f);
                        Sfx(e);
                        break;
                    case SessionEvents.TrapSpotted:
                        Hud.Toasts.Push(new ToastVm(ToastKind.Info, Adapters.Notice(e.Text)));
                        Audio.PlayStinger("discovery");
                        break;
                    case SessionEvents.CreatureSpawned:
                        if (Actor(e.ActorId) is { } spawned) { spawned.Flash(new Color(1, 1, 1), 0.4f); world.Rig.FocusOn(spawned.GlobalPosition, 0.5f); await Wait(0.5f); }
                        break;
                    case SessionEvents.CreatureLeft:
                        if (Actor(e.ActorId) is { } leaving) { _ = leaving.Dissolve(0.8f); await Wait(0.5f); }
                        break;
                    case SessionEvents.Checkpoint:
                        break;
                }
            }
        }
        catch (Exception ex) { GD.PushError("[game] event player: " + ex); }
        _handled.Clear();
    }

    bool _combatLive;
    readonly HashSet<long> _handled = new();

    static string Title(string id) => string.IsNullOrEmpty(id) ? "" : char.ToUpperInvariant(id[0]) + id[1..].Replace('_', ' ');

    void Log(GameEvent e)
    {
        try { if (Adapters.LogEntry(world.Host.Session, e, _round, _turnOwner) is { } entry) Hud.Log.Append(entry); }
        catch (Exception ex) { GD.Print("[game] log entry: " + ex.Message); }
    }

    void Float(GameEvent e, Vector3? at = null)
    {
        var vm = Adapters.Floating(e);
        if (vm is null) return;
        var a = Actor(e.TargetId ?? e.ActorId);
        if (a is null && at is null) return;
        Hud.Floating.Spawn(at ?? a!.GlobalPosition + new Vector3(0, a.Height * 0.95f, 0), vm);
    }

    void Note(string? actorId, string text)
    {
        if (Actor(actorId) is { } a && text.Length > 0) Hud.Floating.Spawn(a.GlobalPosition + new Vector3(0, a.Height + 0.2f, 0), new FloatingTextVm(FloatingTextKind.Note, 0, "", false, text));
    }

    void Sfx(GameEvent e, Vector3? point = null, bool impactHandled = false)
    {
        try
        {
            string targetKind = world.KindOf(e.TargetId ?? "");
            var ctx = new SfxContext { TargetArmour = EventSfxMap.ArmourOf(targetKind), TargetVoice = EventSfxMap.VoiceOf(targetKind), ImpactHandled = impactHandled };
            var plan = EventSfxMap.Map(e, ctx);
            Audio.PlayPlan(plan, Actor(e.ActorId)?.GlobalPosition, Actor(e.TargetId)?.GlobalPosition, point);
        }
        catch (Exception ex) { GD.Print("[game] sfx: " + ex.Message); }
    }

    async Task Move(GameEvent e, bool combat)
    {
        var a = Actor(e.ActorId);
        var path = PathOf(e);
        if (a is null || path.Count == 0) return;
        string mode = Str(e.Data, "mode", "walk");
        if (mode == "teleport" || path.Count < 2 || a.IsDead) { a.SetCell(path[^1]); return; }
        if (a.Cell != path[0]) a.SetCell(path[0]);
        if (combat && !world.IsParty(e.ActorId!)) world.Rig.FocusOn(world.Level!.CellToWorld(path[^1]), 0.5f);
        await a.MoveAlong(path, MoveKind.Jog);
    }

    /// <summary>The raft goes over: aboard, across with everyone standing on it, and off at the landing.</summary>
    async Task Ferry(GameEvent e)
    {
        if (world.Level is not { } level || level.ObjectNode(Str(e.Data, "object_id")) is not { } raft || Pos(e.Data["from"]) is not { } from || Pos(e.Data["to"]) is not { } to) return;
        var start = raft.GlobalPosition;
        var shift = new Vector3((to.X - from.X) * World.LevelView.Cell, 0, (to.Y - from.Y) * World.LevelView.Cell);
        var way = shift.Normalized();
        var beside = new Vector3(-way.Z, 0, way.X);
        var aboard = new List<(ActorView Actor, GridPos Off)>();
        if (e.Data["riders"] is JsonObject riders)
            foreach (var (id, cells) in riders)
                if (Actor(id) is { } a && cells is JsonArray { Count: 2 } two && Pos(two[1]) is { } off) aboard.Add((a, off));
        var deck = start + Vector3.Up * World.ProcProps.RaftDeck;
        // the leader forward, the others behind, two and two
        await Task.WhenAll(aboard.Select((r, i) => r.Actor.MoveAlong(new[]
        {
            deck - way * 2.7f + beside * (i % 2 == 0 ? 0.5f : -0.5f),
            deck + way * (1.5f - 1.4f * ((i + 1) / 2)) + beside * (i == 0 ? 0f : i % 2 == 0 ? 0.8f : -0.8f),
        }, MoveKind.Walk)));
        foreach (var (a, _) in aboard) _ = a.FaceTowards(a.GlobalPosition + way * 5f);
        float seconds = Mathf.Clamp(shift.Length() / 1.5f, 2.5f, 9f);
        if (aboard.Count == 0) seconds *= 0.6f;
        double clock = 0;
        var at = start;
        while (clock < seconds && GodotObject.IsInstanceValid(raft) && raft.IsInsideTree())
        {
            await raft.ToSignal(raft.GetTree(), SceneTree.SignalName.ProcessFrame);
            if (!GodotObject.IsInstanceValid(raft)) return;
            clock += raft.GetProcessDeltaTime();
            float t = Mathf.Clamp((float)(clock / seconds), 0, 1);
            var next = start + shift * Mathf.SmoothStep(0, 1, t) + Vector3.Up * (0.035f * Mathf.Sin((float)clock * 1.9f) * Mathf.Sin(t * Mathf.Pi));
            foreach (var (a, _) in aboard) if (GodotObject.IsInstanceValid(a)) a.GlobalPosition += next - at;
            raft.GlobalPosition = at = next;
        }
        await Task.WhenAll(aboard.Select(r => r.Actor.MoveAlong(new[] { r.Off }, MoveKind.Walk)));
    }


    async Task Attack(GameEvent e, List<GameEvent> damage)
    {
        var attacker = Actor(e.ActorId);
        var target = Actor(e.TargetId);
        bool hit = Flag(e.Data, "hit"), crit = Flag(e.Data, "crit");
        bool ranged = Str(e.Data, "kind") == "ranged";
        bool spell = e.Data["spell_id"] is not null, fists = Flag(e.Data, "unarmed");
        bool done = false;
        void Impact()
        {
            if (done) return;
            done = true;
            Sfx(e);
            if (target is null) return;
            if (hit)
            {
                target.PlayHit();
                if (crit) world.Rig.Shake(0.45f);
                float lift = 0;
                foreach (var d in damage) { Sfx(d, null, true); Float(d, target.GlobalPosition + new Vector3(0, target.Height * 0.95f + lift, 0)); lift += 0.35f; }
            }
            else if (damage.Any(d => Int(d.Data, "amount") > 0))
            {
                // A miss that still hurts (graze, a cantrip's half): the word for it, and what it cost.
                target.PlayHit();
                foreach (var d in damage) { Sfx(d, null, true); Float(d, target.GlobalPosition + new Vector3(0, target.Height * 0.95f, 0)); }
                Hud.Floating.Spawn(target.GlobalPosition + new Vector3(0, target.Height * 0.95f + 0.45f, 0), new FloatingTextVm(FloatingTextKind.Note, 0, "", false, Loc.Language == "es" ? "Rozado" : "Graze"));
            }
            else
            {
                target.PlayDodge();
                Hud.Floating.Spawn(target.GlobalPosition + new Vector3(0, target.Height * 0.95f, 0), new FloatingTextVm(FloatingTextKind.Miss));
            }
            if (attacker != null && !ranged && !spell) { if (fists) ActorVfxBridge.Punch(attacker, target, hit); else ActorVfxBridge.Slash(attacker, target, hit); }
        }
        if (attacker is null || target is null || attacker.IsDead) { Impact(); await Wait(0.3f); return; }
        world.Rig.FocusOn((attacker.GlobalPosition + target.GlobalPosition) * 0.5f, 0.35f);
        if (world.IsParty(e.ActorId!) && !spell)
        {
            try
            {
                int natural = Int(e.Data, "natural"), total = Int(e.Data, "total");
                var roll = new RollVm("attack", natural, null, RollMode.Normal, new[] { new ModifierVm(Str(e.Data, "name", "Attack"), total - natural) }, total, null,
                    hit ? (crit ? RollOutcome.CriticalSuccess : RollOutcome.Success) : (natural == 1 ? RollOutcome.CriticalFailure : RollOutcome.Failure), false, "AC", "", $"{attacker.DisplayName} · {Str(e.Data, "name", "Attack")}");
                world.Audio.PlaySfx("dice.roll");
                await Hud.Dice.PlayRollCompact(roll, 0.5f);
            }
            catch (Exception ex) { GD.Print("[game] compact roll: " + ex.Message); }
        }
        if (spell && _lastCaster == e.ActorId) { Impact(); await Wait(0.35f); return; }
        await attacker.FaceTowards(target.GlobalPosition, 0.2f);
        async void AtHit()
        {
            if (ranged && !spell) ActorVfxBridge.Shot(attacker, target, Impact); else Impact();
            if (OnHitMoment is { } hook) { OnHitMoment = null; await hook(); }
        }
        if (spell) await attacker.Cast(target.AimPoint, Str(e.Data, "spell_id"), 0.3f, null, AtHit);
        else await attacker.Attack(target.GlobalPosition, ranged ? AttackKind.Ranged : fists ? AttackKind.Unarmed : AttackKind.Melee, AtHit);
        if (!done) { await Wait(0.25f); Impact(); }
        await Wait(0.2f);
    }

    async Task ShotAfter(Func<Task> hook, float seconds) { await Wait(seconds); await hook(); }

    static readonly Dictionary<string, Color> BreathColours = new()
    {
        ["acid"] = new("9adf3a"), ["cold"] = new("a8dcff"), ["fire"] = new("ff8a30"), ["lightning"] = new("7aa8ff"), ["poison"] = new("5fae3a"),
    };

    /// <summary>A dragonborn's breath: a cone in the colour of their ancestor, toward the first creature it reaches.</summary>
    async Task Breathe(ActorView dragon, GameEvent e, IReadOnlyList<GameEvent> events, int at)
    {
        var target = Actor(e.TargetId);
        for (int k = at + 1; target is null && k < events.Count; k++)
            if (events[k].Type == RuleEvents.SaveRolled) target = Actor(events[k].ActorId) is { } a && a != dragon ? a : Actor(events[k].TargetId);
        Vector3 point = target?.GlobalPosition ?? dragon.GlobalPosition + dragon.Facing * 3f;
        world.Rig.FocusOn((dragon.GlobalPosition + point) * 0.5f, 0.35f);
        string kind = Str(e.Data, "feature").Replace("breath_", "");
        var hook = OnHitMoment; OnHitMoment = null;
        VfxLibrary.Play(dragon.GetParent(), "burning_hands", new VfxParams
        {
            Origin = dragon.GlobalPosition, Target = point, Color = BreathColours.GetValueOrDefault(kind, BreathColours["fire"]).Darkened(0.55f), Scale = 0.8f,
            OriginHeight = dragon.Height * 0.9f, TargetHeight = (target?.Height ?? 1.7f) * 0.5f,
        });
        if (hook != null) await ShotAfter(hook, 0.45f);
        await Wait(0.6f);
    }

    async Task Cast(GameEvent e)
    {
        var caster = Actor(e.ActorId);
        if (caster is null) return;
        string spell = Str(e.Data, "spell");
        Vector3 point = caster.GlobalPosition + caster.Facing * 2f;
        if (e.Data["targets"] is JsonArray targets && targets.Count > 0 && Actor(targets[0]?.GetValue<string>()) is { } first) point = first == caster ? caster.GlobalPosition : first.AimPoint;
        else if (Pos(e.Data["point"]) is { } p && world.Level != null) point = world.Level.CellToWorld(p);
        Note(e.ActorId, Str(e.Data, "name", Title(spell)));
        Sfx(e, point);
        world.Rig.FocusOn((caster.GlobalPosition + point) * 0.5f, 0.35f);
        _lastCaster = e.ActorId;
        var hook = OnHitMoment; OnHitMoment = null;
        Task? shot = null;
        await caster.Cast(point, spell, 0.45f, onRelease: () => { if (hook != null) shot = ShotAfter(hook, 0.22f); });
        if (shot != null) await shot;
        await Wait(0.15f);
    }
}
