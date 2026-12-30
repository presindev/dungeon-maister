using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.World;

namespace Dm.Core.Rules.Ai;

/// <summary>Grid pathfinding for the tactical AI (uniform-cost search over the combat movement rules; deterministic tie-breaking).</summary>
public static class Pathfinder
{
    public sealed class Field
    {
        public GridPos Start;
        public readonly Dictionary<GridPos, int> Cost = new();
        public readonly Dictionary<GridPos, GridPos> Prev = new();

        /// <summary>The path from the start (exclusive) to <paramref name="dest"/> (inclusive), or null if unreachable.</summary>
        public List<GridPos>? PathTo(GridPos dest)
        {
            if (!Cost.ContainsKey(dest)) return null;
            var path = new List<GridPos>();
            for (var p = dest; p != Start; p = Prev[p]) path.Add(p);
            path.Reverse();
            return path;
        }
    }

    /// <summary>Movement cost in feet from the mover's position to every cell reachable within <paramref name="budgetFt"/>.</summary>
    public static Field Flood(RulesContext ctx, Creature mover, int budgetFt, bool crawl = false)
    {
        var f = new Field { Start = mover.Pos };
        f.Cost[mover.Pos] = 0;
        // Nobody in their right mind runs through a fire: it costs more than any way round (as in the world's own paths).
        var fires = ctx.Map.Objects.Where(o => MapObject.IsOpenFire(o.Kind)).SelectMany(o => o.Cells()).ToHashSet();
        var open = new PriorityQueue<GridPos, (int, int, int)>();
        open.Enqueue(mover.Pos, (0, mover.Pos.Y, mover.Pos.X));
        while (open.TryDequeue(out var cur, out var pri))
        {
            if (pri.Item1 > f.Cost[cur]) continue;
            foreach (var d in GridPos.Neighbours8)
            {
                var n = new GridPos(cur.X + d.X, cur.Y + d.Y);
                if (!ctx.Map.InBounds(n) || !CombatEngine.CanEnter(ctx, mover, n)) continue;
                int cost = f.Cost[cur] + CombatEngine.StepCost(ctx, mover, n, crawl) + (fires.Contains(n) ? Dm.Core.World.Spatial.MapGrid.FireCostFeet : 0);
                if (cost > budgetFt) continue;
                if (f.Cost.TryGetValue(n, out int old) && old <= cost) continue;
                f.Cost[n] = cost;
                f.Prev[n] = cur;
                open.Enqueue(n, (cost, n.Y, n.X));
            }
        }
        return f;
    }

    /// <summary>
    /// The best path this turn towards any cell satisfying <paramref name="goal"/>: the full route is planned without a
    /// budget, then cut to what <paramref name="budgetFt"/> allows, ending on a free cell. Empty if already there or stuck.
    /// </summary>
    public static List<GridPos> Toward(RulesContext ctx, Creature mover, Func<GridPos, bool> goal, int budgetFt, bool crawl = false)
    {
        if (goal(mover.Pos)) return new List<GridPos>();
        var far = Flood(ctx, mover, 100000, crawl);
        GridPos? best = null;
        foreach (var (cell, cost) in far.Cost)
        {
            if (!goal(cell) || ctx.CreatureAt(cell, mover.Id) is not null) continue;
            if (best is null || cost < far.Cost[best.Value] || (cost == far.Cost[best.Value] && (cell.Y, cell.X).CompareTo((best.Value.Y, best.Value.X)) < 0)) best = cell;
        }
        if (best is null) return new List<GridPos>();
        var path = far.PathTo(best.Value)!;
        // Cut to budget, then back off until the last cell is free to stand in.
        int n = path.Count;
        while (n > 0 && far.Cost[path[n - 1]] > budgetFt) n--;
        while (n > 0 && ctx.CreatureAt(path[n - 1], mover.Id) is not null) n--;
        return path.Take(n).ToList();
    }
}
