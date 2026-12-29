using System.Text.Json;
using System.Text.Json.Nodes;

namespace Dm.Core.Story.Bible;

/// <summary>One edit to a bible draft: a JSON Pointer (RFC 6901) and what to do there.</summary>
public sealed class BibleEdit
{
    /// <summary>replace | add | remove</summary>
    public string Op { get; set; } = "replace";
    /// <summary>JSON Pointer into the draft: <c>/npcs/2/voice/tics</c>; <c>/clues/-</c> appends to an array.</summary>
    public string Path { get; set; } = "";
    /// <summary>The new value (any JSON) for replace and add.</summary>
    public JsonElement? Value { get; set; }
}

public sealed class BiblePatchAnswer
{
    public List<BibleEdit> Edits { get; set; } = new();
}

/// <summary>
/// Repairs a bible draft by small edits instead of a rewrite: the model returns pointer edits for the problems
/// the validator found, the engine applies them to the draft it already holds and validates the result.
/// </summary>
public static class BiblePatch
{
    public const int MaxEdits = 60;

    /// <summary>The answer schema of a repair call.</summary>
    public const string Schema = """
        {"type":"object","additionalProperties":false,"required":["edits"],"properties":{"edits":{"type":"array","description":"The smallest set of edits that fixes every problem. Applied in order.","items":{"type":"object","additionalProperties":false,"required":["op","path"],"properties":{"op":{"type":"string","enum":["replace","add","remove"]},"path":{"type":"string","description":"JSON Pointer into the draft, e.g. /npcs/2/voice/tics or /clues/- to append."},"value":{"description":"The new JSON value (string, number, boolean, object or array) for replace and add."}}}}}}
        """;

    /// <summary>
    /// Applies the edits in order. Returns one message per edit that could not be applied (the draft keeps every
    /// edit that could). An edit never creates intermediate containers: its parent must exist.
    /// </summary>
    public static List<string> Apply(JsonNode root, IEnumerable<BibleEdit> edits)
    {
        var problems = new List<string>();
        int n = 0;
        foreach (var e in edits)
        {
            if (++n > MaxEdits) { problems.Add($"More than {MaxEdits} edits; the rest were ignored."); break; }
            string? error = ApplyOne(root, e);
            if (error is not null) problems.Add($"edit {n} ({e.Op} {e.Path}): {error}");
        }
        return problems;
    }

    private static string? ApplyOne(JsonNode root, BibleEdit e)
    {
        if (e.Op is not ("replace" or "add" or "remove")) return "op must be replace, add or remove.";
        if (e.Path.Length == 0 || e.Path[0] != '/') return "path must be a JSON Pointer starting with '/'; the whole draft cannot be replaced.";
        var parts = e.Path[1..].Split('/').Select(p => p.Replace("~1", "/").Replace("~0", "~")).ToArray();
        JsonNode? parent = root;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            parent = Child(parent, parts[i]);
            if (parent is null) return $"nothing exists at /{string.Join('/', parts.Take(i + 1))}.";
        }
        string last = parts[^1];
        if (e.Op != "remove" && e.Value is null) return "value is required.";
        JsonNode? value = e.Op == "remove" ? null : JsonNode.Parse(e.Value!.Value.GetRawText());
        switch (parent)
        {
            case JsonObject o:
                if (e.Op == "remove") return o.Remove(last) ? null : "no such property.";
                if (e.Op == "replace" && !o.ContainsKey(last)) return "no such property to replace; use add.";
                o[last] = value;
                return null;
            case JsonArray a:
                if (last == "-")
                {
                    if (e.Op != "add") return "'-' is only valid with add.";
                    a.Add(value);
                    return null;
                }
                if (!int.TryParse(last, out int index) || index < 0) return "an array needs a non-negative index or '-'.";
                if (e.Op == "add")
                {
                    if (index > a.Count) return $"index {index} is past the end (length {a.Count}).";
                    a.Insert(index, value);
                    return null;
                }
                if (index >= a.Count) return $"index {index} is past the end (length {a.Count}).";
                if (e.Op == "remove") a.RemoveAt(index); else a[index] = value;
                return null;
            default:
                return "the parent is not an object or an array.";
        }
    }

    private static JsonNode? Child(JsonNode? node, string key) => node switch
    {
        JsonObject o => o.TryGetPropertyValue(key, out var v) ? v : null,
        JsonArray a => int.TryParse(key, out int i) && i >= 0 && i < a.Count ? a[i] : null,
        _ => null,
    };
}
