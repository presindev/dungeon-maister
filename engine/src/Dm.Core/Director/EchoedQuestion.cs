using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// "Who pays Barta?" — "Pay, Barta? Not a copper." Handing the question back is a fine start once; as the start of every answer it is
/// how a machine talks. The echo is dropped when somebody has begun that way within the last few lines, whoever it was.
/// </summary>
public static class EchoedQuestion
{
    /// <summary>How many lines, of anybody, must have gone without one.</summary>
    public const int Rest = 6;

    private static readonly Regex Head = new(@"^¿?(?<q>[^.!?…¿¡]{2,48})\?+\s+(?=\S)", RegexOptions.CultureInvariant);

    public static bool Opens(string text) => Head.Match(text) is { Success: true } m && TextNorm.Tokens(m.Groups["q"].Value).Count <= 4;

    public static string Trim(string text, string? playerText, IEnumerable<string> lastLines)
    {
        if (playerText is null || !Opens(text) || !lastLines.TakeLast(Rest).Any(Opens)) return text;
        var m = Head.Match(text);
        // It is an echo only if its words were the player's; otherwise it is a question of their own.
        var asked = TextNorm.ContentSet(playerText);
        var words = TextNorm.ContentSet(m.Groups["q"].Value);
        if (words.Count == 0 || !words.All(w => asked.Any(a => Same(a, w)))) return text;
        string rest = text[m.Length..];
        if (TextNorm.Tokens(rest).Count < 3) return text;
        int first = rest.TakeWhile(c => !char.IsLetter(c)).Count();
        return first < rest.Length ? rest[..first] + char.ToUpperInvariant(rest[first]) + rest[(first + 1)..] : text;
    }

    /// <summary>The same word, or the same verb in another form.</summary>
    private static bool Same(string a, string b)
    {
        int n = Math.Min(4, Math.Min(a.Length, b.Length));
        return a == b || n >= 4 && string.CompareOrdinal(a, 0, b, 0, n) == 0;
    }
}
