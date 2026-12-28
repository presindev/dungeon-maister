using System.Globalization;
using System.Text;

namespace Dm.Core.Knowledge;

/// <summary>
/// Tokenising for rules search: lower-case, accents removed, stop words dropped, light English stemming.
/// Deterministic and dependency-free; no model is involved.
/// </summary>
public static class KnowledgeText
{
    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        // English
        "a", "an", "the", "and", "or", "but", "if", "of", "to", "in", "on", "at", "by", "for", "with", "from", "into", "as",
        "is", "are", "was", "were", "be", "been", "being", "am", "do", "does", "did", "done", "have", "has", "had",
        "i", "me", "my", "we", "our", "you", "your", "he", "she", "it", "its", "they", "them", "their", "his", "her",
        "this", "that", "these", "those", "there", "here", "what", "which", "who", "whom", "when", "where", "why", "how",
        "can", "could", "would", "should", "will", "shall", "may", "might", "must", "not", "no", "so", "than", "then", "too",
        "very", "just", "also", "any", "some", "such", "only", "about", "want", "try", "tri", "get", "got", "let", "one", "up", "out",
        "new", "rule", "5e", "2024", "2014", "d", "dnd", "s", "t", "re", "ve", "ll", "m",
        // Spanish
        "el", "la", "los", "las", "un", "una", "unos", "unas", "y", "o", "pero", "si", "de", "del", "al", "en", "por", "para",
        "con", "sin", "sobre", "entre", "hacia", "hasta", "desde", "que", "se", "lo", "le", "les", "mi", "mis", "su", "sus",
        "tu", "tus", "yo", "es", "son", "esta", "este", "esto", "estan", "estoy", "hay", "muy", "mas", "como", "cuando",
        "donde", "quiero", "quiere", "intento", "intentar", "voy", "vamos", "puedo", "puede", "hago", "hacer", "ya", "e", "u", "nos", "te",
    };

    /// <summary>Words that mark a text as Spanish; they switch on the Spanish term map for the whole query.</summary>
    private static readonly HashSet<string> SpanishMarkers = new(StringComparer.Ordinal)
    {
        "el", "la", "los", "las", "un", "una", "y", "de", "del", "al", "en", "por", "para", "con", "sin", "que", "se", "lo",
        "le", "mi", "su", "es", "quiero", "intento", "voy", "puedo", "hacia", "sobre", "entre", "desde", "hasta", "pero",
    };

    private static readonly Dictionary<string, string> Irregular = new(StringComparer.Ordinal)
    {
        ["hidden"] = "hid", ["hid"] = "hid", ["thrown"] = "throw", ["threw"] = "throw", ["fell"] = "fall", ["fallen"] = "fall",
        ["swam"] = "swim", ["swum"] = "swim", ["ran"] = "run", ["stolen"] = "steal", ["stole"] = "steal", ["broke"] = "break",
        ["broken"] = "break", ["shot"] = "shoot", ["took"] = "tak", ["taken"] = "tak", ["made"] = "mak", ["cast"] = "cast",
        ["dying"] = "dy", ["dies"] = "dy", ["died"] = "dy", ["die"] = "dy", ["dead"] = "dead", ["lying"] = "ly", ["lies"] = "ly", ["lie"] = "ly", ["lied"] = "ly",
        ["tying"] = "ty", ["tied"] = "ty", ["tie"] = "ty", ["ties"] = "ty", ["saw"] = "see", ["seen"] = "see", ["sees"] = "see",
        ["unseen"] = "unseen", ["feet"] = "foot", ["ft"] = "foot", ["hp"] = "hp", ["dc"] = "dc", ["ac"] = "ac", ["men"] = "man",
        ["sneaking"] = "sneak", ["snuck"] = "sneak", ["bonus"] = "bonus", ["focus"] = "focus", ["series"] = "series", ["species"] = "species",
    };

    /// <summary>Lower-cases, removes accents and splits on anything that is not a letter or digit.</summary>
    public static List<string> RawTokens(string? text)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text)) return result;
        var sb = new StringBuilder();
        foreach (var ch in text.Normalize(NormalizationForm.FormD))
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(ch);
            if (cat == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            else if (sb.Length > 0) { result.Add(sb.ToString()); sb.Clear(); }
        }
        if (sb.Length > 0) result.Add(sb.ToString());
        return result;
    }

    public static bool IsStopWord(string token) => Stop.Contains(token);

    private static readonly HashSet<string> EnglishMarkers = new(StringComparer.Ordinal)
    {
        "the", "i", "to", "of", "is", "it", "and", "my", "with", "can", "do", "does", "how", "what", "you", "on", "at",
        "this", "that", "him", "her", "his", "them", "they", "we", "try", "want", "into", "from", "when", "if", "an", "are",
    };

    /// <summary>
    /// How a text's function words lean: positive for Spanish, negative for English, zero when there are none
    /// or they balance.
    /// </summary>
    public static int SpanishLean(IEnumerable<string> rawTokens)
    {
        var lean = 0;
        foreach (var t in rawTokens)
        {
            if (SpanishMarkers.Contains(t)) lean++;
            else if (EnglishMarkers.Contains(t)) lean--;
        }
        return lean;
    }

    /// <summary>Light suffix stripping, so that hide/hides/hiding/hidden and grapple/grappled/grappling meet.</summary>
    public static string Stem(string t)
    {
        if (Irregular.TryGetValue(t, out var irr)) return irr;
        if (t.Length <= 3 || char.IsDigit(t[0])) return t;
        var s = t;
        if (s.EndsWith("ies", StringComparison.Ordinal) && s.Length > 4) s = s[..^3] + "y";
        else if (s.EndsWith("sses", StringComparison.Ordinal)) s = s[..^2];
        else if (s.EndsWith("s", StringComparison.Ordinal) && !s.EndsWith("ss", StringComparison.Ordinal)
                 && !s.EndsWith("us", StringComparison.Ordinal) && !s.EndsWith("is", StringComparison.Ordinal)) s = s[..^1];

        if (s.Length > 6 && (s.EndsWith("tion", StringComparison.Ordinal) || s.EndsWith("sion", StringComparison.Ordinal))) return s[..^3];
        var stripped = false;
        if (s.EndsWith("ing", StringComparison.Ordinal) && s.Length > 5) { s = s[..^3]; stripped = true; }
        else if (s.EndsWith("ed", StringComparison.Ordinal) && s.Length > 4 && !s.EndsWith("eed", StringComparison.Ordinal)) { s = s[..^2]; stripped = true; }
        if (stripped && s.Length > 3 && s[^1] == s[^2] && s[^1] is not ('l' or 's' or 'z')) s = s[..^1];
        if (s.Length > 3 && s.EndsWith("e", StringComparison.Ordinal)) s = s[..^1];
        return s;
    }

    /// <summary>Index tokens of a document: stop words removed, stemmed, duplicates kept (term frequency matters).</summary>
    public static List<string> Tokens(string? text)
    {
        var raw = RawTokens(text);
        var result = new List<string>(raw.Count);
        foreach (var t in raw)
            if (!Stop.Contains(t)) result.Add(Stem(t));
        return result;
    }
}

