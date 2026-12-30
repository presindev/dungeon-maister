using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Godot;

namespace DmGame.World;

/// <summary>How one surface (floor, wall, terrain layer) is textured. Keys refer to <c>assets/kits/pbr</c> sets.</summary>
public class SurfaceArt
{
    public string A { get; set; } = "rock";
    /// <summary>Metres covered by one texture repeat.</summary>
    public float Scale { get; set; } = 4f;
    public string? Tint { get; set; }
    /// <summary>Optional second layer blended in by a noise mask (moss, dirt, damp).</summary>
    public string? B { get; set; }
    public float BScale { get; set; } = 3f;
    public string? BTint { get; set; }
    /// <summary>0..1 coverage of layer B.</summary>
    public float Blend { get; set; }
    public float BlendScale { get; set; } = 0.07f;
    /// <summary>Bias layer B towards upward-facing surfaces (moss on tops, dirt on flats).</summary>
    public float BlendUp { get; set; }
    /// <summary>Bias layer B towards the foot of walls.</summary>
    public float BlendLow { get; set; }
    /// <summary>0..1 amount of puddle-like wet patches.</summary>
    public float Wet { get; set; }
    public float Rough { get; set; } = 1f;
    public float Normal { get; set; } = 1f;
    public float Macro { get; set; } = 0.22f;
    public float Glow { get; set; }
    public string? GlowTint { get; set; }
}

public sealed class WallArt : SurfaceArt
{
    public float Height { get; set; } = 3.4f;
    /// <summary>Random horizontal/vertical irregularity in metres.</summary>
    public float Jitter { get; set; } = 0.05f;
    public float Bevel { get; set; } = 0.14f;
    /// <summary>Adds a protruding base course.</summary>
    public bool Trim { get; set; } = true;
    /// <summary>0..1: how ragged/broken the wall tops are (ruins).</summary>
    public float Ruin { get; set; }
    /// <summary>Built interiors: draw wall cells as a slab this thick (metres) on the cell centre line; 0 = fill the cell.</summary>
    public float Thickness { get; set; }
    /// <summary>Thin walls only: dark timber posts, dado rail and top plate over the wall surface.</summary>
    public bool Timber { get; set; }
    public string? TimberTint { get; set; }
    /// <summary>Thin walls only: "" (timber frame on plaster) or "hull" (a ship's side: ribs, a stringer and a beam shelf over planking).</summary>
    public string Style { get; set; } = "";
}

public sealed class ObjectArt
{
    /// <summary>Use another kind's art.</summary>
    public string? Alias { get; set; }
    /// <summary>Kit scene path relative to <c>assets/kits/quaternius</c>, without extension, e.g. "props/Barrel".</summary>
    public string? Scene { get; set; }
    /// <summary>Procedural builder name in <see cref="ProcProps"/>.</summary>
    public string? Proc { get; set; }
    /// <summary>Free argument for the procedural builder (variant, colour…).</summary>
    public string? Arg { get; set; }
    public float Scale { get; set; } = 1f;
    /// <summary>[min, max] random uniform scale multiplier.</summary>
    public float[]? ScaleRange { get; set; }
    /// <summary>Local offset in metres (x right, y up, z towards the facing direction).</summary>
    public float[]? Offset { get; set; }
    /// <summary>Extra yaw in degrees.</summary>
    public float Rot { get; set; }
    /// <summary>"none", "any", "quarter", "small" (±12°).</summary>
    public string RandomRot { get; set; } = "none";
    public List<ObjectArt>? Variants { get; set; }
    /// <summary>Extra pieces placed with the main one (same fields).</summary>
    public List<ObjectArt>? Parts { get; set; }
    /// <summary>Shift the model so its lowest point rests on the ground.</summary>
    public bool Ground { get; set; } = true;
    /// <summary>"floor" (centre of footprint), "wall" (hung on the adjacent wall), "in_wall" (set into a wall cell), "ceiling".</summary>
    public string Mount { get; set; } = "floor";
    /// <summary>Flame emitter: [x, y, z, size]. Light and particles are attached there when the object is lit.</summary>
    public float[]? Fire { get; set; }
    /// <summary>"fire" (default), "magic", "glow", "none": which effect a lit object gets.</summary>
    public string Fx { get; set; } = "fire";
    /// <summary>Apply the wind/translucency foliage shader to leaf surfaces.</summary>
    public bool Foliage { get; set; }
    /// <summary>Multiply albedo ("#rrggbb").</summary>
    public string? Tint { get; set; }
    /// <summary>Cast shadows (default true).</summary>
    public bool Shadow { get; set; } = true;
    /// <summary>Random positional jitter inside the cell, metres.</summary>
    public float Jitter { get; set; }
}

