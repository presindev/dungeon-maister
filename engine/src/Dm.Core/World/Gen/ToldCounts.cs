using System.Text.RegularExpressions;

namespace Dm.Core.World.Gen;

/// <summary>
/// How many of a thing the story says a place has. An adventure about seven boundary stones in a line, or five graves in a row, is told
/// in the zone's own description; the map builder reads the figure there instead of putting down one of each.
/// </summary>
public static class ToldCounts
{
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly string[] Units = { "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen", "twenty" };
    private static readonly string[] Tens = { "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety" };
    private static readonly string Number = @"(?:\d{1,3}|(?:" + string.Join('|', Tens) + ")(?:-(?:" + string.Join('|', Units.Take(9)) + "))?|" + string.Join('|', Units.Reverse()) + "|a dozen)";

    /// <summary>Other words a description may use for a kind of object; its own name always counts.</summary>
    private static readonly Dictionary<string, string> Words = new()
    {
        ["standing_stone"] = "stone|menhir", ["grave"] = "grave|mound|headstone|gravestone", ["boat"] = "boat|rowboat|barge|punt", ["cart"] = "cart|wagon|waggon",
        ["wagon"] = "cart|wagon|waggon", ["cauldron"] = "cauldron|vat|pot", ["bunk_bed"] = "bunk", ["bedroll"] = "bedroll|bed", ["beehive"] = "beehive|hive", ["tomb_slab"] = "slab|tomb",
    };

    /// <summary>The told number of this kind, and whether they stand in a line; null when the description gives none.</summary>
    public static (int Count, bool InLine)? Read(string description, string kind)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;
        string noun = "(?:" + (Words.TryGetValue(kind, out var w) ? w : Regex.Escape(kind.Split('_')[^1])) + ")(?:s|es)?";
        // "seven small carved stones": up to three words between, none of them another figure or the start of another thing.
        string between = @"(?:(?!(?:" + Number + @"|of|and|or|with|by|in|on|at|to|from|for|the|pairs?)\b)[\p{L}'’-]+\s+){0,3}";
        string row = @"(?:rows?|lines?)";
        var counted = Regex.Match(description, $@"\b(?<n>{Number})\s+{between}{noun}\b(?<after>[^.;]*)", Options);
        if (counted.Success && Value(counted.Groups["n"].Value) is > 1 and var n)
            return (n, Regex.IsMatch(counted.Groups["after"].Value, $@"^\s*(?:standing |set |laid )?in an? {row}\b", Options) || Boundary(description, noun));
        var after = Regex.Match(description, $@"\b{noun}\b,?\s+(?<n>{Number})\s+(?:of them\s+)?in an? {row}\b", Options);
        if (after.Success && Value(after.Groups["n"].Value) is > 1 and var m) return (m, true);
        if (Regex.IsMatch(description, $@"\ba (?:long )?{row} of {between}{noun}\b", Options)) return (5, true);
        return null;
    }

    /// <summary>Does the description put cut or carved writing in this place ("one wall is dressed flat and covered in carved lettering")?</summary>
    public static bool Writing(string description) => Regex.IsMatch(description ?? "",
        @"\binscriptions?\b|\b(?:carved|cut|chisell?ed|engraved|incised|graven)\s+(?:[\p{L}'’-]+\s+){0,2}(?:letters?|lettering|words|verses?|text|script|writing|names)\b|\b(?:letters?|lettering|words|verses?|text|names)\s+(?:are\s+|is\s+)?(?:carved|cut|chisell?ed|engraved|incised|graven)\b", Options);

    private static bool Boundary(string description, string noun) => Regex.IsMatch(description, $@"\b(?:boundary|border|mile|marker)\s+{noun}\b", Options);

    private static int Value(string text)
    {
        string t = text.ToLowerInvariant();
        if (int.TryParse(t, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int digits)) return digits;
        if (t == "a dozen") return 12;
        int unit = Array.IndexOf(Units, t);
        if (unit >= 0) return unit + 1;
        var parts = t.Split('-');
        return (Array.IndexOf(Tens, parts[0]) + 2) * 10 + (parts.Length > 1 ? Array.IndexOf(Units, parts[1]) + 1 : 0);
    }
}
