using System.Text;
using System.Text.Json;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>
/// The fast stages of a turn. Measured (docs/research/dm-latency.md): the wait for first text is the model
/// deliberating, and it deliberates in proportion to what one call is asked to decide. So a turn is split:
/// a lean call answers plain talk or writes the lead-in; the ruling call fixes stakes and one binding consequence
/// per outcome; after the roll a lean call tells the outcome the dice chose, bound by that consequence.
/// </summary>
public sealed partial class TurnDirector
{
    /// <summary>Serialises validation (which reads and mints against live state) when two stages run side by side.</summary>
    private readonly object _stateLock = new();

    private List<string>? _leanPrefix;

    /// <summary>Charter sections a lean call does not need: how to rule and how to change the world.</summary>
    private static readonly string[] RulingSections = { "## Deciding the outcome", "## Changing the world" };

    /// <summary>The charter without the ruling procedure, the effect vocabulary and the policy pack: who you are, how to read the player, what characters know, how to tell it.</summary>
    internal List<string> LeanPrefix()
    {
        if (_leanPrefix is not null) return _leanPrefix;
        var kept = new StringBuilder();
        foreach (string section in System.Text.RegularExpressions.Regex.Split(Packs.Charter.Trim(), @"\n(?=## )"))
            if (!RulingSections.Any(h => section.StartsWith(h, StringComparison.Ordinal))) kept.Append(section.TrimEnd()).Append("\n\n");
        return _leanPrefix = new List<string> { kept.ToString().Trim() };
    }

    private sealed class LeanAnswer
    {
        public bool Ok;
        public string Route = "ruling";
        public string Narration = "";
        public List<SpokenLine> Speech = new();
        public string Notes = "";
        public string LooseEnd = "";
        public List<string> Settled = new();
        public bool Streamed;
        public string Raw = "";
        public List<string> Problems = new();
        public List<string> Codes = new();
        public string Model = "";
    }

    /// <summary>Holds updates from a stage running beside another until the first stage has finished speaking.</summary>
    private sealed class GatedEmit(Action<TurnUpdate> inner)
    {
        private readonly List<TurnUpdate> _held = new();
        private bool _open;
        public void Emit(TurnUpdate u)
        {
            lock (_held)
            {
                if (_open) Pass(u); else _held.Add(u);
            }
        }

        private bool _spoke;

        /// <summary>Shows an opening line now, unless the ruling has already said something; what it says next is told on from there.</summary>
        public bool StepIn(string leadIn, IReadOnlySet<string> names, Action show)
        {
            lock (_held)
            {
                if (_spoke || _held.Any(Speaks)) return false;
                show();
                (_leadIn, _names) = (leadIn, names);
                return true;
            }
        }

        private static bool Speaks(TurnUpdate u) => u.Kind is TurnUpdateKind.NarrationDelta or TurnUpdateKind.Narration or TurnUpdateKind.StakesDraft or TurnUpdateKind.Speech or TurnUpdateKind.CheckRolling;

        private string _leadIn = "", _raw = "", _shown = "";
        private IReadOnlySet<string> _names = new HashSet<string>();

        /// <summary>The ruling's narration goes out by whole sentences, without those that tell the lead-in again.</summary>
        private void Pass(TurnUpdate u)
        {
            if (Speaks(u)) _spoke = true;
            if (u.Kind == TurnUpdateKind.NarrationReset) _raw = _shown = "";
            if (u.Kind != TurnUpdateKind.NarrationDelta || _leadIn.Length == 0) { inner(u); return; }
            _raw += u.Text;
            string now = ToldTwice.Strip(ToldTwice.Finished(_raw), _leadIn, _names);
            if (now.Length <= _shown.Length || !now.StartsWith(_shown, StringComparison.Ordinal)) return;
            inner(TurnUpdate.Of(TurnUpdateKind.NarrationDelta, now[_shown.Length..]));
            _shown = now;
        }

        public void Open(string leadIn, IReadOnlySet<string> names)
        {
            lock (_held) (_leadIn, _names) = (leadIn, names);
            lock (_held)
            {
                foreach (var u in _held) Pass(u);
                _held.Clear();
                _open = true;
            }
        }
    }

    private void AddStage(TurnTrace trace, string stage, ModelResponse? response, long startedMs, long firstTextMs)
    {
        var timing = new StageTiming
        {
            Stage = stage, Model = response?.Model ?? "", StartMs = startedMs, Ms = trace.Clock.ElapsedMilliseconds - startedMs, FirstTextMs = firstTextMs,
            OutputTokens = response?.Usage.OutputTokens ?? 0, ThinkingTokens = response?.Usage.ThinkingTokens ?? 0,
            InputTokens = (response?.Usage.InputTokens ?? 0) + (response?.Usage.CacheReadTokens ?? 0) + (response?.Usage.CacheCreationTokens ?? 0),
            CacheReadTokens = response?.Usage.CacheReadTokens ?? 0, Ok = response?.Ok ?? false,
        };
        lock (trace.Stages) trace.Stages.Add(timing);
    }

