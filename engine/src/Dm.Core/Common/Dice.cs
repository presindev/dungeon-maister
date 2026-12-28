using System.Text.RegularExpressions;

namespace Dm.Core.Common;

/// <summary>A dice expression such as "2d6+3", "1d8", "d20-1" or a flat "4".</summary>
public readonly record struct DiceExpr(int Count, int Sides, int Modifier)
{
    private static readonly Regex Pattern = new(@"^\s*(?:(\d*)d(\d+))?\s*(?:([+-])\s*(\d+))?\s*$|^\s*(\d+)\s*$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static DiceExpr Parse(string text)
    {
        if (!TryParse(text, out var expr)) throw new FormatException($"Invalid dice expression '{text}'.");
        return expr;
    }

    public static bool TryParse(string? text, out DiceExpr expr)
    {
        expr = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        var m = Pattern.Match(text);
        if (!m.Success) return false;
        if (m.Groups[5].Success)
        {
            expr = new DiceExpr(0, 0, int.Parse(m.Groups[5].Value));
            return true;
        }
        if (!m.Groups[2].Success) return false;
        int count = m.Groups[1].Value.Length == 0 ? 1 : int.Parse(m.Groups[1].Value);
        int sides = int.Parse(m.Groups[2].Value);
        int mod = m.Groups[4].Success ? int.Parse(m.Groups[4].Value) * (m.Groups[3].Value == "-" ? -1 : 1) : 0;
        if (count < 0 || count > 100 || sides < 1 || sides > 1000) return false;
        expr = new DiceExpr(count, sides, mod);
        return true;
    }

    public int Min => Count + Modifier;
    public int Max => Count * Sides + Modifier;
    public double Average => Count * (Sides + 1) / 2.0 + Modifier;

    public DiceExpr WithModifier(int modifier) => this with { Modifier = modifier };
    public DiceExpr AddModifier(int delta) => this with { Modifier = Modifier + delta };
    /// <summary>Doubles the dice (not the modifier), as a critical hit does.</summary>
    public DiceExpr Critical() => this with { Count = Count * 2 };

    public DiceRoll Roll(Rng rng)
    {
        var rolls = new int[Count];
        int total = Modifier;
        for (int i = 0; i < Count; i++)
        {
            rolls[i] = rng.Die(Sides);
            total += rolls[i];
        }
        return new DiceRoll(ToString(), rolls, Modifier, total);
    }

    public override string ToString()
    {
        if (Count == 0) return Modifier.ToString();
        string mod = Modifier == 0 ? "" : Modifier > 0 ? $"+{Modifier}" : Modifier.ToString();
        return $"{Count}d{Sides}{mod}";
    }
}

/// <summary>The recorded result of rolling a dice expression.</summary>
public sealed record DiceRoll(string Expr, int[] Rolls, int Modifier, int Total);

public enum AdvantageState { Normal, Advantage, Disadvantage }

/// <summary>The recorded result of a d20 roll, including both dice when rolled twice.</summary>
public sealed record D20Roll(int Natural, int? Other, AdvantageState Mode)
{
    public static D20Roll Roll(Rng rng, AdvantageState mode)
    {
        int a = rng.Die(20);
        if (mode == AdvantageState.Normal) return new D20Roll(a, null, mode);
        int b = rng.Die(20);
        int kept = mode == AdvantageState.Advantage ? Math.Max(a, b) : Math.Min(a, b);
        int other = kept == a ? b : a;
        return new D20Roll(kept, other, mode);
    }

    /// <summary>Advantage and disadvantage from any number of sources cancel to a normal roll.</summary>
    public static AdvantageState Combine(bool anyAdvantage, bool anyDisadvantage) =>
        anyAdvantage == anyDisadvantage ? AdvantageState.Normal
        : anyAdvantage ? AdvantageState.Advantage : AdvantageState.Disadvantage;
}
