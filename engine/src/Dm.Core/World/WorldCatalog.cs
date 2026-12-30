using System.Text;
using System.Text.Json.Serialization;
using Dm.Core.Common;

namespace Dm.Core.World;

/// <summary>
/// The closed world vocabulary: location kinds, zone purposes, object kinds and features. The LLM Dungeon Master
/// may only ask for keys that exist here (<see cref="DescribeForPrompt"/> lists them); the map generator reads
/// every placement rule, size and default from this data, so new content is added by editing
/// <c>worldpack/catalog.json</c> only.
/// </summary>
public sealed class WorldCatalog
{
    public int Version { get; set; } = 1;
    public Dictionary<string, LocationKindDef> LocationKinds { get; set; } = new();
    public Dictionary<string, ZonePurposeDef> ZonePurposes { get; set; } = new();
    public Dictionary<string, FeatureDef> Features { get; set; } = new();
    public Dictionary<string, ObjectKindDef> ObjectKinds { get; set; } = new();

    /// <summary>Generator families implemented in code. A location kind picks one with <see cref="LocationKindDef.Family"/>.</summary>
    public static readonly IReadOnlyList<string> Families = new[] { "rooms", "cave", "wilderness", "village", "interior", "ruin" };

    /// <summary>Placement rules understood by the prop placer.</summary>
    public static readonly IReadOnlyList<string> PlacementRules = new[]
    {
        "against_wall", "center", "corner", "scattered", "ring", "rows", "symmetric", "on_wall", "in_wall", "doorway",
    };

    public const string FallbackLocationKind = "dungeon";
    public const string FallbackZonePurpose = "room";

    // ------------------------------------------------------------------ loading

    /// <summary>Parses and validates catalog JSON. Throws <see cref="InvalidDataException"/> listing every problem.</summary>
    public static WorldCatalog FromJson(string json)
    {
        var catalog = Json.Deserialize<WorldCatalog>(json);
        catalog.Normalise();
        var errors = catalog.Validate();
        if (errors.Count > 0)
            throw new InvalidDataException("World catalog is invalid:\n - " + string.Join("\n - ", errors));
        return catalog;
    }

    public static WorldCatalog Load(string path) => FromJson(File.ReadAllText(path));

    private static readonly object DefaultLock = new();
    private static WorldCatalog? _default;

    /// <summary>
    /// Loads <c>worldpack/catalog.json</c>: from the <c>DM_WORLDPACK</c> directory if set, else by walking up from the
    /// application base directory and the current directory. The result is cached (the catalog is immutable data).
    /// </summary>
    public static WorldCatalog LoadDefault()
    {
        lock (DefaultLock)
        {
            if (_default != null) return _default;
            string path = FindDefaultPath() ?? throw new FileNotFoundException(
                "worldpack/catalog.json was not found. Set DM_WORLDPACK to the worldpack directory.");
            _default = Load(path);
            return _default;
        }
    }