    private Func<string, bool> OrdinaryWords(IEnumerable<string> promptTexts, IEnumerable<string> planTexts)
    {
        _prefixWords ??= PlanValidator.LowerCaseWords(StablePrefix());
        var packetWords = PlanValidator.LowerCaseWords(promptTexts);
        var planWords = PlanValidator.LowerCaseWords(planTexts);
        foreach (var skill in _g.Packs.Rules.Skills.Keys) planWords.Add(skill.Replace('_', ' ').Split(' ')[0]);
        return w => PlanValidator.IsOrdinary(_prefixWords, w) || PlanValidator.IsOrdinary(packetWords, w) || PlanValidator.IsOrdinary(planWords, w);
    }

    /// <summary>
    /// One lean call (talk or lead-in), streamed: narration deltas go to the client as they arrive. The answer is
    /// validated as a plan without effects or proposals. Never throws except for cancellation.
    /// </summary>
    private async Task<LeanAnswer> RunLeanAsync(TurnPacket packet, string schema, string stage, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct,
        Action<string>? onRoute = null, bool talkOnly = false)
    {
        var answer = new LeanAnswer();
        long started = trace.Clock.ElapsedMilliseconds, first = -1;
        var request = new ModelRequest
        {
            Role = "dm_lean", System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = schema,
            MaxOutputTokens = 700, Timeout = TimeSpan.FromSeconds(60),
        };
        request = AtTheTable(request, packet);
        var acc = new StringBuilder();
        int shown = 0;
        ModelResponse? final = null;
        try
        {
            await foreach (var chunk in _g.Model.StreamAsync(request, ct).ConfigureAwait(false))
            {
                if (chunk.TextDelta is { Length: > 0 } delta)
                {
                    acc.Append(delta);
                    // The route is the first field of the answer: the moment it reads "ruling" the caller can start the
                    // ruling call, without waiting for the lead-in to be written.
                    if (onRoute is not null && PartialJson.ReadStringField(acc.ToString(), "route") is "talk" or "ruling")
                    {
                        string routed = PartialJson.ReadStringField(acc.ToString(), "route")!;
                        var call = onRoute; onRoute = null;
                        call(routed);
                    }
                    string? narration = PartialJson.ReadStringField(acc.ToString(), "narration");
                    if (narration is not null && !(talkOnly && PartialJson.ReadStringField(acc.ToString(), "route") != "talk"))
                    {
                        int brace = narration.IndexOf('{');
                        if (brace >= 0) narration = narration[..brace];
                        if (narration.Length > shown)
                        {
                            if (first < 0) first = trace.Clock.ElapsedMilliseconds;
                            if (trace.FirstTextMs < 0) trace.FirstTextMs = first;
                            answer.Streamed = true;
                            emit(TurnUpdate.Of(TurnUpdateKind.NarrationDelta, narration[shown..]));
                            shown = narration.Length;
                        }
                    }
                }
                if (chunk.Final is { } f) final = f;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception e) { answer.Problems.Add("[MODEL_UNAVAILABLE] " + e.Message); }
        AddStage(trace, stage, final, started, first);
        if (final is null || !final.Ok) { answer.Codes.Add("LEAN_UNAVAILABLE"); return answer; }
        Seated(packet, final);
        answer.Raw = final.Text;
        answer.Model = final.Model;
        if (final.FromFallback && !trace.Degraded) { trace.Degraded = true; emit(TurnUpdate.Of(TurnUpdateKind.Degraded)); }
        JsonElement root;
        if (final.Structured is { } st) root = st;
        else if (!JsonExtractor.TryExtractObject(final.Text, out root)) { answer.Codes.Add("JSON_INVALID"); return answer; }
        try
        {
            answer.Route = root.TryGetProperty("route", out var r) && r.ValueKind == JsonValueKind.String ? (r.GetString() ?? "ruling").Trim().ToLowerInvariant() : "ruling";
            answer.Narration = root.TryGetProperty("narration", out var n) && n.ValueKind == JsonValueKind.String ? (n.GetString() ?? "").Trim() : "";
            answer.Notes = root.TryGetProperty("dm_notes", out var dn) && dn.ValueKind == JsonValueKind.String ? (dn.GetString() ?? "").Trim() : "";
            if (root.TryGetProperty("speech", out var sp) && sp.ValueKind == JsonValueKind.Array)
                answer.Speech = sp.Deserialize<List<SpokenLine>>(Json.Options) ?? new();
            answer.LooseEnd = root.TryGetProperty("loose_end", out var le) && le.ValueKind == JsonValueKind.String ? (le.GetString() ?? "").Trim() : "";
            if (root.TryGetProperty("settled", out var se) && se.ValueKind == JsonValueKind.Array)
                answer.Settled = se.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString() ?? "").ToList();
        }
        catch (JsonException) { answer.Codes.Add("JSON_INVALID"); return answer; }
        if (stage == "leadin") answer.Route = "ruling";
        if (answer.Route != "talk") answer.Speech.Clear();

        var probe = new TurnPlan { Narration = answer.Narration, Speech = answer.Speech.ToList() };
        if (answer.Route == "talk")
            probe.Interpretation.Acts.Add(new PlanAct { Kind = answer.Speech.Count > 0 ? "say" : "ask_dm", ActorId = State.PlayerId });
        PlanValidator.Normalise(probe);
        PlanProblems problems;
        lock (_stateLock)
            problems = PlanValidator.Validate(_g, probe, packet.SuppliedIds, combat: false, dmInitiated: answer.Route != "talk",
                ordinaryWord: OrdinaryWords(new[] { packet.User, packet.Shown }, answer.Speech.Select(l => l.Text ?? "").Append(answer.Narration)));
        if (_g.Options.CheckFigures) PlanValidator.FigureProblems(probe, FiguresOnRecord(packet), problems, FigureLedger());
        if (answer.Route != "talk" && (answer.Narration.Length == 0 || answer.Narration.Length > 700)) problems.Add("LEADIN_SHAPE", "The lead-in must be one or two sentences.");
        if (problems.Ok && answer.Route == "talk")
            foreach (var (code, message) in await KeeperAsync(answer.Speech.Select(l => ((string?)l.SpeakerId, l.Text ?? "")).Append((null, answer.Narration)), [], trace, ct).ConfigureAwait(false))
                problems.Add(code, message);
        answer.Problems.AddRange(problems.Messages);
        answer.Codes.AddRange(problems.Codes);
        answer.Ok = problems.Ok;
        return answer;
    }

