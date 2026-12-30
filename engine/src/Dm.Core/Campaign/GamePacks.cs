using Dm.Core.Director;
using Dm.Core.Knowledge;
using Dm.Core.Rules.Data;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;
using Dm.Core.World;

namespace Dm.Core.Campaign;

/// <summary>
/// Every static data pack the game needs, loaded once per process from the repository (or install) root:
/// rulepack, world catalog, oracle tables, name packs, fact predicates, rule cards, the DM policy pack, the DM
/// charter and the task contracts. Immutable in play; shared by every session.
/// </summary>
public sealed class GamePacks
{
    public required string Root { get; init; }
    public required Rulepack Rules { get; init; }
    public required WorldCatalog Catalog { get; init; }
    public required OracleTables Tables { get; init; }
    public StoryLibrary Stories { get; init; } = new();
    public required NamePack Names { get; init; }
    public required NameGenerator NameGenerator { get; init; }
    public required PredicateCatalog Predicates { get; init; }
    /// <summary>Rule cards for the DM. Null when the knowledge directory is missing (the DM then rules by policy alone).</summary>
    public RuleLibrary? Knowledge { get; init; }
    public required DmPolicy Policy { get; init; }
    /// <summary>dm/charter/dm-core.md.</summary>
    public required string Charter { get; init; }
    /// <summary>dm/charter/vocabulary.md: the effect and proposal vocabulary, part of the stable prompt prefix.</summary>
    public string Vocabulary { get; init; } = "";
    /// <summary>Task contracts by file name without extension (dm/tasks/*.md).</summary>
    public required IReadOnlyDictionary<string, string> Tasks { get; init; }
    public required DramaManager Drama { get; init; }

    public const string DemoSeed = "wow-001";
    public string DemoBiblePath => Path.Combine(Root, "docs", "showcase", "adventure-wow-001.json");
    /// <summary>Model routing file; <c>DM_MODELS</c> points at another one (for experiments, never needed to play).</summary>
    public string ModelsConfigPath => Environment.GetEnvironmentVariable("DM_MODELS") is { Length: > 0 } m ? m : Path.Combine(Root, "dm", "models.json");
    public string DefaultSavePath => Path.Combine(Root, "var", "adventures.sqlite");

