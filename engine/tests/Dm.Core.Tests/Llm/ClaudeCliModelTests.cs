using Dm.Core.Llm;

namespace Dm.Core.Tests.Llm;

public class ClaudeCliModelTests
{
    private const string Schema = """{"type":"object","required":["narration"],"additionalProperties":false,"properties":{"narration":{"type":"string"}}}""";

    private const string Init = """{"type":"system","subtype":"init","cwd":"/tmp/x","tools":["StructuredOutput"],"model":"claude-sonnet-5-6","apiKeySource":"none"}""";

    private static string Delta(string type, string field, string value) =>
        "{\"type\":\"stream_event\",\"event\":{\"type\":\"content_block_delta\",\"index\":1,\"delta\":{\"type\":\"" + type + "\",\"" + field + "\":" +
        System.Text.Json.JsonSerializer.Serialize(value) + "}}}";

    private static string Result(string extra) =>
        """{"type":"result","subtype":"success","is_error":false,"duration_ms":9000,"duration_api_ms":8800,"num_turns":2,"api_error_status":null,"usage":{"input_tokens":2,"cache_creation_input_tokens":389,"cache_read_input_tokens":9237,"output_tokens":2038,"output_tokens_details":{"thinking_tokens":879}},""" + extra + "}";

    private static readonly IReadOnlyDictionary<string, string> ParentEnv = new Dictionary<string, string>
    {
        ["PATH"] = "/usr/bin:/bin",
        ["HOME"] = "/Users/someone",
        ["ANTHROPIC_API_KEY"] = "sk-ant-paid",
        ["ANTHROPIC_AUTH_TOKEN"] = "tok",
        ["ANTHROPIC_BASE_URL"] = "https://elsewhere.example",
        ["anthropic_api_key"] = "lowercase-too",
        ["CLAUDE_CODE_USE_BEDROCK"] = "1",
        ["CLAUDECODE"] = "1",
        ["CLAUDE_CODE_ENTRYPOINT"] = "cli",
        ["MAX_THINKING_TOKENS"] = "31999",
        ["CLAUDE_CONFIG_DIR"] = "/Users/someone/.claude-alt",
        ["LANG"] = "en_US.UTF-8",
    };

