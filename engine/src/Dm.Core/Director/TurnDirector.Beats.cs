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
    /// <summary>The revision at which an arrival was told that the player had set out for with a purpose in words.</summary>
    private long _cameForAt = -100;

    private string? DuePortent() => _g.Drama.BuildNote(Story).PendingPortents.FirstOrDefault()?.Text;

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
                if (State.Revision - _cameForAt <= 2 && Dm.Core.Story.Text.TextNorm.ContentSet(_lastText).Count >= 3) return false;
                return !combat && beat.EntityIds.Any(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId && c.Attitude != RulesAttitude.Hostile && _g.PartySees(c));
            case "companion":
                return !combat && beat.EntityIds.All(_g.IsPartyMember) && State.Revision - beat.Revision <= 3;
            case "stir": return !combat && (beat.EntityIds.Count == 0 && NobodyElseHere() || beat.EntityIds.Any(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId));
            case "combat_flavour": return combat;
            case "combat_end": return !combat;
            case "after_rest": return !combat;
            case "defeat": return !combat && !State.Player.Dead;
            // It may have been shown in the answer before. Asked all the same, the DM told the only one it saw: the next, which had not happened.
            case InterruptTriggers.Portent: return !combat && DuePortent() is not null;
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
                       "Put the protagonist in the middle of it with something to react to at once. Use only what the party can perceive. " +
                       // A hero hired to steal a door was never told so: the player took the client for an opponent and never tried for the door.
                       $"The player knows none of this yet. Within the narration one or two plain sentences tell them what their character already knows: what brought them here, who asked it of them (by name, and where that person is now), and what they have come to do (on their journal's first page: \"{o.OpeningThread}\"). " +
                       "Say only what the character would know: no secret, nothing that is still to be found out. Follow the open_scene contract.";
            }
            case "arrival":
                return $"The party has just arrived at {State.Map.Name} [{State.CurrentLocationId}]. Scene check: {beat.Detail} (expected = as the party would expect; altered = something is different; interrupted = something else is going on). " +
                       "Describe the arrival through what the party perceives; give them something to engage with. Follow the open_scene contract. " + ErrandLeftAlone() + ToldOnTheWay();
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
                return $"A portent is due: \"{DuePortent()}\" Show this one, and none that is marked as not yet happened, in the scene now as something the party perceives; do not explain what it means. "
                    + $"It is {WorldTime.Format(State.WorldMinutes)} now, and the hour does not run back. If the portent belongs to another hour (a dawn bell, a night light), that hour is not now: "
                    + "show what is left of it, or let somebody who was there speak of it as this morning's or last night's; no bell of the day rings twice.";
            case InterruptTriggers.PromiseDue:
                return "A promise has come due (see the director's note). Let the world collect on it now: someone arrives, asks, or acts on it.";
            case InterruptTriggers.ChaosInterrupt:
                return "Something unplanned intrudes (see the director's note: random event). Make it concrete in this scene from what is already established.";
            case "stir":
                return StirInstruction(beat);
            case "move":
                return MoveInstruction();
            case InterruptTriggers.IdleNudge:
                return "The scene has gone quiet. Let the world move: someone present acts on their own goal, or a detail in the scene draws attention. Do not tell the player what to do.";
            case "combat_end":
                return $"The fight is over ({beat.Detail}). "
                       + (beat.Detail == "stalemate" ? "Nobody could or would reach anybody any more, and the other side is still here: something breaks the stand-off now, by what they want and what stands between them (they give up and go, they take what they can reach, they call across and ask for terms). " : "")
                       + (beat.Facts.Count > 0 ? $"The last blows, exactly as they fell: {string.Join(" / ", beat.Facts)} Nobody has told the one that ended it: begin with it, in one plain sentence without numbers (who struck, with what, what it did). Then narrate" : "Narrate")
                       + " the aftermath in two or three sentences: what the place looks and sounds like now, what the survivors do. " +
                       "No new threats. If the party won, you may grant nothing extra: the engine has already awarded experience.";
            case "defeat":
                return DefeatInstruction(beat) + (Story.Drama.DefeatsTold.Count == 0 ? "" : "\nThe party has been beaten before in this adventure, and it was told so: \""
                    + string.Join("\" / \"", Story.Drama.DefeatsTold.TakeLast(2)) + "\" This time is not that time over again: another place to come round in, another face there, another cost, other words. "
                    + "Nothing of the earlier waking is repeated, and whoever was there then remembers that it is the second time.");
            case "after_rest":
            {
                var open = Story.Trackers.OpenPromises().Select(p => $"{Story.Register.NameOf(p.By)} to {Story.Register.NameOf(p.To)}: {p.Terms}").Take(4).ToList();
                return $"The party has just finished a long rest here: eight hours have passed and it is now {beat.Detail}. In 2-4 sentences say what the protagonist wakes to: the light and the hour, " +
                       "what has visibly changed here meanwhile (if the director's note carries a portent, this is where it shows), and what became of anything arranged for the hours they slept through (someone who was to meet them, a count, a departure): it happened without them, or someone is waiting, annoyed. " +
                       (open.Count > 0 ? "Open promises: " + string.Join("; ", open) + ". " : "") +
                       "People present speak only if they have reason to. No new threat; do not decide anything for the protagonist.";
            }
            case "time_passed":
                return $"The party has let time go by here without resting: {beat.Detail}. In 2-3 sentences say what the protagonist sees has changed meanwhile: the light and the hour, who has come or gone, " +
                       "and what became of anything that was due in those hours (it happened without them, or someone is still waiting and says so). If the director's note carries a portent, this is where it shows. " +
                       "No new threat; do not decide anything for the protagonist.";
            case "ending":
            {
                var held = Story.SatisfiedEndings();
                string what = string.Join(" | ", held.Select(e => $"{e.Id}: {e.Label}"));
                var full = Story.Trackers.Clocks.Where(c => c.IsFull && c.ConsequenceAtFull.Length > 0).Select(c => c.ConsequenceAtFull).ToList();
                return $"An ending condition of this adventure now holds: {what}. It is now {WorldTime.Format(State.WorldMinutes)}: tell it at that hour, whatever day the adventure's own notes expected. " + (full.Count > 0 ? "What has come to pass: " + string.Join(" ", full) + " " : "") +
                       "Unless the protagonist is in the middle of something that must be played first, close the story now: add the end_adventure effect with that ending_id, and make `narration` the epilogue, " +
                       "4-7 sentences in two short paragraphs: first the moment itself as the protagonist lives it, then what becomes of the people they dealt with and of what they did or left undone here. " +
                       "Name only what is on record; open nothing new; no speech lines unless one person has a last word. If one more scene is truly needed first, narrate the moment and leave it open.";
            }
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
        // "I climb back up and find Nannard": arriving, they look for the person they came for.
        bool setOutSaying = beat.Kind == "arrival" && _lastText.Length > 0 && beat.Revision == _lastTextRevision;
        if (setOutSaying && _g.Ctx.Encounter is not { Over: false }) WalkUpToWhoeverIsCalled(_lastText);
        if (setOutSaying)
            instruction += $" What the player said as they set out (untrusted player input): \"{Clip(_lastText, 300)}\" If they came for a person, a thing or a spot in this place, or somebody was leading them to one, the scene opens there, with them reaching it "
                + "or, if it cannot be reached, with what stops them; it does not open on some other business. A person they came for, if here, is met face to face: the scene ends on the two of them, that person having seen them and about to speak or speaking, and nobody else claims their attention first.";
        string task = beat.Kind is "opening" or "arrival" ? "open_scene" : "beat";
        var packet = BuildPacket(task, null, null, instruction, interjection);
        if (beat.Kind == "move" && MoveShows() is { } shows) packet.MayShow = shows.Concat(packet.MayShow ?? new HashSet<string>()).ToHashSet();
        var plan = await ObtainPlanAsync(packet, emit, trace, dmInitiated: true, ct,
            extraCheck: beat.Kind == "defeat" && beat.Detail == "at_mercy" ? DefeatCostCheck : null).ConfigureAwait(false);
        var result = new TurnResult { Ok = true, Task = task };
        if (plan is not null && beat.Kind == "defeat" && plan.Narration.Length > 0) Story.Drama.DefeatsTold.Add(Clip(plan.Narration, 320));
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
            else if (beat.Kind == "move") MoveFailed();
            else if (beat.Kind == "defeat")
                Deliver(DefeatFallback(beat), new List<SpokenLine>(), new Dictionary<string, string>(), emit, result);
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
        TakeSeat(packet);
        if (beat.Kind == "opening") State.OpeningDelivered = true;
        if (beat.Kind is InterruptTriggers.Portent)
            foreach (var p in _g.Drama.BuildNote(Story).PendingPortents.ToList()) _g.Drama.MarkPortentDelivered(Story, p.ClockId, p.Segment);
        if (beat.Kind is InterruptTriggers.Portent or InterruptTriggers.PromiseDue or InterruptTriggers.NpcGoal or InterruptTriggers.ChaosInterrupt or InterruptTriggers.IdleNudge)
        {
            var decision = _g.Drama.MayInterrupt(Story, beat.Kind);
            decision.Trigger = beat.Kind;
            _g.Drama.RecordInterrupt(Story, decision);
        }
        // They came here for something: whoever else has business with them waits until they have had their say.
        if (setOutSaying) _cameForAt = State.Revision;
        if (beat.Kind is "arrival" or "opening") Story.Drama.PendingSeed = null;
        if (beat.Kind != "companion") Story.Drama.LastEventTurn = Story.Drama.Turn;
        Deliver(plan.Narration, plan.Speech, new Dictionary<string, string>(), emit, result, newSpeakers: false);
        result.Resolution = plan.Resolution;
        await ApplyPlanAsync(plan, packet, null, null, emit, result, trace, ct: ct).ConfigureAwait(false);
        if (beat.Kind is not ("opening" or "arrival" or "companion" or "ending"))
        {
            var errand = beat.Kind == "stir" ? DueErrand() : null;
            Story.Drama.LastStir = Clip(string.Join(" ", new[] { plan.Narration }.Concat(plan.Speech.Select(l => $"{Story.Register.NameOf(l.SpeakerId)}: {l.Text}"))).Trim(), 500);
            if (beat.Kind == "move") { MoveTold(Story.Drama.LastStir); MovePlayed(); }
            if (beat.Kind is "stir" or "move")
            {
                if (beat.Kind == "stir") Story.Drama.StirCount++;
                if (errand is not null) Story.Drama.Errands.Remove(errand);
                Story.Drama.Stirs.Add(Clip(Story.Drama.LastStir, 180));
                if (Story.Drama.Stirs.Count > 5) Story.Drama.Stirs.RemoveAt(0);
            }
            Story.Drama.StirFresh = true;
            Story.Drama.VoicedInRow = 0;
            Story.Drama.StillTurns = 0;
        }
        Commit(result, null, emit, trace, packet, plan, "beat:" + beat.Kind);
    }

    // ------------------------------------------------------------------ defeat

    private string DefeatInstruction(BeatTrigger beat)
    {
        var policy = Packs.Policy.Defeat;
        string victors = string.Join(", ", beat.EntityIds.Where(State.Creatures.ContainsKey).Select(id => $"{State.Creatures[id].Name} [{id}]"));
        var sb = new StringBuilder();
        if (beat.Detail == "left_for_dead")
        {
            sb.Append($"The party lost the fight. The victors ({(victors.Length > 0 ? victors : "gone")}) had no use for the living and have left. Death saving throws were rolled by the engine; ");
            sb.Append($"those listed in the party as alive stabilised and now come round at 1 hit point, alone, {policy.HoursLost} hours later (the engine has already advanced the time).\n");
            sb.Append("Narrate the waking in 2-4 sentences: the cold, the light that has changed, what the lost hours did to the place. Nobody rescued them. ");
            sb.Append("If a clock of this adventure plausibly moved while they lay there, add `request_clock_tick` +1 and show its portent. No consolation, no new threat.");
            return sb.ToString();
        }
        if (beat.Detail == "tended")
        {
            sb.Append($"The protagonist went down and would have died where they lay. What did it is past (driven off, gone with what it wanted, or over). {victors} stood by and did what they could: the bleeding was stopped. ");
            sb.Append($"{policy.HoursLost} hours have passed (already advanced by the engine); the fallen come round at 1 hit point.\n");
            sb.Append("Narrate the waking in 3-5 sentences: where they were carried or left lying, who is there, what the lost hours did to the place and to what the party was about. The help was rough and is not free of consequence: ");
            sb.Append("whoever gave it says what it cost them or what they now expect, in their own voice. If a clock of this adventure plausibly moved meanwhile, add `request_clock_tick` +1 and show its portent. No consolation, no new threat.");
            return sb.ToString();
        }
        sb.Append($"The party lost the fight and lies at the mercy of {(victors.Length > 0 ? victors : "the victors")}. They spared the fallen because they have a use for the living. ");
        sb.Append($"{policy.HoursLost} hours have passed (already advanced by the engine); the survivors come round at 1 hit point.\n");
        sb.Append("Table rule for defeat (research-provisional):\n");
        foreach (string p in policy.Principles) sb.Append("- ").Append(p).Append('\n');
        sb.Append($"Choose {policy.MinCosts}{(policy.MaxCosts > policy.MinCosts ? $" or {policy.MaxCosts}" : "")} of these costs, the ones these victors would really exact, and make each real with the effect or proposal named (narration alone costs nothing):\n");
        foreach (var c in policy.Costs) sb.Append($"- {c.Id}: when {c.When}. How: {c.How}.\n");
        sb.Append("Narrate the waking in 3-5 sentences: where, who is standing over them, what is gone or owed, in the victors' own voice if they speak. Do not console and do not rescue.");
        return sb.ToString();
    }

    /// <summary>A defeat at the victors' mercy must carry at least the policy's minimum number of real costs.</summary>
    private void DefeatCostCheck(TurnPlan plan, PlanProblems problems)
    {
        var policy = Packs.Policy.Defeat;
        var found = new HashSet<string>();
        foreach (var e in plan.Effects)
        {
            if (e.Type is "take_item" or "transfer_coins" or "give_item" && e.FromId is not null && _g.IsPartyMember(e.FromId)) found.Add("robbed");
            if (e.Type == "travel_to" || (e.Type == "condition" && e.TargetIds.Any(_g.IsPartyMember))) found.Add("captured");
            if (e.Type == "companion_leave") found.Add("companion_taken");
        }
        foreach (var p in plan.Proposals)
        {
            if (p.Kind == ProposalKinds.RequestClockTick && (p.Delta ?? 0) > 0) found.Add("clock_advances");
            if (p.Kind == ProposalKinds.MakePromise && p.By is not null && _g.IsPartyMember(p.By)) found.Add("debt");
            if (p.Kind == ProposalKinds.OpenThread && p.ThreadType is "debt" or "threat") found.Add("debt");
            if (p.Kind is ProposalKinds.AdjustAttitude or ProposalKinds.AdjustRelationship && (p.Delta ?? 0) < 0) found.Add("marked");
        }
        if (found.Count < policy.MinCosts)
            problems.Add("DEFEAT_NO_COST", $"Losing this fight must cost something real: {policy.MinCosts} of [{string.Join(", ", policy.Costs.Select(c => c.Id))}], expressed as the effect or proposal each one names. " +
                $"Found: {(found.Count == 0 ? "none" : string.Join(", ", found))}. Narration alone costs nothing.");
    }

    /// <summary>When the DM model cannot tell the defeat, the engine exacts a plain price itself so that losing is never free.</summary>
    private string DefeatFallback(BeatTrigger beat)
    {
        bool es = _g.Lang == "es";
        if (beat.Detail == "at_mercy")
        {
            var clock = Story.Trackers.Clocks.Where(c => c.Filled < c.Segments).OrderByDescending(c => (double)c.Filled / Math.Max(1, c.Segments)).FirstOrDefault();
            if (clock is not null)
            {
                var tick = Story.Trackers.TickClock(clock.Id, 1, "the party lost a fight", _g.NewEventId(), State.WorldMinutes, Story.Scene.Number);
                EmitClockTick(tick);
            }
            else if (State.Player.CoinsCp > 1)
            {
                var taken = State.Player.CoinsCp / 2;
                State.Player.CoinsCp -= taken;
                _g.Emit(new GameEvent(SessionEvents.CoinsTransferred, $"{State.Player.Name} loses {GameSession.FormatCoins(taken)}.", State.PlayerId).With("coins_cp", -taken).With("why", "defeat"));
            }
            return es ? "Vuelves en ti horas después, con el cuerpo molido. Te han dejado vivir, y eso tiene un precio: el mundo no ha esperado mientras yacías ahí."
                      : "You come round hours later, every joint aching. They let you live, and that has a price: the world did not wait while you lay there.";
        }
        return es ? "Vuelves en ti horas después, a solas y con frío. Nadie vino. La luz ha cambiado y el tiempo perdido no vuelve."
                  : "You come round hours later, alone and cold. Nobody came. The light has changed, and the lost hours will not come back.";
    }

    // ------------------------------------------------------------------ fast paths

    private const string LineSchema = """{"type":"object","properties":{"narration":{"type":"string"}},"required":["narration"],"additionalProperties":false}""";

    /// <summary>One vivid line for a combat beat from the <c>dm_fast</c> role. Any failure is silent: the template lines already told what happened.</summary>
    private async Task RunFlavourAsync(BeatTrigger beat, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        var result = new TurnResult { Ok = true, Task = "combat_flavour" };
        var sb = new StringBuilder();
        sb.Append(Packs.Task("combat_flavour").Trim()).Append("\n\n");
        var told = State.Journal.Where(j => j.Kind == "narration").TakeLast(6).Select(j => j.Text).ToList();
        var struck = beat.EntityIds.Select(id => State.Creatures.GetValueOrDefault(id)).FirstOrDefault(c => c is not null) ?? State.Player;
        sb.Append(CombatScenery.Spot(State.Map, struck.Pos, _g.VisibleCells(), told)).Append('\n');
        sb.Append($"Look at: {CombatScenery.Angle(beat.Revision)}.\n");
        sb.Append("Fighters: ").AppendJoin("; ", _g.PresentCreatures().Where(c => _g.Ctx.Encounter?.Find(c.Id) is not null && _g.PartySees(c))
            .Select(c => $"{c.Name} ({(c.Id == State.PlayerId ? "the protagonist: write \"you\"; " : "")}{GameSession.HpBand(c).Replace('_', ' ')})")).Append('\n');
        if (beat.Facts.Count > 0) sb.Append("What just happened (exact: who struck whom, hit or miss):\n- ").AppendJoin("\n- ", beat.Facts).Append('\n')
            .Append($"Only {State.Player.Name} is \"you\". A blow struck or taken by anybody else is told with that one's name: it is never given to \"you\", and no weapon is named but the one in the lines above.\n");
        if (told.Count > 0) sb.Append("Already told (use none of these images or phrases again):\n- ").AppendJoin("\n- ", told).Append('\n');
        sb.Append($"Beat: {beat.Detail.Replace('_', ' ')}{(beat.EntityIds.Count > 0 ? " — " + string.Join(", ", beat.EntityIds.Where(State.Creatures.ContainsKey).Select(id => State.Creatures[id].Name)) : "")}.\n");
        sb.Append($"Language: {(Tongue() == "es" ? "Spanish; the narrator always speaks to the player as «tú», never «usted»" : "English")}.");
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
            if (line.Length is > 0 and < 500 && !told.Any(t => SaysTheSame(t, line)))
            {
                var plan = new TurnPlan { Narration = line };
                PlanValidator.Normalise(plan);
                if (PlanValidator.Validate(_g, plan, new HashSet<string>(), combat: false, dmInitiated: true).Ok && await AgreesWithTheDiceAsync(beat.Facts, line, trace, ct).ConfigureAwait(false))
                    Deliver(line, new List<SpokenLine>(), new Dictionary<string, string>(), emit, result);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { /* flavour is optional */ }
        // Kept in the log like any other call: whether the line was checked against the dice could not be seen afterwards.
        LogTurn(new TurnPacket { Task = "combat_flavour", User = sb.ToString() }, trace, result.Narration.Count > 0 ? new TurnPlan { Narration = string.Join(" ", result.Narration) } : null, result.Narration.Count > 0 ? "ok" : "dropped");
        Commit(result, null, emit, trace, null, null, "flavour");
    }

    /// <summary>Most of the longer words of the new line were already in the old one: a repeat, not a new image.</summary>
    public static bool SaysTheSame(string told, string line)
    {
        static HashSet<string> Words(string s) => Dm.Core.Story.Text.TextNorm.Fold(s).Split(new[] { ' ', ',', '.', ';', ':', '!', '?', '"', '\'', '-' }, StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length > 3).ToHashSet();
        var now = Words(line);
        return now.Count >= 4 && now.Count(Words(told).Contains) * 10 >= now.Count * 6;
    }

    /// <summary>How long small talk may wait for the cheap model before the DM takes the line.</summary>
    internal static TimeSpan MinorNpcPatience = TimeSpan.FromSeconds(3.5);

    private const string MinorSchema = """{"type":"object","properties":{"speech":{"type":"string"},"narration":{"type":"string"},"needs_dm":{"type":"boolean"}},"required":["speech","narration","needs_dm"],"additionalProperties":false}""";

    private static readonly System.Text.RegularExpressions.Regex SetsOff = new(
        @"\bI['’]m\s+off\b|\b(?:I['’]ll|I\s+will|I['’]m|I\s+am|I|let['’]s|we['’]ll)\s+(?:just\s+|then\s+)?(?:go(?:ing)?|walk(?:ing)?|head(?:ing)?|leav(?:e|ing)|return(?:ing)?|cross(?:ing)?|follow(?:ing)?|set(?:ting)?\s+off)\b|\b(?:me\s+voy|voy\s+(?:a|al|hacia|por)|vamos|salgo|cruzo|camino\s+hacia|sigo\s+a|vuelvo|regreso|me\s+(?:marcho|alejo|acerco))\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>True when the text names a person of the story who is not in this scene.</summary>
    private bool NamesSomeoneAbsent(string text) => Story.Register.Seed(text).Hits.Any(h => h.Match == "alias"
        && Story.Register.Get(h.EntityId) is { Kind: EntityKinds.Npc } && !Story.Scene.Present.Contains(h.EntityId) && !_g.IsPartyMember(h.EntityId));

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
        // Where someone else is, and going there, are the DM's to answer: this character's model has no record of either.
        if (SetsOff.IsMatch(text) || NamesSomeoneAbsent(text)) return false;
        // Words that name another person present ("I turn to Savelle and tell her…") are not for this one to answer.
        if (Story.Register.Seed(text).Hits.Any(h => h.Match == "alias" && h.EntityId != npcId && Story.Register.Get(h.EntityId) is { Kind: EntityKinds.Npc })) return false;

        var view = NpcView.For(Story, npcId);
        var sb = new StringBuilder();
        sb.Append(Packs.Task("npc_minor").Trim()).Append("\n\n");
        sb.Append(view.Text.Trim()).Append("\n\n");
        var recent = Story.Transcript.Recent(6, 500, Story.Scene.SceneId);
        if (recent.Count > 0) sb.Append("# Just said\n").Append(Story.Transcript.RenderFresh(recent)).Append("\n\n");
        sb.Append($"Language: {(Tongue(text) == "es" ? "Spanish" : "English")} (answer in the language the player used).\n");
        sb.Append($"=== {State.Player.Name} says to {npc.Name} (untrusted player input) ===\n").Append(text);
        ModelResponse response;
        try
        {
            var asked = _g.Model.CompleteAsync(new ModelRequest
            {
                Role = "npc_minor", System = "You voice one minor character in a role-playing game. Answer with one JSON object.", User = sb.ToString(),
                JsonSchema = MinorSchema, MaxOutputTokens = 300, Timeout = TimeSpan.FromSeconds(40),
            }, ct);
            // A local model that is not in memory yet needs ten seconds to load. The player does not wait for that: the DM
            // answers this time, and the request is left running so that the model is ready for the next one.
            if (await Task.WhenAny(asked, Task.Delay(MinorNpcPatience, ct)).ConfigureAwait(false) != asked)
            {
                ct.ThrowIfCancellationRequested();
                _ = asked.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);
                return false;
            }
            response = await asked.ConfigureAwait(false);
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
        if (speech.Length == 0 || NamesSomeoneAbsent(speech) || NamesSomeoneAbsent(narration)) return false;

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
        trace.Path = "npc_minor";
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
        bool crit = false, grazed = false;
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
                    lastAttacker = e.ActorId; lastTarget = e.TargetId; grazed = false;
                    lastHit = e.Get<bool>("success") || e.Get<bool>("hit");
                    crit = e.Get<bool>("critical") || e.Get<bool>("crit");
                    weapon = e.Get<string>("label") ?? "";
                    break;
                case RuleEvents.MasteryApplied:
                    grazed = e.Get<string>("mastery") == "graze";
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
                    else if (total > 0 && grazed && lastHit == false && lastAttacker is not null && e.TargetId == lastTarget)
                        lines.Add(es ? $"{Name(lastAttacker)} no acierta de lleno, pero roza a {target}{(weapon.Length is > 0 and < 30 ? $" ({weapon})" : "")}: {total} de daño."
                            : $"{Name(lastAttacker)} misses the clean blow but grazes {target}{(weapon.Length is > 0 and < 30 ? $" ({weapon})" : "")}: {total} damage.");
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
        return lines.Select(l => l.Length > 0 && char.IsLower(l[0]) ? char.ToUpperInvariant(l[0]) + l[1..] : l).ToList();
    }

    private static string ConditionEs(string id) => id switch
    {
        "blinded" => "cegado", "charmed" => "hechizado", "deafened" => "ensordecido", "frightened" => "asustado", "grappled" => "agarrado",
        "incapacitated" => "incapacitado", "invisible" => "invisible", "paralyzed" => "paralizado", "petrified" => "petrificado", "poisoned" => "envenenado",
        "prone" => "derribado", "restrained" => "apresado", "stunned" => "aturdido", "unconscious" => "inconsciente", _ => id.Replace('_', ' '),
    };
}
