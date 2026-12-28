namespace Dm.Core.World.Gen;

/// <summary>What happened while turning a <see cref="LocationSpec"/> into a map: everything the generator had to change, drop or repair.</summary>
public sealed class GenerationReport
{
    /// <summary>Human-readable notes for the DM/log: dropped unknown keys, shrunk zones, enlarged maps, unplaced props…</summary>
    public List<string> Warnings { get; set; } = new();
    /// <summary>Unknown or unusable keys that were dropped ("feature:volcano", "prop:laser", "zone_kind:disco"…).</summary>
    public List<string> DroppedKeys { get; set; } = new();
    /// <summary>Generator family that produced the map ("rooms", "cave", "wilderness", "village", "interior", "ruin" or "fallback").</summary>
    public string Family { get; set; } = "";
    /// <summary>Layout attempts made (1 = first try succeeded).</summary>
    public int Attempts { get; set; }
    /// <summary>True when every attempt failed validation and the guaranteed simple layout was used.</summary>
    public bool UsedFallback { get; set; }
    /// <summary>Validation issues of rejected attempts (diagnostics).</summary>
    public List<string> RejectedAttempts { get; set; } = new();
    /// <summary>Issues remaining on the returned map; empty unless something is badly wrong.</summary>
    public List<string> RemainingIssues { get; set; } = new();
    /// <summary>The spec after sanitising (unknown keys dropped, defaults filled, ids made unique): what was actually built.</summary>
    public LocationSpec? EffectiveSpec { get; set; }

    public bool Ok => RemainingIssues.Count == 0;

    internal void Warn(string message)
    {
        if (Warnings.Count < 200 && !Warnings.Contains(message)) Warnings.Add(message);
    }

    internal void Drop(string category, string key, string reason)
    {
        string entry = $"{category}:{key}";
        if (!DroppedKeys.Contains(entry)) DroppedKeys.Add(entry);
        Warn($"Dropped {category} '{key}': {reason}.");
    }
}
