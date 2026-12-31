using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dm.Core.Llm;

namespace Dm.Core.Director;

/// <summary>
/// Where the DM's conversation stands. A conversation id is never written to again (every call forks), so this
/// small record is a true snapshot: restoring an older save restores what the DM remembered then.
/// </summary>
public sealed class TableMemory
{
    /// <summary>The conversation that ends with the last accepted answer; null: the next call begins one.</summary>
    public string? SessionId { get; set; }
    /// <summary>Section title → fingerprint of the version the conversation last saw.</summary>
    public Dictionary<string, string> Known { get; set; } = new();
    /// <summary>The last utterance the conversation has been shown.</summary>
    public long LastTold { get; set; }
    public string SceneId { get; set; } = "";
    public int FirstTokens { get; set; }
    public int LastTokens { get; set; }
    /// <summary>How many conversations have been closed.</summary>
    public int Closed { get; set; }
    /// <summary>What the last closed conversation left for this one. DM-only and never authoritative.</summary>
    public string Handoff { get; set; } = "";
    /// <summary>What the DM has chosen to write down. It outlives the conversation; private and never authoritative.</summary>
    public List<string> Notes { get; set; } = new();
    /// <summary>What the DM got ready between turns, and the turn it was last asked to. Private, and only as good as it is fresh.</summary>
    public string Prepared { get; set; } = "";
    public int PreparedTurn { get; set; }
    public string PreparedScene { get; set; } = "";

    /// <summary>What outlives a conversation.</summary>
    public TableMemory Begin(int closed, string handoff) => new() { Closed = closed, Handoff = handoff, Notes = new(Notes), Prepared = Prepared, PreparedTurn = PreparedTurn, PreparedScene = PreparedScene };
}

public sealed partial class TurnDirector
{
    private const string Exchanges = "# RECENT EXCHANGES", Earlier = "# SAID EARLIER", BriefTitle = "# CAMPAIGN BRIEF", Format = "=== ANSWER FORMAT";
    /// <summary>Help for one kind of call only: missing from another kind's packet, they have not ceased to be true.</summary>
    private static readonly string[] Occasional = ["# Task:", "## ", "# Rule cards", "# Precedents", "# Adventure objects here", "# ENTITY CARDS", "# EARLIER SCENES", Earlier, Exchanges, "==="];

    /// <summary>The task was read many turns ago. These are the slips that send an answer back, said again where they are fresh.</summary>
    private const string Reminder = """
        === BEFORE YOU ANSWER ===
        The task and its answer format hold as you first read them. What most often slips after a long talk:
        - Only the people listed now under "Who is here" can speak or be seen. Whoever you remember from another place stayed there.
        - A question is answered and nothing else: no check, no effects, nobody moved.
        - Whoever refused after a failed roll today still refuses, unless the player has brought something new; then it is a check.
        - When you decide that nothing is rolled, `narration` or `speech` must hold the answer.
        - Quotes in proposals are copied word for word from this answer. No new proper name without its proposal.
        """;

    internal static List<(string Title, string Text)> Sections(string packet)
    {
        var list = new List<(string, string)>();
        foreach (string part in Regex.Split(packet, @"(?m)^(?=(?:# |## |=== ))"))
            if (part.Trim().Length > 0) list.Add((part.Split('\n', 2)[0].Trim(), part.TrimEnd()));
        return list;
    }

    private static string Print(string text)
    {
        ulong h = 14695981039346656037;
        foreach (char c in text) h = (h ^ c) * 1099511628211;
        return h.ToString("x16");
    }

