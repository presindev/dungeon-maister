using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Dm.Core.Llm;

public sealed record OllamaOptions
{
    public string BaseUrl { get; init; } = "http://127.0.0.1:11434";
    public string DefaultModel { get; init; } = "qwen3:14b";
    /// <summary>How long the server keeps the model in memory after a call, e.g. "30m", "-1" (forever), "0".</summary>
    public string KeepAlive { get; init; } = "30m";
    /// <summary>
    /// Context window in tokens. Ollama's default is too small for a DM packet and silently truncates the
    /// front of the prompt. Keep one value per model: changing it between calls reloads the model.
    /// </summary>
    public int NumCtx { get; init; } = 16384;
    public IReadOnlyDictionary<string, int> NumCtxByModel { get; init; } = new Dictionary<string, int>();
    public string EmbeddingModel { get; init; } = "bge-m3";
}

/// <summary>Local models through Ollama's /api/chat. Structured output uses the server's schema-constrained decoding.</summary>
public sealed class OllamaModel(HttpClient http, OllamaOptions? options = null) : IChatModel
{
    public const string ProviderName = "ollama";

    private readonly OllamaOptions _options = options ?? new OllamaOptions();
    /// <summary>Models that rejected the `think` field; it is omitted for them afterwards.</summary>
    private readonly ConcurrentDictionary<string, bool> _noThinkField = new();

    public string Provider => ProviderName;

    /// <summary>The /api/chat request body. Public for tests.</summary>
    public JsonObject BuildBody(ModelRequest request, string model, bool stream, bool includeThink = true)
    {
        var messages = new JsonArray();
        var system = request.ComposeSystem();
        if (system.Length > 0) messages.Add(new JsonObject { ["role"] = "system", ["content"] = system });
        var user = request.User;
        if (request.JsonSchema is not null && request.SchemaMode == SchemaMode.Prompt)
            user += ClaudeCliModel.PromptSchemaInstruction(request.JsonSchema);
        messages.Add(new JsonObject { ["role"] = "user", ["content"] = user });

        var opts = new JsonObject
        {
            ["num_ctx"] = _options.NumCtxByModel.GetValueOrDefault(model, _options.NumCtx),
            ["num_predict"] = request.MaxOutputTokens,
        };
        if (request.Temperature is { } temperature) opts["temperature"] = temperature;

        var body = new JsonObject
        {
            ["model"] = model,
            ["messages"] = messages,
            ["stream"] = stream,
            ["keep_alive"] = _options.KeepAlive,
            ["options"] = opts,
        };
        // Hidden reasoning is off unless asked for: qwen3 otherwise spends seconds thinking before a bark.
        if (includeThink) body["think"] = request.Thinking ?? false;
        if (request.JsonSchema is not null && request.SchemaMode != SchemaMode.Prompt)
            body["format"] = JsonNode.Parse(request.JsonSchema);
        return body;
    }

    public Task<ModelResponse> CompleteAsync(ModelRequest request, CancellationToken ct = default) =>
        RunAsync(request, onDelta: null, ct);

