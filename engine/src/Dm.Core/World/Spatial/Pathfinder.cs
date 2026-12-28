using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>Tuning for a path search. All members are optional.</summary>
public sealed class PathOptions
{
    /// <summary>
    /// Creature occupancy. A cell for which this returns true cannot be entered or passed through
    /// (simplification of the SRD, which lets you move through allies). The start cell is never tested.
    /// Occupied cells do <b>not</b> block diagonal steps past them; only terrain and objects do.
    /// </summary>
    public Func<GridPos, bool>? Occupied { get; set; }

    /// <summary>Movement budget in feet; cells costing more are not explored and such a path is "not found".</summary>
    public int? MaxCostFeet { get; set; }

    /// <summary>Treat closed, unlocked doors as passable (long-range planning: the mover will open them on the way).</summary>
    public bool ThroughClosedDoors { get; set; }

    /// <summary>Treat locked doors as passable too (for "what would the route be if this were open").</summary>
    public bool ThroughLockedDoors { get; set; }

    /// <summary>If false, deep water is impassable (non-swimmers). Default true.</summary>
    public bool AllowDeepWater { get; set; } = true;
}

/// <summary>
/// The outcome of a path search.
/// <para><see cref="Cells"/> lists the cells to step into in order: it <b>excludes the start cell</b> and ends with
/// the destination. A search whose start already satisfies the goal is <see cref="Found"/> with no cells and cost 0.</para>
/// </summary>
public sealed class PathResult
{
    /// <summary>The shared "no path" result.</summary>
    public static readonly PathResult NotFound = new(false, Array.Empty<GridPos>(), Array.Empty<int>());

    public bool Found { get; }
    /// <summary>Steps after the start cell, ending at the destination. Empty when not found or already there.</summary>
    public IReadOnlyList<GridPos> Cells { get; }
    /// <summary>Running movement cost in feet after each step; same length as <see cref="Cells"/>.</summary>
    public IReadOnlyList<int> CumulativeCostFeet { get; }
    /// <summary>Total cost in feet (5 per step, 10 into difficult terrain). 0 when not found.</summary>
    public int CostFeet => CumulativeCostFeet.Count == 0 ? 0 : CumulativeCostFeet[^1];

    internal PathResult(bool found, IReadOnlyList<GridPos> cells, IReadOnlyList<int> cumulative)
    {
        Found = found;
        Cells = cells;
        CumulativeCostFeet = cumulative;
    }

    /// <summary>
    /// The longest prefix of this path affordable with <paramref name="budgetFeet"/> (for "move as far as I can
    /// toward it this turn"). Keeps <see cref="Found"/>; the prefix may be empty.
    /// </summary>
    public PathResult TrimToBudget(int budgetFeet)
    {
        int keep = 0;
        while (keep < Cells.Count && CumulativeCostFeet[keep] <= budgetFeet) keep++;
        if (keep == Cells.Count) return this;
        return new PathResult(Found, Cells.Take(keep).ToArray(), CumulativeCostFeet.Take(keep).ToArray());
    }
}

/// <summary>
/// Grid movement on the 8-neighbour grid under the SRD 5.2.1 default convention: every step, orthogonal or
/// diagonal, costs 5 ft; entering difficult terrain (difficult flag, shallow or deep water) costs 10 ft.
/// <para><b>No corner cutting:</b> a diagonal step is legal only if both orthogonally adjacent cells are free of
/// terrain/object obstruction as the map stands now (walls, chasms, void, blocking objects and closed doors
/// obstruct even when <see cref="PathOptions.ThroughClosedDoors"/> is set; creatures and deep water never do).</para>
/// <para>All searches are deterministic: neighbours are expanded in <see cref="GridPos.Neighbours8"/> order and
/// equal-priority nodes are taken in (lower remaining distance, earlier discovery) order.</para>
/// </summary>
public static class Pathfinder
{
    private const int Step = GridPos.FeetPerCell;
    private static readonly PathOptions DefaultOptions = new();

    /// <summary>
    /// Cheapest path from <paramref name="from"/> to <paramref name="to"/> (A*). The start cell itself is not
    /// validated (the mover is already there); the destination must be passable and unoccupied.
    /// See <see cref="PathResult"/> for the cell-list convention (start excluded, destination included).
    /// </summary>
    public static PathResult FindPath(LocationMap map, GridPos from, GridPos to, PathOptions? options = null) =>
        FindPath(MapGrid.Build(map), from, to, options);