    /// <summary>The packs the adventure forge needs, built from the same data.</summary>
    public ForgePacks ForgePacks()
    {
        string example = Path.Combine(Root, "dm", "examples", "sample-bible.json");
        string charter = Path.Combine(Root, "dm", "charter", "forge.md");
        return new ForgePacks
        {
            Tables = Tables, Names = Names, Catalog = Catalog, Stories = Stories,
            StatBlockCr = Rules.Monsters.ToDictionary(m => m.Key, m => MonsterDef.CrValue(m.Value.Cr)),
            ItemIds = Rules.Items.Keys.ToList(),
            CharterText = File.Exists(charter) ? File.ReadAllText(charter) : "",
            ExampleBibleJson = File.Exists(example) ? System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(example), @"^\s*//.*$", "", System.Text.RegularExpressions.RegexOptions.Multiline) : "{}",
        };
    }

    /// <summary>Spanish display names by kind and rule id (rulepack i18n/es.json). Empty when the file is missing: everything stays English.</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> SpanishNames { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, string>>();

    /// <summary>What a creature of this stat block is called when nobody has named it, in the campaign's language.</summary>
    public string MonsterName(string statBlock, string language) =>
        language == "es" && SpanishNames.TryGetValue("monsters", out var es) && es.TryGetValue(statBlock, out var name) ? name : Rules.Monster(statBlock).Name;

    private static readonly HashSet<string> FeminineHeads = new(StringComparer.Ordinal) { "serpiente", "estirge" };
    private static readonly HashSet<string> MasculineHeads = new(StringComparer.Ordinal) { "guardia", "espía", "centinela" };

    /// <summary>The same with its definite article, for the middle of a sentence: "the giant rat", "la rata gigante".</summary>
    public string MonsterNameWithArticle(string statBlock, string language)
    {
        string name = MonsterName(statBlock, language).ToLowerInvariant();
        if (language != "es" || !SpanishNames.TryGetValue("monsters", out var es) || !es.ContainsKey(statBlock)) return "the " + name;
        string head = name.Split(' ')[0];
        bool feminine = FeminineHeads.Contains(head) || (head.EndsWith('a') && !MasculineHeads.Contains(head));
        return (feminine ? "la " : "el ") + name;
    }

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> LoadNames(string path)
    {
        var kinds = new Dictionary<string, IReadOnlyDictionary<string, string>>();
        if (!File.Exists(path)) return kinds;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        foreach (var kind in doc.RootElement.EnumerateObject().Where(k => k.Value.ValueKind == System.Text.Json.JsonValueKind.Object))
            kinds[kind.Name] = kind.Value.EnumerateObject().Where(n => n.Value.ValueKind == System.Text.Json.JsonValueKind.String && n.Value.GetString() is { Length: > 0 })
                .ToDictionary(n => n.Name, n => n.Value.GetString()!);
        return kinds;
    }

    /// <summary>Capitalised game words that are not names (species, classes, skills…), so the proper-noun check does not flag them. A Spanish campaign also knows the Spanish creature names.</summary>
    public IEnumerable<string> StoryVocabulary(string language) =>
        language == "es" && SpanishNames.TryGetValue("monsters", out var es) ? StoryVocabulary().Concat(es.Values).Distinct().ToList() : StoryVocabulary();

    /// <summary>The language-neutral part of <see cref="StoryVocabulary(string)"/>.</summary>
    public IEnumerable<string> StoryVocabulary() =>
        Rules.Species.Values.Select(s => s.Name).Concat(Rules.Classes.Values.Select(c => c.Name)).Concat(Rules.Skills.Values.Select(s => s.Name))
            .Concat(Rules.Monsters.Values.Select(m => m.Name)).Concat(Rules.Spells.Values.Select(s => s.Name)).Concat(Rules.Conditions.Values.Select(c => c.Name)).Concat(new[] { "Dungeon Master", "DM", "Heroic Inspiration", "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma" })
            .Distinct().ToList();

    public string Task(string name) => Tasks.TryGetValue(name, out var t) ? t : "";

    /// <summary>The nearest ancestor of the binary (or of <paramref name="start"/>) that holds <c>worldpack/catalog.json</c>.</summary>
    public static string FindRoot(string? start = null)
    {
        string? env = Environment.GetEnvironmentVariable("DM_ROOT");
        if (!string.IsNullOrEmpty(env) && File.Exists(Path.Combine(env, "worldpack", "catalog.json"))) return env;
        var dir = new DirectoryInfo(start ?? AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "worldpack", "catalog.json"))) dir = dir.Parent;
        if (dir is not null) return dir.FullName;
        dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "worldpack", "catalog.json"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("Game data root (worldpack/catalog.json) not found. Set DM_ROOT.");
    }

    private static readonly object Gate = new();
    private static readonly Dictionary<string, GamePacks> Cache = new();

    /// <summary>Loads (and caches per root) every pack. Throws with the failing file named when something is missing or invalid.</summary>
    public static GamePacks Load(string? root = null, string? policyFile = null)
    {
        root ??= FindRoot();
        string key = root + "|" + policyFile;
        lock (Gate)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var catalog = WorldCatalog.Load(Path.Combine(root, "worldpack", "catalog.json"));
            var tables = OracleTables.LoadFromDirectory(Path.Combine(root, "worldpack", "oracle"), catalog.LocationKinds.Keys.ToList());
            var names = NamePack.LoadFromDirectory(Path.Combine(root, "worldpack", "names"));
            var rules = Rulepack.LoadFrom(Path.Combine(root, "rulepack", "srd-5.2.1"));
            RuleLibrary? knowledge = null;
            string kdir = Path.Combine(root, "knowledge");
            if (File.Exists(Path.Combine(kdir, "rules", "build", "cards.json"))) knowledge = RuleLibrary.Load(kdir);
            string policyPath = policyFile ?? Path.Combine(root, "dm", "policy", "dm-policy.research-v1.json");
            var policy = File.Exists(policyPath) ? DmPolicy.Load(policyPath) : DmPolicy.Empty();
            string charterPath = Path.Combine(root, "dm", "charter", "dm-core.md");
            var tasks = new Dictionary<string, string>();
            string taskDir = Path.Combine(root, "dm", "tasks");
            if (Directory.Exists(taskDir))
                foreach (var f in Directory.GetFiles(taskDir, "*.md").OrderBy(f => f, StringComparer.Ordinal))
                    tasks[Path.GetFileNameWithoutExtension(f)] = File.ReadAllText(f);
            var packs = new GamePacks
            {
                Root = root, Rules = rules, Catalog = catalog, Tables = tables, Stories = StoryLibrary.Load(Path.Combine(root, "worldpack", "stories", "library.json")), Names = names, NameGenerator = new NameGenerator(names),
                Predicates = PredicateCatalog.Load(Path.Combine(root, "worldpack", "oracle", "fact-predicates.json")),
                Knowledge = knowledge, Policy = policy,
                Charter = File.Exists(charterPath) ? File.ReadAllText(charterPath) : "You are the Dungeon Master.",
                Vocabulary = File.Exists(Path.Combine(root, "dm", "charter", "vocabulary.md")) ? File.ReadAllText(Path.Combine(root, "dm", "charter", "vocabulary.md")) : "",
                SpanishNames = LoadNames(Path.Combine(root, "rulepack", "srd-5.2.1", "i18n", "es.json")),
                Tasks = tasks, Drama = new DramaManager(null, tables),
            };
            Cache[key] = packs;
            return packs;
        }
    }
}
