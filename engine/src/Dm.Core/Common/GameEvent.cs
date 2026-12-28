using System.Text.Json.Nodes;

namespace Dm.Core.Common;

/// <summary>
/// Something that happened and was committed. Events are the only channel from the headless engine to
/// presentation (animation, sound, log) and to the campaign transcript. They are append-only.
/// <see cref="Type"/> is a dotted key (see each module's *Events static class); <see cref="Data"/> carries
/// the documented fields of that type. <see cref="Text"/> is a short neutral English description usable
/// as a log line when no narration exists.
/// </summary>
public sealed class GameEvent
{
    public long Seq { get; set; }
    public string Type { get; set; } = "";
    public string? ActorId { get; set; }
    public string? TargetId { get; set; }
    public string Text { get; set; } = "";
    public JsonObject Data { get; set; } = new();
    /// <summary>In-world time in minutes when it happened.</summary>
    public long WorldMinutes { get; set; }
    /// <summary>False for facts the player must not see yet (hidden rolls, DM-only bookkeeping).</summary>
    public bool Public { get; set; } = true;

    public GameEvent() { }

    public GameEvent(string type, string text, string? actorId = null, string? targetId = null)
    {
        Type = type;
        Text = text;
        ActorId = actorId;
        TargetId = targetId;
    }

    public GameEvent With(string key, JsonNode? value)
    {
        Data[key] = value;
        return this;
    }

    public GameEvent With<T>(string key, T value)
    {
        Data[key] = System.Text.Json.JsonSerializer.SerializeToNode(value, Json.Options);
        return this;
    }

    public T? Get<T>(string key) =>
        Data.TryGetPropertyValue(key, out var node) && node is not null
            ? System.Text.Json.JsonSerializer.Deserialize<T>(node, Json.Options)
            : default;
}
