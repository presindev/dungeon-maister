using Dm.Core.Common;

namespace Dm.Core.Rules.Effects;

/// <summary>
/// Areas of effect resolved on the 5-foot grid. Distances inside an area are Euclidean between cell centres with a
/// half-cell tolerance, so a 5-foot radius covers the 8 neighbours and a 20-foot radius is a rounded 9×9 blob.
/// Cells without line of sight from the origin are excluded (total cover blocks areas).
/// </summary>
public static class Areas
{
    /// <summary>
    /// The cells covered. <paramref name="origin"/> is the source's cell for "self" areas or the chosen point;
    /// <paramref name="toward"/> gives the direction for cones, lines and self-originating cubes (ignored otherwise).
    /// </summary>
    public static List<GridPos> Cells(RulesContext ctx, AreaSpec area, GridPos origin, GridPos? toward)
    {
        var cells = new List<GridPos>();
        double size = area.SizeFt / (double)GridPos.FeetPerCell;
        int reach = (int)Math.Ceiling(size) + 1;
        bool fromSelf = area.Origin == "self";
        double dx = 0, dy = 0;
        if (toward is { } t && t != origin)
        {
            double len = Math.Sqrt(Math.Pow(t.X - origin.X, 2) + Math.Pow(t.Y - origin.Y, 2));
            dx = (t.X - origin.X) / len;
            dy = (t.Y - origin.Y) / len;
        }
        else if (area.Shape is AreaShape.Cone or AreaShape.Line || (area.Shape == AreaShape.Cube && fromSelf))
        {
            dx = 1; // default: east
        }

        for (int y = origin.Y - reach; y <= origin.Y + reach; y++)
            for (int x = origin.X - reach; x <= origin.X + reach; x++)
            {
                var p = new GridPos(x, y);
                if (!ctx.Map.InBounds(p)) continue;
                double vx = x - origin.X, vy = y - origin.Y;
                double dist = Math.Sqrt(vx * vx + vy * vy);
                bool inside;
                switch (area.Shape)
                {
                    case AreaShape.Sphere:
                        inside = dist <= size + 0.5;
                        if (fromSelf && p == origin) inside = false;
                        break;
                    case AreaShape.Emanation:
                        inside = p != origin && dist <= size + 0.5;
                        break;
                    case AreaShape.Cone:
                    {
                        // A cone's width at a point equals its distance from the origin: half-angle = atan(1/2).
                        double along = vx * dx + vy * dy;
                        double across = Math.Abs(vx * -dy + vy * dx);
                        inside = p != origin && along > 0 && dist <= size + 0.5 && across <= along / 2 + 0.5;
                        break;
                    }
                    case AreaShape.Line:
                    {
                        double along = vx * dx + vy * dy;
                        double across = Math.Abs(vx * -dy + vy * dx);
                        double halfWidth = Math.Max(1, area.WidthFt / (double)GridPos.FeetPerCell) / 2.0;
                        inside = p != origin && along > 0 && along <= size + 0.5 && across <= halfWidth;
                        break;
                    }
                    case AreaShape.Cube:
                    {
                        int side = Math.Max(1, (int)Math.Round(size));
                        if (fromSelf)
                        {
                            // The cube sits against the caster's space in the chosen direction (snapped to 8 directions).
                            int sx = Math.Abs(dx) < 0.38 ? 0 : Math.Sign(dx), sy = Math.Abs(dy) < 0.38 ? 0 : Math.Sign(dy);
                            int minX = sx > 0 ? origin.X + 1 : sx < 0 ? origin.X - side : origin.X - side / 2;
                            int minY = sy > 0 ? origin.Y + 1 : sy < 0 ? origin.Y - side : origin.Y - side / 2;
                            inside = x >= minX && x < minX + side && y >= minY && y < minY + side;
                        }
                        else
                        {
                            int minX = origin.X - side / 2, minY = origin.Y - side / 2;
                            inside = x >= minX && x < minX + side && y >= minY && y < minY + side;
                        }
                        break;
                    }
                    default:
                        inside = false;
                        break;
                }
                if (!inside) continue;
                if (ctx.Map.TileOrVoid(p).BlocksSight) continue;
                if (p != origin && !ctx.Field.HasLineOfSight(origin, p)) continue;
                cells.Add(p);
            }
        return cells;
    }

    /// <summary>Living creatures standing in the area, in stable id order.</summary>
    public static List<Creature> CreaturesIn(RulesContext ctx, IReadOnlyCollection<GridPos> cells)
    {
        var set = cells as HashSet<GridPos> ?? new HashSet<GridPos>(cells);
        return ctx.Present().Where(c => !c.Dead && set.Contains(c.Pos) && !(ctx.Encounter?.Find(c.Id)?.Fled ?? false)).ToList();
    }
}