public sealed class WaterArt
{
    public string Shallow { get; set; } = "#3f8f8a";
    public string Deep { get; set; } = "#0d2f3d";
    /// <summary>Metres of water after which the bed is no longer visible.</summary>
    public float Clarity { get; set; } = 2.4f;
    public string Foam { get; set; } = "#e9f6f2";
    public float FoamAmount { get; set; } = 0.6f;
    public float Wave { get; set; } = 1f;
    public float[] Flow { get; set; } = { 0.12f, 0.05f };
    public float Caustics { get; set; } = 1f;
    public string CausticColor { get; set; } = "#9fd8ff";
    /// <summary>Murk: 0 clear spring … 1 swamp soup.</summary>
    public float Murk { get; set; } = 0.15f;
    /// <summary>Winter: the surface is ice (Shallow = cloudy ice colour, Deep = black ice over deep water).</summary>
    public bool Frozen { get; set; }
}

public sealed class ScatterArt
{
    /// <summary>Kit scenes ("nature/Grass_Common_Short") drawn as MultiMesh instances.</summary>
    public List<string> Scenes { get; set; } = new();
    /// <summary>Surfaces (enum names) this scatter grows on; empty = all terrain layers.</summary>
    public List<string> On { get; set; } = new();
    /// <summary>Instances per square metre.</summary>
    public float Density { get; set; } = 0.5f;
    public float[] ScaleRange { get; set; } = { 0.8f, 1.3f };
    /// <summary>"playable", "margin" or "both".</summary>
    public string Where { get; set; } = "both";
    public bool Foliage { get; set; } = true;
    public string? Tint { get; set; }
    /// <summary>0..1 patchiness: higher means clumps with bare ground between.</summary>
    public float Patchy { get; set; } = 0.5f;
    public bool Shadow { get; set; }
    /// <summary>Keep this far (metres) from playable cells; used for the backdrop tree line.</summary>
    public float MinDistance { get; set; }
}

public sealed class TerrainArt
{
    /// <summary>Cells of cosmetic terrain around the playable map.</summary>
    public int Margin { get; set; } = 12;
    /// <summary>Height of the hills outside the playable area, metres.</summary>
    public float Relief { get; set; } = 2.2f;
    /// <summary>Surface (enum name) used for the margin ground.</summary>
    public string MarginSurface { get; set; } = "Grass";
    public SurfaceArt Cliff { get; set; } = new() { A = "rock", Scale = 5f };
    public List<ScatterArt> Scatter { get; set; } = new();
    /// <summary>"cliff" (rise in the terrain), "ruin" (broken masonry), "building" is automatic for roofed zones.</summary>
    public string WallAs { get; set; } = "cliff";
    /// <summary>0..1 snow cover on the ground (winter variants).</summary>
    public float Snow { get; set; }
}

public sealed class BuildingArt
{
    /// <summary>"plaster" or "brick": which Medieval Village wall family to use for facades.</summary>
    public string Facade { get; set; } = "plaster";
    public bool Roofs { get; set; } = true;
    /// <summary>0..1 snow lying on the roofs.</summary>
    public float Snow { get; set; }
    public SurfaceArt Inner { get; set; } = new() { A = "plaster", Scale = 3f, Tint = "#cfc3ac" };
}

