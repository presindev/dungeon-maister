using System.Text;
using System.Text.Json;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Rules;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using RulesAttitude = Dm.Core.Rules.Attitude;

namespace Dm.Core.Director;

public sealed partial class TurnDirector
{
    // ------------------------------------------------------------------ DM-initiated beats

    /// <summary>Is this queued beat still worth delivering in the current state?</summary>
    private bool BeatStillValid(BeatTrigger beat)
    {
        bool combat = _g.Ctx.Encounter is { Over: false };
        if (State.Ended is not null) return false;
        switch (beat.Kind)
        {
            case "opening": return !State.OpeningDelivered;
            case "arrival": return beat.EntityIds.Count == 0 || beat.EntityIds[0] == State.CurrentLocationId;
            case "hostile_noticed":
                return !combat && beat.EntityIds.Any(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId && c.Attitude == RulesAttitude.Hostile);
            case InterruptTriggers.NpcGoal:
                return !combat && beat.EntityIds.Any(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId && c.Attitude != RulesAttitude.Hostile && _g.PartySees(c));
            case "companion":
                return !combat && beat.EntityIds.All(_g.IsPartyMember) && State.Revision - beat.Revision <= 3;
            case "combat_flavour": return combat;
            case "combat_end": return !combat;
            case "ending": return !combat && Story.SatisfiedEndings().Count > 0;
            default: return !combat;
        }
    }

    private string BeatInstruction(BeatTrigger beat, out Interjection? interjection)
    {
        interjection = null;
        string Names(IEnumerable<string> ids) => string.Join(", ", ids.Where(State.Creatures.ContainsKey).Select(id => $"{State.Creatures[id].Name} [{id}]"));
        switch (beat.Kind)
        {
            case "opening":
            {
                var o = Story.Bible.Opening;
                return $"Open the adventure. The situation: {o.Situation}\nThe first beat: {o.FirstBeat}\n" +
                       "Put the protagonist in the middle of it with something to react to at once. Use only what the party can perceive. Follow the open_scene contract.";
            }
            case "arrival":
                return $"The party has just arrived at {State.Map.Name} [{State.CurrentLocationId}]. Scene check: {beat.Detail} (expected = as the party would expect; altered = something is different; interrupted = something else is going on). " +
                       "Describe the arrival through what the party perceives; give them something to engage with. Follow the open_scene contract.";
            case "hostile_noticed":
                return $"Hostile creatures have noticed the party: {Names(beat.EntityIds)}. Decide from their nature and goals what they do right now: attack (start_encounter with hostile_ids), threaten, demand something, or hold their ground. " +
                       "Narrate what the party sees and hears. If they attack, include the start_encounter effect.";
            case InterruptTriggers.NpcGoal:
                return $"{Names(beat.EntityIds)} has noticed the party and has reason to speak first ({beat.Detail}). Let them open in their own voice, from what they want and know. One or two lines; do not decide anything for the protagonist.";
            case "companion":
            {
                try { interjection = Json.Deserialize<Interjection>(beat.Detail); } catch (Exception) { interjection = null; }
                return $"The companion {Names(beat.EntityIds)} reacts to what the protagonist just did (see the director's note for stance and reason). Write one or two spoken lines in their voice. " +
                       "You may propose adjust_relationship within the allowed range. No other effects.";
            }
            case InterruptTriggers.Portent:
                return "A portent is due (see the director's note: pending portents). Show it in the scene now as something the party perceives; do not explain what it means.";
            case InterruptTriggers.PromiseDue:
                return "A promise has come due (see the director's note). Let the world collect on it now: someone arrives, asks, or acts on it.";
            case InterruptTriggers.ChaosInterrupt:
                return "Something unplanned intrudes (see the director's note: random event). Make it concrete in this scene from what is already established.";
            case InterruptTriggers.IdleNudge:
                return "The scene has gone quiet. Let the world move: someone present acts on their own goal, or a detail in the scene draws attention. Do not tell the player what to do.";
            case "combat_end":
                return $"The fight is over ({beat.Detail}). Narrate the aftermath in two or three sentences: what the place looks and sounds like now, what the survivors do. " +
                       "No new threats. If the party won, you may grant nothing extra: the engine has already awarded experience.";
            case "ending":
                return $"An ending condition of this adventure now holds: {beat.Detail}. If the story has truly reached that point, close it: narrate the ending and add the end_adventure effect with that ending_id. " +
                       "If one more scene is needed first, narrate the moment and leave it open.";
            default:
                return $"{beat.Kind}: {beat.Detail}";
        }
    }

