using Dm.Core.Story.Bible;
using Dm.Core.Story.Context;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Story;

/// <summary>Where the story currently is. The host tells the story layer; the world/rules layers stay authoritative for positions.</summary>
public sealed class SceneCursor
{
    public string SceneId { get; set; } = "scn:0000";
    public int Number { get; set; }
    public string LocationId { get; set; } = "";
    public List<string> Present { get; set; } = new();
    /// <summary>Who was there in the last scene and was left behind less than an hour before this one began, in another place.</summary>
    public List<string> LeftBehind { get; set; } = new();
    public long WorldMinutes { get; set; }
    public long StartedWorldMinutes { get; set; }
    /// <summary>Event sequence at which the scene began; summaries cite ranges from here.</summary>
    public long StartedSeq { get; set; }
    /// <summary>Facts established during this scene, in order.</summary>
    public List<string> FactsEstablished { get; set; } = new();
    public int Turn { get; set; }
}

public sealed class PartyMember
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string OneLine { get; set; } = "";
    public List<string> Aliases { get; set; } = new();
}

/// <summary>
/// Everything the story layer knows about one campaign branch. One serialisable root so the campaign save can
/// embed it (<c>Dm.Core.Common.Json</c>). Pure data plus small helpers; no I/O, no model calls.
/// </summary>
public sealed class ToldFact
{
    public string Fact { get; set; } = "";
    public string Quote { get; set; } = "";
    public List<string> About { get; set; } = new();
    public int Turn { get; set; }
}

public sealed class OffstageNote
{
    public string NpcId { get; set; } = "";
    public string Did { get; set; } = "";
    public string Trace { get; set; } = "";
    public int Turn { get; set; }
    /// <summary>The last line told when this was noted; whoever speaks after it has been met again.</summary>
    public long Seq { get; set; }
}

/// <summary>What the DM tells the actor of one character, and what the actor told the DM back.</summary>
/// <summary>Something the telling has settled about a thing, a place or a nameless person.</summary>
public sealed class AsTold
{
    public string About { get; set; } = "";
    public string Text { get; set; } = "";
    public int Turn { get; set; }
    public string LocationId { get; set; } = "";
}

/// <summary>Something announced in the telling: "at noon the cord is read before the town", "if a boat strikes I lay my charge".</summary>
public sealed class Announced
{
    public string Id { get; set; } = "";
    public string Who { get; set; } = "";
    public string What { get; set; } = "";
    public string When { get; set; } = "";
    public int Turn { get; set; }
    public bool Done { get; set; }
}

/// <summary>One line of a character's file.</summary>
public sealed class Learned
{
    /// <summary>heard | saw | was_promised | promised | told | agreed | refused | note</summary>
    public string How { get; set; } = "heard";
    public string Text { get; set; } = "";
    public int Turn { get; set; }
    public string SceneId { get; set; } = "";
}

public sealed class NpcBrief
{
    public string Doing { get; set; } = "";
    public string Wants { get; set; } = "";
    public List<string> Tells { get; set; } = new();
    public List<string> HoldsBack { get; set; } = new();
    public string Opens { get; set; } = "";
    public string Manner { get; set; } = "";
    /// <summary>The actor's notes to the DM since the brief was written, latest last.</summary>
    public List<string> Asides { get; set; } = new();
    public string SceneId { get; set; } = "";
    public int Turn { get; set; }
    /// <summary>Rulings on record when it was written: a later one that touched this character makes the brief stale.</summary>
    public int Rulings { get; set; }
}