public sealed class EnvArt
{
    /// <summary>Fill light colour/energy for dark interiors so they stay readable.</summary>
    public string Ambient { get; set; } = "#5d6f8f";
    public float AmbientEnergy { get; set; } = 0.35f;
    public string FogColor { get; set; } = "#8fa0b8";
    public float FogDensity { get; set; } = 1f;
    public string Void { get; set; } = "#020305";
    /// <summary>Multiplied into kit props that carry no tint of their own ("#rrggbb"): calms the kit's orange wood indoors.</summary>
    public string? PropTint { get; set; }
    /// <summary>Extra exposure multiplier for this theme.</summary>
    public float Exposure { get; set; } = 1f;
}

/// <summary>Plant colours and species of a named look: autumn crowns, white birch bark, a wood of pines only.</summary>
public sealed class LookArt
{
    /// <summary>Crown colour; trees run between this and <see cref="LeafB"/>. Null keeps the kit's green. Pines keep theirs.</summary>
    public string? Leaf { get; set; }
    public string? LeafB { get; set; }
    /// <summary>[r, g, b] multiplier on bark; may go over 1.</summary>
    public float[]? Bark { get; set; }
    /// <summary>Bark painted this colour with dark bands (birch); null keeps the kit's brown.</summary>
    public string? PaleBark { get; set; }
    /// <summary>Multiplies the needles of pines.</summary>
    public string? Needles { get; set; }
    /// <summary>Colour of the grass blades; the kit's own green is dropped.</summary>
    public string? Grass { get; set; }
    /// <summary>Kit tree scenes (without folder) that stand in for the broadleaf trees.</summary>
    public List<string> Trees { get; set; } = new();
    public float TreeDensity { get; set; } = 1f;
    public float GrassDensity { get; set; } = 1f;
}

/// <summary>
/// Data that maps the semantic map (surfaces, wall cells, object kinds) to art for one theme.
/// Loaded from <c>res://assets/themes/&lt;id&gt;.json</c> on top of <c>_objects.json</c> (shared object mapping).
/// </summary>
public sealed class ThemeKit
{
    public string Id { get; set; } = "";
    public List<string> Aliases { get; set; } = new();
    /// <summary>Map kinds (<c>LocationMap.Kind</c>) this theme is the default for.</summary>
    public List<string> Kinds { get; set; } = new();
    /// <summary>"built" (masonry floors and extruded walls), "cave" (organic rock), "outdoor" (terrain).</summary>
    public string Family { get; set; } = "built";
    public Dictionary<string, SurfaceArt> Surfaces { get; set; } = new();
    public WallArt Wall { get; set; } = new();
    public WaterArt Water { get; set; } = new();
    public TerrainArt Terrain { get; set; } = new();
    public BuildingArt Building { get; set; } = new();
    public EnvArt Env { get; set; } = new();
    public Dictionary<string, ObjectArt> Objects { get; set; } = new();
    /// <summary>What sets this theme name apart from others built on the same base file (<c>_looks.json</c>).</summary>
    public LookArt Look { get; set; } = new();
    /// <summary>The theme name this kit was asked for when it is one of the base file's aliases, else "".</summary>
    public string LookName { get; set; } = "";
    /// <summary>"" (the theme as authored) or a season variant, currently "winter" (snow cover, frozen water, bare trees).</summary>
    public string Season { get; set; } = "";
    public bool Winter => Season == "winter";

    /// <summary>
    /// Season applied by <see cref="For"/> when the caller does not ask for one. The game sets this once per
    /// campaign (for example from <see cref="SeasonFromText"/> over the adventure premise); "" means none.
    /// </summary>
    public static string DefaultSeason { get; set; } = "";

