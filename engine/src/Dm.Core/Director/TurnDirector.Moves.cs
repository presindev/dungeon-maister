using Dm.Core.Story;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>
/// The adventure's prepared moves. Measured without them: forty turns of talk in one or two of five places and no fight, because
/// what the DM thinks up on the spot is small and stays where it is. The forge wrote four deeds of the world that change what the
/// game is about; the engine says when, the DM makes each one fit what play has become.
/// </summary>
public sealed partial class TurnDirector
{
    /// <summary>The first move comes on this turn unless the kind of game says otherwise (<c>AdventureForm.FirstMove</c>), the others this many turns after the one before.</summary>
    public const int FirstMoveTurn = 7, MoveEvery = 9;

    private BibleMove? NextMove => Story.Bible.Form is null ? null : Story.Bible.Moves.ElementAtOrDefault(Story.Drama.MovesPlayed);

    /// <summary>Turns a move waits for trouble in motion to end; a siege has some in every scene, and three moves of four never came.</summary>
    public const int MoveWaits = 3;

    private int MoveDueTurn => Story.Drama.MovesPlayed == 0 ? Story.Bible.Form?.FirstMove ?? FirstMoveTurn : Story.Drama.LastMoveTurn + MoveEvery;
    private bool MoveIsDue => NextMove is not null && Story.Drama.Turn >= MoveDueTurn;

    private bool QueueMoveIfDue(TurnPlan plan)
    {
        var d = Story.Drama;
        if (!MoveIsDue) return false;
        // Not on top of something else: a question to the player, trouble in motion, another beat, a peak reached in play.
        if (plan.Resolution == "ask_player" || State.Ended is not null || (UnderWayHere() is not null && d.Turn < MoveDueTurn + MoveWaits) || State.PendingBeats.Any(b => b.Kind != "companion") || d.Turn - d.LastEventTurn < 2) return false;
        State.PendingBeats.Add(new Dm.Core.Campaign.BeatTrigger { Kind = "move", Detail = d.MovesPlayed.ToString(System.Globalization.CultureInfo.InvariantCulture), Revision = State.Revision });
        (d.StillTurns, d.VoicedInRow, d.LastEventTurn) = (0, 0, d.Turn);
        return true;
    }

    private void MoveTold(string told) => Story.Drama.MovesTold.Add($"{WorldTime.Format(State.WorldMinutes)}, {Story.Register.NameOf(State.CurrentLocationId)}: {Clip(told, 360)}");

    private void MovePlayed()
    {
        Story.Drama.MovesPlayed++;
        Story.Drama.LastMoveTurn = Story.Drama.Turn;
        Story.Drama.MoveFailures = 0;
    }

    /// <summary>One that could not be told twice is passed over: seen with the stand-in model, which was asked for the same wolves eight times.</summary>
    private void MoveFailed()
    {
        if (++Story.Drama.MoveFailures >= 2) MovePlayed();
    }

    /// <summary>What the move itself says of a secret is no leak: it was written to bring that into the open.</summary>
    private HashSet<string>? MoveShows() => NextMove is { } m ? CanonValidator.SecretsTold(Story, $"{m.Happens} {m.Opens}") : null;

    /// <summary>People of the move who are somewhere else now, and how they come in.</summary>
    private string MoveBringsIn(BibleMove m)
    {
        var away = m.Who.Where(id => State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId != State.CurrentLocationId && !_g.IsPartyMember(id)).Select(id => $"{Story.Register.NameOf(id)} [{id}]").ToList();
        return away.Count == 0 ? "" : $"Not here now: {string.Join(", ", away)}. Whoever of them comes into this scene is brought in by the FIRST effect (move_creature, near somebody or something that is here); only then can they speak, carry something or have others near them. "
            + "Whoever is only seen or heard from afar is not moved and has no speech lines: what they shout stands in the narration. ";
    }

    /// <summary>
    /// The adventure's own truths that the move touches. Of seventeen grave contradictions in five judged sessions, seven were moves told against
    /// what the adventure had set down: guards landing under a flag that lets nobody land, a slab of one cellar lifting in another place.
    /// </summary>
    private string Laws(BibleMove m)
    {
        var about = Dm.Core.Story.Text.TextNorm.ContentSet($"{m.Happens} {m.Opens}");
        var laws = Story.Bible.Truths.Select(t => (t.Text, Shared: Dm.Core.Story.Text.TextNorm.ContentSet(t.Text).Count(about.Contains))).Where(x => x.Shared >= 2)
            .OrderByDescending(x => x.Shared).Take(4).Select(x => x.Text).ToList();
        return laws.Count == 0 ? "" : "These truths hold while it happens, for its doers too; whoever goes against one does it at the price it names, and is seen to. They are for you: nobody recites them. "
            + string.Join(" ", laws.Select(l => $"«{l}»")) + " ";
    }

