using System.Text.Json;

namespace Dm.Core.Llm;

/// <summary>
/// A deliberately small, strict JSON Schema subset: type (string or array of strings), properties, required,
/// additionalProperties (bool or schema), enum, const, items, minItems/maxItems, minimum/maximum,
/// minLength/maxLength. Any other keyword that would constrain values is reported by
/// <see cref="UnsupportedKeywords"/> instead of being silently ignored.
/// </summary>
public static class JsonSchemaValidator
{
    private static readonly HashSet<string> Supported =
    [
        "type", "properties", "required", "additionalProperties", "enum", "const", "items", "minItems", "maxItems",
        "minimum", "maximum", "minLength", "maxLength",
    ];

    private static readonly HashSet<string> Annotations = ["title", "description", "$schema", "$id", "default", "examples"];

    /// <summary>Returns the problems found; an empty list means the instance conforms.</summary>
    public static IReadOnlyList<string> Validate(JsonElement instance, JsonElement schema)
    {
        var problems = new List<string>();
        Check(instance, schema, "$", problems);
        return problems;
    }

    public static IReadOnlyList<string> Validate(JsonElement instance, string schemaJson)
    {
        using var doc = JsonDocument.Parse(schemaJson);
        return Validate(instance, doc.RootElement);
    }

    /// <summary>Schema keywords this validator does not enforce (with their paths), so authors notice.</summary>
    public static IReadOnlyList<string> UnsupportedKeywords(string schemaJson)
    {
        using var doc = JsonDocument.Parse(schemaJson);
        var found = new List<string>();
        Walk(doc.RootElement, "$", found);
        return found;

        static void Walk(JsonElement schema, string path, List<string> found)
        {
            if (schema.ValueKind != JsonValueKind.Object) return;
            foreach (var p in schema.EnumerateObject())
            {
                if (!Supported.Contains(p.Name) && !Annotations.Contains(p.Name)) found.Add($"{path}: {p.Name}");
                if (p.Name == "properties" && p.Value.ValueKind == JsonValueKind.Object)
                    foreach (var child in p.Value.EnumerateObject()) Walk(child.Value, $"{path}.{child.Name}", found);
                else if (p.Name is "items" or "additionalProperties") Walk(p.Value, $"{path}[{p.Name}]", found);
            }
        }
    }

    private static void Check(JsonElement value, JsonElement schema, string path, List<string> problems)
    {
        if (schema.ValueKind == JsonValueKind.True) return;
        if (schema.ValueKind == JsonValueKind.False) { problems.Add($"{path}: not allowed"); return; }
        if (schema.ValueKind != JsonValueKind.Object) return;

        if (schema.TryGetProperty("type", out var type) && !MatchesType(value, type))
        {
            problems.Add($"{path}: expected {TypeText(type)}, got {KindText(value)}");
            return; // further checks would only add noise
        }

        if (schema.TryGetProperty("enum", out var en) && en.ValueKind == JsonValueKind.Array &&
            !en.EnumerateArray().Any(e => JsonEquals(e, value)))
            problems.Add($"{path}: {Short(value)} is not one of [{string.Join(", ", en.EnumerateArray().Select(Short))}]");

        if (schema.TryGetProperty("const", out var c) && !JsonEquals(c, value))
            problems.Add($"{path}: must be {Short(c)}");

        switch (value.ValueKind)
        {
            case JsonValueKind.Object: CheckObject(value, schema, path, problems); break;
            case JsonValueKind.Array: CheckArray(value, schema, path, problems); break;
            case JsonValueKind.Number:
                var n = value.GetDouble();
                if (TryNumber(schema, "minimum", out var min) && n < min) problems.Add($"{path}: {Short(value)} is less than minimum {min}");
                if (TryNumber(schema, "maximum", out var max) && n > max) problems.Add($"{path}: {Short(value)} is greater than maximum {max}");
                break;
            case JsonValueKind.String:
                var len = new System.Globalization.StringInfo(value.GetString()!).LengthInTextElements;
                if (TryNumber(schema, "minLength", out var minLen) && len < minLen) problems.Add($"{path}: string shorter than {minLen}");
                if (TryNumber(schema, "maxLength", out var maxLen) && len > maxLen) problems.Add($"{path}: string longer than {maxLen}");
                break;
        }
    }

    private static void CheckObject(JsonElement value, JsonElement schema, string path, List<string> problems)
    {
        if (schema.TryGetProperty("required", out var required) && required.ValueKind == JsonValueKind.Array)
            foreach (var r in required.EnumerateArray())
                if (r.ValueKind == JsonValueKind.String && !value.TryGetProperty(r.GetString()!, out _))
                    problems.Add($"{path}: missing required property \"{r.GetString()}\"");

        var hasProps = schema.TryGetProperty("properties", out var props) && props.ValueKind == JsonValueKind.Object;
        var hasAdditional = schema.TryGetProperty("additionalProperties", out var additional);

        foreach (var member in value.EnumerateObject())
        {
            var childPath = $"{path}.{member.Name}";
            if (hasProps && props.TryGetProperty(member.Name, out var sub)) Check(member.Value, sub, childPath, problems);
            else if (hasAdditional)
            {
                if (additional.ValueKind == JsonValueKind.False) problems.Add($"{childPath}: unexpected property");
                else Check(member.Value, additional, childPath, problems);
            }
        }
    }