public sealed class StoryState
{
    public int Version { get; set; } = 1;
    public OracleHand Hand { get; set; } = new();
    public AdventureBible Bible { get; set; } = new();
    public EntityRegister Register { get; set; } = new();
    public FactStore Facts { get; set; } = new();
    public Trackers Trackers { get; set; } = new();
    public Relationships Relationships { get; set; } = new();
    public SummaryStore Summaries { get; set; } = new();
    public Transcript Transcript { get; set; } = new();
    public DramaState Drama { get; set; } = new();
    public NameRegistry Names { get; set; } = new();
    public SceneCursor Scene { get; set; } = new();
    public List<PartyMember> Party { get; set; } = new();
    /// <summary>Named story flags set by committed events; ending predicates may test them.</summary>
    public List<string> Flags { get; set; } = new();
    /// <summary>Bible clue ids already delivered to the party.</summary>
    public List<string> CluesUsed { get; set; } = new();
    /// <summary>The part each named character is playing, by id: written by the DM, read by that character's actor.</summary>
    public Dictionary<string, NpcBrief> Briefs { get; set; } = new();
    /// <summary>Small facts that only the telling established, each with the words that did.</summary>
    public List<ToldFact> Told { get; set; } = new();
    /// <summary>What people out of sight have done meanwhile, until they are met again.</summary>
    public List<OffstageNote> Offstage { get; set; } = new();
    /// <summary>People in whose hearing the protagonist's name has been said.</summary>
    public HashSet<string> KnowTheName { get; set; } = new();
    /// <summary>People met or to be met whose name the player has not learned, and what they are called on screen until then.</summary>
    public Dictionary<string, string> Unnamed { get; set; } = new();

    /// <summary>People and beasts who hurt somebody by the story's own hand: open enemies, whatever their attitude says.</summary>
    public List<string> DrewBlood { get; set; } = new();
    /// <summary>What has hurt the protagonist and is not healed yet: the newest from each hand.</summary>
    public List<CarriedWound> Wounds { get; set; } = new();
    /// <summary>How each of the dead came by it, as the dice had it: creature id to "by whom, with what". A boar killed with a dagger was later found with a spear wound.</summary>
    public Dictionary<string, string> Deaths { get; set; } = new();
    /// <summary>One file per character: what they have come to know in play, oldest first. Written from the lines they heard; DM-only.</summary>
    public Dictionary<string, List<Learned>> Files { get; set; } = new();
    /// <summary>What the telling has settled about things, places and nameless people ("the maul: solid ice"), oldest first. Recall for the DM.</summary>
    public List<AsTold> AsTold { get; set; } = new();
    /// <summary>What somebody announced would happen, with its time or condition, until it comes or is called off.</summary>
    public List<Announced> Announced { get; set; } = new();
    /// <summary>The last line of the telling that has been filed.</summary>
    public long FiledUpTo { get; set; }
    /// <summary>Things that lately passed to or from the protagonist, the last word on each.</summary>
    public List<HandedOver> Hands { get; set; } = new();
    /// <summary>The name as the player may read it.</summary>
    public string PublicName(string? id) => id is not null && Unnamed.TryGetValue(id, out var label) ? label : Register.NameOf(id);
    /// <summary>The drama turn at which the notebook was last written.</summary>
    public int NotebookTurn { get; set; }
    /// <summary>Corrections the DM owes the player in passing (asynchronous critic hits).</summary>
    public List<string> CorrectionDebts { get; set; } = new();

    public string Serialize(bool indented = false) => Dm.Core.Common.Json.Serialize(this, indented);
    public static StoryState Deserialize(string json) => Dm.Core.Common.Json.Deserialize<StoryState>(json);

