using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// The lead-in and the ruling of a turn may be written side by side, by two calls that do not see each other. When both describe the
/// same thing (the stove and its half angel's wing, once in red brick and once in yellow stone), the first one told stands and the
/// other sentence is left out.
/// </summary>
public static class ToldTwice
{
    private static readonly Regex Ends = new(@"(?<=[.!?…][""”’»)]?)\s+", RegexOptions.CultureInvariant);

    /// <summary>The narration without the sentences that tell the lead-in over again. Names do not count as likeness.</summary>
    public static string Strip(string narration, string leadIn, IReadOnlySet<string> names)
    {
        if (leadIn.Length < 20 || narration.Length == 0) return narration;
        var told = TextNorm.ContentSet(leadIn);
        told.ExceptWith(names);
        var kept = Ends.Split(narration).Where(s => !Again(s, told, names)).ToList();
        return string.Join(' ', kept).Trim();
    }

    private static bool Again(string sentence, HashSet<string> told, IReadOnlySet<string> names)
    {
        var words = TextNorm.ContentSet(sentence);
        words.ExceptWith(names);
        int same = words.Count(told.Contains);
        return same >= 4 && same * 100 >= words.Count * 45;
    }

    /// <summary>The finished sentences of a text still being written; the last one may still grow.</summary>
    public static string Finished(string text)
    {
        var parts = Ends.Split(text);
        return string.Join(' ', parts.Take(parts.Length - 1));
    }
}
