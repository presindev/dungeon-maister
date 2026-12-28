using Dm.Core.Common;

namespace Dm.Core.World.Spatial;

/// <summary>Eight-way compass naming on the grid: north is −Y, east is +X.</summary>
public static class Compass
{
    private static readonly string[] Names = { "north", "northeast", "east", "southeast", "south", "southwest", "west", "northwest" };

    /// <summary>
    /// Index 0..7 clockwise from north (the order of <see cref="GridPos.Neighbours8"/>) of the 45° sector that
    /// contains the direction <paramref name="from"/> → <paramref name="to"/>, or −1 when the cells coincide.
    /// Sector borders sit at 22.5° from the axes (integer arithmetic, tan 22.5° ≈ 70/169).
    /// </summary>
    public static int Sector(GridPos from, GridPos to)
    {
        int dx = to.X - from.X, dy = to.Y - from.Y;
        if (dx == 0 && dy == 0) return -1;
        long adx = Math.Abs(dx), ady = Math.Abs(dy);
        bool horizontal = ady * 169 <= adx * 70;
        bool vertical = adx * 169 <= ady * 70;
        if (horizontal) return dx > 0 ? 2 : 6;
        if (vertical) return dy < 0 ? 0 : 4;
        if (dx > 0) return dy < 0 ? 1 : 3;
        return dy < 0 ? 7 : 5;
    }

    /// <summary>"north", "northeast", … or "here" when the cells coincide.</summary>
    public static string Name(GridPos from, GridPos to)
    {
        int s = Sector(from, to);
        return s < 0 ? "here" : Names[s];
    }

    /// <summary>The unit step of the nearest compass direction for an arbitrary vector ((0,0) stays (0,0)).</summary>
    public static GridPos Snap(GridPos vector)
    {
        int s = Sector(default, vector);
        return s < 0 ? default : GridPos.Neighbours8[s];
    }
}
