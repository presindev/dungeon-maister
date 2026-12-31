using Dm.Core.Story;
using System.Text;
using System.Text.Json;
using Dm.Core.Common;
using Dm.Core.Knowledge;
using Dm.Core.Llm;
using Dm.Core.Story.Context;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;
using Dm.Core.World;

namespace Dm.Core.Director;

/// <summary>
/// What the DM may do before it answers: look up a card, search what was told, read a rule, keep a note. The tools read the
/// record; none changes the game. Each call has an address of its own, so that the notes of an answer nobody used are lost with it.
/// </summary>
public sealed partial class TurnDirector
{
    private const int MaxLookups = 4, MaxPreparing = 14;
    private readonly Dictionary<string, TurnPacket> _atTheTools = new();
    private ToolServer? _tools;

    private static readonly ToolSpec[] ToolSpecs =
    [
        new("look_up", "A person, place, thing or thread on record: the full card, where it is now, who has it, and the last times it was mentioned at the table. Works for things that were only told of, too.", "name", "A name, a plain word for a thing (\"the tracing\"), or an id."),
        new("search_story", "Search everything told so far in this adventure, word for word, however long ago: who said or saw what, when and where.", "query", "Two to six distinctive words, in the language the game is played in."),
        new("check_rule", "The written rule for something a character attempts.", "question", "What is being attempted, in a few words."),
        new("write_note", "Write down something to keep for the rest of the adventure: an intention, a truth about somebody you have just decided, a running joke. Private; the campaign state stays right where they differ.", "note", "One sentence."),
    ];

    private static string ToolsNote(TableMemory seen) => """
        # Your tools
        You can look things up before you answer: `look_up`, `search_story`, `check_rule`, `write_note`. What you have been shown is right, and when it holds the answer you need no tool: the player is waiting. When it does not, look before you speak, two side by side if need be: where a thing is or who has it, what somebody said, saw or promised earlier, whether somebody already answered this. Never say that a thing did not happen, was not said or is not known without having looked. Before you bring on a new trouble, search whether its like has been played already. Never for a lead-in. Say nothing before or between them; then answer with the JSON object alone.

        """ + (seen.Notes.Count > 0 ? "# Your notebook (private)\n- " + string.Join("\n- ", seen.Notes) + "\n\n" : "")
        + (seen.Prepared.Length > 0 ? seen.Prepared.TrimEnd() + "\n\n" : "");

    internal void CloseTools() { _tools?.Dispose(); _tools = null; }

    private string? ToolsFor(TurnPacket packet)
    {
        try { _tools ??= new ToolServer(ToolSpecs, UseTool); }
        catch (System.Net.HttpListenerException) { return null; }   // no port to be had: the packet holds what is needed
        string key = Guid.NewGuid().ToString("N");
        lock (_atTheTools)
        {
            if (_atTheTools.Count > 64) foreach (string old in _atTheTools.Keys.Take(32).ToList()) _atTheTools.Remove(old);
            _atTheTools[key] = packet;
        }
        return _tools.Url(key);
    }

    internal string UseTool(string key, string tool, string argument)
    {
        TurnPacket? packet;
        lock (_atTheTools) packet = _atTheTools.GetValueOrDefault(key);
        if (packet is null) return "This turn is over.";
        packet.ToolCalls.Enqueue($"{tool}: {Clip(argument, 120)}");
        if (packet.ToolCalls.Count > (packet.Task == "prepare" ? MaxPreparing : MaxLookups)) return "Enough looked up: the player is waiting. Answer now with what you have.";
        if (argument.Trim().Length == 0) return "Say what to look for.";
        lock (_stateLock)
        {
            string found = tool switch
            {
                "look_up" => LookUp(argument),
                "search_story" => SearchStory(argument, 10),
                "check_rule" => CheckRule(argument, packet),
                "write_note" => Written(argument, packet),
                _ => "There is no such tool.",
            };
            packet.Shown += "\n" + found;
            packet.SuppliedIds.UnionWith(ContextPacket.IdsIn(found));
            return found;
        }
    }

