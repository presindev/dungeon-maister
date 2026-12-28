namespace Dm.Core.Story.Memory;

/// <summary>Stable id prefixes. Every story id is "<prefix>:<slug>"; the prefix is the entity kind.</summary>
public static class Ids
{
    public const string Npc = "npc", Pc = "pc", Location = "loc", Item = "item", Faction = "fac", Thread = "thr", Promise = "prm",
        Secret = "sec", Clock = "clk", Fact = "f", Event = "ev", Utterance = "utt", Scene = "scn", Truth = "tru", Clue = "clue",
        Ending = "end", Summary = "sum";

    /// <summary>The party as a knower, promisee or relationship target.</summary>
    public const string Party = "party";
    /// <summary>Knower token meaning common knowledge: every NPC and the party know it.</summary>
    public const string Everyone = "*";
    /// <summary>Event id used for everything created by campaign generation.</summary>
    public const string GenesisEvent = "ev:genesis";

    public static string Prefix(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        int i = id.IndexOf(':');
        return i <= 0 ? "" : id[..i];
    }

    public static string Local(string id)
    {
        int i = id.IndexOf(':');
        return i < 0 ? id : id[(i + 1)..];
    }

    public static bool Is(string? id, string prefix) => Prefix(id) == prefix;
    public static string Make(string prefix, string local) => prefix + ":" + local;
    /// <summary>File-system-safe form of an id ("npc:ostrava" → "npc-ostrava").</summary>
    public static string FileSafe(string id) => id.Replace(':', '-').Replace('/', '-');
}
