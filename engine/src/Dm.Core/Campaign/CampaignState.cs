using Dm.Core.Director;
using System.Text.Json.Serialization;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story;
using Dm.Core.World;

namespace Dm.Core.Campaign;

public enum GameMode { Exploration, Conversation, Combat, Ended }

public sealed class CampaignMeta
{
    public string CampaignId { get; set; } = "";
    public string BranchId { get; set; } = "main";
    public string Title { get; set; } = "";
    public string Seed { get; set; } = "";
    /// <summary>"spring", "summer", "autumn", "winter", or "" when the adventure does not say.</summary>
    public string Season { get; set; } = "";
    /// <summary>"en" or "es": the language the DM narrates in.</summary>
    public string Language { get; set; } = "en";
    public string RulepackId { get; set; } = "";
    public string EngineVersion { get; set; } = CampaignState.EngineVersion;
    public string PolicyId { get; set; } = "";
    public string CreatedUtc { get; set; } = "";
}

public sealed class SessionSettings
{
    /// <summary>Party members take opportunity attacks without asking.</summary>
    public bool AutoOpportunityAttacks { get; set; } = true;
    /// <summary>Reactions that need a decision (Shield, Uncanny Dodge) are taken automatically instead of prompting.</summary>
    public bool AutoAcceptReactions { get; set; }
    /// <summary>Show DC numbers to the player (otherwise only the difficulty word).</summary>
    public bool ShowDcs { get; set; }
    /// <summary>The player commands companions in combat (default, as in BG3); otherwise the tactical AI plays them.</summary>
    public bool PlayerControlsCompanions { get; set; } = true;
}

/// <summary>A check whose stakes were stated and that waits for the player's go-ahead or withdrawal.</summary>
public sealed class PendingCheck
{
    public string RequestId { get; set; } = "";
    public string PlayerText { get; set; } = "";
    /// <summary>The validated turn plan (JSON), both branches included. Never sent to the client.</summary>
    public string PlanJson { get; set; } = "";
    public string Stakes { get; set; } = "";
    public string CheckLabel { get; set; } = "";
    public string Difficulty { get; set; } = "";
    public int Dc { get; set; }
    public string ActorId { get; set; } = "";
    /// <summary>Ids that were in the prompt when the plan was written (for the canon validator at commit).</summary>
    public List<string> SuppliedIds { get; set; } = new();
}

public sealed class PendingQuestion
{
    public string Question { get; set; } = "";
    /// <summary>What the player had typed; kept so the answer can be read with it.</summary>
    public string PlayerText { get; set; } = "";
}

/// <summary>What the game is waiting for. A pending combat reaction lives on <see cref="Encounter.Pending"/>.</summary>
public sealed class PendingInteraction
{
    public PendingCheck? Check { get; set; }
    public PendingQuestion? Question { get; set; }
}

/// <summary>One adjudication in the precedent ledger; comparable precedents are shown to the DM so DCs stay consistent.</summary>
public sealed class RulingRecord
{
    public int Id { get; set; }
    public long WorldMinutes { get; set; }
    public string SceneId { get; set; } = "";
    /// <summary>The drama turn it was made on.</summary>
    public int Turn { get; set; }
    public string ActorId { get; set; } = "";
    public string Intent { get; set; } = "";
    public string Approach { get; set; } = "";
    /// <summary>"check", "auto_success", "impossible".</summary>
    public string Resolution { get; set; } = "";
    public string? Ability { get; set; }
    public string? Skill { get; set; }
    public int Dc { get; set; }
    public string Advantage { get; set; } = "none";
    public string Basis { get; set; } = "";
    /// <summary>"success", "failure", "great_success", "bad_failure", "withdrawn" or "".</summary>
    public string Outcome { get; set; } = "";
    /// <summary>What the outcome meant in the fiction: the binding consequence (or the telling) of the branch the dice chose.</summary>
    public string Consequence { get; set; } = "";
    public int Total { get; set; }
    public List<string> TargetIds { get; set; } = new();
    public List<string> RuleIds { get; set; } = new();
}

public sealed class JournalEntry
{
    public long Seq { get; set; }
    public long WorldMinutes { get; set; }
    /// <summary>"narration", "speech", "player", "roll", "system".</summary>
    public string Kind { get; set; } = "narration";
    public string? SpeakerId { get; set; }
    public string Speaker { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>A reason for the DM to speak first, queued by a deterministic command and consumed by <c>PendingDmBeatsAsync</c>.</summary>
public sealed class BeatTrigger
{
    /// <summary>One of <c>InterruptTriggers</c>, or "hostile_noticed", "combat_start", "combat_end", "arrival".</summary>
    public string Kind { get; set; } = "";
    public string Detail { get; set; } = "";
    public List<string> EntityIds { get; set; } = new();
    /// <summary>What the engine resolved, in its own words, when the teller needs to know who did what to whom.</summary>
    public List<string> Facts { get; set; } = new();
    public long Revision { get; set; }
}

public sealed class EndingInfo
{
    public string EndingId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Reason { get; set; } = "";
    public long WorldMinutes { get; set; }
    /// <summary>The DM's closing narration, paragraph by paragraph (empty for an ending the engine declared itself).</summary>
    public List<string> Epilogue { get; set; } = new();
    /// <summary>The adventure's own seeds for what follows this ending (from the bible; may be empty).</summary>
    public List<string> Aftermath { get; set; } = new();
}

/// <summary>The closing screen's data (see <c>GameSession.EndingSummary()</c>). Only what the party may know.</summary>
public sealed class EndingSummary
{
    public string EndingId { get; set; } = "";
    public string Label { get; set; } = "";
    public string Reason { get; set; } = "";
    public int Day { get; set; }
    public List<string> Epilogue { get; set; } = new();
    public List<string> Aftermath { get; set; } = new();
    /// <summary>Threads the party knew of and left open (the DM's private loose ends are not listed).</summary>
    public List<string> LooseThreads { get; set; } = new();
    public List<string> OpenPromises { get; set; } = new();
    public List<EndingClock> Clocks { get; set; } = new();
    public int Level { get; set; }
    public int Turns { get; set; }
    public int Checks { get; set; }
}

public sealed class EndingClock
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public int Segments { get; set; }
    public int Filled { get; set; }
    public string Consequence { get; set; } = "";
}

/// <summary>
/// One campaign branch: the single serialisable root (<see cref="Json"/>). Rules creatures, maps, the encounter,
/// the dice streams and the story state are saved together so a reload continues identically.
/// </summary>
public sealed class CampaignState
{
    public const string EngineVersion = "0.3.0";

