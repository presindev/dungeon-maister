using System.Text;
using System.Text.RegularExpressions;
using Dm.Core.Common;

namespace Dm.Core.Story.Names;

/// <summary>
/// One culture's name material. <see cref="Lists"/> are original morpheme and word lists (lower-case);
/// <see cref="Patterns"/> join them: <c>{list}</c> picks from a list, <c>{@pattern}</c> expands another pattern.
/// A pattern key may be specialised by hint as "key.hint" (for example "place.ruin", "faction.guild").
/// </summary>
public sealed class CultureNamePack
{
    public string Culture { get; set; } = "";
    public string? Notes { get; set; }
    /// <summary>Words left lower-case inside a name ("of", "the", "yn").</summary>
    public List<string> LowerWords { get; set; } = new();
    public Dictionary<string, List<string>> Lists { get; set; } = new();
    public Dictionary<string, List<string>> Patterns { get; set; } = new();
}

public sealed class NameDataException : Exception
{
    public IReadOnlyList<string> Problems { get; }
    public NameDataException(IReadOnlyList<string> problems)
        : base("Name data is invalid:\n- " + string.Join("\n- ", problems)) => Problems = problems;
}

/// <summary>All culture name packs plus the ban-list, loaded from <c>worldpack/names</c>.</summary>
public sealed class NamePack
{
    public static readonly IReadOnlyList<string> RequiredPatterns = new[]
        { "given_f", "given_m", "family", "place", "tavern", "shop", "faction" };

    private static readonly Regex Slot = new(@"\{(@?)([a-z0-9_]+)\}", RegexOptions.Compiled);

    private readonly Dictionary<string, CultureNamePack> _packs = new(StringComparer.Ordinal);
    private readonly List<string> _ids = new();

    public BanList BanList { get; private set; } = BanList.Empty;
    /// <summary>Sorted, so "the first culture" is stable.</summary>
    public IReadOnlyList<string> CultureIds => _ids;

    public CultureNamePack Culture(string id) => _packs[id];
    public bool HasCulture(string id) => _packs.ContainsKey(id);

    public NamePack(IEnumerable<CultureNamePack> packs, BanList banList)
    {
        BanList = banList;
        var problems = new List<string>();
        foreach (var p in packs)
        {
            if (string.IsNullOrWhiteSpace(p.Culture)) { problems.Add("a name pack has no culture id"); continue; }
            if (!_packs.TryAdd(p.Culture, p)) { problems.Add($"duplicate name pack for culture '{p.Culture}'"); continue; }
            problems.AddRange(ValidatePack(p));
        }
        if (_packs.Count == 0) problems.Add("no culture name packs found");
        if (problems.Count > 0) throw new NameDataException(problems);
        _ids.AddRange(_packs.Keys.OrderBy(k => k, StringComparer.Ordinal));
    }

