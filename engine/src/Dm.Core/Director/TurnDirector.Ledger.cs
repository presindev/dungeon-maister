using System.Text.RegularExpressions;
using Dm.Core.Rules;

namespace Dm.Core.Director;

/// <summary>
/// Short reminders of what the record says where the telling tends to lose it: wounds nobody mentions again, things that changed
/// hands while ten older lines still say otherwise, people told as being led away who never left.
/// </summary>
public sealed partial class TurnDirector
{
    /// <summary>How long a thing that changed hands stays worth a reminder, in turns.</summary>
    internal const int HandsTurns = 8;
    /// <summary>How long a told leading-away that never ended is brought up, in turns.</summary>
    internal const int TakenTurns = 4;
    /// <summary>How long a wound is kept on the card, in turns.</summary>
    internal const int WoundTurns = 8;
    /// <summary>Turns without a word of somebody who stands by before the DM is asked what they are doing.</summary>
    internal const int ForgottenAfter = 6;
    /// <summary>Turns in one scene after which it is to come to a head. Seen: twenty-six turns in one tent, a march put off seven times.</summary>
    internal const int LongScene = 14;
    /// <summary>Said twice, then again three turns later, so that it does not become part of the furniture.</summary>
    public static bool OverstaysAt(int turns) => turns >= LongScene && (turns - LongScene) % 5 < 2;
    private const RegexOptions Words = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex WoundTold = new(@"\b(?:wound\w*|bleed\w*|bled|bruis\w*|club+ed|gor(?:ed|ing)|batter\w*|wince\w*|ribs?|bandag\w*|gash\w*|limp\w*|sore|aches?|aching|throb\w*|sting\w*|your\s+(?:hurt|torn|bitten|burnt|burned|cut|gored)|herid\w*|sangr\w*|vend\w*|coje\w*)\b", Words);

    /// <summary>The protagonist's own state, as lines under who is here.</summary>
    private string HeroLedger()
    {
        var sb = new System.Text.StringBuilder();
        var hero = State.Player;
        int now = Story.Drama.Turn;
        if (Story.Wounds.Count > 0 && hero.Hp < hero.MaxHp && _g.Ctx.Encounter is not { Over: false })
        {
            int ago = now - Story.Wounds.Max(w => w.Turn);
            long since = Story.Wounds.Max(w => w.FromUtterance);
            bool told = Story.Transcript.Items.Any(u => u.Kind != "player" && Number(u.Id) >= since && WoundTold.IsMatch(u.Text));
            // Asked for once, not for ever: with the reminder standing every turn, thirteen answers in a row had the same bruised side in them.
            if (ago <= WoundTurns)
            {
                string what = string.Join("; ", Story.Wounds.Select(w => $"{(w.Kind.Length > 0 ? w.Kind + " " : "")}harm{(w.By.Length > 0 ? $" from {w.By}" : "")}{(w.With.Length > 0 ? $" ({w.With})" : "")}"));
                sb.Append($"- {hero.Name} is hurt and not healed: {what}.");
                if (told) sb.Append(" It has been told: leave it out of the narration now, unless somebody tends it or it is struck again.");
                else if (ago is 1 or 2) sb.Append(" Nobody has mentioned it since: in this answer let it be felt in what they do, or let somebody notice it, once, in half a sentence and without new harm.");
                sb.Append('\n');
            }
        }
        var bloody = _g.PresentOthers().Where(c => !c.Dead && Story.DrewBlood.Contains(c.Id) && !_g.IsPartyMember(c.Id) && _g.PartySees(c) && State.Leader.Pos.DistanceFeet(c.Pos) <= 30).ToList();
        if (bloody.Count > 0 && _g.Ctx.Encounter is not { Over: false })
            sb.Append($"- {string.Join(", ", bloody.Select(c => $"{c.Name} [{c.Id}]"))} drew blood and is still within reach, with no fight running. If it goes on attacking, or the player goes at it, that is a fight and not a row of checks: start_encounter now. If it has let go or given way, play on.\n");
        if (OverstaysAt(Story.Scene.Turn) && _g.Ctx.Encounter is not { Over: false } && Story.Bible.Form?.Id != "siege")
            sb.Append($"- This scene has run {Story.Scene.Turn} turns in one place: bring it to its head and out of here within an answer or two. Whoever has threatened to take somebody away, to leave, to fetch others or to wait no longer does it now and is not put off again; "
                + "if that strikes the protagonist, it is what their next roll is about, and a lost one takes them there (travel_to in on_failure). If nobody presses, what there was to find here is used up and where it leads is in plain sight. Nothing new to search or argue over is opened here.\n");
        var hands = Story.Hands.Where(h => now - h.Turn <= HandsTurns).ToList();
        if (hands.Count > 0)
        {
            sb.Append("- Changed hands lately; this is where each thing IS, whatever older lines say: ");
            sb.AppendJoin("; ", hands.GroupBy(h => h.To).Select(g => $"{string.Join(", ", g.Select(h => h.Name))} → {HolderName(g.Key)}")).Append(".\n");
        }
        return sb.ToString();
    }