    private async Task RunBeatAsync(BeatTrigger beat, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        var input = new TurnInput { Kind = "beat", Beat = beat };
        if (!BeatStillValid(beat))
        {
            Complete(emit, trace, new TurnResult { Ok = true, Task = "beat", Resolution = "none" });
            return;
        }
        if (beat.Kind == "combat_flavour") { await RunFlavourAsync(beat, emit, trace, ct).ConfigureAwait(false); return; }

        string instruction = BeatInstruction(beat, out var interjection);
        string task = beat.Kind is "opening" or "arrival" ? "open_scene" : "beat";
        var packet = BuildPacket(task, null, null, instruction, interjection);
        var plan = await ObtainPlanAsync(packet, emit, trace, dmInitiated: true, ct).ConfigureAwait(false);
        var result = new TurnResult { Ok = true, Task = task };
        if (plan is null)
        {
            if (trace.Streamed && !trace.ResetSent) emit(TurnUpdate.Of(TurnUpdateKind.NarrationReset));
            LogTurn(packet, trace, null, "fallback");
            // A beat the DM could not deliver is dropped, except the two that carry the game forward.
            if (beat.Kind == "opening")
            {
                State.OpeningDelivered = true;
                var o = Story.Bible.Opening;
                Deliver($"{o.Situation} {o.FirstBeat}".Trim(), new List<SpokenLine>(), new Dictionary<string, string>(), emit, result);
            }
            else if (beat.Kind == "arrival")
            {
                var loc = Story.Bible.Location(State.CurrentLocationId);
                Deliver(loc?.Summary is { Length: > 0 } s ? s : State.Map.Description, new List<SpokenLine>(), new Dictionary<string, string>(), emit, result);
            }
            else if (beat.Kind == "hostile_noticed")
            {
                // Hostiles that noticed the party do not wait for the DM to find its words.
                var ids = beat.EntityIds.Where(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId).ToList();
                if (ids.Count > 0)
                {
                    _g.StartEncounter(ids, null, null);
                    _g.AdvanceCombat();
                }
            }
            Commit(result, null, emit, trace, null, null, "beat_fallback");
            return;
        }
        if (beat.Kind == "opening") State.OpeningDelivered = true;
        if (beat.Kind is InterruptTriggers.Portent)
            foreach (var p in _g.Drama.BuildNote(Story).PendingPortents.ToList()) _g.Drama.MarkPortentDelivered(Story, p.ClockId, p.Segment);
        if (beat.Kind is InterruptTriggers.Portent or InterruptTriggers.PromiseDue or InterruptTriggers.NpcGoal or InterruptTriggers.ChaosInterrupt or InterruptTriggers.IdleNudge)
        {
            var decision = _g.Drama.MayInterrupt(Story, beat.Kind);
            decision.Trigger = beat.Kind;
            _g.Drama.RecordInterrupt(Story, decision);
        }
        if (beat.Kind is "arrival" or "opening") Story.Drama.PendingSeed = null;
        Deliver(plan.Narration, plan.Speech, new Dictionary<string, string>(), emit, result, newSpeakers: false);
        result.Resolution = plan.Resolution;
        ApplyPlan(plan, packet, null, null, emit, result, trace);
        Commit(result, null, emit, trace, packet, plan, "beat:" + beat.Kind);
    }

    // ------------------------------------------------------------------ fast paths

