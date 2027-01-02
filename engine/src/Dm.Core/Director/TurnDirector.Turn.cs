using System.Diagnostics;
using System.Text.Json;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using RollInfo = Dm.Core.Campaign.RollInfo;

namespace Dm.Core.Director;

/// <summary>What starts a Director turn.</summary>
internal sealed class TurnInput
{
    /// <summary>player | stakes | beat</summary>
    public string Kind { get; set; } = "player";
    public string Text { get; set; } = "";
    public string? AddresseeId { get; set; }
    public string? RequestId { get; set; }
    public bool Proceed { get; set; }
    public BeatTrigger? Beat { get; set; }
}

public sealed partial class TurnDirector
{
    private sealed class Attempt
    {
        public string Raw = "";
        public List<string> Problems = new();
        public long Ms;
        public string Model = "";
    }

    /// <summary>Per-turn bookkeeping that ends up in the turn log and the <see cref="TurnResult"/>.</summary>
    private sealed class TurnTrace
    {
        public Stopwatch Clock = Stopwatch.StartNew();
        public long FirstTextMs = -1;
        public List<Attempt> Attempts = new();
        public List<string> Rejections = new();
        public bool Degraded;
        public bool ResetSent;
        public bool Streamed;
        public ModelUsage Usage = ModelUsage.Empty;
        public int Repairs;
        public string Path = "";
        public long RollAtMs = -1;
        public long StakesShownMs = -1;
        public long RouteAtMs = -1;
        public List<StageTiming> Stages = new();
        public List<string> OutcomeProblems = new();
    }