    private string HolderName(string? id) => id is null ? "gone" : id == State.PlayerId ? $"{State.Player.Name} (has it now)" : Story.Register.Contains(id) ? Story.Register.NameOf(id) : State.Creatures.GetValueOrDefault(id)?.Name ?? id;

    /// <summary>Whether a text names somebody, as the name is written.</summary>
    private static bool Names(string text, string name) => Regex.IsMatch(text, $@"\b{Regex.Escape(name)}\b", name.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? RegexOptions.IgnoreCase : RegexOptions.None);

    private static long Number(string utterance) => long.TryParse(utterance[(utterance.IndexOf(':') + 1)..], out long n) ? n : 0;

    /// <summary>
    /// For somebody still here: how many of the player's turns ago the telling first had them led, dragged or carried off, without the
    /// record ever letting them go. Zero when it did not, or only just did.
    /// </summary>
    private int TakenAwaySince(Creature c)
    {
        string name = Story.Register.Get(c.Id)?.ShortName is { Length: > 2 } shorter ? shorter : c.Name.Split(' ')[0];
        if (name.Length < 3 || _g.IsPartyMember(c.Id) || c.Name.StartsWith("the ", StringComparison.OrdinalIgnoreCase)) return 0;
        string n = $"(?-i:{Regex.Escape(name)})";   // as it is written: somebody is called Man, and "man" is in every other line
        const string off = @"[^.;:!?]{0,40}\b(?:off|away|toward|towards|up|down|into|out)\b";
        var taken = new Regex($@"\b(?:drag|haul|march|pull|push|shov|carr|forc|escort|hustl)\w*\s+(?:\w+\s+)?{n}\b{off}|\b{n}\b[^.;:!?]{{0,25}}\b(?:is|was|being)\b[^.;:!?]{{0,15}}\b(?:dragged|hauled|marched|pulled|pushed|shoved|carried|forced|led|taken){off}", Words);
        int turns = 0, first = 0;
        foreach (var u in Story.Transcript.Items.AsEnumerable().Reverse().TakeWhile(u => u.LocationId is null || u.LocationId == State.CurrentLocationId).Take(60))
        {
            if (u.Kind == "player") turns++;
            else if (u.Kind == "dm" && taken.IsMatch(u.Text)) first = turns;
        }
        // Later than that it is no longer under way: they were let go, locked up or fought over, and the reminder would only nag.
        return first is >= 2 and <= TakenTurns ? first : 0;
    }

    /// <summary>For one of the adventure's people who stands by and has had a part here: turns since they last spoke or were named, when that is long ago.</summary>
    private int ForgottenFor(Creature c)
    {
        if (_g.IsPartyMember(c.Id)) return 0;
        // Also whoever was left here earlier and is found again: a crossbowman told to mind the top of a shaft was not there for the DM when they came back up.
        bool metHere = Story.Transcript.Items.Any(u => u.SpeakerId == c.Id && u.LocationId == State.CurrentLocationId);
        if (Story.Bible.Npc(c.Id) is null && !metHere) return 0;
        string name = Story.Register.Get(c.Id)?.ShortName is { Length: > 2 } shorter ? shorter : (Story.Bible.Npc(c.Id) is null ? c.Name : c.Name.Split(' ')[0]);
        int turns = 0;
        foreach (var u in Story.Transcript.Items.AsEnumerable().Reverse().TakeWhile(u => u.SceneId == Story.Scene.SceneId))
        {
            if (u.SpeakerId == c.Id || Names(u.Text, name)) return turns is ForgottenAfter or ForgottenAfter + 1 ? turns : 0;   // asked for twice, then let be
            if (u.Kind == "player") turns++;
        }
        return metHere && turns is 2 or 3 ? turns : 0;   // no part in this scene yet
    }

