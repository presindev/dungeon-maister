using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Dm.Core.Common;
using Dm.Core.Director;

namespace Dm.Core.Campaign;

public sealed partial class GameSession
{
    /// <summary>
    /// The player's free text: anything they say, ask or attempt. One Dungeon Master call (streamed), validated and
    /// resolved by the engine. Updates arrive in order and are self-contained; the last one is always
    /// <see cref="TurnUpdateKind.Completed"/> or <see cref="TurnUpdateKind.Failed"/>. On Failed nothing changed and
    /// the player's text should stay in the composer. A repeated <paramref name="requestId"/> with the same text
    /// returns the stored result without applying anything twice.
    /// </summary>
    public IAsyncEnumerable<TurnUpdate> SubmitTextAsync(string text, string? addresseeId = null, CancellationToken ct = default, string? requestId = null) =>
        RunTurn(new TurnInput { Kind = "player", Text = text ?? "", AddresseeId = addresseeId, RequestId = requestId }, ct);

    /// <summary>Answers stated high stakes: go ahead (the check is rolled and its fixed outcome applied) or withdraw (nothing happens).</summary>
    public IAsyncEnumerable<TurnUpdate> AnswerStakesAsync(bool proceed, CancellationToken ct = default) =>
        RunTurn(new TurnInput { Kind = "stakes", Proceed = proceed }, ct);

    /// <summary>
    /// Lets the Dungeon Master speak first when it has reason to (arrival at a new place, a hostile noticing the
    /// party, someone addressing the protagonist, a portent, a promise come due, a companion's reaction, the end of
    /// a fight). Call when <see cref="CommandOutcome.HasPendingBeats"/> or <see cref="TurnResult.HasPendingBeats"/>
    /// is true. Yields nothing when there is nothing to say.
    /// </summary>
    public async IAsyncEnumerable<TurnUpdate> PendingDmBeatsAsync([EnumeratorCancellation] CancellationToken ct = default)
    {
        for (int n = 0; n < 4 && State.PendingBeats.Count > 0; n++)
        {
            // Most urgent first: the opening, then danger, then arrival, then the rest in queue order.
            int index = State.PendingBeats.FindIndex(b => b.Kind == "opening");
            if (index < 0) index = State.PendingBeats.FindIndex(b => b.Kind is "combat_end" or "defeat");
            if (index < 0) index = State.PendingBeats.FindIndex(b => b.Kind == "arrival");
            if (index < 0) index = State.PendingBeats.FindIndex(b => b.Kind == "hostile_noticed");
            // An ending that holds comes before portents and pacing beats: its telling is where they show.
            if (index < 0) index = State.PendingBeats.FindIndex(b => b.Kind == "ending");
            if (index < 0) index = 0;
            var beat = State.PendingBeats[index];
            State.PendingBeats.RemoveAt(index);
            bool failed = false;
            await foreach (var update in RunTurn(new TurnInput { Kind = "beat", Beat = beat }, ct).ConfigureAwait(false))
            {
                if (update.Kind == TurnUpdateKind.Failed) failed = true;
                // An empty beat (dropped as stale) is not worth showing.
                if (update.Kind == TurnUpdateKind.Completed && update.Result is { } r && r.Narration.Count == 0 && r.Speech.Count == 0 && r.Events.Count == 0) continue;
                yield return update;
            }
            if (failed) yield break;
        }
    }

    private async IAsyncEnumerable<TurnUpdate> RunTurn(TurnInput input, [EnumeratorCancellation] CancellationToken ct)
    {
        if (!Enter())
        {
            yield return new TurnUpdate
            {
                Kind = TurnUpdateKind.Failed, Text = "busy: the Dungeon Master is resolving a turn.",
                Result = new TurnResult { Ok = false, Error = "busy", KeepDraft = true, Revision = State.Revision },
            };
            yield break;
        }
        try
        {
            var channel = Channel.CreateUnbounded<TurnUpdate>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
            var work = Director.RunAsync(input, u => channel.Writer.TryWrite(u), ct).ContinueWith(_ => channel.Writer.TryComplete(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            await foreach (var update in channel.Reader.ReadAllAsync(CancellationToken.None).ConfigureAwait(false))
                yield return update;
            await work.ConfigureAwait(false);
        }
        finally { Leave(); }
    }

    /// <summary>Runs after every commit: the automatic checkpoint at a scene boundary.</summary>
    internal void AfterCommit()
    {
        if (_checkpointAfterCommit is not { } label) return;
        _checkpointAfterCommit = null;
        try
        {
            var cp = CreateCheckpoint(label, auto: true);
            _lastAutoCheckpoint = cp.CheckpointId;
        }
        catch (Exception) { /* a checkpoint is a convenience; the commit itself succeeded */ }
    }

    private string? _lastAutoCheckpoint;
    /// <summary>Id of the most recent automatic checkpoint made by this session, if any.</summary>
    public string? LastAutoCheckpoint => _lastAutoCheckpoint;
}
