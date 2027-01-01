using Dm.Core.Common;
using Dm.Core.Director;
using Dm.Core.Llm;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.World;
using Dm.Core.World.Spatial;
using RulesSight = Dm.Core.Rules.Sight;
using WorldSight = Dm.Core.World.Spatial.Sight;

namespace Dm.Core.Campaign;

public sealed class SessionOptions
{
    /// <summary>Clock for save timestamps only; never read by rules.</summary>
    public Func<string> UtcNow { get; set; } = () => DateTime.UtcNow.ToString("o");
    /// <summary>Run scene summaries in the background after a scene closes.</summary>
    public bool BackgroundSummaries { get; set; } = true;
    /// <summary>Keep a file per character of what they learn, written by a model from the lines they heard.</summary>
    public bool CharacterFiles { get; set; } = true;
    /// <summary>Have a model read each answer for a secret given away in other words and for a character who knows too much.</summary>
    public bool Keeper { get; set; } = true;
    /// <summary>Write the turn log (context, plan, validation) for <c>/debug last</c>.</summary>
    public bool LogTurns { get; set; } = true;
    /// <summary>Let simple chat with minor NPCs run on the <c>npc_minor</c> role.</summary>
    public bool MinorNpcFastPath { get; set; } = true;
    /// <summary>Named characters answer plain talk from a call of their own that knows only what they know, playing a brief the DM wrote.</summary>
    public bool Cast { get; set; } = true;
    /// <summary>Every few turns the DM rereads the story in the background and notes what only the telling established, and what absent people did.</summary>
    public bool Notebook { get; set; } = true;
    /// <summary>The DM keeps one conversation, continued from turn to turn and closed with a handoff, instead of a call that knows only its packet.</summary>
    public bool Table { get; set; } = Environment.GetEnvironmentVariable("DM_TABLE") is "1" or "agent";
    /// <summary>In that conversation the DM may look things up in the engine's record and keep notes, by tools, before it answers.</summary>
    public bool TableTools { get; set; } = Environment.GetEnvironmentVariable("DM_TABLE") == "agent";
    /// <summary>Tokens that conversation may add to its first prompt before it is closed.</summary>
    public int CloseAfter { get; set; } = 60_000;
    /// <summary>How many are enough once the scene it began in is over.</summary>
    public int CloseAfterScene { get; set; } = 20_000;
    /// <summary>Ask the <c>dm_fast</c> role for a flavour line at combat beats (first blood, a kill, the end).</summary>
    public bool CombatFlavour { get; set; } = true;
    /// <summary>Refuse a count (13 or more, not round, not a measure) that appears nowhere in what the DM was shown.</summary>
    public bool CheckFigures { get; set; } = true;
    /// <summary>Start the ruling call as soon as the lean call's first field says "ruling", beside the lead-in still being written.</summary>
    public bool EarlyRoute { get; set; } = true;
    /// <summary>
    /// When the player's words do not end on a question, start the ruling together with the lean call and drop it the
    /// moment the lean call answers "talk". Costs a cancelled call on some talk turns; needs <see cref="EarlyRoute"/>.
    /// </summary>
    public bool SpeculativeRuling { get; set; } = true;
    public int MaxRepairs { get; set; } = 2;
    /// <summary>
    /// Answer plain talk, questions and looking around with one lean call (<c>dm_lean</c>), and let the same call write
    /// the lead-in when the turn needs a ruling. Off: every free-text turn is one full <c>dm_turn</c> plan.
    /// </summary>
    public bool LeanTalk { get; set; } = true;
    /// <summary>When the keyword router already sees an attempt, run the lead-in and the ruling side by side.</summary>
    public bool ParallelLeadIn { get; set; } = true;
    /// <summary>
    /// A lead-in hides the wait but is written blind beside the ruling, and can only describe what stands about. With this on, an
    /// attempt after one that had a lead-in is told by the ruling alone, in one voice.
    /// </summary>
    public bool AlternateLeadIn { get; set; } = true;
    /// <summary>
    /// Every attempt is told by the ruling alone. The blind lead-in kept producing a still picture that answered nothing, a first line the
    /// ruling told over again, or something the ruling undid; the owner accepts the longer wait (2027-01-01).
    /// </summary>
    public bool OneVoice { get; set; } = true;
    /// <summary>On such a turn, how long the ruling may stay silent before the opening line the quick call wrote is shown after all.</summary>
    public int SilenceMs { get; set; } = 7000;
    /// <summary>
    /// The ruling fixes one binding consequence per outcome before the roll; the telling of the outcome the dice chose
    /// is written afterwards (<c>dm_outcome</c>). Off: every branch is narrated in full before the roll.
    /// </summary>
    public bool LazyOutcomes { get; set; } = true;
    /// <summary>While high stakes wait for the player's go-ahead, write every outcome's telling in the background.</summary>
    public bool PregenerateOutcomes { get; set; } = true;
    /// <summary>After a long rest the DM tells what the world did during those eight hours (one DM beat).</summary>
    public bool DmAfterRest { get; set; } = true;
    /// <summary>What a scene summary names as left hanging becomes a loose end the DM owes (the set-up ledger's safety net).</summary>
    public bool LedgerFromSummaries { get; set; } = true;
    /// <summary>Show the stakes of a check as a draft (<see cref="TurnUpdateKind.StakesDraft"/>) as soon as they have streamed.</summary>
    public bool EarlyStakes { get; set; } = true;
}

