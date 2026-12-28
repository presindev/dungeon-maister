using Dm.Core.Llm;

namespace Dm.Core.Tests.Llm;

public class ModelRouterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);

    private sealed class Rig
    {
        public ScriptedModel Claude { get; } = new("claude");
        public ScriptedModel Ollama { get; } = new("ollama");
        public InMemoryCallLog Log { get; } = new();
        public ManualTime Time { get; } = new(T0);
        public ModelRouter Router { get; }

        public Rig(string? json = null)
        {
            var config = ModelRoutingConfig.Parse(json ?? """
            {
              "roles": {
                "dm_turn": [ { "provider": "claude", "model": "sonnet", "effort": "low", "timeout_s": 45 },
                             { "provider": "ollama", "model": "qwen3:14b", "max_output_tokens": 700 } ],
                "bible":   [ { "provider": "claude", "model": "opus", "effort": "high" }, { "provider": "claude", "model": "sonnet" } ],
                "npc_minor": [ { "provider": "ollama", "model": "gemma3:12b" }, { "provider": "claude", "model": "haiku", "thinking": false, "schema_mode": "prompt" } ]
              },
              "breaker": { "rate_limited_s": 300, "unavailable_s": 30, "timeout_s": 60, "timeouts_to_open": 2 }
            }
            """);
            Router = new ModelRouter(config, new Dictionary<string, IChatModel> { ["claude"] = Claude, ["ollama"] = Ollama }, Log, Time);
        }
    }

    private static ModelRequest Turn(string role = "dm_turn") => new() { Role = role, System = "sys", User = "secret player text" };

    [Fact]
    public async Task First_provider_answers_with_route_settings_applied()
    {
        var rig = new Rig();
        rig.Claude.Enqueue("from claude");

        var r = await rig.Router.CompleteAsync(Turn());

        Assert.True(r.Ok);
        Assert.False(r.FromFallback);
        Assert.Equal("from claude", r.Text);
        var sent = Assert.Single(rig.Claude.Requests);
        Assert.Equal("sonnet", sent.Model);
        Assert.Equal("low", sent.Effort);
        Assert.Equal(TimeSpan.FromSeconds(45), sent.Timeout);
        Assert.Empty(rig.Ollama.Requests);
    }

    [Fact]
    public async Task Falls_back_in_order_and_flags_the_stand_in()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited, "usage limit reached");
        rig.Ollama.Enqueue("from the local stand-in");

        var r = await rig.Router.CompleteAsync(Turn());

        Assert.True(r.Ok);
        Assert.True(r.FromFallback);
        Assert.Equal("ollama", r.Provider);
        Assert.Equal("qwen3:14b", r.Model);
        Assert.Equal(700, rig.Ollama.Requests[0].MaxOutputTokens);
        var failed = Assert.Single(r.Attempts);
        Assert.Equal(("claude", ModelErrorKind.RateLimited, false), (failed.Provider, failed.ErrorKind, failed.SkippedByBreaker));
    }

    [Fact]
    public async Task Rate_limited_provider_is_not_called_again_until_the_cooldown_ends()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited);
        rig.Ollama.Handler = _ => new ModelResponse { Text = "local" };

        await rig.Router.CompleteAsync(Turn());
        rig.Time.Advance(TimeSpan.FromSeconds(299));
        var during = await rig.Router.CompleteAsync(Turn());

        Assert.Single(rig.Claude.Requests); // not hammered
        Assert.True(during.FromFallback);
        Assert.True(Assert.Single(during.Attempts).SkippedByBreaker);
        var open = Assert.Single(rig.Router.OpenBreakers());
        Assert.Equal(("claude:sonnet", ModelErrorKind.RateLimited, T0.AddSeconds(300)), (open.Key, open.Reason, open.OpenUntil));

        rig.Time.Advance(TimeSpan.FromSeconds(2));
        rig.Claude.Enqueue("claude is back");
        var after = await rig.Router.CompleteAsync(Turn());

        Assert.Equal("claude is back", after.Text);
        Assert.False(after.FromFallback);
        Assert.Empty(rig.Router.OpenBreakers());
    }

    [Fact]
    public async Task Reset_time_from_the_provider_overrides_the_default_cooldown()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited, "limit", retryAt: T0.AddHours(2));
        rig.Ollama.Handler = _ => new ModelResponse { Text = "local" };
        await rig.Router.CompleteAsync(Turn());
        Assert.Equal(T0.AddHours(2), rig.Router.OpenBreakers()[0].OpenUntil);
    }

    [Fact]
    public async Task Rate_limit_on_one_claude_model_still_lets_another_claude_model_answer()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited, "opus weekly limit").Enqueue("sonnet wrote the bible");
        var r = await rig.Router.CompleteAsync(Turn("bible"));
        Assert.True(r.Ok);
        Assert.True(r.FromFallback);
        Assert.Equal(["opus", "sonnet"], rig.Claude.Requests.Select(q => q.Model));
        Assert.Equal("high", rig.Claude.Requests[0].Effort);
    }

    [Theory]
    [InlineData(ModelErrorKind.NotLoggedIn)]
    [InlineData(ModelErrorKind.NotInstalled)]
    [InlineData(ModelErrorKind.Unavailable)]
    public async Task Provider_wide_failures_put_every_model_of_that_provider_on_cooldown(ModelErrorKind kind)
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(kind);
        rig.Ollama.Handler = _ => new ModelResponse { Text = "local" };

        await rig.Router.CompleteAsync(Turn());                 // claude:sonnet fails
        var bible = await rig.Router.CompleteAsync(Turn("bible")); // claude:opus and claude:sonnet both skipped

        Assert.Single(rig.Claude.Requests);
        Assert.False(bible.Ok);
        Assert.Equal(kind, bible.ErrorKind);
        Assert.Equal(2, bible.Attempts.Count);
        Assert.All(bible.Attempts, a => Assert.True(a.SkippedByBreaker));
    }

    [Fact]
    public async Task One_timeout_does_not_open_the_breaker_two_in_a_row_do()
    {
        var rig = new Rig();
        rig.Ollama.Handler = _ => new ModelResponse { Text = "local" };

        rig.Claude.EnqueueFailure(ModelErrorKind.Timeout);
        await rig.Router.CompleteAsync(Turn());
        Assert.Empty(rig.Router.OpenBreakers());

        rig.Claude.EnqueueFailure(ModelErrorKind.Timeout);
        await rig.Router.CompleteAsync(Turn());
        Assert.Single(rig.Router.OpenBreakers());

        await rig.Router.CompleteAsync(Turn());
        Assert.Equal(2, rig.Claude.Requests.Count);
    }

    [Fact]
    public async Task A_success_between_timeouts_resets_the_count()
    {
        var rig = new Rig();
        rig.Ollama.Handler = _ => new ModelResponse { Text = "local" };
        rig.Claude.EnqueueFailure(ModelErrorKind.Timeout).Enqueue("fine").EnqueueFailure(ModelErrorKind.Timeout);
        for (var i = 0; i < 3; i++) await rig.Router.CompleteAsync(Turn());
        Assert.Empty(rig.Router.OpenBreakers());
    }

    [Fact]
    public async Task Schema_failure_is_returned_for_repair_without_fallback_or_cooldown()
    {
        var rig = new Rig();
        rig.Claude.Enqueue("not json");
        var r = await rig.Router.CompleteAsync(Turn() with { JsonSchema = """{"type":"object"}""" });
        Assert.Equal(ModelErrorKind.SchemaFailure, r.ErrorKind);
        Assert.Equal("claude", r.Provider);
        Assert.Empty(rig.Ollama.Requests);
        Assert.Empty(rig.Router.OpenBreakers());
    }

    [Fact]
    public async Task When_every_provider_fails_the_last_error_and_all_attempts_come_back()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited, "limit");
        rig.Ollama.EnqueueFailure(ModelErrorKind.Unavailable, "server down");

        var r = await rig.Router.CompleteAsync(Turn());

        Assert.False(r.Ok);
        Assert.Equal(ModelErrorKind.Unavailable, r.ErrorKind);
        Assert.Equal(["claude", "ollama"], r.Attempts.Select(a => a.Provider));
    }

    [Fact]
    public async Task Unknown_role_uses_the_default_role_and_no_route_is_an_error()
    {
        var rig = new Rig();
        rig.Claude.Enqueue("ok");
        Assert.True((await rig.Router.CompleteAsync(Turn("something_new"))).Ok);

        var empty = new ModelRouter(new ModelRoutingConfig(), new Dictionary<string, IChatModel>());
        var r = await empty.CompleteAsync(Turn());
        Assert.False(r.Ok);
        Assert.Contains("No route", r.Error);
    }

    [Fact]
    public async Task Cancellation_is_not_swallowed_as_a_fallback()
    {
        var rig = new Rig();
        rig.Claude.Delay = TimeSpan.FromSeconds(30);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Router.CompleteAsync(Turn(), cts.Token));
        Assert.Empty(rig.Ollama.Requests);
    }

    [Fact]
    public async Task Every_attempt_is_logged_with_hashes_and_never_the_prompt()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited, "usage limit reached");
        rig.Ollama.Enqueue(new ModelResponse { Text = "local", Usage = new ModelUsage { InputTokens = 100, OutputTokens = 20, CacheReadTokens = 7 }, Latency = TimeSpan.FromMilliseconds(1234) });
        rig.Ollama.Enqueue("local again");

        await rig.Router.CompleteAsync(Turn());
        await rig.Router.CompleteAsync(Turn() with { User = "a different packet" });

        var log = rig.Log.Records;
        Assert.Equal(3, log.Count);
        Assert.Equal(("dm_turn", "claude", "sonnet", false, ModelErrorKind.RateLimited), (log[0].Role, log[0].Provider, log[0].Model, log[0].Ok, log[0].ErrorKind));
        Assert.Equal(("ollama", "qwen3:14b", true, true, 1234L, 100, 20, 7), (log[1].Provider, log[1].Model, log[1].Ok, log[1].FromFallback, log[1].LatencyMs, log[1].InputTokens, log[1].OutputTokens, log[1].CacheReadTokens));
        Assert.Equal(T0, log[0].At);
        Assert.Equal(64, log[0].PromptHash.Length);
        Assert.Equal(log[0].PromptHash, log[1].PromptHash);       // same prompt to both providers
        Assert.NotEqual(log[1].PromptHash, log[2].PromptHash);    // different packet
        Assert.Equal(log[1].PrefixHash, log[2].PrefixHash);       // same stable prefix
        var dump = System.Text.Json.JsonSerializer.Serialize(log);
        Assert.DoesNotContain("secret player text", dump);
        Assert.DoesNotContain("a different packet", dump);
    }

    [Fact]
    public async Task Streaming_falls_back_only_before_any_text_was_shown()
    {
        var rig = new Rig();
        rig.Claude.EnqueueFailure(ModelErrorKind.RateLimited);
        rig.Ollama.Enqueue("The local stand-in narrates.");

        var chunks = new List<ModelChunk>();
        await foreach (var c in rig.Router.StreamAsync(Turn())) chunks.Add(c);

        Assert.Equal("The local stand-in narrates.", string.Concat(chunks.Select(c => c.TextDelta)));
        Assert.True(chunks[0].FromFallback);      // the UI can show "the DM is resting" on the first chunk
        Assert.False(chunks[1].FromFallback);
        var final = chunks[^1].Final!;
        Assert.True(final.Ok);
        Assert.True(final.FromFallback);
        Assert.Single(chunks, c => c.Final is not null);
        Assert.True(rig.Log.Records[^1].Streamed);
    }

    [Fact]
    public void Checked_in_default_config_parses_and_covers_the_expected_roles()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "dm", "models.json"))) dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        var config = ModelRoutingConfig.Load(Path.Combine(dir!, "dm", "models.json"));

        foreach (var role in new[] { "dm_turn", "bible", "npc_minor", "summary", "critic" })
        {
            Assert.True(config.Roles.ContainsKey(role), role);
            Assert.NotEmpty(config.Roles[role]);
            Assert.All(config.Roles[role], s => Assert.Contains(s.Provider, new[] { "claude", "ollama" }));
            Assert.All(config.Roles[role], s => Assert.False(string.IsNullOrEmpty(s.Model)));
        }
        // The DM must always have a local stand-in.
        Assert.Contains(config.Roles["dm_turn"], s => s.Provider == "ollama");
        Assert.Equal("ollama", config.Embeddings!.Provider);
        Assert.Equal("bge-m3", config.Embeddings.Model);
    }
}