    /// <summary>
    /// A non-combat player turn with the lean stage first. Plain talk is answered by the lean call alone. Anything
    /// that needs a ruling gets its lead-in from the lean call and its plan from the ruling call: one after the
    /// other, or side by side when the keyword router already sees an attempt.
    /// </summary>
    private async Task<(TurnPacket Packet, TurnPlan? Plan)> RunLeanFirstAsync(string text, string? addressee, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        string schema = _g.Options.LazyOutcomes ? TurnPlanSchema.JsonLazy() : TurnPlanSchema.Json();
        bool oneVoice = _g.Options.OneVoice || _g.Options.AlternateLeadIn && Story.Drama.LeadInLast;
        if (oneVoice && _g.Options.ParallelLeadIn && LooksLikeAttempt(text))
        {
            trace.Path = "ruling";
            var packetAlone = BuildPacket("dm_turn", text, addressee, null);
            Story.Drama.LeadInLast = false;
            return (packetAlone, await ObtainPlanAsync(packetAlone, emit, trace, dmInitiated: false, ct, schema: schema).ConfigureAwait(false));
        }
        if (_g.Options.ParallelLeadIn && LooksLikeAttempt(text))
        {
            trace.Path = "leadin|ruling";
            var leadPacket = BuildPacket("leadin", text, addressee, null, lean: true);
            var fullPacket = BuildPacket("dm_turn", text, addressee, null, leadInElsewhere: true);
            var gate = new GatedEmit(emit);
            var fullTask = Task.Run(() => ObtainPlanAsync(fullPacket, gate.Emit, trace, dmInitiated: false, ct, schema: schema, leadIn: LeadInPlaceholder), CancellationToken.None);
            LeanAnswer lead;
            try { lead = await RunLeanAsync(leadPacket, TurnPlanSchema.LeadIn, "leadin", emit, trace, ct).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { await fullTask.ConfigureAwait(false); } catch (Exception) { /* cancelled with us */ }
                throw;
            }
            string leadIn = SettleLeadIn(lead, emit, trace);
            LogStage(leadPacket, trace, lead, "leadin");
            gate.Open(leadIn, NameWords());
            var plan = await fullTask.ConfigureAwait(false);
            if (plan is not null) FollowLeadIn(plan, leadIn);
            return (fullPacket, plan);
        }

        var leanPacket = BuildPacket("talk", text, addressee, null, lean: true);
        // The lean call names its route before it writes anything else. On "ruling" the ruling call starts at once,
        // beside the lead-in still being written, so an attempt the keyword router missed does not wait for it.
        Task<TurnPlan?>? early = null;
        TurnPacket? earlyPacket = null;
        GatedEmit? earlyGate = null;
        using var earlyStop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        void OnRoute(string route)
        {
            trace.RouteAtMs = trace.Clock.ElapsedMilliseconds;
            if (route == "ruling")
            {
                StartRuling();
                if (oneVoice) earlyGate?.Open("", NameWords());   // nobody else is speaking: it need not wait
            }
            else earlyStop.Cancel();   // plain talk: the ruling started on a guess is not wanted
        }
        void StartRuling()
        {
            if (early is not null || !_g.Options.ParallelLeadIn || !_g.Options.EarlyRoute) return;
            earlyPacket = BuildPacket("dm_turn", text, addressee, null, leadInElsewhere: !oneVoice);
            earlyGate = new GatedEmit(emit);
            var (p, g) = (earlyPacket, earlyGate);
            early = Task.Run(() => ObtainPlanAsync(p, g.Emit, trace, dmInitiated: false, earlyStop.Token, schema: schema, leadIn: oneVoice ? null : LeadInPlaceholder), CancellationToken.None);
        }
        // Measured: the lean call names its route only after its hidden reasoning, about three seconds in. Words that do
        // not end on a question nearly always need a ruling, so it starts now and is dropped if the answer is "talk".
        if (_g.Options.SpeculativeRuling && !EndsOnQuestion(text)) StartRuling();
        LeanAnswer answer;
        try { answer = await RunLeanAsync(leanPacket, TurnPlanSchema.Lean, "talk", emit, trace, ct, OnRoute, talkOnly: oneVoice).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            if (early is not null) { try { await early.ConfigureAwait(false); } catch (Exception) { /* cancelled with us */ } }
            throw;
        }
        if (early is not null && earlyStop.IsCancellationRequested)
        {
            try { await early.ConfigureAwait(false); } catch (Exception) { /* dropped on purpose */ }
            early = null;
        }
        if (oneVoice && answer.Route != "talk") Story.Drama.LeadInLast = false;
        if (oneVoice && early is not null && earlyPacket is not null && earlyGate is not null)
        {
            trace.Path = "talk>ruling";
            LogStage(leanPacket, trace, answer, "one_voice");
            earlyGate.Open("", NameWords());
            string steppedIn = "";
            // With one voice as the rule nothing written blind is shown, however long the ruling takes: in the first session
            // with it the quick call's line stepped in on 12 turns and told what the ruling then told otherwise.
            if (!_g.Options.OneVoice && answer is { Ok: true, Route: "ruling", Narration.Length: > 0 })
            {
                long left = _g.Options.SilenceMs - trace.Clock.ElapsedMilliseconds;
                if (left > 0) await Task.WhenAny(early, Task.Delay((int)left, ct)).ConfigureAwait(false);
                if (!early.IsCompleted && earlyGate.StepIn(answer.Narration, NameWords(), () =>
                    {
                        if (trace.FirstTextMs < 0) trace.FirstTextMs = trace.Clock.ElapsedMilliseconds;
                        SettleLeadIn(answer, emit, trace);
                    })) { steppedIn = answer.Narration; trace.Path = "talk>ruling+leadin"; }
            }
            var alone = await early.ConfigureAwait(false);
            if (alone is not null && steppedIn.Length > 0) FollowLeadIn(alone, steppedIn);
            return (earlyPacket, alone);
        }
        if (early is not null && earlyPacket is not null && earlyGate is not null)
        {
            trace.Path = "leadin>ruling";
            string leadIn = SettleLeadIn(answer, emit, trace);
            trace.Rejections.AddRange(answer.Codes.Where(c => c is not "LEADIN_SHAPE"));
            LogStage(leanPacket, trace, answer, "leadin");
            earlyGate.Open(leadIn, NameWords());
            var earlyPlan = await early.ConfigureAwait(false);
            if (earlyPlan is not null) FollowLeadIn(earlyPlan, leadIn);
            return (earlyPacket, earlyPlan);
        }
        if (answer.Ok && answer.Route == "talk")
        {
            trace.Path = "talk";
            // Talk takes time too: a minute an exchange, so a long conversation moves the clock.
            var talk = new TurnPlan { Narration = answer.Narration, Speech = answer.Speech, Resolution = "none", DmNotes = answer.Notes, TimeMinutes = 1 };
            talk.Interpretation.Summary = text.Length > 160 ? text[..160] : text;
            talk.Interpretation.Acts.Add(new PlanAct
            {
                Kind = answer.Speech.Count > 0 ? "say" : "ask_dm", ActorId = State.PlayerId,
                TargetIds = answer.Speech.Select(l => l.SpeakerId).Distinct().ToList(),
            });
            // "I go back to Savelle and tell her…" is talk, but it also crosses the square: whoever is spoken to that way is walked to.
            if (State.Encounter is not { Over: false } && SetsOff.IsMatch(text)
                && Story.Register.Seed(text).Hits.Where(h => h.Match == "alias" && answer.Speech.Any(l => l.SpeakerId == h.EntityId)).Select(h => h.EntityId).FirstOrDefault() is { } goal
                && State.Creatures.TryGetValue(goal, out var there) && !there.Dead && there.LocationId == State.CurrentLocationId && !_g.IsPartyMember(goal) && there.Pos.DistanceFeet(State.Leader.Pos) > 10)
            {
                talk.Effects.Add(new DmEffect { Type = "walk_to", Where = "near:" + goal });
                talk.Interpretation.Acts.Add(new PlanAct { Kind = "attempt", ActorId = State.PlayerId, Goal = "walk over to them", TargetIds = { goal } });
            }
            talk.LooseEnd = answer.LooseEnd;
            talk.Settled = answer.Settled;
            lock (_stateLock) LedgerToProposals(talk);
            PlanValidator.Normalise(talk);
            trace.Attempts.Add(new Attempt { Raw = answer.Raw, Ms = trace.Clock.ElapsedMilliseconds, Model = answer.Model });
            return (leanPacket, talk);
        }

        trace.Path = "leadin+ruling";
        string told = answer.Route == "talk" || oneVoice ? SettleLeadIn(null, emit, trace, answer.Streamed) : SettleLeadIn(answer, emit, trace);
        trace.Rejections.AddRange(answer.Codes.Where(c => c is not "LEADIN_SHAPE"));
        LogStage(leanPacket, trace, answer, answer.Route == "talk" ? "talk_rejected" : "leadin");
        emit(TurnUpdate.Of(TurnUpdateKind.Thinking));
        var packet = BuildPacket("dm_turn", text, addressee, null, leadIn: told);
        var ruled = await ObtainPlanAsync(packet, emit, trace, dmInitiated: false, ct, schema: schema, leadIn: told).ConfigureAwait(false);
        return (packet, ruled);
    }

