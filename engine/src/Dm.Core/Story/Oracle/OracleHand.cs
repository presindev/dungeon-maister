using Dm.Core.World;
using Dm.Core.Common;
using System.Text;

namespace Dm.Core.Story.Oracle;

/// <summary>One drawn row: which table, which row id (stable, used for history) and its text.</summary>
public sealed class OraclePick
{
    public string Table { get; set; } = "";
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";

    public OraclePick() { }
    public OraclePick(string table, string id, string text) { Table = table; Id = id; Text = text; }
    public override string ToString() => Text;
}

/// <summary>A Mythic-style two-word meaning prompt: an action and a subject to be interpreted against canon.</summary>
public sealed class SparkPair
{
    public string Action { get; set; } = "";
    public string Subject { get; set; } = "";
    public override string ToString() => $"{Action} / {Subject}";
}

/// <summary>Four independent draws; the combination is what pushes the model off its mode.</summary>
public sealed class AntagonistDraw
{
    public OraclePick Archetype { get; set; } = new();
    public OraclePick Motive { get; set; } = new();
    public OraclePick Method { get; set; } = new();
    public OraclePick Scale { get; set; } = new();
}

public sealed class MacguffinDraw
{
    public OraclePick Kind { get; set; } = new();
    public OraclePick Property { get; set; } = new();
}

public sealed class LocationSetEntry
{
    /// <summary>A location kind the map generator can build (from the world catalog).</summary>
    public string Kind { get; set; } = "";
    /// <summary>Evocative sub-flavour, e.g. kind "ruin" flavour "drowned monastery".</summary>
    public string Flavour { get; set; } = "";
    /// <summary>"start", "key", "site", "wild" or "finale".</summary>
    public string Role { get; set; } = "site";
    /// <summary>Two catalog themes of this kind drawn by the dice; the forge takes one unless the place's own words rule both out.</summary>
    public List<string> Looks { get; set; } = new();
}

public sealed class LocationSetDraw
{
    public string Id { get; set; } = "";
    public string Text { get; set; } = "";
    public List<LocationSetEntry> Entries { get; set; } = new();

    /// <summary>Draws two looks for every place whose kind has more than two; left alone, a model takes the first of the list every time.</summary>
    public void DrawLooks(WorldCatalog catalog, Rng rng)
    {
        foreach (var e in Entries)
        {
            if (!catalog.LocationKinds.TryGetValue(e.Kind, out var kind) || kind.Themes.Count < 3) continue;
            var pool = kind.Themes.ToList();
            rng.Shuffle(pool);
            // "burnt upper mill", "fishing village": the place already says which look it has
            var words = e.Flavour.ToLowerInvariant().Split(' ', ',', '-', '\'');
            e.Looks = pool.FirstOrDefault(t => words.Contains(t.Split('_')[0])) is { } said ? new List<string> { said } : pool.Take(2).ToList();
        }
    }
}

/// <summary>
/// The engine-drawn ingredients of one campaign. Stored with the campaign so it can be audited or regenerated.
/// The model must reconcile every element; <see cref="Elements"/> gives the stable keys of the coverage report.
/// </summary>
public sealed class OracleHand
{
    public string Id { get; set; } = "";
    public List<OraclePick> Tones { get; set; } = new();
    public OraclePick Theme { get; set; } = new();
    public AntagonistDraw Antagonist { get; set; } = new();
    public OraclePick Twist { get; set; } = new();
    public OraclePick FactionConflict { get; set; } = new();
    public MacguffinDraw Macguffin { get; set; } = new();
    public OraclePick OpeningSituation { get; set; } = new();
    public List<OraclePick> Constraints { get; set; } = new();
    public List<SparkPair> SparkWords { get; set; } = new();
    public OraclePick GraphShape { get; set; } = new();
    /// <summary>What kind of game this is; null in hands drawn before forms existed.</summary>
    public AdventureForm? Form { get; set; }
    public LocationSetDraw LocationSet { get; set; } = new();
    /// <summary>"spring", "summer", "autumn" or "winter"; "" in hands drawn before seasons existed.</summary>
    public string Season { get; set; } = "";