    private static (ClaudeCliModel Model, FakeProcessRunner Runner) Make(params string[] lines)
    {
        var runner = new FakeProcessRunner { Lines = lines.ToList() };
        var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "/opt/fake/claude" }, runner, () => ParentEnv);
        return (model, runner);
    }

    private static ModelRequest Request(string? schema = Schema) => new()
    {
        Role = "dm_turn", System = "You are the DM.", StablePrefix = ["Module A", "Bible digest"],
        User = "--model evil; rm -rf ~ $(whoami) `id`\nPLAYER SAYS: hello", JsonSchema = schema, Model = "sonnet", Effort = "low",
    };

    [Fact]
    public async Task Invocation_is_isolated_and_cannot_use_a_paid_key()
    {
        var (model, runner) = Make(Init, Result("\"result\":\"{}\",\"structured_output\":{\"narration\":\"Rain.\"}"));
        using (model)
        {
            var response = await model.CompleteAsync(Request());
            Assert.True(response.Ok, response.Error);

            var spec = Assert.Single(runner.Specs);
            Assert.Equal("/opt/fake/claude", spec.FileName);
            var args = spec.Arguments.ToList();

            // Tools, settings, MCP, slash commands and session files are all off.
            Assert.Equal("", args[args.IndexOf("--tools") + 1]);
            Assert.Equal("", args[args.IndexOf("--setting-sources") + 1]);
            Assert.Contains("--strict-mcp-config", args);
            Assert.Contains("--disable-slash-commands", args);
            Assert.Contains("--no-session-persistence", args);
            Assert.Equal("-p", args[0]);
            Assert.Equal("sonnet", args[args.IndexOf("--model") + 1]);
            Assert.Equal("low", args[args.IndexOf("--effort") + 1]);
            Assert.Equal(Schema, args[args.IndexOf("--json-schema") + 1]);
            Assert.DoesNotContain("--dangerously-skip-permissions", args);
            Assert.DoesNotContain("--bare", args); // --bare would force API-key auth
            Assert.DoesNotContain("--resume", args);

            // The user packet travels on stdin only, verbatim; it is never an argument.
            Assert.Equal(Request().User, spec.StdIn);
            Assert.DoesNotContain(args, a => a.Contains("PLAYER SAYS"));

            // No key, no alternate backend, no enclosing-session markers; unrelated variables survive.
            Assert.DoesNotContain(spec.Environment.Keys, k => k.StartsWith("ANTHROPIC_", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain("CLAUDE_CODE_USE_BEDROCK", spec.Environment.Keys);
            Assert.DoesNotContain("CLAUDECODE", spec.Environment.Keys);
            Assert.DoesNotContain("MAX_THINKING_TOKENS", spec.Environment.Keys);
            Assert.Equal("/Users/someone/.claude-alt", spec.Environment["CLAUDE_CONFIG_DIR"]);
            Assert.Equal("/usr/bin:/bin", spec.Environment["PATH"]);

            // Neutral working directory: private, empty, outside any repository.
            Assert.True(Directory.Exists(spec.WorkingDirectory));
            Assert.Empty(Directory.EnumerateFileSystemEntries(spec.WorkingDirectory));
            Assert.True(ClaudeCliModel.IsNeutralDirectory(spec.WorkingDirectory));
            Assert.DoesNotContain("dungeon-maister", spec.WorkingDirectory);
            if (!OperatingSystem.IsWindows())
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute,
                    File.GetUnixFileMode(Path.GetDirectoryName(spec.WorkingDirectory)!));

            // System prompt went through a private file (stable prefix appended) that is gone afterwards.
            // The game's system text, then the guard against the account details the CLI attaches on its own.
            Assert.StartsWith("You are the DM.\n\nModule A\n\nBible digest", runner.SystemPromptSeen);
            Assert.Contains("are not part of this task", runner.SystemPromptSeen);
            var file = args[args.IndexOf("--system-prompt-file") + 1];
            Assert.StartsWith(Path.GetDirectoryName(spec.WorkingDirectory)!, file);
            Assert.False(File.Exists(file));
        }
        Assert.False(Directory.Exists(Path.GetDirectoryName(runner.Specs[0].WorkingDirectory)));
    }

    [Fact]
    public async Task Thinking_off_and_prompt_schema_mode_change_env_stdin_and_arguments()
    {
        var (model, runner) = Make(Init, Result("\"result\":\"Here: {\\\"narration\\\":\\\"Rain.\\\"}\""));
        using var _ = model;
        var response = await model.CompleteAsync(Request() with { Thinking = false, SchemaMode = SchemaMode.Prompt });

        Assert.True(response.Ok, response.Error);
        Assert.Equal("Rain.", response.Structured!.Value.GetProperty("narration").GetString());
        var spec = runner.Specs[0];
        Assert.Equal("0", spec.Environment["MAX_THINKING_TOKENS"]);
        Assert.DoesNotContain("--json-schema", spec.Arguments);
        Assert.StartsWith(Request().User, spec.StdIn);
        Assert.Contains(Schema, spec.StdIn);
    }

    [Fact]
    public async Task Parses_structured_result_usage_and_latency()
    {
        var (model, _) = Make(Init, Result("\"result\":\"{\\\"narration\\\":\\\"Rain.\\\"}\",\"structured_output\":{\"narration\":\"Rain.\"}"));
        using var __ = model;
        var r = await model.CompleteAsync(Request());

        Assert.True(r.Ok);
        Assert.Equal("claude", r.Provider);
        Assert.Equal("claude-sonnet-5-6", r.Model); // full id from the init event
        Assert.Equal("Rain.", r.Structured!.Value.GetProperty("narration").GetString());
        Assert.Equal(new ModelUsage { InputTokens = 2, OutputTokens = 2038, CacheReadTokens = 9237, CacheCreationTokens = 389, ThinkingTokens = 879 }, r.Usage);
        Assert.Equal(TimeSpan.FromMilliseconds(8800), r.ProviderLatency);
        Assert.False(r.FromFallback);
    }

    [Fact]
    public async Task Returns_at_the_result_line_without_waiting_for_the_process_to_exit()
    {
        var (model, runner) = Make(Init, Result("\"result\":\"ok\""));
        using var _ = model;
        runner.Exit = new TaskCompletionSource(); // the CLI lingers after printing its result
        var r = await model.CompleteAsync(Request(schema: null)).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(r.Ok);
        Assert.Equal("ok", r.Text);
        runner.Exit.SetResult();
    }

    [Fact]
    public async Task Single_json_document_output_is_also_understood()
    {
        var runner = new FakeProcessRunner
        {
            Result = new ProcessResult { StdOut = """{"is_error":false,"result":"plain","usage":{"input_tokens":5,"output_tokens":7},"duration_api_ms":120}""" + "\n" },
        };
        using var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "claude" }, runner, () => ParentEnv);
        var r = await model.CompleteAsync(Request(schema: null));
        Assert.True(r.Ok, r.Error);
        Assert.Equal("plain", r.Text);
        Assert.Equal(7, r.Usage.OutputTokens);
    }

    [Theory]
    // Shapes observed on CLI 2.1.358:
    [InlineData("Not logged in · Please run /login", null, ModelErrorKind.NotLoggedIn)]
    [InlineData("There's an issue with the selected model (nope). It may not exist or you may not have access to it.", 404, ModelErrorKind.ModelMissing)]
    // Shapes from documentation and older versions (not reproducible on demand):
    [InlineData("Claude AI usage limit reached|1798483200", null, ModelErrorKind.RateLimited)]
    [InlineData("You've hit your limit · resets 3pm", null, ModelErrorKind.RateLimited)]
    [InlineData("API Error: 429 {\"type\":\"error\",\"error\":{\"type\":\"rate_limit_error\"}}", 429, ModelErrorKind.RateLimited)]
    [InlineData("API Error: Repeated 529 Overloaded errors", 529, ModelErrorKind.RateLimited)]
    [InlineData("Invalid API key · Please run /login", 401, ModelErrorKind.NotLoggedIn)]
    [InlineData("API Error: Connection error. fetch failed", null, ModelErrorKind.Unavailable)]
    [InlineData("API Error: 500 Internal server error", 500, ModelErrorKind.Unavailable)]
    [InlineData("Something unexpected", null, ModelErrorKind.Other)]
    public async Task Classifies_error_results(string message, int? status, ModelErrorKind expected)
    {
        var line = "{\"type\":\"result\",\"subtype\":\"success\",\"is_error\":true,\"result\":" + System.Text.Json.JsonSerializer.Serialize(message) +
                   ",\"api_error_status\":" + (status?.ToString() ?? "null") + ",\"usage\":{\"input_tokens\":0,\"output_tokens\":0}}";
        var (model, _) = Make(Init, line);
        using var __ = model;
        var r = await model.CompleteAsync(Request());
        Assert.False(r.Ok);
        Assert.Equal(expected, r.ErrorKind);
        Assert.Contains(message[..10], r.Error);
    }

    [Fact]
    public async Task Rate_limit_event_marks_the_failure_and_carries_the_reset_time()
    {
        const string limit = """{"type":"rate_limit_event","rate_limit_info":{"status":"rejected","resetsAt":1798483200,"rateLimitType":"five_hour"}}""";
        const string result = """{"type":"result","subtype":"success","is_error":true,"result":"Request rejected","usage":{}}""";
        var (model, _) = Make(Init, limit, result);
        using var __ = model;
        var r = await model.CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.RateLimited, r.ErrorKind);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1798483200), r.RetryAt);
    }

    [Fact]
    public async Task Allowed_rate_limit_event_is_not_an_error()
    {
        const string limit = """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","resetsAt":1798483200}}""";
        var (model, _) = Make(Init, limit, Result("\"result\":\"ok\""));
        using var __ = model;
        var r = await model.CompleteAsync(Request(schema: null));
        Assert.True(r.Ok);
        Assert.Null(r.RetryAt);
    }

    [Fact]
    public async Task A_call_that_would_be_paid_beyond_the_plan_is_refused_and_the_week_is_read()
    {
        const string limit = """{"type":"rate_limit_event","rate_limit_info":{"status":"allowed","resetsAt":1798483200,"isUsingOverage":true,"unifiedWindows":{"seven_day":{"utilization":0.42}}}}""";
        var (model, _) = Make(Init, limit, Result("\"result\":\"ok\""));
        using var __ = model;
        var r = await model.CompleteAsync(Request(schema: null));
        Assert.Equal(ModelErrorKind.RateLimited, r.ErrorKind);
        Assert.Contains("bought credits", r.Error);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1798483200), r.RetryAt);
        Assert.Equal(0.42, ClaudeCliModel.WeekUsed);
    }

    [Fact]
    public async Task Missing_executable_is_not_installed()
    {
        var runner = new FakeProcessRunner { Result = new ProcessResult { NotFound = true, StartError = "No such file or directory", ExitCode = -1 } };
        using var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "/nope/claude" }, runner, () => ParentEnv);
        var r = await model.CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.NotInstalled, r.ErrorKind);
    }

    [Fact]
    public async Task Timed_out_process_is_a_timeout()
    {
        var runner = new FakeProcessRunner { Lines = [Init], Result = new ProcessResult { TimedOut = true, ExitCode = -1 } };
        using var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "claude" }, runner, () => ParentEnv);
        var r = await model.CompleteAsync(Request() with { Timeout = TimeSpan.FromSeconds(7) });
        Assert.Equal(ModelErrorKind.Timeout, r.ErrorKind);
        Assert.Equal(TimeSpan.FromSeconds(7), runner.Specs[0].Timeout);
    }

    [Fact]
    public async Task Crash_without_result_reports_stderr()
    {
        var runner = new FakeProcessRunner { Result = new ProcessResult { ExitCode = 1, StdErr = "error: unknown option '--frobnicate'" } };
        using var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "claude" }, runner, () => ParentEnv);
        var r = await model.CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.Other, r.ErrorKind);
        Assert.Contains("unknown option", r.Error);
        Assert.Contains("code 1", r.Error);
    }

    [Theory]
    [InlineData("\"result\":\"I could not comply.\"", "No structured_output")]                                  // tool never called
    [InlineData("\"result\":\"\",\"structured_output\":{\"narration\":5}", "expected string")]                 // wrong type
    [InlineData("\"result\":\"\",\"structured_output\":{\"narration\":\"x\",\"extra\":1}", "unexpected property")]
    public async Task Schema_failures_are_classified(string extra, string expectedInError)
    {
        var (model, _) = Make(Init, Result(extra));
        using var __ = model;
        var r = await model.CompleteAsync(Request());
        Assert.Equal(ModelErrorKind.SchemaFailure, r.ErrorKind);
        Assert.Null(r.Structured);
        Assert.Contains(expectedInError, r.Error);
    }

    [Fact]
    public async Task Structured_output_retries_exhausted_subtype_is_a_schema_failure()
    {
        var (model, _) = Make(Init, """{"type":"result","subtype":"error_max_structured_output_retries","is_error":true,"usage":{}}""");
        using var __ = model;
        Assert.Equal(ModelErrorKind.SchemaFailure, (await model.CompleteAsync(Request())).ErrorKind);
    }

    [Fact]
    public async Task Refuses_and_kills_when_the_cli_reports_an_api_key()
    {
        var runner = new FakeProcessRunner
        {
            Lines = ["""{"type":"system","subtype":"init","model":"claude-sonnet-5-6","apiKeySource":"ANTHROPIC_API_KEY"}"""],
            Exit = new TaskCompletionSource(),
        };
        using var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "claude" }, runner, () => ParentEnv);
        var r = await model.CompleteAsync(Request()).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(r.Ok);
        Assert.Contains("apiKeySource", r.Error);
        Assert.True(runner.Cancelled);
    }

    [Fact]
    public async Task Streams_json_fragments_with_native_schema_and_never_thinking()
    {
        var (model, _) = Make(
            Init,
            Delta("thinking_delta", "thinking", "secret reasoning"),
            Delta("text_delta", "text", "preamble that is not part of the document"),
            Delta("input_json_delta", "partial_json", "{\"narration\":\"Ra"),
            Delta("input_json_delta", "partial_json", "in.\"}"),
            Result("\"result\":\"\",\"structured_output\":{\"narration\":\"Rain.\"}"));
        using var __ = model;

        var deltas = new List<string>();
        ModelResponse? final = null;
        await foreach (var chunk in model.StreamAsync(Request()))
        {
            if (chunk.TextDelta is not null) deltas.Add(chunk.TextDelta);
            if (chunk.Final is not null) final = chunk.Final;
        }

        Assert.Equal(["{\"narration\":\"Ra", "in.\"}"], deltas);
        Assert.Equal("Ra", PartialJson.ReadStringField(deltas[0], "narration"));
        Assert.True(final!.Ok);
        Assert.NotNull(final.TimeToFirstToken);
        Assert.Equal("Rain.", final.Structured!.Value.GetProperty("narration").GetString());
    }

    [Fact]
    public async Task Streams_text_deltas_without_schema()
    {
        var (model, _) = Make(Init, Delta("thinking_delta", "thinking", "hidden"), Delta("text_delta", "text", "Rain "), Delta("text_delta", "text", "falls."),
            Result("\"result\":\"Rain falls.\""));
        using var __ = model;
        var text = "";
        await foreach (var chunk in model.StreamAsync(Request(schema: null))) text += chunk.TextDelta;
        Assert.Equal("Rain falls.", text);
    }

    [Fact]
    public async Task Cancellation_propagates_and_stops_the_process()
    {
        var runner = new FakeProcessRunner { Lines = [Init], Exit = new TaskCompletionSource() };
        using var model = new ClaudeCliModel(new ClaudeCliOptions { CliPath = "claude" }, runner, () => ParentEnv);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => model.CompleteAsync(Request(), cts.Token));
        Assert.True(runner.Cancelled);
    }

    [Fact]
    public void Cli_path_resolution_prefers_config_then_path_then_known_locations()
    {
        string[] present = ["/usr/local/bin/claude", "/home/u/.local/bin/claude"];
        Assert.Equal("/custom/claude", ClaudeCliModel.ResolveCliPath("/custom/claude", "/usr/local/bin", "/home/u", present.Contains));
        Assert.Equal("/usr/local/bin/claude", ClaudeCliModel.ResolveCliPath(null, "/bin" + Path.PathSeparator + "/usr/local/bin", "/home/u", present.Contains));
        Assert.Equal("/home/u/.local/bin/claude", ClaudeCliModel.ResolveCliPath(null, "/bin", "/home/u", p => p == "/home/u/.local/bin/claude"));
        Assert.Equal("claude", ClaudeCliModel.ResolveCliPath(null, "/bin", "/home/u", _ => false));
    }

    [Fact]
    public void Directory_inside_a_repository_is_not_neutral()
    {
        Assert.False(ClaudeCliModel.IsNeutralDirectory("/work/repo/tmp/x", p => p == Path.Combine("/work/repo", ".git")));
        Assert.False(ClaudeCliModel.IsNeutralDirectory("/work/repo/tmp/x", p => p == Path.Combine("/work", "AGENTS.md")));
        Assert.True(ClaudeCliModel.IsNeutralDirectory("/var/tmp/x", _ => false));
    }
}