public class StructuredRepairTests
{
    private sealed record Plan(string Narration, int Dc);

    private const string Schema = """{"type":"object","required":["narration","dc"],"properties":{"narration":{"type":"string"},"dc":{"type":"integer"}}}""";
    private static ModelRequest Request => new() { Role = "dm_turn", System = "sys", User = "packet", JsonSchema = Schema };
    private static IReadOnlyList<string> DcInRange(Plan p) => p.Dc is >= 5 and <= 30 ? [] : [$"dc {p.Dc} is outside 5..30"];

    [Fact]
    public async Task Valid_first_answer_needs_no_repair()
    {
        var model = new ScriptedModel().Enqueue("""{"narration":"Rain.","dc":15}""");
        var r = await model.CompleteStructuredAsync<Plan>(Request, DcInRange);
        Assert.True(r.Ok);
        Assert.Equal(new Plan("Rain.", 15), r.Value);
        Assert.Equal(0, r.Repairs);
    }

    [Fact]
    public async Task Problems_are_fed_back_until_the_answer_is_valid()
    {
        var model = new ScriptedModel()
            .Enqueue("Sorry, I cannot.")                         // schema failure: no JSON
            .Enqueue("""{"narration":"Rain.","dc":99}""")        // semantic failure
            .Enqueue("""```json\n{"narration":"Rain.","dc":20}\n```""".Replace("\\n", "\n"));

        var r = await model.CompleteStructuredAsync<Plan>(Request, DcInRange);

        Assert.True(r.Ok);
        Assert.Equal(20, r.Value!.Dc);
        Assert.Equal(2, r.Repairs);
        Assert.Equal(3, r.History.Count);
        Assert.Contains("No JSON object", r.History[0].Problems[0]);
        Assert.Equal(["dc 99 is outside 5..30"], r.History[1].Problems);
        Assert.Empty(r.History[2].Problems);

        // Each repair restates the original packet, the rejected answer and the problems; the prefix is untouched.
        Assert.Equal("packet", model.Requests[0].User);
        Assert.StartsWith("packet", model.Requests[2].User);
        Assert.Contains("""{"narration":"Rain.","dc":99}""", model.Requests[2].User);
        Assert.Contains("- dc 99 is outside 5..30", model.Requests[2].User);
        Assert.DoesNotContain("Sorry, I cannot.", model.Requests[2].User); // only the latest rejected answer
        Assert.All(model.Requests, q => Assert.Equal("sys", q.System));
    }

