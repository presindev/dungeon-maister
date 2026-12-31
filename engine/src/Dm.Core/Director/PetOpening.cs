using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// A way of beginning ("Shh.", "Well,", "Listen!") is a trait once in a while and a tic on every line. When somebody
/// opens as they did in one of their last few lines, the opening is dropped and the rest is said.
/// </summary>
public static class PetOpening
{
    /// <summary>How many of their own last lines must have gone without it.</summary>
    public const int Rest = 3;

    private static readonly Regex Opening = new(@"^(?<o>\p{L}[\p{L}'’]*(?: \p{L}[\p{L}'’]*)?)(?:[.,!…]+|\.\.\.)\s+(?=\S)", RegexOptions.CultureInvariant);
    private static readonly HashSet<string> Answers = new(StringComparer.Ordinal) { "yes", "no", "aye", "nay", "never", "nothing", "nobody", "si", "sí", "nunca", "nada", "nadie", "claro" };

    private static string Of(string text) => Opening.Match(text) is { Success: true } m ? TextNorm.Fold(m.Groups["o"].Value) : "";

    // "Somebody cut that long ago. Shh. And somebody's just cleaned it out."
    private static readonly Regex Within = new(@"(?<=[.!?…]\s)(?<o>\p{L}[\p{L}'’]*(?: \p{L}[\p{L}'’]*)?)[.!…]+(?:\s+|$)", RegexOptions.CultureInvariant);
    // "One, you drew first. Two, you ran."
    private static readonly Regex Count = new(@"(?<=^|[.!?…:]\s)(?:one|two|three|four|first|second|third|uno|dos|tres|cuatro|primero|segundo|tercero)(?:,|:)\s+(?<n>\p{L})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool Counts(string text) => Count.Matches(text).Count >= 2;

    private static HashSet<string> Bits(string text)
    {
        var bits = Within.Matches(text).Select(m => TextNorm.Fold(m.Groups["o"].Value)).ToHashSet(StringComparer.Ordinal);
        if (Of(text) is { Length: > 0 } opening) bits.Add(opening);
        return bits;
    }

    /// <param name="ownLines">What this person said before, oldest first.</param>
    /// <param name="names">Words of people's names: calling somebody by name is not a tic.</param>
    public static string Trim(string text, IEnumerable<string> ownLines, IReadOnlySet<string> names)
    {
        var last = ownLines.TakeLast(Rest).ToList();
        if (last.Count == 0) return text;
        var worn = last.SelectMany(Bits).Where(b => !Answers.Contains(b) && !b.Split(' ').Any(names.Contains)).ToHashSet(StringComparer.Ordinal);
        string left = text;
        // Numbering one's points is a way of talking too, and wears out as fast.
        if (Counts(left) && last.Any(Counts)) left = Count.Replace(left, m => m.Groups["n"].Value.ToUpperInvariant());
        if (Of(left) is { Length: > 0 } opening && worn.Contains(opening)) left = Capital(left[Opening.Match(left).Length..]);
        left = Within.Replace(left, m => worn.Contains(TextNorm.Fold(m.Groups["o"].Value)) ? "" : m.Value).TrimEnd();
        return left.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3 ? text : left;
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
