using System.Text;
using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Rules;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Text;
using Dm.Core.World;

namespace Dm.Core.Campaign;

/// <summary>
/// The nameless people of a place: patients in their beds, drinkers on the benches, porters at work. They are really
/// there (the map holds them, the party sees them, the DM is told of them) but have no sheet. When one of them matters
/// the DM gives them a stat block with spawn_creature, and that very figure becomes a creature where it lay or stood.
/// </summary>
public sealed partial class GameSession
{
    public const int MaxFolk = 16;
    private static readonly GridPos[] Beside = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
    private static readonly string[] Beds = { "bed", "bunk_bed", "cot", "bedroll" };
    private static readonly string[] Gathers = { "campfire", "well", "hearth", "fireplace", "stove", "bar_counter", "long_table", "market_stall", "stall", "notice_board", "fountain", "cauldron", "oven" };
    private static readonly Regex NotWork = new("tree|rock|boulder|stump|bush|log|grave|statue|pillar|column|stalagmite|bed$", RegexOptions.Compiled);
    private static readonly string[] Seats = { "chair", "stool", "bench", "pew" };

    /// <summary>A bed, a seat or a fire is here: it can be climbed over, but nobody stops to talk standing on it.</summary>
    internal bool OnFurniture(GridPos p) => State.Map.ObjectsAt(p).Any(o => Beds.Contains(o.Kind) || Seats.Contains(o.Kind) || Burns(o));

    /// <summary>A fire on the ground: nobody comes to a stand in it, lit or not.</summary>
    private static bool Burns(World.MapObject o) => o.Kind is "campfire" or "bonfire" or "fire_pit" or "cooking_spit";

    /// <summary>Beds and seats for the people the adventure puts here, when the place would not have them anyway.</summary>
    private void FurnishForFolk(LocationSpec spec)
    {
        bool outdoors = Packs.Catalog.FindLocationKind(spec.Kind)?.Outdoors ?? false;
        foreach (var z in spec.Zones)
        {
            void Ensure(string pose, string[] kinds, string add, int most)
            {
                int wanted = Math.Min(z.Folk.Where(f => f.Doing == pose).Sum(f => f.Count), most);
                int sure = z.Props.Count(p => kinds.Contains(WorldCatalog.NormaliseKey(p)))
                    + (Packs.Catalog.FindZonePurpose(z.Kind)?.Props.Where(p => kinds.Contains(p.Kind)).Sum(p => p.Min) ?? 0);
                for (; sure < wanted; sure++) z.Props.Add(add);
            }
            Ensure("lying", Beds, outdoors ? "bedroll" : "cot", 8);
            Ensure("sitting", Seats, "bench", 4);
        }
    }

