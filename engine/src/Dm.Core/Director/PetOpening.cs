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

    /// <param name="ownLines">What this person said before, oldest first.</param>
    /// <param name="names">Words of people's names: calling somebody by name is not a tic.</param>
    public static string Trim(string text, IEnumerable<string> ownLines, IReadOnlySet<string> names)
    {
        string opening = Of(text);
        if (opening.Length == 0 || Answers.Contains(opening) || opening.Split(' ').Any(names.Contains)) return text;
        if (!ownLines.TakeLast(Rest).Any(l => Of(l) == opening)) return text;
        string rest = text[Opening.Match(text).Length..];
        if (rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length < 3) return text;
        return char.ToUpperInvariant(rest[0]) + rest[1..];
    }
}
