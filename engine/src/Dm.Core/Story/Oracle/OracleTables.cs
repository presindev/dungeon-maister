using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dm.Core.Common;

namespace Dm.Core.Story.Oracle;

public static class OracleTableNames
{
    public const string Tones = "tones";
    public const string Themes = "themes";
    public const string AntagonistArchetypes = "antagonist_archetypes";
    public const string AntagonistMotives = "antagonist_motives";
    public const string AntagonistMethods = "antagonist_methods";
    public const string AntagonistScales = "antagonist_scales";
    public const string Twists = "twists";
    public const string FactionConflicts = "faction_conflicts";
    public const string MacguffinKinds = "macguffin_kinds";
    public const string MacguffinProperties = "macguffin_properties";
    public const string OpeningSituations = "opening_situations";
    public const string Constraints = "constraints";
    public const string SparkActions = "spark_actions";
    public const string SparkSubjects = "spark_subjects";
    public const string GraphShapes = "graph_shapes";
    public const string PartyHooks = "party_hooks";
    public const string EventFocus = "event_focus";
    public const string NpcTraits = "npc_traits";
    public const string NpcTics = "npc_tics";
    public const string NpcVoices = "npc_voices";
    public const string LocationSets = "location_sets";
    public const string Cultures = "cultures";
    public const string Forms = "forms";
}

/// <summary>The closed set of random-event focus ids (table <c>event_focus</c>); the drama manager switches on these.</summary>
public static class EventFocusIds
{
    public const string NpcAction = "npc_action";
    public const string ThreadAdvances = "thread_advances";
    public const string CloseThread = "close_thread";
    public const string NewNpc = "new_npc";
    public const string RemoteEvent = "remote_event";
    public const string FactionMoves = "faction_moves";
    public const string PcNegative = "pc_negative";
    public const string PcPositive = "pc_positive";
    public const string CompanionMoment = "companion_moment";
    public const string Environment = "environment";
    public const string ClueSurfaces = "clue_surfaces";
    public const string Ambiguous = "ambiguous";

    public static readonly IReadOnlyList<string> All = new[]
    {
        NpcAction, ThreadAdvances, CloseThread, NewNpc, RemoteEvent, FactionMoves, PcNegative, PcPositive,
        CompanionMoment, Environment, ClueSurfaces, Ambiguous,
    };
}

public sealed class OracleRow
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public double Weight { get; set; } = 1;
    public List<string> Tags { get; set; } = new();

    /// <summary>Value of a "key:value" tag, or null.</summary>
    public string? Tag(string key)
    {
        foreach (var t in Tags)
            if (t.StartsWith(key + ":", StringComparison.Ordinal)) return t[(key.Length + 1)..];
        return null;
    }
}

public sealed class LocationSetRow
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public double Weight { get; set; } = 1;
    public List<LocationSetEntry> Entries { get; set; } = new();
}

/// <summary>An original culture of the game world. Its id is also the id of its name pack.</summary>
public sealed class Culture
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Summary { get; set; } = "";
    /// <summary>How its names sound and are built, for the DM's benefit (the engine mints the actual names).</summary>
    public string NamingStyle { get; set; } = "";
    public List<string> Values { get; set; } = new();
    public List<string> Customs { get; set; } = new();
    public List<string> Taboos { get; set; } = new();
    public string Speech { get; set; } = "";
    public string Dress { get; set; } = "";
    /// <summary>Location kinds where this culture is most at home (hint only).</summary>
    public List<string> AtHomeIn { get; set; } = new();
}

/// <summary>What kind of game an adventure is (a heist, a siege, a hunt): what the player does in it, not what happens.</summary>
public sealed class AdventureForm
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>What the party does, in one line.</summary>
    public string Text { get; set; } = "";
    /// <summary>What the adventure must contain for it: for the forge.</summary>
    public string Needs { get; set; } = "";
    /// <summary>How it is run at the table: for the DM in play.</summary>
    public string Play { get; set; } = "";
    /// <summary>The turn of the first prepared move. Later for games that begin with watching, preparing or playing a part: a heist flooded before it was scouted is no heist.</summary>
    public int FirstMove { get; set; } = 7;
}