    /// <summary>
    /// People on no map at all whom the last passages told here still name. Seen: a friend dragged below ("leave"), then told as hauled out of the
    /// water by the player, was never put back, and the card's "not here" had the DM drop him without a word.
    /// </summary>
    /// <summary>Turns without a word of somebody who stood at the hero's side when it began, after which the world may bring them back.</summary>
    internal const int LostSightAfter = 12;

    /// <summary>
    /// Those who were there when the adventure opened and have not been seen, heard or named since for a long while. Twice the one who sent for the
    /// hero, or hired her, was never told of again after the first scene.
    /// </summary>
    private string LostSightOf()
    {
        var items = Story.Transcript.Items;
        var lost = new List<string>();
        foreach (string id in Story.Bible.Opening.PresentNpcIds)
        {
            if (Story.Bible.Npcs.FirstOrDefault(n => n.Id == id) is not { } n || !State.Creatures.TryGetValue(id, out var c) || c.Dead || c.LocationId == State.CurrentLocationId || _g.IsPartyMember(id)) continue;
            string name = n.ShortName is { Length: > 2 } shorter ? shorter : n.Name.Split(' ')[0];
            int last = -1;
            for (int i = items.Count - 1; i >= 0 && last < 0; i--) if (items[i].SpeakerId == id || Names(items[i].Text, name)) last = i;
            int turns = items.Skip(last + 1).Count(u => u.Kind == "player");
            if (last >= 0 && turns >= LostSightAfter) lost.Add($"{Story.Register.NameOf(id)} [{id}] ({turns} turns; wants: {Clip(n.Want, 140)})");
        }
        return lost.Count == 0 ? "" : "There when all this began, and not seen or heard of since: " + string.Join("; ", lost.Take(2))
            + ". If this can be their doing, let it be: they come, send somebody, or what they have been about meanwhile shows here. ";
    }

    /// <summary>
    /// What the protagonist set out to do, when the telling has left it alone for a long while. Seen: sent down to find a godchild who had stopped
    /// eating, the hero found her and sat by her cot, salt fish beside it, and her hunger was never spoken of again.
    /// </summary>
    private string ErrandLeftAlone()
    {
        if (Story.Trackers.Threads.FirstOrDefault(t => t.Id == Dm.Core.Story.Bible.BibleValidator.OpeningThreadId) is not { IsOpen: true } errand) return "";
        int turns = Story.Drama.Turn - errand.LastTouchedTurn;
        return turns < LostSightAfter ? "" : $"What the protagonist set out to do has not come into the telling for {turns} turns: \"{errand.Title}\". If somebody or something here bears on it, that shows now, in what they do or in the state they are in, without anybody naming the errand. ";
    }

    private string NowhereButTold()
    {
        var told = Story.Transcript.Items.TakeLast(7).Where(u => u.Kind == "dm" && u.LocationId == State.CurrentLocationId).Select(u => u.Text).ToList();
        var lost = Story.Bible.Npcs.Where(n => State.Creatures.TryGetValue(n.Id, out var c) && !c.Dead && string.IsNullOrEmpty(c.LocationId) && !_g.IsPartyMember(n.Id) && Story.Transcript.Items.Any(u => u.SpeakerId == n.Id))
            .Select(n => (Npc: n, Name: n.ShortName is { Length: > 2 } shorter ? shorter : n.Name.Split(' ')[0]))
            .Where(x => told.Any(t => Names(t, x.Name))).ToList();
        return lost.Count == 0 ? "" : $"On no map, though lately told of here: {string.Join(", ", lost.Select(x => $"{Story.Register.NameOf(x.Npc.Id)} [{x.Npc.Id}]"))}. If the last passages have them here after all (freed, hauled out, come back, lying close by), "
            + "put them back in this answer with move_creature near somebody who is here, and say what they are doing. If they really went, they stay away.\n";
    }
}
