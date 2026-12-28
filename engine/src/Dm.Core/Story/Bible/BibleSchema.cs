using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dm.Core.World;

namespace Dm.Core.Story.Bible;

/// <summary>
/// JSON Schema for the model-written part of <see cref="AdventureBible"/>, generated from the C# types so
/// it cannot drift. It stays inside what schema-constrained decoding supports: no recursion, no numeric or
/// length constraints, every object closed (<c>additionalProperties: false</c>) with all properties required,
/// optional values expressed as nullable types. Engine-owned properties (names, ids of the campaign) are omitted.
/// </summary>
public static class BibleSchema
{
    private static readonly Lazy<string> Cached = new(() => Generate(typeof(AdventureBible)).ToJsonString(Dm.Core.Common.Json.Indented));

    /// <summary>The schema as indented JSON text.</summary>
    public static string Json => Cached.Value;

    /// <summary>Properties of foreign types the engine fills itself.</summary>
    private static readonly Dictionary<Type, HashSet<string>> Skipped = new()
    {
        [typeof(LocationSpec)] = new() { nameof(LocationSpec.Id), nameof(LocationSpec.Name), nameof(LocationSpec.Exits) },
    };

    public static JsonObject Generate(Type root)
    {
        var schema = ForType(root, 0);
        schema["$schema"] = "https://json-schema.org/draft/2020-12/schema";
        schema["title"] = "AdventureBible";
        return schema;
    }

    /// <summary>Greatest object nesting depth of the schema (root = 1). Kept for a test that guards against growth.</summary>
    public static int Depth(JsonNode? node)
    {
        if (node is JsonObject o)
        {
            int inner = 0;
            if (o["properties"] is JsonObject props) foreach (var p in props) inner = Math.Max(inner, Depth(p.Value));
            if (o["items"] is { } items) inner = Math.Max(inner, Depth(items));
            return (o["properties"] is not null ? 1 : 0) + inner;
        }
        return 0;
    }

    private static JsonObject ForType(Type type, int depth)
    {
        if (depth > 8) throw new InvalidOperationException($"Bible schema is too deep at {type.Name}; constrained decoding needs a shallow, non-recursive schema.");
        var underlying = Nullable.GetUnderlyingType(type);
        if (underlying is not null) type = underlying;
        if (type == typeof(string)) return new JsonObject { ["type"] = "string" };
        if (type == typeof(bool)) return new JsonObject { ["type"] = "boolean" };
        if (type == typeof(int) || type == typeof(long)) return new JsonObject { ["type"] = "integer" };
        if (type == typeof(double) || type == typeof(float)) return new JsonObject { ["type"] = "number" };
        if (type.IsEnum)
        {
            var values = new JsonArray();
            foreach (var name in Enum.GetNames(type)) values.Add(JsonNamingPolicy.SnakeCaseLower.ConvertName(name));
            return new JsonObject { ["type"] = "string", ["enum"] = values };
        }
        if (type.IsGenericType && typeof(IEnumerable).IsAssignableFrom(type) && type.GetGenericArguments().Length == 1)
            return new JsonObject { ["type"] = "array", ["items"] = ForType(type.GetGenericArguments()[0], depth + 1) };

        var props = new JsonObject();
        var required = new JsonArray();
        var nullability = new NullabilityInfoContext();
        Skipped.TryGetValue(type, out var skip);
        foreach (var p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!p.CanRead || !p.CanWrite || p.GetIndexParameters().Length > 0) continue;
            if (p.GetCustomAttribute<EngineOwnedAttribute>() is not null) continue;
            if (p.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>() is not null) continue;
            if (skip is not null && skip.Contains(p.Name)) continue;
            if (typeof(IDictionary).IsAssignableFrom(p.PropertyType)) continue;
            var node = ForType(p.PropertyType, depth + 1);
            if (p.GetCustomAttribute<OneOfAttribute>() is { } oneOf)
            {
                var values = new JsonArray();
                foreach (var v in oneOf.Values) values.Add(v);
                node["enum"] = values;
            }
            bool nullable = Nullable.GetUnderlyingType(p.PropertyType) is not null
                || (!p.PropertyType.IsValueType && nullability.Create(p).WriteState == NullabilityState.Nullable);
            if (nullable && node["type"] is JsonValue t)
            {
                node["type"] = new JsonArray(t.GetValue<string>(), "null");
                if (node["enum"] is JsonArray e) e.Add(null);
            }
            if (p.GetCustomAttribute<DescribeAttribute>() is { } d) node["description"] = d.Text;
            string name = JsonNamingPolicy.SnakeCaseLower.ConvertName(p.Name);
            props[name] = node;
            required.Add(name);
        }
        return new JsonObject { ["type"] = "object", ["properties"] = props, ["required"] = required, ["additionalProperties"] = false };
    }
}
