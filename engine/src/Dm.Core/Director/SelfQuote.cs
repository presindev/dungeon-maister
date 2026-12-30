using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// Shown its own last lines, a model says them again: "it wants two living shareholders, and I'm only the one, however loud", twice
/// in six turns. A sentence, or the tail of one, that somebody has already said word for word is left out of what they say now.
/// </summary>
public static class SelfQuote
{
    private const int Run = 6;
    private static readonly Regex Sentences = new(@"(?<=[.!?…])\s+", RegexOptions.CultureInvariant);
    private static readonly Regex Breaks = new(@"[,;:]\s+", RegexOptions.CultureInvariant);
    private static readonly Regex AskedAgain = new(
        @"\b(?:again|repeat|say that|said|remind|recite|once more|what was|pardon|otra vez|de nuevo|repit\w*|repet\w*|dijiste|dijo|recuerd\w*|recit\w*|como era)\b",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>The line without what this speaker said before in the same words. A line that would be left empty stands as it is.</summary>
    public static string Trim(string line, IEnumerable<string> earlier, string? playerText)
    {
        // Asked to say it again, or reading something out: then the same words are right.
        if (playerText is not null && AskedAgain.IsMatch(TextNorm.Fold(playerText)) || line.IndexOfAny(['"', '“', '”', '«', '‘']) >= 0) return line;
        var said = earlier.Select(e => " " + string.Join(' ', TextNorm.Tokens(e)) + " ").ToList();
        if (said.Count == 0) return line;
        bool Known(string part)
        {
            var words = TextNorm.Tokens(part);
            if (words.Count > Run && words[0] is "and" or "but" or "so" or "y" or "pero") words.RemoveAt(0);
            return words.Count >= Run && said.Any(s => s.Contains(" " + string.Join(' ', words) + " ", StringComparison.Ordinal));
        }

        var kept = new List<string>();
        foreach (string sentence in Sentences.Split(line))
        {
            if (Known(sentence)) continue;
            string s = sentence;
            // The longest tail that is old, from a comma on.
            foreach (Match m in Breaks.Matches(sentence))
                if (Known(sentence[(m.Index + m.Length)..]))
                {
                    s = sentence[..m.Index] + (sentence[^1] is '!' or '?' or '…' ? sentence[^1] : '.');
                    break;
                }
            kept.Add(s);
        }
        string left = string.Join(' ', kept).Trim();
        return TextNorm.Tokens(left).Count >= 3 ? left : line;
    }
}
