using System.Globalization;
using System.Text.RegularExpressions;

namespace Dm.Core.Director;

/// <summary>
/// Counts stated in prose ("111 heads", "twenty-two people", "cuarenta y un bueyes"). The adventure fixes its own
/// figures; the DM may repeat them but not derive new ones, because a model's arithmetic in a character's mouth is
/// where long sessions contradict themselves. Small numbers, round numbers and measures of time or distance are
/// ordinary speech and are left alone.
/// </summary>
public static class Figures
{
    private static readonly Dictionary<string, int> Words = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5, ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14, ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18, ["nineteen"] = 19,
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50, ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90,
        ["uno"] = 1, ["un"] = 1, ["una"] = 1, ["dos"] = 2, ["tres"] = 3, ["cuatro"] = 4, ["cinco"] = 5, ["seis"] = 6, ["siete"] = 7, ["ocho"] = 8, ["nueve"] = 9, ["diez"] = 10,
        ["once"] = 11, ["doce"] = 12, ["trece"] = 13, ["catorce"] = 14, ["quince"] = 15, ["dieciséis"] = 16, ["dieciseis"] = 16, ["diecisiete"] = 17, ["dieciocho"] = 18, ["diecinueve"] = 19,
        ["veinte"] = 20, ["veintiuno"] = 21, ["veintiún"] = 21, ["veintiun"] = 21, ["veintiuna"] = 21, ["veintidós"] = 22, ["veintidos"] = 22, ["veintitrés"] = 23, ["veintitres"] = 23,
        ["veinticuatro"] = 24, ["veinticinco"] = 25, ["veintiséis"] = 26, ["veintiseis"] = 26, ["veintisiete"] = 27, ["veintiocho"] = 28, ["veintinueve"] = 29,
        ["treinta"] = 30, ["cuarenta"] = 40, ["cincuenta"] = 50, ["sesenta"] = 60, ["setenta"] = 70, ["ochenta"] = 80, ["noventa"] = 90,
        ["cien"] = 100, ["ciento"] = 100, ["doscientos"] = 200, ["doscientas"] = 200, ["trescientos"] = 300, ["trescientas"] = 300, ["cuatrocientos"] = 400, ["cuatrocientas"] = 400,
        ["quinientos"] = 500, ["quinientas"] = 500,
    };

    private static readonly string WordAlternation = string.Join("|", Words.Keys.OrderByDescending(k => k.Length).Select(Regex.Escape));

    // A run of number words ("a hundred and eleven", "twenty-two", "cuarenta y un") or a run of digits.
    private static readonly Regex Run = new(
        @"(?<![\p{L}\p{Nd}:_])(?:(?<digits>\d{1,5})(?![\p{Nd}:]|[.,]\d)|(?<words>(?:(?:" + WordAlternation + @"|hundred)(?:[\s-]+(?:and\s+|y\s+)?)?)+))(?![\p{L}])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Measures, ages and clock or calendar positions: ordinary speech, not a count of the adventure.
    private static readonly Regex UnitAfter = new(
        @"^[\s-]*(?:years?|year-old|winters?|summers?|seasons?|months?|weeks?|minutes?|hours?|o'clock|feet|foot|yards?|paces?|miles?|leagues?|inches|times|percent|" +
        @"años?|inviernos?|veranos?|meses|mes|semanas?|minutos?|horas?|pies|pasos?|millas?|leguas?|veces|por ciento)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex OrdinalBefore = new(@"(?:\bday|\bdía|\bdia|\bpage|\bpágina|\bnumber|\bnúmero|\bno\.|#)\s*$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // A label, not a count: the number stamped on a tag, painted on a door, given to a lot.
    private static readonly Regex LabelBefore = new(@"\b(?:number(?! of)|numbered|stamped|tag|lot|plate|número(?! de)|numerad[oa]|chapa|lote|placa)\b[^.!?;]{0,28}$", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Nothing is being counted: the number stands by itself.
    private static readonly Regex LabelAfter = new(@"^\s*(?:$|[.,;:!?)""”’»—-]|and\b|y\b)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public sealed record Found(int Value, string Text, bool Measure);

    /// <summary>Every number in the text, in words or digits, with whether it reads as a measure, an age or a position.</summary>
    public static List<Found> Find(string? text)
    {
        var list = new List<Found>();
        if (string.IsNullOrEmpty(text)) return list;
        foreach (Match m in Run.Matches(text))
        {
            int value;
            string shown = m.Value.Trim().TrimEnd('-').Trim();
            if (m.Groups["digits"].Success) value = int.Parse(m.Groups["digits"].Value, CultureInfo.InvariantCulture);
            else
            {
                value = 0;
                int current = 0, tokens = 0;
                foreach (string raw in Regex.Split(shown, @"[\s-]+"))
                {
                    string w = raw.Trim();
                    if (w.Length == 0 || w.Equals("and", StringComparison.OrdinalIgnoreCase) || w.Equals("y", StringComparison.OrdinalIgnoreCase)) continue;
                    if (w.Equals("hundred", StringComparison.OrdinalIgnoreCase)) { current = Math.Max(1, current) * 100; tokens++; continue; }
                    if (!Words.TryGetValue(w, out int n)) continue;
                    // "three four" is two numbers, not seven: only tens+units and hundreds+rest combine.
                    if (current % 100 != 0 && !(current % 10 == 0 && current % 100 >= 20 && n < 10)) { value = Math.Max(value, current); current = 0; }
                    current += n;
                    tokens++;
                }
                value = Math.Max(value, current);
                if (tokens == 0) continue;
                // "a", "an", "un", "una" alone are articles.
                if (value == 1) continue;
            }
            string after = text[(m.Index + m.Length)..];
            string before = text[..m.Index];
            bool measure = UnitAfter.IsMatch(after) || OrdinalBefore.IsMatch(before.Length > 12 ? before[^12..] : before)
                || LabelBefore.IsMatch(before) && LabelAfter.IsMatch(after);
            list.Add(new Found(value, shown, measure));
        }
        return list;
    }

    private static readonly Regex CountTalk = new(
        @"(?<![\p{L}])(how many|how much|count|counts|counted|counting|tally|tallies|number|numbers|heads|headcount|total|sum|short of|shortfall|enough|" +
        @"cu[aá]nt[oa]s?|cuenta|cuentas|contar|recuento|n[uú]mero|cabezas|total|suma|faltan?|bastan?|suficientes?)(?![\p{L}])",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Is the player talking about how many: a counting word, or a figure of their own?</summary>
    public static bool AsksForCount(string? playerText) =>
        !string.IsNullOrWhiteSpace(playerText) && (CountTalk.IsMatch(playerText) || Find(playerText).Any(f => f.Value >= 3));

    // Bookkeeping of the prompt, not facts of the adventure: map cells and distances. (Ids such as obj_78 are not numbers at all.)
    private static readonly Regex Bookkeeping = new(@"\(\d+\s*,\s*\d+\)|\b\d+\s*ft\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>The numbers present in the given texts (everything the DM was shown counts as on record).</summary>
    public static HashSet<int> OnRecord(IEnumerable<string?> texts)
    {
        var set = new HashSet<int>();
        foreach (string? t in texts)
            foreach (var f in Find(t is null ? null : Bookkeeping.Replace(t, " "))) set.Add(f.Value);
        return set;
    }

    /// <summary>Is this a figure that must come from the record: a count of thirteen or more that is not a round number or a measure?</summary>
    public static bool NeedsRecord(Found f) => !f.Measure && f.Value >= 13 && f.Value % 10 != 0 && f.Value < 100000;

    /// <summary>The first stated figure in the prose that is not on record, or null.</summary>
    public static Found? FirstOffRecord(string? prose, IReadOnlySet<int> record)
    {
        foreach (var f in Find(prose))
            if (NeedsRecord(f) && !record.Contains(f.Value)) return f;
        return null;
    }

    /// <summary>The sentences of a text that carry a figure needing the record, for the prompt's ledger of figures.</summary>
    public static IEnumerable<string> Sentences(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (string sentence in Regex.Split(text, @"(?<=[.!?])\s+"))
            if (Find(sentence).Any(NeedsRecord)) yield return sentence.Trim();
    }
}
