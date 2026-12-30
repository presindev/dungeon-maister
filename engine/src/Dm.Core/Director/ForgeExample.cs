using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Dm.Core.Director;

/// <summary>
/// Turns the example bible into a skeleton: the same structure, counts, enumerated values and id shapes, with
/// every piece of prose replaced by a note of its length and every id by a neutral one. The model sees what a
/// bible looks like and how deep each part goes, and nothing it could copy (a premise, a prop, a trade, a name).
/// </summary>
public static class ForgeExample
{
    private static readonly Regex IdPattern = new(@"\b(npc|loc|fac|item|sec|clue|clk|end|tru|thr|scn)(:)([a-z0-9_]+)", RegexOptions.Compiled);
    private static readonly Regex Token = new(@"\{[a-z]+:[a-z0-9_]+(?:\.[a-z]+)?\}", RegexOptions.Compiled);

    public static string Abstract(string exampleJson)
    {
        JsonNode? root;
        try { root = JsonNode.Parse(exampleJson, null, new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip, AllowTrailingCommas = true }); }
        catch (System.Text.Json.JsonException) { return exampleJson; }
        if (root is null) return exampleJson;
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var counters = new Dictionary<string, int>(StringComparer.Ordinal);
        string Neutral(Match m)
        {
            string prefix = m.Groups[1].Value;
            // Oracle elements and stat blocks are not ids of this adventure; only the listed prefixes are renamed.
            if (!ids.TryGetValue(m.Value, out string? to))
            {
                int n = counters[prefix] = counters.GetValueOrDefault(prefix) + 1;
                ids[m.Value] = to = $"{prefix}:{prefix[0]}{n}";
            }
            return to;
        }
        var local = new Dictionary<string, string>(StringComparer.Ordinal);
        string Local(string value, string stem)
        {
            if (!local.TryGetValue(stem + "/" + value, out string? to))
                local[stem + "/" + value] = to = $"{stem}_{local.Keys.Count(k => k.StartsWith(stem + "/", StringComparison.Ordinal)) + 1}";
            return to;
        }
        string Flags(string text) => Regex.Replace(text, @"flag\(([a-z0-9_]+)\)", m => $"flag({Local(m.Groups[1].Value, "flag")})");
        JsonNode? Walk(JsonNode? node, string key, string parent)
        {
            switch (node)
            {
                case JsonObject o:
                {
                    var copy = new JsonObject();
                    foreach (var kv in o) copy[kv.Key] = Walk(kv.Value, kv.Key, key);
                    return copy;
                }
                case JsonArray a:
                {
                    var copy = new JsonArray();
                    foreach (var item in a) copy.Add(Walk(item, key, parent));
                    return copy;
                }
                case JsonValue v when v.TryGetValue(out string? s) && s is not null:
                {
                    // Syntax the model must see exactly: ending predicates (ids and flags made neutral).
                    if (key == "predicate") return Flags(IdPattern.Replace(s, Neutral));
                    if (!s.Contains(' '))
                    {
                        if (key is "home_zone_id" or "zone_id" || (key == "id" && parent == "zones")) return Local(s, "zone");
                        if (key == "id" && !s.Contains(':')) return Local(s, parent.Length > 0 ? parent[..1] : "x");
                        if (key == "element" && s.Contains(':')) return s[..s.IndexOf(':')] + ":<row id from the hand>";
                        if (key == "tone") return "<one of the hand's tones, copied exactly as the hand words it>";
                        if (key is "occupation" or "never_says" or "key_terms" or "tags" or "epithet" || (key == "kind" && parent is "factions" or "items"))
                            return $"<{key.Replace('_', ' ')}: a word or two of your own>";
                        return IdPattern.Replace(s, Neutral);
                    }
                    // Prose: keep its length and the name tokens it uses, drop the words.
                    int words = s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                    var tokens = Token.Matches(s).Select(m => IdPattern.Replace(m.Value, Neutral)).Distinct().Take(2).ToList();
                    var sb = new StringBuilder("<").Append(key.Replace('_', ' ')).Append(": about ").Append(Math.Max(3, (words + 2) / 5 * 5)).Append(" words of your own");
                    if (tokens.Count > 0) sb.Append(", naming people and places only by tokens like ").Append(string.Join(" ", tokens));
                    return sb.Append('>').ToString();
                }
                default:
                    return node?.DeepClone();
            }
        }
        return Walk(root, "", "")!.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = false });
    }
}
