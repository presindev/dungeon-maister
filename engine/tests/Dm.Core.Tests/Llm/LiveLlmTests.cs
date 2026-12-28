using System.Diagnostics;
using Dm.Core.Llm;
using Xunit.Abstractions;

namespace Dm.Core.Tests.Llm;

/// <summary>
/// Real calls to the Claude CLI (owner's subscription, 5 small calls per run) and the local Ollama server.
/// Skipped unless DM_LIVE_LLM=1. Run: DM_LIVE_LLM=1 dotnet test engine/Dm.sln --filter LiveLlm
/// </summary>
public class LiveLlmTests(ITestOutputHelper output)
{
    private const string Schema = """
    {"type":"object","additionalProperties":false,"required":["line","mood"],
     "properties":{"line":{"type":"string"},"mood":{"type":"string","enum":["friendly","wary","hostile"]}}}
    """;

    private sealed record Bark(string Line, string Mood);

    private static ModelRequest Npc(string? schema = Schema) => new()
    {
        Role = "npc_minor",
        System = "You are Odo, a twelve-year-old ferry boy in a rainy river town. You saw a lantern signal from the cistern last night. Answer in one short sentence, in character.",
        User = "A stranger asks: \"Seen anything odd on the water, boy?\"",
        JsonSchema = schema,
        MaxOutputTokens = 120,
        Timeout = TimeSpan.FromSeconds(90),
    };

    private void Report(string label, ModelResponse r) => output.WriteLine(
        $"{label}: ok={r.Ok} {r.Provider}/{r.Model} wall={r.Latency.TotalMilliseconds:0}ms provider={r.ProviderLatency?.TotalMilliseconds:0}ms " +
        $"ttft={r.TimeToFirstToken?.TotalMilliseconds:0}ms in={r.Usage.InputTokens} out={r.Usage.OutputTokens} think={r.Usage.ThinkingTokens} " +
        $"cacheRead={r.Usage.CacheReadTokens} cacheWrite={r.Usage.CacheCreationTokens} err={r.ErrorKind} {r.Error}\n  {r.Text}");

