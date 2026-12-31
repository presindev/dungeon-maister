using Dm.Core.Story;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>
/// Trouble in motion: a sluice that has given way, a sledge jammed in a wheel, a raised club. Whoever sets it going says
/// where it stands and what comes next; it is kept per place, seen by everybody there, moves on when it is left alone,
/// and comes to an end that is told.
/// </summary>
public sealed partial class TurnDirector
{
    /// <summary>Turns that trouble may stand still before the world moves it on.</summary>
    public const int UnderWayRests = 3;
    /// <summary>Steps after which the next one is the last.</summary>
    public const int UnderWaySteps = 3;

    private UnderWay? UnderWayHere() => State.CurrentLocationId is { Length: > 0 } at ? Story.Drama.UnderWay.GetValueOrDefault(at) : null;

    private bool UnderWayIsDue() => UnderWayHere() is { } u && Story.Drama.Turn - u.MovedTurn >= UnderWayRests;

    /// <summary>For so many turns a secret that has come out is news to those who heard it.</summary>
    private const int NewsTurns = 3;

    /// <summary>A secret has just come out before others: remembered, so that it is not passed over as if nobody had heard.</summary>
    private void RememberCameOut(TurnPlan plan, string secretId)
    {
        string quote = plan.Proposals.Concat(plan.Branches().SelectMany(b => b.Branch.Proposals)).FirstOrDefault(p => p.Kind == ProposalKinds.RevealSecret && p.SecretId == secretId)?.Quote ?? "";
        var heard = Hearers(null).Where(id => !_g.IsPartyMember(id)).ToList();
        if (quote.Length == 0 || heard.Count == 0) return;
        Story.Drama.CameOut = new CameOut { Text = Clip(quote, 300), HeardBy = heard, Turn = Story.Drama.Turn, LocationId = State.CurrentLocationId };
    }

    private string CameOutNote() => Story.Drama.CameOut is { } news && news.LocationId == State.CurrentLocationId && Story.Drama.Turn - news.Turn <= NewsTurns
        && news.HeardBy.Where(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId).Select(Story.Register.NameOf).ToList() is { Count: > 0 } ears
        ? $"# Just come out, in the hearing of {string.Join(", ", ears)}\n\"{news.Text}\"\nNobody who heard it goes on as if it had not been said. If nobody has yet shown that it matters to them, whoever it touches most does so now, "
            + "in a word or a deed that suits them, before anything else they have to say; those on the losing side of it will carry it further.\n" : "";

    /// <summary>What earlier trouble did here, for as long as nobody has put it right.</summary>
    private string AftermathNote() => State.CurrentLocationId is { Length: > 0 } at && Story.Drama.Aftermath.GetValueOrDefault(at) is { Count: > 0 } left
        ? "# What trouble has done here (over, but it stands: what was lost, broken or carried off is still so until somebody puts it right, and whoever it hurts has not forgotten)\n"
            + string.Concat(left.Select(l => $"- {l}\n")) : "";

    private string UnderWayNote(bool lean, bool beat)
    {
        if (UnderWayHere() is not { } u) return "";
        long minutes = Math.Max(0, State.WorldMinutes - u.WorldMinutes);
        int turns = Math.Max(0, Story.Drama.Turn - u.Turn);
        var sb = new System.Text.StringBuilder("# Under way here (it does not stop for talk, and everybody here sees it)\n").Append(u.Text)
            .Append($"\nBegun {turns} turn(s) and {minutes} minute(s) ago. Nobody carries on as if it were not there: it shows in what people do, how long they have for a question, and where they look. ");
        // Away for a while: it went on without them.
        if (minutes >= 30) sb.Append("That is long enough for it to have run its course: show how it came out. ");
        if (lean) return sb.Append("If the player's words deal with it, that is for a ruling.\n").ToString();
        if (beat) return sb.Append("Say in `under_way` how it stands after this moment.\n").ToString();
        if (UnderWayIsDue()) sb.Append(u.Steps >= UnderWaySteps ? "It has gone on long enough: this answer shows how it ends, well or badly. " : "It has stood still too long: besides answering the player, this answer shows its next step. ");
        return sb.Append("Say in `under_way` how it stands after this answer; leave it empty only if this answer shows the end of it. If this comes to a check, leave it as it is: the outcome is settled next turn.\n").ToString();
    }

    /// <summary>The event that is due when trouble has been left alone: its own next step, and nothing new.</summary>
    private string UnderWayBeat(UnderWay u) =>
        $"This has been under way here and nobody has stopped it: \"{u.Text}\" Now it moves on. "
        + (u.Steps >= UnderWaySteps
            ? "This is the end of it: what it was coming to happens now, or somebody here at last puts a stop to it, at a cost that can be seen. Say what is broken, lost, wet or hurt, and what became of the thing that caused it, and leave `under_way` empty. "
            : "Show its next step, a worse one, or somebody here doing something about it in their own way; what the protagonist has done about it so far counts. Say in `under_way` how it stands then; leave that empty only if this ends it. ")
        + "Nothing new breaks out besides. Carry out with effects what changes hands or state. 2-4 sentences and at most two spoken lines; decide nothing for the protagonist and do not tell them what to do.";

    /// <summary>Takes down where the trouble stands after an answer. Not said, or still in the hands of the dice: it stands as it was.</summary>
    private void KeepUnderWay(TurnPlan plan)
    {
        if (plan.UnderWay is null || State.CurrentLocationId is not { Length: > 0 } at) return;
        string text = plan.UnderWay.Trim();
        plan.UnderWay = null;
        // Written for the place they were in, and they have left it.
        if (plan.Effects.Any(e => e.Type == "travel_to") || State.Ended is not null) return;
        var old = Story.Drama.UnderWay.GetValueOrDefault(at);
        if (plan.Resolution is "check" or "ask_player" && old is not null) return;
        if (text.Length < 8)
        {
            if (old is not null)
            {
                if (!Story.Drama.Aftermath.TryGetValue(at, out var left)) Story.Drama.Aftermath[at] = left = new List<string>();
                left.Add($"{WorldTime.Format(State.WorldMinutes)}: {Clip(old.First, 220)} Then: {Clip(old.Text == old.First ? "" : old.Text + " ", 220)}{Clip(plan.Narration, 320)}".Trim());
                if (left.Count > 3) left.RemoveAt(0);
            }
            Story.Drama.UnderWay.Remove(at);
            return;
        }
        text = Clip(text, 400);
        if (old is null)
        {
            Story.Drama.UnderWay[at] = new UnderWay { Text = text, First = text, Turn = Story.Drama.Turn, MovedTurn = Story.Drama.Turn, WorldMinutes = State.WorldMinutes };
            return;
        }
        if (Dm.Core.Story.Text.TextNorm.Fold(old.Text) == Dm.Core.Story.Text.TextNorm.Fold(text)) return;
        // One thing gives way to another: that is a new trouble with a count of its own.
        if (!Trackers.SameMatter(old.Text, text)) { old.Turn = Story.Drama.Turn; old.WorldMinutes = State.WorldMinutes; old.Steps = 0; }
        else old.Steps++;
        old.Text = text;
        old.MovedTurn = Story.Drama.Turn;
    }
}
