using Dm.Core.Common;
using Dm.Core.Story.Text;
using Dm.Core.World;

namespace Dm.Core.Director;

/// <summary>
/// What a line of colour in a fight may lean on: the spot where the blow fell and the things beside it that were not used yet, instead of
/// the description of the whole place (a small model takes the first image of it every time), and one angle to look from.
/// </summary>
public static class CombatScenery
{
    public const int NearFeet = 25;

    private static readonly string[] Angles =
    {
        "the footing: what boots and ground do under the blow",
        "a sound of the blow itself, and nothing of the surroundings",
        "how the one who was struck takes it: hands, breath, stance",
        "the weapon: its weight, its line, what it does on the way back",
        "something beside the fighters that is knocked, splashed or trampled, without breaking or moving it for good",
        "the half second after: who gives ground and who does not",
    };

    public static string Angle(long revision) => Angles[(int)(((revision % Angles.Length) + Angles.Length) % Angles.Length)];

    /// <param name="visible">Cells the party sees: nothing else may be named.</param>
    /// <param name="told">What was narrated lately: a thing already used there is left out.</param>
    public static string Spot(LocationMap map, GridPos at, IReadOnlySet<GridPos> visible, IReadOnlyList<string> told)
    {
        var used = told.SelectMany(TextNorm.Tokens).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var near = map.Objects.Where(o => !o.Flag("hidden") && o.Name.Length > 0)
            .Select(o => (o.Name, Feet: o.Cells().Where(visible.Contains).Select(c => at.DistanceFeet(c)).DefaultIfEmpty(int.MaxValue).Min()))
            .Where(o => o.Feet <= NearFeet && !TextNorm.Tokens(o.Name).Any(w => w.Length > 3 && used.Contains(w)))
            .OrderBy(o => o.Feet).ThenBy(o => o.Name, StringComparer.Ordinal).Select(o => o.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
        string where = map.ZoneAt(at) is { Name.Length: > 0 } z ? $"{z.Name}, in {map.Name}" : map.Name;
        string ground = map.InBounds(at) ? map.Tiles[map.Index(at)].Surface.ToString().ToLowerInvariant() : "";
        return $"Where the fight is: {where}.{(ground is "" or "none" ? "" : $" Underfoot: {ground}.")}"
               + (near.Count > 0 ? $" Beside them: {string.Join(", ", near)}." : "") + " Nothing else of the place is within reach: name no other part of it.";
    }
}
