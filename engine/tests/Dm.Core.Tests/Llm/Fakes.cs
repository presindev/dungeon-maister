using System.Net;
using System.Text;
using Dm.Core.Llm;

namespace Dm.Core.Tests.Llm;

/// <summary>Records the spec and plays back stdout lines; never starts a process.</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    public List<ProcessSpec> Specs { get; } = [];
    public List<string> Lines { get; set; } = [];
    public ProcessResult Result { get; set; } = new();
    /// <summary>When set, the "process" keeps running after its lines until this completes or it is cancelled.</summary>
    public TaskCompletionSource? Exit { get; set; }
    public bool Cancelled { get; private set; }
    /// <summary>Content of the --system-prompt-file at the time of the call.</summary>
    public string? SystemPromptSeen { get; private set; }

    public async Task<ProcessResult> RunAsync(ProcessSpec spec, Action<string>? onStdOutLine = null, CancellationToken ct = default)
    {
        Specs.Add(spec);
        var i = spec.Arguments.ToList().IndexOf("--system-prompt-file");
        if (i >= 0 && File.Exists(spec.Arguments[i + 1])) SystemPromptSeen = File.ReadAllText(spec.Arguments[i + 1]);
        foreach (var line in Lines) onStdOutLine?.Invoke(line);
        if (Exit is not null)
        {
            try { await Exit.Task.WaitAsync(ct); }
            catch (OperationCanceledException) { Cancelled = true; throw; }
        }
        return Result with { StdOut = Result.StdOut.Length > 0 ? Result.StdOut : string.Join('\n', Lines) };
    }
}

internal sealed class FakeHttpHandler(Func<HttpRequestMessage, string, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<(string Url, string Body)> Calls { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Calls.Add((request.RequestUri!.ToString(), body));
        return respond(request, body);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}

internal sealed class ManualTime(DateTimeOffset start) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = start;
    public override DateTimeOffset GetUtcNow() => Now;
    public void Advance(TimeSpan by) => Now += by;
}

/// <summary>Runs only when DM_LIVE_LLM=1: these tests call the real Claude CLI and the local Ollama server.</summary>
public sealed class LiveFactAttribute : FactAttribute
{
    public LiveFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("DM_LIVE_LLM") != "1")
            Skip = "Live model test. Set DM_LIVE_LLM=1 to run (uses the Claude subscription and Ollama).";
    }
}