    /// <summary>Reads <c>banlist.json</c> and every other <c>*.json</c> in the directory as a culture pack; validates all of it.</summary>
    public static NamePack LoadFromDirectory(string dir)
    {
        if (!Directory.Exists(dir)) throw new NameDataException(new[] { $"Names directory not found: {dir}" });
        string banPath = Path.Combine(dir, "banlist.json");
        if (!File.Exists(banPath)) throw new NameDataException(new[] { "banlist.json is missing" });
        var problems = new List<string>();
        BanList ban = BanList.Empty;
        try { ban = BanList.Load(banPath); }
        catch (Exception e) when (e is System.Text.Json.JsonException or FormatException) { problems.Add($"banlist.json: {e.Message}"); }
        var packs = new List<CultureNamePack>();
        foreach (string file in Directory.GetFiles(dir, "*.json").OrderBy(f => f, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            if (name == "banlist") continue;
            try
            {
                var pack = Json.Deserialize<CultureNamePack>(File.ReadAllText(file));
                if (pack.Culture != name) problems.Add($"{name}.json: culture id '{pack.Culture}' does not match the file name");
                packs.Add(pack);
            }
            catch (System.Text.Json.JsonException e) { problems.Add($"{name}.json: {e.Message}"); }
        }
        if (problems.Count > 0) throw new NameDataException(problems);
        return new NamePack(packs, ban);
    }

    private static IEnumerable<string> ValidatePack(CultureNamePack p)
    {
        foreach (string key in RequiredPatterns)
            if (!p.Patterns.TryGetValue(key, out var list) || list.Count == 0)
                yield return $"{p.Culture}: required pattern '{key}' is missing or empty";
        foreach (var (name, list) in p.Lists)
        {
            if (list.Count == 0) yield return $"{p.Culture}: list '{name}' is empty";
            if (list.Any(string.IsNullOrWhiteSpace)) yield return $"{p.Culture}: list '{name}' has an empty item";
            var dup = list.GroupBy(x => x).FirstOrDefault(g => g.Count() > 1);
            if (dup is not null) yield return $"{p.Culture}: list '{name}' repeats '{dup.Key}'";
        }
        foreach (var (key, patterns) in p.Patterns)
            foreach (string pattern in patterns)
            {
                if (string.IsNullOrWhiteSpace(pattern)) { yield return $"{p.Culture}: pattern '{key}' has an empty entry"; continue; }
                foreach (Match m in Slot.Matches(pattern))
                {
                    string slot = m.Groups[2].Value;
                    if (m.Groups[1].Value == "@")
                    {
                        if (!p.Patterns.ContainsKey(slot)) yield return $"{p.Culture}: pattern '{key}' refers to unknown pattern '@{slot}'";
                        else if (slot == key) yield return $"{p.Culture}: pattern '{key}' refers to itself";
                    }
                    else if (!p.Lists.ContainsKey(slot)) yield return $"{p.Culture}: pattern '{key}' refers to unknown list '{slot}'";
                }
                string rest = Slot.Replace(pattern, "");
                if (rest.Contains('{') || rest.Contains('}')) yield return $"{p.Culture}: pattern '{key}' has a malformed slot in \"{pattern}\"";
            }
    }

    internal string Expand(CultureNamePack pack, string patternKey, string? hint, Rng rng, int depth = 0)
    {
        if (depth > 4) return "";
        List<string>? patterns = null;
        if (!string.IsNullOrEmpty(hint)) pack.Patterns.TryGetValue($"{patternKey}.{hint}", out patterns);
        patterns ??= pack.Patterns[patternKey];
        string pattern = rng.Pick(patterns);
        return Slot.Replace(pattern, m => m.Groups[1].Value == "@"
            ? ExpandPronounceable(pack, m.Groups[2].Value, rng, depth + 1)
            : rng.Pick(pack.Lists[m.Groups[2].Value]));
    }

    /// <summary>A nested name (a family inside a shop name, a place inside a faction name) must read aloud too.</summary>
    private string ExpandPronounceable(CultureNamePack pack, string patternKey, Rng rng, int depth)
    {
        string text = "";
        for (int i = 0; i < 24; i++)
        {
            text = Expand(pack, patternKey, null, rng, depth);
            if (NameText.IsPronounceable(text)) break;
        }
        return text;
    }
}

/// <summary>
/// Mints names. Deterministic for a given rng state and registry; never returns a banned or already-used name.
/// The DM never types a proper noun: it asks for a kind and a culture and gets the name back.
/// </summary>
public sealed class NameGenerator
{
    private const int TriesPerStage = 200;
    private readonly NamePack _pack;

    public NameGenerator(NamePack pack) => _pack = pack;

    public NamePack Pack => _pack;

    /// <summary>The culture a request resolves to: itself when known, otherwise the first culture id in sorted order.</summary>
    public string ResolveCulture(string? culture) =>
        culture is not null && _pack.HasCulture(culture) ? culture : _pack.CultureIds[0];

    public MintedName Mint(NameRequest request, Rng rng, NameRegistry registry)
    {
        string cultureId = ResolveCulture(request.Culture);
        var pack = _pack.Culture(cultureId);
        MintedName? last = null;
        for (int attempt = 0; attempt < TriesPerStage * 2; attempt++)
        {
            bool allowGivenReuse = attempt >= TriesPerStage;
            var candidate = Candidate(request, pack, rng);
            if (candidate is null) continue;
            last = candidate;
            if (registry.IsUsed(candidate.Full)) continue;
            if (request.Kind == NameKind.Person && !allowGivenReuse && registry.IsGivenUsed(candidate.Short)) continue;
            return Commit(candidate, registry);
        }
        // The culture's space is exhausted for this world: keep the last sound candidate and number it.
        last ??= new MintedName { Full = Capitalise(cultureId, pack), Short = Capitalise(cultureId, pack), Culture = cultureId, Kind = request.Kind };
        for (int n = 2; ; n++)
        {
            string full = $"{last.Full} {Roman(n)}";
            if (registry.IsUsed(full)) continue;
            last.Full = full;
            if (request.Kind != NameKind.Person) last.Short = StripArticle(full);
            return Commit(last, registry);
        }
    }