public sealed class NpcQuirks
{
    public string Trait { get; set; } = "";
    public string Tic { get; set; } = "";
    public string Voice { get; set; } = "";
}

public sealed class OracleDataException : Exception
{
    public IReadOnlyList<string> Problems { get; }
    public OracleDataException(IReadOnlyList<string> problems)
        : base("Oracle data is invalid:\n- " + string.Join("\n- ", problems)) => Problems = problems;
}

/// <summary>
/// The original random tables campaign variety comes from. Pure data, validated on load; all draws take the
/// caller's seeded <see cref="Rng"/> (the "oracle" stream), so a hand is reproducible from seed + history.
/// </summary>
public sealed class OracleTables
{
    public static readonly IReadOnlyList<string> DefaultLocationKinds = new[]
    {
        "dungeon", "crypt", "cave", "mine", "ruin", "temple", "forest", "swamp", "road", "camp", "village", "interior", "sewer",
        "tavern", "house", "shop", "manor", "tower",
    };

    /// <summary>Reads the location kind ids from <c>worldpack/catalog.json</c> ("location_kinds" object keys); null when the file is absent or has none.</summary>
    public static IReadOnlyList<string>? ReadCatalogLocationKinds(string catalogPath)
    {
        if (!File.Exists(catalogPath)) return null;
        var root = JsonNode.Parse(File.ReadAllText(catalogPath), null,
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (root?["location_kinds"] is not JsonObject kinds || kinds.Count == 0) return null;
        return kinds.Select(k => k.Key).ToList();
    }

    public static readonly IReadOnlyList<string> LocationRoles = new[] { "start", "key", "site", "wild", "finale" };

    /// <summary>Row-count bounds per plain table.</summary>
    public static readonly IReadOnlyDictionary<string, (int Min, int Max)> TableSpecs = new Dictionary<string, (int, int)>
    {
        [OracleTableNames.Tones] = (24, 60),
        [OracleTableNames.Themes] = (24, 60),
        [OracleTableNames.AntagonistArchetypes] = (24, 60),
        [OracleTableNames.AntagonistMotives] = (24, 60),
        [OracleTableNames.AntagonistMethods] = (24, 60),
        [OracleTableNames.AntagonistScales] = (24, 60),
        [OracleTableNames.Twists] = (24, 60),
        [OracleTableNames.FactionConflicts] = (24, 60),
        [OracleTableNames.MacguffinKinds] = (24, 60),
        [OracleTableNames.MacguffinProperties] = (24, 60),
        [OracleTableNames.OpeningSituations] = (24, 60),
        [OracleTableNames.Constraints] = (24, 60),
        [OracleTableNames.PartyHooks] = (24, 60),
        [OracleTableNames.NpcTraits] = (24, 60),
        [OracleTableNames.NpcTics] = (24, 60),
        [OracleTableNames.NpcVoices] = (24, 60),
        [OracleTableNames.SparkActions] = (100, 140),
        [OracleTableNames.SparkSubjects] = (100, 140),
        [OracleTableNames.GraphShapes] = (8, 12),
        [OracleTableNames.EventFocus] = (EventFocusIds.All.Count, EventFocusIds.All.Count),
    };

    private readonly Dictionary<string, List<OracleRow>> _tables = new(StringComparer.Ordinal);
    private readonly List<LocationSetRow> _locationSets = new();
    private readonly List<Culture> _cultures = new();
    private readonly List<AdventureForm> _forms = new();
    private readonly List<string> _loadProblems = new();

    public IReadOnlyList<Culture> Cultures => _cultures;
    public IReadOnlyList<AdventureForm> Forms => _forms;
    public IReadOnlyList<LocationSetRow> LocationSets => _locationSets;
    public IReadOnlyCollection<string> TableNames => _tables.Keys;
    /// <summary>Version string of the ban-list the hand should name; set by the host from the name pack (optional).</summary>
    public string BanListVersion { get; set; } = "";

    private OracleTables() { }

    /// <summary>
    /// Loads and validates the pack. Location kinds are checked against the sibling <c>../catalog.json</c> when it
    /// exists, otherwise against <see cref="DefaultLocationKinds"/>.
    /// </summary>
    public static OracleTables LoadFromDirectory(string dir) => LoadFromDirectory(dir, null);

    /// <summary>Loads and validates every table file in <paramref name="dir"/>; throws <see cref="OracleDataException"/> listing all problems.</summary>
    public static OracleTables LoadFromDirectory(string dir, IReadOnlyCollection<string>? validLocationKinds)
    {
        if (validLocationKinds is null && Directory.Exists(dir))
        {
            try { validLocationKinds = ReadCatalogLocationKinds(Path.Combine(dir, "..", "catalog.json")); }
            catch (JsonException) { validLocationKinds = null; }
        }
        var t = new OracleTables();
        if (!Directory.Exists(dir)) throw new OracleDataException(new[] { $"Oracle directory not found: {dir}" });
        var names = TableSpecs.Keys.Concat(new[] { OracleTableNames.LocationSets, OracleTableNames.Cultures, OracleTableNames.Forms });
        foreach (string name in names)
        {
            string path = Path.Combine(dir, name + ".json");
            if (!File.Exists(path)) { t._loadProblems.Add($"{name}: file {name}.json is missing"); continue; }
            try
            {
                var root = JsonNode.Parse(File.ReadAllText(path), null,
                    new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (root?["rows"] is not JsonArray rows) { t._loadProblems.Add($"{name}: no \"rows\" array"); continue; }
                if (name == OracleTableNames.LocationSets)
                    foreach (var r in rows) { if (r is not null) t._locationSets.Add(r.Deserialize<LocationSetRow>(Json.Options)!); }
                else if (name == OracleTableNames.Cultures)
                    foreach (var r in rows) { if (r is not null) t._cultures.Add(r.Deserialize<Culture>(Json.Options)!); }
                else if (name == OracleTableNames.Forms)
                    foreach (var r in rows) { if (r is not null) t._forms.Add(r.Deserialize<AdventureForm>(Json.Options)!); }
                else
                    t._tables[name] = rows.Select(ParseRow).ToList();
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException or FormatException)
            {
                t._loadProblems.Add($"{name}: cannot parse {name}.json: {e.Message}");
            }
        }
        string banPath = Path.Combine(dir, "..", "names", "banlist.json");
        if (File.Exists(banPath))
        {
            try { t.BanListVersion = JsonNode.Parse(File.ReadAllText(banPath))?["version"]?.GetValue<string>() ?? ""; }
            catch (JsonException) { /* the name pack loader reports ban-list problems */ }
        }
        var problems = t.Validate(validLocationKinds ?? DefaultLocationKinds);
        if (problems.Count > 0) throw new OracleDataException(problems);
        return t;
    }

    private static OracleRow ParseRow(JsonNode? node)
    {
        if (node is JsonValue v && v.TryGetValue<string>(out var text))
        {
            // Shorthand: "row_id :: text", or just "text" (the id is then derived from the text).
            int sep = text.IndexOf(" :: ", StringComparison.Ordinal);
            return sep > 0
                ? new OracleRow { Id = text[..sep].Trim(), Text = text[(sep + 4)..].Trim() }
                : new OracleRow { Id = Slug(text), Text = text.Trim() };
        }
        var row = node.Deserialize<OracleRow>(Json.Options) ?? new OracleRow();
        row.Text = row.Text.Trim();
        if (row.Id.Length == 0) row.Id = Slug(row.Text);
        return row;
    }

    /// <summary>Derives a stable row id from its text: lower-case words joined by '_', at most 48 characters.</summary>
    public static string Slug(string text)
    {
        var sb = new StringBuilder();
        bool gap = false;
        foreach (char c in text.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                if (gap && sb.Length > 0) sb.Append('_');
                gap = false;
                sb.Append(c);
            }
            else if (c != '\'' && c != '’') gap = true;
        }
        string s = sb.ToString();
        if (s.Length <= 48) return s;
        int cut = s.LastIndexOf('_', 48);
        return cut > 16 ? s[..cut] : s[..48];
    }

    /// <summary>All data problems, each a full sentence naming table and row. Empty when the pack is valid.</summary>
    public IReadOnlyList<string> Validate(IReadOnlyCollection<string> validLocationKinds)
    {
        var problems = new List<string>(_loadProblems);
        foreach (var (name, (min, max)) in TableSpecs)
        {
            if (!_tables.TryGetValue(name, out var rows)) continue;
            if (rows.Count < min || rows.Count > max)
                problems.Add($"{name}: has {rows.Count} rows; must have between {min} and {max}");
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var seenText = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                if (string.IsNullOrWhiteSpace(r.Text)) problems.Add($"{name}: row {i} has empty text");
                if (string.IsNullOrWhiteSpace(r.Id)) problems.Add($"{name}: row {i} has an empty id");
                else if (!seen.Add(r.Id)) problems.Add($"{name}: duplicate row id '{r.Id}'");
                if (!string.IsNullOrWhiteSpace(r.Text) && !seenText.Add(r.Text)) problems.Add($"{name}: duplicate row text '{r.Text}'");
                if (r.Weight <= 0 || double.IsNaN(r.Weight)) problems.Add($"{name}: row '{r.Id}' has non-positive weight");
            }
        }
        if (_tables.TryGetValue(OracleTableNames.EventFocus, out var focus))
        {
            var ids = focus.Select(r => r.Id).ToHashSet();
            foreach (string id in EventFocusIds.All)
                if (!ids.Contains(id)) problems.Add($"event_focus: closed-set id '{id}' is missing");
            foreach (string id in ids)
                if (!EventFocusIds.All.Contains(id)) problems.Add($"event_focus: id '{id}' is not in the closed set EventFocusIds");
        }
        if (_tables.TryGetValue(OracleTableNames.GraphShapes, out var shapes))
            foreach (var s in shapes)
                if (!int.TryParse(s.Tag("min_nodes"), out int mn) || mn < 2 || mn > 6)
                    problems.Add($"graph_shapes: row '{s.Id}' needs a tag min_nodes:<2..6>");

        // Location sets.
        if (_locationSets.Count is < 24 or > 60)
            problems.Add($"location_sets: has {_locationSets.Count} rows; must have between 24 and 60");
        var setIds = new HashSet<string>();
        foreach (var set in _locationSets)
        {
            string where = $"location_sets: set '{set.Id}'";
            if (string.IsNullOrWhiteSpace(set.Id)) problems.Add("location_sets: a set has an empty id");
            else if (!setIds.Add(set.Id)) problems.Add($"location_sets: duplicate set id '{set.Id}'");
            if (string.IsNullOrWhiteSpace(set.Text)) problems.Add($"{where} has empty text");
            if (set.Weight <= 0) problems.Add($"{where} has non-positive weight");
            if (set.Entries.Count is < 4 or > 6) problems.Add($"{where} has {set.Entries.Count} entries; must have 4 to 6");
            int starts = 0;
            var flavours = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var e in set.Entries)
            {
                if (!validLocationKinds.Contains(e.Kind))
                    problems.Add($"{where} uses location kind '{e.Kind}', which is not one of: {string.Join(", ", validLocationKinds)}");
                if (string.IsNullOrWhiteSpace(e.Flavour)) problems.Add($"{where} has an entry of kind '{e.Kind}' without a flavour");
                else if (!flavours.Add(e.Flavour)) problems.Add($"{where} repeats flavour '{e.Flavour}'");
                if (!LocationRoles.Contains(e.Role)) problems.Add($"{where} has an entry with unknown role '{e.Role}'");
                if (e.Role == "start") starts++;
            }
            if (starts != 1) problems.Add($"{where} has {starts} entries with role 'start'; must have exactly one");
            if (!set.Entries.Any(e => e.Role is "key" or "finale")) problems.Add($"{where} has no 'key' or 'finale' entry");
        }

