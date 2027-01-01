using Dm.Core.Common;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Context;

namespace Dm.Core.Story.Memory;

/// <summary>One line of a thread's history, as the player may read it.</summary>
public sealed record JournalNote(long WorldMinutes, string Text);

/// <summary>A thread as the player may read it. <paramref name="Question"/>: something seen and not yet explained, not a goal.</summary>
public sealed record JournalThread(StoryThread Thread, bool Question, List<JournalNote> Notes, string Outcome);

/// <summary>A finished scene as the player may read it. The place is empty in saves older than the scene stamps.</summary>
public sealed record JournalScene(string SceneId, string LocationId, long? WorldMinutes, string Text, List<string> OpenPoints);

/// <summary>
/// What the player's journal may say. The trackers are the DM's notebook: roles in the drama, reasons given for a
/// thread moving, questions left open. Only what happened at the table passes, and nothing that gives a secret away.
/// </summary>
public static class PlayerJournal
{
    /// <summary>The reason the engine writes when the DM closes a loose end without saying how; it tells the player nothing.</summary>
    public const string ClosedInTheTelling = "Paid off or laid to rest in the telling.";

    /// <summary>Parts in the drama, not jobs in the world: "antagonist" on somebody's page is the end of the mystery.</summary>
    private static readonly HashSet<string> DramaticRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "antagonist", "villain", "patron", "ally", "rival", "witness", "victim", "authority", "bystander", "companion", "suspect", "culprit", "accomplice",
        "antagonista", "villano", "villana", "aliado", "aliada", "testigo", "víctima", "autoridad", "sospechoso", "sospechosa", "cómplice", "compañero", "compañera",
    };

    /// <summary>What somebody does for a living, as the world sees it. Empty when only their part in the drama is known.</summary>
    public static string Occupation(StoryState s, string npcId)
    {
        if (s.Unnamed.ContainsKey(npcId)) return "";
        if (s.Bible.Npcs.FirstOrDefault(n => n.Id == npcId)?.Occupation is { Length: > 0 } job) return job;
        string role = s.Register.Get(npcId)?.Sheet?.Role.Trim() ?? "";
        return role.Split(' ', ',', '/').Any(DramaticRoles.Contains) ? "" : role;
    }

    /// <summary>
    /// What anybody can see of somebody. The one-line description of the people in the adventure file is a note to
    /// the DM ("means to open the sluice", "steals what he thinks is his") and is never shown.
    /// </summary>
    public static string Look(StoryState s, string id)
    {
        var e = s.Register.Get(id);
        if (e?.Sheet?.Appearance is { Length: > 0 } seen) return seen;
        return e is null || s.Bible.Npcs.Any(n => n.Id == id) ? "" : e.OneLine;
    }

    /// <summary>Facts worth a line in the journal: not what the page already says (that somebody lives, is here, does their job), nor the DM's description of a place.</summary>
    public static bool WorthWriting(Fact f) => f.Predicate switch
    {
        Predicates.LocatedAt or Predicates.HoldsRole or Predicates.IsA or Predicates.Describes => false,
        Predicates.Status => f.Value is not "alive",
        _ => true,
    };

    /// <summary>The finished scenes that have been told back, oldest first.</summary>
    public static List<JournalScene> Scenes(StoryState s) =>
        s.Summaries.Items.Where(x => x.PartyVisible && x.Level == SummaryLevel.Scene && x.Text.Length > 0).OrderBy(x => x.FromSeq).Select(x =>
        {
            var stamp = s.Summaries.Scenes.FirstOrDefault(c => c.SceneId == x.SceneId);
            long? when = stamp?.WorldMinutes ?? s.Transcript.Items.FirstOrDefault(u => u.SceneId == x.SceneId)?.WorldMinutes;
            return new JournalScene(x.SceneId ?? x.Id, stamp?.LocationId ?? "", when, x.Text, x.OpenPoints.Where(o => !CanonValidator.GivesAwaySecret(s, o)).ToList());
        }).ToList();

    /// <summary>The goals the party holds and the questions left open in front of them, oldest first.</summary>
    public static List<JournalThread> Threads(StoryState s)
    {
        var list = new List<JournalThread>();
        foreach (var t in s.Trackers.Threads.Where(t => t.KnownToParty || t.IsLooseEnd))
        {
            if (t.IsLooseEnd && CanonValidator.GivesAwaySecret(s, t.Title)) continue;
            var notes = t.History.Where(n => n.Text.Length > 0 && n.Text != "opened" && !n.Text.StartsWith("resolved: ", StringComparison.Ordinal)
                && !n.Text.StartsWith("failed: ", StringComparison.Ordinal) && !CanonValidator.GivesAwaySecret(s, n.Text)).Select(n => new JournalNote(n.WorldMinutes, n.Text)).ToList();
            string outcome = t.IsOpen || t.CloseReason is not { Length: > 0 } why || why == ClosedInTheTelling || CanonValidator.GivesAwaySecret(s, why) ? "" : why;
            list.Add(new JournalThread(t, t.IsLooseEnd, notes, outcome));
        }
        return list;
    }
}
