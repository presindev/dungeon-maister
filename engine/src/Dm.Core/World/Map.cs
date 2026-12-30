using System.Text.Json.Serialization;
using Dm.Core.Common;

namespace Dm.Core.World;

/// <summary>Structural role of a cell. Mechanics (movement, sight) read this; art never defines it.</summary>
public enum TileKind : byte
{
    /// <summary>Outside the playable area. Blocks everything, not rendered.</summary>
    Void = 0,
    /// <summary>Walkable ground.</summary>
    Floor = 1,
    /// <summary>Solid: blocks movement and sight.</summary>
    Wall = 2,
    /// <summary>Shallow water: walkable, difficult terrain.</summary>
    ShallowWater = 3,
    /// <summary>Deep water: needs swimming (difficult terrain, checks at the DM's discretion).</summary>
    DeepWater = 4,
    /// <summary>A drop: blocks walking, does not block sight.</summary>
    Chasm = 5,
}

/// <summary>Visual/material surface of a cell. Used by the renderer and for narration; a few have mechanical flags via <see cref="TileFlags"/>.</summary>
public enum Surface : byte
{
    None = 0, Stone, Flagstone, Cobble, Dirt, Grass, TallGrass, Mud, Sand, Snow, Ice, WoodPlanks, Carpet, Moss, Rock, Gravel, Leaves, Ash, Lava, Bridge,
}

[Flags]
public enum TileFlags : byte
{
    None = 0,
    /// <summary>Costs double movement.</summary>
    Difficult = 1,
    /// <summary>Under a roof/ceiling (affects sky light and weather).</summary>
    Roofed = 2,
    /// <summary>Lightly obscured (fog, foliage): disadvantage on Perception by sight.</summary>
    LightlyObscured = 4,
    /// <summary>Heavily obscured: blocks sight like darkness does.</summary>
    HeavilyObscured = 8,
    /// <summary>Damaging when entered (fire, lava, acid); details live on a MapObject hazard.</summary>
    Hazard = 16,
    /// <summary>On a wall: the face of a step in open ground. Nobody walks through it, everybody sees over it.</summary>
    Ledge = 32,
}

public struct Tile
{
    public TileKind Kind { get; set; }
    public Surface Surface { get; set; }
    public TileFlags Flags { get; set; }
    /// <summary>Elevation in 5-foot steps relative to the map's base level.</summary>
    public sbyte Elevation { get; set; }
    /// <summary>Index into <see cref="LocationMap.Zones"/>, or -1.</summary>
    public short Zone { get; set; }
    /// <summary>Deterministic cosmetic variant chosen at generation (never by the renderer's own RNG).</summary>
    public byte Variant { get; set; }

    [JsonIgnore] public readonly bool Walkable => Kind is TileKind.Floor or TileKind.ShallowWater or TileKind.DeepWater;
    [JsonIgnore] public readonly bool BlocksSight => Kind is TileKind.Void || Kind is TileKind.Wall && (Flags & TileFlags.Ledge) == 0;
    [JsonIgnore] public readonly bool IsDifficult => (Flags & TileFlags.Difficult) != 0 || Kind is TileKind.ShallowWater or TileKind.DeepWater;
}

/// <summary>A named region of a map: a room, corridor, clearing, building, yard…</summary>
public sealed class Zone
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Purpose key, e.g. "room", "corridor", "clearing", "tavern_common_room", "shrine", "boss_chamber".</summary>
    public string Kind { get; set; } = "room";
    public string Description { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int W { get; set; }
    public int H { get; set; }
    public List<string> Tags { get; set; } = new();
    [JsonIgnore] public GridPos Center => new(X + W / 2, Y + H / 2);
}

/// <summary>How much cover an object grants to a creature behind it (SRD 5.2.1: half +2 AC, three-quarters +5 AC, total: cannot be targeted).</summary>
public enum CoverLevel : byte { None = 0, Half = 1, ThreeQuarters = 2, Total = 3 }

/// <summary>
/// A prop or interactable placed on the map: door, chest, torch, table, tree, altar, lever…
/// <see cref="Kind"/> is a semantic key from the object catalog; the renderer maps it to art, the DM reads Name/Description/State.
/// </summary>
public sealed class MapObject
{
    /// <summary>A fire on the ground: it does not stop a step, but nobody is put, or comes to a stand, in it.</summary>
    public static bool IsOpenFire(string kind) => kind is "campfire" or "bonfire" or "fire_pit" or "cooking_spit";

