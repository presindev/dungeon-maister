using System.Runtime.CompilerServices;
using Dm.Core.Common;

namespace Dm.Core.Llm;

/// <summary>One provider in a role's chain. Unset fields leave the request's own value in place.</summary>
public sealed record RouteStep
{
    public string Provider { get; init; } = "";
    public string? Model { get; init; }
    public string? Effort { get; init; }
    public bool? Thinking { get; init; }
    public SchemaMode? SchemaMode { get; init; }
    public double? TimeoutS { get; init; }
    public int? MaxOutputTokens { get; init; }
    public double? Temperature { get; init; }

    public string Key => $"{Provider}:{Model}";

    public ModelRequest Apply(ModelRequest r) => r with
    {
        Model = Model ?? r.Model,
        Effort = Effort ?? r.Effort,
        Thinking = Thinking ?? r.Thinking,
        SchemaMode = SchemaMode ?? r.SchemaMode,
        Timeout = TimeoutS is { } t ? TimeSpan.FromSeconds(t) : r.Timeout,
        MaxOutputTokens = MaxOutputTokens ?? r.MaxOutputTokens,
        Temperature = Temperature ?? r.Temperature,
    };
}

/// <summary>Cooldowns, in seconds, before a failed provider is tried again.</summary>
public sealed record BreakerConfig
{
    public double RateLimitedS { get; init; } = 300;
    /// <summary>Upper bound when the provider itself names a reset time.</summary>
    public double RateLimitedMaxS { get; init; } = 6 * 3600;
    public double NotInstalledS { get; init; } = 600;
    public double NotLoggedInS { get; init; } = 300;
    public double UnavailableS { get; init; } = 30;
    public double ModelMissingS { get; init; } = 600;
    public double TimeoutS { get; init; } = 60;
    /// <summary>Consecutive timeouts of one provider:model before it is put on cooldown.</summary>
    public int TimeoutsToOpen { get; init; } = 2;
    public double OtherS { get; init; } = 0;
}

public sealed record ModelRoutingConfig
{
    public int Version { get; init; } = 1;
    /// <summary>Role → providers in order of preference.</summary>
    public Dictionary<string, List<RouteStep>> Roles { get; init; } = new();
    /// <summary>Used when a request's role has no entry.</summary>
    public string DefaultRole { get; init; } = "dm_turn";
    public RouteStep? Embeddings { get; init; }
    public BreakerConfig Breaker { get; init; } = new();
    public ClaudeCliOptions Claude { get; init; } = new();
    public OllamaOptions Ollama { get; init; } = new();

    public static ModelRoutingConfig Parse(string json) => Json.Deserialize<ModelRoutingConfig>(json);
    public static ModelRoutingConfig Load(string path) => Parse(File.ReadAllText(path));
}

/// <summary>What the UI needs to say "the DM is resting".</summary>
public sealed record BreakerStatus(string Key, ModelErrorKind Reason, DateTimeOffset OpenUntil, string? Error);

/// <summary>
/// Sends each request down its role's provider chain. A provider that fails for an availability reason is
/// skipped in favour of the next one and put on a cooldown so it is not hammered; the answer is flagged
/// <see cref="ModelResponse.FromFallback"/>. A schema failure is returned as is (no fallback, no cooldown):
/// use <see cref="StructuredRepair.CompleteStructuredAsync{T}"/> to repair it.
/// </summary>
public sealed class ModelRouter : IChatModel
{
    private readonly ModelRoutingConfig _config;
    private readonly IReadOnlyDictionary<string, IChatModel> _providers;
    private readonly ICallLogSink _log;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, Breaker> _breakers = new();
    private readonly object _lock = new();

    private sealed class Breaker
    {
        public DateTimeOffset OpenUntil;
        public ModelErrorKind Reason;
        public string? Error;
        public int ConsecutiveTimeouts;
    }