/// <summary>
/// The one facade a client uses to play a campaign. Deterministic commands are synchronous and return a
/// <see cref="CommandOutcome"/>; anything that needs the Dungeon Master model is an async stream of
/// <see cref="TurnUpdate"/>s. Every committed command is saved through the <see cref="CampaignStore"/>.
/// A session is not thread-safe: call it from one thread (or one async flow) at a time. While an async turn is
/// running, synchronous commands are refused with "busy".
/// </summary>
public sealed partial class GameSession : IDisposable
{
    public GamePacks Packs { get; }
    public CampaignState State { get; private set; }
    public SessionOptions Options { get; }
    internal CampaignStore Store { get; }
    internal IChatModel Model { get; }
    internal RulesContext Ctx { get; private set; } = null!;
    internal TurnDirector Director { get; }
    private MapGrid? _grid;
    private string _gridFor = "";
    private int _busy;
    private readonly bool _ownsStore;

    public string CampaignId => State.Meta.CampaignId;
    public string BranchId => State.Meta.BranchId;
    public long Revision => State.Revision;
    public GameMode Mode => State.Mode;
    public bool Busy => _busy != 0;
    public bool HasPendingBeats => State.PendingBeats.Count > 0;

    internal GameSession(GamePacks packs, CampaignStore store, IChatModel model, CampaignState state, SessionOptions? options, bool ownsStore = false)
    {
        Packs = packs;
        Store = store;
        Model = model;
        State = state;
        Options = options ?? new SessionOptions();
        _ownsStore = ownsStore;
        Director = new TurnDirector(this);
        if (state.CurrentLocationId.Length > 0 && state.Locations.ContainsKey(state.CurrentLocationId)) RebuildContext();
    }

    /// <summary>Opens a saved campaign branch.</summary>
    public static GameSession Open(GamePacks packs, CampaignStore store, IChatModel model, string campaignId, string branchId = "main", SessionOptions? options = null)
    {
        var (_, json) = store.Load(campaignId, branchId);
        var state = CampaignState.Deserialize(json);
        state.Meta.BranchId = branchId;
        var session = new GameSession(packs, store, model, state, options);
        session.SyncDaylight();
        session.StepOutOfFires();   // a save from before the sky or the lamps followed the clock opens in the right light
        return session;
    }

    public void Dispose()
    {
        Director.CloseTools();
        if (_ownsStore) Store.Dispose();
    }

    // ------------------------------------------------------------------ context plumbing

    internal DramaManager Drama => Packs.Drama;
    internal StoryState Story => State.Story;
    internal LocationMap Map => State.Map;
    internal string Lang => State.Meta.Language;

    /// <summary>Builds the rules context over the current map. Creatures, RNG and encounter are the state's own objects.</summary>
    internal void RebuildContext()
    {
        var events = Ctx?.Events ?? new List<GameEvent>();
        Ctx = new RulesContext(Packs.Rules, State.Creatures, State.Map, State.Rng.Get(RngStreams.Mechanics))
        {
            Encounter = State.Encounter, WorldMinutes = State.WorldMinutes, NextSeq = State.NextSeq, Events = events,
        };
        _grid = null;
    }