    /// <summary>
    /// What a conversation that has seen <paramref name="seen"/> still needs to be shown of this packet, and what it will have
    /// seen then. State sections it knows are left out, changed ones sent again whole, and of the telling only what is new.
    /// </summary>
    public static (string User, TableMemory After) Since(TableMemory seen, string packet)
    {
        var after = seen.Begin(seen.Closed, seen.Handoff);
        (after.Known, after.LastTold, after.SceneId, after.FirstTokens) = (new(seen.Known), seen.LastTold, seen.SceneId, seen.FirstTokens);
        bool going = seen.SessionId is not null;
        var sb = new StringBuilder();
        var titles = new HashSet<string>();
        foreach (var (title, text) in Sections(packet))
        {
            titles.Add(title);
            if (title.StartsWith(Exchanges, StringComparison.Ordinal))
            {
                var fresh = new StringBuilder();
                bool isNew = false;
                foreach (string line in text.Split('\n').Skip(1))
                {
                    if (Regex.Match(line, @"^\[utt:(\d+)\]") is { Success: true } m)
                    {
                        long n = long.Parse(m.Groups[1].Value);
                        isNew = n > seen.LastTold;
                        after.LastTold = Math.Max(after.LastTold, n);
                    }
                    if (isNew) fresh.Append(line).Append('\n');
                }
                if (going && fresh.Length > 0)
                    sb.Append("# TOLD AT THE TABLE SINCE YOU LAST SAW IT (exactly as it was told; where this differs from what you wrote, this is what happened)\n").Append(fresh).Append('\n');
                else if (!going) sb.Append(text).Append("\n\n");
                continue;
            }
            if (going && title.StartsWith(Earlier, StringComparison.Ordinal)) continue;   // it was there
            bool always = title.StartsWith("===", StringComparison.Ordinal) && !title.StartsWith(Format, StringComparison.Ordinal);
            string print = Print(text);
            if (going && !always && seen.Known.GetValueOrDefault(title) == print) continue;
            if (!always) after.Known[title] = print;
            if (title == BriefTitle)
            {
                // Long and nearly still: only the lines that are new.
                var lines = text.Split('\n').Skip(1).ToList();
                var prints = seen.Known.GetValueOrDefault("brief lines", "").Split(' ').ToHashSet();
                after.Known["brief lines"] = string.Join(' ', lines.Select(l => Print(l)[..8]));
                if (going && prints.Count > 1)
                {
                    sb.Append("# CAMPAIGN BRIEF (only the lines that have changed)\n").AppendJoin('\n', lines.Where(l => !prints.Contains(Print(l)[..8]))).Append("\n\n");
                    continue;
                }
            }
            sb.Append(text).Append("\n\n");
        }
        if (going)
        {
            var gone = seen.Known.Keys.Where(k => k != "brief lines" && !titles.Contains(k) && !Occasional.Any(o => k.StartsWith(o, StringComparison.Ordinal))).ToList();
            foreach (string g in gone) after.Known.Remove(g);
            sb.Insert(0, "=== THE GAME GOES ON ===\nA section below replaces the earlier one with the same title. A section that is not repeated stands as you last saw it."
                + (gone.Count > 0 ? " No longer in force: " + string.Join("; ", gone.Select(g => g.TrimStart('#', ' ').Split(" (")[0])) + "." : "")
                + " You remember this whole conversation: stay true to it, and do not bring again what it has already shown.\n\n");
        }
        if (going) sb.Append(Reminder);
        return (sb.ToString().TrimEnd() + "\n", after);
    }

    /// <summary>Gives a call its place in the DM's conversation, forked from the last accepted answer.</summary>
    private ModelRequest AtTheTable(ModelRequest request, TurnPacket packet)
    {
        packet.Seat = null;
        if (!_g.Options.Table) return request;
        TableMemory seen;
        lock (_stateLock) seen = State.Table;
        string whole = (seen.Handoff.Length > 0 ? seen.Handoff.TrimEnd() + "\n\n" : "") + (_g.Options.TableTools ? ToolsNote(seen) : "") + $"{Format} for `{packet.Task}` ===" + ClaudeCliModel.PromptSchemaInstruction(request.JsonSchema ?? "{}") + "\n\n" + request.User;
        var (user, after) = Since(seen, whole);
        if (seen.SessionId is null) after.SceneId = Story.Scene.SceneId;
        packet.Seat = after;
        packet.SeatIfRenewed = seen.SessionId is null ? after : Since(seen.Begin(seen.Closed, seen.Handoff), whole).After;
        packet.SeatIfRenewed.SceneId = packet.SeatIfRenewed.SceneId is { Length: > 0 } at ? at : Story.Scene.SceneId;
        string system = string.Join("\n\n", StablePrefix().Prepend(SystemLine));
        return request with { Seat = new TableSeat(seen.SessionId, system, user, whole, _g.Options.TableTools ? ToolsFor(packet) : null) };
    }

    /// <summary>A rejected answer is shown with its problems, from the same fork: once put right, it was never said.</summary>
    private static ModelRequest Again(ModelRequest request, string suffix) => request with
    {
        User = request.User + suffix,
        Seat = request.Seat is { } s ? s with { User = s.User + suffix, FreshUser = s.FreshUser + suffix } : null,
    };

