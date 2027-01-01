using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace Dm.Core.Llm;

public sealed record ClaudeCliOptions
{
    /// <summary>Explicit path to the CLI. Null: first `claude` on PATH, then ~/.local/bin/claude and Homebrew paths.</summary>
    public string? CliPath { get; init; }
    public string DefaultModel { get; init; } = "sonnet";
    public string? DefaultEffort { get; init; }
}

/// <summary>
/// Claude through the locally logged-in Claude Code CLI (`claude -p`), on the owner's subscription.
/// Each call is one stateless child process: own system prompt, no tools, no MCP, no settings, no session
/// file, a neutral working directory, and an environment without any Anthropic API key.
/// </summary>
public sealed partial class ClaudeCliModel : IChatModel, IDisposable
{
    public const string ProviderName = "claude";

    private readonly ClaudeCliOptions _options;
    private readonly IProcessRunner _runner;
    private readonly Func<IReadOnlyDictionary<string, string>> _environment;
    private readonly Lazy<string> _cliPath;
    private readonly object _dirLock = new();
    private string? _privateDir;
    private bool _disposed;

    public ClaudeCliModel(
        ClaudeCliOptions? options = null,
        IProcessRunner? runner = null,
        Func<IReadOnlyDictionary<string, string>>? environment = null)
    {
        _options = options ?? new ClaudeCliOptions();
        _runner = runner ?? SystemProcessRunner.Instance;
        _environment = environment ?? ReadProcessEnvironment;
        _cliPath = new Lazy<string>(() => ResolveCliPath(
            _options.CliPath,
            _environment().GetValueOrDefault("PATH"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            File.Exists));
    }

    public string Provider => ProviderName;

    // ---------------------------------------------------------------- invocation building (pure, unit-tested)

    /// <summary>
    /// The argument vector. The user packet is not in it: it goes through stdin, so prompt size and content
    /// can never hit argv limits or be mistaken for a flag.
    /// </summary>
    internal const string HostContextGuard =
        "\n\nAny account, machine or calendar details the host program attaches to this conversation (an e-mail address, a person's name, " +
        "file paths, today's date) are not part of this task. Never use, mention or derive anything from them: no name, word or date taken from them may appear in what you write.";

    public static IReadOnlyList<string> BuildArguments(ModelRequest request, string model, string? effort, string systemPromptFile)
    {
        var args = new List<string>
        {
            "-p",
            "--model", model,
            "--system-prompt-file", systemPromptFile,
            "--tools", "",                 // no built-in tools
            "--setting-sources", "",       // no user/project/local settings, hooks or permissions
            "--strict-mcp-config",         // no MCP servers
            "--disable-slash-commands",    // no skills or commands
            "--output-format", "stream-json",
            "--include-partial-messages",
            "--verbose",                   // required by stream-json in print mode
        };
        if (request.Seat is null) args.Add("--no-session-persistence");    // nothing written to ~/.claude/projects
        else if (request.Seat.ResumeId is { } resume) { args.Add("--resume"); args.Add(resume); args.Add("--fork-session"); }
        if (request.Seat?.ToolsUrl is { } url)
        {
            // The only tools there are: ours, which read the record. Files, commands and the web stay off (--tools "").
            args.Add("--mcp-config"); args.Add("{\"mcpServers\":{\"table\":{\"type\":\"http\",\"url\":\"" + url + "\"}}}");
            args.Add("--allowedTools"); args.Add("mcp__table");
        }
        if (!string.IsNullOrEmpty(effort)) { args.Add("--effort"); args.Add(effort); }
        if (UsesNativeSchema(request)) { args.Add("--json-schema"); args.Add(request.JsonSchema!); }
        return args;
    }

    public static bool UsesNativeSchema(ModelRequest request) =>
        request.JsonSchema is not null && request.SchemaMode != SchemaMode.Prompt
        && request.Seat is null;   // the schema is a tool, and tools come first in the cache: changing it would throw the conversation out

    /// <summary>What is written to the child's stdin.</summary>
    public static string BuildStdin(ModelRequest request) =>
        request.Seat is { } seat ? seat.User
        : request.JsonSchema is not null && request.SchemaMode == SchemaMode.Prompt
            ? request.User + PromptSchemaInstruction(request.JsonSchema)
            : request.User;

    internal static string PromptSchemaInstruction(string schema) =>
        "\n\nAnswer with one JSON object only: no code fence, no commentary before or after. " +
        "Write the properties in the order the schema lists them. It must conform to this JSON Schema:\n" + schema;

    /// <summary>
    /// The child's whole environment: the parent's minus everything that could select a paid key, another
    /// backend or an enclosing Claude Code session. CLAUDE_CONFIG_DIR and CLAUDE_CODE_OAUTH_TOKEN (both
    /// subscription login mechanisms) are kept.
    /// </summary>
    public static IReadOnlyDictionary<string, string> BuildEnvironment(IReadOnlyDictionary<string, string> parent, ModelRequest request)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in parent)
        {
            if (IsScrubbed(key)) continue;
            env[key] = value;
        }
        if (request.Thinking == false) env["MAX_THINKING_TOKENS"] = "0";
        return env;
    }

    private static readonly string[] KeptClaudeVariables = ["CLAUDE_CONFIG_DIR", "CLAUDE_CODE_OAUTH_TOKEN"];

    public static bool IsScrubbed(string key)
    {
        var k = key.ToUpperInvariant();
        if (KeptClaudeVariables.Contains(k)) return false;
        return k.StartsWith("ANTHROPIC_", StringComparison.Ordinal)   // API key, auth token, base URL, model overrides
            || k.StartsWith("CLAUDE", StringComparison.Ordinal)        // CLAUDECODE, CLAUDE_CODE_USE_BEDROCK/VERTEX, entrypoint...
            || k.StartsWith("AWS_BEARER_TOKEN", StringComparison.Ordinal)
            || k == "MAX_THINKING_TOKENS";
    }

    public static string ResolveCliPath(string? configured, string? pathVariable, string home, Func<string, bool> exists)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return configured;
        var names = OperatingSystem.IsWindows() ? new[] { "claude.exe", "claude.cmd", "claude" } : ["claude"];
        var dirs = (pathVariable ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries).ToList();
        dirs.Add(Path.Combine(home, ".local", "bin"));
        dirs.Add(Path.Combine(home, ".claude", "local"));
        dirs.Add("/opt/homebrew/bin");
        dirs.Add("/usr/local/bin");
        foreach (var dir in dirs)
            foreach (var name in names)
            {
                var candidate = Path.Combine(dir, name);
                if (exists(candidate)) return candidate;
            }
        return "claude"; // the runner will report NotFound
    }

    /// <summary>True when no ancestor of <paramref name="dir"/> holds a repository or agent instruction file.</summary>
    public static bool IsNeutralDirectory(string dir, Func<string, bool>? exists = null)
    {
        exists ??= p => File.Exists(p) || Directory.Exists(p);
        string[] markers = [".git", "CLAUDE.md", "AGENTS.md", ".claude"];
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        for (var d = new DirectoryInfo(dir); d is not null; d = d.Parent)
        {
            // ~/.claude is the CLI's own config home, not a project marker.
            var here = d.FullName == home ? markers.Where(m => m != ".claude") : markers;
            if (here.Any(m => exists(Path.Combine(d.FullName, m)))) return false;
        }
        return true;
    }

    // ---------------------------------------------------------------- calls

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
            stop.Cancel(); // consumer stopped early: kill the child
            try { await run.ConfigureAwait(false); } catch (OperationCanceledException) { }
        }
    }

    private async Task<ModelResponse> RunAsync(ModelRequest request, Action<string>? onDelta, CancellationToken ct)
    {
        if (request.Seat is not { ResumeId: not null } seat) return await RunOnceAsync(request, onDelta, ct).ConfigureAwait(false);
        bool spoke = false;
        var response = await RunOnceAsync(request, d => { spoke = true; onDelta?.Invoke(d); }, ct).ConfigureAwait(false);
        if (spoke || response.ErrorKind != ModelErrorKind.Other) return response;
        // The conversation is gone (cleaned up, another machine): the engine's record is enough to begin a new one.
        var renewed = await RunOnceAsync(request with { Seat = seat with { ResumeId = null, User = seat.FreshUser } }, onDelta, ct).ConfigureAwait(false);
        return renewed with { SeatRenewed = true };
    }

    /// <summary>Conversations are looked up by working directory, so theirs is always the same one.</summary>
    private static string TableDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), "dungeon-maister-table", "cwd");
        Directory.CreateDirectory(dir);
        if (Interlocked.Exchange(ref _swept, 1) == 0) _ = Task.Run(() => SweepConversations(ConversationFolder(dir), DateTime.UtcNow - KeepConversations));
        return dir;
    }

    /// <summary>The share (0-1) of the plan's week used, as the CLI last said it; null before it has.</summary>
    public static double? WeekUsed { get; internal set; }

    /// <summary>An older save opens all the same: the DM then begins anew from the record.</summary>
    private static readonly TimeSpan KeepConversations = TimeSpan.FromDays(3);
    private static int _swept;

    /// <summary>Where the CLI keeps the conversations held in one directory: a folder named after it.</summary>
    internal static string ConversationFolder(string dir)
    {
        string home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } set ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        string real = OperatingSystem.IsMacOS() && dir.StartsWith("/var/", StringComparison.Ordinal) ? "/private" + dir : dir;
        return Path.Combine(home, "projects", Regex.Replace(real, "[^A-Za-z0-9]", "-"));
    }

    /// <summary>Every call leaves a file of about half a megabyte. Only files of the table's own folder are ever touched.</summary>
    public static int SweepConversations(string folder, DateTime before)
    {
        if (!folder.EndsWith("-dungeon-maister-table-cwd", StringComparison.Ordinal) || !Directory.Exists(folder)) return 0;
        int gone = 0;
        foreach (string file in Directory.EnumerateFiles(folder, "*.jsonl"))
            try { if (File.GetLastWriteTimeUtc(file) < before) { File.Delete(file); gone++; } }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        return gone;
    }

    private async Task<ModelResponse> RunOnceAsync(ModelRequest request, Action<string>? onDelta, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var clock = Stopwatch.StartNew();
        var model = request.Model ?? _options.DefaultModel;
        var effort = request.Effort ?? _options.DefaultEffort;

        string cwd, systemFile;
        try
        {
            cwd = EnsurePrivateDirectory();
            if (!IsNeutralDirectory(cwd))
                return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Other,
                    $"Refusing to run: the temp directory {cwd} is inside a repository or agent-configured folder.");
            systemFile = Path.Combine(Path.GetDirectoryName(cwd)!, $"system-{Guid.NewGuid():N}.txt");
            if (request.Seat is not null) cwd = TableDirectory();
            var system = request.Seat?.System ?? request.ComposeSystem();
            // The CLI adds the account's e-mail address, the working directory and today's date to what the model sees
            // (measured: a bare probe quotes all three). None of it belongs to the game.
            await File.WriteAllTextAsync(systemFile, (system.Length == 0 ? "Follow the user's instructions exactly." : system) + HostContextGuard,
                new UTF8Encoding(false), ct).ConfigureAwait(false);
        }
        catch (IOException e)
        {
            return ModelResponse.Failure(ProviderName, model, ModelErrorKind.Other, "Could not prepare the private temp directory: " + e.Message);
        }

        var spec = new ProcessSpec
        {
            FileName = _cliPath.Value,
            Arguments = BuildArguments(request, model, effort, systemFile),
            WorkingDirectory = cwd,
            Environment = BuildEnvironment(_environment(), request),
            StdIn = BuildStdin(request),
            Timeout = request.Timeout,
        };

        var state = new ClaudeStreamState(UsesNativeSchema(request));
        var resultSeen = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var kill = CancellationTokenSource.CreateLinkedTokenSource(ct);
        TimeSpan? firstToken = null;

        // Diagnostics (opt-in): DM_LLM_TRACE=<dir> writes the system prompt, stdin, schema and every stream line with its arrival time.
        StreamWriter? traceLog = null;
        if (Environment.GetEnvironmentVariable("DM_LLM_TRACE") is { Length: > 0 } traceDir)
        {
            try
            {
                Directory.CreateDirectory(traceDir);
                string stem = Path.Combine(traceDir, $"{DateTime.UtcNow:HHmmss-fff}-{request.Role}-{model}");
                File.WriteAllText(stem + ".system.txt", request.ComposeSystem());
                File.WriteAllText(stem + ".stdin.txt", spec.StdIn ?? "");
                if (request.JsonSchema is not null) File.WriteAllText(stem + ".schema.json", request.JsonSchema);
                traceLog = new StreamWriter(stem + ".stream.jsonl") { AutoFlush = true };
            }
            catch (IOException) { traceLog = null; }
        }

        void OnLine(string line)
        {
            if (traceLog is not null) lock (traceLog) { try { traceLog.WriteLine($"{clock.ElapsedMilliseconds}\t{line}"); } catch (Exception) { } }
            var delta = state.Accept(line);
            if (delta is { Length: > 0 })
            {
                firstToken ??= clock.Elapsed;
                onDelta?.Invoke(delta);
            }
            if (state.PaidKeySource is not null || state.OnBoughtCredits) kill.Cancel();
            if (state.Result is not null) resultSeen.TrySetResult();
        }

        var run = _runner.RunAsync(spec, OnLine, kill.Token);
        var winner = await Task.WhenAny(run, resultSeen.Task).ConfigureAwait(false);

        ProcessResult? process = null;
        if (winner == run)
        {
            try { process = await run.ConfigureAwait(false); }
            catch (OperationCanceledException) when ((state.PaidKeySource is not null || state.OnBoughtCredits) && !ct.IsCancellationRequested) { }
            finally { TryDelete(systemFile); }
        }
        else
        {
            // The result line is out; the CLI needs another ~0.6 s to shut down. Do not make the player wait.
            _ = run.ContinueWith(t => { _ = t.Exception; TryDelete(systemFile); }, CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        var response = BuildResponse(request, model, state, process, clock.Elapsed);
        return response with { TimeToFirstToken = firstToken, SessionId = request.Seat is null ? null : state.SessionId, PromptTokens = state.PromptTokens };
    }

    // ---------------------------------------------------------------- result interpretation (pure, unit-tested)

    public static ModelResponse BuildResponse(ModelRequest request, string model, ClaudeStreamState state, ProcessResult? process, TimeSpan latency)
    {
        ModelResponse Fail(ModelErrorKind kind, string error) =>
            new() { Provider = ProviderName, Model = state.Model ?? model, ErrorKind = kind, Error = error, Latency = latency, RetryAt = state.RetryAt };

        if (state.PaidKeySource is { } source)
            return Fail(ModelErrorKind.Other, $"Refused: the CLI reported apiKeySource \"{source}\". Only the subscription login may be used.");
        if (state.OnBoughtCredits)
            return Fail(ModelErrorKind.RateLimited, "Refused: the plan's allowance is used up and the CLI was going on against bought credits.");

        if (state.Result is null && process is not null)
        {
            if (process.NotFound) return Fail(ModelErrorKind.NotInstalled, "Claude CLI not found: " + process.StartError);
            if (process.TimedOut) return Fail(ModelErrorKind.Timeout, $"Claude CLI did not answer within {request.Timeout.TotalSeconds:0.#} s; the process tree was killed.");
            // `--output-format json` style single document, or an error printed without a result line.
            foreach (var line in process.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries)) state.Accept(line);
            if (state.Result is null)
            {
                var text = (process.StdErr + "\n" + process.StdOut).Trim();
                return Fail(Classify(text, null), $"Claude CLI exited with code {process.ExitCode}: {Truncate(text, 400)}");
            }
        }

        var r = state.Result!.Value;
        var usage = ReadUsage(r);
        var text2 = r.TryGetProperty("result", out var res) && res.ValueKind == JsonValueKind.String ? res.GetString()! : "";
        var response = new ModelResponse
        {
            Provider = ProviderName,
            Model = state.Model ?? model,
            Text = text2,
            Usage = usage,
            Latency = latency,
            ProviderLatency = r.TryGetProperty("duration_api_ms", out var api) && api.ValueKind == JsonValueKind.Number && api.TryGetInt64(out var ms) ? TimeSpan.FromMilliseconds(ms) : null,
            RetryAt = state.RetryAt,
        };

        var isError = r.TryGetProperty("is_error", out var ie) && ie.ValueKind == JsonValueKind.True;
        var subtype = r.TryGetProperty("subtype", out var st) && st.ValueKind == JsonValueKind.String ? st.GetString()! : "";
        int? status = r.TryGetProperty("api_error_status", out var aes) && aes.ValueKind == JsonValueKind.Number && aes.TryGetInt32(out var code) ? code : null;

        if (subtype.Contains("structured_output", StringComparison.OrdinalIgnoreCase))
            return response with { ErrorKind = ModelErrorKind.SchemaFailure, Error = "The CLI gave up on structured output: " + subtype };
        if (isError || subtype.StartsWith("error", StringComparison.Ordinal))
        {
            var kind = state.RateLimitRejected ? ModelErrorKind.RateLimited : Classify(text2 + " " + subtype, status);
            return response with { ErrorKind = kind, Error = Truncate(text2.Length > 0 ? text2 : subtype, 400) };
        }

        if (!UsesNativeSchema(request)) return StructuredOutput.Finish(request, response);

        if (r.TryGetProperty("structured_output", out var so) && so.ValueKind == JsonValueKind.Object)
            return StructuredOutput.Finish(request, response with { Text = so.GetRawText() }, so.Clone());
        // Rare: the model answered in text instead of calling the structured-output tool.
        var recovered = StructuredOutput.Finish(request, response);
        return recovered.Ok ? recovered : recovered with { Error = "No structured_output in the CLI result. " + recovered.Error };
    }

    public static ModelUsage ReadUsage(JsonElement result)
    {
        if (!result.TryGetProperty("usage", out var u) || u.ValueKind != JsonValueKind.Object) return ModelUsage.Empty;
        int Int(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;
        return new ModelUsage
        {
            InputTokens = Int(u, "input_tokens"),
            OutputTokens = Int(u, "output_tokens"),
            CacheReadTokens = Int(u, "cache_read_input_tokens"),
            CacheCreationTokens = Int(u, "cache_creation_input_tokens"),
            ThinkingTokens = u.TryGetProperty("output_tokens_details", out var d) && d.ValueKind == JsonValueKind.Object ? Int(d, "thinking_tokens") : 0,
        };
    }

    /// <summary>Maps CLI error text and HTTP status to an error kind. Shapes marked (observed) were seen on 2.1.358.</summary>
    public static ModelErrorKind Classify(string text, int? apiStatus)
    {
        if (apiStatus is 401 or 403 || NotLoggedInPattern().IsMatch(text)) return ModelErrorKind.NotLoggedIn; // "Not logged in · Please run /login" (observed)
        if (apiStatus is 429 or 529 || RateLimitPattern().IsMatch(text)) return ModelErrorKind.RateLimited;
        if (apiStatus is 404 || ModelPattern().IsMatch(text)) return ModelErrorKind.ModelMissing;             // "issue with the selected model" + 404 (observed)
        if (apiStatus >= 500 || NetworkPattern().IsMatch(text)) return ModelErrorKind.Unavailable;
        return ModelErrorKind.Other;
    }

    [GeneratedRegex(@"not logged in|/login|invalid api key|authentication[_ ]error|oauth token (has )?expired|unauthorized", RegexOptions.IgnoreCase)]
    private static partial Regex NotLoggedInPattern();

    [GeneratedRegex(@"usage limit|rate[_ -]?limit|limit reached|hit your limit|reached your .{0,40}limit|too many requests|overloaded|out of (extra )?usage", RegexOptions.IgnoreCase)]
    private static partial Regex RateLimitPattern();

    [GeneratedRegex(@"issue with the selected model|unrecognized_model|model .{0,60}(not exist|not found)", RegexOptions.IgnoreCase)]
    private static partial Regex ModelPattern();

    [GeneratedRegex(@"ECONNREFUSED|ECONNRESET|ENOTFOUND|ETIMEDOUT|EAI_AGAIN|fetch failed|network|connection error|unable to connect|internal server error|service unavailable", RegexOptions.IgnoreCase)]
    private static partial Regex NetworkPattern();

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "…";

    // ---------------------------------------------------------------- private temp directory

    /// <summary>Creates (once) a 0700 per-process directory and returns its empty `cwd` child.</summary>
    private string EnsurePrivateDirectory()
    {
        lock (_dirLock)
        {
            if (_privateDir is null || !Directory.Exists(_privateDir))
            {
                _privateDir = Directory.CreateTempSubdirectory("dm-llm-").FullName; // user-only permissions on Unix
                AppDomain.CurrentDomain.ProcessExit += (_, _) => DeletePrivateDirectory();
            }
            var cwd = Path.Combine(_privateDir, "cwd");
            Directory.CreateDirectory(cwd);
            return cwd;
        }
    }

    private void DeletePrivateDirectory()
    {
        lock (_dirLock)
        {
            if (_privateDir is null) return;
            try { Directory.Delete(_privateDir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            _privateDir = null;
        }
    }

    private static void TryDelete(string file)
    {
        try { File.Delete(file); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DeletePrivateDirectory();
    }

    private static IReadOnlyDictionary<string, string> ReadProcessEnvironment()
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry e in Environment.GetEnvironmentVariables())
            if (e.Key is string k && e.Value is string v) d[k] = v;
        return d;
    }
}

/// <summary>Folds the CLI's stream-json lines into deltas and a final result. One instance per call.</summary>
public sealed class ClaudeStreamState(bool nativeSchema)
{
    private readonly object _lock = new();

    /// <summary>The `result` event, once seen.</summary>
    public JsonElement? Result { get; private set; }
    /// <summary>The full model id from the init event, e.g. claude-sonnet-5-6.</summary>
    public string? Model { get; private set; }
    public string? SessionId { get; private set; }
    public int PromptTokens { get; private set; }
    /// <summary>Non-null when the init event says the CLI is authenticating with an API key.</summary>
    public string? PaidKeySource { get; private set; }
    public bool RateLimitRejected { get; private set; }
    /// <summary>The call is being paid for beyond the plan.</summary>
    public bool OnBoughtCredits { get; private set; }
    public DateTimeOffset? RetryAt { get; private set; }

    /// <summary>
    /// Consumes one stdout line. Returns the visible text it adds: text deltas normally, or fragments of the
    /// JSON document (the StructuredOutput tool input) when a native schema is in use. Thinking is never returned.
    /// </summary>
    public string? Accept(string line)
    {
        if (line.Length == 0 || line[0] != '{') return null;
        JsonElement o;
        try
        {
            using var doc = JsonDocument.Parse(line);
            o = doc.RootElement.Clone();
        }
        catch (JsonException) { return null; }

        var type = o.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
        lock (_lock)
        {
            switch (type)
            {
                case "system" when o.TryGetProperty("subtype", out var st) && st.ValueKind == JsonValueKind.String && st.GetString() == "init":
                    if (o.TryGetProperty("session_id", out var sid) && sid.ValueKind == JsonValueKind.String) SessionId = sid.GetString();
                    if (o.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.String) Model = m.GetString();
                    if (o.TryGetProperty("apiKeySource", out var k) && k.ValueKind == JsonValueKind.String && k.GetString() is { } source &&
                        !source.Equals("none", StringComparison.OrdinalIgnoreCase))
                        PaidKeySource = source;
                    return null;

                case "rate_limit_event" when o.TryGetProperty("rate_limit_info", out var info) && info.ValueKind == JsonValueKind.Object:
                    var status = info.TryGetProperty("status", out var s) && s.ValueKind == JsonValueKind.String ? s.GetString() : null;
                    if (info.TryGetProperty("unifiedWindows", out var windows) && windows.ValueKind == JsonValueKind.Object && windows.TryGetProperty("seven_day", out var week)
                        && week.ValueKind == JsonValueKind.Object && week.TryGetProperty("utilization", out var used) && used.ValueKind == JsonValueKind.Number)
                        ClaudeCliModel.WeekUsed = used.GetDouble();
                    // Past the plan's allowance the account may go on against bought credits. Never here: it counts as the limit reached.
                    bool paid = info.TryGetProperty("isUsingOverage", out var over) && over.ValueKind == JsonValueKind.True;
                    if (paid || status is not null && !status.StartsWith("allowed", StringComparison.Ordinal))
                    {
                        RateLimitRejected = true;
                        OnBoughtCredits |= paid;
                        if (info.TryGetProperty("resetsAt", out var reset) && reset.ValueKind == JsonValueKind.Number && reset.TryGetInt64(out var unix))
                            RetryAt = DateTimeOffset.FromUnixTimeSeconds(unix);
                    }
                    return null;

                case "stream_event" when o.TryGetProperty("event", out var ev) && ev.ValueKind == JsonValueKind.Object:
                    if (ev.TryGetProperty("type", out var step) && step.GetString() == "message_start" && ev.TryGetProperty("message", out var begun) && ClaudeCliModel.ReadUsage(begun) is { } u)
                        PromptTokens = u.InputTokens + u.CacheReadTokens + u.CacheCreationTokens;
                    if (!ev.TryGetProperty("type", out var et) || et.GetString() != "content_block_delta") return null;
                    if (!ev.TryGetProperty("delta", out var delta) || delta.ValueKind != JsonValueKind.Object || !delta.TryGetProperty("type", out var dt)) return null;
                    return dt.GetString() switch
                    {
                        "text_delta" when !nativeSchema => delta.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() : null,
                        "input_json_delta" when nativeSchema => delta.TryGetProperty("partial_json", out var pj) && pj.ValueKind == JsonValueKind.String ? pj.GetString() : null,
                        _ => null,
                    };

                case "result":
                    Result = o;
                    return null;

                // `--output-format json` prints one object without a type discriminator on some versions.
                case null when o.TryGetProperty("is_error", out _) && o.TryGetProperty("usage", out _):
                    Result = o;
                    return null;

                default:
                    return null;
            }
        }
    }
}