    internal MapGrid Grid
    {
        get
        {
            if (_grid is null || _gridFor != State.CurrentLocationId)
            {
                _grid = MapGrid.Build(State.Map);
                _gridFor = State.CurrentLocationId;
            }
            return _grid;
        }
    }

    internal void InvalidateGrid() => _grid = null;

    internal string NewEventId() => $"ev:{State.NextSeqPeek(Ctx):000000}";

    internal GameEvent Emit(string type, string text, string? actorId = null, string? targetId = null) =>
        Ctx.Emit(new GameEvent(type, text, actorId, targetId));

    internal GameEvent Emit(GameEvent e) => Ctx.Emit(e);

    /// <summary>Takes the events emitted since the last call.</summary>
    internal List<GameEvent> TakeEvents()
    {
        var list = Ctx.Events.ToList();
        Ctx.Events.Clear();
        return list;
    }

    /// <summary>
    /// Diagnostics: the changing part of the prompt the DM would get for this text right now (nothing is called or
    /// changed). Used by the simulation harness to check that a save and reload reproduces the same context.
    /// </summary>
    public string PreviewPrompt(string playerText) => Director.BuildPacket("dm_turn", playerText, null, null).User;

    /// <summary>The request a ruling (or the quick call that answers plain talk) makes with this changing part of the prompt (to ask again for a logged turn).</summary>
    public Dm.Core.Llm.ModelRequest RulingRequest(string user, bool talk = false) => Director.RulingRequest(user, talk);

    private bool Enter() => Interlocked.CompareExchange(ref _busy, 1, 0) == 0;
    private void Leave() => Interlocked.Exchange(ref _busy, 0);

    internal CommandOutcome Fail(string error) => new() { Ok = false, Error = error, View = BuildView(), Revision = State.Revision, HasPendingBeats = HasPendingBeats };

    /// <summary>Runs one synchronous command: guards re-entrancy, post-processes events, commits and builds the outcome.</summary>
    private CommandOutcome Run(Func<CommandOutcome, string?> body, bool keepPending = false)
    {
        if (!Enter()) return new CommandOutcome { Ok = false, Error = "busy: the Dungeon Master is resolving a turn.", Revision = State.Revision };
        try
        {
            DrainBackground();
            var outcome = new CommandOutcome();
            string? error = body(outcome);
            if (error is not null)
            {
                // A refused command changes nothing; any events it emitted while probing are dropped.
                Ctx.Events.Clear();
                outcome.Ok = false;
                outcome.Error = error;
                outcome.View = BuildView();
                outcome.Revision = State.Revision;
                outcome.HasPendingBeats = HasPendingBeats;
                return outcome;
            }
            // Doing something else is a way of not going ahead: stated stakes do not wait through other actions.
            if (!keepPending && outcome.Escalate is null && State.Pending.Check is { } abandoned)
            {
                State.Pending.Check = null;
                Emit(new GameEvent(SessionEvents.StakesWithdrawn, "The attempt is withdrawn.", abandoned.ActorId));
            }
            var events = FinishCommand();
            AfterCommit();
            outcome.Events.AddRange(events);
            outcome.Narration.AddRange(CombatNarrator.Lines(this, events));
            outcome.Ok = true;
            outcome.Revision = State.Revision;
            outcome.HasPendingBeats = HasPendingBeats;
            outcome.View = BuildView();
            return outcome;
        }
        finally { Leave(); }
    }

    /// <summary>Post-processes pending events (deaths → facts, drama signals, encounter end), then commits. Returns the events.</summary>
    internal List<GameEvent> FinishCommand(string? requestId = null, string? inputSha = null, string? resultJson = null)
    {
        ProcessEngineEvents();
        if (SettleFallOutsideFight()) ProcessEngineEvents();
        var events = TakeEvents();
        Commit(events, requestId, inputSha, resultJson);
        return events;
    }

    // ------------------------------------------------------------------ party and presence

    internal bool IsPartyMember(string id) => State.PartyIds.Contains(id);

    internal IEnumerable<Creature> PresentCreatures() =>
        State.Creatures.Values.Where(c => c.LocationId == State.CurrentLocationId).OrderBy(c => c.Id, StringComparer.Ordinal);

    internal IEnumerable<Creature> PresentOthers() => PresentCreatures().Where(c => !IsPartyMember(c.Id));