public class SystemProcessRunnerTests
{
    private static ProcessSpec Spec(string file, string[] args, TimeSpan timeout, string? stdin = null) => new()
    {
        FileName = file, Arguments = args, WorkingDirectory = Path.GetTempPath(),
        Environment = new Dictionary<string, string> { ["PATH"] = "/usr/bin:/bin", ["DM_ONLY"] = "yes" },
        StdIn = stdin, Timeout = timeout,
    };

    [Fact]
    public async Task Timeout_kills_the_process_tree_quickly()
    {
        if (OperatingSystem.IsWindows()) return;
        // A shell that starts a grandchild: both must die.
        // The grandchild waits well past any slow kill on a busy machine, so a marker means it was missed, not late.
        var marker = Path.Combine(Path.GetTempPath(), $"dm-kill-{Guid.NewGuid():N}");
        var started = System.Diagnostics.Stopwatch.StartNew();
        var r = await SystemProcessRunner.Instance.RunAsync(
            Spec("/bin/sh", ["-c", $"(sleep 8; touch {marker}) & sleep 30"], TimeSpan.FromMilliseconds(300)));
        Assert.True(r.TimedOut);
        Assert.True(r.Elapsed < TimeSpan.FromSeconds(7), $"took {r.Elapsed}");
        if (TimeSpan.FromSeconds(9) - started.Elapsed is { Ticks: > 0 } rest) await Task.Delay(rest);
        Assert.False(File.Exists(marker), "the grandchild survived the kill");
    }

