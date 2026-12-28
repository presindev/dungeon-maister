namespace Dm.Core.Common;

/// <summary>
/// A cell on the square tactical grid. One cell is 5 feet. X grows east, Y grows south.
/// Distances use the SRD 5.2.1 default grid convention: a diagonal step costs the same as an orthogonal one.
/// </summary>
public readonly record struct GridPos(int X, int Y)
{
    public const int FeetPerCell = 5;

    public static readonly GridPos[] Orthogonal = { new(0, -1), new(1, 0), new(0, 1), new(-1, 0) };
    public static readonly GridPos[] Neighbours8 =
    {
        new(0, -1), new(1, -1), new(1, 0), new(1, 1), new(0, 1), new(-1, 1), new(-1, 0), new(-1, -1),
    };

    public static GridPos operator +(GridPos a, GridPos b) => new(a.X + b.X, a.Y + b.Y);
    public static GridPos operator -(GridPos a, GridPos b) => new(a.X - b.X, a.Y - b.Y);

    /// <summary>Distance in cells (Chebyshev).</summary>
    public int DistanceTo(GridPos other) => Math.Max(Math.Abs(X - other.X), Math.Abs(Y - other.Y));
    public int DistanceFeet(GridPos other) => DistanceTo(other) * FeetPerCell;
    public int ManhattanTo(GridPos other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
    public bool IsAdjacentTo(GridPos other) => this != other && DistanceTo(other) == 1;

    public override string ToString() => $"({X},{Y})";
}