    public ModelRouter(ModelRoutingConfig config, IReadOnlyDictionary<string, IChatModel> providers,
        ICallLogSink? log = null, TimeProvider? time = null)
    {
        _config = config;
        _providers = providers;
        _log = log ?? NullCallLog.Instance;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// The real providers from a config: Claude CLI and Ollama. The HttpClient needs an infinite timeout
    /// (request timeouts are per call); one is created when none is given.
    /// </summary>
    public static ModelRouter CreateDefault(ModelRoutingConfig config, ICallLogSink? log = null,
        HttpClient? http = null, IProcessRunner? runner = null)
    {
        http ??= new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var providers = new Dictionary<string, IChatModel>
        {
            [ClaudeCliModel.ProviderName] = new ClaudeCliModel(config.Claude, runner),
            [OllamaModel.ProviderName] = new OllamaModel(http, config.Ollama),
        };
        return new ModelRouter(config, providers, log);
    }

    public static IEmbedder CreateEmbedder(ModelRoutingConfig config, HttpClient? http = null) =>
        new OllamaEmbedder(http ?? new HttpClient { Timeout = Timeout.InfiniteTimeSpan }, config.Ollama, config.Embeddings?.Model);

    public string Provider => "router";

    public IReadOnlyList<RouteStep> RouteFor(string role) =>
        _config.Roles.TryGetValue(role, out var steps) ? steps
        : _config.Roles.TryGetValue(_config.DefaultRole, out var fallback) ? fallback
        : [];

    /// <summary>Providers currently on cooldown.</summary>
    public IReadOnlyList<BreakerStatus> OpenBreakers()
    {
        var now = _time.GetUtcNow();
        lock (_lock)
            return _breakers.Where(b => b.Value.OpenUntil > now)
                .Select(b => new BreakerStatus(b.Key, b.Value.Reason, b.Value.OpenUntil, b.Value.Error)).ToArray();
    }

    /// <summary>Forget all cooldowns, e.g. after the player logs in again or starts Ollama.</summary>
    public void ResetBreakers() { lock (_lock) _breakers.Clear(); }

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct = default)
    {
        var steps = RouteFor(request.Role);
        var attempts = new List<ProviderAttempt>();
        ModelResponse? last = null;

        for (var i = 0; i < steps.Count; i++)
        {
            if (Skip(steps[i], attempts) is not { } provider) continue;
            var stepRequest = steps[i].Apply(i == 0 ? request : request with { Seat = null });   // a stand-in has no part in the conversation
            var response = await provider.CompleteAsync(stepRequest, ct).ConfigureAwait(false);
            response = Finish(steps[i], i, stepRequest, response, attempts, streamed: false);
            if (response.Ok || response.ErrorKind == ModelErrorKind.SchemaFailure) return response;
            last = response;
        }
        return Exhausted(request, last, attempts);
    }

    public async IAsyncEnumerable<ModelChunk> StreamAsync(ModelRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var steps = RouteFor(request.Role);
        var attempts = new List<ProviderAttempt>();
        ModelResponse? last = null;

        for (var i = 0; i < steps.Count; i++)
        {
            if (Skip(steps[i], attempts) is not { } provider) continue;
            var stepRequest = steps[i].Apply(i == 0 ? request : request with { Seat = null });   // a stand-in has no part in the conversation
            var emitted = false;
            ModelResponse? final = null;
            await foreach (var chunk in provider.StreamAsync(stepRequest, ct).ConfigureAwait(false))
            {
                if (chunk.Final is { } f) { final = f; break; }
                if (chunk.TextDelta is not { Length: > 0 }) continue;
                yield return chunk with { FromFallback = i > 0 && !emitted };
                emitted = true;
            }
            final ??= ModelResponse.Failure(steps[i].Provider, steps[i].Model ?? "", ModelErrorKind.Other, "The provider stream ended without a final chunk.");
            final = Finish(steps[i], i, stepRequest, final, attempts, streamed: true);

            // Once text has reached the player there is no silent switch to another provider.
            if (final.Ok || final.ErrorKind == ModelErrorKind.SchemaFailure || emitted)
            {
                yield return new ModelChunk { Final = final };
                yield break;
            }
            last = final;
        }
        yield return new ModelChunk { Final = Exhausted(request, last, attempts) };
    }

    // ---------------------------------------------------------------- internals

    /// <summary>Returns the provider to call, or null after recording why the step is skipped.</summary>
    private IChatModel? Skip(RouteStep step, List<ProviderAttempt> attempts)
    {
        if (!_providers.TryGetValue(step.Provider, out var provider))
        {
            attempts.Add(new ProviderAttempt(step.Provider, step.Model ?? "", ModelErrorKind.NotInstalled, $"No provider named \"{step.Provider}\" is registered.", false));
            return null;
        }
        if (OpenBreaker(step) is { } open)
        {
            attempts.Add(new ProviderAttempt(step.Provider, step.Model ?? "", open.Reason, $"On cooldown until {open.OpenUntil:O}: {open.Error}", true));
            return null;
        }
        return provider;
    }

