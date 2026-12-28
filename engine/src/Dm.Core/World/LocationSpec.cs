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
    public List<string> Tags { get; set; } = new();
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
