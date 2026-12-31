using System.Text.Json.Serialization;

namespace Dm.Core.Story.Memory;

public enum ThreadStatus { Open, Advanced, Resolved, Failed, Dormant }
public enum PromiseStatus { Open, Kept, Broken, Released }
public enum PartyKnowledge { None, Suspects, Knows }

public sealed class Objective
{
    public string Text { get; set; } = "";
    public string? DoneAtEvent { get; set; }
}

public sealed class Deadline
{
    public long? WorldMinutes { get; set; }
    public string? ClockId { get; set; }
    public string? Condition { get; set; }
    [JsonIgnore] public bool IsSet => WorldMinutes is not null || !string.IsNullOrWhiteSpace(ClockId) || !string.IsNullOrWhiteSpace(Condition);
}

public sealed class TrackerNote
{
    public string EventId { get; set; } = "";
    public int Scene { get; set; }
    public long WorldMinutes { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>A quest, open question, threat, mystery or debt the story must not forget.</summary>
/// <summary>Thread types. <see cref="LooseEnd"/> is the set-up ledger: colour that raised a question.</summary>
public static class ThreadTypes
{
    public const string Quest = "quest", Thread = "thread", Threat = "threat", Mystery = "mystery", Debt = "debt", LooseEnd = "loose_end";
    public static readonly string[] All = { Quest, Thread, Threat, Mystery, Debt, LooseEnd };
    /// <summary>More open loose ends than this and a new one is not recorded: pay one off first.</summary>
    public const int MaxOpenLooseEnds = 4;
}

public sealed class StoryThread
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    /// <summary>quest | thread | threat | mystery | debt</summary>
    public string Type { get; set; } = "thread";
    public ThreadStatus Status { get; set; } = ThreadStatus.Open;
    public string? Giver { get; set; }
    public string Stakes { get; set; } = "";
    public List<Objective> Objectives { get; set; } = new();
    public List<string> Linked { get; set; } = new();
    /// <summary>Locations where this thread is in play; it is loaded whenever a scene is set there.</summary>
    public List<string> ActiveAt { get; set; } = new();
    public bool KnownToParty { get; set; } = true;
    public string IntroducedEvent { get; set; } = "";
    public string LastTouchedEvent { get; set; } = "";
    public int LastTouchedScene { get; set; }
    public Deadline? Deadline { get; set; }
    public string? CloseReason { get; set; }
    public List<TrackerNote> History { get; set; } = new();
    /// <summary>For something the protagonist did that the world has not answered yet: what is likely to come of it. DM-only, never shown to the player.</summary>
    public string Comes { get; set; } = "";
    /// <summary>The drama turn on which the thread was opened (0 for threads from the bible).</summary>
    public int OpenedTurn { get; set; }
    /// <summary>The drama turn on which the thread was last advanced, or opened.</summary>
    public int LastTouchedTurn { get; set; }
    /// <summary>The drama turn on which anybody last spoke of this thread at the table, whether or not it moved (0: not since the opening).</summary>
    public int LastToldTurn { get; set; }
    /// <summary>The drama turn on which the director last asked for this loose end to be brought back (0: never).</summary>
    public int AskedTurn { get; set; }
    /// <summary>A set-up: something the DM introduced unexplained, owed a payoff or an explicit close.</summary>
    [JsonIgnore] public bool IsLooseEnd => Type == ThreadTypes.LooseEnd;
    [JsonIgnore] public bool IsOpen => Status is ThreadStatus.Open or ThreadStatus.Advanced or ThreadStatus.Dormant;
}

public sealed class QuotedTerms
{
    public string? UtteranceId { get; set; }
    public string Text { get; set; } = "";
}

/// <summary>A promise is a node, not an edge: it has parties, terms, a deadline and a state, and other facts refer to it.</summary>
public sealed class Promise
{
    public string Id { get; set; } = "";
    public string By { get; set; } = "";
    public string To { get; set; } = "";
    public string Terms { get; set; } = "";
    public QuotedTerms? TermsQuote { get; set; }
    public string MadeAtEvent { get; set; } = "";
    public long MadeAtWorldMinutes { get; set; }
    public Deadline Due { get; set; } = new();
    public PromiseStatus Status { get; set; } = PromiseStatus.Open;
    public List<string> Witnesses { get; set; } = new();
    public List<string> Linked { get; set; } = new();
    public string? ResolvedEvent { get; set; }
    public string? ResolutionNote { get; set; }
    /// <summary>Set once the due reminder has been handed to the DM, so it is not repeated every turn.</summary>
    public bool DueNotified { get; set; }
    /// <summary>The drama turn from which it waits (0: not counted yet), and the one it was last asked after.</summary>
    public int SinceTurn { get; set; }
    public int AskedTimes { get; set; }
    public int AskedTurn { get; set; }