    /// <summary>Gives everybody a bed, a seat, a bench to work at or a spot to stand. Drawn from the map's own seed, never from the rules' dice.</summary>
    private void PlaceFolk(LocationMap map, BibleLocation loc, GridPos? scene = null)
    {
        if (map.Folk.Count > 0) return;
        var rng = Rng.FromSeed(map.CosmeticSeed.ToString(System.Globalization.CultureInfo.InvariantCulture), "folk");
        var taken = State.Creatures.Values.Where(c => c.LocationId == map.Id && !c.Dead).Select(c => c.Pos).ToHashSet();
        foreach (var x in map.Exits) taken.UnionWith(x.Cells);
        var used = new HashSet<string>();
        int next = 1;
        foreach (var zs in loc.Spec.Zones)
        {
            int zi = map.Zones.FindIndex(z => z.Id == zs.Id);
            if (zi < 0) continue;
            var zone = map.Zones[zi];
            var cells = new List<GridPos>();
            for (int y = 0; y < map.Height; y++)
                for (int x = 0; x < map.Width; x++)
                    if (map.Tiles[y * map.Width + x] is { Kind: TileKind.Floor } t && t.Zone == zi) cells.Add(new GridPos(x, y));
            var inZone = cells.ToHashSet();
            var things = map.Objects.Where(o => !o.Flag("hidden") && o.Cells().Any(inZone.Contains)).OrderBy(o => o.Id, StringComparer.Ordinal).ToList();
            // People are where the life of the place is: round the fire, at the well, near whoever counts here.
            var hearts = things.Where(o => Gathers.Contains(o.Kind)).Select(o => o.Pos)
                .Concat(State.Creatures.Values.Where(c => c.LocationId == map.Id && !c.Dead && !IsPartyMember(c.Id) && inZone.Contains(c.Pos)).OrderBy(c => c.Id, StringComparer.Ordinal).Select(c => c.Pos)).ToList();
            if (scene is { } here && inZone.Contains(here)) hearts = new List<GridPos> { here };
            if (hearts.Count == 0) hearts.Add(zone.Center);
            int Away(GridPos p) => hearts.Min(h => h.DistanceTo(p));
            bool Free(GridPos p) => map.IsWalkable(p) && !taken.Contains(p) && !map.ObjectsAt(p).Any();
            foreach (var group in zs.Folk)
            {
                GridPos? partner = null; int ring = 0;
                for (int n = 0; n < group.Count && map.Folk.Count < MaxFolk; n++)
                {
                    var f = new FolkFigure { Who = group.Who.Trim(), ZoneId = zone.Id, Pose = group.Doing };
                    MapObject? on = group.Doing is "lying" or "sitting"
                        ? things.OrderBy(o => Away(o.Pos)).FirstOrDefault(o => (group.Doing == "lying" ? Beds : Seats).Contains(o.Kind) && !used.Contains(o.Id) && !o.Cells().Any(taken.Contains))
                        : null;
                    if (on is not null)
                    {
                        used.Add(on.Id);
                        f.ObjectId = on.Id; f.Pos = on.Pos;
                        f.Facing = group.Doing == "sitting" ? SeatLooksAt(map, on, things, zone.Center) : zone.Center;
                    }
                    else
                    {
                        if (f.Pose is "lying" or "sitting") f.Pose = "standing";
                        var open = cells.Where(Free).ToList();
                        if (open.Count == 0) break;
                        var bench = f.Pose != "working" ? null
                            : things.Where(o => o.BlocksMove && !NotWork.IsMatch(o.Kind) && !o.Tags.Contains("trap") && !used.Contains(o.Id) && o.Cells().Any(c => Beside.Any(d => Free(c + d) && inZone.Contains(c + d)))).ToList() is { Count: > 0 } work ? rng.Pick(work.OrderBy(o => Away(o.Pos)).Take(4).ToList()) : null;
                        if (bench is not null)
                        {
                            used.Add(bench.Id);
                            var at = bench.Cells().First(c => Beside.Any(d => Free(c + d) && inZone.Contains(c + d)));
                            f.Pos = at + Beside.First(d => Free(at + d) && inZone.Contains(at + d));
                            f.Facing = at;
                        }
                        else if (partner is { } with && open.Where(p => p.DistanceTo(with) == 1).ToList() is { Count: > 0 } beside)
                        {
                            f.Pos = rng.Pick(beside); f.Facing = with;
                            if (ring++ == 0) map.Folk[^1].Facing = f.Pos;
                            else { partner = null; ring = 0; }   // three make a circle; the next begins another
                        }
                        else
                        {
                            // not in a doorway's line, not on top of the others
                            f.Pos = open.OrderByDescending(p => 1.2 * Math.Min(3, taken.Count == 0 ? 3 : taken.Min(q => q.DistanceTo(p))) - Math.Max(0, Away(p) - 2) + rng.NextDouble() * 2.5).First();
                            f.Facing = zone.Center;
                            if (f.Pose == "talking") partner = f.Pos;
                        }
                    }
                    foreach (var c in on?.Cells() ?? new[] { f.Pos }) taken.Add(c);
                    f.Id = $"folk:{next++}";
                    f.Look = Someone(group.Who, rng);
                    map.Folk.Add(f);
                }
            }
        }
    }

