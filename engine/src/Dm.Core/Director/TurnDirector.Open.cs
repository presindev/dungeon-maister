using System.Text;
using System.Text.RegularExpressions;
using Dm.Core.Story.Context;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>Two things a long scene loses: what a page was already read to say, and the person who asked something and got no answer.</summary>
public sealed partial class TurnDirector
{
    private const RegexOptions OpenOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private static readonly Regex OnPaper = new(@"\b(?:books?|head-book|pages?|lines?|letters?|papers?|sheets?|signs?|notes?|slates?|lists?|ledgers?|columns?|entry|entered|writ(?:e|es|ten|ing)|wrote|reads?|chalk(?:ed|s)?|tags?|libros?|páginas?|líneas?|cartas?|papeles|papel|hojas?|notas?|pizarra|listas?|escrit[oa]s?|escribe|escribió|pone|apuntad[oa]s?|chapa)\b", OpenOptions);

    private static readonly Regex Quoted = new("[\"“«][^\"”»]{3,}[\"”»]", RegexOptions.CultureInvariant);

    /// <summary>What was told earlier in this place as standing written: quoted by the narrator, or said by whoever holds the pen.</summary>
    private string AlreadyWritten(string playerText)
    {
        if (!OnPaper.IsMatch(playerText)) return "";
        var lines = Story.Transcript.Items.Where(u => u.Kind is "dm" or "npc" && u.LocationId == State.CurrentLocationId)
            .SelectMany(u => Regex.Split(u.Text, @"(?<=[.!?…])\s+").Where(s => OnPaper.IsMatch(s) && (Quoted.IsMatch(s) || u.Kind == "npc" && Regex.IsMatch(s, @"\b(?:I wrote|is what I wrote|entered|written|says|reads|he escrito|apunté|pone|dice)\b", OpenOptions)))
                .Select(s => (u.Kind == "npc" ? u.Speaker + ": " : "") + Clip(s, 240))).Distinct().ToList();
        if (lines.Count == 0) return "";
        // The first readings settle what stands there; the last may have added to it.
        var shown = lines.Count <= 5 ? lines : lines.Take(2).Concat(lines.TakeLast(3)).ToList();
        return "=== ALREADY READ OR WRITTEN ===\n- " + string.Join("\n- ", shown) + "\nWhat stands written stays as it was first read; only something added or struck out before the protagonist's eyes changes it.\n";
    }

    /// <summary>Somebody put a question to the protagonist, was passed over, and has not been heard or seen since.</summary>
    private string LeftStanding(string playerText)
    {
        var items = Story.Transcript.Items;
        int turns = 0;
        var heardSince = new HashSet<string>(StringComparer.Ordinal);
        var toldSince = new StringBuilder(playerText);
        for (int i = items.Count - 1; i >= 0 && turns <= 6; i--)
        {
            var u = items[i];
            if (u.SceneId != Story.Scene.SceneId) break;
            if (u.Kind == "player") turns++;
            if (u.Kind == "npc" && u.SpeakerId is { } id && heardSince.Add(id) && turns >= 2 && u.Text.Contains('?')
                && Story.Scene.Present.Contains(id) && !_g.IsPartyMember(id) && State.Creatures.TryGetValue(id, out var c) && !c.Dead && c.LocationId == State.CurrentLocationId
                && !toldSince.ToString().Contains(c.Name.Split(' ')[0], StringComparison.OrdinalIgnoreCase))
                return $"=== LEFT STANDING ===\n{c.Name} [{id}] asked: \"{Clip(u.Text, 220)}\" The protagonist answered others, and nobody has told what became of it. This time {c.Name} does something about it, "
                    + "in a line beside whatever else happens: asks again in other words, takes the silence for an answer and says which, leaves word, or goes back to whoever sent them.\n";
            if (u.Kind is "dm" or "npc") toldSince.Append(' ').Append(u.Text);
        }
        return "";
    }
}