    public string Id { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public GridPos Pos { get; set; }
    /// <summary>Footprint in cells (before rotation).</summary>
    public int W { get; set; } = 1;
    public int H { get; set; } = 1;
    /// <summary>Rotation in quarter turns clockwise (0..3).</summary>
    public int Rot { get; set; }
    public bool BlocksMove { get; set; }
    public bool BlocksSight { get; set; }
    public CoverLevel Cover { get; set; }
    /// <summary>Bright-light radius in feet if this object is a lit light source (dim light extends the same distance again); 0 = none.</summary>
    public int LightRadius { get; set; }
    /// <summary>Light colour as "#rrggbb" for the renderer.</summary>
    public string? LightColor { get; set; }
    /// <summary>Mutable state: "open", "locked", "lit", "looted", "broken", "hidden", "trapped", "dc"… Values are strings ("true"/"false"/numbers).</summary>
    public Dictionary<string, string> State { get; set; } = new();
    /// <summary>Item stacks inside a container ("item_id" -> quantity).</summary>
    public Dictionary<string, int> Contents { get; set; } = new();
    public List<string> Tags { get; set; } = new();

    public bool Flag(string key) => State.TryGetValue(key, out var v) && v == "true";
    public void SetFlag(string key, bool value) => State[key] = value ? "true" : "false";
    public int Number(string key, int fallback = 0) => State.TryGetValue(key, out var v) && int.TryParse(v, out var n) ? n : fallback;

    public IEnumerable<GridPos> Cells()
    {
        bool swap = (Rot & 1) == 1;
        int w = swap ? H : W, h = swap ? W : H;
        for (int dy = 0; dy < h; dy++)
            for (int dx = 0; dx < w; dx++)
                yield return new GridPos(Pos.X + dx, Pos.Y + dy);
    }
}

/// <summary>One nameless person on the map.</summary>
public sealed class FolkFigure
{
    public string Id { get; set; } = "";
    public string Who { get; set; } = "";
    /// <summary>"an old man", "a young woman": what anybody sees.</summary>
    public string Look { get; set; } = "";
    public GridPos Pos { get; set; }
    public GridPos Facing { get; set; }
    /// <summary>lying | sitting | standing | working | talking</summary>
    public string Pose { get; set; } = "standing";
    /// <summary>The bed or seat they are on.</summary>
    public string? ObjectId { get; set; }
    public string ZoneId { get; set; } = "";
    public FolkFigure At(GridPos p) { var f = (FolkFigure)MemberwiseClone(); f.Pos = p; return f; }
}

/// <summary>A way out of a location. Links are filled in when the neighbouring location exists.</summary>
public sealed class MapExit
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    /// <summary>"door", "road", "path", "stairs_down", "stairs_up", "cave_mouth", "gate", "portal", "ladder"…</summary>
    public string Kind { get; set; } = "path";
    public List<GridPos> Cells { get; set; } = new();
    public string? ToLocationId { get; set; }
    public string? ToExitId { get; set; }
    public bool Locked { get; set; }
    public bool Hidden { get; set; }
    /// <summary>How long this way takes, settled by the first journey along it; 0 = nobody has gone yet.</summary>
    public int TravelMinutes { get; set; }
}

public sealed class SpawnPoint
{
    public string Id { get; set; } = "";
    public GridPos Pos { get; set; }
    /// <summary>"party", "npc", "guard", "monster", "boss", "ambient", "loot".</summary>
    public string Tag { get; set; } = "npc";
    public string? ZoneId { get; set; }
    /// <summary>Entity id reserved for this spot by the location spec, if any.</summary>
    public string? ReservedFor { get; set; }
}