    private static void CheckArray(JsonElement value, JsonElement schema, string path, List<string> problems)
    {
        var count = value.GetArrayLength();
        if (TryNumber(schema, "minItems", out var min) && count < min) problems.Add($"{path}: needs at least {min} items, has {count}");
        if (TryNumber(schema, "maxItems", out var max) && count > max) problems.Add($"{path}: allows at most {max} items, has {count}");
        if (!schema.TryGetProperty("items", out var items)) return;
        var i = 0;
        foreach (var item in value.EnumerateArray()) Check(item, items, $"{path}[{i++}]", problems);
    }

    private static bool MatchesType(JsonElement value, JsonElement type) => type.ValueKind switch
    {
        JsonValueKind.String => MatchesTypeName(value, type.GetString()!),
        JsonValueKind.Array => type.EnumerateArray().Any(t => t.ValueKind == JsonValueKind.String && MatchesTypeName(value, t.GetString()!)),
        _ => true,
    };

    private static bool MatchesTypeName(JsonElement value, string name) => name switch
    {
        "object" => value.ValueKind == JsonValueKind.Object,
        "array" => value.ValueKind == JsonValueKind.Array,
        "string" => value.ValueKind == JsonValueKind.String,
        "boolean" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "null" => value.ValueKind == JsonValueKind.Null,
        "number" => value.ValueKind == JsonValueKind.Number,
        "integer" => value.ValueKind == JsonValueKind.Number && IsInteger(value),
        _ => false,
    };

    private static bool IsInteger(JsonElement value) =>
        value.TryGetInt64(out _) || (value.TryGetDouble(out var d) && Math.Floor(d) == d && !double.IsInfinity(d));

    private static bool TryNumber(JsonElement schema, string name, out double number)
    {
        number = 0;
        return schema.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Number && e.TryGetDouble(out number);
    }

    private static bool JsonEquals(JsonElement a, JsonElement b)
    {
        if (a.ValueKind == JsonValueKind.Number && b.ValueKind == JsonValueKind.Number) return a.GetDouble() == b.GetDouble();
        if (a.ValueKind != b.ValueKind) return false;
        return a.ValueKind switch
        {
            JsonValueKind.String => a.GetString() == b.GetString(),
            JsonValueKind.Array => a.GetArrayLength() == b.GetArrayLength() &&
                                   a.EnumerateArray().Zip(b.EnumerateArray()).All(p => JsonEquals(p.First, p.Second)),
            JsonValueKind.Object => a.EnumerateObject().Count() == b.EnumerateObject().Count() &&
                                    a.EnumerateObject().All(p => b.TryGetProperty(p.Name, out var o) && JsonEquals(p.Value, o)),
            _ => true,
        };
    }

    private static string TypeText(JsonElement type) =>
        type.ValueKind == JsonValueKind.Array ? string.Join(" or ", type.EnumerateArray().Select(t => t.ToString())) : type.ToString();

    private static string KindText(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => "boolean",
        JsonValueKind.Number => IsInteger(v) ? "integer" : "number",
        _ => v.ValueKind.ToString().ToLowerInvariant(),
    };

    private static string Short(JsonElement v)
    {
        var raw = v.GetRawText();
        return raw.Length <= 60 ? raw : raw[..57] + "...";
    }
}

/// <summary>Shared post-processing: turn provider text into a schema-checked <see cref="ModelResponse"/>.</summary>
public static class StructuredOutput
{
    /// <summary>
    /// When the request has a schema: take <paramref name="native"/> if the provider returned parsed JSON,
    /// else extract the first object from the text; validate; on any problem return a SchemaFailure response
    /// that still carries the text so a repair prompt can quote it.
    /// </summary>
    public static ModelResponse Finish(ModelRequest request, ModelResponse response, JsonElement? native = null)
    {
        if (!response.Ok || request.JsonSchema is null) return response;

        JsonElement value;
        if (native is { } n) value = n;
        else if (!JsonExtractor.TryExtractObject(response.Text, out value))
            return response with { ErrorKind = ModelErrorKind.SchemaFailure, Error = "No JSON object found in the answer." };

        IReadOnlyList<string> problems;
        try { problems = JsonSchemaValidator.Validate(value, request.JsonSchema); }
        catch (JsonException e) { return response with { ErrorKind = ModelErrorKind.Other, Error = "The request's JSON schema is not valid JSON: " + e.Message }; }

        return problems.Count == 0
            ? response with { Structured = value }
            : response with { Structured = null, ErrorKind = ModelErrorKind.SchemaFailure, Error = "Schema problems: " + string.Join("; ", problems) };
    }
}