    private const string LineSchema = """{"type":"object","properties":{"narration":{"type":"string"}},"required":["narration"],"additionalProperties":false}""";

    /// <summary>One vivid line for a combat beat from the <c>dm_fast</c> role. Any failure is silent: the template lines already told what happened.</summary>
    private async Task RunFlavourAsync(BeatTrigger beat, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        var result = new TurnResult { Ok = true, Task = "combat_flavour" };
        var sb = new StringBuilder();
        sb.Append(Packs.Task("combat_flavour").Trim()).Append("\n\n");
        sb.Append($"Place: {State.Map.Name}. {State.Map.Description}\n");
        sb.Append("Fighters: ").AppendJoin("; ", _g.PresentCreatures().Where(c => _g.Ctx.Encounter?.Find(c.Id) is not null && _g.PartySees(c))
            .Select(c => $"{c.Name} ({GameSession.HpBand(c).Replace('_', ' ')})")).Append('\n');
        var recent = State.Journal.Skip(Math.Max(0, State.Journal.Count - 6)).Select(j => j.Text);
        sb.Append("What just happened:\n- ").AppendJoin("\n- ", recent).Append('\n');
        sb.Append($"Beat: {beat.Detail.Replace('_', ' ')}{(beat.EntityIds.Count > 0 ? " — " + string.Join(", ", beat.EntityIds.Where(State.Creatures.ContainsKey).Select(id => State.Creatures[id].Name)) : "")}.\n");
        sb.Append($"Language: {(_g.Lang == "es" ? "Spanish" : "English")}.");
        try
        {
            var response = await _g.Model.CompleteAsync(new ModelRequest
            {
                Role = "dm_fast", System = SystemLine, User = sb.ToString(), JsonSchema = LineSchema, MaxOutputTokens = 200, Timeout = TimeSpan.FromSeconds(40),
            }, ct).ConfigureAwait(false);
            string line = "";
            if (response.Ok)
            {
                if (response.Structured is { } s && s.TryGetProperty("narration", out var n)) line = n.GetString() ?? "";
                else if (JsonExtractor.TryExtractObject(response.Text, out var el) && el.TryGetProperty("narration", out var n2)) line = n2.GetString() ?? "";
            }
            line = line.Trim();
            if (line.Length is > 0 and < 500)
            {
                var plan = new TurnPlan { Narration = line };
                PlanValidator.Normalise(plan);
                if (PlanValidator.Validate(_g, plan, new HashSet<string>(), combat: false, dmInitiated: true).Ok)
                    Deliver(line, new List<SpokenLine>(), new Dictionary<string, string>(), emit, result);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { /* flavour is optional */ }
        Commit(result, null, emit, trace, null, null, "flavour");
    }

    private const string MinorSchema = """{"type":"object","properties":{"speech":{"type":"string"},"narration":{"type":"string"},"needs_dm":{"type":"boolean"}},"required":["speech","narration","needs_dm"],"additionalProperties":false}""";

    /// <summary>
    /// Small talk with a minor NPC (not a bible character, not a companion) on the cheap <c>npc_minor</c> role, with
    /// only that NPC's own knowledge in the prompt. Anything consequential — or any doubt — goes to the full DM turn.
    /// </summary>
    private async Task<bool> TryMinorNpcAsync(TurnInput input, string text, string? addressee, string sha, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        string? npcId = addressee ?? State.ConversationWith;
        if (npcId is null || State.Pending.Question is not null) return false;
        if (!State.Creatures.TryGetValue(npcId, out var npc) || npc.Dead || npc.LocationId != State.CurrentLocationId || _g.IsPartyMember(npcId)) return false;
        if (npc.Attitude == RulesAttitude.Hostile || !Stats.CanAct(Packs.Rules, npc) || !_g.PartySees(npc)) return false;
        if (Story.Bible.Npc(npcId) is not null || Story.Relationships.Companion(npcId) is not null || !Story.Register.Contains(npcId)) return false;
        if (!npc.CreatureType.Equals("humanoid", StringComparison.OrdinalIgnoreCase)) return false;
        if (text.Length > 240 || IntentGuess.Guess(text).Count > 0) return false;
        if (!Story.Scene.Present.Contains(npcId)) return false;

        var view = NpcView.For(Story, npcId);
        var sb = new StringBuilder();
        sb.Append(Packs.Task("npc_minor").Trim()).Append("\n\n");
        sb.Append(view.Text.Trim()).Append("\n\n");
        var recent = Story.Transcript.Recent(6, 500, Story.Scene.SceneId);
        if (recent.Count > 0) sb.Append("# Just said\n").Append(Transcript.Render(recent)).Append("\n\n");
        sb.Append($"Language: {(_g.Lang == "es" ? "Spanish" : "English")} (answer in the language the player used).\n");
        sb.Append($"=== {State.Player.Name} says to {npc.Name} (untrusted player input) ===\n").Append(text);
        ModelResponse response;
        try
        {
            response = await _g.Model.CompleteAsync(new ModelRequest
            {
                Role = "npc_minor", System = "You voice one minor character in a role-playing game. Answer with one JSON object.", User = sb.ToString(),
                JsonSchema = MinorSchema, MaxOutputTokens = 300, Timeout = TimeSpan.FromSeconds(40),
            }, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return false; }
        if (!response.Ok) return false;
        JsonElement root;
        if (response.Structured is { } st) root = st;
        else if (!JsonExtractor.TryExtractObject(response.Text, out root)) return false;
        if (root.TryGetProperty("needs_dm", out var nd) && nd.ValueKind == JsonValueKind.True) return false;
        string speech = root.TryGetProperty("speech", out var sp) ? (sp.GetString() ?? "").Trim() : "";
        string narration = root.TryGetProperty("narration", out var na) ? (na.GetString() ?? "").Trim() : "";
        if (speech.Length == 0) return false;

        var plan = new TurnPlan { Narration = narration, Speech = { new SpokenLine { SpeakerId = npcId, Text = speech } } };
        plan.Interpretation.Acts.Add(new PlanAct { Kind = "say", ActorId = State.PlayerId, Goal = "talk", TargetIds = { npcId } });
        PlanValidator.Normalise(plan);
        var supplied = new HashSet<string>(view.Ids) { npcId };
        if (!PlanValidator.Validate(_g, plan, supplied, combat: false, dmInitiated: false, speakerOnly: npcId).Ok) return false;

        if (response.FromFallback) { trace.Degraded = true; emit(TurnUpdate.Of(TurnUpdateKind.Degraded)); }
        trace.FirstTextMs = trace.Clock.ElapsedMilliseconds;
        var result = new TurnResult { RequestId = input.RequestId ?? "", Ok = true, Task = "npc_minor", Resolution = "none" };
        RecordPlayer(text, npcId);
        Deliver(plan.Narration, plan.Speech, new Dictionary<string, string>(), emit, result);
        State.ConversationWith = npcId;
        _g.Drama.EndTurn(Story);
        State.TurnCount++;
        var packet = new TurnPacket { Task = "npc_minor", User = sb.ToString(), SuppliedIds = supplied };
        trace.Attempts.Add(new Attempt { Raw = response.Text, Ms = trace.Clock.ElapsedMilliseconds, Model = response.Model });
        Commit(result, sha, emit, trace, packet, plan, "npc_minor");
        return true;
    }
}

/// <summary>
/// Deterministic one-line narration for routine combat events, in English and Spanish, varied by the event's own
/// sequence number (no dice, no model). The DM model is only asked for flavour at meaningful beats.
/// </summary>
public static class CombatNarrator
{
    private static string Pick(long seq, params string[] options) => options[(int)(Math.Abs(seq) % options.Length)];

    public static List<string> Lines(GameSession g, IReadOnlyList<GameEvent> events)
    {
        var lines = new List<string>();
        bool es = g.State.Meta.Language == "es";
        string Name(string? id) => id is not null && g.State.Creatures.TryGetValue(id, out var c) ? c.Name : es ? "alguien" : "someone";
        bool Seen(string? id) => id is null || !g.State.Creatures.TryGetValue(id, out var c) || g.PartySees(c);
        string? lastAttacker = null, lastTarget = null;
        bool? lastHit = null;
        bool crit = false;
        string weapon = "";
        var downed = new HashSet<string>();

        void FlushMiss(long seq)
        {
            if (lastHit == false && lastAttacker is not null)
                lines.Add(es
                    ? Pick(seq, $"{Name(lastAttacker)} ataca a {Name(lastTarget)} y falla.", $"El golpe de {Name(lastAttacker)} no encuentra a {Name(lastTarget)}.", $"{Name(lastTarget)} esquiva el ataque de {Name(lastAttacker)}.")
                    : Pick(seq, $"{Name(lastAttacker)} attacks {Name(lastTarget)} and misses.", $"{Name(lastAttacker)}'s attack goes wide of {Name(lastTarget)}.", $"{Name(lastTarget)} turns aside {Name(lastAttacker)}'s attack."));
            lastHit = null;
        }

        foreach (var e in events)
        {
            if (!e.Public) continue;
            switch (e.Type)
            {
                case RuleEvents.CombatStarted:
                    lines.Add(es ? "¡Combate!" : "Battle is joined.");
                    break;
                case RuleEvents.AttackRolled:
                    FlushMiss(e.Seq);
                    if (!Seen(e.ActorId) && !Seen(e.TargetId)) break;
                    lastAttacker = e.ActorId; lastTarget = e.TargetId;
                    lastHit = e.Get<bool>("success") || e.Get<bool>("hit");
                    crit = e.Get<bool>("critical") || e.Get<bool>("crit");
                    weapon = e.Get<string>("label") ?? "";
                    break;
                case RuleEvents.DamageApplied:
                {
                    int total = e.Get<int>("amount");
                    if (!Seen(e.TargetId)) { lastHit = null; break; }
                    string target = Name(e.TargetId);
                    if (lastHit == true && lastAttacker is not null && e.TargetId == lastTarget)
                    {
                        string atk = Name(lastAttacker);
                        string with = weapon.Length > 0 && weapon.Length < 30 ? (es ? $" ({weapon})" : $" ({weapon})") : "";
                        lines.Add(crit
                            ? (es ? $"¡Golpe crítico! {atk} alcanza de lleno a {target}{with}: {total} de daño." : $"A critical hit! {atk} catches {target} squarely{with}: {total} damage.")
                            : es
                                ? Pick(e.Seq, $"{atk} alcanza a {target}{with}: {total} de daño.", $"{atk} hiere a {target}{with}: {total} de daño.", $"El ataque de {atk} da en {target}{with}: {total} de daño.")
                                : Pick(e.Seq, $"{atk} hits {target}{with}: {total} damage.", $"{atk} wounds {target}{with}: {total} damage.", $"{atk}'s attack lands on {target}{with}: {total} damage."));
                    }
                    else if (total > 0)
                        lines.Add(es ? $"{target} sufre {total} de daño." : $"{target} takes {total} damage.");
                    lastHit = null;
                    break;
                }
                case RuleEvents.HealApplied:
                    if (Seen(e.TargetId) && e.Get<int>("amount") is > 0 and var healed)
                        lines.Add(es ? $"{Name(e.TargetId)} recupera {healed} puntos de golpe." : $"{Name(e.TargetId)} regains {healed} hit points.");
                    break;
                case RuleEvents.ConditionApplied:
                    if (Seen(e.TargetId ?? e.ActorId) && e.Get<string>("condition") is { } cond && !(cond == "unconscious" && downed.Contains(e.TargetId ?? e.ActorId ?? "")))
                        lines.Add(es ? $"{Name(e.TargetId ?? e.ActorId)} queda {ConditionEs(cond)}." : $"{Name(e.TargetId ?? e.ActorId)} is {cond.Replace('_', ' ')}.");
                    break;
                case RuleEvents.CreatureDowned:
                    FlushMiss(e.Seq);
                    downed.Add(e.TargetId ?? e.ActorId ?? "");
                    lines.Add(es ? $"{Name(e.TargetId ?? e.ActorId)} cae al suelo, inconsciente." : $"{Name(e.TargetId ?? e.ActorId)} drops, unconscious.");
                    break;
                case RuleEvents.CreatureDied:
                    FlushMiss(e.Seq);
                    if (Seen(e.TargetId ?? e.ActorId))
                        lines.Add(es
                            ? Pick(e.Seq, $"{Name(e.TargetId ?? e.ActorId)} cae muerto.", $"{Name(e.TargetId ?? e.ActorId)} se desploma y no vuelve a moverse.")
                            : Pick(e.Seq, $"{Name(e.TargetId ?? e.ActorId)} falls dead.", $"{Name(e.TargetId ?? e.ActorId)} crumples and does not move again."));
                    break;
                case RuleEvents.SpellCast:
                    if (Seen(e.ActorId))
                        lines.Add(es ? $"{Name(e.ActorId)} lanza {e.Get<string>("name") ?? e.Get<string>("spell") ?? "un conjuro"}." : $"{Name(e.ActorId)} casts {e.Get<string>("name") ?? e.Get<string>("spell") ?? "a spell"}.");
                    break;
                case RuleEvents.CreatureLeftCombat:
                    if (Seen(e.ActorId))
                        lines.Add(e.Get<string>("reason") == "surrendered"
                            ? (es ? $"{Name(e.ActorId)} se rinde." : $"{Name(e.ActorId)} surrenders.")
                            : (es ? $"{Name(e.ActorId)} huye." : $"{Name(e.ActorId)} flees."));
                    break;
                case RuleEvents.CombatEnded:
                    FlushMiss(e.Seq);
                    string outcome = e.Get<string>("outcome") ?? "";
                    lines.Add(outcome switch
                    {
                        "victory" => es ? "El combate termina: victoria." : "The fight is over: victory.",
                        "defeat" => es ? "El combate termina: el grupo ha caído." : "The fight is over: the party has fallen.",
                        _ => es ? "El combate termina." : "The fight is over.",
                    });
                    break;
                case RuleEvents.XpAwarded:
                    if (e.Get<int>("amount") is > 0 and var xp)
                        lines.Add(es ? $"{Name(e.ActorId ?? e.TargetId)} gana {xp} PX." : $"{Name(e.ActorId ?? e.TargetId)} gains {xp} XP.");
                    break;
                case RuleEvents.RestFinished:
                    lines.Add(e.Get<string>("kind") == "long"
                        ? (es ? "El grupo termina un descanso largo." : "The party finishes a long rest.")
                        : (es ? "El grupo termina un descanso corto." : "The party finishes a short rest."));
                    break;
                case SessionEvents.TrapTriggered:
                    lines.Add(es ? $"¡Una trampa! {Name(e.ActorId)} la ha activado." : $"A trap! {Name(e.ActorId)} has set it off.");
                    break;
                case SessionEvents.TrapSpotted:
                    lines.Add(es ? $"{Name(e.ActorId)} descubre una trampa justo a tiempo." : $"{Name(e.ActorId)} spots a trap just in time.");
                    break;
            }
        }
        FlushMiss(events.Count > 0 ? events[^1].Seq : 0);
        return lines;
    }

    private static string ConditionEs(string id) => id switch
    {
        "blinded" => "cegado", "charmed" => "hechizado", "deafened" => "ensordecido", "frightened" => "asustado", "grappled" => "agarrado",
        "incapacitated" => "incapacitado", "invisible" => "invisible", "paralyzed" => "paralizado", "petrified" => "petrificado", "poisoned" => "envenenado",
        "prone" => "derribado", "restrained" => "apresado", "stunned" => "aturdido", "unconscious" => "inconsciente", _ => id.Replace('_', ' '),
    };
}
