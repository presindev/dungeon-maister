using System.Globalization;
using System.Text;

namespace Dm.Core.Story.Names;

/// <summary>Shared text folding and the pronounceability rule used by the generators (and re-checked by tests).</summary>
public static class NameText
{
    /// <summary>Lower-case, accents stripped, typographic apostrophes straightened. Output has the same length as the input.</summary>
    public static string Fold(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text) sb.Append(FoldChar(c));
        return sb.ToString();
    }

    public static char FoldChar(char c)
    {
        if (c is '’' or '‘' or '`' or '´') return '\'';
        if (c < 128) return char.ToLowerInvariant(c);
        string d = c.ToString().Normalize(NormalizationForm.FormD);
        foreach (char x in d)
            if (CharUnicodeInfo.GetUnicodeCategory(x) != UnicodeCategory.NonSpacingMark)
                return char.ToLowerInvariant(x);
        return char.ToLowerInvariant(c);
    }

    /// <summary>Three-consonant runs that an English-reading player can say; anything else with three is rejected.</summary>
    public static readonly IReadOnlySet<string> AllowedClusters = new HashSet<string>
    {
        "str", "thr", "shr", "sch", "spr", "scr", "ndr", "ntr", "mbr", "mpl", "ngl", "ngr", "nth", "rth", "lth",
        "rch", "tch", "ght", "ndl", "rst", "rsh", "nch", "ldr", "rdl", "ckl", "nsh", "rnh", "ndw", "rnw", "rdw",
        "ldw", "tht", "thw", "rnf", "ndf", "ckw", "ckf", "ckh", "rks", "sth", "rsk", "lkh",
    };

    private const string Vowels = "aeiouy";

    /// <summary>
    /// True when every letter-run of <paramref name="name"/> reads aloud: 2–16 letters per word, no letter three
    /// times in a row, no four consonants or four vowels in a row, and any three-consonant run is in
    /// <see cref="AllowedClusters"/>.
    /// </summary>
    public static bool IsPronounceable(string name)
    {
        string f = Fold(name);
        int i = 0;
        while (i < f.Length)
        {
            if (!char.IsLetter(f[i])) { i++; continue; }
            int start = i;
            while (i < f.Length && char.IsLetter(f[i])) i++;
            if (!WordOk(f.AsSpan(start, i - start))) return false;
        }
        return true;
    }

    private static bool WordOk(ReadOnlySpan<char> w)
    {
        if (w.Length < 2 || w.Length > 16) return false;
        bool anyVowel = false;
        int consRun = 0, vowelRun = 0;
        for (int i = 0; i < w.Length; i++)
        {
            if (i >= 2 && w[i] == w[i - 1] && w[i] == w[i - 2]) return false;
            if (Vowels.Contains(w[i]))
            {
                anyVowel = true;
                if (consRun == 3 && !AllowedClusters.Contains(w.Slice(i - 3, 3).ToString())) return false;
                consRun = 0;
                if (++vowelRun >= 4) return false;
            }
            else
            {
                vowelRun = 0;
                if (++consRun >= 4) return false;
            }
        }
        if (consRun == 3 && !AllowedClusters.Contains(w.Slice(w.Length - 3, 3).ToString())) return false;
        return anyVowel;
    }
}
