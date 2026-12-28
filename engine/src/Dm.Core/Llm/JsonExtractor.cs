using System.Text;
using System.Text.Json;

namespace Dm.Core.Llm;

/// <summary>Finds the first balanced JSON object (or array) in model text. Tolerates prose and code fences.</summary>
public static class JsonExtractor
{
    /// <summary>Returns the first substring that starts at '{' and parses as a JSON object.</summary>
    public static bool TryExtractObject(string? text, out JsonElement element) => TryExtract(text, '{', out element);

    public static bool TryExtractArray(string? text, out JsonElement element) => TryExtract(text, '[', out element);

    private static bool TryExtract(string? text, char open, out JsonElement element)
    {
        element = default;
        if (string.IsNullOrEmpty(text)) return false;

        for (var start = text.IndexOf(open); start >= 0; start = text.IndexOf(open, start + 1))
        {
            var end = FindBalancedEnd(text, start);
            if (end < 0) continue;
            try
            {
                using var doc = JsonDocument.Parse(text.AsMemory(start, end - start + 1));
                element = doc.RootElement.Clone();
                return true;
            }
            catch (JsonException)
            {
                // Not JSON after all (e.g. "{like this}" in prose). Try the next opening bracket.
            }
        }
        return false;
    }

    /// <summary>Index of the bracket that closes the one at <paramref name="start"/>, or -1. String-aware.</summary>
    private static int FindBalancedEnd(string text, int start)
    {
        var depth = 0;
        var inString = false;
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (inString)
            {
                if (c == '\\') i++;
                else if (c == '"') inString = false;
                continue;
            }
            switch (c)
            {
                case '"': inString = true; break;
                case '{' or '[': depth++; break;
                case '}' or ']':
                    depth--;
                    if (depth == 0) return i;
                    if (depth < 0) return -1;
                    break;
            }
        }
        return -1;
    }
}

/// <summary>Reads from a JSON document that is still being streamed.</summary>
public static class PartialJson
{
    /// <summary>
    /// Returns the decoded value so far of a top-level string property in an incomplete JSON object, or null
    /// when the property has not started. Meant for showing narration while the rest of a plan is generated.
    /// </summary>
    public static string? ReadStringField(string partialJson, string property)
    {
        var depth = 0;
        var i = 0;
        var n = partialJson.Length;
        while (i < n)
        {
            var c = partialJson[i];
            if (c == '{' || c == '[') { depth++; i++; continue; }
            if (c == '}' || c == ']') { depth--; i++; continue; }
            if (c != '"') { i++; continue; }

            var s = ReadString(partialJson, i, out var next, out var closed);
            if (!closed) return null; // an unfinished key or an unfinished value of another property
            i = next;
            if (depth != 1) continue;

            var j = i;
            while (j < n && char.IsWhiteSpace(partialJson[j])) j++;
            if (j >= n || partialJson[j] != ':') continue; // it was a value, not a key
            j++;
            while (j < n && char.IsWhiteSpace(partialJson[j])) j++;
            if (s != property) { i = j; continue; }
            if (j >= n || partialJson[j] != '"') return j >= n ? "" : null;
            return ReadString(partialJson, j, out _, out _);
        }
        return null;
    }

    private static string ReadString(string text, int quote, out int next, out bool closed)
    {
        var sb = new StringBuilder();
        var i = quote + 1;
        closed = false;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '"') { closed = true; i++; break; }
            if (c != '\\') { sb.Append(c); i++; continue; }
            if (i + 1 >= text.Length) break; // escape cut in half
            var e = text[i + 1];
            if (e == 'u')
            {
                if (i + 6 > text.Length) break;
                if (ushort.TryParse(text.AsSpan(i + 2, 4), System.Globalization.NumberStyles.HexNumber, null, out var code))
                    sb.Append((char)code);
                i += 6;
                continue;
            }
            sb.Append(e switch { 'n' => '\n', 't' => '\t', 'r' => '\r', 'b' => '\b', 'f' => '\f', _ => e });
            i += 2;
        }
        next = i;
        return sb.ToString();
    }
}