    internal IReadOnlyList<(GridPos Pos, int RadiusFeet)> CarriedLights()
    {
        var list = new List<(GridPos, int)>();
        foreach (var c in PresentCreatures())
            foreach (var e in c.Effects)
                if (e.Bright > 0) list.Add((c.Pos, e.Bright));
        return list;
    }

    private HashSet<GridPos>? _visibleCache;
    private long _visibleStamp = -1;

    /// <summary>Cells any conscious party member sees now (line of sight, light, darkvision).</summary>
    internal HashSet<GridPos> VisibleCells()
    {
        long stamp = VisibilityStamp();
        if (_visibleCache is not null && stamp == _visibleStamp) return _visibleCache;
        var map = State.Map;
        var grid = Grid;
        var light = LightModel.ComputeAll(map, grid, CarriedLights());
        var result = new HashSet<GridPos>();
        foreach (var m in State.Party)
        {
            if (m.LocationId != State.CurrentLocationId || m.IsDown || Stats.HasFlag(Packs.Rules, m, r => r.CannotSee)) continue;
            int dark = Stats.Darkvision(Packs.Rules, m);
            foreach (var cell in WorldSight.FieldOfView(grid, m.Pos, 120))
            {
                if (!map.InBounds(cell)) continue;
                var level = light[map.Index(cell)];
                int feet = m.Pos.DistanceFeet(cell);
                if (level != LightLevel.Dark || feet <= Math.Max(5, dark)) result.Add(cell);
            }
            result.Add(m.Pos);
        }
        _visibleCache = result;
        _visibleStamp = stamp;
        return result;
    }

    private long _visTick;
    internal void TouchVisibility() { _visTick++; _visibleCache = null; }
    private long VisibilityStamp() => _visTick;

    /// <summary>Does the party see this creature right now? Hidden and invisible creatures are not seen.</summary>
    internal bool PartySees(Creature c)
    {
        if (IsPartyMember(c.Id)) return true;
        if (c.LocationId != State.CurrentLocationId) return false;
        if (!VisibleCells().Contains(c.Pos)) return false;
        foreach (var m in State.Party)
        {
            if (m.LocationId != State.CurrentLocationId || m.IsDown) continue;
            if (RulesSight.CanSee(Ctx, m, c)) return true;
        }
        return false;
    }

    /// <summary>
    /// Seen, or at arm's length and not hiding: somebody two steps off in the dark or round a prop is heard, answered and spoken to. Sight alone
    /// kept a girl the party was leading by the hand out of the scene, and ten answers that gave her a line were sent back. Not for enemies.
    /// </summary>
    internal bool PartyAware(Creature c) => PartySees(c)
        || (c.LocationId == State.CurrentLocationId && !c.Dead && c.Attitude != Rules.Attitude.Hostile && !Stats.ConditionIds(Packs.Rules, c).Contains("hidden")
            && State.Party.Any(m => !m.IsDown && m.LocationId == State.CurrentLocationId && m.Pos.DistanceFeet(c.Pos) <= 10));

    /// <summary>
    /// A foe in the running fight that nobody sees but that is at arm's length and not hiding: it is on the player's screen and can be named as a
    /// target. Offered as a target but missing from the view, it could be chosen and then not found: "Choose a target", twenty times over.
    /// </summary>
    /// Nor is a bowman who has loosed from the dark a secret any longer: nine bolts came out of nowhere at a hero who was shown nobody to answer.
    internal bool FeltInTheFight(Creature c) => Ctx.Encounter is { Over: false } enc && enc.Find(c.Id) is { } seat && !c.Dead && c.LocationId == State.CurrentLocationId
        && !Stats.ConditionIds(Packs.Rules, c).Contains("hidden")
        && (seat.GaveItselfAway || State.Party.Any(m => !m.IsDown && m.LocationId == State.CurrentLocationId && m.Pos.DistanceFeet(c.Pos) <= 10));

    internal bool PartySeesObject(MapObject o)
    {
        if (o.Flag("hidden")) return false;
        var visible = VisibleCells();
        foreach (var cell in o.Cells())
            if (visible.Contains(cell)) return true;
        return false;
    }