    /// <summary>The adventure's water never freezes (a warm spring, say): in winter it runs open and steams. Set once per campaign, like <see cref="DefaultSeason"/>.</summary>
    public static bool WarmWater { get; set; }
    /// <summary>This winter variant was built with open, steaming water.</summary>
    [JsonIgnore] public bool Steams { get; private set; }

    /// <summary>Whether what everybody knows about the place says that its water does not freeze. Presentation only.</summary>
    public static bool WarmWaterFromText(params string?[] texts) => texts.Any(t => t != null && System.Text.RegularExpressions.Regex.IsMatch(t,
        @"\b(river|race|stream|water|canal|lake|spring|leat|r[ií]o|agua|arroyo|lago|manantial)\b[^.]*\b(never|not|doesn't|nunca|jam[aá]s|no se) (freez|froz|ice|hiel|congel)|\bnever-freezing\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase));

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower, PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };
    private static readonly Dictionary<string, ThemeKit> Cache = new();
    private static Dictionary<string, ObjectArt>? _baseObjects, _winterObjects;
    private static List<string>? _ids;

    public const string ThemeDir = "res://assets/themes/";

    private static string ReadText(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) throw new InvalidOperationException($"ThemeKit: cannot read {path}: {FileAccess.GetOpenError()}");
        return f.GetAsText();
    }

    public static IReadOnlyList<string> AllIds()
    {
        if (_ids != null) return _ids;
        _ids = new List<string>();
        using var d = DirAccess.Open(ThemeDir);
        if (d != null)
            foreach (var f in d.GetFiles())
                if (f.EndsWith(".json") && !f.StartsWith("_")) _ids.Add(f[..^5]);
        _ids.Sort(StringComparer.Ordinal);
        return _ids;
    }

    public static ThemeKit Load(string id) => Load(id, "");

    /// <summary>
    /// Loads a theme, optionally in a season variant. A variant is the theme's own JSON with its
    /// <c>"seasons": { "&lt;season&gt;": { … } }</c> block deep-merged on top (objects merge, values and arrays replace),
    /// so a theme without that block simply comes back unchanged apart from <see cref="Season"/>.
    /// </summary>
    public static ThemeKit Load(string id, string? season, string look = "")
    {
        season ??= "";
        bool open = WarmWater && (season == "winter" || id == "cave");   // a warm spring steams underground all year
        string key = id + "@" + season + "@" + look + (open ? "@open" : "");
        if (Cache.TryGetValue(key, out var t)) return t;
        var opts = new JsonNodeOptions { PropertyNameCaseInsensitive = true };
        var doc = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        _baseObjects ??= JsonSerializer.Deserialize<Dictionary<string, ObjectArt>>(ReadText(ThemeDir + "_objects.json"), Json)!;
        var node = JsonNode.Parse(ReadText(ThemeDir + id + ".json"), opts, doc)!.AsObject();
        if (look != "")
        {
            _looks ??= JsonNode.Parse(ReadText(ThemeDir + "_looks.json"), opts, doc)!.AsObject();
            if (_looks[look] is JsonObject own) Merge(node, own);
        }
        var seasons = node["seasons"] as JsonObject;
        node.Remove("seasons");
        if (open) (seasons?["winter"] as JsonObject)?.Remove("water");
        var patchObjects = season != "" ? seasons?[season]?["objects"] as JsonObject : null;
        if (season != "" && seasons?[season] is JsonObject patch) Merge(node, patch);
        t = node.Deserialize<ThemeKit>(Json)!;
        t.Id = id;
        t.Season = season;
        t.Steams = open;
        if (open && t.Family == "outdoor") (t.Water.Shallow, t.Water.Deep, t.Water.Caustics, t.Water.Clarity, t.Water.Murk) = ("#1f3a3f", "#081519", 0f, 0.7f, 0.75f);   // open water under a winter sky is dark
        if (season == "winter")   // plants no theme speaks of: dry and brown, not summer green
        {
            _winterObjects ??= JsonSerializer.Deserialize<Dictionary<string, ObjectArt>>(ReadText(ThemeDir + "_objects.winter.json"), Json)!;
            foreach (var (k, v) in _winterObjects) if (patchObjects?.ContainsKey(k) != true) t.Objects[k] = v;
        }
        foreach (var (k, v) in _baseObjects)
            if (!t.Objects.ContainsKey(k)) t.Objects[k] = v;
        t.LookName = look;
        PlantSpecies(t);
        Cache[key] = t;
        return t;
    }