    /// <summary>
    /// The DM's own bookkeeping of set-ups: a loose end it just opened and those its telling settled become ordinary
    /// thread proposals. Anything that does not fit the ledger is left out; a turn is never repaired over bookkeeping.
    /// Call under the state lock.
    /// </summary>
    internal void LedgerToProposals(TurnPlan plan)
    {
        var open = Story.Trackers.OpenLooseEnds();
        int closing = 0;
        // Shown and said to be shown: words cannot be compared when the adventure is in one language and the telling in another.
        foreach (string id in plan.Settled.Distinct().Where(id => id.StartsWith("clk:", StringComparison.Ordinal) && !plan.PortentsShown.Contains(id))) plan.PortentsShown.Add(id);
        foreach (string id in plan.Settled.Distinct())
            if (open.Any(t => t.Id == id) && !plan.Proposals.Any(p => p.Kind == ProposalKinds.CloseThread && p.ThreadId == id))
            {
                plan.Proposals.Add(new Proposal { Kind = ProposalKinds.CloseThread, ThreadId = id, Resolved = true, Reason = PlayerJournal.ClosedInTheTelling });
                closing++;
            }
        plan.Settled.Clear();
        string title = plan.LooseEnd.Trim().TrimEnd('.');
        plan.LooseEnd = "";
        if (title.Length is < 4 or > 140 || open.Count - closing >= ThreadTypes.MaxOpenLooseEnds) return;
        // The same thing named again is not a new debt.
        if (Story.Trackers.Threads.Any(t => t.IsOpen && (Dm.Core.Story.Text.TextNorm.Fold(t.Title) == Dm.Core.Story.Text.TextNorm.Fold(title) || Trackers.SameMatter(t.Title, title)))) return;
        if (plan.Proposals.Any(p => p.Kind == ProposalKinds.OpenThread)) return;
        plan.Proposals.Add(new Proposal { Kind = ProposalKinds.OpenThread, Title = title, ThreadType = ThreadTypes.LooseEnd });
    }

