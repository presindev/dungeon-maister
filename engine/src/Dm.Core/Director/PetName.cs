using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// "Dumpling", "turnip", "corazón", "garbancito": a pet name warms a line, and on every line it is a formula. When somebody has
/// used one in either of their last two lines, it is left out of this one. Only words known as endearments are touched.
/// </summary>
public static class PetName
{
    /// <summary>How many of their own last lines must have gone without one.</summary>
    public const int Rest = 2;

    private const string Words =
        "dumpling|turnip|leek|pudding|dear|dearie|love|lovey|pet|darling|duck|duckie|lamb|goose|petal|chick|treasure|honey|sweetheart|sweet thing|sweetling|poppet|cabbage|pumpkin|sparrow|" +
        "criatura|tesoro|corazón|cielo|cariño|vida|amor|encanto|prenda|bonita|bonito|guapa|guapo|maja|majo|reina|rey|hija|hijo|niña|niño|muchacha|muchacho|nena|mujer|" +
        @"(?:bizcoch|lentej|garbanc|pichon|chiquit|nab|pajar|palom|coraz|reinec|tesor|niñ|hij|angel|cachorr|pollu|patit|ovej|corder|calabac|pastel|boll|manzan|peral|cieli)\w*(?:it|ill|ecit|cit|in)[oa]";

    // Between commas, or closing the sentence: never at the head of it, where it may be how they call to somebody.
    private static readonly Regex Aside = new($@",\s+(?:mi\s+|my\s+)?(?:{Words})(?=\s*[,.;:!?…])(?<c>,(?=\s))?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool Has(string text) => Aside.IsMatch(text);

    /// <param name="ownLines">What this person said before, oldest first.</param>
    public static string Trim(string text, IEnumerable<string> ownLines)
    {
        if (!ownLines.TakeLast(Rest).Any(Has)) return text;
        // "a peel, turnip, for bread" keeps one comma; "ask her, turnip." keeps none.
        string left = Aside.Replace(text, m => m.Groups["c"].Success ? "," : "");
        return TextNorm.Tokens(left).Count >= 2 ? left : text;
    }
}
