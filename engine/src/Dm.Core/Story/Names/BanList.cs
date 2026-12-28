using Dm.Core.Common;

namespace Dm.Core.Story.Names;

public sealed class BanViolation
{
    /// <summary>The banned entry as listed in the data file.</summary>
    public string Token { get; set; } = "";
    /// <summary>Position and length of the match in the checked text.</summary>
    public int Index { get; set; }
    public int Length { get; set; }
    public string Category { get; set; } = "";
    public override string ToString() => $"{Category}: \"{Token}\" at {Index}";
}

public sealed class BanListEntry
{
    public string Category { get; set; } = "";
    /// <summary>
    /// When true the token only counts when capitalised in the text (a proper-noun use). For names that are also
    /// ordinary words ("Raven", "Rowan", "Vex").
    /// </summary>
    public bool ProperOnly { get; set; }
    public List<string> Tokens { get; set; } = new();
}

public sealed class BanListData
{
    public string Version { get; set; } = "";
    public string? Description { get; set; }
    public List<BanListEntry> Entries { get; set; } = new();
}

/// <summary>
/// Names and stock phrases a language model reaches for by default. Any generated or proposed text is checked
/// with <see cref="FindViolations"/>: matching is case- and accent-folded, whole-word, and tolerant of spacing
/// and punctuation between the words of a phrase.
/// </summary>
public sealed class BanList
{
    private sealed record Phrase(string Token, string Category, bool ProperOnly, string[] Words);

    private readonly Dictionary<string, List<Phrase>> _byFirstWord = new(StringComparer.Ordinal);

    public string Version { get; }
    public int Count { get; }
    public IReadOnlyList<BanListEntry> Entries { get; }

    public BanList(BanListData data)
    {
        Version = data.Version;
        Entries = data.Entries;
        foreach (var entry in data.Entries)
            foreach (string token in entry.Tokens)
            {
                string[] words = Tokenize(token).Select(t => t.Word).ToArray();
                if (words.Length == 0) continue;
                if (!_byFirstWord.TryGetValue(words[0], out var list)) _byFirstWord[words[0]] = list = new();
                // A one-word personal name is only a name when capitalised: Spanish "mira" (looks) is not the banned "Mira".
                bool proper = entry.ProperOnly || (words.Length == 1 && entry.Category == "person_name");
                list.Add(new Phrase(token, entry.Category, proper, words));
                Count++;
            }
    }

    public static BanList Load(string path) => FromJson(File.ReadAllText(path));

    public static BanList FromJson(string json)
    {
        var data = Json.Deserialize<BanListData>(json);
        if (string.IsNullOrWhiteSpace(data.Version)) throw new FormatException("Ban-list has no version.");
        return new BanList(data);
    }

    public static BanList Empty { get; } = new(new BanListData { Version = "none" });

    public bool IsClean(string text) => FindViolations(text).Count == 0;

    public IReadOnlyList<BanViolation> FindViolations(string? text)
    {
        var found = new List<BanViolation>();
        if (string.IsNullOrEmpty(text) || _byFirstWord.Count == 0) return found;
        var tokens = Tokenize(text);
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!_byFirstWord.TryGetValue(tokens[i].Word, out var phrases)) continue;
            foreach (var p in phrases)
            {
                if (i + p.Words.Length > tokens.Count) continue;
                bool match = true;
                for (int k = 1; k < p.Words.Length && match; k++) match = tokens[i + k].Word == p.Words[k];
                if (!match) continue;
                if (p.ProperOnly && !char.IsUpper(text[tokens[i].Index])) continue;
                var last = tokens[i + p.Words.Length - 1];
                found.Add(new BanViolation
                {
                    Token = p.Token,
                    Category = p.Category,
                    Index = tokens[i].Index,
                    Length = last.Index + last.Word.Length - tokens[i].Index,
                });
            }
        }
        return found;
    }

    /// <summary>Folded words (letters and digits); apostrophes, hyphens, spaces and punctuation all separate words.</summary>
    private static List<(string Word, int Index)> Tokenize(string text)
    {
        var tokens = new List<(string, int)>();
        int i = 0;
        while (i < text.Length)
        {
            if (!char.IsLetterOrDigit(text[i])) { i++; continue; }
            int start = i;
            while (i < text.Length && char.IsLetterOrDigit(text[i])) i++;
            tokens.Add((NameText.Fold(text[start..i]), start));
        }
        return tokens;
    }
}
