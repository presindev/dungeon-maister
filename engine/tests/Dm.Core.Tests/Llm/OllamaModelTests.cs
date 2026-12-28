using System.Net;
using System.Text.Json;
using Dm.Core.Llm;

namespace Dm.Core.Tests.Llm;

public class OllamaModelTests
{
    private const string Schema = """{"type":"object","required":["line"],"additionalProperties":false,"properties":{"line":{"type":"string"}}}""";

    private static string Done(string content) =>
        "{\"model\":\"qwen3:14b\",\"message\":{\"role\":\"assistant\",\"content\":" + JsonSerializer.Serialize(content) +
        "},\"done\":true,\"done_reason\":\"stop\",\"total_duration\":1500000000,\"load_duration\":90000000,\"prompt_eval_count\":84,\"eval_count\":24}";

    private static ModelRequest Request(string? schema = Schema) => new()
    {
        Role = "npc_minor", System = "You are Odo.", StablePrefix = ["Card"], User = "Seen anything?", JsonSchema = schema,
        Model = "gemma3:12b", MaxOutputTokens = 60, Temperature = 0.7,
    };

    [Fact]
    public async Task Sends_schema_as_format_with_thinking_off_and_reads_the_answer()
    {
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json(Done("{\"line\":\"A light in the cistern.\"}")));
        var model = new OllamaModel(new HttpClient(handler), new OllamaOptions { BaseUrl = "http://ollama.test:1/", KeepAlive = "5m", NumCtx = 8192 });

        var r = await model.CompleteAsync(Request());

        Assert.True(r.Ok, r.Error);
        Assert.Equal("ollama", r.Provider);
        Assert.Equal("gemma3:12b", r.Model);
        Assert.Equal("A light in the cistern.", r.Structured!.Value.GetProperty("line").GetString());
        Assert.Equal(new ModelUsage { InputTokens = 84, OutputTokens = 24 }, r.Usage);
        Assert.Equal(TimeSpan.FromMilliseconds(1500), r.ProviderLatency);