    private static MintedName Commit(MintedName name, NameRegistry registry)
    {
        registry.Reserve(name.Full);
        if (name.Kind == NameKind.Person) registry.ReserveGiven(name.Short);
        return name;
    }

    /// <summary>One candidate, or null when it fails the pronounceability rule or the ban-list.</summary>
    private MintedName? Candidate(NameRequest request, CultureNamePack pack, Rng rng)
    {
        string full, shortName;
        switch (request.Kind)
        {
            case NameKind.Person:
            {
                string gender = request.Gender is "f" or "m" ? request.Gender : (rng.Next(2) == 0 ? "f" : "m");
                string given = Capitalise(_pack.Expand(pack, "given_" + gender, null, rng), pack);
                string family = Capitalise(_pack.Expand(pack, "family", null, rng), pack, firstWordAlways: false);
                if (!NameText.IsPronounceable(given) || !NameText.IsPronounceable(family)) return null;
                if (NameText.Fold(family).Split(' ').Contains(NameText.Fold(given))) return null;
                full = given + " " + family;
                shortName = given;
                break;
            }
            case NameKind.Place:
                full = Capitalise(_pack.Expand(pack, "place", request.Hint, rng), pack);
                if (!NameText.IsPronounceable(full)) return null;
                shortName = StripArticle(full);
                break;
            default:
            {
                string key = request.Kind switch { NameKind.Tavern => "tavern", NameKind.Shop => "shop", _ => "faction" };
                full = Capitalise(_pack.Expand(pack, key, request.Hint, rng), pack);
                shortName = StripArticle(full);
                break;
            }
        }
        if (full.Length < 3 || full.Length > 40) return null;
        if (HasRepeatedWord(full) || HasTripleLetter(full)) return null;
        if (_pack.BanList.FindViolations(full).Count > 0) return null;
        return new MintedName { Full = full, Short = shortName, Culture = pack.Culture, Kind = request.Kind };
    }

    private static bool HasRepeatedWord(string name)
    {
        var words = NameText.Fold(name).Split(new[] { ' ', '-', '\'' }, StringSplitOptions.RemoveEmptyEntries);
        var seen = new HashSet<string>();
        foreach (string w in words)
            if (w.Length > 3 && !seen.Add(w)) return true;
        return false;
    }

    private static bool HasTripleLetter(string name)
    {
        string f = NameText.Fold(name);
        for (int i = 2; i < f.Length; i++)
            if (char.IsLetter(f[i]) && f[i] == f[i - 1] && f[i] == f[i - 2]) return true;
        return false;
    }

    private static string StripArticle(string name) =>
        name.StartsWith("The ", StringComparison.Ordinal) && name.Length > 4 ? name[4..] : name;

    /// <summary>Title-cases each word (and each part after a hyphen), leaving the pack's lower-words alone except at the start.</summary>
    internal static string Capitalise(string raw, CultureNamePack pack, bool firstWordAlways = true)
    {
        var sb = new StringBuilder(raw.Length);
        var words = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int w = 0; w < words.Length; w++)
        {
            if (w > 0) sb.Append(' ');
            string word = words[w];
            if ((w > 0 || !firstWordAlways) && pack.LowerWords.Contains(word)) { sb.Append(word); continue; }
            bool upperNext = true;
            foreach (char c in word)
            {
                sb.Append(upperNext ? char.ToUpperInvariant(c) : c);
                upperNext = c == '-';
            }
        }
        return sb.ToString();
    }

    private static string Roman(int n)
    {
        (int, string)[] map = { (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I") };
        var sb = new StringBuilder();
        foreach (var (value, text) in map)
            while (n >= value) { sb.Append(text); n -= value; }
        return sb.ToString();
    }
}
