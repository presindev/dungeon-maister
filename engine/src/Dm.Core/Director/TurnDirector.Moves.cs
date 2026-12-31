using Dm.Core.Story.Bible;

namespace Dm.Core.Director;

/// <summary>
/// The adventure's prepared moves. Measured without them: forty turns of talk in one or two of five places and no fight, because
/// what the DM thinks up on the spot is small and stays where it is. The forge wrote four deeds of the world that change what the
/// game is about; the engine says when, the DM makes each one fit what play has become.
/// </summary>
public sealed partial class TurnDirector
{
    /// <summary>The first move comes on this turn, the others this many turns after the one before.</summary>
    public const int FirstMoveTurn = 7, MoveEvery = 9;

    private BibleMove? NextMove => Story.Bible.Form is null ? null : Story.Bible.Moves.ElementAtOrDefault(Story.Drama.MovesPlayed);

    private bool QueueMoveIfDue(TurnPlan plan)
    {
        var d = Story.Drama;
        if (NextMove is null || d.Turn < (d.MovesPlayed == 0 ? FirstMoveTurn : d.LastMoveTurn + MoveEvery)) return false;
        // Not on top of something else: a question to the player, trouble in motion, another beat, a peak reached in play.
        if (plan.Resolution == "ask_player" || State.Ended is not null || UnderWayHere() is not null || State.PendingBeats.Any(b => b.Kind != "companion") || d.Turn - d.LastEventTurn < 2) return false;
        State.PendingBeats.Add(new Dm.Core.Campaign.BeatTrigger { Kind = "move", Detail = d.MovesPlayed.ToString(System.Globalization.CultureInfo.InvariantCulture), Revision = State.Revision });
        (d.StillTurns, d.VoicedInRow, d.LastEventTurn) = (0, 0, d.Turn);
        return true;
    }

    private void MovePlayed()
    {
        Story.Drama.MovesPlayed++;
        Story.Drama.LastMoveTurn = Story.Drama.Turn;
    }

    private string MoveInstruction()
    {
        if (NextMove is not { } m) return "Something the people here have been preparing comes to a head. Show it.";
        string place = Story.Register.NameOf(m.LeadsTo);
        bool there = m.LeadsTo == State.CurrentLocationId;
        return $"The adventure turns now. This was prepared for it (kind: {m.Kind}): {m.Happens} What it opens: {m.Opens}\n"
            + "Make it happen in this scene, now, in front of the protagonist, with the people and things as play has left them. If play has already overtaken it (somebody is dead, won over or gone, the thing is known or taken), "
            + "let the nearest thing happen that does the same work: as big, as final, of the same kind. If it belongs to another place, its first blow is seen, heard or run into from here. "
            + "It is a deed and not news of one or talk about one, and it is not made smaller. "
            + (there ? "" : $"It draws the party towards {place} [{m.LeadsTo}]: let that be plain from what happens (somebody goes there, it is burning there, the way there opens), never as an instruction to go. ")
            + (m.StatBlocks.Count > 0 ? $"Those who would fight in it: {string.Join(", ", m.StatBlocks)}. Bring them in with effects (spawn_creature, move_creature) and, if they mean harm now, start the fight with start_encounter. " : "")
            + (m.Kind == "reversal" ? "It lets the party see that things were not what they seemed. Show the one fact that turns it round; a secret that becomes known by it is recorded with reveal_secret. " : "")
            + "3-5 sentences and at most two spoken lines. Stop at the moment when the protagonist must choose, and decide nothing for them.";
    }
}