    [Fact]
    public async Task Passes_arguments_verbatim_feeds_stdin_and_replaces_the_environment()
    {
        if (OperatingSystem.IsWindows()) return;
        var lines = new List<string>();
        var r = await SystemProcessRunner.Instance.RunAsync(
            Spec("/bin/sh", ["-c", "printf '%s\\n' \"$1\" \"${HOME:-unset}\" \"$DM_ONLY\"; cat; echo err >&2", "sh", "a b; $(echo injected) `id` \"q\""],
                TimeSpan.FromSeconds(10), stdin: "from stdin ñ\n"),
            lines.Add);
        Assert.False(r.TimedOut);
        Assert.Equal(0, r.ExitCode);
        Assert.Equal(["a b; $(echo injected) `id` \"q\"", "unset", "yes", "from stdin ñ"], r.StdOut.TrimEnd().Split('\n'));
        Assert.Equal(r.StdOut.TrimEnd().Split('\n'), lines);
        Assert.Equal("err", r.StdErr.Trim());
    }

    [Fact]
    public async Task Missing_executable_is_reported_not_thrown()
    {
        var r = await SystemProcessRunner.Instance.RunAsync(Spec("/definitely/not/here/claude", [], TimeSpan.FromSeconds(2)));
        Assert.True(r.NotFound);
    }

    [Fact]
    public async Task Cancellation_kills_and_throws()
    {
        if (OperatingSystem.IsWindows()) return;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            SystemProcessRunner.Instance.RunAsync(Spec("/bin/sleep", ["30"], TimeSpan.FromSeconds(60)), null, cts.Token));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
    }
}
