using System.Runtime.CompilerServices;

namespace Dm.Core.Llm;

/// <summary>
/// A model that answers from a queue or a handler and records every request. For tests, replay and offline
/// play. Queued responses are used first; when the queue is empty the handler answers; with neither, the
/// call fails with <see cref="ModelErrorKind.Unavailable"/>.
/// </summary>
public sealed class ScriptedModel(string provider = "scripted", string model = "script") : IChatModel
{
    private readonly Queue<Func<ModelRequest, ModelResponse>> _queue = new();
    private readonly List<ModelRequest> _requests = [];
    private readonly object _lock = new();

    public string Provider { get; } = provider;

    /// <summary>Answers when the queue is empty.</summary>
    public Func<ModelRequest, ModelResponse>? Handler { get; set; }

    /// <summary>Check answers against the request schema like a real provider does. Default true.</summary>
    public bool ValidateSchema { get; set; } = true;

    /// <summary>Simulated latency per call (and per streamed chunk, divided).</summary>
    public TimeSpan Delay { get; set; }
    /// <summary>A latency of its own before some requests begin to answer.</summary>
    public Func<ModelRequest, TimeSpan>? DelayFor { get; set; }

    public IReadOnlyList<ModelRequest> Requests { get { lock (_lock) return _requests.ToArray(); } }

    public ScriptedModel Enqueue(string text) => Enqueue(_ => new ModelResponse { Text = text });
    public ScriptedModel Enqueue(ModelResponse response) => Enqueue(_ => response);
    public ScriptedModel EnqueueFailure(ModelErrorKind kind, string error = "scripted failure", DateTimeOffset? retryAt = null) =>
        Enqueue(_ => new ModelResponse { ErrorKind = kind, Error = error, RetryAt = retryAt });

    public ScriptedModel Enqueue(Func<ModelRequest, ModelResponse> respond)
    {
        lock (_lock) _queue.Enqueue(respond);
        return this;
    }

    public async Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct = default)
    {
        if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct).ConfigureAwait(false);
        if (DelayFor?.Invoke(request) is { Ticks: > 0 } own) await Task.Delay(own, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return Answer(request);
    }

    public async IAsyncEnumerable<ModelChunk> StreamAsync(ModelRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (DelayFor?.Invoke(request) is { Ticks: > 0 } own) await Task.Delay(own, ct).ConfigureAwait(false);
        var final = Answer(request);
        if (final.Text.Length > 0 && (final.Ok || final.ErrorKind == ModelErrorKind.SchemaFailure))
        {
            const int size = 12;
            for (var i = 0; i < final.Text.Length; i += size)
            {
                ct.ThrowIfCancellationRequested();
                if (Delay > TimeSpan.Zero) await Task.Delay(Delay / 8, ct).ConfigureAwait(false);
                yield return new ModelChunk { TextDelta = final.Text.Substring(i, Math.Min(size, final.Text.Length - i)) };
            }
        }
        yield return new ModelChunk { Final = final };
    }

    private ModelResponse Answer(ModelRequest request)
    {
        Func<ModelRequest, ModelResponse>? respond;
        lock (_lock)
        {
            _requests.Add(request);
            respond = _queue.Count > 0 ? _queue.Dequeue() : Handler;
        }
        var modelName = request.Model ?? model;
        if (respond is null)
            return ModelResponse.Failure(Provider, modelName, ModelErrorKind.Unavailable, "ScriptedModel has no queued response and no handler.");

        var response = respond(request);
        response = response with
        {
            Provider = response.Provider.Length > 0 ? response.Provider : Provider,
            Model = response.Model.Length > 0 ? response.Model : modelName,
        };
        return ValidateSchema && response.Structured is null ? StructuredOutput.Finish(request, response) : response;
    }
}