    private static string Written(string note, TurnPacket packet)
    {
        lock (packet.NotesWritten) packet.NotesWritten.Add(Clip(note.Replace('\n', ' '), 300));
        return "Written.";
    }

    private string LookUp(string name)
    {
        var ids = Story.Register.Contains(name.Trim()) ? new List<string> { name.Trim() } : Story.Register.Seed(name).Hits.Select(h => h.EntityId).Distinct().Take(2).ToList();
        var sb = new StringBuilder();
        var cards = new CardRenderer(Story);
        foreach (string id in ids)
        {
            sb.Append(cards.Full(id, Viewer.Dm, null)).Append('\n');
            if (State.Creatures.TryGetValue(id, out var c))
                sb.Append($"Now: {(c.Dead ? "dead, " : "")}at {Story.Register.NameOf(c.LocationId ?? "")}{(c.LocationId == State.CurrentLocationId ? " (here)" : " (NOT here)")}.\n");
            if (Story.Facts.LiveValue(id, Predicates.HeldBy) is { Length: > 0 } holder)
                sb.Append($"Now: {(Story.Register.Contains(holder) ? "with or at " + Story.Register.NameOf(holder) + $" [{holder}]" : holder)}.\n");
        }
        if (ids.Count == 0) sb.Append($"Nothing on record is called \"{Clip(name, 60)}\". What the table was told of it is all there is; do not invent a history.\n");
        sb.Append("Last mentions at the table, the latest last (the latest is where things stand):\n").Append(SearchStory(ids.Count > 0 ? Story.Register.NameOf(ids[0]) : name, 5, latest: true));
        return sb.ToString();
    }

    /// <summary>The lines that share most of the distinctive words asked for, oldest first; a rare word weighs more than a common one.</summary>
    private string SearchStory(string query, int most, bool latest = false)
    {
        var asked = ContextAssembler.RecallStems(query);
        if (asked.Count == 0) return "(no distinctive word in that)";
        var lines = Story.Transcript.Items.Select((u, i) => (Line: u, At: i, Hits: ContextAssembler.RecallStems(u.Text + " " + u.Speaker).Where(asked.Contains).ToHashSet())).Where(x => x.Hits.Count > 0).ToList();
        if (lines.Count == 0) return "(nobody has spoken of it at the table)";
        var weight = asked.ToDictionary(w => w, w => 1.0 / (1 + lines.Count(l => l.Hits.Contains(w))));
        double best = lines.Max(l => l.Hits.Sum(h => weight[h]));
        var found = (latest ? lines.Where(l => l.Hits.Sum(h => weight[h]) >= best * 0.5).OrderByDescending(l => l.At) : lines.OrderByDescending(l => l.Hits.Sum(h => weight[h])).ThenByDescending(l => l.At))
            .Take(most).OrderBy(l => l.At);
        var sb = new StringBuilder();
        foreach (var (u, _, _) in found)
            sb.Append($"- {WorldTime.Format(u.WorldMinutes)}, {Story.Register.NameOf(u.LocationId ?? "")}, {(u.Speaker.Length > 0 ? u.Speaker : u.Kind == "dm" ? "narration" : u.Kind)}: {Clip(u.Text.Replace('\n', ' '), 320)}\n");
        return sb.ToString();
    }

    private string CheckRule(string question, TurnPacket packet)
    {
        if (Packs.Knowledge is null) return "(no rule cards)";
        var found = new RuleRetriever(Packs.Knowledge).Select(new RuleQuery { Intents = IntentGuess.Guess(question), Text = question, TokenBudget = 700 });
        foreach (var card in found.Cards) packet.SuppliedIds.Add(card.Card.Id);
        return found.Cards.Count > 0 ? found.ToPromptText() : found.MissMessage ?? "(no written rule: rule it yourself)";
    }
}
