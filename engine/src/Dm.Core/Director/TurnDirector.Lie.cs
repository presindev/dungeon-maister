using System.Text.RegularExpressions;
using Dm.Core.Story;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>How the land lies, and what somebody is always shown doing.</summary>
public sealed partial class TurnDirector
{
    private const RegexOptions LieOptions = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    /// <summary>
    /// +1 when <paramref name="to"/> lies above <paramref name="from"/>, -1 when below, 0 when nobody says. The adventure tells a way
    /// from one of its ends only ("the cutters' stair up from the pit"), so whoever stands at the other end has to be told.
    /// </summary>
    public static int Lies(AdventureBible bible, string from, string to)
    {
        static int Read(BibleLocation? place, string cameFrom)
        {
            foreach (var e in place?.Entrances.Where(e => e.From == cameFrom) ?? Enumerable.Empty<BibleEntrance>())
            {
                // "a ladder that can be drawn up from above" is let down to this place.
                if (Regex.IsMatch(e.Kind, @"\b(?:from above|desde arriba)\b", LieOptions)) return -1;
                if (Regex.IsMatch(e.Kind, @"\b(?:from below|desde abajo)\b", LieOptions)) return 1;
                if (Regex.IsMatch(e.Kind, @"\b(?:up from|up out of|climb(?:s|ing)? (?:up )?(?:from|out)|sube desde)\b", LieOptions)) return 1;
                if (Regex.IsMatch(e.Kind, @"\b(?:down from|down into|(?:ladder|stairs?|steps|scaffold|ramp) down (?:the|a)|descent|descends?|drops? into|lowered|baja desde)\b", LieOptions)) return -1;
            }
            return 0;
        }
        int there = Read(bible.Locations.FirstOrDefault(l => l.Id == to), from);
        return there != 0 ? there : -Read(bible.Locations.FirstOrDefault(l => l.Id == from), to);
    }

    /// <summary>One line on which neighbouring places are up and which down from here; empty when the adventure does not say.</summary>
    private string LieOfTheLand()
    {
        var said = State.Map.Exits.Where(x => x.ToLocationId is not null && !x.Hidden).Select(x => x.ToLocationId!).Distinct()
            .Select(to => (to, way: Lies(Story.Bible, State.CurrentLocationId, to))).Where(x => x.way != 0)
            .Select(x => $"{Story.Register.NameOf(x.to)} is {(x.way > 0 ? "above: one goes up to it and comes down from it" : "below: one goes down to it and comes up from it")}").ToList();
        return said.Count == 0 ? "" : "How the land lies: " + string.Join("; ", said) + ".\n";
    }

    /// <summary>The eyebrow, the pipe, the pencil: what the telling has shown of one person in three or more of the last passages about them.</summary>
    public static List<string> WornLook(IEnumerable<string> narration, IReadOnlyList<string> names)
    {
        var skip = new HashSet<string>(names.SelectMany(TextNorm.ContentTokens), StringComparer.Ordinal);
        var about = narration.SelectMany(t => Regex.Split(t, @"(?<=[.!?…])\s+")).Where(s => names.Any(n => s.Contains(n, StringComparison.OrdinalIgnoreCase))).ToList();
        // What people are drawn with is worn at the second showing, however long ago the first was.
        var drawn = about.SelectMany(s => Regex.Matches(s, @"\b(?:eyebrows?|pipe|pencil|apron|moustache|beard|spectacles|skirts?|hem|shawl|scarf|cloak|cejas?|pipa|lápiz|delantal|bigote|barba|faldas?|chal|bufanda|capa)\b", LieOptions).Select(m => m.Value.ToLowerInvariant()).DistinctBy(TextNorm.Stem))
            .Where(w => !skip.Contains(TextNorm.Stem(w))).GroupBy(TextNorm.Stem).Where(g => g.Count() >= 2).OrderByDescending(g => g.Count()).Select(g => g.Last()).ToList();
        about = about.TakeLast(8).ToList();
        var worn = about.SelectMany(s => Regex.Matches(s, @"\b(?:his|her|their|its|su|sus)\s+(?:[\p{L}'’-]+\s+){0,2}?(?<thing>[\p{L}'’-]{4,})", LieOptions).Select(m => m.Groups["thing"].Value.ToLowerInvariant())
                .Concat(Regex.Matches(s, @"\b(?:eyebrow|pipe|pencil|slate|apron|shawls?|mittens?|moustache|beard|spectacles|stick|ceja|pipa|lápiz|pizarra|delantal|bigote|barba|bastón)\b", LieOptions).Select(m => m.Value.ToLowerInvariant()))
                .Where(w => !Common.Contains(w) && !skip.Contains(TextNorm.Stem(w))).DistinctBy(TextNorm.Stem))
            .GroupBy(TextNorm.Stem).Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(3).Select(g => g.Last()).ToList();
        return worn.Concat(drawn).DistinctBy(TextNorm.Stem).Take(3).ToList();
    }

    private static readonly HashSet<string> Common = new(StringComparer.Ordinal)
    {
        "face", "eyes", "head", "hand", "hands", "voice", "back", "side", "feet", "mouth", "shoulder", "shoulders", "people", "name", "words", "work", "place", "floury", "thin", "stiff", "long", "good", "other", "last", "first",
        "raised", "straw", "cara", "ojos", "cabeza", "mano", "manos", "boca", "espalda", "gente", "nombre", "trabajo", "lugar",
    };

    /// <summary>Those in the scene, whoever was spoken of or heard last first.</summary>
    private IEnumerable<string> LatestFirst()
    {
        var items = Story.Transcript.Items;
        return Story.Scene.Present.Where(id => id != State.PlayerId).Select(id =>
        {
            string first = Story.Register.NameOf(id).Split(' ')[0];
            int last = items.Count - 1;
            while (last >= 0 && items.Count - last < 60 && items[last].SpeakerId != id && !(first.Length >= 3 && first != "the" && items[last].Kind == "dm" && items[last].Text.Contains(first, StringComparison.Ordinal))) last--;
            return (id, last);
        }).OrderByDescending(x => x.last).Select(x => x.id);
    }

    private List<string> WornLook(string npcId)
    {
        string name = Story.Register.NameOf(npcId);
        return WornLook(Story.Transcript.Items.Where(u => u.Kind == "dm").TakeLast(40).Select(u => u.Text), new[] { name, name.Split(' ')[0] }.Where(n => n.Length >= 3 && !n.Equals("the", StringComparison.OrdinalIgnoreCase)).Distinct().ToList());
    }
}
