using System.Text.Json;

namespace Dm.Core.Llm;

/// <summary>Why a model call failed. <see cref="None"/> means success.</summary>
public enum ModelErrorKind
{
    None = 0,
    /// <summary>The provider executable or server is not present on this machine.</summary>
    NotInstalled,
    /// <summary>The Claude CLI has no usable login.</summary>
    NotLoggedIn,
    /// <summary>Rate limited, overloaded, or the subscription usage limit was reached.</summary>
    RateLimited,
    Timeout,
    /// <summary>The answer was produced but is not valid JSON for the requested schema.</summary>
    SchemaFailure,
    /// <summary>Server down, connection refused, 5xx.</summary>
    Unavailable,
    /// <summary>The server is up but does not have the requested model.</summary>
    ModelMissing,
    Other,
}

public enum SchemaMode
{
    /// <summary>Native enforcement where the provider has it (Claude --json-schema, Ollama format).</summary>
    Auto = 0,
    Native,
    /// <summary>
    /// The schema is appended to the prompt as text and the answer is checked by <see cref="JsonSchemaValidator"/>.
    /// For Claude this avoids the StructuredOutput tool call, which is what lets Haiku answer without thinking.
    /// </summary>
    Prompt,
}

/// <summary>
/// One stateless request. The engine sends the complete context every time; providers keep no conversation.
/// Order content stable → volatile so prompt caches (Claude prefix cache, Ollama KV cache) can reuse the
/// front: <see cref="System"/>, then <see cref="StablePrefix"/> blocks, then <see cref="User"/>.
/// </summary>
public sealed record ModelRequest
{
    /// <summary>Routing key and log label, e.g. "dm_turn", "bible", "npc_minor", "summary", "critic".</summary>
    public string Role { get; init; } = "dm_turn";

    public string System { get; init; } = "";

    /// <summary>
    /// Optional blocks that change rarely (DM modules, bible digest), ordered most stable first. They are
    /// appended to the system prompt, byte for byte, separated by a blank line. Never put timestamps here.
    /// </summary>
    public IReadOnlyList<string> StablePrefix { get; init; } = [];

    /// <summary>The volatile packet for this turn.</summary>
    public string User { get; init; } = "";

    /// <summary>JSON Schema text. When set, the response must carry <see cref="ModelResponse.Structured"/>.</summary>
    public string? JsonSchema { get; init; }

    /// <summary>Honoured by Ollama (num_predict). The Claude CLI has no such flag: state length in the prompt.</summary>
    public int MaxOutputTokens { get; init; } = 1024;

    /// <summary>Honoured by Ollama. The Claude CLI has no temperature flag.</summary>
    public double? Temperature { get; init; }

    /// <summary>Claude only: low | medium | high | xhigh | max. Null lets the route or the provider decide.</summary>
    public string? Effort { get; init; }

    /// <summary>Provider-specific model name. Normally filled in by <see cref="ModelRouter"/> from the route.</summary>
    public string? Model { get; init; }

    /// <summary>
    /// False asks the provider to skip hidden reasoning (Ollama think:false; Claude MAX_THINKING_TOKENS=0, which
    /// was only observed to work for Haiku without a native schema). Null: off for Ollama, provider default for Claude.
    /// </summary>
    public bool? Thinking { get; init; }

    /// <summary>How the schema is enforced. See <see cref="Llm.SchemaMode"/>.</summary>
    public SchemaMode SchemaMode { get; init; } = SchemaMode.Auto;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(90);

    /// <summary>
    /// Set when this call continues the DM's own conversation. Only the Claude CLI keeps one; every other provider, and Claude itself
    /// when that conversation is gone, answers from <see cref="User"/>, which always carries the whole packet.
    /// </summary>
    public TableSeat? Seat { get; init; }

    /// <summary>System prompt plus stable prefix, exactly as providers send it.</summary>
    public string ComposeSystem() =>
        StablePrefix.Count == 0 ? System : string.Join("\n\n", new[] { System }.Concat(StablePrefix).Where(s => s.Length > 0));
}

/// <summary>A place in a kept conversation. Every call forks: the conversation it continues is never changed by it.</summary>
/// <param name="ResumeId">The conversation to continue; null starts one.</param>
/// <param name="System">The same system prompt for every call of the conversation, whatever its task, so that the cache holds.</param>
/// <param name="User">What this call adds. The answer format is in it.</param>
/// <param name="FreshUser">The whole packet, for starting anew when <paramref name="ResumeId"/> can no longer be opened.</param>
/// <param name="ToolsUrl">Where this call finds the engine's read-only tools (MCP over loopback HTTP); null: it has none.</param>
public sealed record TableSeat(string? ResumeId, string System, string User, string FreshUser, string? ToolsUrl = null);