    /// <summary>World time that must pass on a clock before the DM may ask for its next segment.</summary>
    public const int ClockRestMinutes = 240;

    /// <summary>
    /// A clock tells days, not exchanges. The DM shows a portent, asks for the segment that goes with it, is handed the
    /// next portent, and so runs a five-day countdown in a quarter of an hour of talk. A segment asked for within
    /// <see cref="ClockRestMinutes"/> of the clock's last advance is left out without a repair; the days, the factions
    /// and neglect move clocks as before. Call under the state lock.
    /// </summary>
    internal void HoldClocks(TurnPlan plan)
    {
        bool TooSoon(Proposal p) => p.Kind == ProposalKinds.RequestClockTick && (p.Delta ?? 0) > 0 && Story.Trackers.Clock(p.ClockId) is { } c
            && c.History.LastOrDefault(t => t.Delta > 0) is { } last && State.WorldMinutes - last.WorldMinutes < ClockRestMinutes;
        plan.Proposals.RemoveAll(TooSoon);
        foreach (var (_, branch) in plan.Branches()) branch.Proposals.RemoveAll(TooSoon);
    }

    /// <summary>Intents that are questions or recollection rather than something attempted: the lean call answers those.</summary>
    private static readonly HashSet<string> AskingIntents = new() { "recall_lore", "ask_rule", "perceive", "read_person" };

    /// <summary>
    /// The keyword router's guess that this text is an attempt needing a ruling (so the lead-in and the ruling can
    /// start side by side). A wrong guess costs nothing but a slower answer: the ruling call can still answer talk.
    /// </summary>
    /// <summary>Verbs of laying hands on the world: plainly an attempt even when no rule card matches.</summary>
    private static readonly System.Text.RegularExpressions.Regex PhysicalVerbs = new(
        @"(?<![\p{L}])(grab|seiz|shov|push|pull|drag|haul|shak|kick|punch|hit |strik|throw|hurl|break|smash|forc|pry |pries|prise|lift|wrestl|tackl|pin |snatch|yank|tie |bind|attack|stab|slash|swing|draw my|" +
        @"agarr|empuj|arrastr|sacud|golpe|pate|romp|fuerz|forz|levant|lanzo|lanzar|atar |ato |atac|desenvain|tiro de|apuñal|" +
        // Trying, and working on someone: said in the first person these are attempts too.
        @"try to|tries to|attempt|lying|lie to|bluff|convinc|persuad|talk \w+ into|talk the \w+ ?\w* into|threaten|stare down|stares down|stare \w+ ?\w* ?\w* down|intimidat|haggl|bargain|trick |deceiv|distract|sneak|creep|" +
        @"climb|jump|leap|vault|swim|pick the lock|stamping|" +
        @"intento |intentar|trato de|miento|mintiendo|convenc|persuad|amenaz|regate|engañ|me escabull|a hurtadillas|trepo|trepar|salto|saltar)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public static bool LooksLikeAttempt(string text)
    {
        if (Waits(text) || GetsGoing(text)) return true;   // the hours that pass are the ruling's to tell
        var intents = IntentGuess.Guess(text);
        // English verbs count only in the first person ("Who pushed the price up?" is a question about someone else).
        bool physical = PhysicalVerbs.IsMatch(text) && (System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\p{L}])(I|I'll|I'm|we)(?![\p{L}])") || !System.Text.RegularExpressions.Regex.IsMatch(text, @"(?<![\p{L}])(the|and|who|what)(?![\p{L}])", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        if (!physical && (intents.Count == 0 || intents.All(AskingIntents.Contains))) return false;
        string t = text.Trim();
        // A bare question ("could I climb that?", "what if I bribed him?") is not an attempt.
        if (t.EndsWith('?') && !t.Contains('.') && !t.Contains('"')) return false;
        return true;
    }