    /// <inheritdoc cref="FindPath(LocationMap, GridPos, GridPos, PathOptions?)"/>
    public static PathResult FindPath(MapGrid grid, GridPos from, GridPos to, PathOptions? options = null)
    {
        options ??= DefaultOptions;
        if (!grid.InBounds(from) || !grid.InBounds(to)) return PathResult.NotFound;
        if (from != to && !CanEnter(grid, to, options)) return PathResult.NotFound;
        return Search(grid, from, p => p == to, p => p.DistanceTo(to) * Step, options);
    }

    /// <summary>
    /// Cheapest path to any enterable cell adjacent (8-way) to <paramref name="target"/>; the target cell itself
    /// may be a wall, an object or an occupied cell and is never entered. If <paramref name="from"/> is already
    /// adjacent the result is found with no steps.
    /// </summary>
    public static PathResult FindPathAdjacent(LocationMap map, GridPos from, GridPos target, PathOptions? options = null) =>
        FindPathWithin(MapGrid.Build(map), from, target, Step, options);

    /// <inheritdoc cref="FindPathAdjacent(LocationMap, GridPos, GridPos, PathOptions?)"/>
    public static PathResult FindPathAdjacent(MapGrid grid, GridPos from, GridPos target, PathOptions? options = null) =>
        FindPathWithin(grid, from, target, Step, options);

    /// <summary>
    /// Cheapest path to any enterable cell within <paramref name="rangeFeet"/> (grid distance) of
    /// <paramref name="target"/>, other than the target cell itself: reach weapons (10 ft), ranged attacks, spells.
    /// With <paramref name="requireLineOfSight"/> the end cell must also see the target
    /// (<see cref="Sight.HasLineOfSight(MapGrid, GridPos, GridPos)"/>).
    /// </summary>
    public static PathResult FindPathWithin(LocationMap map, GridPos from, GridPos target, int rangeFeet,
        PathOptions? options = null, bool requireLineOfSight = false) =>
        FindPathWithin(MapGrid.Build(map), from, target, rangeFeet, options, requireLineOfSight);

    /// <inheritdoc cref="FindPathWithin(LocationMap, GridPos, GridPos, int, PathOptions?, bool)"/>
    public static PathResult FindPathWithin(MapGrid grid, GridPos from, GridPos target, int rangeFeet,
        PathOptions? options = null, bool requireLineOfSight = false)
    {
        options ??= DefaultOptions;
        if (!grid.InBounds(from)) return PathResult.NotFound;
        int rangeCells = Math.Max(0, rangeFeet) / Step;
        return Search(grid, from,
            p => p != target && p.DistanceTo(target) <= rangeCells && (!requireLineOfSight || Sight.HasLineOfSight(grid, p, target)),
            p => Math.Max(0, p.DistanceTo(target) - rangeCells) * Step,
            options);
    }

    /// <summary>
    /// Every cell reachable from <paramref name="from"/> within <paramref name="budgetFeet"/>, with its cheapest
    /// cost in feet (Dijkstra flood for the movement-range overlay). The start cell is included with cost 0.
    /// Occupied cells are neither entered nor passed through. The dictionary is filled in row-major order
    /// (Y, then X), but callers needing an order should sort explicitly.
    /// </summary>
    public static IReadOnlyDictionary<GridPos, int> ReachableCells(LocationMap map, GridPos from, int budgetFeet, Func<GridPos, bool>? occupied = null) =>
        ReachableCells(MapGrid.Build(map), from, budgetFeet, new PathOptions { Occupied = occupied });