public sealed record ModelUsage
{
    /// <summary>Uncached input tokens.</summary>
    public int InputTokens { get; init; }
    public int OutputTokens { get; init; }
    public int CacheReadTokens { get; init; }
    public int CacheCreationTokens { get; init; }
    /// <summary>Part of <see cref="OutputTokens"/> spent on hidden reasoning, when the provider reports it.</summary>
    public int ThinkingTokens { get; init; }

    public static readonly ModelUsage Empty = new();
}

public sealed record ModelResponse
{
    public string Text { get; init; } = "";
    /// <summary>The parsed, schema-checked JSON when the request carried a schema and the call succeeded.</summary>
    public JsonElement? Structured { get; init; }
    public ModelUsage Usage { get; init; } = ModelUsage.Empty;
    /// <summary>Wall time measured by the caller side, including process start or HTTP round trip.</summary>
    public TimeSpan Latency { get; init; }
    /// <summary>Time the provider itself reports (Claude duration_api_ms, Ollama total_duration), if any.</summary>
    public TimeSpan? ProviderLatency { get; init; }
    /// <summary>Time until the first streamed delta, when the call was streamed.</summary>
    public TimeSpan? TimeToFirstToken { get; init; }
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    /// <summary>True when an earlier provider in the route failed or was skipped and this one answered.</summary>
    public bool FromFallback { get; init; }
    public ModelErrorKind ErrorKind { get; init; }
    public string? Error { get; init; }
    /// <summary>When a rate-limited provider said it may be used again, if it said so.</summary>
    public DateTimeOffset? RetryAt { get; init; }
    /// <summary>Set by <see cref="ModelRouter"/>: the failed or skipped providers before this response.</summary>
    public IReadOnlyList<ProviderAttempt> Attempts { get; init; } = [];

    /// <summary>The conversation this answer ends, when the request had a <see cref="ModelRequest.Seat"/>.</summary>
    public string? SessionId { get; init; }
    /// <summary>What the last step of the answer was shown, in tokens. <see cref="Usage"/> adds up every step of an answer that used tools.</summary>
    public int PromptTokens { get; init; }
    /// <summary>The conversation asked for was gone and a new one was begun from the whole packet.</summary>
    public bool SeatRenewed { get; init; }

    public bool Ok => ErrorKind == ModelErrorKind.None;

    public static ModelResponse Failure(string provider, string model, ModelErrorKind kind, string error, TimeSpan latency = default) =>
        new() { Provider = provider, Model = model, ErrorKind = kind, Error = error, Latency = latency };
}

public sealed record ProviderAttempt(string Provider, string Model, ModelErrorKind ErrorKind, string? Error, bool SkippedByBreaker);

/// <summary>A streamed piece. Exactly one chunk, the last, carries <see cref="Final"/>.</summary>
public sealed record ModelChunk
{
    /// <summary>
    /// New text. With a JSON schema this is a fragment of the JSON document, in order; use
    /// <see cref="PartialJson.ReadStringField"/> to show a field such as the narration while it grows.
    /// </summary>
    public string? TextDelta { get; init; }
    public ModelResponse? Final { get; init; }
    /// <summary>Set by the router on the first chunk that comes from a fallback provider.</summary>
    public bool FromFallback { get; init; }
}

public interface IChatModel
{
    /// <summary>Provider name used in routes and logs ("claude", "ollama", "scripted").</summary>
    string Provider { get; }

    /// <summary>Never throws for provider failures; inspect <see cref="ModelResponse.ErrorKind"/>. Cancellation throws.</summary>
    Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct = default);

    /// <summary>Yields text deltas, then one final chunk with the complete <see cref="ModelResponse"/>.</summary>
    IAsyncEnumerable<ModelChunk> StreamAsync(ModelRequest request, CancellationToken ct = default);
}

public interface IEmbedder
{
    string Model { get; }

    /// <summary>One vector per input text, in order. Throws <see cref="ModelCallException"/> on failure.</summary>
    Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
}

public sealed class ModelCallException(ModelErrorKind kind, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public ModelErrorKind Kind { get; } = kind;
}