    public int Version { get; set; } = 1;
    public CampaignMeta Meta { get; set; } = new();
    public RngStreams Rng { get; set; } = new();
    public long Revision { get; set; }
    public long WorldMinutes { get; set; }
    /// <summary>Next engine event sequence number (<c>RulesContext.NextSeq</c>).</summary>
    public long NextSeq { get; set; } = 1;
    public Dictionary<string, Creature> Creatures { get; set; } = new();
    /// <summary>Party members in marching order; the first is the leader.</summary>
    public List<string> PartyIds { get; set; } = new();
    public string PlayerId { get; set; } = "";
    /// <summary>Location id → generated map. Generated once from the bible spec and never regenerated.</summary>
    public Dictionary<string, LocationMap> Locations { get; set; } = new();
    /// <summary>Location id → ids of map objects the party has seen (remembered through fog of war).</summary>
    public Dictionary<string, List<string>> SeenObjects { get; set; } = new();
    public string CurrentLocationId { get; set; } = "";
    public Encounter? Encounter { get; set; }
    public StoryState Story { get; set; } = new();
    public PendingInteraction Pending { get; set; } = new();
    public List<JournalEntry> Journal { get; set; } = new();
    public SessionSettings Settings { get; set; } = new();
    public GameMode Mode { get; set; } = GameMode.Exploration;
    public List<RulingRecord> Rulings { get; set; } = new();
    /// <summary>The DM's private plan from its last turn; fed back next turn, never authoritative, never sent to the client.</summary>
    public string DmNotes { get; set; } = "";
    /// <summary>Where the DM's own conversation stands. Saved with the game, so an older save also takes the DM back.</summary>
    public TableMemory Table { get; set; } = new();
    public List<BeatTrigger> PendingBeats { get; set; } = new();
    public EndingInfo? Ended { get; set; }
    /// <summary>NPC the player is currently talking with, if any.</summary>
    public string? ConversationWith { get; set; }
    public int NextSpawn { get; set; } = 1;
    public int NextObject { get; set; } = 1;
    public int MoveFeetCarry { get; set; }
    /// <summary>Hostile creature ids the party has already been warned about in this scene.</summary>
    public List<string> NoticedHostiles { get; set; } = new();
    /// <summary>Creatures (ids) that already greeted or noticed the party this scene.</summary>
    public List<string> MetThisScene { get; set; } = new();
    public int TurnCount { get; set; }
    /// <summary>A change in the weather the DM brought on ("rain"), over every place until <see cref="SkyUntil"/>; null: each place has its own.</summary>
    public string? Sky { get; set; }
    /// <summary>World minute at which that weather has passed.</summary>
    public long SkyUntil { get; set; }
    /// <summary>Combat beats ("first_blood", "kill"…) already given a flavour line in the current fight.</summary>
    public List<string> FlavourGiven { get; set; } = new();
    public bool OpeningDelivered { get; set; }

    public const int JournalCapacity = 200;

    public string Serialize(bool indented = false) => Json.Serialize(this, indented);
    public static CampaignState Deserialize(string json) => Json.Deserialize<CampaignState>(json);

    [JsonIgnore] public LocationMap Map => Locations[CurrentLocationId];
    [JsonIgnore] public Creature Player => Creatures[PlayerId];
    [JsonIgnore] public IEnumerable<Creature> Party => PartyIds.Where(Creatures.ContainsKey).Select(id => Creatures[id]);
    [JsonIgnore] public Creature Leader => Party.FirstOrDefault(c => !c.IsDown) ?? Player;
    [JsonIgnore] public bool InCombat => Encounter is { Over: false };

    public JournalEntry AddJournal(string kind, string? speakerId, string speaker, string text)
    {
        var e = new JournalEntry { Seq = NextSeq, WorldMinutes = WorldMinutes, Kind = kind, SpeakerId = speakerId, Speaker = speaker, Text = text };
        Journal.Add(e);
        if (Journal.Count > JournalCapacity) Journal.RemoveRange(0, Journal.Count - JournalCapacity);
        return e;
    }
}