    private static GridPos SeatLooksAt(LocationMap map, MapObject seat, List<MapObject> things, GridPos centre)
    {
        var table = things.Where(o => o.Kind.Contains("table") || o.Kind is "bar_counter" or "desk").SelectMany(o => o.Cells()).OrderBy(c => c.DistanceTo(seat.Pos)).Cast<GridPos?>().FirstOrDefault();
        if (table is { } t && t.DistanceTo(seat.Pos) <= 2) return t;
        foreach (var d in Beside)
            if (map.TileOrVoid(seat.Pos + d).Kind is TileKind.Wall or TileKind.Void) return new GridPos(seat.Pos.X - d.X * 3, seat.Pos.Y - d.Y * 3);
        return centre;
    }

    /// <summary>What this one looks like at a glance, so the picture and the DM's words agree.</summary>
    private static string Someone(string who, Rng rng)
    {
        bool women = Regex.IsMatch(who, @"\b(women|widows|nuns|sisters|midwives|washerwomen|mothers|girls|girl|woman|widow|mother|grandmothers)\b", RegexOptions.IgnoreCase);
        bool men = Regex.IsMatch(who, @"\b(men|monks|brothers|fathers|boys|boy|widowers|bargemen|grandfathers|man)\b", RegexOptions.IgnoreCase);
        bool woman = women || (!men && rng.Next(2) == 0);
        if (Regex.IsMatch(who, @"\b(children|child|boys|boy|girls|girl|orphans|orphan|pupils|pupil)\b", RegexOptions.IgnoreCase)) return woman ? "a girl" : "a boy";
        return rng.Next(10) switch { < 3 => woman ? "an old woman" : "an old man", < 5 => woman ? "a young woman" : "a young man", _ => woman ? "a woman" : "a man" };
    }

    /// <summary>
    /// The nameless people of the current place as they are now: in a fight only those in bed are left, at night the
    /// streets are empty, and whoever stands makes way for the party.
    /// </summary>
    public IReadOnlyList<FolkFigure> FolkHere(bool seenOnly = true)
    {
        var map = State.Map;
        if (map.Folk.Count == 0) return Array.Empty<FolkFigure>();
        bool fight = Ctx.Encounter is { Over: false }, night = map.Ambience.Outdoors && map.Ambience.TimeOfDay == "night";
        var seen = seenOnly ? VisibleCells() : null;
        var bodies = State.Creatures.Values.Where(c => c.LocationId == map.Id && !c.Dead).Select(c => c.Pos).ToHashSet();
        var here = new List<FolkFigure>();
        foreach (var f in map.Folk)
        {
            if ((fight || night) && f.Pose != "lying") continue;
            var now = f;
            if (f.ObjectId is null && bodies.Contains(f.Pos))
            {
                if (FreeCellNear(map, f.Pos, 3, p => !map.Folk.Any(o => o.Pos == p)) is not { } aside) continue;
                now = f.At(aside);
            }
            if (seen is not null && !seen.Contains(now.Pos) && !(f.ObjectId is { } bed && map.FindObject(bed) is { } o && o.Cells().Any(seen.Contains))) continue;
            here.Add(now);
        }
        return here;
    }