    /// <summary>Do the player's words end on a question? Those are nearly always talk; everything else usually is not.</summary>
    public static bool EndsOnQuestion(string text) => text.TrimEnd(' ', '\n', '\r', '\t', '"', '”', '’', '\'', '»', ')').EndsWith('?');

    /// <summary>The words of everybody's names: two sentences about the same person are not the same sentence.</summary>
    private HashSet<string> NameWords() =>
        new(Story.Register.OfKind(EntityKinds.Npc).SelectMany(e => e.AllNames()).Append(State.Player.Name).SelectMany(n => Dm.Core.Story.Text.TextNorm.ContentSet(n)), StringComparer.Ordinal);

    private void FollowLeadIn(TurnPlan plan, string leadIn)
    {
        plan.LeadIn = leadIn;
        string rest = ToldTwice.Strip(plan.Narration, leadIn, NameWords());
        // Something must follow the lead-in: when the telling is all there is, it stays.
        if (rest.Length > 0 || plan.Speech.Count > 0) plan.Narration = rest;
    }

    private const string LeadInPlaceholder = "\u2026";

    /// <summary>A valid lead-in becomes a final paragraph for the client; an invalid one is withdrawn. Returns what stands.</summary>
    private string SettleLeadIn(LeanAnswer? lead, Action<TurnUpdate> emit, TurnTrace trace, bool streamed = false)
    {
        if (lead is { Ok: true, Narration.Length: > 0 })
        {
            trace.Streamed = false;   // the paragraph is final; a later repair must not withdraw it
            emit(TurnUpdate.Of(TurnUpdateKind.Narration, lead.Narration));
            Story.Drama.LeadInLast = true;
            return lead.Narration;
        }
        if (lead?.Streamed == true || streamed) emit(TurnUpdate.Of(TurnUpdateKind.NarrationReset));
        return "";
    }

    private void LogStage(TurnPacket packet, TurnTrace trace, LeanAnswer answer, string outcome)
    {
        if (!_g.Options.LogTurns) return;
        try
        {
            var validation = new { outcome, route = answer.Route, ok = answer.Ok, problems = answer.Problems, tools = packet.ToolCalls.ToList(), stages = trace.Stages.ToList() };
            _g.Store.LogTurn(State.Meta.CampaignId, State.Meta.BranchId, State.Revision, packet.Task, Json.Serialize(packet.Manifest), packet.User, answer.Raw, Json.Serialize(validation, true));
        }
        catch (Exception) { /* the log is for debugging */ }
    }

    // ------------------------------------------------------------------ outcome narration (after the roll)

    private sealed class OutcomeText
    {
        public string Narration { get; set; } = "";
        public List<SpokenLine> Speech { get; set; } = new();
    }

    private sealed class Pregenerated
    {
        public string Key = "";
        public CancellationTokenSource Cts = new();
        public Task<(Dictionary<string, OutcomeText>? Texts, ModelResponse? Response)> Task = null!;
        public string Prompt = "";
    }

    private Pregenerated? _pregen;

    private static string BranchLabel(string name) => name switch
    {
        "on_great_success" => "the roll succeeded by a wide margin",
        "on_success" => "the roll succeeded",
        "on_bad_failure" => "the roll failed by a wide margin",
        _ => "the roll failed",
    };

