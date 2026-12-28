using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// The guaranteed layout used when every regular attempt failed: a plain grid of square rooms joined by
/// doorways, one room per requested zone, exits opening straight through the outer wall. It ignores map size
/// and features but always satisfies the zone, occupant and reachability guarantees.
/// </summary>
internal static class FallbackLayout
{
    public static void Build(GenContext ctx)
    {
        var requests = ctx.Requests;
        int n = Math.Max(1, requests.Count);
        int maxOccupants = 0;
        foreach (var r in requests) maxOccupants = Math.Max(maxOccupants, r.Occupants.Count);
        int side = Math.Max(5, (int)Math.Ceiling(Math.Sqrt(maxOccupants * 2 + 12)));
        int exitsPerSide = 1;
        foreach (string s in new[] { "n", "e", "s", "w" }) exitsPerSide = Math.Max(exitsPerSide, ctx.Spec.Exits.Count(e => e.Side == s));
        int cols = (int)Math.Ceiling(Math.Sqrt(n));
        while (cols * (side / 3) < exitsPerSide) cols++;
        int rows = (int)Math.Ceiling(n / (double)cols);
        while (rows * (side / 3) < exitsPerSide) rows++;
        int pitch = side + 1;
        bool outdoors = ctx.Outdoors;
        Surface wall = outdoors ? Surface.Leaves : Surface.Stone;
        ctx.CreateMap(cols * pitch + 1, rows * pitch + 1, TileKind.Wall, wall);
        var firstExit = ctx.Spec.Exits.Count > 0 ? ctx.Spec.Exits[0] : null;
        ctx.ArrivalSide = firstExit != null && firstExit.Side != "" ? firstExit.Side : "s";

        // Every grid slot becomes floor (spare slots are plain connecting rooms), requested zones fill slots in order.
        Rect Slot(int k) => new(1 + (k % cols) * pitch, 1 + (k / cols) * pitch, side, side);
        for (int k = 0; k < cols * rows; k++)
        {
            Surface floor = k < requests.Count ? (outdoors && requests[k].Purpose.Setting != "indoor" ? requests[k].Purpose.Floor : requests[k].Purpose.Floor) : ctx.Kind.Floor;
            foreach (var c in Slot(k).Cells()) ctx.SetFloor(c, floor);
        }
        for (int k = 0; k < requests.Count; k++)
            ctx.AddZone(requests[k], Slot(k).Cells(), enclosed: true);
        // Doorways between neighbours.
        for (int k = 0; k < cols * rows; k++)
        {
            var r = Slot(k);
            if (k % cols < cols - 1)
            {
                var c = new GridPos(r.Right, r.Y + side / 2);
                ctx.SetFloor(c, ctx.Kind.Floor);
                ctx.DoorCell[ctx.I(c)] = true;
                ctx.MarkKeepAround(c);
            }
            if (k / cols < rows - 1)
            {
                var c = new GridPos(r.X + side / 2, r.Bottom);
                ctx.SetFloor(c, ctx.Kind.Floor);
                ctx.DoorCell[ctx.I(c)] = true;
                ctx.MarkKeepAround(c);
            }
        }
        // Exits.
        var used = new Dictionary<string, int>();
        foreach (var ex in ctx.Spec.Exits)
        {
            if (ex.Side == "")
            {
                var zone = ctx.FindZone(ex.ZoneId) ?? ctx.Zones[Math.Min(ctx.Zones.Count - 1, ctx.Map.Exits.Count)];
                ExitTools.AddInteriorExit(ctx, ex, zone);
                continue;
            }
            used.TryGetValue(ex.Side, out int count);
            used[ex.Side] = count + 1;
            bool horizontal = ex.Side is "n" or "s";
            int slots = horizontal ? cols : rows;
            int slot = count % slots, lane = count / slots;
            int along = 1 + slot * pitch + Math.Min(side - 2, 1 + lane * 3);
            var cell = ExitTools.EdgeCell(ctx, ex.Side, along);
            ctx.SetFloor(cell, ctx.Kind.Floor);
            ctx.PathCell[ctx.I(cell)] = true;
            ExitTools.AddEdgeExit(ctx, ex, new List<GridPos> { cell });
        }
        if (ctx.Map.Exits.Count > 0 && ctx.Map.Exits[0].Cells.Count > 0) ctx.Arrival = ctx.Map.Exits[0].Cells[0];
    }
}
