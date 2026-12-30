using System.Text;
using System.Text.Json;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Story;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// The DM's notebook. Every few turns, while nobody waits for it, the DM rereads what has been told and notes two things: small facts
/// that no record holds (each must quote the words that established it, and the engine looks them up), and what people out of
/// sight have done meanwhile. Later prompts carry the notes that concern whoever and whatever is at hand.
/// </summary>
public sealed partial class TurnDirector
{
    public const int NotebookEvery = 8;
    private const int ToldKept = 60, ToldShown = 10;
    private Task<string?>? _rereading;
    private int _rereadAtTurn;

    private const string NotebookSchema = """{"type":"object","properties":{"told":{"type":"array","items":{"type":"object","properties":{"fact":{"type":"string"},"quote":{"type":"string"},"about":{"type":"array","items":{"type":"string"}}},"required":["fact","quote","about"],"additionalProperties":false}},"meanwhile":{"type":"array","items":{"type":"object","properties":{"npc_id":{"type":"string"},"did":{"type":"string"},"trace":{"type":"string"}},"required":["npc_id","did","trace"],"additionalProperties":false}}},"required":["told","meanwhile"],"additionalProperties":false}""";

    private void Reread()
    {
        if (_rereading is not null || Story.Drama.Turn - Story.NotebookTurn < NotebookEvery) return;
        var packet = BuildPacket("notebook", null, null, null, lean: true, tail: "=== WRITE THE NOTEBOOK ===\n"
            + "Already noted (do not repeat): " + (Story.Told.Count == 0 ? "nothing" : string.Join(" | ", Story.Told.TakeLast(30).Select(t => t.Fact)))
            + "\n\nEverything told lately, oldest first:\n" + Story.Transcript.RenderFresh(Story.Transcript.Items.TakeLast(70)));
        var request = new ModelRequest
        {
            Role = "notebook", System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = NotebookSchema, MaxOutputTokens = 1200, Timeout = TimeSpan.FromSeconds(150),
        };
        _rereadAtTurn = Story.NotebookTurn = Story.Drama.Turn;
        _rereading = Task.Run(async () =>
        {
            try
            {
                var response = await _g.Model.CompleteAsync(request).ConfigureAwait(false);
                return response.Ok ? response.Structured is { } s ? s.GetRawText() : response.Text : null;
            }
            catch (Exception) { return null; }   // no notes this time
        });
    }

    internal void TakeInNotebook()
    {
        if (_rereading is not { IsCompleted: true } done) return;
        _rereading = null;
        if (done.IsCompletedSuccessfully && done.Result is { } json) Note(Story, json, _rereadAtTurn);
    }

    /// <summary>Takes in one rereading. A fact stands only if its quote is really in the transcript; a note only about somebody who exists, lives and is elsewhere.</summary>
    public static void Note(StoryState story, string json, int turn)
    {
        if (!JsonExtractor.TryExtractObject(json, out var root)) return;
        static string Plain(string s) => string.Join(' ', TextNorm.Tokens(s));
        string all = " " + string.Join(" ", story.Transcript.Items.Select(u => Plain(u.Text))) + " ";
        if (root.TryGetProperty("told", out var told) && told.ValueKind == JsonValueKind.Array)
            foreach (var t in told.EnumerateArray().Take(6))
            {
                string fact = Str(t, "fact"), quote = Plain(Str(t, "quote"));
                if (fact.Length == 0 || quote.Split(' ').Length < 4 || !all.Contains(" " + quote + " ", StringComparison.Ordinal)) continue;
                if (story.Told.Any(x => Trackers.SameMatter(x.Fact, fact))) continue;
                story.Told.Add(new ToldFact { Fact = fact, Quote = Str(t, "quote"), About = List(t, "about").Where(story.Register.Contains).ToList(), Turn = turn });
            }
        if (story.Told.Count > ToldKept) story.Told.RemoveRange(0, story.Told.Count - ToldKept);
        if (root.TryGetProperty("meanwhile", out var away) && away.ValueKind == JsonValueKind.Array)
            foreach (var m in away.EnumerateArray().Take(3))
            {
                string id = Str(m, "npc_id"), did = Str(m, "did");
                if (did.Length == 0 || story.Register.Get(id) is not { Kind: EntityKinds.Npc } || !story.IsAlive(id) || story.Scene.Present.Contains(id)) continue;
                story.Offstage.RemoveAll(o => o.NpcId == id);
                story.Offstage.Add(new OffstageNote { NpcId = id, Did = did, Trace = Str(m, "trace"), Turn = turn, Seq = story.Transcript.Items.Count > 0 ? story.Transcript.Items[^1].Seq : 0 });
            }
        if (story.Offstage.Count > 12) story.Offstage.RemoveRange(0, story.Offstage.Count - 12);
    }

    /// <summary>The notes that concern this moment: people here, this place, whatever the player's words touch, then the latest.</summary>
    private string FromTheNotebook(string? playerText)
    {
        var here = new HashSet<string>(Story.Scene.Present) { Story.Scene.LocationId };
        var words = TextNorm.ContentSet(playerText ?? "");
        int Weight(ToldFact t) => (t.About.Any(id => id != State.PlayerId && here.Contains(id)) ? 2 : 0) + Math.Min(3, TextNorm.ContentSet(t.Fact).Count(words.Contains));
        var sb = new StringBuilder();
        var told = Story.Told.Select((t, i) => (t, i)).OrderByDescending(x => Weight(x.t)).ThenByDescending(x => x.i).Take(ToldShown).OrderBy(x => x.i).Select(x => x.t).ToList();
        if (told.Count > 0)
        {
            sb.Append("# Told before (small things the story has already settled; keep to them)\n");
            foreach (var t in told) sb.Append("- ").Append(t.Fact).Append('\n');
        }
        // Once somebody has spoken to the party again, they tell their own story.
        Story.Offstage.RemoveAll(o => Story.Transcript.Items.Any(u => u.SpeakerId == o.NpcId && u.Seq > o.Seq));
        var met = Story.Offstage.Where(o => !State.PartyIds.Contains(o.NpcId)).TakeLast(5).ToList();
        if (met.Count > 0)
        {
            sb.Append("# Meanwhile, out of the party's sight (DM-only until it is noticed or told; it has happened)\n");
            foreach (var o in met) sb.Append("- ").Append(o.NpcId).Append(": ").Append(o.Did).Append(o.Trace.Length > 0 ? " It shows: " + o.Trace : "").Append('\n');
        }
        return sb.ToString();
    }
}