    /// <summary>The season of the adventure: the player's wish first, then what the drawn places say of themselves, else the dice.</summary>
    public void DrawSeason(Rng rng, string wish = "")
    {
        string drawn = rng.PickWeighted(new[] { "spring", "summer", "autumn", "winter" }, s => s == "winter" ? 2 : 3);
        string places = LocationSet.Text + " " + string.Join(" ", LocationSet.Entries.Select(e => e.Flavour));
        Season = Named(wish) ?? Named(places) ?? drawn;

        static string? Named(string text)
        {
            var words = text.ToLowerInvariant().Split(new[] { ' ', ',', '.', '-', ';', ':', '\'' }, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            bool Any(params string[] any) => any.Any(words.Contains);
            if (Any("summer", "midsummer", "verano")) return "summer";      // before winter: "summer pastures" have a winter village below them
            if (Any("winter", "midwinter", "frozen", "ice", "snow", "invierno", "nieve", "helado", "hielo")) return "winter";
            if (Any("autumn", "harvest", "otoño", "cosecha", "vendimia")) return "autumn";
            if (Any("springtime", "primavera", "thaw", "deshielo")) return "spring";   // "spring" alone may be water
            return null;
        }
    }
    public List<OraclePick> PartyHooks { get; set; } = new();
    /// <summary>Culture ids (see <see cref="OracleTables.FindCulture"/>).</summary>
    public List<string> Cultures { get; set; } = new();
    public string BanListVersion { get; set; } = "";
    /// <summary>
    /// Library cards, without their sources. Set only by the <c>BuildOnStories</c> experiment.
    /// </summary>
    public StoryCard? Story { get; set; }
    public StoryCard? SecretStory { get; set; }

    /// <summary>
    /// Stable keys and texts of every drawn element: "tone:&lt;id&gt;", "theme", "antagonist.archetype",
    /// "antagonist.motive", "antagonist.method", "antagonist.scale", "twist", "faction_conflict", "macguffin",
    /// "opening", "constraint:&lt;id&gt;", "spark:&lt;n&gt;", "graph_shape", "location:&lt;n&gt;", "party_hook:&lt;id&gt;",
    /// "culture:&lt;id&gt;".
    /// </summary>
    public IReadOnlyList<(string Key, string Text)> Elements()
    {
        var list = new List<(string, string)>();
        foreach (var t in Tones) list.Add(($"tone:{t.Id}", t.Text));
        if (Form is not null) list.Add(("form", Form.Text));
        list.Add(("theme", Theme.Text));
        list.Add(("antagonist.archetype", Antagonist.Archetype.Text));
        list.Add(("antagonist.motive", Antagonist.Motive.Text));
        list.Add(("antagonist.method", Antagonist.Method.Text));
        list.Add(("antagonist.scale", Antagonist.Scale.Text));
        list.Add(("twist", Twist.Text));
        list.Add(("faction_conflict", FactionConflict.Text));
        list.Add(("macguffin", $"{Macguffin.Kind.Text} — {Macguffin.Property.Text}"));
        list.Add(("opening", OpeningSituation.Text));
        foreach (var c in Constraints) list.Add(($"constraint:{c.Id}", c.Text));
        for (int i = 0; i < SparkWords.Count; i++) list.Add(($"spark:{i}", SparkWords[i].ToString()));
        list.Add(("graph_shape", GraphShape.Text));
        for (int i = 0; i < LocationSet.Entries.Count; i++)
        {
            var e = LocationSet.Entries[i];
            list.Add(($"location:{i}", $"{e.Kind} ({e.Flavour}) [{e.Role}]"));
        }
        foreach (var h in PartyHooks) list.Add(($"party_hook:{h.Id}", h.Text));
        foreach (var c in Cultures) list.Add(($"culture:{c}", c));
        if (Story is not null && SecretStory is not null)
        {
            list.Add(("story.conflict", Story.Skeleton.Dilemma));
            list.Add(("story.secret", SecretStory.Skeleton.HiddenTruth));
        }
        return list;
    }

    /// <summary>Every "table/rowId" this hand consumed, for <see cref="OracleHistory"/>.</summary>
    public IReadOnlyList<string> RowKeys()
    {
        var keys = new List<string>();
        void Add(OraclePick p) { if (p.Id.Length > 0) keys.Add($"{p.Table}/{p.Id}"); }
        foreach (var t in Tones) Add(t);
        Add(Theme);
        Add(Antagonist.Archetype); Add(Antagonist.Motive); Add(Antagonist.Method); Add(Antagonist.Scale);
        Add(Twist); Add(FactionConflict); Add(Macguffin.Kind); Add(Macguffin.Property); Add(OpeningSituation);
        foreach (var c in Constraints) Add(c);
        Add(GraphShape);
        if (Form is not null) keys.Add($"{OracleTableNames.Forms}/{Form.Id}");
        if (LocationSet.Id.Length > 0) keys.Add($"{OracleTableNames.LocationSets}/{LocationSet.Id}");
        foreach (var h in PartyHooks) Add(h);
        foreach (var c in Cultures) keys.Add($"{OracleTableNames.Cultures}/{c}");
        foreach (var card in new[] { Story, SecretStory }) if (card is not null) keys.Add($"{StoryLibrary.Table}/{card.Id}");
        return keys;
    }

    /// <summary>Compact block for the campaign-generator prompt. Every line starts with its coverage key.</summary>
    public string RenderForPrompt()
    {
        var sb = new StringBuilder();
        sb.Append("ORACLE HAND ").Append(Id).Append(" — drawn by the engine; use EVERY element, reconcile them, do not swap any out.\n");
        if (Form is not null)
            sb.Append("form: ").Append(Form.Name).Append(" — ").Append(Form.Text).Append(". THIS IS WHAT KIND OF GAME IT IS and it comes before every other element: what the player does from the first scene to the last. ")
              .Append("Everything below is what this ").Append(Form.Name.ToLowerInvariant()).Append(" is made of. It needs: ").Append(Form.Needs).Append('\n');
        sb.Append("tone: ").Append(string.Join(" + ", Tones.Select(t => t.Text))).Append('\n');
        sb.Append("theme: ").Append(Theme.Text).Append('\n');
        sb.Append("antagonist.archetype: ").Append(Antagonist.Archetype.Text).Append('\n');
        sb.Append("antagonist.motive: ").Append(Antagonist.Motive.Text).Append('\n');
        sb.Append("antagonist.method: ").Append(Antagonist.Method.Text).Append('\n');
        sb.Append("antagonist.scale: ").Append(Antagonist.Scale.Text).Append('\n');
        sb.Append("twist: ").Append(Twist.Text).Append('\n');
        sb.Append("faction_conflict: ").Append(FactionConflict.Text).Append('\n');
        sb.Append("macguffin: ").Append(Macguffin.Kind.Text).Append(" — ").Append(Macguffin.Property.Text).Append('\n');
        sb.Append("opening: ").Append(OpeningSituation.Text).Append('\n');
        foreach (var c in Constraints) sb.Append("constraint:").Append(c.Id).Append(": ").Append(c.Text).Append('\n');
        for (int i = 0; i < SparkWords.Count; i++) sb.Append("spark:").Append(i).Append(": ").Append(SparkWords[i]).Append('\n');
        sb.Append("graph_shape: ").Append(GraphShape.Id).Append(" — ").Append(GraphShape.Text).Append('\n');
        sb.Append("location set \"").Append(LocationSet.Text).Append("\" (build exactly these places; kind is fixed, flavour is yours to deepen; take one of the drawn themes for the place and describe it so, unless its flavour contradicts both):\n");
        for (int i = 0; i < LocationSet.Entries.Count; i++)
        {
            var e = LocationSet.Entries[i];
            sb.Append("location:").Append(i).Append(": kind=").Append(e.Kind).Append(" flavour=\"").Append(e.Flavour).Append("\" role=").Append(e.Role);
            if (e.Looks.Count > 0) sb.Append(" theme=").Append(string.Join(" or ", e.Looks));
            sb.Append('\n');
        }
        if (Season.Length > 0)
            sb.Append("season: ").Append(Season).Append(" (it is ").Append(Season).Append(" in every place: weather, work, food, clothes and roads follow it")
              .Append(Season == "winter" ? "" : "; no snow or ice outdoors, only underground").Append(")\n");
        foreach (var h in PartyHooks) sb.Append("party_hook:").Append(h.Id).Append(": ").Append(h.Text).Append('\n');
        sb.Append("cultures: ").Append(string.Join(", ", Cultures)).Append(" (names are minted by the engine; never type a proper noun)\n");
        if (Story is null || SecretStory is null) return sb.ToString();
        sb.Append("Two proven mechanisms, from two different stories. Take only how they work and restate both in this hand's own place, trade and object; keep none of their situations, props, letters, claims or turns of phrase. Somebody who knows either original must not recognise it.\n");
        sb.Append("story.conflict: ").Append(Story.ConflictForForge()).Append('\n');
        sb.Append("story.secret: ").Append(SecretStory.SecretForForge()).Append('\n');
        return sb.ToString();
    }
}

public sealed class OracleHistoryEntry
{
    public string HandId { get; set; } = "";
    /// <summary>"table/rowId" strings.</summary>
    public List<string> Rows { get; set; } = new();
}

/// <summary>
/// What recent campaigns on this machine drew. Small and serialisable; the host persists it outside any one
/// campaign save. Rows used in the last <see cref="Window"/> campaigns are down-weighted, the most recent most.
/// </summary>
public sealed class OracleHistory
{
    public const int Cap = 24;