    private static JsonObject? _looks;

    /// <summary>Applies the look's trees, their number and the colour of low plants. Winter has its own bare trees and dry grass.</summary>
    private static void PlantSpecies(ThemeKit t)
    {
        if (t.Winter) return;
        var look = t.Look;
        if (t.Family == "outdoor" && t.Season == "autumn")
        {
            if (look.Leaf == null) (look.Leaf, look.LeafB) = ("#dc7a30", "#ecbc4c");
            look.Grass ??= "#b4a468";
            foreach (string s in new[] { "Grass", "TallGrass" })
                if (t.Surfaces.TryGetValue(s, out var g) && g.Tint == null) g.Tint = "#ded0a0";
            if (t.Surfaces.TryGetValue("Leaves", out var litter) && litter.Tint == null) { litter.A = "leaves"; litter.Tint = "#d89a60"; }
        }
        else if (t.Family == "outdoor" && t.Season == "spring" && look.Leaf == null) (look.Leaf, look.LeafB) = ("#a8dc50", "#d0e470");
        foreach (var s in t.Terrain.Scatter)
        {
            if (s.Scenes.Any(x => x.Contains("Tree_") || x.Contains("Pine_")))
            {
                s.Density *= look.TreeDensity;
                if (look.Trees.Count > 0) s.Scenes = look.Trees.Select(x => "nature/" + x).ToList();
            }
            else if (s.Foliage) s.Density *= look.GrassDensity * (s.Scenes.Any(x => x.Contains("Flower")) ? t.Season switch { "spring" => 3f, "autumn" => 0.3f, _ => 1f } : 1f);
        }
        if (look.Trees.Count == 0) return;
        foreach (var kind in new[] { "tree_oak", "tree_birch", "tree_fruit", "tree_swamp" })
        {
            if (!t.Objects.TryGetValue(kind, out var o) || o.Variants is not { Count: > 0 } v || v[0].Scene is not { } first) continue;
            float scale = v[0].Scale * (first.Contains("Twisted") ? 1.6f : 1f);
            t.Objects[kind] = new ObjectArt
            {
                Variants = look.Trees.Select(x => new ObjectArt { Scene = "nature/" + x, Scale = scale }).ToList(),
                Foliage = o.Foliage, RandomRot = o.RandomRot, ScaleRange = o.ScaleRange, Jitter = o.Jitter,
            };
        }
    }

    private static void Merge(JsonObject into, JsonObject patch)
    {
        foreach (var (k, v) in patch.ToList())
        {
            if (v is JsonObject po && into[k] is JsonObject io) Merge(io, po);
            else into[k] = v?.DeepClone();
        }
    }

    /// <summary>This theme in another season ("" for the plain theme). Cached.</summary>
    public ThemeKit WithSeason(string? season) => (season ?? "") == Season ? this : Load(Id, season, LookName);

    /// <summary>Finds the theme for a map: exact id, then an alias, then the default for the map kind, then stone_dungeon. Uses <see cref="DefaultSeason"/>.</summary>
    public static ThemeKit For(string? theme, string? kind) => For(theme, kind, DefaultSeason);

    /// <summary>As <see cref="For(string?, string?)"/> with an explicit season ("", "spring", "summer", "autumn" or "winter").</summary>
    public static ThemeKit For(string? theme, string? kind, string? season)
    {
        var ids = AllIds();
        if (!string.IsNullOrEmpty(theme))
        {
            foreach (var id in ids) if (id == theme) return Load(id, season);
            foreach (var id in ids) if (Load(id).Aliases.Contains(theme!)) return Load(id, season, theme!);
        }
        if (!string.IsNullOrEmpty(kind))
            foreach (var id in ids) if (Load(id).Kinds.Contains(kind!)) return Load(id, season);
        return Load("stone_dungeon", season);
    }