    /// <summary>Starts a scene: moves the cursor, marks present entities as met, and records where they are.</summary>
    public void BeginScene(string locationId, IEnumerable<string> present, long worldMinutes, long eventSeq, string eventId)
    {
        var with = present.ToHashSet();
        bool justNow = Scene.LocationId != locationId && Summaries.Scenes.LastOrDefault() is not null && worldMinutes - Scene.WorldMinutes < 60;
        Scene = new SceneCursor
        {
            LeftBehind = justNow ? Scene.Present.Where(id => !with.Contains(id)).ToList() : new(),
            Number = Scene.Number + 1, SceneId = $"scn:{Scene.Number + 1:0000}", LocationId = locationId, Present = present.Distinct().ToList(),
            WorldMinutes = worldMinutes, StartedWorldMinutes = worldMinutes, StartedSeq = eventSeq,
        };
        Summaries.Scenes.Add(new SceneStamp { SceneId = Scene.SceneId, LocationId = locationId, WorldMinutes = worldMinutes });
        Touch(locationId, worldMinutes);
        foreach (var id in Scene.Present) EnterScene(id, eventId, addToPresent: false);
    }

    /// <summary>Someone arrives mid-scene (or is spawned).</summary>
    public void EnterScene(string entityId, string eventId, bool addToPresent = true)
    {
        if (addToPresent && !Scene.Present.Contains(entityId)) Scene.Present.Add(entityId);
        Touch(entityId, Scene.WorldMinutes);
        if (Ids.Is(entityId, Ids.Npc) && Scene.LocationId.Length > 0 && Facts.LiveValue(entityId, Predicates.LocatedAt) != Scene.LocationId)
            Facts.Assert(new FactDraft
            {
                Subject = entityId, Predicate = Predicates.LocatedAt, Object = Scene.LocationId, Visibility = FactVisibility.Party,
                ValidFrom = Scene.WorldMinutes, Source = FactSources.Engine, EventId = eventId, AutoSupersede = true,
            });
    }

    public void LeaveScene(string entityId) => Scene.Present.Remove(entityId);

    private void Touch(string entityId, long worldMinutes)
    {
        var e = Register.Get(entityId);
        if (e is null) return;
        e.KnownToParty = true;
        e.LastSeenScene = Scene.Number;
        e.LastSeenWorldMinutes = worldMinutes;
    }

    public bool IsAlive(string entityId) => Facts.LiveValue(entityId, Predicates.Status) is not ("dead" or "destroyed");

    /// <summary>Endings whose predicate currently holds.</summary>
    public List<BibleEnding> SatisfiedEndings()
    {
        var list = new List<BibleEnding>();
        foreach (var e in Bible.Endings)
            if (EndingPredicate.TryParse(e.Predicate, out var p, out _) && p.Evaluate(this)) list.Add(e);
        return list;
    }
}

public static class WorldTime
{
    public const int MinutesPerDay = 1440;
    public static int Day(long minutes) => (int)Math.Floor((double)minutes / MinutesPerDay) + 1;

    /// <summary>Absolute world time, never "recently": "day 3, 10:20 (morning)".</summary>
    public static string Format(long? minutes)
    {
        if (minutes is not long m) return "before the campaign";
        if (m < 0) return $"{(-m + MinutesPerDay - 1) / MinutesPerDay} day(s) before the campaign";
        long inDay = m % MinutesPerDay;
        int hour = (int)(inDay / 60);
        string part = hour switch { < 5 => "night", < 7 => "dawn", < 12 => "morning", < 14 => "midday", < 18 => "afternoon", < 21 => "dusk", _ => "night" };
        return $"day {Day(m)}, {hour:00}:{inDay % 60:00} ({part})";
    }
}

/// <summary>A wound the protagonist carries: what did it, how, and when.</summary>
public sealed class CarriedWound
{
    public string By { get; set; } = "";
    public string Kind { get; set; } = "";
    /// <summary>The weapon or attack, as the stat block names it.</summary>
    public string With { get; set; } = "";
    public int Turn { get; set; }
    /// <summary>The next utterance id when it was dealt, so that what has been told since can be told apart.</summary>
    public long FromUtterance { get; set; }
}

/// <summary>A thing that changed hands.</summary>
public sealed class HandedOver
{
    public string ItemId { get; set; } = "";
    public string Name { get; set; } = "";
    public string? From { get; set; }
    public string? To { get; set; }
    public int Turn { get; set; }
}