    /// <summary>Those the move names who are not alive. "He unlocks the door: dry air, and she sitting behind it" was told as a dead woman calling through the grate.</summary>
    private string NotAlive(BibleMove m)
    {
        var gone = Story.Bible.Npcs.Where(n => n.Status != "alive" && (Names(m.Happens, n.Name) || n.ShortName is { Length: > 0 } s && Names(m.Happens, s))
            && !(State.Creatures.TryGetValue(n.Id, out var c) && !c.Dead && c.LocationId.Length > 0)).ToList();
        return gone.Count == 0 ? "" : string.Join(" ", gone.Select(n => n.Status == "dead"
            ? $"{n.Name} is dead and has been all along: where this names them it is their body, which neither speaks nor moves, and nobody takes it for living."
            : $"{n.Name} is {n.Status}, and this does not by itself bring them back: only what it says in so many words.")) + " ";
    }

    private string MoveInstruction()
    {
        if (NextMove is not { } m) return "Something the people here have been preparing comes to a head. Show it.";
        string place = Story.Register.NameOf(m.LeadsTo);
        bool there = m.LeadsTo == State.CurrentLocationId;
        return $"The adventure turns now. This was prepared for it (kind: {m.Kind}): {m.Happens} What it opens: {m.Opens}\n"
            + "Make it happen in this scene, now, in front of the protagonist, with the people and things as play has left them. If play has already overtaken it (somebody is dead, won over or gone, the thing is known or taken), "
            + "let the nearest thing happen that does the same work: as big, as final, of the same kind. "
            + (m.At.Length > 0 && m.At != State.CurrentLocationId
                ? $"It happens at {Story.Register.NameOf(m.At)} [{m.At}] and the party is elsewhere: what stands there (its doors, floors, machines) stays there. What reaches this place is its noise, its light or smoke, its water, somebody running from it or towards it. "
                : m.At.Length > 0 ? "" : "If it needs something that stands in another place, that thing stays where it is, and its first blow is seen, heard or run into from here. ")
            + Laws(m) + NotAlive(m)
            + (Story.Bible.Form is { } f ? $"The game stays what it is ({f.Name}: {f.Text}): this makes that harder, stranger or more urgent and leaves a way to go on with it in plain sight. " : "")
            + "It is a deed and not news of one or talk about one, and it is not made smaller. Before you write, set where the protagonist stood in the last lines, who was with them and what was won or lost against it, and start from there. "
            + "Tell only what the protagonist can perceive from the spot where they now are: what would happen out of their sight comes to where they are, or reaches them as its noise, smoke or somebody running. "
            + $"It is {WorldTime.Format(State.WorldMinutes)} now: what canon sets for a later hour comes early only for a cause the protagonist is shown in the same breath; otherwise what happens now is its rehearsal, its first test or somebody forcing it. "
            + "Nobody reaches the protagonist across water, walls or distance that nothing has carried them over. "
            + MoveBringsIn(m)
            + (Story.Drama.MoveFailures > 0 ? "Told once before, it could not be carried out. Keep it plain this time: narration only, with no speech and no effects, as it is seen and heard from here. " : "")
            + (MoveShows() is { Count: > 0 } shows ? $"It may show what lies in {string.Join(", ", shows.Select(x => $"[{x}]"))}; if it comes out whole, record it with reveal_secret. Nobody present knows more of it than they see now. " : "")
            + "What it breaks, burns, opens or puts out for good goes in `changed`; what is already changed is not broken a second time. "
            + (there ? "" : $"It draws the party towards {place} [{m.LeadsTo}]: let that be plain from what happens (somebody goes there, it is burning there, the way there opens), never as an instruction to go. ")
            + (m.StatBlocks.Count > 0 ? $"Those who would fight in it: {string.Join(", ", m.StatBlocks)}. Bring them in with effects (spawn_creature, move_creature), as many as the encounter budget allows and the rest busy elsewhere in the scene. Do NOT start the fight in this answer: stop one breath before the first blow at the protagonist, say in `under_way` what comes at them, and let them choose to stand, run, hide, shout or help somebody. " : "")
            + (UnderWayHere() is { } u ? $"This is already under way here: \"{u.Text}\" What happens now grows out of it or sweeps over it, and `under_way` afterwards says only what is in motion then. " : "")
            + (m.Kind == "reversal" ? "It lets the party see that things were not what they seemed. Show the one fact that turns it round; a secret that becomes known by it is recorded with reveal_secret. " : "")
            + "3-5 sentences and at most two spoken lines. Stop at the moment when the protagonist must choose, and decide nothing for them.";
    }
}
