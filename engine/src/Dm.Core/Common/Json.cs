using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dm.Core.Common;

/// <summary>
/// One JSON convention for saves, data packs and model I/O: snake_case properties, string enums in
/// snake_case, nulls omitted. Data files may contain comments and trailing commas.
/// </summary>
public static class Json
{
    public static readonly JsonSerializerOptions Options = Create(indented: false);
    public static readonly JsonSerializerOptions Indented = Create(indented: true);

    private static JsonSerializerOptions Create(bool indented)
    {
        var o = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = null,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            PropertyNameCaseInsensitive = true,
            WriteIndented = indented,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            NumberHandling = JsonNumberHandling.AllowReadingFromString,
        };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower, allowIntegerValues: true));
        return o;
    }

    public static string Serialize<T>(T value, bool indented = false) =>
        JsonSerializer.Serialize(value, indented ? Indented : Options);

    public static T Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException($"JSON for {typeof(T).Name} was null.");

    public static T? TryDeserialize<T>(string json, out string? error) where T : class
    {
        try
        {
            error = null;
            return JsonSerializer.Deserialize<T>(json, Options);
        }
        catch (JsonException e)
        {
            error = e.Message;
            return null;
        }
    }

    public static T Clone<T>(T value) => Deserialize<T>(Serialize(value));
}