/// <summary>
/// Maps Spanish query words to the English terms the rule cards use (<c>knowledge/rules/query-terms.es.json</c>).
/// It widens a text search; it never classifies intent.
/// </summary>
public sealed class QueryTermMap
{
    public static readonly QueryTermMap Empty = new(new Dictionary<string, string[]>(), new Dictionary<string, string[]>());

    private readonly Dictionary<string, string[]> _prefix;
    private readonly Dictionary<string, string[]> _exact;
    private readonly int _minPrefix;
    private readonly int _maxPrefix;

    public QueryTermMap(IReadOnlyDictionary<string, string[]> prefix, IReadOnlyDictionary<string, string[]> exact)
    {
        // Keys are accent-folded, so "engaño" and "engano" are one entry.
        _prefix = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (k, v) in prefix) _prefix[Fold(k)] = v;
        _exact = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (k, v) in exact) _exact[Fold(k)] = v;
        _minPrefix = _prefix.Count == 0 ? 0 : _prefix.Keys.Min(k => k.Length);
        _maxPrefix = _prefix.Count == 0 ? 0 : _prefix.Keys.Max(k => k.Length);
    }

    public int Count => _prefix.Count + _exact.Count;

    private static string Fold(string s) => string.Concat(KnowledgeText.RawTokens(s));

    /// <summary>English terms for one accent-folded lower-case token, or an empty list.</summary>
    public IReadOnlyList<string> Map(string token)
    {
        if (_exact.TryGetValue(token, out var e)) return e;
        for (var len = Math.Min(_maxPrefix, token.Length); len >= _minPrefix && len > 0; len--)
            if (_prefix.TryGetValue(token[..len], out var p)) return p;
        return [];
    }

    /// <summary>
    /// Query tokens for search: the text's own stemmed tokens plus mapped English terms. Every token is mapped when
    /// the text's function words are Spanish. When the text has no function words at all (a bare "esconderme"),
    /// a token is mapped unless it is a known English term. In an English sentence nothing is mapped, so
    /// "record" or "salt" keep their English meaning.
    /// </summary>
    public List<string> QueryTokens(string? text, Func<string, bool>? knownEnglishStem = null) =>
        Analyze(text, knownEnglishStem).Tokens;

    /// <summary>As <see cref="QueryTokens"/>, keeping the word order as well, for phrase matching.</summary>
    public QueryAnalysis Analyze(string? text, Func<string, bool>? knownEnglishStem = null)
    {
        var raw = KnowledgeText.RawTokens(text);
        var lean = KnowledgeText.SpanishLean(raw);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var tokens = new List<string>();
        var sequence = new List<string>();
        foreach (var t in raw)
        {
            var stem = KnowledgeText.Stem(t);
            var known = knownEnglishStem is not null && knownEnglishStem(stem);
            if (lean > 0 || (lean == 0 && !known))
            {
                foreach (var m in Map(t))
                {
                    var ms = KnowledgeText.Stem(m);
                    sequence.Add(ms);
                    if (seen.Add(ms)) tokens.Add(ms);
                }
            }
            if (KnowledgeText.IsStopWord(t)) continue;
            sequence.Add(stem);
            if (seen.Add(stem)) tokens.Add(stem);
        }
        return new QueryAnalysis(tokens, sequence, lean > 0);
    }
}

/// <summary>
/// Search terms of a query. <c>Tokens</c> are distinct; <c>Sequence</c> keeps order and repeats (stop words removed,
/// mapped Spanish terms inserted where their source word stood).
/// </summary>
public sealed record QueryAnalysis(List<string> Tokens, List<string> Sequence, bool Spanish)
{
    /// <summary>True when the phrase's terms appear next to each other, in order.</summary>
    public bool ContainsPhrase(IReadOnlyList<string> phrase)
    {
        if (phrase.Count == 0) return false;
        for (var i = 0; i + phrase.Count <= Sequence.Count; i++)
        {
            var j = 0;
            while (j < phrase.Count && Sequence[i + j] == phrase[j]) j++;
            if (j == phrase.Count) return true;
        }
        return false;
    }
}