    public async IAsyncEnumerable<ModelChunk> StreamAsync(ModelRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var channel = Channel.CreateUnbounded<ModelChunk>(new UnboundedChannelOptions { SingleReader = true });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = Task.Run(async () =>
        {
            try
            {
                var final = await RunAsync(request, d => channel.Writer.TryWrite(new ModelChunk { TextDelta = d }), stop.Token).ConfigureAwait(false);
                channel.Writer.TryWrite(new ModelChunk { Final = final });
                channel.Writer.TryComplete();
            }
            catch (Exception e) { channel.Writer.TryComplete(e); }
        }, CancellationToken.None);

        try
        {
            await foreach (var chunk in channel.Reader.ReadAllAsync(ct).ConfigureAwait(false)) yield return chunk;
        }
        finally
        {
            stop.Cancel();
            try { await run.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
    }

    private async Task<ModelResponse> RunAsync(ModelRequest request, Action<string>? onDelta, CancellationToken ct)
    {
        var model = request.Model ?? _options.DefaultModel;
        var clock = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(request.Timeout);

        try
        {
            JsonObject body;
            try { body = BuildBody(request, model, stream: onDelta is not null, includeThink: !_noThinkField.ContainsKey(model)); }
            catch (JsonException e) { return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Other, "The request's JSON schema is not valid JSON: " + e.Message); }

            var response = await PostAsync(body, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.BadRequest && body.ContainsKey("think"))
            {
                var error = await ReadErrorAsync(response, timeout.Token).ConfigureAwait(false);
                response.Dispose();
                if (!error.Contains("think", StringComparison.OrdinalIgnoreCase))
                    return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Other, "Ollama 400: " + error, clock.Elapsed);
                _noThinkField[model] = true;
                body.Remove("think");
                response = await PostAsync(body, timeout.Token).ConfigureAwait(false);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    var error = await ReadErrorAsync(response, timeout.Token).ConfigureAwait(false);
                    return ModelResponse.Failure(ProviderName, model, ClassifyHttp(response.StatusCode, error),
                        $"Ollama {(int)response.StatusCode}: {error}", clock.Elapsed);
                }

                var text = new StringBuilder();
                TimeSpan? firstToken = null;
                JsonElement last = default;
                await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                using var reader = new StreamReader(stream, Encoding.UTF8);
                while (await reader.ReadLineAsync(timeout.Token).ConfigureAwait(false) is { } line)
                {
                    if (line.Length == 0) continue;
                    using var doc = JsonDocument.Parse(line);
                    var o = doc.RootElement;
                    if (o.TryGetProperty("error", out var err))
                        return ModelResponse.Failure(ProviderName, model, ClassifyHttp(HttpStatusCode.OK, err.ToString()), "Ollama: " + err, clock.Elapsed);
                    if (o.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.Object &&
                        msg.TryGetProperty("content", out var content) && content.ValueKind == JsonValueKind.String &&
                        content.GetString() is { Length: > 0 } piece)
                    {
                        firstToken ??= clock.Elapsed;
                        text.Append(piece);
                        onDelta?.Invoke(piece);
                    }
                    if (o.TryGetProperty("done", out var done) && done.ValueKind == JsonValueKind.True) last = o.Clone();
                }

                if (last.ValueKind != JsonValueKind.Object)
                    return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Unavailable, "Ollama closed the stream before finishing.", clock.Elapsed);

                var result = new ModelResponse
                {
                    Provider = ProviderName,
                    Model = model,
                    Text = text.ToString(),
                    Latency = clock.Elapsed,
                    ProviderLatency = Nanos(last, "total_duration"),
                    TimeToFirstToken = onDelta is null ? null : firstToken,
                    Usage = new ModelUsage
                    {
                        InputTokens = Int(last, "prompt_eval_count"),
                        OutputTokens = Int(last, "eval_count"),
                    },
                };
                var finished = StructuredOutput.Finish(request, result);
                if (!finished.Ok && last.TryGetProperty("done_reason", out var reason) && reason.ValueKind == JsonValueKind.String && reason.GetString() == "length")
                    finished = finished with { Error = $"Output was cut at max_output_tokens={request.MaxOutputTokens}. {finished.Error}" };
                return finished;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Timeout,
                $"Ollama did not answer within {request.Timeout.TotalSeconds:0.#} s.", clock.Elapsed);
        }
        catch (HttpRequestException e)
        {
            return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Unavailable,
                $"Ollama is not reachable at {_options.BaseUrl} ({e.Message}). Start it with `ollama serve`.", clock.Elapsed);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Unavailable, "Ollama stream broke: " + e.Message, clock.Elapsed);
        }
    }

    private Task<HttpResponseMessage> PostAsync(JsonObject body, CancellationToken ct)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, _options.BaseUrl.TrimEnd('/') + "/api/chat")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
        };
        return http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
    }

    internal static async Task<string> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var raw = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("error", out var e)) return e.ToString();
        }
        catch (JsonException) { }
        return raw.Length > 300 ? raw[..300] : raw;
    }

    internal static ModelErrorKind ClassifyHttp(HttpStatusCode status, string error)
    {
        if (status == HttpStatusCode.NotFound || (error.Contains("model", StringComparison.OrdinalIgnoreCase) &&
                                                  error.Contains("not found", StringComparison.OrdinalIgnoreCase)))
            return ModelErrorKind.ModelMissing;
        if (status == HttpStatusCode.TooManyRequests) return ModelErrorKind.RateLimited;
        if ((int)status >= 500) return ModelErrorKind.Unavailable;
        return ModelErrorKind.Other;
    }

    private static int Int(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

    private static TimeSpan? Nanos(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var ns) ? TimeSpan.FromMilliseconds(ns / 1_000_000.0) : null;
}

/// <summary>Embeddings through Ollama's /api/embed. Vectors come back L2-normalised by the server.</summary>
public sealed class OllamaEmbedder(HttpClient http, OllamaOptions? options = null, string? model = null) : IEmbedder
{
    private readonly OllamaOptions _options = options ?? new OllamaOptions();

    public string Model { get; } = model ?? (options ?? new OllamaOptions()).EmbeddingModel;

    /// <summary>Texts per HTTP request. 64 measured as a good batch on the owner's machine.</summary>
    public int BatchSize { get; init; } = 64;

    public async Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        var result = new List<float[]>(texts.Count);
        for (var offset = 0; offset < texts.Count; offset += BatchSize)
        {
            var batch = texts.Skip(offset).Take(BatchSize).ToArray();
            var input = new JsonArray();
            foreach (var t in batch) input.Add(t);
            var body = new JsonObject { ["model"] = Model, ["input"] = input, ["keep_alive"] = _options.KeepAlive };

            HttpResponseMessage response;
            try
            {
                response = await http.PostAsync(_options.BaseUrl.TrimEnd('/') + "/api/embed",
                    new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"), ct).ConfigureAwait(false);
            }
            catch (HttpRequestException e)
            {
                throw new ModelCallException(ModelErrorKind.Unavailable,
                    $"Ollama is not reachable at {_options.BaseUrl} ({e.Message}). Start it with `ollama serve`.", e);
            }

            using (response)
            {
                if (!response.IsSuccessStatusCode)
                {
                    var error = await OllamaModel.ReadErrorAsync(response, ct).ConfigureAwait(false);
                    throw new ModelCallException(OllamaModel.ClassifyHttp(response.StatusCode, error), $"Ollama {(int)response.StatusCode}: {error}");
                }
                using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
                if (!doc.RootElement.TryGetProperty("embeddings", out var embeddings) || embeddings.GetArrayLength() != batch.Length)
                    throw new ModelCallException(ModelErrorKind.Other, "Ollama returned a different number of embeddings than texts.");
                foreach (var vector in embeddings.EnumerateArray())
                    result.Add(vector.EnumerateArray().Select(x => x.GetSingle()).ToArray());
            }
        }
        return result.ToArray();
    }
}