    public static string? FindDefaultPath()
    {
        string? env = Environment.GetEnvironmentVariable("DM_WORLDPACK");
        if (!string.IsNullOrWhiteSpace(env))
        {
            string candidate = Path.Combine(env, "catalog.json");
            if (File.Exists(candidate)) return candidate;
        }
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                string candidate = Path.Combine(dir.FullName, "worldpack", "catalog.json");
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    private void Normalise()
    {
        foreach (var (key, def) in LocationKinds) def.Key = key;
        foreach (var (key, def) in ZonePurposes) def.Key = key;
        foreach (var (key, def) in Features) def.Key = key;
        foreach (var (key, def) in ObjectKinds) def.Key = key;
    }

    // ------------------------------------------------------------------ validation

    /// <summary>Checks internal consistency (every reference resolves, sizes are sane). Empty list = valid.</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();
        if (LocationKinds.Count == 0) errors.Add("no location_kinds");
        if (!LocationKinds.ContainsKey(FallbackLocationKind)) errors.Add($"location kind '{FallbackLocationKind}' is required (fallback)");
        if (!ZonePurposes.ContainsKey(FallbackZonePurpose)) errors.Add($"zone purpose '{FallbackZonePurpose}' is required (fallback)");
        foreach (string required in new[] { "door", "torch_wall", "rubble", "bridge", "stairs_up", "stairs_down" })
            if (!ObjectKinds.ContainsKey(required)) errors.Add($"object kind '{required}' is required by the generator");

        foreach (var (key, o) in ObjectKinds)
        {
            if (!IsKey(key)) errors.Add($"object kind '{key}': keys must be lower snake_case");
            if (string.IsNullOrWhiteSpace(o.Name)) errors.Add($"object kind '{key}': name is empty");
            if (o.W < 1 || o.H < 1 || o.W > 4 || o.H > 8) errors.Add($"object kind '{key}': footprint {o.W}x{o.H} out of range (4 wide, 8 long)");
            if (o.LightRadius < 0 || o.LightRadius > 120) errors.Add($"object kind '{key}': light_radius out of range");
            if (o.LightRadius % GridPos.FeetPerCell != 0) errors.Add($"object kind '{key}': light_radius must be a multiple of 5 ft");
            if (o.Container && string.IsNullOrWhiteSpace(o.LootTable)) errors.Add($"object kind '{key}': container without loot_table");
            CheckPlace($"object kind '{key}'", o.Place, errors);
        }

        foreach (var (key, z) in ZonePurposes)
        {
            if (!IsKey(key)) errors.Add($"zone purpose '{key}': keys must be lower snake_case");
            if (z.MinSize.Length != 2 || z.MaxSize.Length != 2) { errors.Add($"zone purpose '{key}': min_size/max_size must be [w,h]"); continue; }
            if (z.MinSize[0] < 2 || z.MinSize[1] < 2 || z.MaxSize[0] < z.MinSize[0] || z.MaxSize[1] < z.MinSize[1] || z.MaxSize[0] > 24 || z.MaxSize[1] > 24)
                errors.Add($"zone purpose '{key}': sizes out of range");
            if (z.Setting is not ("indoor" or "outdoor" or "any")) errors.Add($"zone purpose '{key}': setting must be indoor|outdoor|any");
            if (z.Door != null && !ObjectKinds.ContainsKey(z.Door)) errors.Add($"zone purpose '{key}': unknown door kind '{z.Door}'");
            foreach (var p in z.Props)
            {
                if (!ObjectKinds.ContainsKey(p.Kind)) errors.Add($"zone purpose '{key}': unknown prop '{p.Kind}'");
                if (p.Min < 0 || p.Max < p.Min) errors.Add($"zone purpose '{key}': prop '{p.Kind}' has bad min/max");
                if (p.Place != null) CheckPlace($"zone purpose '{key}' prop '{p.Kind}'", p.Place, errors);
            }
        }

        foreach (var (key, f) in Features)
        {
            if (!IsKey(key)) errors.Add($"feature '{key}': keys must be lower snake_case");
            foreach (string fam in f.Families)
                if (!Families.Contains(fam)) errors.Add($"feature '{key}': unknown family '{fam}'");
        }

        foreach (var (key, k) in LocationKinds)
        {
            if (!IsKey(key)) errors.Add($"location kind '{key}': keys must be lower snake_case");
            if (!Families.Contains(k.Family)) errors.Add($"location kind '{key}': unknown family '{k.Family}'");
            if (k.BaseLight is not ("bright" or "dim" or "dark")) errors.Add($"location kind '{key}': base_light must be bright|dim|dark");
            if (k.Fog < 0 || k.Fog > 1) errors.Add($"location kind '{key}': fog must be 0..1");
            if (string.IsNullOrWhiteSpace(k.Theme)) errors.Add($"location kind '{key}': theme is empty");
            foreach (string z in k.ZonePurposes.Concat(k.FillerZones).Concat(k.DefaultZones))
                if (!ZonePurposes.ContainsKey(z)) errors.Add($"location kind '{key}': unknown zone purpose '{z}'");
            foreach (string f in k.Features)
                if (!Features.ContainsKey(f)) errors.Add($"location kind '{key}': unknown feature '{f}'");
            foreach (string t in k.Trees)
                if (!ObjectKinds.ContainsKey(t)) errors.Add($"location kind '{key}': unknown tree '{t}'");
            foreach (var s in k.Scatter)
                if (!ObjectKinds.ContainsKey(s.Kind)) errors.Add($"location kind '{key}': unknown scatter object '{s.Kind}'");
        }
        return errors;
    }

    private void CheckPlace(string owner, string place, List<string> errors)
    {
        if (place.StartsWith("near:", StringComparison.Ordinal))
        {
            if (!ObjectKinds.ContainsKey(place[5..])) errors.Add($"{owner}: placement '{place}' refers to an unknown object kind");
        }
        else if (!PlacementRules.Contains(place)) errors.Add($"{owner}: unknown placement rule '{place}'");
    }

    private static bool IsKey(string key)
    {
        if (key.Length == 0) return false;
        foreach (char c in key)
            if (!(c is >= 'a' and <= 'z' || c is >= '0' and <= '9' || c == '_')) return false;
        return true;
    }

    // ------------------------------------------------------------------ lookups