    /// <summary>Marks what the party sees as explored and remembered, and keeps the story's "present" list in step.</summary>
    internal void UpdatePerception()
    {
        TouchVisibility();
        var map = State.Map;
        var visible = VisibleCells();
        WorldSight.MarkExplored(map, visible);
        if (!State.SeenObjects.TryGetValue(map.Id, out var seen)) State.SeenObjects[map.Id] = seen = new List<string>();
        var seenSet = new HashSet<string>(seen);
        foreach (var o in map.Objects)
            if (!seenSet.Contains(o.Id) && PartySeesObject(o)) { seen.Add(o.Id); seenSet.Add(o.Id); }
        SyncPresence();
    }

    /// <summary>Story "present" = the party plus everyone the party perceives (sees, or is within 30 feet in line of sight).</summary>
    internal void SyncPresence()
    {
        var story = State.Story;
        if (story.Scene.LocationId != State.CurrentLocationId) return;
        string ev = NewEventId();
        foreach (var c in PresentOthers())
        {
            if (c.Dead) continue;
            bool perceived = PartyAware(c);
            bool present = story.Scene.Present.Contains(c.Id);
            if (perceived && !present && story.Register.Contains(c.Id))
            {
                story.EnterScene(c.Id, ev);
                Emit(new GameEvent(SessionEvents.CreatureSighted, $"{c.Name} comes into view.", c.Id).With("pos", c.Pos));
            }
        }
        foreach (var id in State.PartyIds)
            if (!story.Scene.Present.Contains(id)) story.Scene.Present.Add(id);
    }

    internal int PartyLevel => Math.Max(1, (int)Math.Round(State.Party.Select(c => (double)c.Level).DefaultIfEmpty(1).Average()));

    // ------------------------------------------------------------------ engine events → story

    private readonly HashSet<long> _processed = new();

    /// <summary>Turns engine events into canon facts and drama signals. Idempotent per event.</summary>
    internal void ProcessEngineEvents()
    {
        var story = State.Story;
        // Index-based: handlers may emit further events.
        for (int i = 0; i < Ctx.Events.Count; i++)
        {
            var e = Ctx.Events[i];
            if (!_processed.Add(e.Seq)) continue;
            string ev = $"ev:{e.Seq:000000}";
            switch (e.Type)
            {
                case RuleEvents.CreatureDied:
                {
                    string? id = e.TargetId ?? e.ActorId;
                    if (id is not null && story.Register.Contains(id))
                    {
                        CanonWriter.SetState(story, id, Predicates.Status, null, "dead", ev);
                        story.LeaveScene(id);
                    }
                    if (id is not null && IsPartyMember(id)) Drama.Observe(story, DramaSignal.Of(SignalKind.PcDowned, 1, eventId: ev));
                    break;
                }
                case RuleEvents.CreatureDowned:
                {
                    string? id = e.TargetId ?? e.ActorId;
                    if (id is not null && IsPartyMember(id)) Drama.Observe(story, DramaSignal.Of(SignalKind.PcDowned, 1, eventId: ev));
                    break;
                }
                case RuleEvents.DamageApplied:
                {
                    string? id = e.TargetId ?? e.ActorId;
                    if (id is not null && e.TargetId is not null && e.Get<bool>("died") && !IsPartyMember(id))
                    {
                        string kind = (e.Data["parts"] as System.Text.Json.Nodes.JsonArray)?.FirstOrDefault()?["type"]?.GetValue<string>() ?? "";
                        string by = e.ActorId is { } a && a != id && Ctx.Find(a) is { } killer ? killer.Name : "";
                        string with = e.Get<string>("key") is { Length: > 0 } key ? (Packs.Rules.Weapons.TryGetValue(key, out var w) ? w.Name : (e.ActorId is { } s2 ? Ctx.Find(s2)?.Actions.FirstOrDefault(x => x.Id == key)?.Name : null) ?? "") : "";
                        story.Deaths[id] = (by.Length > 0 ? $"killed by {by}" : "killed") + (with.Length > 0 ? $" with {with}" : "") + (kind.Length > 0 ? $" ({kind} harm)" : "");
                    }
                    if (id is not null && IsPartyMember(id))
                    {
                        int total = e.Get<int>("amount");
                        int maxHp = Math.Max(1, State.Party.Sum(p => p.MaxHp));
                        if (total > 0) Drama.Observe(story, DramaSignal.Of(SignalKind.DamageTaken, (double)total / maxHp, eventId: ev));
                        if (total > 0 && id == State.PlayerId) NoteWound(e);
                    }
                    break;
                }
                case SessionEvents.ItemTransferred:
                    NoteHands(e);
                    break;
                case RuleEvents.CombatStarted:
                    Drama.Observe(story, DramaSignal.Of(SignalKind.CombatStarted, eventId: ev));
                    break;
                case RuleEvents.CombatEnded:
                    Drama.Observe(story, DramaSignal.Of(SignalKind.CombatEnded, eventId: ev));
                    OnEncounterEnded(e);
                    break;
                case RuleEvents.RestFinished:
                    Drama.Observe(story, DramaSignal.Of(e.Get<string>("kind") == "long" ? SignalKind.LongRest : SignalKind.ShortRest, eventId: ev));
                    break;
            }
        }
        if (_processed.Count > 4096) _processed.Clear();
    }

