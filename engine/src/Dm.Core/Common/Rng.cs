namespace Dm.Core.Common;

/// <summary>
/// Deterministic, serialisable PCG32 generator. Every source of randomness in the engine is one
/// named stream of this type so that saves reproduce exactly and cosmetic draws never disturb
/// mechanical ones.
/// </summary>
public sealed class Rng
{
    public ulong State { get; set; }
    public ulong Inc { get; set; }
    /// <summary>Number of 32-bit draws taken; kept for diagnostics and save verification.</summary>
    public long Draws { get; set; }

    public Rng() { }

    public Rng(ulong seed, ulong stream = 54u)
    {
        State = 0u;
        Inc = (stream << 1) | 1u;
        NextUInt();
        State += seed;
        NextUInt();
        Draws = 0;
    }

    public static Rng FromSeed(string campaignSeed, string streamName) =>
        new(StableHash.Hash64(campaignSeed), StableHash.Hash64(streamName));

    public uint NextUInt()
    {
        ulong old = State;
        State = unchecked(old * 6364136223846793005UL + Inc);
        uint xorshifted = (uint)(((old >> 18) ^ old) >> 27);
        int rot = (int)(old >> 59);
        Draws++;
        return (xorshifted >> rot) | (xorshifted << ((-rot) & 31));
    }

    /// <summary>Uniform integer in [0, bound) without modulo bias.</summary>
    public int Next(int bound)
    {
        if (bound <= 0) throw new ArgumentOutOfRangeException(nameof(bound));
        uint b = (uint)bound;
        uint threshold = (uint)(-b) % b;
        while (true)
        {
            uint r = NextUInt();
            if (r >= threshold) return (int)(r % b);
        }
    }

    /// <summary>Uniform integer in [min, max] inclusive.</summary>
    public int Range(int min, int max) => min + Next(max - min + 1);

    /// <summary>One die with the given number of sides: 1..sides.</summary>
    public int Die(int sides) => 1 + Next(sides);

    public double NextDouble() => NextUInt() / 4294967296.0;

    public bool Chance(double p) => NextDouble() < p;

    public T Pick<T>(IReadOnlyList<T> items)
    {
        if (items.Count == 0) throw new InvalidOperationException("Cannot pick from an empty list.");
        return items[Next(items.Count)];
    }

    public T PickWeighted<T>(IReadOnlyList<T> items, Func<T, double> weight)
    {
        double total = 0;
        foreach (var i in items) total += Math.Max(0, weight(i));
        if (total <= 0) return Pick(items);
        double roll = NextDouble() * total;
        foreach (var i in items)
        {
            roll -= Math.Max(0, weight(i));
            if (roll < 0) return i;
        }
        return items[^1];
    }

    public void Shuffle<T>(IList<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    public Rng Clone() => new() { State = State, Inc = Inc, Draws = Draws };
}

/// <summary>Named random streams of one campaign. Serialised with the save.</summary>
public sealed class RngStreams
{
    public const string Mechanics = "mechanics";
    public const string World = "world";
    public const string Loot = "loot";
    public const string Oracle = "oracle";
    public const string Cosmetic = "cosmetic";

    public string Seed { get; set; } = "";
    public Dictionary<string, Rng> Streams { get; set; } = new();

    public RngStreams() { }
    public RngStreams(string seed) { Seed = seed; }

    public Rng Get(string name)
    {
        if (!Streams.TryGetValue(name, out var rng))
        {
            rng = Rng.FromSeed(Seed, name);
            Streams[name] = rng;
        }
        return rng;
    }
}

public static class StableHash
{
    /// <summary>FNV-1a 64-bit over UTF-8; stable across platforms and runs (unlike string.GetHashCode).</summary>
    public static ulong Hash64(string text)
    {
        ulong hash = 14695981039346656037UL;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text))
        {
            hash ^= b;
            hash = unchecked(hash * 1099511628211UL);
        }
        return hash;
    }
}