    /// <summary>
    /// As <see cref="ReachableCells(LocationMap, GridPos, int, Func{GridPos, bool}?)"/> with full options
    /// (doors, deep water). <see cref="PathOptions.MaxCostFeet"/> further limits the budget if lower.
    /// </summary>
    public static IReadOnlyDictionary<GridPos, int> ReachableCells(MapGrid grid, GridPos from, int budgetFeet, PathOptions? options = null)
    {
        options ??= DefaultOptions;
        var result = new Dictionary<GridPos, int>();
        if (!grid.InBounds(from) || budgetFeet < 0) return result;
        int budget = Math.Min(budgetFeet, options.MaxCostFeet ?? int.MaxValue);
        if (budget < 0) return result;

        int n = grid.Width * grid.Height;
        var cost = new int[n];
        Array.Fill(cost, int.MaxValue);
        var closed = new bool[n];
        var open = new PriorityQueue<int, (int Cost, long Seq)>();
        long seq = 0;
        int start = grid.Index(from);
        cost[start] = 0;
        open.Enqueue(start, (0, seq++));
        while (open.TryDequeue(out int idx, out _))
        {
            if (closed[idx]) continue;
            closed[idx] = true;
            var pos = grid.PosOf(idx);
            foreach (var d in GridPos.Neighbours8)
            {
                var next = pos + d;
                if (!CanStep(grid, pos, d, options)) continue;
                int ni = grid.Index(next);
                if (closed[ni]) continue;
                int ng = cost[idx] + grid.EnterCostFeet(next);
                if (ng > budget || ng >= cost[ni]) continue;
                cost[ni] = ng;
                open.Enqueue(ni, (ng, seq++));
            }
        }
        for (int i = 0; i < n; i++)
            if (closed[i]) result.Add(grid.PosOf(i), cost[i]);
        return result;
    }

    /// <summary>Whether a mover may stand in the cell: passable terrain/objects under the options and not occupied.</summary>
    public static bool CanEnter(MapGrid grid, GridPos p, PathOptions? options = null)
    {
        options ??= DefaultOptions;
        return grid.IsPassable(p, options.ThroughClosedDoors, options.ThroughLockedDoors, options.AllowDeepWater)
            && !(options.Occupied?.Invoke(p) ?? false);
    }

    /// <summary>
    /// Whether the single step from <paramref name="pos"/> by <paramref name="delta"/> (one of the 8 neighbours)
    /// is legal: the destination is enterable and, for a diagonal, neither flanking cell obstructs.
    /// </summary>
    public static bool CanStep(MapGrid grid, GridPos pos, GridPos delta, PathOptions? options = null)
    {
        if (!CanEnter(grid, pos + delta, options)) return false;
        if (delta.X == 0 || delta.Y == 0) return true;
        return grid.IsPassable(new GridPos(pos.X + delta.X, pos.Y)) && grid.IsPassable(new GridPos(pos.X, pos.Y + delta.Y));
    }

    private static PathResult Search(MapGrid grid, GridPos from, Func<GridPos, bool> isGoal, Func<GridPos, int> heuristic, PathOptions options)
    {
        if (isGoal(from)) return new PathResult(true, Array.Empty<GridPos>(), Array.Empty<int>());
        int budget = options.MaxCostFeet ?? int.MaxValue;
        int n = grid.Width * grid.Height;
        var cost = new int[n];
        Array.Fill(cost, int.MaxValue);
        var parent = new int[n];
        var closed = new bool[n];
        // Priority: lowest f = g + h, then lowest h (closest to the goal), then earliest discovery.
        // The heuristic (5 ft per remaining Chebyshev cell) is consistent, so a closed cell is final.
        var open = new PriorityQueue<int, (int F, int H, long Seq)>();
        long seq = 0;
        int start = grid.Index(from);
        cost[start] = 0;
        parent[start] = -1;
        int h0 = heuristic(from);
        open.Enqueue(start, (h0, h0, seq++));
        while (open.TryDequeue(out int idx, out _))
        {
            if (closed[idx]) continue;
            closed[idx] = true;
            var pos = grid.PosOf(idx);
            if (idx != start && isGoal(pos)) return Reconstruct(grid, parent, cost, idx);
            foreach (var d in GridPos.Neighbours8)
            {
                var next = pos + d;
                if (!CanStep(grid, pos, d, options)) continue;
                int ni = grid.Index(next);
                if (closed[ni]) continue;
                int ng = cost[idx] + grid.EnterCostFeet(next);
                if (ng > budget || ng >= cost[ni]) continue;
                cost[ni] = ng;
                parent[ni] = idx;
                int h = heuristic(next);
                open.Enqueue(ni, (ng + h, h, seq++));
            }
        }
        return PathResult.NotFound;
    }

    private static PathResult Reconstruct(MapGrid grid, int[] parent, int[] cost, int goal)
    {
        var cells = new List<GridPos>();
        var costs = new List<int>();
        for (int i = goal; parent[i] >= 0; i = parent[i])
        {
            cells.Add(grid.PosOf(i));
            costs.Add(cost[i]);
        }
        cells.Reverse();
        costs.Reverse();
        return new PathResult(true, cells, costs);
    }
}
