using System.Text.Json.Serialization;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Rules.Data;
using Dm.Core.World;

namespace Dm.Core.Campaign;

/// <summary>
/// What the client may know, projected on the server side: explored terrain, what the party sees right now,
/// party sheets in full and everyone else as public information only. Hidden objects, unseen creatures, DM
/// secrets, the DM's notes and unrolled plans never appear here.
/// </summary>
public sealed class SceneView
{
    public long Revision { get; set; }
    public GameMode Mode { get; set; }
    public string CampaignId { get; set; } = "";
    public string BranchId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Language { get; set; } = "en";
    public long WorldMinutes { get; set; }
    /// <summary>"day 1, 07:10 (dawn)".</summary>
    public string TimeText { get; set; } = "";
    public string LocationId { get; set; } = "";
    public string LocationName { get; set; } = "";
    public string LocationKind { get; set; } = "";
    public string Theme { get; set; } = "";
    public string Description { get; set; } = "";
    public Ambience Ambience { get; set; } = new();
    public ulong CosmeticSeed { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Terrain; cells the party has never seen are blank (<see cref="TileKind.Void"/>).</summary>
    [JsonConverter(typeof(TileArrayJsonConverter))]
    public Tile[] Tiles { get; set; } = Array.Empty<Tile>();
    [JsonConverter(typeof(PackedBoolArrayJsonConverter))]
    public bool[] Explored { get; set; } = Array.Empty<bool>();
    /// <summary>Cells the party sees right now.</summary>
    [JsonConverter(typeof(PackedBoolArrayJsonConverter))]
    public bool[] Visible { get; set; } = Array.Empty<bool>();
    /// <summary>Light per cell for visible cells: 0 dark, 1 dim, 2 bright (0 where not visible).</summary>
    public byte[] Light { get; set; } = Array.Empty<byte>();
    public List<ZoneView> Zones { get; set; } = new();
    /// <summary>Objects seen now or remembered. Hidden ones are absent; contents and trap data are stripped.</summary>
    public List<MapObject> Objects { get; set; } = new();
    public List<ExitView> Exits { get; set; } = new();
    /// <summary>Creatures outside the party that the party currently sees.</summary>
    public List<CreatureView> Creatures { get; set; } = new();
    /// <summary>Nameless people in view: figures without a sheet.</summary>
    public List<FolkView> Folk { get; set; } = new();
    /// <summary>What spells have called and still stands here.</summary>
    public List<SummonView> Summons { get; set; } = new();
    public List<PartyMemberView> Party { get; set; } = new();
    public string PlayerId { get; set; } = "";
    public CombatView? Combat { get; set; }
    public PendingView? Pending { get; set; }
    public List<JournalEntry> RecentJournal { get; set; } = new();
    public bool HasPendingBeats { get; set; }
    public EndingInfo? Ended { get; set; }
    public string? ConversationWith { get; set; }
    public SessionSettings Settings { get; set; } = new();
}

public sealed class ZoneView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Description { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
}

public sealed class ExitView
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Kind { get; set; } = "";
    public List<GridPos> Cells { get; set; } = new();
    public string? ToLocationId { get; set; }
    public bool Locked { get; set; }
}

/// <summary>Public information about someone the party can see. No numbers.</summary>
public sealed class CreatureView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One line of appearance.</summary>
    public string Look { get; set; } = "";
    public string Kind { get; set; } = "";
    public string CreatureType { get; set; } = "";
    public string? TemplateId { get; set; }
    public Size Size { get; set; }
    public GridPos Pos { get; set; }
    /// <summary>unhurt | hurt | bloodied | near_death | down | dead</summary>
    public string HpBand { get; set; } = "unhurt";
    public List<string> Conditions { get; set; } = new();
    public string Attitude { get; set; } = "indifferent";
    public bool InCombat { get; set; }
    public Dictionary<string, string> Appearance { get; set; } = new();
}

public sealed class FolkView
{
    public string Id { get; set; } = "";
    public string Who { get; set; } = "";
    public string Look { get; set; } = "";
    public string Traits { get; set; } = "";
    public GridPos Pos { get; set; }
    public GridPos Facing { get; set; }
    public string Pose { get; set; } = "standing";
    public string? ObjectId { get; set; }
}

public sealed class NarrativeItemView
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string OneLine { get; set; } = "";
}

/// <summary>A party member's whole sheet plus the derived numbers the UI shows.</summary>
public sealed class PartyMemberView
{
    public Creature Sheet { get; set; } = new();
    /// <summary>For companions: the same drawing hints as <see cref="CreatureView.Appearance"/>, so nobody changes face by joining.</summary>
    public Dictionary<string, string> Body { get; set; } = new();
    public int ArmorClass { get; set; }
    public int Speed { get; set; }
    public int PassivePerception { get; set; }
    public bool CanLevelUp { get; set; }
    public bool IsLeader { get; set; }
    public bool IsPlayer { get; set; }
    public List<string> Conditions { get; set; } = new();
    /// <summary>Story items this character carries (letters, keys, ledgers): not rules equipment.</summary>
    public List<NarrativeItemView> StoryItems { get; set; } = new();
    /// <summary>Spells and features usable now, outside combat (empty during a fight).</summary>
    public List<PartyPower> Powers { get; set; } = new();
}

public sealed class InitiativeEntry
{
    public string CreatureId { get; set; } = "";
    public string Name { get; set; } = "";
    public int Initiative { get; set; }
    public string Side { get; set; } = "";
    public bool Surprised { get; set; }
    public bool Out { get; set; }
}

/// <summary>Something a spell has called and that stays (Spiritual Weapon, Moonbeam, a spirit pack).</summary>
public sealed class SummonView
{
    public string OwnerId { get; set; } = "";
    /// <summary>The summon's id in the rulepack ("moonbeam").</summary>
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public GridPos Pos { get; set; }
}

public sealed class CombatView
{
    public int Round { get; set; }
    public string ActiveId { get; set; } = "";
    /// <summary>True when the active creature (or the reaction decider) is commanded by the player.</summary>
    public bool PlayerToAct { get; set; }
    public List<InitiativeEntry> Order { get; set; } = new();
    public int MovementLeftFt { get; set; }
    public bool ActionUsed { get; set; }
    public bool BonusUsed { get; set; }
    public ReactionPrompt? Reaction { get; set; }
}

public sealed class ReactionPrompt
{
    public string DeciderId { get; set; } = "";
    public List<string> Options { get; set; } = new();
    public string? AttackerId { get; set; }
}

public sealed class PendingView
{
    /// <summary>"stakes" or "question".</summary>
    public string Kind { get; set; } = "";
    public CheckInfo? Check { get; set; }
    public string? Question { get; set; }
}