    private ModelRequest OutcomeRequest(TurnPlan plan, IReadOnlyList<(string Name, OutcomeBranch Branch)> branches, string playerText, bool rolled, out TurnPacket packet)
    {
        var tail = new StringBuilder();
        tail.Append("=== THE CHECK (stakes and consequences were fixed before the roll) ===\n");
        if (playerText.Length > 0) tail.Append("The player's words: ").Append(playerText.Trim()).Append('\n');
        string told = (plan.LeadIn + " " + plan.Narration).Trim();
        if (told.Length > 0) tail.Append("Already told this turn: ").Append(told).Append('\n');
        foreach (var l in plan.Speech) tail.Append($"Already said by [{l.SpeakerId}]: \"{l.Text}\"\n");
        if (plan.Check is { } c) tail.Append($"The check: {CheckLabel(c.Ability, c.Skill)}, rolled by [{c.ActorId}]. Stakes as told: {c.Stakes}\n");
        tail.Append(rolled ? "\nThe dice have been rolled. Write this outcome:\n" : "\nThe dice have not been rolled yet. Write every one of these outcomes, each as if it were the one that happens:\n");
        foreach (var (name, b) in branches)
        {
            tail.Append($"- {(rolled ? "" : $"`{name}` — ")}{BranchLabel(name)}. Binding consequence: {b.Consequence}\n");
            if (b.Effects.Count > 0) tail.Append("  Engine effects that will be applied: ").Append(Json.Serialize(b.Effects)).Append('\n');
            var intro = b.Proposals.Concat(plan.Proposals).Where(p => p.Kind == ProposalKinds.IntroduceEntity && !string.IsNullOrWhiteSpace(p.Name)).ToList();
            if (intro.Count > 0) tail.Append("  New this turn (may be named and may speak): ").AppendJoin("; ", intro.Select(p => $"{p.Name} [{p.EntityId}] — {p.OneLine}")).Append('\n');
        }
        packet = BuildPacket("outcome", null, null, null, lean: true, tail: tail.ToString());
        string schema = rolled && branches.Count == 1
            ? """{"type":"object","properties":{"narration":{"type":"string"},"speech":{"type":"array","items":{"type":"object","properties":{"speaker_id":{"type":"string"},"text":{"type":"string"}},"required":["speaker_id","text"],"additionalProperties":false}}},"required":["narration","speech"],"additionalProperties":false}"""
            : TurnPlanSchema.Outcome(branches.Select(b => b.Name));
        return AtTheTable(new ModelRequest
        {
            Role = "dm_outcome", System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = schema,
            MaxOutputTokens = 300 + 300 * branches.Count, Timeout = TimeSpan.FromSeconds(60),
        }, packet);
    }

    private static Dictionary<string, OutcomeText>? ParseOutcomes(ModelResponse response, IReadOnlyList<string> names, bool flat)
    {
        if (!response.Ok) return null;
        JsonElement root;
        if (response.Structured is { } st) root = st;
        else if (!JsonExtractor.TryExtractObject(response.Text, out root)) return null;
        try
        {
            var result = new Dictionary<string, OutcomeText>();
            if (flat)
            {
                var one = root.Deserialize<OutcomeText>(Json.Options);
                if (one is not null) result[names[0]] = one;
            }
            else
                foreach (string name in names)
                    if (root.TryGetProperty(name, out var el) && el.ValueKind == JsonValueKind.Object && el.Deserialize<OutcomeText>(Json.Options) is { } t) result[name] = t;
            foreach (var t in result.Values) { t.Narration = (t.Narration ?? "").Trim(); t.Speech ??= new(); }
            return result;
        }
        catch (JsonException) { return null; }
    }

    private static bool NeedsTelling(OutcomeBranch b) => b.Narration.Length == 0 && b.Consequence.Length > 0;

    /// <summary>
    /// While the player reads high stakes, write the telling of every outcome in the background, so the go-ahead
    /// plays without a wait. Nothing here touches state: the texts are validated when one of them is used.
    /// </summary>
    private void StartPregeneration(string key, TurnPlan plan, string playerText)
    {
        CancelPregeneration();
        if (!_g.Options.LazyOutcomes || !_g.Options.PregenerateOutcomes || plan.Check is null) return;
        var branches = plan.Branches().Where(b => NeedsTelling(b.Branch)).ToList();
        if (branches.Count == 0) return;
        try
        {
            var request = OutcomeRequest(plan, branches, playerText, rolled: false, out _);
            var names = branches.Select(b => b.Name).ToList();
            var pre = new Pregenerated { Key = key, Prompt = request.User };
            var model = _g.Model;
            var token = pre.Cts.Token;
            pre.Task = Task.Run(async () =>
            {
                try
                {
                    var response = await model.CompleteAsync(request, token).ConfigureAwait(false);
                    return (ParseOutcomes(response, names, flat: false), (ModelResponse?)response);
                }
                catch (Exception) { return ((Dictionary<string, OutcomeText>?)null, (ModelResponse?)null); }
            }, CancellationToken.None);
            _pregen = pre;
        }
        catch (Exception) { _pregen = null; }
    }

    private void CancelPregeneration()
    {
        if (_pregen is not { } p) return;
        _pregen = null;
        try { p.Cts.Cancel(); } catch (Exception) { /* already gone */ }
    }

