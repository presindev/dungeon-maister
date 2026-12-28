using Dm.Core.Common;

namespace Dm.Core.World.Gen;

/// <summary>
/// Deterministic 2D value noise seeded from an <see cref="Rng"/>: a random lattice with smooth (smoothstep)
/// interpolation, summed over octaves. Output is in [0,1].
/// </summary>
public sealed class ValueNoise
{
    private const int Size = 64;
    private readonly float[] _lattice = new float[Size * Size];
    private readonly double _offsetX, _offsetY;

    public ValueNoise(Rng rng)
    {
        for (int i = 0; i < _lattice.Length; i++) _lattice[i] = (float)rng.NextDouble();
        _offsetX = rng.NextDouble() * Size;
        _offsetY = rng.NextDouble() * Size;
    }

    private double Lattice(int x, int y) => _lattice[((y % Size + Size) % Size) * Size + ((x % Size + Size) % Size)];

    /// <summary>Single octave at lattice coordinates.</summary>
    public double Raw(double x, double y)
    {
        x += _offsetX;
        y += _offsetY;
        int x0 = (int)Math.Floor(x), y0 = (int)Math.Floor(y);
        double fx = x - x0, fy = y - y0;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        double a = Lattice(x0, y0), b = Lattice(x0 + 1, y0), c = Lattice(x0, y0 + 1), d = Lattice(x0 + 1, y0 + 1);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }

    /// <summary>Fractal noise: <paramref name="scale"/> is the feature size in cells of the first octave.</summary>
    public double At(double x, double y, double scale, int octaves = 2)
    {
        double sum = 0, amp = 1, total = 0, freq = 1.0 / Math.Max(0.001, scale);
        for (int o = 0; o < octaves; o++)
        {
            sum += Raw(x * freq + o * 17.3, y * freq + o * 9.1) * amp;
            total += amp;
            amp *= 0.5;
            freq *= 2;
        }
        return sum / total;
    }
}