        // Cultures.
        if (_cultures.Count is < 6 or > 8) problems.Add($"cultures: has {_cultures.Count} rows; must have 6 to 8");
        var cultureIds = new HashSet<string>();
        foreach (var c in _cultures)
        {
            if (string.IsNullOrWhiteSpace(c.Id)) { problems.Add("cultures: a culture has an empty id"); continue; }
            if (!cultureIds.Add(c.Id)) problems.Add($"cultures: duplicate id '{c.Id}'");
            if (string.IsNullOrWhiteSpace(c.Name)) problems.Add($"cultures: '{c.Id}' has no name");
            if (string.IsNullOrWhiteSpace(c.Summary)) problems.Add($"cultures: '{c.Id}' has no summary");
            if (string.IsNullOrWhiteSpace(c.NamingStyle)) problems.Add($"cultures: '{c.Id}' has no naming_style");
            if (c.Values.Count < 2) problems.Add($"cultures: '{c.Id}' needs at least two values");
            if (c.Customs.Count < 2) problems.Add($"cultures: '{c.Id}' needs at least two customs");
            foreach (string k in c.AtHomeIn)
                if (!validLocationKinds.Contains(k)) problems.Add($"cultures: '{c.Id}' at_home_in uses unknown location kind '{k}'");
        }
        if (_forms.Count < 12) problems.Add($"forms: has {_forms.Count} rows; must have at least 12");
        foreach (var f in _forms)
            if (new[] { f.Id, f.Name, f.Text, f.Needs, f.Play }.Any(string.IsNullOrWhiteSpace)) problems.Add($"forms: '{f.Id}' has an empty field");
        if (_forms.Select(f => f.Id).Distinct().Count() != _forms.Count) problems.Add("forms: duplicate row id");
        return problems;
    }

    /// <summary>
    /// The kind of game, drawn apart from the hand so that older seeds keep theirs. None of the last
    /// <see cref="OracleHistory.FormExclusion"/> adventures' forms comes again. <paramref name="wanted"/> names one outright.
    /// </summary>
    public AdventureForm DrawForm(Rng rng, OracleHistory? history, string wanted = "")
    {
        history ??= new OracleHistory();
        if (wanted.Length > 0) return _forms.FirstOrDefault(f => f.Id == wanted) ?? throw new ArgumentException($"No form '{wanted}'. Known: {string.Join(", ", _forms.Select(f => f.Id))}");
        return rng.PickWeighted(_forms, f => history.Excludes(OracleTableNames.Forms, f.Id) ? 0 : history.WeightFactor(OracleTableNames.Forms, f.Id));
    }

    /// <summary>Raw rows of a plain table (see <see cref="OracleTableNames"/>).</summary>
    public IReadOnlyList<OracleRow> Table(string name) =>
        _tables.TryGetValue(name, out var rows) ? rows : throw new KeyNotFoundException($"No oracle table '{name}'.");

    public Culture? FindCulture(string id) => _cultures.FirstOrDefault(c => c.Id == id);

    // ---- drawing -------------------------------------------------------------------------------------------

    public static OracleHand Draw(OracleTables tables, Rng oracleRng, OracleHistory? history) => tables.Draw(oracleRng, history);

    /// <summary>
    /// Draws one hand. Fixed draw order, so the same rng state and history always give the same hand. Rows used in
    /// the history window are down-weighted (never excluded); rows are not repeated inside one hand.
    /// </summary>
    public OracleHand Draw(Rng oracleRng, OracleHistory? history)
    {
        history ??= new OracleHistory();
        var hand = new OracleHand { Id = "oh_" + oracleRng.NextUInt().ToString("x8"), BanListVersion = BanListVersion };

        hand.Tones = PickMany(OracleTableNames.Tones, 2, oracleRng, history);
        hand.Theme = PickOne(OracleTableNames.Themes, oracleRng, history);
        hand.Antagonist = new AntagonistDraw
        {
            Archetype = PickOne(OracleTableNames.AntagonistArchetypes, oracleRng, history),
            Motive = PickOne(OracleTableNames.AntagonistMotives, oracleRng, history),
            Method = PickOne(OracleTableNames.AntagonistMethods, oracleRng, history),
            Scale = PickOne(OracleTableNames.AntagonistScales, oracleRng, history),
        };
        hand.Twist = PickOne(OracleTableNames.Twists, oracleRng, history);
        hand.FactionConflict = PickOne(OracleTableNames.FactionConflicts, oracleRng, history);
        hand.Macguffin = new MacguffinDraw
        {
            Kind = PickOne(OracleTableNames.MacguffinKinds, oracleRng, history),
            Property = PickOne(OracleTableNames.MacguffinProperties, oracleRng, history),
        };
        hand.OpeningSituation = PickOne(OracleTableNames.OpeningSituations, oracleRng, history);
        hand.Constraints = PickMany(OracleTableNames.Constraints, 3, oracleRng, history);
        for (int i = 0; i < 3; i++)
        {
            SparkPair pair;
            do pair = DrawSpark(oracleRng);
            while (hand.SparkWords.Any(s => s.Action == pair.Action || s.Subject == pair.Subject));
            hand.SparkWords.Add(pair);
        }

        var set = oracleRng.PickWeighted(_locationSets, s => s.Weight * history.WeightFactor(OracleTableNames.LocationSets, s.Id));
        hand.LocationSet = new LocationSetDraw
        {
            Id = set.Id,
            Text = set.Text,
            Entries = set.Entries.Select(e => new LocationSetEntry { Kind = e.Kind, Flavour = e.Flavour, Role = e.Role }).ToList(),
        };
        var shapes = Table(OracleTableNames.GraphShapes)
            .Where(s => int.Parse(s.Tag("min_nodes") ?? "2") <= set.Entries.Count).ToList();
        if (shapes.Count == 0) shapes = Table(OracleTableNames.GraphShapes).ToList();
        var shape = oracleRng.PickWeighted(shapes, s => s.Weight * history.WeightFactor(OracleTableNames.GraphShapes, s.Id));
        hand.GraphShape = new OraclePick(OracleTableNames.GraphShapes, shape.Id, shape.Text);

        hand.PartyHooks = PickMany(OracleTableNames.PartyHooks, oracleRng.Range(1, 2), oracleRng, history);

        int cultureCount = Math.Min(_cultures.Count, oracleRng.Range(2, 3));
        var pool = _cultures.ToList();
        for (int i = 0; i < cultureCount; i++)
        {
            var c = oracleRng.PickWeighted(pool, x => history.WeightFactor(OracleTableNames.Cultures, x.Id));
            pool.Remove(c);
            hand.Cultures.Add(c.Id);
        }
        return hand;
    }

    private OraclePick PickOne(string table, Rng rng, OracleHistory history) => PickMany(table, 1, rng, history)[0];

    private List<OraclePick> PickMany(string table, int count, Rng rng, OracleHistory history)
    {
        var pool = Table(table).ToList();
        var picks = new List<OraclePick>();
        for (int i = 0; i < count && pool.Count > 0; i++)
        {
            var row = rng.PickWeighted(pool, r => history.Excludes(table, r.Id) ? 0 : r.Weight * history.WeightFactor(table, r.Id));
            pool.Remove(row);
            picks.Add(new OraclePick(table, row.Id, row.Text));
        }
        return picks;
    }

    /// <summary>Random-event focus for a scene interrupt; ids are the closed set <see cref="EventFocusIds"/>.</summary>
    public OraclePick DrawEventFocus(Rng rng)
    {
        var row = rng.PickWeighted(Table(OracleTableNames.EventFocus), r => r.Weight);
        return new OraclePick(OracleTableNames.EventFocus, row.Id, row.Text);
    }

    public SparkPair DrawSpark(Rng rng) => new()
    {
        Action = rng.Pick(Table(OracleTableNames.SparkActions)).Text,
        Subject = rng.Pick(Table(OracleTableNames.SparkSubjects)).Text,
    };

    public NpcQuirks DrawNpcQuirks(Rng rng) => new()
    {
        Trait = rng.Pick(Table(OracleTableNames.NpcTraits)).Text,
        Tic = rng.Pick(Table(OracleTableNames.NpcTics)).Text,
        Voice = rng.Pick(Table(OracleTableNames.NpcVoices)).Text,
    };
}