    public LocationKindDef? FindLocationKind(string? key) => key != null && LocationKinds.TryGetValue(NormaliseKey(key), out var d) ? d : null;
    public ZonePurposeDef? FindZonePurpose(string? key) => key != null && ZonePurposes.TryGetValue(NormaliseKey(key), out var d) ? d : null;
    public ObjectKindDef? FindObjectKind(string? key) => key != null && ObjectKinds.TryGetValue(NormaliseKey(key), out var d) ? d : null;
    public FeatureDef? FindFeature(string? key) => key != null && Features.TryGetValue(NormaliseKey(key), out var d) ? d : null;

    /// <summary>Lower-cases and converts spaces/dashes to underscores so "Boss Chamber" matches "boss_chamber".</summary>
    public static string NormaliseKey(string key) => key.Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_');

    /// <summary>
    /// Creates a map object of the given kind with all catalog defaults applied (footprint, blocking, cover, light,
    /// tags, verbs in State["verbs"], container/loot table). Returns null for an unknown kind.
    /// </summary>
    public MapObject? CreateObject(string kind, string id, GridPos pos, int rot = 0)
    {
        var def = FindObjectKind(kind);
        if (def == null) return null;
        var o = new MapObject
        {
            Id = id,
            Kind = def.Key,
            Name = def.Name,
            Description = def.Description,
            Pos = pos,
            W = def.W,
            H = def.H,
            Rot = rot & 3,
            BlocksMove = def.BlocksMove,
            BlocksSight = def.BlocksSight,
            Cover = def.Cover,
            LightRadius = def.LightRadius,
            LightColor = def.LightRadius > 0 ? def.LightColor : null,
            Tags = new List<string>(def.Tags),
        };
        if (def.Verbs.Count > 0) o.State["verbs"] = string.Join(",", def.Verbs);
        if (def.LightRadius > 0) o.SetFlag("lit", def.Lit);
        if (def.Container)
        {
            if (!o.Tags.Contains("container")) o.Tags.Add("container");
            o.State["loot_table"] = def.LootTable ?? "";
        }
        return o;
    }

    // ------------------------------------------------------------------ prompt text

    /// <summary>
    /// Compact listing of every valid key for the LLM that writes <see cref="LocationSpec"/>s. Roughly 1.5k tokens.
    /// </summary>
    public string DescribeForPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("WORLD CATALOG — use only these keys in a location spec.");
        sb.AppendLine("sizes: small | medium | large. exit sides: n | e | s | w | \"\" (inside, e.g. stairs).");
        sb.AppendLine("zone tags with effect: locked (doors locked), secret (hidden door), dark (no lights), lit.");
        sb.AppendLine();
        sb.AppendLine("LOCATION KINDS (kind: description | themes | typical zones | features)");
        foreach (var (key, k) in LocationKinds)
        {
            sb.Append(key).Append(": ").Append(k.Description);
            sb.Append(" | themes: ").Append(string.Join(", ", k.Themes.Count > 0 ? k.Themes : new List<string> { k.Theme }));
            sb.Append(" | zones: ").Append(string.Join(", ", k.ZonePurposes));
            sb.Append(" | features: ").Append(string.Join(", ", k.Features));
            sb.AppendLine();
        }
        sb.AppendLine();
        sb.AppendLine("ZONE PURPOSES (any purpose may be requested anywhere; it is adapted to the place)");
        foreach (var (key, z) in ZonePurposes)
            sb.Append(key).Append(": ").Append(z.Description).AppendLine();
        sb.AppendLine();
        sb.AppendLine("FEATURES");
        foreach (var (key, f) in Features)
            sb.Append(key).Append(": ").Append(f.Description).AppendLine();
        sb.AppendLine();
        sb.AppendLine("OBJECT KINDS (extra props for a zone)");
        var line = new StringBuilder();
        foreach (string key in ObjectKinds.Keys)
        {
            if (line.Length + key.Length > 110)
            {
                sb.AppendLine(line.ToString().TrimEnd(' ', ','));
                line.Clear();
            }
            line.Append(key).Append(", ");
        }
        if (line.Length > 0) sb.AppendLine(line.ToString().TrimEnd(' ', ','));
        sb.AppendLine();
        sb.AppendLine("EXIT KINDS: door, double_door, gate, road, path, stairs_up, stairs_down, ladder, trapdoor, cave_mouth, portal");
        return sb.ToString();
    }
}