    /// <summary>Remembers what hurt the protagonist, so that the telling can come back to it.</summary>
    private void NoteWound(GameEvent e)
    {
        string by = e.ActorId is { } source && source != State.PlayerId && Ctx.Find(source) is { } hand ? hand.Name : "";
        string kind = (e.Data["parts"] as System.Text.Json.Nodes.JsonArray)?.FirstOrDefault()?["type"]?.GetValue<string>() ?? "";
        string with = e.Get<string>("key") is { Length: > 0 } key && e.ActorId is { } striker && Ctx.Find(striker) is { } armed
            ? armed.Actions.FirstOrDefault(a => a.Id == key)?.Name ?? (Packs.Rules.Weapons.TryGetValue(key, out var weapon) ? weapon.Name : "") : "";
        if (e.Get<int>("hp_before") >= e.Get<int>("max_hp")) Story.Wounds.Clear();   // the old ones had healed
        Story.Wounds.RemoveAll(w => w.By == by && w.Kind == kind);
        Story.Wounds.Add(new CarriedWound { By = by, Kind = kind, With = with, Turn = Story.Drama.Turn, FromUtterance = Story.Transcript.NextId });
        if (Story.Wounds.Count > 3) Story.Wounds.RemoveAt(0);
    }

    /// <summary>Remembers who has a thing now that passed to or from the protagonist.</summary>
    private void NoteHands(GameEvent e)
    {
        string? from = e.Get<string>("from") ?? e.ActorId, to = e.Get<string>("to") ?? e.TargetId;
        if (from != State.PlayerId && to != State.PlayerId || e.Get<string>("name") is not { Length: > 0 } name) return;
        string id = e.Get<string>("item_id") ?? name;
        Story.Hands.RemoveAll(h => h.ItemId == id);
        Story.Hands.Add(new HandedOver { ItemId = id, Name = name, From = from, To = to, Turn = Story.Drama.Turn });
        if (Story.Hands.Count > 8) Story.Hands.RemoveAt(0);
    }

    // ------------------------------------------------------------------ persistence

    internal CampaignHeader Header() => new(State.Meta.CampaignId, State.Meta.BranchId, State.Meta.Title,
        Story.Bible.Premise.CentralQuestion, State.Revision, State.WorldMinutes, "", State.Meta.RulepackId, State.Meta.EngineVersion);

    /// <summary>Copies the context's clock and counters back into the state, then writes state and events atomically.</summary>
    internal void Commit(IReadOnlyList<GameEvent> events, string? requestId = null, string? inputSha = null, string? resultJson = null)
    {
        State.WorldMinutes = Ctx.WorldMinutes;
        State.NextSeq = Ctx.NextSeq;
        State.Encounter = Ctx.Encounter is { Over: true } ? null : Ctx.Encounter;
        if (Ctx.Encounter is { Over: true }) Ctx.Encounter = null;
        Story.Scene.WorldMinutes = State.WorldMinutes;
        SyncDaylight();   // whoever moved the clock, a command or the DM
        UpdateMode();
        long expected = State.Revision;
        State.Revision = expected + 1;
        try
        {
            Store.Commit(Header() with { Revision = expected }, expected, State.Serialize(),
                events.Select(e => (e.Type, Json.Serialize(e))).ToList(), requestId, inputSha, resultJson, Options.UtcNow());
        }
        catch
        {
            State.Revision = expected;
            throw;
        }
    }

