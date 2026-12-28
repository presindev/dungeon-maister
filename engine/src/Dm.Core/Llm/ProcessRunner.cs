using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace Dm.Core.Llm;

/// <summary>Everything needed to start a child process. No shell is involved at any point.</summary>
public sealed record ProcessSpec
{
    public required string FileName { get; init; }
    /// <summary>Passed one by one through ProcessStartInfo.ArgumentList; never joined into a command line.</summary>
    public required IReadOnlyList<string> Arguments { get; init; }
    public required string WorkingDirectory { get; init; }
    /// <summary>The complete environment of the child. Nothing else is inherited.</summary>
    public required IReadOnlyDictionary<string, string> Environment { get; init; }
    public string? StdIn { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(90);
}

public sealed record ProcessResult
{
    public int ExitCode { get; init; }
    public string StdOut { get; init; } = "";
    public string StdErr { get; init; } = "";
    public bool TimedOut { get; init; }
    /// <summary>The executable could not be started (missing or not executable).</summary>
    public bool NotFound { get; init; }
    public string? StartError { get; init; }
    public TimeSpan Elapsed { get; init; }
}

public interface IProcessRunner
{
    /// <summary>
    /// Runs to completion, or kills the whole process tree on timeout or cancellation.
    /// <paramref name="onStdOutLine"/> receives each stdout line as it arrives (for streaming).
    /// Cancellation throws <see cref="OperationCanceledException"/> after the kill.
    /// </summary>
    Task<ProcessResult> RunAsync(ProcessSpec spec, Action<string>? onStdOutLine = null, CancellationToken ct = default);
}

public sealed class SystemProcessRunner : IProcessRunner
{
    public static readonly SystemProcessRunner Instance = new();

    public async Task<ProcessResult> RunAsync(ProcessSpec spec, Action<string>? onStdOutLine = null, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo
        {
            FileName = spec.FileName,
            WorkingDirectory = spec.WorkingDirectory,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        foreach (var a in spec.Arguments) psi.ArgumentList.Add(a);
        psi.Environment.Clear();
        foreach (var (k, v) in spec.Environment) psi.Environment[k] = v;

        var clock = Stopwatch.StartNew();
        using var process = new Process { StartInfo = psi };
        try
        {
            process.Start();
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException or DirectoryNotFoundException)
        {
            return new ProcessResult { ExitCode = -1, NotFound = true, StartError = e.Message, Elapsed = clock.Elapsed };
        }

        var stdout = new StringBuilder();
        var stderr = new StringBuilder();

        async Task PumpAsync(StreamReader reader, StringBuilder sink, Action<string>? onLine)
        {
            while (await reader.ReadLineAsync(CancellationToken.None).ConfigureAwait(false) is { } line)
            {
                lock (sink) sink.Append(line).Append('\n');
                onLine?.Invoke(line);
            }
        }

        var outTask = PumpAsync(process.StandardOutput, stdout, onStdOutLine);
        var errTask = PumpAsync(process.StandardError, stderr, null);

        // Feed stdin on its own task: a child that never reads must not block us past the timeout.
        var inTask = Task.Run(async () =>
        {
            try
            {
                if (spec.StdIn is not null) await process.StandardInput.WriteAsync(spec.StdIn).ConfigureAwait(false);
                process.StandardInput.Close();
            }
            catch (IOException) { /* child exited or was killed before reading everything */ }
            catch (ObjectDisposedException) { }
        }, CancellationToken.None);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(spec.Timeout);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !ct.IsCancellationRequested;
            KillTree(process);
        }

        // After a kill the pipes close; give the pumps a moment but never hang on a grandchild holding them.
        await Task.WhenAny(Task.WhenAll(outTask, errTask, inTask), Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();

        string Snapshot(StringBuilder sb) { lock (sb) return sb.ToString(); }
        return new ProcessResult
        {
            ExitCode = timedOut ? -1 : process.ExitCode,
            StdOut = Snapshot(stdout),
            StdErr = Snapshot(stderr),
            TimedOut = timedOut,
            Elapsed = clock.Elapsed,
        };
    }

    private static void KillTree(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            process.WaitForExit(2000);
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or AggregateException)
        {
            // Already gone, or a descendant could not be signalled; nothing more to do.
        }
    }
}
