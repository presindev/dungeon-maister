using System.Text;
using Dm.Core.Common;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>
/// What play has changed about places. The cards describe them as they were written: a siege's gate was pulled flat, and sixty lines
/// later somebody lifted its bar, because every prompt still said "the rotten gate". What is taken down here goes before the cards.
/// </summary>
public sealed partial class TurnDirector
{
    private const int ChangesKept = 40, ChangesShown = 14;

    /// <summary>Takes down what an answer changed for good. <paramref name="before"/> is the place it was written in.</summary>
    private void KeepChanges(IEnumerable<PlanChange> changed, string before)
    {
        foreach (var c in changed.Take(4))
        {
            string place = c.Place.Trim(), thing = Clip(c.Thing.Trim(), 60), now = Clip(c.Now.Trim(), 200);
            if (place.Length == 0) place = before;
            if (thing.Length < 3 || now.Length < 8 || Story.Bible.Location(place) is null && !State.Locations.ContainsKey(place)) continue;
            // How a thing stands now takes the place of how it stood.
            var words = TextNorm.ContentSet(thing);
            Story.Drama.Changes.RemoveAll(o => o.LocationId == place && words.Count > 0 && words.SetEquals(TextNorm.ContentSet(o.Thing)));
            Story.Drama.Changes.Add(new StandingChange { LocationId = place, Thing = thing, Now = now, Turn = Story.Drama.Turn });
        }
        if (Story.Drama.Changes.Count > ChangesKept) Story.Drama.Changes.RemoveRange(0, Story.Drama.Changes.Count - ChangesKept);
    }

    private string ChangesNote()
    {
        var sb = new StringBuilder();
        var shown = Story.Drama.Changes.Select((c, i) => (c, i)).OrderByDescending(x => x.c.LocationId == State.CurrentLocationId).ThenByDescending(x => x.i).Take(ChangesShown).OrderBy(x => x.i).Select(x => x.c).ToList();
        if (shown.Count > 0)
        {
            sb.Append("# Changed in play (this is how things stand NOW: it goes before any card, exit, map or earlier line that still describes them as they were, and before what an event was prepared to do with them. What is counted, such as fires, guards or boats, is what there was less what is listed here: no more and no fewer)\n");
            foreach (var c in shown) sb.Append("- ").Append(Story.Register.NameOf(c.LocationId)).Append(c.LocationId == State.CurrentLocationId ? " (here)" : "").Append(", ").Append(c.Thing).Append(": ").Append(c.Now).Append('\n');
        }
        if (Story.Drama.MovesTold.Count > 0)
        {
            sb.Append("# The great turns so far (they happened in front of the protagonist and cannot happen again)\n");
            foreach (string m in Story.Drama.MovesTold) sb.Append("- ").Append(m).Append('\n');
            if (Story.Drama.Turn - Story.Drama.LastMoveTurn is > 0 and <= 7 && Story.Bible.Moves.ElementAtOrDefault(Story.Drama.MovesPlayed - 1) is { Opens.Length: > 0 } last)
                sb.Append("What the latest of them opened: ").Append(last.Opens).Append(" As far as play has not settled it, it is still in motion: let a trace of it reach the protagonist within a few turns (who has the thing, who is after it, what it costs by now).\n");
        }
        return sb.ToString();
    }

    /// <summary>For those who stand here: what anybody here can see has changed.</summary>
    private string ChangedInSight()
    {
        var here = Story.Drama.Changes.Where(c => c.LocationId == State.CurrentLocationId && !CanonValidator.GivesAwaySecret(Story, c.Now)).TakeLast(8).ToList();
        return here.Count == 0 ? "" : "Changed since (as it stands now): " + string.Join(" ", here.Select(c => $"{c.Thing}: {c.Now}")) + "\n";
    }
}
