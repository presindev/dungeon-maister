namespace Dm.Core.Story.Names;

public enum NameKind { Person, Place, Tavern, Shop, Faction }

/// <summary>What the DM asks for instead of typing a proper noun: a role and a culture.</summary>
public sealed class NameRequest
{
    public NameKind Kind { get; set; } = NameKind.Person;
    /// <summary>Culture id (see worldpack/oracle/cultures.json). Unknown ids fall back to the pack's first culture.</summary>
    public string Culture { get; set; } = "";
    /// <summary>"f", "m" or null for either (persons only).</summary>
    public string? Gender { get; set; }
    /// <summary>Optional sub-kind: a place kind ("village", "ruin", "swamp"…) or a faction kind ("guild", "cult", "militia"…).</summary>
    public string? Hint { get; set; }

    public NameRequest() { }
    public NameRequest(NameKind kind, string culture, string? gender = null, string? hint = null)
    {
        Kind = kind; Culture = culture; Gender = gender; Hint = hint;
    }
}

public sealed class MintedName
{
    public string Full { get; set; } = "";
    /// <summary>The given name for persons; otherwise the full name without a leading article.</summary>
    public string Short { get; set; } = "";
    /// <summary>The culture actually used (differs from the request when that culture was unknown).</summary>
    public string Culture { get; set; } = "";
    public NameKind Kind { get; set; }
    public override string ToString() => Full;
}

/// <summary>
/// Every name minted in one world, in folded form, so nothing is minted twice and (while the generators have
/// room) no two people share a given name. Serialised with the campaign.
/// </summary>
public sealed class NameRegistry
{
    /// <summary>Folded full names.</summary>
    public HashSet<string> Used { get; set; } = new();
    /// <summary>Folded given names of persons.</summary>
    public HashSet<string> UsedGiven { get; set; } = new();

    public bool IsUsed(string name) => Used.Contains(NameText.Fold(name).Trim());
    /// <summary>Records the name; false when it was already taken.</summary>
    public bool Reserve(string name) => Used.Add(NameText.Fold(name).Trim());
    public bool IsGivenUsed(string given) => UsedGiven.Contains(NameText.Fold(given).Trim());
    public bool ReserveGiven(string given) => UsedGiven.Add(NameText.Fold(given).Trim());
}
