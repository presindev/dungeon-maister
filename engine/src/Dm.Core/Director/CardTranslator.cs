using Dm.Core.Llm;

namespace Dm.Core.Director;

/// <summary>
/// The oracle tables and the name patterns are written in English. While an adventure is being forged in another language, the cards on the
/// table are put into it with one small call. Purely for show: the forge itself works from the original rows.
/// </summary>
public static class CardTranslator
{
    private const string Schema = """{"type":"object","properties":{"lines":{"type":"array","items":{"type":"string"}}},"required":["lines"],"additionalProperties":false}""";

    /// <summary>The same lines in Spanish, or the originals when no model answers well. Never throws.</summary>
    public static Task<IReadOnlyList<string>> ToSpanishAsync(IChatModel model, IReadOnlyList<string> lines, CancellationToken ct = default) =>
        AskAsync(model, lines, "You translate short texts printed on fortune cards into natural, literary Spanish. Answer with one JSON object.",
            "Translate each line into Spanish. Keep the order, the number of lines and the brevity; keep \" / \" between paired words.", ct);

    /// <summary>
    /// The engine mints the names of groups and houses from English patterns ("The Bell-Drivers of Razizan"); in a Spanish
    /// adventure they are put into Spanish before anything is written with them. Invented words are kept as they are.
    /// </summary>
    public static Task<IReadOnlyList<string>> NamesToSpanishAsync(IChatModel model, IReadOnlyList<string> names, CancellationToken ct = default) =>
        AskAsync(model, names, "You translate the names of groups, inns, shops and places of a fantasy world into Spanish. Answer with one JSON object.",
            "Put each name into natural Spanish, as a group, inn, shop or village would be called. Translate only the ordinary English words; keep invented proper names letter by letter, and return a name made only of invented words unchanged. Groups keep their article, capitalised (\"The Salt Oars of Kelva\" becomes \"Los Remeros de la Sal de Kelva\"). Keep the order and the number of lines.", ct);

    private static async Task<IReadOnlyList<string>> AskAsync(IChatModel model, IReadOnlyList<string> lines, string system, string instruction, CancellationToken ct)
    {
        if (lines.Count == 0) return lines;
        try
        {
            var response = await model.CompleteAsync(new ModelRequest
            {
                Role = "dm_fast", System = system,
                User = instruction + " Return {\"lines\": [...]}.\n"
                    + string.Join('\n', lines.Select((l, i) => $"{i + 1}. {l}")),
                JsonSchema = Schema, MaxOutputTokens = 900, Timeout = TimeSpan.FromSeconds(30),
            }, ct).ConfigureAwait(false);
            if (!response.Ok) return lines;
            if (response.Structured is not { } root) { if (!JsonExtractor.TryExtractObject(response.Text, out root)) return lines; }
            if (!root.TryGetProperty("lines", out var got) || got.ValueKind != System.Text.Json.JsonValueKind.Array) return lines;
            var list = got.EnumerateArray().Select(x => x.ValueKind == System.Text.Json.JsonValueKind.String ? (x.GetString() ?? "").Trim() : "").ToList();
            return list.Count == lines.Count && list.All(l => l.Length > 0) ? list : lines;
        }
        catch (Exception) { return lines; }
    }
}