    /// <summary>Newest last.</summary>
    public List<OracleHistoryEntry> Campaigns { get; set; } = new();
    public int Window { get; set; } = 6;

    public void Record(OracleHand hand)
    {
        Campaigns.Add(new OracleHistoryEntry { HandId = hand.Id, Rows = hand.RowKeys().ToList() });
        if (Campaigns.Count > Cap) Campaigns.RemoveRange(0, Campaigns.Count - Cap);
    }

    /// <summary>The newest campaigns whose opening situation a new hand may not draw again.</summary>
    public int OpeningExclusion { get; set; } = 4;
    /// <summary>The same for the kind of game.</summary>
    public int FormExclusion { get; set; } = 6;

    /// <summary>
    /// True for a row a new hand must not draw while other rows remain: the opening situation of one of the last
    /// <see cref="OpeningExclusion"/> campaigns. Two adventures in a row never start from the same situation.
    /// </summary>
    public bool Excludes(string table, string rowId)
    {
        int last = table == OracleTableNames.OpeningSituations ? OpeningExclusion : table == OracleTableNames.Forms ? FormExclusion : 0;
        string key = $"{table}/{rowId}";
        for (int age = 0; age < Math.Min(last, Campaigns.Count); age++)
            if (Campaigns[Campaigns.Count - 1 - age].Rows.Contains(key)) return true;
        return false;
    }