/// <summary>Ambient presentation and light for a location. Light level is mechanical (vision); the rest steers the renderer.</summary>
public sealed class Ambience
{
    public bool Outdoors { get; set; }
    /// <summary>"dawn", "day", "dusk", "night". Indoors this only matters through windows.</summary>
    public string TimeOfDay { get; set; } = "day";
    /// <summary>"clear", "overcast", "rain", "storm", "fog", "snow".</summary>
    public string Weather { get; set; } = "clear";
    /// <summary>The weather the place was made with, kept while a passing change stands over it (null: nothing has changed).</summary>
    public string? OwnWeather { get; set; }
    /// <summary>Base light before local sources: "bright", "dim" or "dark".</summary>
    public string BaseLight { get; set; } = "bright";
    /// <summary>The time of day for which the street lamps were last seen to (null: not yet).</summary>
    public string? LampsFor { get; set; }
    /// <summary>Free mood keyword for the renderer/audio: "eerie", "warm", "sacred", "oppressive", "festive", "desolate"…</summary>
    public string Mood { get; set; } = "neutral";
    /// <summary>0..1 volumetric fog amount.</summary>
    public double Fog { get; set; }
    /// <summary>Ambient sound bed key: "forest", "cave", "tavern", "wind", "crypt", "village", "swamp", "river".</summary>
    public string SoundBed { get; set; } = "";
}

/// <summary>
/// The playable map of one location: a grid of tiles plus zones, objects, exits and spawn points.
/// Generated once from a <see cref="LocationSpec"/> with the world RNG stream, then persisted; never regenerated.
/// </summary>
public sealed class LocationMap
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Generator family: "dungeon", "crypt", "cave", "forest", "village", "interior", "ruin", "swamp", "road", "camp", "mine", "temple".</summary>
    public string Kind { get; set; } = "dungeon";
    /// <summary>Art theme key the renderer maps to a kit, e.g. "stone_dungeon", "wild_forest", "timber_village".</summary>
    public string Theme { get; set; } = "";
    public string Description { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Row-major tiles, length Width*Height.</summary>
    [JsonConverter(typeof(TileArrayJsonConverter))]
    public Tile[] Tiles { get; set; } = Array.Empty<Tile>();
    public List<Zone> Zones { get; set; } = new();
    public List<MapObject> Objects { get; set; } = new();
    public List<MapExit> Exits { get; set; } = new();
    public List<SpawnPoint> Spawns { get; set; } = new();
    /// <summary>Nameless people who fill the place (see <c>GameSession.Folk</c>). They block nothing and have no sheet.</summary>
    public List<FolkFigure> Folk { get; set; } = new();
    public Ambience Ambience { get; set; } = new();
    /// <summary>Seed fragment used for deterministic cosmetic scatter in the renderer.</summary>
    public ulong CosmeticSeed { get; set; }
    /// <summary>Cells the party has seen (row-major), for fog of war. Same length as Tiles.</summary>
    [JsonConverter(typeof(PackedBoolArrayJsonConverter))]
    public bool[] Explored { get; set; } = Array.Empty<bool>();

    public LocationMap() { }

    public LocationMap(string id, int width, int height)
    {
        Id = id;
        Width = width;
        Height = height;
        Tiles = new Tile[width * height];
        Explored = new bool[width * height];
        for (int i = 0; i < Tiles.Length; i++) Tiles[i].Zone = -1;
    }

    public bool InBounds(GridPos p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
    public int Index(GridPos p) => p.Y * Width + p.X;
    public ref Tile At(GridPos p) => ref Tiles[Index(p)];
    public Tile TileOrVoid(GridPos p) => InBounds(p) ? Tiles[Index(p)] : default;

    public IEnumerable<MapObject> ObjectsAt(GridPos p)
    {
        foreach (var o in Objects)
            foreach (var c in o.Cells())
                if (c == p) { yield return o; break; }
    }

    public MapObject? FindObject(string id) => Objects.Find(o => o.Id == id);
    public Zone? ZoneAt(GridPos p) => InBounds(p) && Tiles[Index(p)].Zone is >= 0 and var z && z < Zones.Count ? Zones[z] : null;

    /// <summary>Terrain and closed/blocking objects only; creature occupancy is checked by the caller.</summary>
    public bool IsWalkable(GridPos p)
    {
        if (!InBounds(p) || !Tiles[Index(p)].Walkable) return false;
        foreach (var o in ObjectsAt(p))
            if (o.BlocksMove && !o.Flag("open") && !o.Flag("broken")) return false;
        return true;
    }

    public bool BlocksSight(GridPos p)
    {
        if (!InBounds(p)) return true;
        var t = Tiles[Index(p)];
        if (t.BlocksSight || (t.Flags & TileFlags.HeavilyObscured) != 0) return true;
        foreach (var o in ObjectsAt(p))
            if (o.BlocksSight && !o.Flag("open") && !o.Flag("broken")) return true;
        return false;
    }
}