    /// <summary>Theme for a map. Snowy weather outdoors always gives the winter variant; otherwise <paramref name="season"/> or <see cref="DefaultSeason"/>.</summary>
    public static ThemeKit ForMap(Dm.Core.World.LocationMap map, string? season = null)
    {
        season ??= DefaultSeason;
        if (map.Ambience.Weather == "snow") season = "winter";
        var kit = For(map.Theme, map.Kind, season);
        // A timber interior that the story places below decks is drawn as a ship's hold. Presentation only.
        if (kit.Id == "interior_tavern" && AboardShip(map.Id, map.Name, map.Description) && AllIds().Contains("ship_hold")) kit = Load("ship_hold", season);
        return kit;
    }

    /// <summary>True when free text about a place puts it inside a vessel (a hold, a barge, below decks).</summary>
    public static bool AboardShip(params string?[] texts)
    {
        string[] words = { " hold ", " barge", " ship", " hull", "below deck", " galley ", " cabin ", " bilge", " bodega", " barcaza", " barco" };
        int hits = 0;
        foreach (var t in texts)
        {
            if (string.IsNullOrEmpty(t)) continue;
            string low = " " + t.ToLowerInvariant().Replace('_', ' ').Replace(':', ' ').Replace(',', ' ').Replace('.', ' ') + " ";
            foreach (var w in words) if (low.Contains(w)) hits++;
        }
        return hits >= 2;
    }

    /// <summary>
    /// Presentation-only guess of the season from free text (an adventure premise, location descriptions):
    /// "winter" when it talks about ice, snow or frost, else "". Never feeds back into rules or the map.
    /// </summary>
    public static string SeasonFromText(params string?[] texts)
    {
        string[] words = { "winter", "snow", "frozen", "ice-bound", "icebound", "frost", "icicle", "blizzard", " ice ", "sledge", "midwinter", "invierno", "nieve", "nevad", "helad", "hielo", "escarcha", "ventisca", "trineo" };
        int hits = 0;
        foreach (var t in texts)
        {
            if (string.IsNullOrEmpty(t)) continue;
            string low = " " + t.ToLowerInvariant() + " ";
            foreach (var w in words) if (low.Contains(w)) hits++;
        }
        return hits >= 2 ? "winter" : "";
    }

    /// <summary>Art for a surface name (a <c>Surface</c> enum name, "default", or "channel:&lt;Surface&gt;" for water beds).</summary>
    public SurfaceArt SurfaceFor(string surfaceName)
    {
        // Bath halls: glazed green tiles under water, pale slabs round it, whatever the rest of the building is made of.
        if (surfaceName == "bath:bed") return new SurfaceArt { A = "sandstone_tiles", Scale = 1.8f, Tint = "#7fd0c0" };
        if (surfaceName == "bath:floor") return new SurfaceArt { A = "slab_tiles", Scale = 2.2f, Tint = "#b9c9bb" };
        if (surfaceName.StartsWith("channel:"))
        {
            if (Surfaces.TryGetValue("channel", out var c)) return c;
            surfaceName = surfaceName["channel:".Length..];
        }
        return Surfaces.TryGetValue(surfaceName, out var s) ? s : Surfaces.TryGetValue("default", out var d) ? d : new SurfaceArt();
    }

    /// <summary>Resolves aliases. Returns null if the kind has no art entry at all.</summary>
    public ObjectArt? ObjectFor(string kind)
    {
        for (int hop = 0; hop < 6; hop++)
        {
            if (!Objects.TryGetValue(kind, out var a)) return null;
            if (string.IsNullOrEmpty(a.Alias)) return a;
            kind = a.Alias!;
        }
        return null;
    }
}
