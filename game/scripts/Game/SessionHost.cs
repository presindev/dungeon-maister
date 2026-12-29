using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Dm.Core.Campaign;

namespace DmGame.Game;

/// <summary>
/// Owns one <see cref="GameSession"/> and keeps every call to it off the main thread and strictly one at a time.
/// Synchronous commands are awaited (the frame never waits for them); DM streams are pumped on a worker and handed
/// to the main thread through a channel, so `await foreach` on the main thread resumes there.
/// </summary>
public sealed class SessionHost : IDisposable
{
    public GameSession Session { get; }
    public GamePacks Packs => LocalRules.Display(Session.Packs);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _cts = new();

    public SessionHost(GameSession session) { Session = session; }

    /// <summary>Runs one synchronous session call on a worker thread.</summary>
    public async Task<T> Run<T>(Func<GameSession, T> call)
    {
        await _gate.WaitAsync();
        try { return await Task.Run(() => call(Session)); }
        finally { _gate.Release(); }
    }

    /// <summary>Starts a DM stream; read the updates with <c>await foreach (var u in reader.ReadAllAsync())</c>.</summary>
    public ChannelReader<TurnUpdate> Stream(Func<GameSession, CancellationToken, IAsyncEnumerable<TurnUpdate>> start)
    {
        var channel = Channel.CreateUnbounded<TurnUpdate>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        _ = Task.Run(async () =>
        {
            await _gate.WaitAsync();
            try
            {
                await foreach (var u in start(Session, _cts.Token)) channel.Writer.TryWrite(u);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                channel.Writer.TryWrite(new TurnUpdate { Kind = TurnUpdateKind.Failed, Text = e.Message, Result = new TurnResult { Ok = false, Error = e.Message, KeepDraft = true } });
            }
            finally { _gate.Release(); channel.Writer.TryComplete(); }
        });
        return channel.Reader;
    }

    /// <summary>A stream over updates that already exist (the opening narration of a new campaign).</summary>
    public static ChannelReader<TurnUpdate> Replay(IEnumerable<TurnUpdate> updates)
    {
        var channel = Channel.CreateUnbounded<TurnUpdate>();
        foreach (var u in updates) channel.Writer.TryWrite(u);
        channel.Writer.Complete();
        return channel.Reader;
    }

    /// <summary>The view right now. Documented by the session as safe at any time; cheap.</summary>
    public SceneView ViewNow() => Session.View();

    public async Task CloseAsync()
    {
        _cts.Cancel();
        await _gate.WaitAsync();
        try { await Task.Run(async () => { try { await Session.FlushBackgroundAsync(); } catch { } }); }
        finally { _gate.Release(); }
        Session.Dispose();
    }

    public void Dispose() { _cts.Cancel(); Session.Dispose(); }
}
