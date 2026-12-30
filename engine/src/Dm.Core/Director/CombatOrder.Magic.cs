using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>The rest of what the buttons do, in words: a spell, a potion, closing in, dashing, getting clear.</summary>
public sealed partial record CombatOrder
{
    /// <summary>A spell the character can cast in a fight. Aim: "foe", "friend", "self", "area" or "point".</summary>
    public sealed record Spell(string Id, IReadOnlyList<string> Names, string Aim, int MaxTargets = 1, bool Repeat = false);
    public sealed record Friend(string Id, string Name, bool Self = false);
    public sealed record Potion(string Id, IReadOnlyList<string> Names);

    public string? SpellId { get; init; }
    public string? ItemId { get; init; }
    public int? Slot { get; init; }
    public IReadOnlyList<string> TargetIds { get; init; } = Array.Empty<string>();

    private static readonly Regex Casts = new(@"\b(?:cast|casting|conjure|lanzo|conjuro|invoco)\b", Opt);
    private static readonly Regex Level = new(@"\b(?:(?:at|with a|using a|a|de|con)\s+)?(?:(?:level|nivel)\s+([1-9])|([1-9])(?:st|nd|rd|th)[- ]level)(?:\s+(?:slot|espacio))?\b", Opt);
    private static readonly Regex Everyone = new(@"\b(?:all|both|everyone|everybody|them|todos|todas|ambos|ambas|los dos|las dos)\b", Opt);
    private static readonly Regex OnMe = new(@"\b(?:myself|on me|mi mismo|mi misma|sobre mi)\b", Opt);
    private static readonly Regex Drinks = new(@"\b(?:drink|quaff|swallow|down|bebo|trago|tomo)\b", Opt);
    private static readonly Regex Dashes = new(@"^\s*(?:i\s+)?(?:dash|take the dash action|corro a toda velocidad)\s*[.!]*\s*$", Opt);
    private static readonly Regex Leaves = new(@"^\s*(?:i\s+)?(?:disengage|take the disengage action|me destrabo|me retiro con cuidado)\s*[.!]*\s*$", Opt);
    private static readonly Regex Closes = new(
        @"^\s*(?:i\s+|me\s+)?(?:move|walk|run|go|step|get|rush|acerco|voy|corro|avanzo)\s+(?:up\s+|over\s+|closer\s+|close\s+|in\s+|right\s+)*(?:to|towards?|next to|beside|al?|hacia|hasta|junto al?)\s+(?:the\s+|el\s+|la\s+|los\s+|las\s+)?(?<who>[^,;]+?)\s*[.!]*\s*$", Opt);

    private static readonly HashSet<string> MagicDressing = new((
        "cast casting conjure use spell cantrip magic slot level all both everyone everybody them myself me self friend ally wound wounds hurt "
        + "lanzo conjuro invoco uso hechizo truco magia espacio nivel todos todas ambos ambas dos mi mismo misma aliado aliada herida heridas "
        + "drink quaff swallow bebo trago tomo potion pocion healing curacion").Split(' '), StringComparer.Ordinal);

    private static List<string> Said(string text) => Regex.Split(TextNorm.Fold(text), @"[^\p{L}\p{Nd}']+").Where(w => w.Length > 0).ToList();
    private static HashSet<string> NameParts(string name) =>
        Regex.Split(TextNorm.Fold(name), @"[^\p{L}\p{Nd}]+").Where(w => w.Length >= 3 && w is not ("the" or "and" or "los" or "las" or "del")).ToHashSet(StringComparer.Ordinal);
    private static string Plain(string s) => " " + string.Join(' ', Regex.Split(TextNorm.Fold(s), @"[^\p{L}\p{Nd}]+").Where(w => w.Length > 0)) + " ";