    /// <summary>For the DM's prompt: who fills the place, seen or not, with the ids that make one of them somebody.</summary>
    public string FolkNotes()
    {
        var all = FolkHere(seenOnly: false);
        if (all.Count == 0) return "";
        var seen = FolkHere().Select(f => f.Id).ToHashSet();
        var sb = new StringBuilder("Nameless people really here (the player sees these figures; there are no others). To make one of them speak, act or matter, spawn_creature with from_id = their id:\n");
        foreach (var g in all.GroupBy(f => (f.Who, f.ZoneId, f.Pose, Seen: seen.Contains(f.Id))))
        {
            var zone = State.Map.Zones.FirstOrDefault(z => z.Id == g.Key.ZoneId);
            sb.Append($"- {g.Key.Who}, {g.Key.Pose}, in {(zone is null || zone.Name.Length == 0 ? "this place" : zone.Name)}{(g.Key.Seen ? "" : " (out of the party's sight)")}: ");
            sb.AppendJoin("; ", g.OrderBy(f => f.Pos.DistanceTo(State.Leader.Pos)).Select(f => $"{f.Id} {f.Look}, {State.Leader.Pos.DistanceFeet(f.Pos)} ft")).Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>The figure an arrival really is: named by id, or the nearest one in view its role or description fits.</summary>
    public FolkFigure? FolkMeant(string? fromId, string? where, params string?[] words)
    {
        if (fromId is not null && fromId.StartsWith("folk:", StringComparison.Ordinal)) return FolkHere(seenOnly: false).FirstOrDefault(f => f.Id == fromId);
        if (!string.IsNullOrEmpty(where) && !where.StartsWith("near:", StringComparison.Ordinal)) return null;   // arrives from elsewhere
        string said = " " + string.Join(' ', words.Where(w => w is not null)).ToLowerInvariant().Replace('_', ' ').Replace('-', ' ').Replace(':', ' ') + " ";
        return FolkHere().Where(f => Stems(f.Who).Any(s => said.Contains(" " + s, StringComparison.Ordinal))).OrderBy(f => f.Pos.DistanceTo(State.Leader.Pos)).FirstOrDefault();
    }

    /// <summary>"caravan patients" → "patient": the last word says what they are.</summary>
    private static IEnumerable<string> Stems(string who)
    {
        string head = Regex.Split(who.ToLowerInvariant(), @"\s+(?:of|from|in|at|on|with|who|de|del|con|en)\s+")[0].Replace('-', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? "";
        if (head is "people" or "folk" or "men" or "women" or "gente") yield break;
        if (head.EndsWith("men", StringComparison.Ordinal)) head = head[..^3];
        else if (head.EndsWith('s') && !head.EndsWith("ss", StringComparison.Ordinal)) head = head[..^1];
        if (head.Length >= 4) yield return head;
    }

    /// <summary>"caravan patients" → "caravan patient", "village women" → "village woman".</summary>
    public static string OneOf(string who)
    {
        var cut = Regex.Match(who, @"^(?<head>.*?)(?<rest>\s+(?:of|from|in|at|on|with|who|de|del|con|en)\s.*)?$");
        string head = cut.Groups["head"].Value;
        head = head.EndsWith("men", StringComparison.OrdinalIgnoreCase) ? head[..^3] + "man"
            : head.EndsWith("children", StringComparison.OrdinalIgnoreCase) ? head[..^3]
            : head.EndsWith("ives", StringComparison.OrdinalIgnoreCase) ? head[..^3] + "fe"
            : head.EndsWith("ies", StringComparison.OrdinalIgnoreCase) ? head[..^3] + "y"
            : head.EndsWith('s') && !head.EndsWith("ss", StringComparison.Ordinal) ? head[..^1] : head;
        return head + cut.Groups["rest"].Value;
    }

    /// <summary>The figure is now this creature: same spot, same pose, same face.</summary>
    internal void BecomeSomebody(FolkFigure figure, Creature c)
    {
        State.Map.Folk.RemoveAll(f => f.Id == figure.Id);
        c.Pos = figure.Pos;
        c.Appearance["pose"] = figure.Pose;
        c.Appearance["pose_at"] = $"{figure.Pos.X},{figure.Pos.Y}";
        if (figure.ObjectId is { } on) c.Appearance["pose_on"] = on;
        c.Appearance["pose_facing"] = $"{figure.Facing.X},{figure.Facing.Y}";
        c.Appearance["face"] = figure.Id;
        c.Appearance["as"] = figure.Who;
        c.Appearance["traits"] = TraitsOf(figure);   // what was seen stays: an old man does not grow young by being given a name
    }

    private FolkView PublicFolk(FolkFigure f) => new()
    {
        Id = f.Id, Who = f.Who, Look = f.Look, Pos = f.Pos, Pose = f.Pose, ObjectId = f.ObjectId, Facing = f.Facing,
        Traits = TraitsOf(f),
    };

    private static string TraitsOf(FolkFigure f) =>
        string.Join(",", PersonTraits.Of(f.Look.Contains("woman", StringComparison.Ordinal) || f.Look.Contains("girl", StringComparison.Ordinal) ? "female" : "male", f.Who, f.Look));
}
