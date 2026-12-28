using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dm.Core.Common;

namespace Dm.Core.Knowledge;

public sealed class KnowledgeLoadException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>One section of the sectioned SRD (<c>knowledge/srd/sections/*.md</c>).</summary>
public sealed record SrdSection(string Id, string Title, IReadOnlyList<string> HeadingPath, int PdfPageStart, int PdfPageEnd,
    string? Parent, IReadOnlyList<string> Children, string Text);

/// <summary>A ranked card: <c>Named</c> when the query contains the card's whole title or a multi-word alias.</summary>
internal readonly record struct CardHit(string Id, double Score, bool Named, bool HeadMatch);

public sealed record SectionHit(string Id, string Title, IReadOnlyList<string> HeadingPath, int PdfPageStart, double Score);

/// <summary>Cards for one intent: <c>Always</c> are sent whenever the intent is named; <c>Also</c> are ranked against the text.</summary>
public sealed record IntentRoute(IReadOnlyList<string> Always, IReadOnlyList<string> Also);

public sealed record RoutingTable(
    IReadOnlyDictionary<string, IntentRoute> Intents,
    IReadOnlyDictionary<string, IReadOnlyList<string>> SceneTags,
    string MissFallback,
    IReadOnlyList<string> MissFallbackAlso);

/// <summary>
/// The rules knowledge base, loaded from the <c>knowledge/</c> directory: built rule cards with the override layer
/// applied, the routing table, the closed intent list and the sectioned SRD. Read-only after loading and safe to share.
/// Loading reads files only; nothing here calls a model.
/// </summary>
public sealed class RuleLibrary
{
    private readonly string _dir;
    private readonly Dictionary<string, RuleCard> _cards;
    private readonly Dictionary<string, SectionEntry> _sections;
    private readonly List<SectionEntry> _sectionOrder;
    private readonly Lazy<Bm25Index> _sectionIndex;
    private readonly Dictionary<string, HashSet<string>> _headTerms;
    private readonly Dictionary<string, List<string[]>> _namePhrases = new(StringComparer.Ordinal);

    private sealed class SectionEntry
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public List<string> HeadingPath { get; set; } = [];
        public string File { get; set; } = "";
        public int PdfPageStart { get; set; }
        public int PdfPageEnd { get; set; }
        public string? Parent { get; set; }
        public List<string> Children { get; set; } = [];
    }

    private sealed class IndexFile
    {
        public string Sha256 { get; set; } = "";
        public List<SectionEntry> Sections { get; set; } = [];
    }

    private sealed class CardsFile
    {
        public string SourceSha256 { get; set; } = "";
        public string CardsSha256 { get; set; } = "";
        public List<RuleCard> Cards { get; set; } = [];
    }

    private sealed class RulingsFile
    {
        public List<Ruling> Rulings { get; set; } = [];
    }

    private sealed class VocabEntry
    {
        public string Id { get; set; } = "";
    }

    private sealed class IntentsFile
    {
        public List<VocabEntry> Intents { get; set; } = [];
        public List<VocabEntry> SceneTags { get; set; } = [];
    }

    private sealed class RouteDto
    {
        public List<string> Always { get; set; } = [];
        public List<string> Also { get; set; } = [];
    }

    private sealed class RoutingFile
    {
        public string MissFallback { get; set; } = "";
        public List<string> MissFallbackAlso { get; set; } = [];
        public Dictionary<string, RouteDto> Intents { get; set; } = [];
        public Dictionary<string, List<string>> SceneTags { get; set; } = [];
    }

    private sealed class TermsFile
    {
        public Dictionary<string, string[]> Prefix { get; set; } = [];
        public Dictionary<string, string[]> Exact { get; set; } = [];
    }

    private RuleLibrary(string dir, Dictionary<string, RuleCard> cards, RulingMergeResult merge, RoutingTable routing,
        IReadOnlySet<string> intents, IReadOnlySet<string> sceneTags, QueryTermMap terms, IndexFile index, string cardsSha, string sourceSha)
    {
        _dir = dir;
        _cards = cards;
        Rulings = merge;
        Routing = routing;
        Intents = intents;
        SceneTags = sceneTags;
        QueryTerms = terms;
        CardsSha256 = cardsSha;
        SourceSha256 = sourceSha;
        _sectionOrder = index.Sections;
        _sections = index.Sections.ToDictionary(s => s.Id, StringComparer.Ordinal);

        CardIndex = new Bm25Index();
        _headTerms = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var c in _cards.Values.OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            CardIndex.Add(c.Id, KnowledgeText.Tokens(c.SearchText()));
            _headTerms[c.Id] = KnowledgeText.Tokens(c.HeadText()).ToHashSet(StringComparer.Ordinal);
            // The title always counts as a name; an alias only when two or more terms survive stop-word removal,
            // so that "knocked out" (one term, "knock") does not make every knock a naming of the card.
            var names = new List<string[]> { KnowledgeText.Tokens(c.Title).ToArray() };
            names.AddRange(c.Aliases.Select(x => KnowledgeText.Tokens(x).ToArray()).Where(x => x.Length >= 2));
            _namePhrases[c.Id] = names.Where(x => x.Length > 0).ToList();
        }
        _sectionIndex = new Lazy<Bm25Index>(BuildSectionIndex, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>Cards after the override layer, by id.</summary>
    public IReadOnlyDictionary<string, RuleCard> Cards => _cards;

    /// <summary>What every ruling did, including the ones that lost.</summary>
    public RulingMergeResult Rulings { get; }

    public RoutingTable Routing { get; }
    public IReadOnlySet<string> Intents { get; }
    public IReadOnlySet<string> SceneTags { get; }
    public QueryTermMap QueryTerms { get; }
    public int SectionCount => _sectionOrder.Count;

    /// <summary>Hash of the card sources the build was made from (see <see cref="CardSourcesMatchBuild"/>).</summary>
    public string CardsSha256 { get; }

    /// <summary>SHA-256 of the pinned SRD PDF the cards and sections were verified against.</summary>
    public string SourceSha256 { get; }

    internal Bm25Index CardIndex { get; }


    /// <summary>
    /// Loads the knowledge base from the repository's <c>knowledge/</c> directory.
    /// <paramref name="extraRulings"/> are added to the rulings on disk; a campaign passes its house rulings here.
    /// </summary>
    public static RuleLibrary Load(string knowledgeDir, IEnumerable<Ruling>? extraRulings = null)
    {
        var rules = Path.Combine(knowledgeDir, "rules");
        var cardsFile = Read<CardsFile>(Path.Combine(rules, "build", "cards.json"));
        var intentsFile = Read<IntentsFile>(Path.Combine(rules, "intents.json"));
        var routingFile = Read<RoutingFile>(Path.Combine(rules, "routing.json"));
        var index = Read<IndexFile>(Path.Combine(knowledgeDir, "srd", "index.json"));
        if (cardsFile.Cards.Count == 0) throw new KnowledgeLoadException("rules/build/cards.json holds no cards; run tools/knowledge/build_cards.py.");

        var baseCards = new Dictionary<string, RuleCard>(StringComparer.Ordinal);
        foreach (var c in cardsFile.Cards)
            if (!baseCards.TryAdd(c.Id, c)) throw new KnowledgeLoadException($"Duplicate card id {c.Id} in cards.json.");

        var rulings = new List<Ruling>();
        var rulingsDir = Path.Combine(rules, "rulings");
        if (Directory.Exists(rulingsDir))
        {
            foreach (var path in Directory.GetFiles(rulingsDir, "*.json").OrderBy(p => p, StringComparer.Ordinal))
                rulings.AddRange(Read<RulingsFile>(path).Rulings.Select(r => r with { File = Path.GetFileName(path) }));
        }
        if (extraRulings is not null) rulings.AddRange(extraRulings);
        var merge = RulingMerger.Merge(baseCards, rulings);
        var cards = new Dictionary<string, RuleCard>(merge.Cards, StringComparer.Ordinal);

        var intents = intentsFile.Intents.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        var tags = intentsFile.SceneTags.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);

        // Routing may name only base cards (the build checks this); a card disabled by a ruling is simply skipped later.
        foreach (var id in routingFile.Intents.Values.SelectMany(r => r.Always.Concat(r.Also))
                     .Concat(routingFile.SceneTags.Values.SelectMany(v => v))
                     .Concat(routingFile.MissFallbackAlso).Append(routingFile.MissFallback))
        {
            if (!baseCards.ContainsKey(id)) throw new KnowledgeLoadException($"routing.json names unknown card '{id}'.");
        }
        foreach (var key in routingFile.Intents.Keys)
            if (!intents.Contains(key)) throw new KnowledgeLoadException($"routing.json routes intent '{key}', which is not in intents.json.");

        var routing = new RoutingTable(
            routingFile.Intents.ToDictionary(kv => kv.Key, kv => new IntentRoute(kv.Value.Always, kv.Value.Also), StringComparer.Ordinal),
            routingFile.SceneTags.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)kv.Value, StringComparer.Ordinal),
            routingFile.MissFallback,
            routingFile.MissFallbackAlso);

        var termsPath = Path.Combine(rules, "query-terms.es.json");
        var terms = QueryTermMap.Empty;
        if (File.Exists(termsPath))
        {
            var t = Read<TermsFile>(termsPath);
            terms = new QueryTermMap(t.Prefix, t.Exact);
        }

        return new RuleLibrary(knowledgeDir, cards, merge, routing, intents, tags, terms, index, cardsFile.CardsSha256, cardsFile.SourceSha256);
    }

    private static T Read<T>(string path)
    {
        if (!File.Exists(path)) throw new KnowledgeLoadException($"Knowledge file not found: {path}");
        try
        {
            return Json.Deserialize<T>(File.ReadAllText(path));
        }
        catch (Exception e) when (e is JsonException or FormatException or NotSupportedException)
        {
            throw new KnowledgeLoadException($"Cannot read {path}: {e.Message}", e);
        }
    }

    public RuleCard? GetCard(string id) => _cards.GetValueOrDefault(id);

    /// <summary>Text search over the rule cards. Returns the best <paramref name="k"/> cards.</summary>
    public IReadOnlyList<Bm25Hit> SearchCards(string text, int k) =>
        RankCards(Analyze(text)).Take(k).Select(h => new Bm25Hit(h.Id, h.Score)).ToList();

    internal QueryAnalysis Analyze(string? text) => QueryTerms.Analyze(text, CardIndex.ContainsTerm);

    /// <summary>How much a query term found in a card's title, aliases or intents adds, as a multiple of the term's IDF.</summary>
    public const double HeadWeight = 1.0;

    /// <summary>
    /// Added when the query contains, as a phrase, the card's title or one of its multi-word aliases
    /// ("bonus action", "temporary hit points"): the query names the card, however common the words are.
    /// </summary>
    public const double NamedBonus = 4.0;

    /// <summary>
    /// BM25 over the card text plus a bonus for query terms that name the card (title, aliases, intents). Term frequency
    /// saturates in BM25, so repeating the title in the indexed text is not enough to make "cover" find the Cover card.
    /// </summary>
    internal List<CardHit> RankCards(QueryAnalysis query)
    {
        var distinct = query.Tokens;
        return CardIndex.Search(distinct, _cards.Count)
            .Select(h =>
            {
                var head = _headTerms[h.Id];
                var bonus = 0.0;
                foreach (var t in distinct)
                    if (head.Contains(t)) bonus += CardIndex.Idf(t);
                var named = _namePhrases[h.Id].Any(query.ContainsPhrase);
                return new CardHit(h.Id, h.Score + HeadWeight * bonus + (named ? NamedBonus : 0.0), named, bonus > 0);
            })
            .OrderByDescending(h => h.Score).ThenBy(h => h.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Search tokens for a player or DM text, with Spanish terms mapped to the cards' English vocabulary.</summary>
    public List<string> QueryTokens(string? text) => QueryTerms.QueryTokens(text, CardIndex.ContainsTerm);

    /// <summary>The full text of one SRD section, or null when the id is unknown.</summary>
    public SrdSection? LookupSection(string id)
    {
        if (!_sections.TryGetValue(id, out var e)) return null;
        return new SrdSection(e.Id, e.Title, e.HeadingPath, e.PdfPageStart, e.PdfPageEnd, e.Parent, e.Children, ReadSectionBody(e));
    }

    /// <summary>BM25 search over all SRD sections (spells, monsters, items and everything else that has no card).</summary>
    public IReadOnlyList<SectionHit> Search(string text, int k)
    {
        var hits = _sectionIndex.Value.Search(QueryTerms.QueryTokens(text, _sectionIndex.Value.ContainsTerm), k);
        return hits.Select(h =>
        {
            var e = _sections[h.Id];
            return new SectionHit(e.Id, e.Title, e.HeadingPath, e.PdfPageStart, h.Score);
        }).ToList();
    }

    private Bm25Index BuildSectionIndex()
    {
        var index = new Bm25Index();
        foreach (var e in _sectionOrder)
        {
            var title = e.Title + " ";
            index.Add(e.Id, KnowledgeText.Tokens(title + title + title + ReadSectionBody(e)));
        }
        return index;
    }

    private string ReadSectionBody(SectionEntry e)
    {
        var path = Path.Combine(_dir, "srd", e.File.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) throw new KnowledgeLoadException($"SRD section file missing: {path}");
        var text = File.ReadAllText(path).Replace("\r\n", "\n");
        if (text.StartsWith("---\n", StringComparison.Ordinal))
        {
            var end = text.IndexOf("\n---\n", 4, StringComparison.Ordinal);
            if (end >= 0) text = text[(end + 5)..];
        }
        return text.Trim();
    }

    /// <summary>
    /// True when <c>rules/build/cards.json</c> was built from the card files now on disk. False means someone edited a
    /// card without running <c>tools/knowledge/build_cards.py</c>.
    /// </summary>
    public bool CardSourcesMatchBuild()
    {
        var dir = Path.Combine(_dir, "rules", "cards");
        if (!Directory.Exists(dir)) return false;
        using var outer = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var path in Directory.GetFiles(dir, "*.md").OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            outer.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(path)));
            var bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(File.ReadAllBytes(path)).Replace("\r\n", "\n"));
            outer.AppendData(SHA256.HashData(bytes));
        }
        return Convert.ToHexString(outer.GetHashAndReset()).Equals(CardsSha256, StringComparison.OrdinalIgnoreCase);
    }
}