    private ModelResponse Finish(RouteStep step, int index, ModelRequest stepRequest, ModelResponse response,
        List<ProviderAttempt> attempts, bool streamed)
    {
        response = response with { FromFallback = index > 0, Attempts = attempts.ToArray() };
        Record(step, response);
        try { _log.Append(PromptHash.ToRecord(stepRequest, response, _time.GetUtcNow(), streamed)); }
        catch (Exception) { /* a broken log sink must not break the turn */ }
        if (!response.Ok) attempts.Add(new ProviderAttempt(response.Provider, response.Model, response.ErrorKind, response.Error, false));
        return response;
    }

    private ModelResponse Exhausted(ModelRequest request, ModelResponse? last, List<ProviderAttempt> attempts)
    {
        if (last is not null) return last with { Attempts = attempts.ToArray() };
        var why = attempts.Count == 0
            ? $"No route is configured for role \"{request.Role}\"."
            : "Every provider for this role is on cooldown or missing.";
        var kind = attempts.Count == 0 ? ModelErrorKind.Other : attempts[^1].ErrorKind;
        return new ModelResponse { Provider = Provider, ErrorKind = kind, Error = why, Attempts = attempts.ToArray(), FromFallback = attempts.Count > 0 };
    }

    private static bool PerModel(ModelErrorKind kind) =>
        kind is ModelErrorKind.RateLimited or ModelErrorKind.ModelMissing or ModelErrorKind.Timeout or ModelErrorKind.Other;

    private BreakerStatus? OpenBreaker(RouteStep step)
    {
        var now = _time.GetUtcNow();
        lock (_lock)
        {
            foreach (var key in new[] { step.Provider, step.Key })
                if (_breakers.TryGetValue(key, out var b) && b.OpenUntil > now)
                    return new BreakerStatus(key, b.Reason, b.OpenUntil, b.Error);
        }
        return null;
    }

    private void Record(RouteStep step, ModelResponse response)
    {
        var now = _time.GetUtcNow();
        var c = _config.Breaker;
        lock (_lock)
        {
            if (response.Ok || response.ErrorKind == ModelErrorKind.SchemaFailure)
            {
                // The provider answered: it is reachable and this model works.
                _breakers.Remove(step.Provider);
                _breakers.Remove(step.Key);
                return;
            }

            var key = PerModel(response.ErrorKind) ? step.Key : step.Provider;
            if (!_breakers.TryGetValue(key, out var b)) _breakers[key] = b = new Breaker();

            double seconds;
            switch (response.ErrorKind)
            {
                case ModelErrorKind.Timeout:
                    b.ConsecutiveTimeouts++;
                    if (b.ConsecutiveTimeouts < c.TimeoutsToOpen) return;
                    seconds = c.TimeoutS;
                    break;
                case ModelErrorKind.RateLimited:
                    seconds = c.RateLimitedS;
                    if (response.RetryAt is { } at && at > now)
                        seconds = Math.Min((at - now).TotalSeconds, c.RateLimitedMaxS);
                    break;
                case ModelErrorKind.NotInstalled: seconds = c.NotInstalledS; break;
                case ModelErrorKind.NotLoggedIn: seconds = c.NotLoggedInS; break;
                case ModelErrorKind.Unavailable: seconds = c.UnavailableS; break;
                case ModelErrorKind.ModelMissing: seconds = c.ModelMissingS; break;
                default: seconds = c.OtherS; break;
            }
            b.ConsecutiveTimeouts = 0;
            b.Reason = response.ErrorKind;
            b.Error = response.Error;
            b.OpenUntil = now + TimeSpan.FromSeconds(seconds);
        }
    }
}

/// <summary>Adds call logging to a single provider used without a router.</summary>
public sealed class LoggedChatModel(IChatModel inner, ICallLogSink log, TimeProvider? time = null) : IChatModel
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Provider => inner.Provider;

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct = default)
    {
        var response = await inner.CompleteAsync(request, ct).ConfigureAwait(false);
        log.Append(PromptHash.ToRecord(request, response, _time.GetUtcNow(), streamed: false));
        return response;
    }

    public async IAsyncEnumerable<ModelChunk> StreamAsync(ModelRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        await foreach (var chunk in inner.StreamAsync(request, ct).ConfigureAwait(false))
        {
            if (chunk.Final is { } final) log.Append(PromptHash.ToRecord(request, final, _time.GetUtcNow(), streamed: true));
            yield return chunk;
        }
    }
}