    public bool IsDue(long worldMinutes) => Status == PromiseStatus.Open && Due.WorldMinutes is long t && worldMinutes >= t;
}

public sealed class PlantedClue
{
    public string? ClueId { get; set; }
    public string EventId { get; set; } = "";
    /// <summary>The words that showed it at the table, for the player's journal.</summary>
    public string Text { get; set; } = "";
    public int Scene { get; set; }
    public long? WorldMinutes { get; set; }
    public string LocationId { get; set; } = "";
}

public sealed class SecretTrack
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    /// <summary>Fact that states the secret, created at bootstrap as a DM-only truth.</summary>
    public string? TruthFactId { get; set; }
    public int Importance { get; set; } = 2;
    public List<string> PointsTo { get; set; } = new();
    public List<string> KnownBy { get; set; } = new();
    /// <summary>Distinctive words or short phrases whose appearance in narration signals a leak.</summary>
    public List<string> KeyTerms { get; set; } = new();
    public string RevealConditions { get; set; } = "";
    public List<PlantedClue> CluesPlanted { get; set; } = new();
    public PartyKnowledge PartyKnows { get; set; } = PartyKnowledge.None;
    public string? RevealedAtEvent { get; set; }
    [JsonIgnore] public bool Revealed => RevealedAtEvent is not null;
}

public sealed class ClockTick
{
    public string EventId { get; set; } = "";
    public int Delta { get; set; }
    public string Why { get; set; } = "";
    public long WorldMinutes { get; set; }
    public int Scene { get; set; }
    public int FilledAfter { get; set; }
}

/// <summary>A progress clock. It reports fiction; it does not drive it. Portent i is what the party can perceive when segment i fills; the last one is the doom.</summary>
public sealed class StoryClock
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Usually the faction whose plan this clock measures.</summary>
    public string? OwnerId { get; set; }
    public int Segments { get; set; } = 6;
    public int Filled { get; set; }
    public List<string> Portents { get; set; } = new();
    public List<string> AdvancesOn { get; set; } = new();
    public List<string> ReducesOn { get; set; } = new();
    public string ConsequenceAtFull { get; set; } = "";
    public string? EndingId { get; set; }
    public List<ClockTick> History { get; set; } = new();
    /// <summary>How many filled segments have had their portent shown to the party.</summary>
    public int PortentsDelivered { get; set; }
    /// <summary>Last scene in which the party engaged this front (helped, hindered, investigated).</summary>
    public int LastEngagedScene { get; set; }
    public bool Frozen { get; set; }

    [JsonIgnore] public bool IsFull => Filled >= Segments;
    /// <summary>Portents of filled segments the party has not perceived yet, oldest first.</summary>
    public IEnumerable<(int Segment, string Text)> PendingPortents()
    {
        for (int i = PortentsDelivered; i < Filled && i < Portents.Count; i++) yield return (i + 1, Portents[i]);
    }
    /// <summary>The portent of the next segment to fill: what the DM should foreshadow.</summary>
    [JsonIgnore] public string? NextPortent => Filled < Segments && Filled < Portents.Count ? Portents[Filled] : null;
}

/// <summary>Closed list of clock triggers and whether the party's choices can influence each.</summary>
public static class ClockTriggers
{
    public const string DayPasses = "day_passes", LongRest = "long_rest", Travel = "travel", FactionTurn = "faction_turn",
        PartyFailsVsFaction = "party_fails_vs_faction", PartyIgnoresPortent = "party_ignores_portent", Neglect = "neglect",
        PartyHelpsFaction = "party_helps_faction", PartySucceedsVsFaction = "party_succeeds_vs_faction",
        PartyExposesFaction = "party_exposes_faction", PartyBrokersDeal = "party_brokers_deal", DmRequest = "dm_request";

