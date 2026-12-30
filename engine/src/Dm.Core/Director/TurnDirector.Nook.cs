using System.Text;
using System.Text.RegularExpressions;
using Dm.Core.Story.Context;

namespace Dm.Core.Director;

/// <summary>
/// Cellars, lofts and cupboards that only the telling knows: the map has no room for them, so nothing on record says that the
/// protagonist is already down there. The lines that took them in are shown again, or they go down the same steps twice.
/// </summary>
public sealed partial class TurnDirector
{
    private const string NookWords = "cellar|attic|loft|cupboard|closet|pantry|larder|storeroom|shed|hut|tent|wagon|cabin|crypt|vault|tunnel|pit|sótano|bodega|desván|altillo|armario|despensa|cobertizo|choza|tienda|carreta|camarote|cripta|túnel|foso";
    private const RegexOptions NookOptions = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    /// <summary>"…has you across the green and into a cool, dim cellar": the DM puts "you" inside.</summary>
    private static readonly Regex TakenIn = new(
        @"\b(?:you|your|te|tu|tus|os)\b[^.!?]*\b(?:into|inside|down (?:in|into|to)|up (?:in|into|to)|dentro de|hasta|al|a la|en el|en la)\s+(?:[\p{L}'’,-]+\s+){0,5}?(?<nook>" + NookWords + @")\b", NookOptions);

    private static readonly Regex TakenOut = new(
        @"\b(?:you|te|sales|subes)\b[^.!?]*\b(?:out of|leave|leaving|back (?:up|out|down|outside)|climb out|come out|step out|into the (?:open|street|daylight)|sales|dejas atrás|fuera de|de vuelta)\b", NookOptions);

    /// <summary>"I climb inside the cupboard", "I open the cupboard and climb inside it": said by the player, granted or not by the line after.</summary>
    private static readonly Regex GoesIn = new(
        @"\b(?:I|I'm|I’m|me|entro|bajo|subo)\b[^.!?]*(?:\b(?:into|inside|down (?:in|into|to|those|the)|up (?:in|into|to)|dentro de|al|a la|en el|en la)\s+(?:[\p{L}'’,-]+\s+){0,5}?(?:" + NookWords + @")\b|\b(?:" + NookWords + @")\b[^.!?]*\b(?:climb|get|go|crawl|slip|step|squeeze|meto|entro)\s*(?:in|inside|into|dentro)\b)", NookOptions);

    private static readonly Regex GoesOut = new(
        @"\bI(?:'m|’m)?\b[^.!?]*\b(?:out of|leave|leaving|back (?:up|out|outside)|(?:climb|come|step|burst|get|go|going) (?:out|up))\b|\b(?:salgo|subo de|me voy)\b", NookOptions);

    private static readonly Regex Threshold = new(@"\b(?:hatch|steps?|stairs?|ladder|lid|trapdoor|trampilla|escalones|escalera|" + NookWords + @")\b", NookOptions);

    /// <summary>The narrator's lines, oldest first, that say who is in the nook the protagonist was last taken into; empty when they are in none.</summary>
    public static IReadOnlyList<string> InTheNook(IEnumerable<(string Kind, string Text)> told)
    {
        var kept = new List<string>();
        string? asked = null;
        foreach (var (kind, text) in told)
        {
            if (kind == "player")
            {
                // Going in while already in is the very slip this is for: it changes nothing.
                if (GoesIn.IsMatch(text)) asked = kept.Count == 0 ? text : null;
                else { asked = null; if (GoesOut.IsMatch(text)) kept.Clear(); }
                continue;
            }
            if (asked is not null) { kept.Add("The player: " + asked); kept.Add(text); asked = null; continue; }
            foreach (var sentence in Regex.Split(text, @"(?<=[.!?…])\s+"))
            {
                if (TakenIn.IsMatch(sentence)) { if (kept.Count == 0 || TakenOut.IsMatch(sentence)) kept.Clear(); kept.Add(sentence); }
                else if (kept.Count > 0 && TakenOut.IsMatch(sentence)) kept.Clear();
                else if (kept.Count > 0 && Threshold.IsMatch(sentence)) kept.Add(sentence);
            }
        }
        return kept.Count <= 6 ? kept : kept.Take(2).Concat(kept.TakeLast(4)).ToList();
    }

    private string AlreadyInside()
    {
        var lines = InTheNook(Story.Transcript.Items.Where(u => u.Kind is "dm" or "player" && u.SceneId == Story.Scene.SceneId).Select(u => (u.Kind, u.Text)));
        if (lines.Count == 0) return "";
        var sb = new StringBuilder("=== WHO IS WHERE, AS TOLD ===\n");
        foreach (var l in lines) sb.Append("- ").Append(Clip(l, 240)).Append('\n');
        return sb.Append("This holds until the telling moves somebody; if they were kept from going in, they are not in. Whoever is already inside does not go in again: if the player speaks as if they were elsewhere, go on from where they are. "
            + "Nobody else is suddenly in or out either: whoever comes or goes is told doing it.\n").ToString();
    }
}
