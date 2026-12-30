namespace Dm.Core.World;

/// <summary>
/// What the story needs from a place. Written by the adventure generator / DM (validated), turned into a
/// concrete <see cref="LocationMap"/> by <c>MapGenerator</c>. Every string key must come from <c>WorldCatalog</c>;
/// unknown keys are dropped with a warning rather than invented.
/// </summary>
public sealed class LocationSpec
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Generator family; see <see cref="LocationMap.Kind"/>.</summary>
    public string Kind { get; set; } = "dungeon";
    public string? Theme { get; set; }
    /// <summary>"small" (~24x18), "medium" (~36x28) or "large" (~52x40).</summary>
    public string Size { get; set; } = "medium";
    public string Description { get; set; } = "";
    public string TimeOfDay { get; set; } = "day";
    public string Weather { get; set; } = "clear";
    public string Mood { get; set; } = "neutral";
    /// <summary>Location-wide features from the catalog: "river", "bridge", "pond", "cliff", "campfire", "graveyard", "well", "market_stalls", "collapsed_section", "underground_stream", "statues", "overgrown"…</summary>
    public List<string> Features { get; set; } = new();
    /// <summary>Named areas the story relies on. The generator guarantees each exists and is reachable.</summary>
    public List<ZoneSpec> Zones { get; set; } = new();
    public List<ExitSpec> Exits { get; set; } = new();
}

public sealed class ZoneSpec
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Purpose from the catalog: "entrance", "hall", "shrine", "cell_block", "storage", "boss_chamber", "barracks", "library", "crypt", "tavern_common_room", "kitchen", "bedroom", "smithy", "market", "clearing", "camp", "lair", "treasury", "study", "garden", "dock"…</summary>
    public string Kind { get; set; } = "room";
    public string Description { get; set; } = "";
    /// <summary>"small", "medium", "large".</summary>
    public string Size { get; set; } = "medium";
    /// <summary>Extra object kinds to place here beyond the purpose's defaults.</summary>
    public List<string> Props { get; set; } = new();
    /// <summary>Ids of story entities (NPCs, monsters, quest items) that start in this zone; the generator reserves spawn points for them.</summary>
    public List<string> Occupants { get; set; } = new();
    /// <summary>The nameless people who fill the zone, seen as figures: every crowd the description speaks of. Empty when nobody is about.</summary>
    [Dm.Core.Story.Bible.Describe("The nameless people who fill this zone and are seen there as figures: patients in their beds, drinkers, porters. Every crowd or group the description speaks of belongs here; empty when nobody is about. At most 16 people in a whole location, so the description must not promise more in view.")]
    public List<FolkSpec> Folk { get; set; } = new();
    public List<string> Tags { get; set; } = new();
}

public sealed class FolkSpec
{
    [Dm.Core.Story.Bible.Describe("Who they are, plural, two or three plain words: \"net menders\", \"caravan patients\". Not the people with an id.")]
    public string Who { get; set; } = "";
    [Dm.Core.Story.Bible.Describe("How many, 1 to 10.")]
    public int Count { get; set; } = 1;
    [Dm.Core.Story.Bible.Describe("What they are doing: lying (in bed) | sitting | standing | working | talking.")]
    public string Doing { get; set; } = "standing";
    public static readonly string[] Poses = { "lying", "sitting", "standing", "working", "talking" };
}

public sealed class ExitSpec
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public string Kind { get; set; } = "path";
    /// <summary>Preferred map edge: "n", "e", "s", "w", or "" for anywhere / interior (stairs, trapdoor).</summary>
    public string Side { get; set; } = "";
    public string? ToLocationId { get; set; }
    public bool Locked { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Zone the exit should attach to, if any.</summary>
    public string? ZoneId { get; set; }
}