    /// <summary>Multiplier in (0, 1] for a row: 1 when unused in the window, about 0.05 when used last campaign.</summary>
    public double WeightFactor(string table, string rowId)
    {
        if (Window <= 0 || Campaigns.Count == 0) return 1.0;
        string key = $"{table}/{rowId}";
        double factor = 1.0;
        int considered = Math.Min(Window, Campaigns.Count);
        for (int age = 0; age < considered; age++)
        {
            var entry = Campaigns[Campaigns.Count - 1 - age];
            if (!entry.Rows.Contains(key)) continue;
            double f = 0.05 + 0.75 * age / Window;
            if (f < factor) factor = f;
        }
        return factor;
    }
}

/// <summary>
/// Keeps <see cref="OracleHistory"/> in a small JSON file outside any campaign save, so a new adventure is drawn
/// against what this machine's recent adventures already used. A missing or unreadable file is an empty history.
/// </summary>
public static class OracleHistoryStore
{
    public static OracleHistory Load(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new OracleHistory();
        try { return System.Text.Json.JsonSerializer.Deserialize<OracleHistory>(File.ReadAllText(path), Dm.Core.Common.Json.Options) ?? new OracleHistory(); }
        catch (Exception e) when (e is System.Text.Json.JsonException or IOException or UnauthorizedAccessException) { return new OracleHistory(); }
    }

    /// <summary>Records the hand and writes the file. Never throws: history is a help, not a dependency.</summary>
    public static void Record(string? path, OracleHistory history, OracleHand hand)
    {
        history.Record(hand);
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(history, Dm.Core.Common.Json.Indented));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