    public static readonly IReadOnlyDictionary<string, bool> PartyInfluenceable = new Dictionary<string, bool>
    {
        [DayPasses] = false, [LongRest] = false, [Travel] = false, [FactionTurn] = false,
        [PartyFailsVsFaction] = true, [PartyIgnoresPortent] = true, [Neglect] = true, [PartyHelpsFaction] = true,
        [PartySucceedsVsFaction] = true, [PartyExposesFaction] = true, [PartyBrokersDeal] = true, [DmRequest] = false,
    };

    public static bool IsKnown(string trigger) => PartyInfluenceable.ContainsKey(trigger);
    public static bool CanPartyInfluence(string trigger) => PartyInfluenceable.TryGetValue(trigger, out bool b) && b;
}

public sealed class ClockTickResult
{
    public string ClockId { get; set; } = "";
    public int Requested { get; set; }
    public int Applied { get; set; }
    public int Filled { get; set; }
    public bool BecameFull { get; set; }
    /// <summary>Portents of the segments this tick filled.</summary>
    public List<string> NewPortents { get; set; } = new();
}

/// <summary>Threads, promises, secrets and clocks. Mutations record provenance; nothing is deleted.</summary>
public sealed class Trackers
{
    public List<StoryThread> Threads { get; set; } = new();
    public List<Promise> Promises { get; set; } = new();
    public List<SecretTrack> Secrets { get; set; } = new();
    public List<StoryClock> Clocks { get; set; } = new();
    public int NextThread { get; set; } = 1;
    public int NextPromise { get; set; } = 1;

    public StoryThread? Thread(string? id) => Threads.FirstOrDefault(t => t.Id == id);
    /// <summary>
    /// True when two short descriptions share enough distinctive words to be the same matter told twice: at least
    /// three shared words (or all of the shorter one) and a third of the shorter one.
    /// </summary>
    public static bool SameMatter(string a, string b)
    {
        var x = Dm.Core.Story.Context.ContextAssembler.RecallStems(a);
        var y = Dm.Core.Story.Context.ContextAssembler.RecallStems(b);
        int min = Math.Min(x.Count, y.Count);
        if (min == 0) return false;
        int shared = x.Count(y.Contains);
        return shared >= Math.Min(3, min) && shared * 3 >= min;
    }

    /// <summary>Open set-ups, oldest first.</summary>
    public List<StoryThread> OpenLooseEnds() => Threads.Where(t => t.IsOpen && t.IsLooseEnd).OrderBy(t => t.OpenedTurn).ThenBy(t => t.Id, StringComparer.Ordinal).ToList();
    public Promise? Promise(string? id) => Promises.FirstOrDefault(p => p.Id == id);
    public SecretTrack? Secret(string? id) => Secrets.FirstOrDefault(s => s.Id == id);
    public StoryClock? Clock(string? id) => Clocks.FirstOrDefault(c => c.Id == id);

    public StoryThread OpenThread(string title, string type, string eventId, int scene, long worldMinutes, string? id = null)
    {
        var t = new StoryThread
        {
            Id = id ?? $"thr:{NextThread++:000}", Title = title, Type = type, IntroducedEvent = eventId, LastTouchedEvent = eventId, LastTouchedScene = scene,
        };
        t.History.Add(new TrackerNote { EventId = eventId, Scene = scene, WorldMinutes = worldMinutes, Text = "opened" });
        Threads.Add(t);
        return t;
    }

    public bool AdvanceThread(string id, string note, string eventId, int scene, long worldMinutes, int? objectiveDone = null)
    {
        var t = Thread(id);
        if (t is null || !t.IsOpen) return false;
        t.Status = ThreadStatus.Advanced;
        t.LastTouchedEvent = eventId;
        t.LastTouchedScene = scene;
        if (objectiveDone is int i && i >= 0 && i < t.Objectives.Count) t.Objectives[i].DoneAtEvent ??= eventId;
        t.History.Add(new TrackerNote { EventId = eventId, Scene = scene, WorldMinutes = worldMinutes, Text = note });
        return true;
    }

