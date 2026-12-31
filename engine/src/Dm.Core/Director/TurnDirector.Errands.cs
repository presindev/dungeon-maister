using System.Text.RegularExpressions;
using Dm.Core.Story.Drama;

namespace Dm.Core.Director;

/// <summary>Whoever goes off to fetch somebody comes back: with them, without them, or with the reason why not.</summary>
public sealed partial class TurnDirector
{
    /// <summary>So many turns away, and they are due.</summary>
    private const int ErrandTurns = 4;

    private static readonly Regex Fetching = new(
        @"\bI(?:['’]m| am|['’]ll| will)\s+(?:just\s+|now\s+)?(?:be\s+)?(?:fetch(?:ing)?|get(?:ting)?\s+(?:the|my|our)\s+(?:reeve|judge|guard|watch|sergeant|captain|father|mother|bell|warden|priest|others)|go(?:ing)?\s+(?:to\s+(?:fetch|tell|get|bring)|and\s+(?:fetch|tell|get|bring)|for\s+(?:the|my)|straight\s+to)|bring(?:ing)?\s+(?:back|him|her|them|the|my)|send(?:ing)?\s+(?:for|word)|(?:be\s+)?back\s+(?:with|before|by|when))\b"
        + @"|\b(?:voy\s+(?:a\s+(?:buscar|traer|avisar|por)|por)|vuelvo\s+(?:con|en|antes)|(?:traer|avisar|buscar)é)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Do these words take their speaker off to come back with somebody or something?</summary>
    public static bool GoesToFetch(string line) => Fetching.IsMatch(line);

    /// <summary>Told of every line heard: an errand begins with the words, and is over when its speaker is heard here again in a later turn.</summary>
    private void NoteErrand(string speakerId, string line)
    {
        if (_g.IsPartyMember(speakerId)) return;
        var errands = Story.Drama.Errands;
        errands.RemoveAll(e => e.NpcId == speakerId && e.Turn < Story.Drama.Turn);
        if (!GoesToFetch(line) || errands.Any(e => e.NpcId == speakerId)) return;
        errands.Add(new Errand { NpcId = speakerId, Said = Clip(line, 200), Turn = Story.Drama.Turn, LocationId = State.CurrentLocationId });
        if (errands.Count > 3) errands.RemoveAt(0);
    }

    private Errand? DueErrand() => Story.Drama.Errands.FirstOrDefault(e => e.LocationId == State.CurrentLocationId && Story.Drama.Turn - e.Turn >= ErrandTurns
            && State.Creatures.TryGetValue(e.NpcId, out var c) && !c.Dead);

    private string ErrandDue()
    {
        var due = DueErrand();
        return due is null ? "" : $"Before anything else that could happen: {Story.Register.NameOf(due.NpcId)} [{due.NpcId}] said a while ago \"{due.Said}\" and has not been heard of since. If they went, they are back now, "
            + "with whom or what they went for, or with the reason why not, and it changes how things stand (`move_creature` brings somebody who is away; `spawn_creature` somebody not met yet). If they never left, they do it now or somebody asks them about it. This is the event. ";
    }

    /// <summary>How many turns after they meet a question that waited for somebody is still held up to the DM, and how long it waits at all.</summary>
    private const int MetTurns = 2, WaitTurns = 30;

    private bool IsHere(string id) => Story.Scene.Present.Contains(id) && State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId;

    /// <summary>
    /// "Yaduma, would you set the first stone yourself?", with Yaduma across the river. Those present answered that she is not here; the
    /// question is kept for when she is. Called once a player turn, before the prompt is written.
    /// </summary>
    private void NoteSaidToAbsent(string text)
    {
        var waiting = Story.Drama.SaidToAbsent;
        int now = Math.Max(1, Story.Drama.Turn);
        foreach (var w in waiting.Where(w => w.MetTurn == 0 && IsHere(w.NpcId))) w.MetTurn = now;
        waiting.RemoveAll(w => w.MetTurn > 0 && now - w.MetTurn >= MetTurns || now - w.Turn > WaitTurns);
        if (!text.Contains('?')) return;
        foreach (var c in CalledButAway(text))
        {
            waiting.RemoveAll(w => w.NpcId == c.Id);
            waiting.Add(new SaidToAbsent { NpcId = c.Id, Said = Clip(text, 300), Turn = now });
        }
        while (waiting.Count > 3) waiting.RemoveAt(0);
    }

    private string AskedWhileAway()
    {
        var met = Story.Drama.SaidToAbsent.Where(w => IsHere(w.NpcId)).ToList();
        return met.Count == 0 ? "" : "# Asked of them while they were away, and never answered\n" + string.Concat(met.Select(w => $"- to {Story.Register.NameOf(w.NpcId)} [{w.NpcId}]: \"{w.Said}\"\n"))
            + "Now they are here. Whoever heard it then has told them, or tells them now in front of the protagonist; they answer it, or say what they want before they do, unless that has already been said since they came. It is not left lying.\n";
    }
}