public sealed class LocationKindDef
{
    [JsonIgnore] public string Key { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>One of <see cref="WorldCatalog.Families"/>.</summary>
    public string Family { get; set; } = "rooms";
    /// <summary>Default art theme key.</summary>
    public string Theme { get; set; } = "";
    /// <summary>Themes the DM may choose from.</summary>
    public List<string> Themes { get; set; } = new();
    public bool Outdoors { get; set; }
    /// <summary>"bright", "dim" or "dark" before time of day and local lights.</summary>
    public string BaseLight { get; set; } = "dark";
    public string SoundBed { get; set; } = "";
    public double Fog { get; set; }
    /// <summary>Default ground surface.</summary>
    public Surface Floor { get; set; } = Surface.Stone;
    /// <summary>Zone purposes that suit this kind (prompt guidance; any purpose is accepted).</summary>
    public List<string> ZonePurposes { get; set; } = new();
    /// <summary>Purposes used for the extra rooms/areas the generator adds around the requested zones.</summary>
    public List<string> FillerZones { get; set; } = new();
    /// <summary>Zones generated when the spec lists none.</summary>
    public List<string> DefaultZones { get; set; } = new();
    public List<string> Features { get; set; } = new();
    /// <summary>Default exit kind when the spec does not say.</summary>
    public string ExitKind { get; set; } = "path";
    /// <summary>Tree species (object kinds) for outdoor families; repeat a key to weight it.</summary>
    public List<string> Trees { get; set; } = new();
    /// <summary>Location-wide clutter: object kind and density per 1000 open cells.</summary>
    public List<ScatterRule> Scatter { get; set; } = new();
    /// <summary>Family-specific tuning knobs (e.g. "tree_density", "wet_corridors", "round").</summary>
    public Dictionary<string, double> Params { get; set; } = new();

    public double Param(string key, double fallback = 0) => Params.TryGetValue(key, out double v) ? v : fallback;
}

public sealed class ScatterRule
{
    public string Kind { get; set; } = "";
    [JsonPropertyName("per_1000")] public double Per1000 { get; set; }
}

public sealed class ZonePurposeDef
{
    [JsonIgnore] public string Key { get; set; } = "";
    public string Description { get; set; } = "";
    public Surface Floor { get; set; } = Surface.Stone;
    /// <summary>[w,h] of a "small" zone of this purpose, in cells.</summary>
    public int[] MinSize { get; set; } = { 4, 4 };
    /// <summary>[w,h] of a "large" zone of this purpose, in cells.</summary>
    public int[] MaxSize { get; set; } = { 8, 6 };
    /// <summary>"indoor" (needs walls and a roof: a building in a village), "outdoor" (open yard) or "any".</summary>
    public string Setting { get; set; } = "indoor";
    /// <summary>Preferred room shapes: rect, chamfered, L, cross, circle, pillared, rough, blob, pool.</summary>
    public List<string> Shapes { get; set; } = new();
    /// <summary>Placed as far from the arrival point as the layout allows.</summary>
    public bool FarFromEntrance { get; set; }
    /// <summary>Spawn tag for occupants and ambient spawns here: npc, guard, monster, boss.</summary>
    public string SpawnTag { get; set; } = "npc";
    /// <summary>Unreserved spawn points the encounter builder may use.</summary>
    public int AmbientSpawns { get; set; }
    /// <summary>Door object kind used for this zone's entrances (default: door).</summary>
    public string? Door { get; set; }
    public List<PropRule> Props { get; set; } = new();
}

public sealed class PropRule
{
    public string Kind { get; set; } = "";
    public int Min { get; set; }
    public int Max { get; set; } = 1;
    /// <summary>Placement rule; null = the object kind's default.</summary>
    public string? Place { get; set; }
}

public sealed class FeatureDef
{
    [JsonIgnore] public string Key { get; set; } = "";
    public string Description { get; set; } = "";
    /// <summary>Generator families that implement this feature.</summary>
    public List<string> Families { get; set; } = new();
}

public sealed class ObjectKindDef
{
    [JsonIgnore] public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>One-line description; "{zone}" and "{location}" are replaced at placement.</summary>
    public string Description { get; set; } = "";
    public int W { get; set; } = 1;
    public int H { get; set; } = 1;
    public bool BlocksMove { get; set; }
    public bool BlocksSight { get; set; }
    public CoverLevel Cover { get; set; }
    /// <summary>Bright-light radius in feet when lit (dim light reaches twice as far).</summary>
    public int LightRadius { get; set; }
    public string? LightColor { get; set; }
    /// <summary>Whether a light source starts lit.</summary>
    public bool Lit { get; set; } = true;
    public List<string> Verbs { get; set; } = new();
    public List<string> Tags { get; set; } = new();
    public bool Container { get; set; }
    public string? LootTable { get; set; }
    /// <summary>Default placement rule: against_wall, center, corner, scattered, near:&lt;kind&gt;, ring, rows, symmetric, on_wall, in_wall, doorway.</summary>
    public string Place { get; set; } = "scattered";
}