    private static readonly HashSet<string> GoWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "yes", "y", "go", "go ahead", "do it", "ok", "okay", "proceed", "roll", "roll it", "i do it", "continue",
        "sí", "si", "adelante", "hazlo", "vale", "venga", "tira", "lo hago", "dale", "continúa", "continua",
    };

    private static readonly HashSet<string> NoWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "no", "n", "withdraw", "cancel", "never mind", "nevermind", "stop", "back off", "i back off", "not worth it",
        "mejor no", "cancelar", "me retiro", "déjalo", "dejalo", "no lo hago", "paso",
    };

    private static readonly System.Text.RegularExpressions.Regex OpensWithYes = new(@"^(?:yes|yeah|aye|s[ií]|do it|go ahead|adelante|hazlo|lo hago|i do it)\s*[,.;:!—–-]+\s*",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    private static readonly System.Text.RegularExpressions.Regex ChangesThePlan = new(
        @"\?|\b(?:but|if|first|before|instead|unless|wait|rather|no|not|never|don'?t|stop|leave|away|back|retreat|pero|si|primero|antes|mejor|salvo|espera|nunca|sin|me voy|retiro|aparto|dejo)\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>Reads what the player typed over an open roll card: true = roll, false = withdraw, null = something else.</summary>
    public static bool? ReadGoAhead(string text)
    {
        string t = text.Trim().TrimEnd('.', '!').Trim();
        if (GoWords.Contains(t)) return true;
        if (NoWords.Contains(t)) return false;
        // "Yes. We attack them both, now.": a clear yes, said again in the player's own words. Not when the rest changes the plan.
        var m = OpensWithYes.Match(t);
        if (m.Success && !ChangesThePlan.IsMatch(t[m.Length..]) && t[m.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= 14) return true;
        return null;
    }

    // ------------------------------------------------------------------ entry points

    /// <summary>Runs one turn and reports through <paramref name="emit"/>. Never throws: failures become a Failed update.</summary>
    internal async Task RunAsync(TurnInput input, Action<TurnUpdate> emit, CancellationToken ct)
    {
        var trace = new TurnTrace();
        try
        {
            emit(TurnUpdate.Of(TurnUpdateKind.Thinking));
            _g.DrainBackground();
            switch (input.Kind)
            {
                case "stakes": await AnswerStakesAsync(input, emit, trace, ct).ConfigureAwait(false); break;
                case "beat": await RunBeatAsync(input.Beat!, emit, trace, ct).ConfigureAwait(false); break;
                default:
                    await RunPlayerTurnAsync(input, emit, trace, ct).ConfigureAwait(false);
                    _g.QueueRunningSummary();
                    break;
            }
        }
        catch (OperationCanceledException)
        {
            _g.Ctx.Events.Clear();
            Fail(emit, trace, input, "cancelled", "The turn was cancelled.");
        }
        catch (Exception e)
        {
            _g.Ctx.Events.Clear();
            Fail(emit, trace, input, "error", $"The turn could not be resolved ({e.GetType().Name}: {e.Message}).");
        }
    }

    private HashSet<string>? _prefixWords;
    private HashSet<int>? _prefixFigures;

    /// <summary>
    /// The player named a place of this adventure and the plan takes the party to a different one: the DM is steering.
    /// Only a plain mismatch is refused; a place the player did not name is the DM's to judge.
    /// </summary>
    private void TravelProblems(TurnPlan plan, string? playerText, PlanProblems problems)
    {
        if (string.IsNullOrWhiteSpace(playerText)) return;
        var travels = plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)).Where(e => e.Type == "travel_to").ToList();
        if (travels.Count == 0) return;
        var named = PlacesNamed(playerText);
        if (named.Count == 0) return;
        foreach (var e in travels)
        {
            string? dest = EffectOps.ResolveExit(_g, e)?.ToLocationId;
            // Where no way out of here leads straight there, the first stretch of the way is the way.
            if (dest is null || named.Any(l => l.Id == dest || State.Map.Exits.All(x => x.ToLocationId != l.Id) && WayOn(dest, l.Id) is not null)) continue;
            problems.Add("TRAVEL_ELSEWHERE", $"The player said where they are going ({string.Join(", ", named.Select(l => $"{l.Name} [{l.Id}]"))}) and this plan takes the party to {Story.Register.NameOf(dest)} [{dest}] instead, which does not lead there. " +
                "Go where the player said, or, if nothing here leads there or something stops them, stay and say so in the fiction. Do not take them somewhere else.");
            return;
        }
    }

    /// <summary>The shortest way on from one place to another without coming back through here, as location ids, or null. Hidden and locked ways count, with their mark.</summary>
    private List<(string Id, bool Hidden, bool Locked)>? WayOn(string from, string to)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { from, State.CurrentLocationId };
        var queue = new Queue<List<(string Id, bool Hidden, bool Locked)>>();
        queue.Enqueue(new() { (from, false, false) });
        while (queue.TryDequeue(out var way))
        {
            if (way[^1].Id == to) return way;
            foreach (var l in Story.Bible.Locations.Where(l => !seen.Contains(l.Id)))
            {
                var door = l.Entrances.FirstOrDefault(e => e.From == way[^1].Id) ?? Story.Bible.Location(way[^1].Id)?.Entrances.FirstOrDefault(e => e.From == l.Id);
                if (door is null) continue;
                seen.Add(l.Id);
                queue.Enqueue(new(way) { (l.Id, door.Hidden, door.Locked) });
            }
        }
        return null;
    }

    /// <summary>For the DM: how to get to a place the player names that no exit of this map leads to. Travel goes stretch by stretch, and the first one is not a refusal.</summary>
    private string WaysToNamedPlaces(string? playerText)
    {
        if (string.IsNullOrWhiteSpace(playerText)) return "";
        var sb = new System.Text.StringBuilder();
        foreach (var place in PlacesNamed(playerText).Where(l => State.Map.Exits.All(x => x.ToLocationId != l.Id)).Take(2))
        {
            var ways = State.Map.Exits.Where(x => x.ToLocationId is not null).DistinctBy(x => x.ToLocationId).Select(x => WayOn(x.ToLocationId!, place.Id)).Where(w => w is not null).ToList();
            if (ways.Count == 0) continue;
            sb.Append($"{Story.Register.NameOf(place.Id)} [{place.Id}] is farther on: ").AppendJoin("; or ", ways.Select(w => string.Join(" → ", w!.Select(s => $"{Story.Register.NameOf(s.Id)} [{s.Id}]{(s.Hidden ? " (by a hidden way)" : "")}{(s.Locked ? " (locked)" : "")}"))))
                .Append(". If the player sets out for it, `travel_to` the first of these now: that is success, not a refusal. Do not stop them on the way out or tell them there is no way. If they only speak of it, nothing changes.\n");
        }
        return sb.ToString();
    }

    private List<Dm.Core.Story.Bible.BibleLocation> PlacesNamed(string playerText)
    {
        var said = System.Text.RegularExpressions.Regex.Split(Dm.Core.Story.Text.TextNorm.Fold(playerText), @"[^\p{L}\p{Nd}]+").ToHashSet();
        var named = new List<Dm.Core.Story.Bible.BibleLocation>();
        foreach (var loc in Story.Bible.Locations)
        {
            if (loc.Id == State.CurrentLocationId) continue;
            var words = System.Text.RegularExpressions.Regex.Split(Dm.Core.Story.Text.TextNorm.Fold(loc.Name), @"[^\p{L}\p{Nd}]+").Where(w => w.Length >= 4 && w is not ("great" or "gran" or "grande" or "old" or "viejo" or "vieja")).ToList();
            if (words.Count > 0 && words.All(said.Contains)) named.Add(loc);
        }
        return named;
    }

    /// <summary>Every number the DM was shown this turn: the fixed prefix, the assembled context and the player's own words.</summary>
    private HashSet<int> FiguresOnRecord(TurnPacket packet)
    {
        // The whole adventure is canon the DM may quote, whether or not this turn's context happened to carry the line.
        _prefixFigures ??= Figures.OnRecord(StablePrefix().Append(Dm.Core.Common.Json.Serialize(Story.Bible)));
        var set = Figures.OnRecord(new[] { packet.User });
        set.UnionWith(_prefixFigures);
        return set;
    }

    private void Fail(Action<TurnUpdate> emit, TurnTrace trace, TurnInput input, string code, string message)
    {
        var result = new TurnResult
        {
            RequestId = input.RequestId ?? "", Ok = false, Error = message, KeepDraft = input.Kind == "player", Degraded = trace.Degraded,
            Repairs = trace.Repairs, Rejections = trace.Rejections.Distinct().ToList(), Revision = State.Revision,
            LatencyMs = trace.Clock.ElapsedMilliseconds, FirstTextMs = trace.FirstTextMs, HasPendingBeats = _g.HasPendingBeats, View = _g.BuildView(),
        };
        if (code != "cancelled" && !result.Rejections.Contains(code)) result.Rejections.Add(code);
        emit(new TurnUpdate { Kind = TurnUpdateKind.Failed, Text = message, Result = result });
    }

    private string LostThread() => _g.Lang == "es"
        ? "El Dungeon Master pierde el hilo un momento. Nada ha cambiado: dilo otra vez, o de otra manera."
        : "The Dungeon Master loses the thread for a moment. Nothing has changed: say it again, or put it another way.";

    // ------------------------------------------------------------------ player text

    private async Task RunPlayerTurnAsync(TurnInput input, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        string text = input.Text.Trim();
        if (State.Ended is not null) { Fail(emit, trace, input, "ended", _g.Lang == "es" ? "La aventura ha terminado." : "The adventure has ended."); return; }
        if (text.Length == 0) { Fail(emit, trace, input, "empty", "Say or do something."); return; }
        if (text.Length > 2000) text = text[..2000];
        string sha = CampaignStore.Sha($"text|{text}|{input.AddresseeId}");
        if (input.RequestId is { Length: > 0 } rid && _g.Store.FindRequest(State.Meta.CampaignId, State.Meta.BranchId, rid, sha) is { } stored)
        {
            // An exact retry: return what was committed the first time; nothing is applied twice.
            var replay = Json.Deserialize<TurnResult>(stored);
            replay.Task = "replay";
            replay.View = _g.BuildView();
            replay.Revision = State.Revision;
            emit(new TurnUpdate { Kind = TurnUpdateKind.Completed, Result = replay });
            return;
        }
        input.RequestId ??= $"auto-{State.Revision}-{State.TurnCount}";

        if (State.Pending.Check is not null)
        {
            bool? go = ReadGoAhead(text);
            if (go == true) { input.Proceed = true; await AnswerStakesAsync(input, emit, trace, ct).ConfigureAwait(false); return; }
            WithdrawPending(go == false ? text : null);
            if (go == false)
            {
                var events = _g.FinishCommand();
                var done = new TurnResult { RequestId = input.RequestId, Ok = true, Task = "stakes", Outcome = "withdrawn", Events = events };
                Complete(emit, trace, done);
                return;
            }
            // Anything else is a new intention: the old attempt is dropped and this text is resolved normally.
        }

        bool combat = _g.Ctx.Encounter is { Over: false };
        if (combat && _g.Ctx.Encounter!.Pending is not null) { Fail(emit, trace, input, "reaction_pending", "Answer the reaction first."); return; }
        if (combat && _g.ActorToCommand() is null) { Fail(emit, trace, input, "not_your_turn", "It is not your turn."); return; }

        string? addressee = input.AddresseeId is { Length: > 0 } a && State.Creatures.TryGetValue(a, out var ac) && ac.LocationId == State.CurrentLocationId ? a : null;

        (_lastText, _lastTextRevision) = (text, State.Revision);
        if (!combat && addressee is null) WalkUpToWhoeverIsCalled(text);

        if (combat && TryCombatOrder(input, text, sha, emit, trace)) return;

        if (!combat && _g.Options.MinorNpcFastPath && await TryMinorNpcAsync(input, text, addressee, sha, emit, trace, ct).ConfigureAwait(false)) return;

        if (!combat && _g.Options.Cast && await TryCastAsync(input, text, addressee, sha, emit, trace, ct).ConfigureAwait(false)) return;
        Story.Drama.VoicedInRow = 0;
        Story.Drama.StirFresh = false;

        TurnPacket packet;
        TurnPlan? plan;
        if (!combat && _g.Options.LeanTalk && State.Pending.Question is null)
            (packet, plan) = await RunLeanFirstAsync(text, addressee, emit, trace, ct).ConfigureAwait(false);
        else
        {
            trace.Path = "full";
            packet = BuildPacket(combat ? "combat_turn" : "dm_turn", text, addressee, null);
            plan = await ObtainPlanAsync(packet, emit, trace, dmInitiated: false, ct,
                schema: !combat && _g.Options.LazyOutcomes ? TurnPlanSchema.JsonLazy() : null).ConfigureAwait(false);
        }
        if (plan is null)
        {
            // Safe fallback: nothing risky happens and the player's words stay in the composer.
            LogTurn(packet, trace, null, "fallback");
            var fallback = new TurnResult { RequestId = input.RequestId, Ok = false, Task = packet.Task, KeepDraft = true, Error = LostThread() };
            fallback.Narration.Add(LostThread());
            if (trace.Streamed && !trace.ResetSent) emit(TurnUpdate.Of(TurnUpdateKind.NarrationReset));
            FinishFailed(emit, trace, fallback);
            return;
        }
        if (!combat) NoteSaidToAbsent(text);
        if (!combat) foreach (var c in CalledButAway(text)) Story.Drama.SaidToBeAway[c.Id] = Story.Scene.SceneId;
        await ResolvePlanAsync(plan, packet, input, text, addressee, sha, emit, trace, ct).ConfigureAwait(false);
    }

    private void FinishFailed(Action<TurnUpdate> emit, TurnTrace trace, TurnResult result)
    {
        result.Degraded = trace.Degraded;
        result.Repairs = trace.Repairs;
        result.Rejections = trace.Rejections.Distinct().ToList();
        result.Revision = State.Revision;
        result.LatencyMs = trace.Clock.ElapsedMilliseconds;
        result.FirstTextMs = trace.FirstTextMs;
        result.Path = trace.Path; result.RollAtMs = trace.RollAtMs; result.StakesShownMs = trace.StakesShownMs; result.Stages = trace.Stages.ToList();
        result.HasPendingBeats = _g.HasPendingBeats;
        result.View = _g.BuildView();
        emit(new TurnUpdate { Kind = TurnUpdateKind.Failed, Text = result.Error, Result = result });
    }

    private void Complete(Action<TurnUpdate> emit, TurnTrace trace, TurnResult result)
    {
        result.Degraded = trace.Degraded;
        result.Repairs = trace.Repairs;
        result.Rejections = trace.Rejections.Distinct().ToList();
        result.Revision = State.Revision;
        result.LatencyMs = trace.Clock.ElapsedMilliseconds;
        result.FirstTextMs = trace.FirstTextMs;
        result.Path = trace.Path; result.RollAtMs = trace.RollAtMs; result.StakesShownMs = trace.StakesShownMs; result.Stages = trace.Stages.ToList();
        result.HasPendingBeats = _g.HasPendingBeats;
        result.View = _g.BuildView();
        emit(new TurnUpdate { Kind = TurnUpdateKind.Completed, Result = result });
    }

    private static string Clip(string text, int max) => text.Length <= max ? text.Trim() : text[..max].Trim() + "…";

    private void WithdrawPending(string? playerText)
    {
        var pending = State.Pending.Check;
        if (pending is null) return;
        State.Pending.Check = null;
        CancelPregeneration();
        _g.Emit(new GameEvent(SessionEvents.StakesWithdrawn, "The attempt is withdrawn.", pending.ActorId));
        State.Rulings.Add(new RulingRecord
        {
            Id = State.Rulings.Count + 1, Turn = Story.Drama.Turn, WorldMinutes = State.WorldMinutes, SceneId = Story.Scene.SceneId, ActorId = pending.ActorId, Intent = pending.PlayerText,
            Resolution = "check", Dc = pending.Dc, Outcome = "withdrawn",
        });
        string note = _g.Lang == "es" ? "(Se lo piensa mejor y no lo intenta.)" : "(Thinks better of it and does not try.)";
        Story.Transcript.Add("player", State.PlayerId, State.Player.Name, playerText is null ? note : $"{playerText} {note}", _g.Ctx.NextSeq, Story.Scene.SceneId, State.WorldMinutes);
    }

    // ------------------------------------------------------------------ obtaining a valid plan

    private static TurnPlan? Parse(ModelResponse response, List<string> problems)
    {
        JsonElement element;
        if (response.Structured is { } s) element = s;
        else if (!JsonExtractor.TryExtractObject(response.Text, out element))
        {
            problems.Add("[JSON_MISSING] No JSON object found in the answer. Return exactly one JSON object matching the schema.");
            return null;
        }
        try
        {
            var plan = element.Deserialize<TurnPlan>(Json.Options);
            if (plan is null) { problems.Add("[JSON_INVALID] The JSON value was null."); return null; }
            return plan;
        }
        catch (JsonException e)
        {
            problems.Add($"[JSON_INVALID] Could not read the JSON as a turn plan: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Calls the model (streamed), validates the plan and asks for up to <c>MaxRepairs</c> corrections. Returns the
    /// valid, name-substituted plan, or null when the model was unavailable or never produced a valid plan.
    /// </summary>
    internal ModelRequest RulingRequest(string user, bool talk = false) => talk ? new()
    {
        Role = "dm_lean", System = SystemLine, StablePrefix = BuildPacket("talk", "", null, null, lean: true).StablePrefix, User = user, JsonSchema = TurnPlanSchema.Lean,
        MaxOutputTokens = 1200, Timeout = TimeSpan.FromSeconds(90),
    } : new()
    {
        Role = "dm_turn", System = SystemLine, StablePrefix = BuildPacket("dm_turn", "", null, null).StablePrefix, User = user, JsonSchema = TurnPlanSchema.JsonLazy(),
        MaxOutputTokens = 2400, Timeout = TimeSpan.FromSeconds(150),
    };

    private async Task<TurnPlan?> ObtainPlanAsync(TurnPacket packet, Action<TurnUpdate> emit, TurnTrace trace, bool dmInitiated, CancellationToken ct, string role = "dm_turn",
        string? schema = null, string? leadIn = null, Action<TurnPlan, PlanProblems>? extraCheck = null)
    {
        var request = new ModelRequest
        {
            Role = role, System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = schema ?? TurnPlanSchema.Json(packet.Combat),
            MaxOutputTokens = 2400, Timeout = TimeSpan.FromSeconds(150),
        };
        request = AtTheTable(request, packet);
        var minted = new Dictionary<string, MintedName>();
        var acc = new System.Text.StringBuilder();
        int shown = 0;
        bool draftShown = false;
        ModelResponse? final = null;
        long started = trace.Clock.ElapsedMilliseconds, stageFirst = -1;
        string stageName = packet.Task is "dm_turn" or "combat_turn" ? "ruling" : packet.Task;
        await foreach (var chunk in _g.Model.StreamAsync(request, ct).ConfigureAwait(false))
        {
            if (chunk.FromFallback && !trace.Degraded)
            {
                trace.Degraded = true;
                emit(TurnUpdate.Of(TurnUpdateKind.Degraded, _g.Lang == "es" ? "El DM descansa; narra un suplente local." : "The DM is resting; a local stand-in narrates."));
            }
            if (chunk.TextDelta is { Length: > 0 } delta)
            {
                acc.Append(delta);
                string? narration = PartialJson.ReadStringField(acc.ToString(), "narration");
                if (narration is not null)
                {
                    // Hold the stream at a placeholder: its name is minted only once the plan is complete.
                    int brace = narration.IndexOf('{');
                    if (brace >= 0) narration = narration[..brace];
                    if (narration.Length > shown)
                    {
                        if (trace.FirstTextMs < 0) trace.FirstTextMs = trace.Clock.ElapsedMilliseconds;
                        if (stageFirst < 0) stageFirst = trace.Clock.ElapsedMilliseconds;
                        trace.Streamed = true;
                        emit(TurnUpdate.Of(TurnUpdateKind.NarrationDelta, narration[shown..]));
                        shown = narration.Length;
                    }
                }
            }
            if (!draftShown && schema is not null && chunk.TextDelta is { Length: > 0 } && _g.Options.EarlyStakes && StakesDraft(acc.ToString()) is { } draft)
            {
                draftShown = true;
                if (trace.StakesShownMs < 0) trace.StakesShownMs = trace.Clock.ElapsedMilliseconds;
                trace.Streamed = true;
                emit(new TurnUpdate { Kind = TurnUpdateKind.StakesDraft, Check = draft, Text = draft.Stakes });
            }
            if (chunk.Final is { } f) final = f;
        }
        AddStage(trace, stageName, final, started, stageFirst);
        if (final is null) { trace.Rejections.Add("MODEL_UNAVAILABLE"); return null; }
        if (final.FromFallback && !trace.Degraded) { trace.Degraded = true; emit(TurnUpdate.Of(TurnUpdateKind.Degraded)); }
        trace.Usage = final.Usage;

        var response = final;
        for (int attempt = 0; ; attempt++)
        {
            var record = new Attempt { Raw = response.Text, Ms = trace.Clock.ElapsedMilliseconds - started, Model = response.Model };
            trace.Attempts.Add(record);
            if (!response.Ok && response.ErrorKind != ModelErrorKind.SchemaFailure)
            {
                record.Problems.Add($"[MODEL_UNAVAILABLE] {response.ErrorKind}: {response.Error}");
                trace.Rejections.Add("MODEL_UNAVAILABLE");
                return null;
            }
            TurnPlan? plan = null;
            if (!response.Ok) record.Problems.Add("[SCHEMA] " + (response.Error ?? "The answer did not match the schema."));
            else plan = Parse(response, record.Problems);
            if (plan is not null)
            {
                PlanProblems problems;
                lock (_stateLock)
                {
                    PlanValidator.Normalise(plan);
                    if (!packet.Combat) PlanValidator.HoldTheDifficulty(_g, plan);
                    packet.SuppliedIds.UnionWith(PlanValidator.ReturningIntoPlan(_g, plan));
                    if (!packet.Combat) PlanValidator.FolkIntoPlan(_g, plan, packet.PlayerText);
                    LedgerToProposals(plan);
                    if (extraCheck is null) HoldClocks(plan);
                    if (leadIn is { Length: > 0 }) plan.LeadIn = leadIn;
                    PlanValidator.MintAndSubstitute(_g, plan, minted);
                    var ordinary = OrdinaryWords(new[] { packet.User, packet.Shown },
                        plan.Branches().SelectMany(b => b.Branch.Speech.Select(l => l.Text ?? "").Append(b.Branch.Narration).Append(b.Branch.Consequence))
                            .Concat(plan.Speech.Select(l => l.Text ?? "")).Append(plan.Narration).Append(plan.LeadIn).Append(plan.Check?.Stakes ?? "").Append(plan.Question ?? ""));
                    problems = PlanValidator.Validate(_g, plan, packet.SuppliedIds, packet.Combat, dmInitiated, ordinaryWord: ordinary, playerText: packet.PlayerText, mayShow: packet.MayShow);
                    if (_g.Options.CheckFigures && !packet.Combat) PlanValidator.FigureProblems(plan, FiguresOnRecord(packet), problems, FigureLedger());
                    if (!packet.Combat) TravelProblems(plan, packet.PlayerText, problems);
                    if (!packet.Combat) PlanValidator.SecretProblems(_g, plan, problems, packet.MayShow);
                    if (packet.Combat) CombatCostProblems(plan, problems);
                    extraCheck?.Invoke(plan, problems);
                }
                if (problems.Ok && !packet.Combat && attempt < 2)
                {
                    // The DM's own word that a loose end is paid off is read by the second reader too: one merely mentioned stays open.
                    var settling = plan.Proposals.Where(p => p.Kind == ProposalKinds.CloseThread && p.Reason == PlayerJournal.ClosedInTheTelling && p.ThreadId is not null)
                        .Select(p => (p.ThreadId!, Story.Trackers.Threads.FirstOrDefault(t => t.Id == p.ThreadId)?.Title ?? "")).Where(t => t.Item2.Length > 0).ToList();
                    var stillOpen = new HashSet<string>();
                    foreach (var (code, message) in await KeeperAsync(plan.Branches().SelectMany(b => b.Branch.Speech.Select(l => ((string?)l.SpeakerId, l.Text ?? "")).Append((null, b.Branch.Narration)))
                        .Concat(plan.Speech.Select(l => ((string?)l.SpeakerId, l.Text ?? ""))).Append((null, plan.Narration)),
                        plan.Proposals.Concat(plan.Branches().SelectMany(b => b.Branch.Proposals)).Where(p => p.SecretId is not null).Select(p => p.SecretId!), trace, ct, settling, stillOpen,
                        plan.Proposals.Where(p => p.Kind == ProposalKinds.RevealSecret && p.SecretId is not null).Select(p => p.SecretId!).ToList(), packet.PlayerText).ConfigureAwait(false))
                        problems.Add(code, message);
                    if (stillOpen.Count > 0)
                    {
                        plan.Proposals.RemoveAll(p => p.Kind == ProposalKinds.CloseThread && p.Reason == PlayerJournal.ClosedInTheTelling && stillOpen.Contains(p.ThreadId ?? ""));
                        trace.Rejections.Add("NOT_SETTLED");
                    }
                }
                if (problems.Ok) { Seated(packet, response); return plan; }
                record.Problems.AddRange(problems.Messages);
                trace.Rejections.AddRange(problems.Codes);
            }
            else trace.Rejections.Add(record.Problems.Count > 0 && record.Problems[0].StartsWith("[SCHEMA", StringComparison.Ordinal) ? "SCHEMA" : "JSON_INVALID");

            if (attempt >= _g.Options.MaxRepairs) return null;
            if (trace.Streamed && !trace.ResetSent) { trace.ResetSent = true; emit(TurnUpdate.Of(TurnUpdateKind.NarrationReset)); }
            emit(TurnUpdate.Of(TurnUpdateKind.Thinking));
            started = trace.Clock.ElapsedMilliseconds;
            trace.Repairs++;
            lock (packet.NotesWritten) packet.NotesWritten.Clear();   // written for an answer that was never given
            response = await _g.Model.CompleteAsync(Again(request, StructuredRepair.RepairSuffix(response.Text, record.Problems)), ct).ConfigureAwait(false);
            AddStage(trace, "repair", response, started, -1);
            if (response.FromFallback && !trace.Degraded) { trace.Degraded = true; emit(TurnUpdate.Of(TurnUpdateKind.Degraded)); }
        }
    }

    private void CombatCostProblems(TurnPlan plan, PlanProblems problems)
    {
        if (_g.Ctx.Encounter is not { Over: false } enc) return;
        if (plan.Cost == "action" && enc.Turn.ActionUsed)
            problems.Add("ACTION_USED", "The action for this turn is already spent. If this can be done as a bonus action or for free (a few words, a gesture), set cost accordingly; otherwise narrate that it must wait (resolution impossible, cost free, no effects).");
        if (plan.Cost == "bonus" && enc.Turn.BonusUsed)
            problems.Add("BONUS_USED", "The bonus action for this turn is already spent. Use cost action or free, or narrate that it must wait.");
        string actor = _g.ActorToCommand() ?? State.PlayerId;
        if (plan.Check is { } c && c.ActorId != actor && _g.IsPartyMember(c.ActorId))
            problems.Add("CHECK_ACTOR", $"It is {State.Creatures[actor].Name}'s turn: check.actor_id must be {actor}.");
    }

    // ------------------------------------------------------------------ resolving a valid plan

    private async Task ResolvePlanAsync(TurnPlan plan, TurnPacket packet, TurnInput input, string? playerText, string? addressee, string sha, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct = default)
    {
        var result = new TurnResult { RequestId = input.RequestId ?? "", Ok = true, Task = packet.Task == "talk" ? "dm_turn" : packet.Task, Resolution = plan.Resolution };
        bool combat = packet.Combat;
        TakeSeat(packet);

        // The player's words and the DM's lead-in are told whatever happens next.
        if (playerText is not null) RecordPlayer(playerText, addressee);
        // The lead-in was shown as soon as it was written; here it only enters the record.
        if (plan.LeadIn.Length > 0) Deliver(plan.LeadIn, new List<SpokenLine>(), new Dictionary<string, string>(), _ => { }, result);
        Deliver(plan.Narration, plan.Speech, new Dictionary<string, string>(), emit, result, newSpeakers: false);

        if (!combat && PlanValidator.GoneUpTo(_g, plan, playerText) is { } reached) _g.WalkWithin(reached.Pos);

        if (plan.Check is { } check && check.Risk == "high" && !combat && input.Kind != "beat")
        {
            // Stakes are stated and the game waits. Nothing is applied; the whole validated plan is kept for the go-ahead.
            var info = CheckInfoFor(check);
            State.Pending.Check = new PendingCheck
            {
                RequestId = result.RequestId, PlayerText = playerText ?? "", PlanJson = Json.Serialize(plan), Stakes = check.Stakes, CheckLabel = info.Label,
                Difficulty = info.Difficulty, Dc = check.Dc, ActorId = check.ActorId, SuppliedIds = packet.SuppliedIds.ToList(),
            };
            State.Pending.Question = null;
            RecordNarration(check.Stakes);
            _g.Emit(new GameEvent(SessionEvents.StakesOffered, check.Stakes, check.ActorId).With("label", info.Label).With("difficulty", info.Difficulty));
            emit(new TurnUpdate { Kind = TurnUpdateKind.StakesOffered, Text = check.Stakes, Check = info });
            result.Check = info;
            result.AwaitingStakes = true;
            if (plan.DmNotes.Length > 0) State.DmNotes = plan.DmNotes;
            State.TurnCount++;
            trace.RollAtMs = trace.Clock.ElapsedMilliseconds;
            if (trace.StakesShownMs < 0) trace.StakesShownMs = trace.RollAtMs;
            Commit(result, sha, emit, trace, packet, plan, "awaiting_stakes");
            StartPregeneration(result.RequestId, plan, playerText ?? "");
            return;
        }

        await ApplyPlanAsync(plan, packet, playerText, addressee, emit, result, trace, ct: ct).ConfigureAwait(false);
        State.TurnCount++;
        if (!combat && _g.Options.Cast && playerText is not null) BriefWhoeverIsTalking();
        if (!combat && _g.Options.Notebook && playerText is not null) Reread();
        if (!combat) { CloseIfDue(); PrepareIfDue(); }
        Commit(result, sha, emit, trace, packet, plan, result.Outcome ?? plan.Resolution);
    }

    private void RecordPlayer(string text, string? addressee)
    {
        _whispered = Whispers.IsMatch(text);
        Placed(Story.Transcript.Add("player", State.PlayerId, State.Player.Name, text, _g.Ctx.NextSeq, Story.Scene.SceneId, State.WorldMinutes)).Heard = Hearers(addressee);
        State.AddJournal("player", State.PlayerId, State.Player.Name, text);
        _g.Emit(new GameEvent(SessionEvents.PlayerText, text, State.PlayerId, addressee));
    }

    private Utterance Placed(Utterance u) { u.LocationId = State.CurrentLocationId; return u; }

    private void RecordNarration(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        Placed(Story.Transcript.Add("dm", null, "DM", text, _g.Ctx.NextSeq, Story.Scene.SceneId, State.WorldMinutes)).Heard = Hearers(null);
        State.AddJournal("narration", null, "", text);
        _g.Emit(new GameEvent(SessionEvents.Narration, text));
    }

    /// <summary>Shows narration and speech to the player and records them in transcript and journal.</summary>
    private void Deliver(string narration, List<SpokenLine> speech, Dictionary<string, string> newIds, Action<TurnUpdate> emit, TurnResult result, bool? newSpeakers = null)
    {
        // Lines spoken by someone who is only being introduced this turn wait until that someone exists, and so does
        // everything said after them: an answer is never heard before what it answers.
        if (newSpeakers is bool wantNew)
        {
            if (!wantNew)
                foreach (var l in speech) l.OnArrival = State.Creatures.TryGetValue(l.SpeakerId, out var who) && who.LocationId != State.CurrentLocationId && !_g.IsPartyMember(who.Id);
            int first = speech.FindIndex(l => l.OnArrival || l.SpeakerId.StartsWith("new:", StringComparison.Ordinal));
            if (first < 0) first = speech.Count;
            speech = wantNew ? speech.Skip(first).ToList() : speech.Take(first).ToList();
        }
        if (!string.IsNullOrWhiteSpace(narration))
        {
            RecordNarration(narration);
            result.Narration.Add(narration);
            emit(TurnUpdate.Of(TurnUpdateKind.Narration, narration));
            LearnNames(narration);
        }
        foreach (var line in speech)
        {
            line.Text = Dm.Core.Story.Text.TextNorm.StripOuterQuotes(line.Text);   // the client draws the quotation marks
            if (string.IsNullOrWhiteSpace(line.Text)) continue;
            string id = newIds.TryGetValue(line.SpeakerId, out var real) ? real : line.SpeakerId;
            string name = State.Creatures.TryGetValue(id, out var c) ? c.Name : Story.Register.NameOf(id);
            line.Text = SelfQuote.Trim(line.Text, Story.Transcript.Items.Where(u => u.Kind == "npc" && u.SpeakerId == id).TakeLast(40).Select(u => u.Text),
                Story.Transcript.Items.LastOrDefault(u => u.Kind == "player")?.Text);
            line.Text = PetOpening.Trim(line.Text, Story.Transcript.Items.Where(u => u.Kind == "npc" && u.SpeakerId == id).TakeLast(PetOpening.Rest).Select(u => u.Text),
                Story.Register.OfKind(EntityKinds.Npc).SelectMany(e => e.AllNames()).Append(State.Player.Name).SelectMany(n => Dm.Core.Story.Text.TextNorm.Tokens(n)).ToHashSet(StringComparer.Ordinal));
            line.Text = EchoedQuestion.Trim(line.Text, Story.Transcript.Items.LastOrDefault(u => u.Kind == "player")?.Text, Story.Transcript.Items.Where(u => u.Kind == "npc").TakeLast(EchoedQuestion.Rest).Select(u => u.Text));
            line.Text = PetName.Trim(line.Text, Story.Transcript.Items.Where(u => u.Kind == "npc" && u.SpeakerId == id).TakeLast(PetName.Rest).Select(u => u.Text));
            Placed(Story.Transcript.Add("npc", id, name, line.Text, _g.Ctx.NextSeq, Story.Scene.SceneId, State.WorldMinutes)).Heard = Hearers(id);
            NoteErrand(id, line.Text);
            State.AddJournal("speech", id, name, line.Text);
            _g.Emit(new GameEvent(SessionEvents.Speech, line.Text, id).With("speaker", name));
            result.Speech.Add(new SpokenText { SpeakerId = id, SpeakerName = name, Text = line.Text });
            emit(new TurnUpdate { Kind = TurnUpdateKind.Speech, SpeakerId = id, SpeakerName = name, Text = line.Text });
            LearnNames(line.Text);
        }
    }

    /// <summary>A name said in front of the one who bears it is known from then on. Talk of them while they are elsewhere or out of sight tells nobody who the stranger is.</summary>
    private void LearnNames(string told)
    {
        foreach (string id in Story.Unnamed.Keys.ToList())
        {
            if (!State.Creatures.TryGetValue(id, out var c) || c.LocationId != State.CurrentLocationId || !_g.PartySees(c) || Story.Register.Get(id) is not { } e) continue;
            var names = new[] { e.Name, e.ShortName ?? "" }.Where(n => n.Length > 2);
            if (names.Any(n => System.Text.RegularExpressions.Regex.IsMatch(told, $@"(?<!\p{{L}}){System.Text.RegularExpressions.Regex.Escape(n)}(?!\p{{L}})"))) NameKnown(id);
        }
    }

    private void NameKnown(string id)
    {
        if (!Story.Unnamed.Remove(id)) return;
        if (State.Creatures.TryGetValue(id, out var c)) c.Name = Story.Register.NameOf(id);
    }

    /// <summary>
    /// Rolls the check (if any), then applies the top level and the branch the dice chose: story proposals, engine
    /// effects, time, drama, the ruling ledger. Everything here was validated before the roll.
    /// </summary>
    private async Task ApplyPlanAsync(TurnPlan plan, TurnPacket packet, string? playerText, string? addressee, Action<TurnUpdate> emit, TurnResult result, TurnTrace trace,
        string? pregenKey = null, string? toldText = null, CancellationToken ct = default)
    {
        var ctx = _g.Ctx;
        bool combat = ctx.Encounter is { Over: false };
        string actorId = plan.Check?.ActorId is { Length: > 0 } ca ? ca : combat ? _g.ActorToCommand() ?? State.PlayerId : State.PlayerId;
        string label = plan.Interpretation.Summary.Length > 0 ? plan.Interpretation.Summary : "improvised action";

        // In combat the attempt costs what the DM said it costs, paid through the rules engine.
        if (combat && plan.Cost is "action" or "bonus" or "free" && plan.Resolution != "ask_player")
        {
            var pay = CombatEngine.Execute(ctx, new CombatCommand { Type = CommandType.Improvised, ActorId = actorId, Cost = plan.Cost, Label = label.TrimEnd('.') });
            if (!pay.Ok) trace.Rejections.Add("COST_REFUSED");
        }

        OutcomeBranch? branch = null;
        string band = "";
        if (plan.Check is { } check)
        {
            var actor = State.Creatures[check.ActorId];
            var info = CheckInfoFor(check);
            result.Check = info;
            emit(new TurnUpdate { Kind = TurnUpdateKind.CheckRolling, Text = check.Stakes, Check = info });
            if (plan.Check.Risk != "high" || combat) RecordNarration(check.Stakes);
            var ability = EffectOps.ParseAbility(check.Ability) ?? Rules.Data.Ability.Wis;
            var roll = Checks.AbilityCheck(ctx, actor, ability, check.Skill.Length > 0 ? check.Skill : null, check.Dc, new RollOptions
            {
                Advantage = check.Advantage == "advantage", Disadvantage = check.Advantage == "disadvantage", Reason = check.Basis, Label = info.Label, UseTacticalMind = true,
            });
            int margin = roll.Total - check.Dc;
            band = roll.Success ? (margin >= 5 && check.OnGreatSuccess is not null ? "great_success" : "success") : (margin <= -5 && check.OnBadFailure is not null ? "bad_failure" : "failure");
            branch = band switch { "great_success" => check.OnGreatSuccess!, "success" => check.OnSuccess, "bad_failure" => check.OnBadFailure!, _ => check.OnFailure };
            var rollInfo = new RollInfo
            {
                ActorId = actor.Id, Label = info.Label, Natural = roll.Natural, OtherDie = roll.Roll.Other, Total = roll.Total, Dc = State.Settings.ShowDcs ? check.Dc : null,
                Success = roll.Success, Band = band, Modifiers = roll.Modifiers.Select(m => $"{m.Label} {m.Value:+0;-0}").Concat(roll.BonusDice.Select(b => $"{b.Label} {b.Total:+0;-0}")).ToList(),
            };
            result.Roll = rollInfo;
            result.Outcome = band;
            if (trace.RollAtMs < 0) trace.RollAtMs = trace.Clock.ElapsedMilliseconds;
            if (trace.StakesShownMs < 0) trace.StakesShownMs = trace.RollAtMs;
            emit(new TurnUpdate { Kind = TurnUpdateKind.RollResult, Roll = rollInfo, Check = info });
            State.AddJournal("roll", actor.Id, actor.Name, $"{info.Label}: {roll.Total} — {(roll.Success ? (_g.Lang == "es" ? "éxito" : "success") : (_g.Lang == "es" ? "fallo" : "failure"))}");
            _g.Drama.Observe(Story, DramaSignal.Of(roll.Success ? SignalKind.CheckSucceeded : SignalKind.CheckFailed));
            State.Rulings.Add(new RulingRecord
            {
                Id = State.Rulings.Count + 1, Turn = Story.Drama.Turn, WorldMinutes = State.WorldMinutes, SceneId = Story.Scene.SceneId, ActorId = actor.Id,
                Intent = plan.Interpretation.Summary, Approach = plan.Interpretation.Acts.FirstOrDefault(a => a.Kind == "attempt")?.Approach ?? "",
                Resolution = "check", Ability = check.Ability, Skill = check.Skill.Length > 0 ? check.Skill : null, Dc = check.Dc, Advantage = check.Advantage, Basis = check.Basis,
                Outcome = band, Consequence = Clip(branch.Consequence.Length > 0 ? branch.Consequence : branch.Narration, 260), Total = roll.Total, TargetIds = plan.Interpretation.Acts.SelectMany(a => a.TargetIds).Distinct().ToList(), RuleIds = check.RuleIds.ToList(),
            });
        }
        else if (plan.Resolution is "auto_success" or "impossible" && plan.Interpretation.Acts.Any(a => a.Kind == "attempt"))
        {
            State.Rulings.Add(new RulingRecord
            {
                Id = State.Rulings.Count + 1, Turn = Story.Drama.Turn, WorldMinutes = State.WorldMinutes, SceneId = Story.Scene.SceneId, ActorId = actorId, Intent = plan.Interpretation.Summary,
                Approach = plan.Interpretation.Acts.FirstOrDefault(a => a.Kind == "attempt")?.Approach ?? "", Resolution = plan.Resolution,
            });
        }
        if (State.Rulings.Count > 200) State.Rulings.RemoveRange(0, State.Rulings.Count - 200);

        // The dice have spoken. With lazy outcomes the telling is written now, while the die is still on the table;
        // consequence, effects and proposals were fixed and validated before the roll and are not touched.
        if (branch is not null && NeedsTelling(branch))
            await FillOutcomeAsync(plan, "on_" + band, branch, packet.SuppliedIds, playerText ?? toldText ?? "", pregenKey, emit, trace, ct).ConfigureAwait(false);
        ctx = _g.Ctx;

        // Story first (introductions give real ids), then engine effects.
        var response = PlanValidator.Compose(plan, branch);
        string ev = _g.NewEventId();
        var vctx = new ValidationContext { State = Story, SuppliedIds = packet.SuppliedIds, EventId = ev, BanList = Packs.Names.BanList, PlayerText = playerText ?? toldText, PlayerId = State.PlayerId,
            ArrivingIds = PlanValidator.Arriving(State, plan, plan.Branches().Where(b => b.Branch == branch).Select(b => b.Name).FirstOrDefault() ?? "") };
        var validation = CanonValidator.Validate(response, vctx);
        var applied = CanonWriter.Apply(response, validation, vctx);
        foreach (var tick in applied.ClockTicks) EmitClockTick(tick);
        bool discovery = false;
        foreach (var change in applied.Applied)
        {
            if (change.Kind is ProposalKinds.RevealSecret or ProposalKinds.PlantClue) discovery = true;
            if (change.Kind == ProposalKinds.RevealSecret) RememberCameOut(plan, change.Id);
            if (change.Kind == ProposalKinds.RevealSecret && Story.Unnamed.Count > 0)
                foreach (string id in Story.Unnamed.Keys.Where(k => Story.Bible.Secrets.Any(b => b.Id == change.Id && b.PointsTo.Contains(k))).ToList())
                    if (State.Creatures.TryGetValue(id, out var who) && who.LocationId == State.CurrentLocationId && _g.PartySees(who)) NameKnown(id);
            if (change.Kind == ProposalKinds.RevealSecret) _g.Drama.Observe(Story, DramaSignal.Of(SignalKind.SecretRevealed, eventId: ev));
            if (change.Kind == ProposalKinds.CloseThread) _g.Drama.Observe(Story, DramaSignal.Of(SignalKind.ThreadResolved, eventId: ev));
        }
        if (discovery) _g.Drama.Observe(Story, DramaSignal.Of(SignalKind.Discovery, eventId: ev));
        AwardMilestones(applied.Applied);

        var newIds = applied.NewIds;
        var effects = plan.Effects.Concat(branch?.Effects ?? new List<DmEffect>()).ToList();
        // With a check only the outcome the dice chose changes anything for good.
        if (plan.Resolution != "ask_player") KeepChanges(branch?.Changed ?? plan.Changed, State.CurrentLocationId);
        // The time a turn takes passes while it is done: what it leaves behind (a state, a spell) starts afterwards.
        bool toArms = effects.Any(e => e.Type == "start_encounter");
        int minutes = plan.TimeMinutes - EffectOps.CastingMinutes(Packs.Rules, effects);
        if (minutes > 0 && !toArms && ctx.Encounter is not { Over: false } && State.Ended is null) _g.AdvanceTime(minutes, label);
        bool struckFirst = toArms && ctx.Encounter is not { Over: false }
            && (AttackIntent.Declared(playerText) || AttackIntent.Confirmed(playerText) || AttackIntent.Declared(State.Pending.Question?.PlayerText));
        string? askedAbout = State.Pending.Question?.PlayerText;
        EffectOps.Apply(_g, effects, newIds, actorId, label);
        if (struckFirst && _g.Ctx.Encounter is { Over: false } brawl)
            foreach (var cb in brawl.Combatants.Where(cb => cb.Side == Sides.Enemies && _g.Ctx.Find(cb.CreatureId) is { XpValue: <= 10 })) cb.Bystander = true;
        ctx = _g.Ctx;

        // Anyone introduced as a person in this scene gets a body, so they can be seen, addressed and affected. Someone
        // only spoken of (elsewhere, or dead) does not.
        foreach (var p in response.Proposals.Where(p => p.Kind == ProposalKinds.IntroduceEntity && p.EntityKind == EntityKinds.Npc && p.EntityId is not null))
        {
            if (!newIds.TryGetValue(p.EntityId!, out var id) || State.Creatures.ContainsKey(id) || !Story.Scene.Present.Contains(id)) continue;
            string stat = p.StatBlockRef is { Length: > 0 } sb && EffectOps.AllowedStatBlocks(_g).Contains(sb) ? sb
                : Packs.Rules.Monsters.ContainsKey("commoner") ? "commoner" : EffectOps.AllowedStatBlocks(_g).FirstOrDefault() ?? "";
            if (stat.Length == 0) continue;
            var pos = FreeCellNearParty();
            _g.SpawnFromStatBlock(stat, State.CurrentLocationId, pos, p.Name, p.Role, Rules.Attitude.Indifferent, announce: true, id: id);
        }
        _g.SyncAttitudesFromStory();

        Deliver("", plan.Speech, newIds, emit, result, newSpeakers: true);
        if (branch is not null) Deliver(branch.Narration, branch.Speech, newIds, emit, result);
        if (struckFirst) StrikeAsDeclared(playerText, askedAbout);

        // Companions judge what they witnessed; the strongest feeling becomes a beat for the DM to voice.
        if (plan.Interpretation.ActTags.Count > 0 && plan.Interpretation.Acts.Any(a => a.Kind == "attempt") && plan.Resolution != "impossible")
        {
            var act = new ActRecord
            {
                EventId = ev, ActorId = State.PlayerId, Tags = plan.Interpretation.ActTags.ToList(), Summary = plan.Interpretation.Summary,
                Witnesses = Story.Scene.Present.ToList(), Scene = Story.Scene.Number, WorldMinutes = State.WorldMinutes,
            };
            var interjection = _g.Drama.OnAct(Story, act);
            if (interjection is not null && interjection.Stance != Stance.Silent && !State.PendingBeats.Any(b => b.Kind == "companion"))
                State.PendingBeats.Add(new BeatTrigger { Kind = "companion", Detail = Json.Serialize(interjection), EntityIds = { interjection.CompanionId }, Revision = State.Revision });
        }
        bool acted = plan.Interpretation.Acts.Any(a => a.Kind is "attempt" or "say" or "ask_npc" or "offer");
        if (!acted && playerText is not null) _g.Drama.Observe(Story, DramaSignal.Of(SignalKind.PlayerIdle));
        if (Story.Trackers.Thread(packet.PayOffId) is { } asked) asked.AskedTurn = Story.Drama.Turn;
        if (Story.Trackers.Promise(packet.PayOffId) is { } claimed) (claimed.AskedTurn, claimed.AskedTimes) = (Math.Max(1, Story.Drama.Turn), claimed.AskedTimes + 1);
        if (packet.ClueDueId is not null) Story.Drama.ClueAskedTurn = Math.Max(1, Story.Drama.Turn);
        _g.Drama.EndTurn(Story);
        if (playerText is not null && ctx.Encounter is not { Over: false })
            MarkStill(branch is not null || discovery || newIds.Count > 0 || State.Ended is not null || effects.Any(e => !LeavesThingsAsTheyWere.Contains(e.Type)), plan);

        if (plan.Resolution == "ask_player" && plan.Question.Length > 0)
        {
            State.Pending.Question = new PendingQuestion { Question = plan.Question, PlayerText = playerText ?? "" };
            RecordNarration(plan.Question);
            result.Question = plan.Question;
            emit(TurnUpdate.Of(TurnUpdateKind.Question, plan.Question));
        }
        else State.Pending.Question = null;

        // Who the protagonist is talking with now.
        string? speaker = result.Speech.Select(s => s.SpeakerId).FirstOrDefault(id => !_g.IsPartyMember(id));
        if (_g.Ctx.Encounter is { Over: false }) State.ConversationWith = null;
        else if (addressee is not null && !_g.IsPartyMember(addressee)) State.ConversationWith = addressee;
        else if (speaker is not null) State.ConversationWith = speaker;
        if (State.ConversationWith is { } cw && (!State.Creatures.TryGetValue(cw, out var partner) || partner.LocationId != State.CurrentLocationId || partner.Dead)) State.ConversationWith = null;

        KeepUnderWay(plan);
        // The DM's own hand in the files: taken as written, for people who are here, unless it says what is still secret.
        foreach (var note in plan.Learned.Take(2))
            if (HasFile(note.Who) && Story.Scene.Present.Contains(note.Who) && note.Text.Trim() is { Length: >= 8 and <= 320 } line && !CanonValidator.GivesAwaySecret(Story, line))
                WriteToFile(note.Who, "note", line, Story.Drama.Turn, Story.Scene.SceneId);
        plan.Learned.Clear();
        foreach (string id in plan.PortentsShown) MarkPortentShown(id);
        plan.PortentsShown.Clear();
        if (plan.DmNotes.Length > 0) State.DmNotes = plan.DmNotes.Length > 1200 ? plan.DmNotes[..1200] : plan.DmNotes;

        // The telling that closed the story is its epilogue: kept with the ending for the closing screen.
        if (State.Ended is { Epilogue.Count: 0 } ended)
        {
            foreach (string part in new[] { plan.Narration, branch?.Narration ?? "" })
                if (part.Trim().Length > 0) ended.Epilogue.Add(part.Trim());
            ended.Aftermath = Story.Bible.Endings.FirstOrDefault(e => e.Id == ended.EndingId)?.AftermathSeeds.ToList() ?? new();
        }
        // An ending whose condition now holds is offered to the DM as its next beat; the DM closes the story, not a counter.
        _g.CheckEndings();

        if (_g.Ctx.Encounter is { Over: false })
        {
            CombatEngine.CheckEnd(_g.Ctx);
            _g.AdvanceCombat();
        }
        _g.UpdatePerception();
    }

    /// <summary>Clues to one secret, written or improvised, after which an improvised one earns nothing more.</summary>
    private const int MaxPaidCluesPerSecret = 4;

    /// <summary>
    /// Experience for the story moving, given by the engine from the policy pack: a secret of the adventure revealed,
    /// or a thread the party knew of resolved (the DM's own loose ends do not count). A clue the adventure was written
    /// with, or one the DM improvised, is worth less, once. Not during a fight.
    /// </summary>
    private void AwardMilestones(IReadOnlyList<AppliedChange> applied)
    {
        var policy = Packs.Policy.Advancement;
        if (_g.Ctx.Encounter is { Over: false }) return;
        var reasons = new List<string>();
        int clues = 0;
        foreach (var change in applied)
        {
            if (change.Kind == ProposalKinds.RevealSecret && Story.Trackers.Secret(change.Id) is not null)
                reasons.Add(_g.Lang == "es" ? "un secreto sale a la luz" : "a secret comes to light");
            else if (change.Kind == ProposalKinds.CloseThread && Story.Trackers.Threads.FirstOrDefault(t => t.Id == change.Id) is { IsLooseEnd: false, KnownToParty: true, Status: ThreadStatus.Resolved } thread)
                reasons.Add((_g.Lang == "es" ? "resuelto: " : "resolved: ") + thread.Title);
            else if (change.Kind == ProposalKinds.PlantClue && Story.Bible.Clues.Any(c => c.Id == change.Id)) clues++;
            // A clue the DM improvised counts as much, up to a number of clues per secret, so that it cannot be farmed.
            else if (change.Kind == ProposalKinds.PlantClue && Story.Trackers.Secret(change.Id) is { Revealed: false } secret && secret.CluesPlanted.Count <= MaxPaidCluesPerSecret) clues++;
        }
        var awards = reasons.Select(r => (Reason: r, PerLevel: policy.MilestoneXpPerLevel)).ToList();
        if (clues > 0) awards.Add((_g.Lang == "es" ? "una pista" : "a clue found", policy.ClueXpPerLevel));
        foreach (var (reason, perLevel) in awards.Where(a => a.PerLevel > 0).Take(policy.MaxMilestonesPerTurn))
        {
            int xp = perLevel * _g.PartyLevel;
            foreach (var member in State.Party.Where(m => !m.Dead))
                Progression.AwardXp(_g.Ctx, member, xp);
            _g.Emit(new GameEvent(SessionEvents.Milestone, _g.Lang == "es" ? $"Hito: {reason}." : $"Milestone: {reason}.").With("xp", xp).With("reason", reason));
        }
    }

    private GridPos FreeCellNearParty()
    {
        var map = State.Map;
        var origin = State.Leader.Pos;
        for (int r = 2; r <= 8; r++)
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r) continue;
                    var p = new GridPos(origin.X + dx, origin.Y + dy);
                    if (map.IsWalkable(p) && !State.Creatures.Values.Any(c => c.LocationId == map.Id && !c.Dead && c.Pos == p) && _g.VisibleCells().Contains(p)) return p;
                }
        return origin;
    }

    private void EmitClockTick(ClockTickResult tick)
    {
        _g.Emit(new GameEvent(SessionEvents.ClockTicked, $"Clock {tick.ClockId} moves to {tick.Filled}.") { Public = false }
            .With("clock_id", tick.ClockId).With("filled", tick.Filled).With("full", tick.BecameFull));
        _g.Drama.Observe(Story, DramaSignal.Of(SignalKind.ClockTicked));
        _g.CheckDeadlines();
    }

    /// <summary>Post-processes events, commits state + events + the stored result (for idempotent retries) and logs the turn.</summary>
    private void Commit(TurnResult result, string? sha, Action<TurnUpdate> emit, TurnTrace trace, TurnPacket? packet, TurnPlan? plan, string outcome)
    {
        if (packet is not null && !packet.Combat && result.Ok) { MarkPortentsShown(result); MarkThreadsTold(result, packet.PlayerText); }
        _g.ProcessEngineEvents();
        if (_g.SettleFallOutsideFight()) _g.ProcessEngineEvents();
        var events = _g.TakeEvents();
        result.Events = events;
        result.Degraded = trace.Degraded;
        result.Repairs = trace.Repairs;
        result.Rejections = trace.Rejections.Distinct().ToList();
        result.LatencyMs = trace.Clock.ElapsedMilliseconds;
        result.FirstTextMs = trace.FirstTextMs;
        result.Path = trace.Path; result.RollAtMs = trace.RollAtMs; result.StakesShownMs = trace.StakesShownMs; result.Stages = trace.Stages.ToList();
        string? requestId = result.RequestId.Length > 0 ? result.RequestId : null;
        _g.Commit(events, requestId, requestId is null ? null : sha ?? "", requestId is null ? null : Json.Serialize(result));
        _g.AfterCommit();
        if (packet is not null) LogTurn(packet, trace, plan, outcome);
        result.Revision = State.Revision;
        result.HasPendingBeats = _g.HasPendingBeats;
        result.View = _g.BuildView();
        if (events.Count > 0) emit(new TurnUpdate { Kind = TurnUpdateKind.Events, Events = events });
        var lines = CombatNarrator.Lines(_g, events);
        foreach (var line in lines)
        {
            result.Narration.Add(line);
            emit(TurnUpdate.Of(TurnUpdateKind.Narration, line));
        }
        emit(new TurnUpdate { Kind = TurnUpdateKind.Completed, Result = result });
    }

    /// <summary>
    /// A portent the DM has just shown (its telling shares the portent's distinctive words) is delivered: it leaves
    /// the director's note, so the same image is not asked for again every turn.
    /// </summary>
    private void MarkPortentShown(string clockId)
    {
        if (Story.Trackers.Clock(clockId) is not { } clock || clock.PendingPortents().Cast<(int Segment, string Text)?>().FirstOrDefault() is not { } p) return;
        clock.PortentsDelivered = p.Segment;
        Story.Drama.QueuedPortents.RemoveAll(q => q.ClockId == clock.Id && q.Segment <= p.Segment);
        _g.RecordPortentShown(p.Text);
    }

    private void MarkPortentsShown(TurnResult result)
    {
        string told = string.Join(" ", result.Narration.Concat(result.Speech.Select(l => l.Text)));
        if (told.Length < 20) return;
        var toldStems = Dm.Core.Story.Context.ContextAssembler.RecallStems(told);
        foreach (var clock in Story.Trackers.Clocks)
            foreach (var (segment, text) in clock.PendingPortents().ToList())
            {
                if (segment != clock.PortentsDelivered + 1) break;
                var stems = Dm.Core.Story.Context.ContextAssembler.RecallStems(text);
                int hits = stems.Count(toldStems.Contains);
                if (stems.Count == 0 || hits < Math.Min(3, Math.Max(2, (stems.Count + 1) / 3))) break;
                clock.PortentsDelivered = segment;
                Story.Drama.QueuedPortents.RemoveAll(q => q.ClockId == clock.Id && q.Segment <= segment);
                // A portent shown is a debt like any other set-up: the table will want to hear what came of it.
                _g.RecordPortentShown(text);
            }
    }

    /// <summary>Notes which of the party's purposes this turn spoke of, so that a forgotten one can be brought up again.</summary>
    private void MarkThreadsTold(TurnResult result, string? playerText)
    {
        var told = Dm.Core.Story.Context.ContextAssembler.RecallStems(string.Join(" ", result.Narration.Concat(result.Speech.Select(l => l.Text)).Append(playerText ?? "")));
        foreach (var t in Story.Trackers.Threads.Where(t => t.IsOpen && t.KnownToParty && !t.IsLooseEnd))
        {
            var stems = Dm.Core.Story.Context.ContextAssembler.RecallStems(t.Title);
            if (stems.Count > 0 && stems.Count(told.Contains) >= Math.Min(2, stems.Count)) t.LastToldTurn = Story.Drama.Turn;
        }
    }

    private static readonly System.Text.RegularExpressions.Regex DraftStakes = new("\"stakes\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// The stakes of a check read from a plan that is still streaming: once actor, ability, difficulty and the whole
    /// stakes sentence have arrived (the lazy schema puts them first), the player can read them while the
    /// consequences are being written. Null until then, or when anything about it looks unfit to show.
    /// </summary>
    private CheckInfo? StakesDraft(string partial)
    {
        int at = partial.IndexOf("\"check\"", StringComparison.Ordinal);
        if (at < 0) return null;
        string tail = partial[at..];
        var m = DraftStakes.Match(tail);
        if (!m.Success) return null;
        string stakes;
        try { stakes = System.Text.Json.JsonSerializer.Deserialize<string>("\"" + m.Groups[1].Value + "\"") ?? ""; }
        catch (System.Text.Json.JsonException) { return null; }
        string head = tail[..m.Index];
        string? Field(string name) => System.Text.RegularExpressions.Regex.Match(head, "\"" + name + "\"\\s*:\\s*\"([^\"]*)\"") is { Success: true } f ? f.Groups[1].Value : null;
        var dcm = System.Text.RegularExpressions.Regex.Match(head, "\"dc\"\\s*:\\s*(\\d+)");
        string? actor = Field("actor_id"), ability = Field("ability");
        if (stakes.Trim().Length < 12 || stakes.Contains('{') || actor is null || ability is null || !dcm.Success) return null;
        if (!_g.IsPartyMember(actor) || Array.IndexOf(PlanVocabulary.Abilities, ability) < 0) return null;
        int dc = int.Parse(dcm.Groups[1].Value);
        if (dc is < 5 or > 30) return null;
        return CheckInfoFor(new CheckPlan { ActorId = actor, Ability = ability, Skill = Field("skill") ?? "", Dc = dc, Advantage = Field("advantage") ?? "none", Stakes = stakes.Trim(), Risk = Field("risk") ?? "low" });
    }

    private void LogTurn(TurnPacket packet, TurnTrace trace, TurnPlan? plan, string outcome)
    {
        if (!_g.Options.LogTurns) return;
        try
        {
            var validation = new
            {
                outcome, repairs = trace.Repairs, path = trace.Path, roll_at_ms = trace.RollAtMs, stakes_shown_ms = trace.StakesShownMs, route_at_ms = trace.RouteAtMs, stages = trace.Stages.ToList(), outcome_problems = trace.OutcomeProblems, degraded = trace.Degraded, latency_ms = trace.Clock.ElapsedMilliseconds, first_text_ms = trace.FirstTextMs,
                rejections = trace.Rejections.Distinct().ToList(),
                usage = new { input = trace.Usage.InputTokens, output = trace.Usage.OutputTokens, cache_read = trace.Usage.CacheReadTokens, cache_write = trace.Usage.CacheCreationTokens },
                attempts = trace.Attempts.Select(a => new { ms = a.Ms, model = a.Model, problems = a.Problems }).ToList(),
                tools = packet.ToolCalls.ToList(),
            };
            string response = plan is not null ? Json.Serialize(plan, true) : trace.Attempts.LastOrDefault()?.Raw ?? "";
            _g.Store.LogTurn(State.Meta.CampaignId, State.Meta.BranchId, State.Revision, packet.Task, Json.Serialize(packet.Manifest), packet.User, response, Json.Serialize(validation, true));
        }
        catch (Exception) { /* the log is for debugging; it never fails a turn */ }
    }

    // ------------------------------------------------------------------ stakes go-ahead

    private async Task AnswerStakesAsync(TurnInput input, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        var pending = State.Pending.Check;
        if (pending is null) { Fail(emit, trace, input, "no_stakes", "Nothing is waiting for a go-ahead."); return; }
        var result = new TurnResult { RequestId = $"{pending.RequestId}:{(input.Proceed ? "go" : "withdraw")}", Ok = true, Task = "stakes" };
        string sha = CampaignStore.Sha(result.RequestId);
        if (!input.Proceed)
        {
            WithdrawPending(null);
            result.Outcome = "withdrawn";
            string line = _g.Lang == "es" ? "Te lo piensas mejor. El momento pasa." : "You think better of it. The moment passes.";
            State.AddJournal("system", null, "", line);
            result.Narration.Add(line);
            emit(TurnUpdate.Of(TurnUpdateKind.Narration, line));
            Commit(result, sha, emit, trace, null, null, "withdrawn");
            return;
        }
        var plan = Json.Deserialize<TurnPlan>(pending.PlanJson);
        PlanValidator.Normalise(plan);
        var packet = new TurnPacket { Task = "dm_turn", SuppliedIds = new HashSet<string>(pending.SuppliedIds) };
        State.Pending.Check = null;
        result.Resolution = "check";
        await ApplyPlanAsync(plan, packet, null, null, emit, result, trace, pregenKey: pending.RequestId, toldText: pending.PlayerText, ct: ct).ConfigureAwait(false);
        Commit(result, sha, emit, trace, null, plan, result.Outcome ?? "check");
    }
}