    [Fact]
    public async Task Gives_up_after_max_repairs_with_the_full_history()
    {
        var model = new ScriptedModel { Handler = _ => new ModelResponse { Text = """{"narration":"Rain.","dc":99}""" } };
        var r = await model.CompleteStructuredAsync<Plan>(Request, DcInRange, maxRepairs: 2);
        Assert.False(r.Ok);
        Assert.Null(r.Value);
        Assert.Equal(3, model.Requests.Count); // 1 + 2 repairs, bounded
        Assert.Equal(3, r.History.Count);
        Assert.Equal("dc 99 is outside 5..30", r.Error);
    }

    [Fact]
    public async Task Availability_failures_are_not_repaired()
    {
        var model = new ScriptedModel().EnqueueFailure(ModelErrorKind.RateLimited, "limit");
        var r = await model.CompleteStructuredAsync<Plan>(Request, DcInRange);
        Assert.False(r.Ok);
        Assert.Single(model.Requests);
        Assert.Contains("RateLimited", r.Error);
    }

    [Fact]
    public async Task Wrong_json_types_become_a_repairable_problem()
    {
        var model = new ScriptedModel { ValidateSchema = false }
            .Enqueue("""{"narration":"Rain.","dc":"fifteen"}""")
            .Enqueue("""{"narration":"Rain.","dc":15}""");
        var r = await model.CompleteStructuredAsync<Plan>(Request);
        Assert.True(r.Ok);
        Assert.Contains("Could not read the JSON as Plan", r.History[0].Problems[0]);
    }

    [Fact]
    public async Task Works_through_the_router_and_reports_the_fallback()
    {
        var claude = new ScriptedModel("claude").EnqueueFailure(ModelErrorKind.Timeout);
        var ollama = new ScriptedModel("ollama").Enqueue("""{"narration":"Rain.","dc":"x"}""").Enqueue("""{"narration":"Rain.","dc":12}""");
        claude.EnqueueFailure(ModelErrorKind.Timeout);
        var config = ModelRoutingConfig.Parse("""{"roles":{"dm_turn":[{"provider":"claude","model":"sonnet"},{"provider":"ollama","model":"qwen3:14b"}]}}""");
        var router = new ModelRouter(config, new Dictionary<string, IChatModel> { ["claude"] = claude, ["ollama"] = ollama });

        var r = await router.CompleteStructuredAsync<Plan>(Request, DcInRange);

        Assert.True(r.Ok);
        Assert.True(r.FromFallback);
        Assert.Equal(12, r.Value!.Dc);
    }
}
