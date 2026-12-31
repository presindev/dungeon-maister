using System.Text;
using System.Text.Json;
using Dm.Core.Common;
using Dm.Core.Llm;

namespace Dm.Core.Director;

/// <summary>
/// Between turns the DM works as an agent does: it goes through the record with its tools, at a higher effort, while the player
/// reads. What it finds is shown to its next answers. The preparation is a fork nobody continues, so it never delays a turn and
/// what it only thought of is never taken for something that was told.
/// </summary>
public sealed partial class TurnDirector
{
    private const int PrepareEvery = 3, PreparedLasts = 7;
    private Task<string?>? _preparing;
    private TurnPacket? _preparingPacket;
    private (long Revision, int Turn, string Scene) _preparingAt;

    private const string PreparedSchema = """{"type":"object","properties":{"true_now":{"type":"array","items":{"type":"string"}},"bring_back":{"type":"array","items":{"type":"string"}},"worn_out":{"type":"array","items":{"type":"string"}},"ready":{"type":"array","items":{"type":"string"}},"guarded":{"type":"array","items":{"type":"string"}}},"required":["true_now","bring_back","worn_out","ready","guarded"],"additionalProperties":false}""";

    private void PrepareIfDue()
    {
        if (!_g.Options.TableTools || !_g.Options.Table || _preparing is not null || State.Ended is not null) return;
        int turn = Story.Drama.Turn;
        if (State.Table.PreparedTurn > 0 && turn - State.Table.PreparedTurn < PrepareEvery && State.Table.PreparedScene == Story.Scene.SceneId) return;
        var packet = BuildPacket("prepare", null, null, null);
        var request = AtTheTable(new ModelRequest
        {
            Role = "dm_prepare", System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = PreparedSchema, MaxOutputTokens = 1500, Timeout = TimeSpan.FromSeconds(150),
        }, packet);
        (_preparingAt, _preparingPacket) = ((State.Revision, turn, Story.Scene.SceneId), packet);
        lock (_stateLock) (State.Table.PreparedTurn, State.Table.PreparedScene) = (turn, Story.Scene.SceneId);
        _preparing = Task.Run(async () =>
        {
            try
            {
                var response = await _g.Model.CompleteAsync(request).ConfigureAwait(false);
                return response.Ok ? response.Structured is { } s ? s.GetRawText() : response.Text : null;
            }
            catch (Exception) { return null; }   // play goes on without
        });
    }

    internal async Task PreparedAsync(TimeSpan most)
    {
        if (_preparing is { } p) await Task.WhenAny(p, Task.Delay(most)).ConfigureAwait(false);
    }

    internal void TakeInPreparation()
    {
        // Grown old: what was ready seven turns ago belongs to another moment.
        if (State.Table.Prepared.Length > 0 && Story.Drama.Turn - State.Table.PreparedTurn > PreparedLasts) State.Table.Prepared = "";
        if (_preparing is not { IsCompleted: true } done) return;
        var packet = _preparingPacket;
        (_preparing, _preparingPacket) = (null, null);
        if (!done.IsCompletedSuccessfully || done.Result is not { } json || State.Revision < _preparingAt.Revision) return;   // an older save was opened meanwhile
        if (Story.Scene.SceneId != _preparingAt.Scene) return;                                                             // the party has moved on
        string page = ReadPreparation(json);
        if (page.Length == 0) return;
        State.Table.Prepared = page;
        if (packet is not null) lock (packet.NotesWritten) State.Table.Notes.AddRange(packet.NotesWritten);
        if (State.Table.Notes.Count > 24) State.Table.Notes.RemoveRange(0, State.Table.Notes.Count - 24);
        LogPreparation(packet, page);
    }

    private void LogPreparation(TurnPacket? packet, string page)
    {
        if (packet is null || !_g.Options.LogTurns) return;
        try
        {
            _g.Store.LogTurn(State.Meta.CampaignId, State.Meta.BranchId, State.Revision, "prepare", Json.Serialize(packet.Manifest), packet.Seat is null ? "" : packet.User, page,
                Json.Serialize(new { outcome = "prepared", tools = packet.ToolCalls.ToList(), notes = packet.NotesWritten }, true));
        }
        catch (Exception) { /* the log is for debugging */ }
    }

    public static string ReadPreparation(string json)
    {
        if (!JsonExtractor.TryExtractObject(json, out var root)) return "";
        var sb = new StringBuilder();
        void Lines(string title, string field, int most)
        {
            if (!root.TryGetProperty(field, out var v) || v.ValueKind != JsonValueKind.Array) return;
            var kept = v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Clip(x.GetString()!.Replace('\n', ' '), 320)).Where(l => l.Length > 0).Take(most).ToList();
            if (kept.Count > 0) sb.Append(title).Append(":\n").AppendJoin('\n', kept.Select(l => "- " + l)).Append('\n');
        }
        Lines("How things really stand", "true_now", 6);
        Lines("Owed to the player; bring one back when it fits", "bring_back", 3);
        Lines("Worn out; do not show again", "worn_out", 8);
        Lines("Ready to happen, if the moment asks for something", "ready", 3);
        Lines("Guarded: asked straight out, they do this instead of telling", "guarded", 4);
        return sb.Length == 0 ? "" : "# Prepared between turns (your own private work: nothing here has been told or has happened; drop what play has overtaken, and the campaign state is right where they differ)\n" + sb;
    }
}