    internal void UpdateMode()
    {
        if (State.Ended is not null) State.Mode = GameMode.Ended;
        else if (Ctx.Encounter is { Over: false }) State.Mode = GameMode.Combat;
        else if (State.ConversationWith is not null || State.Pending.Question is not null || State.Pending.Check is not null) State.Mode = GameMode.Conversation;
        else State.Mode = GameMode.Exploration;
    }

    /// <summary>Forces a save of the current state (commands save by themselves; this is for settings changes).</summary>
    public CommandOutcome Save() => Run(_ => null, keepPending: true);

    public CommandOutcome UpdateSettings(Action<SessionSettings> change) => Run(_ =>
    {
        change(State.Settings);
        if (Ctx.Encounter is { } enc)
        {
            enc.Settings.AutoOpportunityAttacks = State.Settings.AutoOpportunityAttacks;
            enc.Settings.AutoReactions = State.Settings.AutoAcceptReactions;
        }
        ApplyCompanionControl();
        return null;
    }, keepPending: true);

    internal void ApplyCompanionControl()
    {
        foreach (var c in State.Party)
            c.PlayerControlled = c.Id == State.PlayerId || State.Settings.PlayerControlsCompanions;
    }

    /// <summary>Stores an immutable copy of the current state.</summary>
    public CheckpointInfo CreateCheckpoint(string label) => CreateCheckpoint(label, auto: false);

    internal CheckpointInfo CreateCheckpoint(string label, bool auto)
    {
        string id = $"cp-{State.Meta.CampaignId}-{State.Meta.BranchId}-{State.Revision}-{(auto ? "a" : "m")}-{StableHash.Hash64(label + Options.UtcNow()):x8}";
        return Store.CreateCheckpoint(State.Meta.CampaignId, State.Meta.BranchId, label, auto, id, Options.UtcNow());
    }

    public IReadOnlyList<CheckpointInfo> ListCheckpoints() => Store.ListCheckpoints(State.Meta.CampaignId);

    /// <summary>
    /// Continues from a checkpoint. If the checkpoint's branch has not moved on it is reused; otherwise a new branch
    /// is forked and the later future stays intact. The session now plays the returned branch.
    /// </summary>
    public CommandOutcome RestoreCheckpoint(string checkpointId)
    {
        if (!Enter()) return new CommandOutcome { Ok = false, Error = "busy: the Dungeon Master is resolving a turn.", Revision = State.Revision };
        try
        {
            string fork = $"b{StableHash.Hash64(checkpointId + Options.UtcNow()) % 0xFFFFFF:x6}";
            string branch = Store.RestoreCheckpoint(checkpointId, fork, Options.UtcNow());
            var (_, json) = Store.Load(State.Meta.CampaignId, branch);
            State = CampaignState.Deserialize(json);
            State.Meta.BranchId = branch;
            Ctx = null!;
            RebuildContext();
            _processed.Clear();
            TouchVisibility();
            return new CommandOutcome { Ok = true, Revision = State.Revision, View = BuildView(), HasPendingBeats = HasPendingBeats };
        }
        catch (KeyNotFoundException e) { return Fail(e.Message); }
        finally { Leave(); }
    }

    /// <summary>Writes the read-only campaign folder (bible, scene, entities, history, facts, integrity check). Returns the directory.</summary>
    public string Export(string? directory = null)
    {
        directory ??= Path.Combine(Packs.Root, "var", "exports");
        var files = global::Dm.Core.Story.Export.CampaignExporter.Export(State.Story, new global::Dm.Core.Story.Export.ExportOptions
        {
            CampaignSlug = State.Meta.CampaignId, Branch = State.Meta.BranchId, Rulepack = State.Meta.RulepackId,
        });
        string? top = null;
        foreach (var f in files)
        {
            string path = Path.Combine(directory, f.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, f.Text);
            top ??= Path.Combine(directory, f.Path.Split('/', '\\')[0]);
        }
        return top ?? directory;
    }

    /// <summary>The last logged DM turn (context, plan, validation), for debugging.</summary>
    public TurnLogEntry? LastTurnLog() => Store.ReadLastTurn(State.Meta.CampaignId, State.Meta.BranchId);
}

internal static class StateExtensions
{
    public static long NextSeqPeek(this CampaignState state, RulesContext? ctx) => ctx?.NextSeq ?? state.NextSeq;
}