    /// <summary>A spell, a potion or a plain move in the words, or null. Nothing is guessed: any word it cannot place leaves the turn to the DM.</summary>
    public static CombatOrder? ReadOther(string? text, IReadOnlyList<Foe> foes, IReadOnlyList<Friend> friends, IReadOnlyList<Spell> spells, IReadOnlyList<Potion> potions,
        IEnumerable<string> others, string? lastId = null)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 160) return null;
        if (Dashes.IsMatch(text)) return new CombatOrder("dash");
        if (Leaves.IsMatch(text)) return new CombatOrder("disengage");
        if (NotAnOrder.IsMatch(text) || text.Contains('"')) return null;

        if (Closes.Match(text) is { Success: true } m)
        {
            var who = Said(m.Groups["who"].Value);
            var near = foes.Select(f => (f.Id, parts: NameParts(f.Name))).Concat(friends.Where(f => !f.Self).Select(f => (f.Id, parts: NameParts(f.Name))))
                .Where(x => x.parts.Count > 0 && who.All(w => x.parts.Contains(w) || w is "the" or "de" or "del")).ToList();
            return near.Count == 1 ? new CombatOrder("move", near[0].Id) : null;
        }

        string said = Plain(text);
        if (Drinks.IsMatch(text) && potions.Count > 0)
        {
            var hit = potions.Where(p => p.Names.Any(n => said.Contains(Plain(n), StringComparison.Ordinal))).OrderByDescending(p => p.Names.Max(n => n.Length)).FirstOrDefault()
                ?? (Regex.IsMatch(said, @" (?:potion|pocion) ") && potions.Count == 1 ? potions[0] : null);
            if (hit is null) return null;
            var words = hit.Names.SelectMany(Said).ToHashSet(StringComparer.Ordinal);
            return Said(text).All(w => words.Contains(w) || Dressing.Contains(w) || MagicDressing.Contains(w)) ? new CombatOrder("potion") { ItemId = hit.Id } : null;
        }

        // The longest name wins: "sleep" may hide in another, and "light" in a hammer, so one-word spells need to be cast in so many words.
        var found = spells.SelectMany(s => s.Names.Select(n => (s, n: Plain(n)))).Where(x => said.Contains(x.n, StringComparison.Ordinal))
            .Where(x => Casts.IsMatch(text) || x.n.Trim().Contains(' ')).OrderByDescending(x => x.n.Length).FirstOrDefault();
        if (found.s is not { } spell) return null;
        string rest = said.Replace(found.n, " ", StringComparison.Ordinal);
        int? slot = null;
        if (Level.Match(rest) is { Success: true } lv)
        {
            slot = int.Parse(lv.Groups[1].Success ? lv.Groups[1].Value : lv.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture);
            rest = rest.Remove(lv.Index, lv.Length);
        }

        var foeParts = foes.Select(f => (f.Id, f.DistanceFeet, parts: NameParts(f.Name))).ToList();
        var friendParts = friends.Select(f => (f.Id, f.Self, parts: NameParts(f.Name))).ToList();
        var names = foeParts.SelectMany(x => x.parts).Concat(friendParts.SelectMany(x => x.parts)).ToHashSet(StringComparer.Ordinal);
        var left = Said(rest);
        if (left.Any(w => !Dressing.Contains(w) && !MagicDressing.Contains(w) && !names.Contains(w))) return null;
        if (others.SelectMany(NameParts).Any(p => !names.Contains(p) && !Dressing.Contains(p) && left.Contains(p))) return null;

        var order = new CombatOrder("spell") { SpellId = spell.Id, Slot = slot };
        if (spell.Aim == "self") return order;
        // Those named, best match first; several people may be named at once.
        var foesNamed = foeParts.Where(x => x.parts.Any(left.Contains)).OrderByDescending(x => x.parts.Count(left.Contains)).ThenBy(x => x.DistanceFeet).Select(x => x.Id).ToList();
        var friendsNamed = friendParts.Where(x => x.parts.Any(left.Contains)).Select(x => x.Id).ToList();
        bool all = Everyone.IsMatch(rest);
        int max = Math.Max(1, spell.MaxTargets);
        if (spell.Aim == "friend")
        {
            // Mending an enemy is a thing to talk about first.
            if (foesNamed.Count > 0) return null;
            string? self = friends.FirstOrDefault(f => f.Self)?.Id;
            var whom = friendsNamed.Count > 0 ? friendsNamed : all && max > 1 ? friends.Select(f => f.Id).ToList() : self is not null && (friends.Count == 1 || OnMe.IsMatch(TextNorm.Fold(rest)) || max > 1) ? new List<string> { self } : new();
            return whom.Count == 0 ? null : order with { TargetIds = whom.Take(max).ToList() };
        }
        if (friendsNamed.Count > 0 || foes.Count == 0) return null;
        var nearest = foeParts.OrderBy(f => f.Id == lastId && !Nearest.IsMatch(text) ? 0 : 1).ThenBy(f => f.DistanceFeet).ThenBy(f => f.Id, StringComparer.Ordinal).Select(f => f.Id).ToList();
        var at = foesNamed.Count > 0 && !(all && max > 1) ? foesNamed : nearest;
        if (spell.Aim is "area" or "point") return order with { TargetId = at[0], TargetIds = new[] { at[0] } };
        // Two rats share a name: one rat is meant, unless both are.
        var chosen = (all && max > 1 ? at : at.Take(1)).Take(max).ToList();
        for (int i = 0; spell.Repeat && chosen.Count < max; i++) chosen.Add(chosen[i]);
        return order with { TargetId = chosen[0], TargetIds = chosen };
    }
}
