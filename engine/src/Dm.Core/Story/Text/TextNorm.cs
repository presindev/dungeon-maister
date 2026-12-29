using System.Globalization;
using System.Text;

namespace Dm.Core.Story.Text;

/// <summary>One word of a text with its position, original spelling and folded form.</summary>
public readonly record struct Word(string Raw, string Folded, int Index, bool SentenceStart);

/// <summary>
/// Shared normalisation for alias lookup, seeding, overlap checks and token estimates. "Folded" means
/// lower-cased, diacritics removed (so "Íñigo" matches "inigo"), typographic quotes straightened.
/// The same function must be applied to both sides of every comparison.
/// </summary>
public static class TextNorm
{
    /// <summary>A spoken line without the one pair of quotation marks that wraps all of it; marks inside the line stay.</summary>
    public static string StripOuterQuotes(string text)
    {
        string t = text.Trim();
        if (t.Length < 2) return t;
        string? close = t[0] switch { '"' => "\"", '“' => "”", '«' => "»", _ => null };
        if (close is null || t[^1] != close[0]) return t;
        string inner = t[1..^1];
        return inner.Contains(t[0]) || inner.Contains(close[0]) ? t : inner.Trim();
    }

    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length);
        bool lastSpace = true;
        foreach (char raw in decomposed)
        {
            var cat = CharUnicodeInfo.GetUnicodeCategory(raw);
            if (cat is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark) continue;
            char c = raw switch { '’' or '‘' or '`' or '´' => '\'', '“' or '”' or '«' or '»' => '"', '–' or '—' => '-', _ => raw };
            if (char.IsWhiteSpace(c))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
                continue;
            }
            sb.Append(char.ToLowerInvariant(c));
            lastSpace = false;
        }
        return sb.ToString().Trim();
    }

    /// <summary>Folded alphanumeric tokens; apostrophe-s and elided forms are split off ("Kell's" → "kell").</summary>
    public static List<string> Tokens(string? text)
    {
        var list = new List<string>();
        foreach (var w in Words(text)) list.Add(w.Folded);
        return list;
    }

    /// <summary>Words with positions and a sentence-start flag (after . ! ? ¿ ¡ : newline, an opening quote or a dash).</summary>
    public static List<Word> Words(string? text)
    {
        var words = new List<Word>();
        if (string.IsNullOrEmpty(text)) return words;
        bool sentenceStart = true;
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsLetterOrDigit(c))
            {
                int start = i;
                while (i < text.Length && (char.IsLetterOrDigit(text[i]) || (text[i] == '-' && i + 1 < text.Length && char.IsLetter(text[i + 1]) && i > start))) i++;
                string raw = text[start..i];
                // possessive: skip a trailing 's
                if (i + 1 < text.Length && (text[i] == '\'' || text[i] == '’') && (text[i + 1] == 's' || text[i + 1] == 'S')
                    && (i + 2 >= text.Length || !char.IsLetterOrDigit(text[i + 2]))) i += 2;
                words.Add(new Word(raw, Fold(raw), start, sentenceStart));
                sentenceStart = false;
            }
            else
            {
                if (c is '.' or '!' or '?' or '¿' or '¡' or ':' or '\n' or '"' or '“' or '”' or '«' or '»' or '—' or ';') sentenceStart = true;
                i++;
            }
        }
        return words;
    }

    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        // English
        "a","an","the","this","that","these","those","of","to","in","on","at","by","for","from","with","without","about","into","over","under",
        "and","or","but","nor","so","if","then","than","as","is","are","was","were","be","been","being","am","do","does","did","have","has","had",
        "i","me","my","mine","we","us","our","you","your","he","him","his","she","her","hers","it","its","they","them","their","who","whom","whose",
        "what","which","where","when","why","how","not","no","yes","there","here","can","could","will","would","shall","should","may","might","must",
        "some","any","all","each","every","one","two","up","down","out","off","again","still","just","also","very","too","more","most","own","s","t",
        "ask","tell","say","said","go","went","want","let","get","got","like","know","see","look","think","back","now","after","before","while",
        // Spanish
        "el","la","los","las","un","una","unos","unas","lo","al","del","de","en","con","sin","por","para","sobre","entre","hacia","hasta","desde",
        "y","o","u","e","pero","ni","que","si","como","cuando","donde","quien","quienes","cual","cuales","es","son","era","eran","fue","ser","estar",
        "esta","estan","estaba","yo","mi","mis","tu","tus","su","sus","nos","nuestro","nuestra","se","le","les","me","te","ese","esa","esos","esas",
        "este","estos","estas","aquel","aquella","aquellos","aquellas","no","ya","muy","mas","tambien","hay","ha","han","he","hemos","soy","eres",
        "pregunto","pregunta","digo","dice","dijo","quiero","voy","vamos","ir","ver","saber","algo","todo","toda","todos","todas","otro","otra",
    };

    public static bool IsStopword(string folded) => Stop.Contains(folded);

    /// <summary>Very light stemming so "debts"/"debt", "ledgers"/"ledger", "monjes"/"monje" compare equal.</summary>
    public static string Stem(string folded)
    {
        if (folded.Length > 4 && folded.EndsWith("ies", StringComparison.Ordinal)) return folded[..^3] + "y";
        if (folded.Length > 4 && folded.EndsWith("es", StringComparison.Ordinal) && !folded.EndsWith("ses", StringComparison.Ordinal)) return folded[..^2];
        if (folded.Length > 3 && folded.EndsWith('s') && !folded.EndsWith("ss", StringComparison.Ordinal)) return folded[..^1];
        if (folded.Length > 5 && folded.EndsWith("ing", StringComparison.Ordinal)) return folded[..^3];
        if (folded.Length > 4 && folded.EndsWith("ed", StringComparison.Ordinal)) return folded[..^2];
        return folded;
    }

    /// <summary>Stemmed, stopword-free tokens of at least two characters.</summary>
    public static List<string> ContentTokens(string? text)
    {
        var list = new List<string>();
        foreach (var t in Tokens(text))
        {
            if (t.Length < 2 || IsStopword(t)) continue;
            list.Add(Stem(t));
        }
        return list;
    }

    public static HashSet<string> ContentSet(string? text) => new(ContentTokens(text), StringComparer.Ordinal);

    /// <summary>Token estimate used for every budget in the story layer: characters / 4, rounded up.</summary>
    public static int EstimateTokens(string? text) => string.IsNullOrEmpty(text) ? 0 : (text.Length + 3) / 4;

    /// <summary>Whitespace-collapsed, quote-straightened but case- and accent-preserving form used for verbatim quote checks.</summary>
    public static string Squash(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var sb = new StringBuilder(text.Length);
        bool lastSpace = true;
        foreach (char raw in text)
        {
            char c = raw switch { '’' or '‘' => '\'', '“' or '”' => '"', _ => raw };
            if (char.IsWhiteSpace(c))
            {
                if (!lastSpace) sb.Append(' ');
                lastSpace = true;
            }
            else
            {
                sb.Append(c);
                lastSpace = false;
            }
        }
        return sb.ToString().Trim();
    }

    public static int Levenshtein(string a, string b)
    {
        if (a.Length == 0) return b.Length;
        if (b.Length == 0) return a.Length;
        var prev = new int[b.Length + 1];
        var cur = new int[b.Length + 1];
        for (int j = 0; j <= b.Length; j++) prev[j] = j;
        for (int i = 1; i <= a.Length; i++)
        {
            cur[0] = i;
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
            }
            (prev, cur) = (cur, prev);
        }
        return prev[b.Length];
    }

    public static string Slug(string? text)
    {
        var sb = new StringBuilder();
        foreach (char c in Fold(text))
        {
            if (char.IsLetterOrDigit(c) && c < 128) sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        return sb.ToString().Trim('-');
    }
}
