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
    private const RegexOptions Words = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    private static readonly Regex WoundTold = new(@"\b(?:wound\w*|bleed\w*|bled|bandag\w*|gash\w*|limp\w*|sore|aches?|aching|throb\w*|sting\w*|your\s+(?:hurt|torn|bitten|burnt|burned|cut|gored)|herid\w*|sangr\w*|vend\w*|coje\w*)\b", Words);

    /// <summary>The protagonist's own state, as lines under who is here.</summary>
    private string HeroLedger()
    {
        var sb = new System.Text.StringBuilder();
        var hero = State.Player;
        int now = Story.Drama.Turn;
        if (Story.Wounds.Count > 0 && hero.Hp < hero.MaxHp && _g.Ctx.Encounter is not { Over: false })
        {
            string what = string.Join("; ", Story.Wounds.Select(w => $"{(w.Kind.Length > 0 ? w.Kind + " " : "")}harm{(w.By.Length > 0 ? $" from {w.By}" : "")}{(now > w.Turn ? $", {now - w.Turn} turns ago" : "")}"));
            sb.Append($"- {hero.Name} is hurt and not healed: {what}.");
            long since = Story.Wounds.Max(w => w.FromUtterance);
            bool told = Story.Transcript.Items.Any(u => u.Kind != "player" && Number(u.Id) >= since && WoundTold.IsMatch(u.Text));
            if (!told && now > Story.Wounds.Max(w => w.Turn)) sb.Append(" Nobody has mentioned it since: in this answer let it be felt in what they do, or let somebody notice it, in half a sentence and without new harm.");
            sb.Append('\n');
        }
        var hands = Story.Hands.Where(h => now - h.Turn <= HandsTurns).ToList();
        if (hands.Count > 0)
        {
            sb.Append("- Changed hands lately; this is where each thing IS, whatever older lines say: ");
            sb.AppendJoin("; ", hands.GroupBy(h => h.To).Select(g => $"{string.Join(", ", g.Select(h => h.Name))} → {HolderName(g.Key)}")).Append(".\n");
        }
        return sb.ToString();
    }

    private string HolderName(string? id) => id is null ? "gone" : id == State.PlayerId ? $"{State.Player.Name} (has it now)" : Story.Register.Contains(id) ? Story.Register.NameOf(id) : State.Creatures.GetValueOrDefault(id)?.Name ?? id;

    private static long Number(string utterance) => long.TryParse(utterance[(utterance.IndexOf(':') + 1)..], out long n) ? n : 0;

    /// <summary>
    /// For somebody still here: how many of the player's turns ago the telling first had them led, dragged or carried off, without the
    /// record ever letting them go. Zero when it did not, or only just did.
    /// </summary>
    private int TakenAwaySince(Creature c)
    {
        string name = Story.Register.Get(c.Id)?.ShortName is { Length: > 2 } shorter ? shorter : c.Name.Split(' ')[0];
        if (name.Length < 3 || _g.IsPartyMember(c.Id) || c.Name.StartsWith("the ", StringComparison.OrdinalIgnoreCase)) return 0;
        string n = Regex.Escape(name);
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
}