    /// <summary>
    /// Fills in the telling of the branch the dice chose. The consequence and effects are already fixed and
    /// validated; this can only choose words. If the words fail validation or the model is away, the consequence
    /// sentence itself is told. Never throws.
    /// </summary>
    private async Task FillOutcomeAsync(TurnPlan plan, string name, OutcomeBranch branch, IReadOnlySet<string> supplied, string playerText, string? pregenKey,
        Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        long started = trace.Clock.ElapsedMilliseconds, first = -1;
        OutcomeText? text = null;
        ModelResponse? response = null;
        TurnPacket? asked = null;
        string prompt = "";
        bool streamed = false;
        string stage = "outcome";
        try
        {
            if (_pregen is { } pre && pregenKey is not null && pre.Key == pregenKey)
            {
                _pregen = null;
                stage = "outcome_pregen";
                prompt = pre.Prompt;
                try
                {
                    var (texts, resp) = await pre.Task.WaitAsync(TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
                    response = resp;
                    texts?.TryGetValue(name, out text);
                }
                catch (TimeoutException) { try { pre.Cts.Cancel(); } catch (Exception) { } }
            }
            if (text is null && _g.Options.LazyOutcomes)
            {
                stage = "outcome";
                var request = OutcomeRequest(plan, new[] { (name, branch) }, playerText, rolled: true, out var packet);
                prompt = packet.User;
                asked = packet;
                var acc = new StringBuilder();
                int shown = 0;
                await foreach (var chunk in _g.Model.StreamAsync(request, ct).ConfigureAwait(false))
                {
                    if (chunk.TextDelta is { Length: > 0 } delta)
                    {
                        acc.Append(delta);
                        string? narration = PartialJson.ReadStringField(acc.ToString(), "narration");
                        if (narration is not null && narration.Length > shown && narration.IndexOf('{') < 0)
                        {
                            if (first < 0) first = trace.Clock.ElapsedMilliseconds;
                            streamed = true;
                            emit(TurnUpdate.Of(TurnUpdateKind.NarrationDelta, narration[shown..]));
                            shown = narration.Length;
                        }
                    }
                    if (chunk.Final is { } f) response = f;
                }
                if (response is not null) ParseOutcomes(response, new[] { name }, flat: true)?.TryGetValue(name, out text);
            }
        }
        catch (Exception) { text = null; }   // cancellation included: the roll has happened, the turn must be committed
        AddStage(trace, stage, response, started, first);

        bool ok = false;
        if (text is { Narration.Length: > 0 })
        {
            var probe = new TurnPlan
            {
                Narration = text.Narration, Speech = text.Speech,
                Proposals = plan.Proposals.Concat(branch.Proposals).Where(p => p.Kind == ProposalKinds.IntroduceEntity).ToList(),
                // Whoever the plan itself brings into the scene may be described and may speak.
                Effects = plan.Effects.Concat(branch.Effects).Where(e => e.Type is "move_creature" or "spawn_creature").ToList(),
            };
            // Words given to somebody who is not on record ("a washerwoman") or not here ("he shouts from above") are kept
            // as something heard, not thrown away with the whole telling.
            var unknown = text.Speech.Where(l => !Story.Scene.Present.Contains(l.SpeakerId) && !_g.IsPartyMember(l.SpeakerId) && probe.Effects.All(e => !e.TargetIds.Contains(l.SpeakerId)) && probe.Effects.All(e => e.NewId != l.SpeakerId) && probe.Proposals.All(p => p.EntityId != l.SpeakerId)).ToList();
            if (unknown.Count > 0)
            {
                foreach (var l in unknown) text.Speech.Remove(l);
                text.Narration = text.Narration.TrimEnd() + " " + string.Join(" ", unknown.Select(l => Tongue() == "es" ? $"«{l.Text.Trim()}»" : $"“{l.Text.Trim()}”"));
                probe.Narration = text.Narration; probe.Speech = text.Speech;
            }
            PlanValidator.Normalise(probe);
            // A secret this outcome was ruled to bring out is no leak when it is told: the confession the dice earned must be heard.
            foreach (var p in plan.Proposals.Concat(branch.Proposals).Where(p => p.Kind == ProposalKinds.RevealSecret && p.SecretId is not null))
                probe.Proposals.Add(new Proposal { Kind = p.Kind, SecretId = p.SecretId, Quote = probe.Narration.Length > 80 ? probe.Narration[..80] : probe.Narration });
            PlanProblems problems;
            lock (_stateLock)
                problems = PlanValidator.Validate(_g, probe, supplied, combat: false, dmInitiated: true,
                    ordinaryWord: OrdinaryWords(new[] { prompt }, text.Speech.Select(l => l.Text ?? "").Append(text.Narration).Append(branch.Consequence).Append(plan.Narration).Append(plan.LeadIn)));
            if (text.Narration.Length > 900) problems.Add("NARRATION_TOO_LONG", "The outcome narration is too long.");
            ok = problems.Ok;
            if (!ok) trace.Rejections.AddRange(problems.Codes.Select(c => "OUTCOME_" + c));
            trace.OutcomeProblems.AddRange(problems.Messages);
        }
        if (ok)
        {
            branch.Narration = text!.Narration;
            branch.Speech = text.Speech;
            if (asked is not null && response is not null) { Seated(asked, response); TakeSeat(asked); }
        }
        else
        {
            if (streamed) emit(TurnUpdate.Of(TurnUpdateKind.NarrationReset));
            if (!trace.Rejections.Any(r => r.StartsWith("OUTCOME_", StringComparison.Ordinal))) trace.Rejections.Add("OUTCOME_UNAVAILABLE");
            branch.Narration = branch.Consequence;   // fixed before the roll: an honest, if plain, telling
        }
    }
}