    private static ModelRouter DefaultRouter(ICallLogSink log)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "dm", "models.json"))) dir = Path.GetDirectoryName(dir);
        return ModelRouter.CreateDefault(ModelRoutingConfig.Load(Path.Combine(dir!, "dm", "models.json")), log);
    }

    [LiveFact]
    public async Task Claude_native_schema_returns_structured_output_on_the_subscription()
    {
        using var claude = new ClaudeCliModel();
        var r = await claude.CompleteAsync(Npc() with { Model = "haiku", Effort = "low" });
        Report("claude haiku native schema", r);
        Assert.True(r.Ok, r.Error);
        Assert.StartsWith("claude-haiku", r.Model);
        Assert.False(string.IsNullOrWhiteSpace(r.Structured!.Value.GetProperty("line").GetString()));
        Assert.True(r.Usage.OutputTokens > 0);
    }

    [LiveFact]
    public async Task Claude_streams_prompt_mode_json_without_thinking()
    {
        using var claude = new ClaudeCliModel();
        var request = Npc() with { Model = "haiku", Effort = "low", Thinking = false, SchemaMode = SchemaMode.Prompt };
        var text = "";
        ModelResponse? final = null;
        await foreach (var c in claude.StreamAsync(request))
        {
            text += c.TextDelta;
            final ??= c.Final;
        }
        Report("claude haiku prompt schema, thinking off, streamed", final!);
        Assert.True(final!.Ok, final.Error);
        Assert.NotNull(final.TimeToFirstToken);
        Assert.True(JsonExtractor.TryExtractObject(text, out _), text);
    }

    [LiveFact]
    public async Task Claude_streams_native_schema_as_json_fragments()
    {
        using var claude = new ClaudeCliModel();
        var buffer = "";
        string? firstPartial = null;
        ModelResponse? final = null;
        await foreach (var c in claude.StreamAsync(Npc() with { Model = "sonnet", Effort = "low" }))
        {
            buffer += c.TextDelta;
            if (firstPartial is null && PartialJson.ReadStringField(buffer, "line") is { Length: > 0 } partial && c.Final is null) firstPartial = partial;
            final ??= c.Final;
        }
        Report("claude sonnet native schema, streamed", final!);
        Assert.True(final!.Ok, final.Error);
        Assert.NotNull(firstPartial); // the line was readable before the document was complete
        Assert.StartsWith(firstPartial, final.Structured!.Value.GetProperty("line").GetString());
    }

    [LiveFact]
    public async Task Claude_unknown_model_is_classified()
    {
        using var claude = new ClaudeCliModel();
        var r = await claude.CompleteAsync(Npc(schema: null) with { Model = "no-such-model-x" });
        Report("claude unknown model", r);
        Assert.Equal(ModelErrorKind.ModelMissing, r.ErrorKind);
    }

    [LiveFact]
    public async Task Claude_timeout_kills_the_cli()
    {
        using var claude = new ClaudeCliModel();
        var clock = Stopwatch.StartNew();
        var r = await claude.CompleteAsync(Npc() with { Model = "haiku", Timeout = TimeSpan.FromMilliseconds(400) });
        Report("claude 400 ms timeout", r);
        Assert.Equal(ModelErrorKind.Timeout, r.ErrorKind);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(8));
    }

    [LiveFact]
    public async Task Ollama_structured_bark_stream_and_embeddings()
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var ollama = new OllamaModel(http);

        var structured = await ollama.CompleteStructuredAsync<Bark>(Npc() with { Model = "qwen3:14b" },
            b => b.Line.Length > 0 ? [] : ["line is empty"]);
        Report("ollama qwen3 structured", structured.Final!);
        Assert.True(structured.Ok, structured.Error);

        var text = "";
        ModelResponse? final = null;
        await foreach (var c in ollama.StreamAsync(Npc(schema: null) with { Model = "qwen3:14b", MaxOutputTokens = 60 }))
        {
            text += c.TextDelta;
            final ??= c.Final;
        }
        Report("ollama qwen3 bark, streamed", final!);
        Assert.True(final!.Ok, final.Error);
        Assert.Equal(final.Text, text);
        Assert.DoesNotContain("<think>", text);

        var missing = await ollama.CompleteAsync(Npc(schema: null) with { Model = "no-such-model:1b" });
        Assert.Equal(ModelErrorKind.ModelMissing, missing.ErrorKind);

        var embedder = new OllamaEmbedder(http);
        var clock = Stopwatch.StartNew();
        var vectors = await embedder.EmbedAsync(["the cellar hatch is swollen shut", "la trampilla del sótano está hinchada", "two boats at the landing"]);
        output.WriteLine($"bge-m3: 3 texts in {clock.ElapsedMilliseconds} ms, dim {vectors[0].Length}");
        Assert.Equal(3, vectors.Length);
        Assert.Equal(1024, vectors[0].Length);
        static float Dot(float[] a, float[] b) => a.Zip(b, (x, y) => x * y).Sum();
        Assert.True(Dot(vectors[0], vectors[1]) > Dot(vectors[0], vectors[2]), "the Spanish paraphrase should be closer than an unrelated fact");
    }

    [LiveFact]
    public async Task Ollama_server_down_is_unavailable()
    {
        using var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        var r = await new OllamaModel(http, new OllamaOptions { BaseUrl = "http://127.0.0.1:9" }).CompleteAsync(Npc());
        Assert.Equal(ModelErrorKind.Unavailable, r.ErrorKind);
    }

    [LiveFact]
    public async Task Default_routing_answers_a_minor_npc_locally_and_logs_the_call()
    {
        var log = new InMemoryCallLog();
        var router = DefaultRouter(log);
        var r = await router.CompleteStructuredAsync<Bark>(Npc());
        Report("router npc_minor", r.Final!);
        Assert.True(r.Ok, r.Error);
        Assert.Equal("ollama", r.Final!.Provider);
        Assert.False(r.FromFallback);
        var record = Assert.Single(log.Records);
        Assert.Equal(("npc_minor", "ollama", true), (record.Role, record.Provider, record.Ok));
    }
}
