using Dm.Core.Common;
using Dm.Core.Rules.Effects;
using Dm.Core.World;

namespace Dm.Core.Rules;

/// <summary>
/// What the rules need to know about the terrain between two cells. The World module's real implementation is
/// adapted to this by the host; <see cref="GridBattlefield"/> is a simple default.
/// </summary>
public interface IBattlefield
{
    /// <summary>True when nothing that blocks sight lies strictly between the two cells.</summary>
    bool HasLineOfSight(GridPos a, GridPos b);
    /// <summary>Cover that terrain and objects give a creature at <paramref name="b"/> against an effect originating at <paramref name="a"/>. Creatures in the way are added by the engine.</summary>
    CoverLevel CoverBetween(GridPos a, GridPos b);
    /// <summary>"bright", "dim" or "dark" from ambient light and map light sources (creature-carried lights are added by the engine).</summary>
    string LightAt(GridPos p);
}

/// <summary>Default battlefield over a <see cref="LocationMap"/>: Bresenham line of sight, cover from map objects on the line, light from ambience and lit objects.</summary>
public sealed class GridBattlefield : IBattlefield
{
    private readonly LocationMap _map;
    public GridBattlefield(LocationMap map) { _map = map; }

    /// <summary>Cells strictly between a and b on a Bresenham line.</summary>
    public static IEnumerable<GridPos> Between(GridPos a, GridPos b)
    {
        int dx = Math.Abs(b.X - a.X), dy = Math.Abs(b.Y - a.Y);
        int sx = a.X < b.X ? 1 : -1, sy = a.Y < b.Y ? 1 : -1;
        int err = dx - dy, x = a.X, y = a.Y;
        while (true)
        {
            if (x == b.X && y == b.Y) yield break;
            int e2 = 2 * err;
            if (e2 > -dy) { err -= dy; x += sx; }
            if (e2 < dx) { err += dx; y += sy; }
            if (x == b.X && y == b.Y) yield break;
            yield return new GridPos(x, y);
        }
    }

    public bool HasLineOfSight(GridPos a, GridPos b)
    {
        foreach (var p in Between(a, b))
            if (_map.BlocksSight(p)) return false;
        return true;
    }

    public CoverLevel CoverBetween(GridPos a, GridPos b)
    {
        var best = CoverLevel.None;
        foreach (var p in Between(a, b))
        {
            if (_map.BlocksSight(p)) return CoverLevel.Total;
            foreach (var o in _map.ObjectsAt(p))
                if (o.Cover > best && !o.Flag("broken")) best = o.Cover;
        }
        return best;
    }

    public string LightAt(GridPos p)
    {
        int level = _map.Ambience.BaseLight switch { "bright" => 2, "dim" => 1, _ => 0 };
        if (level == 2) return "bright";
        foreach (var o in _map.Objects)
        {
            if (o.LightRadius <= 0) continue;
            if (o.State.TryGetValue("lit", out var lit) && lit == "false") continue;
            int feet = o.Pos.DistanceFeet(p);
            if (feet > o.LightRadius * 2 || !HasLineOfSight(o.Pos, p)) continue;
            level = Math.Max(level, feet <= o.LightRadius ? 2 : 1);
            if (level == 2) break;
        }
        return level switch { 2 => "bright", 1 => "dim", _ => "dark" };
    }
}

/// <summary>Vision, light and cover queries that combine the battlefield with creature state.</summary>
public static class Sight
{
    /// <summary>Light level at a cell including lights carried by creatures (Light spell, torches).</summary>
    public static string LightAt(RulesContext ctx, GridPos p)
    {
        string basis = ctx.Field.LightAt(p);
        if (basis == "bright") return basis;
        int level = basis == "dim" ? 1 : 0;
        foreach (var c in ctx.Present())
        {
            foreach (var e in c.Effects)
            {
                if (e.Bright <= 0 && e.Dim <= 0) continue;
                int feet = c.Pos.DistanceFeet(p);
                if (feet > e.Bright + e.Dim || !ctx.Field.HasLineOfSight(c.Pos, p)) continue;
                level = Math.Max(level, feet <= e.Bright ? 2 : 1);
            }
            if (level == 2) return "bright";
        }
        return level switch { 2 => "bright", 1 => "dim", _ => "dark" };
    }

    /// <summary>
    /// Can <paramref name="observer"/> see <paramref name="subject"/>? Needs line of sight, the observer not Blinded,
    /// the subject not Invisible/hidden, and light at the subject (or Darkvision/Blindsight reaching it).
    /// </summary>
    public static bool CanSee(RulesContext ctx, Creature observer, Creature subject) => WhyCannotSee(ctx, observer, subject) is null;

    /// <summary>Null when the observer sees the subject; otherwise the reason.</summary>
    public static string? WhyCannotSee(RulesContext ctx, Creature observer, Creature subject)
    {
        if (observer.Id == subject.Id) return null;
        int feet = observer.Pos.DistanceFeet(subject.Pos);
        if (observer.Senses.TryGetValue("blindsight", out int bs) && feet <= bs) return null;
        if (observer.Senses.TryGetValue("truesight", out int ts) && feet <= ts && ctx.Field.HasLineOfSight(observer.Pos, subject.Pos)) return null;
        if (Stats.HasFlag(ctx.Rules, observer, r => r.CannotSee)) return $"{observer.Name} cannot see";
        if (Stats.HasFlag(ctx.Rules, subject, r => r.Unseen)) return $"{subject.Name} is unseen";
        if (!ctx.Field.HasLineOfSight(observer.Pos, subject.Pos)) return "no line of sight";
        if (LightAt(ctx, subject.Pos) == "dark" && Stats.Darkvision(ctx.Rules, observer) < feet) return $"{subject.Name} is in darkness";
        return null;
    }

    /// <summary>Cover of <paramref name="target"/> against an attack/effect from <paramref name="origin"/>: terrain and objects, plus half cover from any creature in the line.</summary>
    public static CoverLevel Cover(RulesContext ctx, GridPos origin, Creature target, string? ignoreId = null)
    {
        var cover = ctx.Field.CoverBetween(origin, target.Pos);
        if (cover >= CoverLevel.Half) return cover;
        foreach (var p in GridBattlefield.Between(origin, target.Pos))
        {
            var c = ctx.CreatureAt(p, ignoreId);
            if (c is not null && c.Id != target.Id) return CoverLevel.Half;
        }
        return cover;
    }

    public static int CoverBonus(CoverLevel cover) => cover switch { CoverLevel.Half => 2, CoverLevel.ThreeQuarters => 5, _ => 0 };
}