        var (url, body) = Assert.Single(handler.Calls);
        Assert.Equal("http://ollama.test:1/api/chat", url);
        using var doc = JsonDocument.Parse(body);
        var b = doc.RootElement;
        Assert.Equal("gemma3:12b", b.GetProperty("model").GetString());
        Assert.False(b.GetProperty("stream").GetBoolean());
        Assert.False(b.GetProperty("think").GetBoolean());
        Assert.Equal("5m", b.GetProperty("keep_alive").GetString());
        Assert.Equal("object", b.GetProperty("format").GetProperty("type").GetString());
        Assert.Equal(8192, b.GetProperty("options").GetProperty("num_ctx").GetInt32());
        Assert.Equal(60, b.GetProperty("options").GetProperty("num_predict").GetInt32());
        Assert.Equal(0.7, b.GetProperty("options").GetProperty("temperature").GetDouble());
        Assert.Equal("system", b.GetProperty("messages")[0].GetProperty("role").GetString());
        Assert.Equal("You are Odo.\n\nCard", b.GetProperty("messages")[0].GetProperty("content").GetString());
        Assert.Equal("Seen anything?", b.GetProperty("messages")[1].GetProperty("content").GetString());
    }

    [Fact]
    public async Task Streams_deltas_then_a_final_chunk()
    {
        var ndjson = string.Join('\n',
            """{"message":{"role":"assistant","content":"A light"},"done":false}""",
            """{"message":{"role":"assistant","content":" blinked."},"done":false}""",
            """{"message":{"role":"assistant","content":""},"done":true,"done_reason":"stop","prompt_eval_count":10,"eval_count":4,"total_duration":700000000}""") + "\n";
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json(ndjson));
        var model = new OllamaModel(new HttpClient(handler));

        var deltas = new List<string>();
        ModelResponse? final = null;
        await foreach (var c in model.StreamAsync(Request(schema: null)))
        {
            if (c.TextDelta is not null) deltas.Add(c.TextDelta);
            final ??= c.Final;
        }

        Assert.Equal(["A light", " blinked."], deltas);
        Assert.Equal("A light blinked.", final!.Text);
        Assert.NotNull(final.TimeToFirstToken);
        Assert.Contains("\"stream\":true", handler.Calls[0].Body);
        Assert.DoesNotContain("\"format\"", handler.Calls[0].Body);
    }

    [Fact]
    public async Task Server_down_is_unavailable_with_a_hint()
    {
        var handler = new FakeHttpHandler((_, _) => throw new HttpRequestException("Connection refused"));
        var r = await new OllamaModel(new HttpClient(handler)).CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.Unavailable, r.ErrorKind);
        Assert.Contains("ollama serve", r.Error);
    }

    [Fact]
    public async Task Missing_model_is_detected()
    {
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json("""{"error":"model 'gemma3:12b' not found"}""", HttpStatusCode.NotFound));
        var r = await new OllamaModel(new HttpClient(handler)).CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.ModelMissing, r.ErrorKind);
        Assert.Contains("gemma3:12b", r.Error);
    }

    [Fact]
    public async Task Slow_server_is_a_timeout_but_caller_cancellation_throws()
    {
        var handler = new SlowHandler();
        var model = new OllamaModel(new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan });
        var r = await model.CompleteAsync(Request() with { Timeout = TimeSpan.FromMilliseconds(100) });
        Assert.Equal(ModelErrorKind.Timeout, r.ErrorKind);

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => model.CompleteAsync(Request(), cts.Token));
    }

    private sealed class SlowHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    [Theory]
    [InlineData("I think {\"line\": 5}", "expected string")]
    [InlineData("no json at all", "No JSON object")]
    public async Task Answers_that_break_the_schema_are_schema_failures(string content, string expected)
    {
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json(Done(content)));
        var r = await new OllamaModel(new HttpClient(handler)).CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.SchemaFailure, r.ErrorKind);
        Assert.Contains(expected, r.Error);
        Assert.Equal(content, r.Text); // kept so a repair prompt can quote it
    }

    [Fact]
    public async Task Truncated_output_says_so()
    {
        var cut = Done("{\"line\": \"A li").Replace("\"done_reason\":\"stop\"", "\"done_reason\":\"length\"");
        var handler = new FakeHttpHandler((_, _) => FakeHttpHandler.Json(cut));
        var r = await new OllamaModel(new HttpClient(handler)).CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.SchemaFailure, r.ErrorKind);
        Assert.Contains("max_output_tokens=60", r.Error);
    }

    [Fact]
    public async Task Model_that_rejects_the_think_field_is_retried_without_it_and_remembered()
    {
        var handler = new FakeHttpHandler((_, body) => body.Contains("\"think\"")
            ? FakeHttpHandler.Json("""{"error":"\"phi4:14b\" does not support thinking"}""", HttpStatusCode.BadRequest)
            : FakeHttpHandler.Json(Done("hello")));
        var model = new OllamaModel(new HttpClient(handler));

        Assert.True((await model.CompleteAsync(Request(schema: null))).Ok);
        Assert.True((await model.CompleteAsync(Request(schema: null))).Ok);
        Assert.Equal(3, handler.Calls.Count); // rejected, retried, then straight without the field
    }

    [Fact]
    public async Task Embedder_batches_and_keeps_order()
    {
        var handler = new FakeHttpHandler((_, body) =>
        {
            using var doc = JsonDocument.Parse(body);
            var vectors = doc.RootElement.GetProperty("input").EnumerateArray().Select(t => $"[{t.GetString()!.Length},0.5]");
            return FakeHttpHandler.Json($"{{\"model\":\"bge-m3\",\"embeddings\":[{string.Join(',', vectors)}]}}");
        });
        var embedder = new OllamaEmbedder(new HttpClient(handler)) { BatchSize = 2 };

        var result = await embedder.EmbedAsync(["a", "bb", "ccc", "dddd", "eeeee"]);

        Assert.Equal("bge-m3", embedder.Model);
        Assert.Equal(3, handler.Calls.Count);
        Assert.All(handler.Calls, c => Assert.EndsWith("/api/embed", c.Url));
        Assert.Equal([1f, 2f, 3f, 4f, 5f], result.Select(v => v[0]));
        Assert.All(result, v => Assert.Equal(0.5f, v[1]));
    }

    [Fact]
    public async Task Embedder_throws_classified_errors()
    {
        var down = new OllamaEmbedder(new HttpClient(new FakeHttpHandler((_, _) => throw new HttpRequestException("refused"))));
        Assert.Equal(ModelErrorKind.Unavailable, (await Assert.ThrowsAsync<ModelCallException>(() => down.EmbedAsync(["x"]))).Kind);

        var missing = new OllamaEmbedder(new HttpClient(new FakeHttpHandler((_, _) =>
            FakeHttpHandler.Json("""{"error":"model \"bge-m3\" not found, try pulling it first"}""", HttpStatusCode.NotFound))));
        Assert.Equal(ModelErrorKind.ModelMissing, (await Assert.ThrowsAsync<ModelCallException>(() => missing.EmbedAsync(["x"]))).Kind);
    }
}
