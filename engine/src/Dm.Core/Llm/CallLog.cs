using System.Security.Cryptography;
using System.Text;

namespace Dm.Core.Llm;

/// <summary>One model call, for the host to persist. Carries hashes, never prompt or answer text.</summary>
public sealed record ModelCallRecord
{
    public DateTimeOffset At { get; init; }
    public string Role { get; init; } = "";
    public string Provider { get; init; } = "";
    public string Model { get; init; } = "";
    public long LatencyMs { get; init; }
    public long? ProviderLatencyMs { get; init; }
    public long? TimeToFirstTokenMs { get; init; }
    public int InputTokens { get; init; }
    public int OutputTokens { get; init; }
    public int CacheReadTokens { get; init; }
    public int CacheCreationTokens { get; init; }
    public bool Ok { get; init; }
    public ModelErrorKind ErrorKind { get; init; }
    /// <summary>Provider error message, truncated. Provider messages do not contain the prompt.</summary>
    public string? Error { get; init; }
    /// <summary>SHA-256 over system, stable prefix, user packet and schema.</summary>
    public string PromptHash { get; init; } = "";
    /// <summary>SHA-256 over system and stable prefix only; equal hashes across turns mean a cacheable prefix.</summary>
    public string PrefixHash { get; init; } = "";
    public bool FromFallback { get; init; }
    public bool Streamed { get; init; }
    public bool Structured { get; init; }
}

public interface ICallLogSink
{
    /// <summary>Must be cheap and must not throw; it is called on the model call path.</summary>
    void Append(ModelCallRecord record);
}

public sealed class NullCallLog : ICallLogSink
{
    public static readonly NullCallLog Instance = new();
    public void Append(ModelCallRecord record) { }
}

public sealed class InMemoryCallLog : ICallLogSink
{
    private readonly List<ModelCallRecord> _records = [];
    public void Append(ModelCallRecord record) { lock (_records) _records.Add(record); }
    public IReadOnlyList<ModelCallRecord> Records { get { lock (_records) return _records.ToArray(); } }
}

public static class PromptHash
{
    public static string Full(ModelRequest r) => Hash(r.ComposeSystem(), r.User, r.JsonSchema ?? "");
    public static string Prefix(ModelRequest r) => Hash(r.ComposeSystem());

    private static string Hash(params string[] parts)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var p in parts)
        {
            sha.AppendData(Encoding.UTF8.GetBytes(p));
            sha.AppendData([0x1f]); // unit separator so ("ab","c") != ("a","bc")
        }
        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    public static ModelCallRecord ToRecord(ModelRequest request, ModelResponse response, DateTimeOffset at, bool streamed) => new()
    {
        At = at,
        Role = request.Role,
        Provider = response.Provider,
        Model = response.Model,
        LatencyMs = (long)response.Latency.TotalMilliseconds,
        ProviderLatencyMs = response.ProviderLatency is { } p ? (long)p.TotalMilliseconds : null,
        TimeToFirstTokenMs = response.TimeToFirstToken is { } t ? (long)t.TotalMilliseconds : null,
        InputTokens = response.Usage.InputTokens,
        OutputTokens = response.Usage.OutputTokens,
        CacheReadTokens = response.Usage.CacheReadTokens,
        CacheCreationTokens = response.Usage.CacheCreationTokens,
        Ok = response.Ok,
        ErrorKind = response.ErrorKind,
        Error = response.Error is { Length: > 300 } e ? e[..300] : response.Error,
        PromptHash = Full(request),
        PrefixHash = Prefix(request),
        FromFallback = response.FromFallback,
        Streamed = streamed,
        Structured = request.JsonSchema is not null,
    };
}