    private void Seated(TurnPacket packet, ModelResponse response)
    {
        if (packet.Seat is not { } seat) return;
        if (response.SessionId is null || !response.Ok) { packet.Seat = null; return; }
        int tokens = response.PromptTokens > 0 ? response.PromptTokens : response.Usage.InputTokens + response.Usage.CacheReadTokens + response.Usage.CacheCreationTokens;
        if (response.SeatRenewed && packet.SeatIfRenewed is { } anew) packet.Seat = seat = anew;   // it knows this packet and nothing before it
        if (seat.FirstTokens == 0) seat.FirstTokens = tokens;
        (seat.SessionId, seat.LastTokens) = (response.SessionId, tokens);
        lock (packet.NotesWritten) { seat.Notes.AddRange(packet.NotesWritten); packet.NotesWritten.Clear(); }
        if (seat.Notes.Count > 24) seat.Notes.RemoveRange(0, seat.Notes.Count - 24);
    }

    /// <summary>The answer stands: the conversation goes on from it.</summary>
    private void TakeSeat(TurnPacket packet)
    {
        if (packet.Seat is { SessionId: not null } seat) lock (_stateLock) State.Table = seat;
    }

    // ------------------------------------------------------------------ closing

    private const string HandoffSchema = """{"type":"object","properties":{"standing":{"type":"string"},"things":{"type":"array","items":{"type":"string"}},"people":{"type":"array","items":{"type":"object","properties":{"npc_id":{"type":"string"},"now":{"type":"string"}},"required":["npc_id","now"],"additionalProperties":false}},"hanging":{"type":"array","items":{"type":"string"}},"used":{"type":"array","items":{"type":"string"}},"next":{"type":"string"}},"required":["standing","things","people","hanging","used","next"],"additionalProperties":false}""";

    private Task<string?>? _closing;
    private (int Closed, long Revision) _closingAt;

    /// <summary>When the conversation has grown long, or its scene is over, the DM writes the handoff while nobody waits. Play goes on in the old one meanwhile.</summary>
    private void CloseIfDue()
    {
        if (!_g.Options.Table || _closing is not null || State.Table is not { SessionId: not null } table) return;
        int grown = table.LastTokens - table.FirstTokens;
        if (grown < (table.SceneId != Story.Scene.SceneId ? _g.Options.CloseAfterScene : _g.Options.CloseAfter)) return;
        var packet = BuildPacket("closing", null, null, null);
        var request = AtTheTable(new ModelRequest
        {
            Role = "dm_closing", System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = HandoffSchema, MaxOutputTokens = 1500, Timeout = TimeSpan.FromSeconds(90),
        }, packet);
        _closingAt = (table.Closed, State.Revision);
        _closing = Task.Run(async () =>
        {
            try
            {
                var response = await _g.Model.CompleteAsync(request).ConfigureAwait(false);
                return response.Ok ? response.Structured is { } s ? s.GetRawText() : response.Text : null;
            }
            catch (Exception) { return null; }   // asked again after the next turn
        });
    }

    /// <summary>The handoff is written: the next call begins a new conversation from the whole packet and this page.</summary>
    internal void TakeInHandoff()
    {
        if (_closing is not { IsCompleted: true } done) return;
        _closing = null;
        if (!done.IsCompletedSuccessfully || done.Result is not { } json || State.Table.Closed != _closingAt.Closed || State.Revision < _closingAt.Revision) return;
        if (ReadHandoff(json, Story.Register.Contains) is { Length: > 0 } page) State.Table = State.Table.Begin(State.Table.Closed + 1, page);
    }

    internal static string ReadHandoff(string json, Func<string, bool> exists)
    {
        if (!JsonExtractor.TryExtractObject(json, out var root)) return "";
        string standing = Str(root, "standing").Trim();
        if (standing.Length == 0) return "";
        var sb = new StringBuilder("# HANDOFF FROM YOUR LAST SITTING (your own private notes; where they differ from the campaign state, the state is right)\n");
        sb.Append(Clip(standing, 600)).Append('\n');
        void Lines(string title, IEnumerable<string> lines)
        {
            var kept = lines.Select(l => Clip(l.Trim().Replace('\n', ' '), 400)).Where(l => l.Length > 0).Take(10).ToList();
            if (kept.Count > 0) sb.Append(title).Append(":\n").AppendJoin('\n', kept.Select(l => "- " + l)).Append('\n');
        }
        Lines("Where things are now", List(root, "things"));
        if (root.TryGetProperty("people", out var people) && people.ValueKind == JsonValueKind.Array)
            Lines("People", people.EnumerateArray().Where(p => exists(Str(p, "npc_id"))).Select(p => Str(p, "npc_id") + ": " + Str(p, "now")));
        Lines("Left hanging", List(root, "hanging"));
        Lines("Seen enough of; do not bring again", List(root, "used"));
        if (Str(root, "next").Trim() is { Length: > 0 } next) sb.Append("Where you were taking it: ").Append(Clip(next, 400)).Append('\n');
        return sb.ToString();
    }
}
