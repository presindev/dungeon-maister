using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>Creates <see cref="MapExit"/>s and their visible objects (doors, stairs, ladders, portals).</summary>
internal static class ExitTools
{
    private static readonly Dictionary<string, string> ExitObjects = new()
    {
        ["stairs_down"] = "stairs_down", ["stairs_up"] = "stairs_up", ["ladder"] = "ladder", ["trapdoor"] = "trapdoor",
        ["cave_mouth"] = "cave_mouth", ["portal"] = "portal_arch",
    };

    private static readonly HashSet<string> DoorKinds = new() { "door", "double_door", "gate", "portcullis", "iron_door" };

    public static MapExit AddEdgeExit(GenContext ctx, ExitSpec ex, List<GridPos> cells)
    {
        var exit = NewExit(ex, cells);
        foreach (var c in cells) ctx.MarkKeepAround(c);
        var first = cells[0];
        if (DoorKinds.Contains(ex.Kind) && !ctx.Outdoors)
        {
            bool horizontalWall = first.Y == 0 || first.Y == ctx.H - 1;
            string kind = ex.Kind == "double_door" ? "door" : ex.Kind;
            foreach (var c in cells)
            {
                var door = ctx.AddDoor(c, kind, horizontalWall, ex.Locked);
                if (door != null) { door.Tags.Add("exit"); door.State["exit"] = ex.Id; if (ex.Hidden) door.SetFlag("hidden", true); }
            }
        }
        else if (ExitObjects.TryGetValue(ex.Kind, out string? objKind) && ctx.Catalog.FindObjectKind(objKind) is { W: 1, H: 1 } def)
        {
            if ((ctx.Layers[ctx.I(first)] & GenContext.LayerGround) == 0)
            {
                var o = ctx.PlaceUnchecked(def, first, 0);
                Mark(o, ex);
            }
        }
        ctx.Map.Exits.Add(exit);
        return exit;
    }

    /// <summary>An exit inside a zone: stairs, ladder, trapdoor, portal… placed against a wall where possible.</summary>
    public static MapExit AddInteriorExit(GenContext ctx, ExitSpec ex, ZonePlan zone)
    {
        string objKind = ExitObjects.TryGetValue(ex.Kind, out string? k) ? k : (ctx.Outdoors ? "cave_mouth" : "stairs_down");
        var def = ctx.Catalog.FindObjectKind(objKind) ?? ctx.Catalog.FindObjectKind("stairs_down")!;
        GridPos? best = null;
        double bestScore = double.MinValue;
        foreach (var c in zone.Cells)
        {
            int i = ctx.I(c);
            if (ctx.Map.Tiles[i].Kind != TileKind.Floor || ctx.DoorCell[i] || ctx.Blocked[i] || (ctx.Layers[i] & GenContext.LayerGround) != 0) continue;
            if (!ctx.CanPlace(def, c, 0, zone, allowKeep: true)) continue;
            double score = ctx.Rng.NextDouble();
            foreach (var d in GridPos.Orthogonal) if (ctx.IsSolid(c + d)) { score += 2; break; }
            if (ctx.Keep[i]) score -= 3;
            foreach (var e in ctx.Map.Exits) foreach (var ec in e.Cells) if (ec.DistanceTo(c) <= 2) score -= 4;
            if (score > bestScore) { bestScore = score; best = c; }
        }
        if (best == null)
        {
            if (zone.Cells.Count == 0) throw new LayoutFailedException($"Zone '{zone.Request.Id}' has no room for exit '{ex.Id}'.");
            best = zone.Cells[0];
            def = ctx.Catalog.FindObjectKind("trapdoor") ?? def;
        }
        var cells = new List<GridPos>();
        if ((ctx.Layers[ctx.I(best.Value)] & GenContext.LayerGround) == 0 || def.BlocksMove == false && ctx.CanPlace(def, best.Value, 0, null, true))
        {
            var o = ctx.PlaceUnchecked(def, best.Value, 0, zone);
            Mark(o, ex);
            cells.AddRange(o.Cells());
        }
        else cells.Add(best.Value);
        var exit = NewExit(ex, cells);
        foreach (var c in cells) ctx.MarkKeepAround(c);
        ctx.Map.Exits.Add(exit);
        return exit;
    }

    /// <summary>An exit with no object of its own (the caller already placed a door or opening).</summary>
    public static MapExit AddPlainExit(GenContext ctx, ExitSpec ex, List<GridPos> cells)
    {
        var exit = NewExit(ex, cells);
        foreach (var c in cells) ctx.MarkKeepAround(c);
        ctx.Map.Exits.Add(exit);
        return exit;
    }

    public static void Mark(MapObject o, ExitSpec ex)
    {
        if (!o.Tags.Contains("exit")) o.Tags.Add("exit");
        o.State["exit"] = ex.Id;
        if (ex.Locked) o.SetFlag("locked", true);
        if (ex.Hidden) o.SetFlag("hidden", true);
        if (!string.IsNullOrWhiteSpace(ex.Label)) o.Name = ex.Label;
    }

    private static MapExit NewExit(ExitSpec ex, List<GridPos> cells) => new()
    {
        Id = ex.Id, Label = ex.Label, Kind = ex.Kind, Cells = cells, ToLocationId = ex.ToLocationId, Locked = ex.Locked, Hidden = ex.Hidden,
    };

    /// <summary>Border cell on a side at position k along it.</summary>
    public static GridPos EdgeCell(GenContext ctx, string side, int k) => side switch
    {
        "n" => new GridPos(k, 0),
        "s" => new GridPos(k, ctx.H - 1),
        "w" => new GridPos(0, k),
        _ => new GridPos(ctx.W - 1, k),
    };

    public static GridPos Inward(string side) => side switch
    {
        "n" => new GridPos(0, 1),
        "s" => new GridPos(0, -1),
        "w" => new GridPos(1, 0),
        _ => new GridPos(-1, 0),
    };
}
