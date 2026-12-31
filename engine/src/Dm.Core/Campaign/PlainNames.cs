using Dm.Core.Common;

namespace Dm.Core.Campaign;

/// <summary>
/// What to call somebody who has no name yet. "Tough" and "Commoner" are entries in a rule book: people in the story are "the hired
/// hand" or "the hoarse bandit". Drawn from the campaign seed; no two people share one while there are others left. The words claim
/// nothing that could be seen on the figure (no beard, hair, height or sex).
/// </summary>
public static class PlainNames
{
    private static readonly string[] Manner = { "quiet", "hoarse", "jumpy", "stern", "restless", "sullen", "sharp-eyed", "weary", "loud", "patient" };
    private static readonly string[] ManeraEs = { "callado", "ronco", "nervioso", "severo", "inquieto", "huraño", "atento", "cansado", "ruidoso", "paciente" };

    private static readonly Dictionary<string, string[]> En = new(StringComparer.Ordinal)
    {
        ["commoner"] = new[] { "the day labourer", "the porter", "the carter", "the errand-runner", "the gossip", "the latecomer", "the early riser", "the idler" },
        ["tough"] = new[] { "the hired hand", "the quiet heavy", "the hoarse heavy", "the bruiser", "the paid escort", "the sullen heavy" },
        ["warrior_infantry"] = new[] { "the quiet soldier", "the hoarse soldier", "the weary soldier", "the stern soldier", "the restless soldier" },
    };
    private static readonly Dictionary<string, string[]> Es = new(StringComparer.Ordinal)
    {
        ["commoner"] = new[] { "el jornalero", "el mozo de carga", "el carretero", "el recadero", "el chismoso", "el rezagado", "el madrugador", "el ocioso" },
        ["warrior_infantry"] = new[] { "el soldado callado", "el soldado ronco", "el soldado cansado", "el soldado severo", "el soldado inquieto" },
    };

    private static readonly HashSet<string> Cut = new(StringComparer.OrdinalIgnoreCase)
    {
        "who", "that", "whose", "with", "in", "from", "at", "by", "on", "and", "or", "but", "come", "sent", "here", "just", "to", "out", "up",
        "que", "con", "en", "y", "e", "o", "para", "por", "sin", "recién", "enviado", "enviada", "cuyo", "cuya",
    };

    /// <summary>
    /// What the Dungeon Master calls somebody in passing, made into what to call them: "Una moza de la bodega, arremangada" is
    /// "la moza de la bodega". Null when the description does not begin with such a phrase.
    /// </summary>
    public static string? FromDescription(string? oneLine, Func<string, bool> taken)
    {
        if (string.IsNullOrWhiteSpace(oneLine)) return null;
        var words = oneLine.Split(new[] { ',', '.', ';', ':', '(' }, 2)[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return null;
        string? article = words[0].ToLowerInvariant() switch { "a" or "an" => "the", "un" => "el", "una" => "la", _ => null };
        if (article is null) return null;
        var kept = words.Skip(1).TakeWhile(w => !Cut.Contains(w) && !(article == "the" && w.Length > 5 && w.EndsWith("ing", StringComparison.Ordinal))).ToList();
        if (kept.Count is 0 or > 5 || kept[^1] is "of" or "de" or "del" or "the" or "la" or "el" or "las" or "los") return null;
        string name = article + " " + string.Join(' ', kept);
        return name.Length > 40 || taken(name) ? null : name;
    }

    /// <param name="kind">The stat block's name in the language of the campaign.</param>
    public static string For(string statBlock, string kind, string language, string seed, string id, Func<string, bool> taken)
    {
        bool es = language == "es";
        string low = kind.ToLowerInvariant();
        string[] all = (es ? Es : En).TryGetValue(statBlock, out var own) ? own
            : es ? ManeraEs.Select(m => $"el {low} {m}").ToArray() : Manner.Select(m => $"the {m} {low}").ToArray();
        int from = (int)(StableHash.Hash64(seed + "/" + id) % (ulong)all.Length);
        for (int i = 0; i < all.Length; i++)
            if (all[(from + i) % all.Length] is var name && !taken(name)) return name;
        // All used up: a number is better than two of the same.
        for (int n = 2; ; n++)
            if (!taken($"{all[from]} ({n})")) return $"{all[from]} ({n})";
    }
}