    /// <summary>Closing needs a reason; a thread never closes by silence.</summary>
    public bool CloseThread(string id, bool resolved, string reason, string eventId, int scene, long worldMinutes)
    {
        var t = Thread(id);
        if (t is null || !t.IsOpen || string.IsNullOrWhiteSpace(reason)) return false;
        t.Status = resolved ? ThreadStatus.Resolved : ThreadStatus.Failed;
        t.CloseReason = reason;
        t.LastTouchedEvent = eventId;
        t.LastTouchedScene = scene;
        t.History.Add(new TrackerNote { EventId = eventId, Scene = scene, WorldMinutes = worldMinutes, Text = (resolved ? "resolved: " : "failed: ") + reason });
        return true;
    }

    /// <summary>Marks threads untouched for <paramref name="scenes"/> scenes as dormant and returns every dormant thread.</summary>
    public List<StoryThread> DormancyAudit(int currentScene, int scenes)
    {
        var stale = new List<StoryThread>();
        foreach (var t in Threads)
        {
            if (!t.IsOpen) continue;
            if (currentScene - t.LastTouchedScene >= scenes)
            {
                t.Status = ThreadStatus.Dormant;
                stale.Add(t);
            }
        }
        return stale;
    }

    public Promise MakePromise(string by, string to, string terms, Deadline due, string eventId, long worldMinutes, QuotedTerms? quote = null, string? id = null)
    {
        var p = new Promise
        {
            Id = id ?? $"prm:{NextPromise++:000}", By = by, To = to, Terms = terms, Due = due, MadeAtEvent = eventId, MadeAtWorldMinutes = worldMinutes, TermsQuote = quote,
        };
        Promises.Add(p);
        return p;
    }

    public bool ResolvePromise(string id, PromiseStatus outcome, string eventId, string? note = null)
    {
        var p = Promise(id);
        if (p is null || p.Status != PromiseStatus.Open || outcome == PromiseStatus.Open) return false;
        p.Status = outcome;
        p.ResolvedEvent = eventId;
        p.ResolutionNote = note;
        return true;
    }

    public IEnumerable<Promise> DuePromises(long worldMinutes) => Promises.Where(p => p.IsDue(worldMinutes));
    public IEnumerable<Promise> OpenPromises() => Promises.Where(p => p.Status == PromiseStatus.Open);

    public bool PlantClue(string secretId, string? clueId, string text, string eventId, int scene, long? worldMinutes = null, string locationId = "")
    {
        var s = Secret(secretId);
        if (s is null) return false;
        if (clueId is not null && s.CluesPlanted.Any(c => c.ClueId == clueId)) return false;
        s.CluesPlanted.Add(new PlantedClue { ClueId = clueId, EventId = eventId, Text = text, Scene = scene, WorldMinutes = worldMinutes, LocationId = locationId });
        if (s.PartyKnows == PartyKnowledge.None) s.PartyKnows = PartyKnowledge.Suspects;
        return true;
    }

    public bool RevealSecret(string secretId, string eventId)
    {
        var s = Secret(secretId);
        if (s is null || s.Revealed) return false;
        s.RevealedAtEvent = eventId;
        s.PartyKnows = PartyKnowledge.Knows;
        if (!s.KnownBy.Contains(Ids.Party)) s.KnownBy.Add(Ids.Party);
        return true;
    }

    /// <summary>Applies a tick, clamped to 0..segments. A frozen or full clock does not advance.</summary>
    public ClockTickResult TickClock(string clockId, int delta, string why, string eventId, long worldMinutes, int scene)
    {
        var c = Clock(clockId) ?? throw new KeyNotFoundException($"Unknown clock '{clockId}'.");
        int before = c.Filled;
        int after = c.Frozen && delta > 0 ? before : Math.Clamp(before + delta, 0, c.Segments);
        var result = new ClockTickResult { ClockId = clockId, Requested = delta, Applied = after - before, Filled = after };
        if (after == before) return result;
        c.Filled = after;
        if (c.PortentsDelivered > after) c.PortentsDelivered = after;
        c.History.Add(new ClockTick { EventId = eventId, Delta = after - before, Why = why, WorldMinutes = worldMinutes, Scene = scene, FilledAfter = after });
        for (int i = before; i < after && i < c.Portents.Count; i++) result.NewPortents.Add(c.Portents[i]);
        result.BecameFull = before < c.Segments && after >= c.Segments;
        return result;
    }
}
