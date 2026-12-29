using System.Text.RegularExpressions;
using Dm.Core.Story.Drama;
using Dm.Core.Story.Memory;

namespace Dm.Core.Story.Context;

public enum ContextTask { InterpretInput, AdjudicateAction, NarrateOutcome, NpcReply, OpenScene, CombatNarration, SummariseScene, AdvanceWorld, PlanAdventure }

/// <summary>What one DM task loads. Edited here, in one place; never the model's choice.</summary>
public sealed class TaskContract
{
    public ContextTask Task { get; set; }
    public Viewer Viewer { get; set; } = Viewer.Dm;
    public bool Brief { get; set; }
    /// <summary>Secrets index, DM-only facts and secret cards.</summary>
    public bool DmOnly { get; set; }
    public bool PresentCards { get; set; } = true;
    public bool SeedCards { get; set; }
    public bool Hops { get; set; }
    public bool DueAndThreads { get; set; }
    public bool RecentExchanges { get; set; } = true;
    public bool SceneSummary { get; set; }
    public bool PreviousScenes { get; set; }
    public bool Recap { get; set; }
    /// <summary>Older scene summaries that share distinctive words with the player's utterance.</summary>
    public bool Recall { get; set; }
    public bool Director { get; set; }
    public bool AllClocksAndThreads { get; set; }
    public int MaxSeeds { get; set; } = 4;

    public static TaskContract For(ContextTask task) => task switch
    {
        ContextTask.InterpretInput => new() { Task = task, Viewer = Viewer.Party, SeedCards = true, RecentExchanges = true },
        ContextTask.AdjudicateAction => new() { Task = task, Brief = true, DmOnly = true, SeedCards = true, Hops = true, DueAndThreads = true, SceneSummary = true, PreviousScenes = true, Recap = true, Recall = true, Director = true },
        ContextTask.NarrateOutcome => new() { Task = task, Brief = true, DmOnly = true, SeedCards = true, Hops = true, DueAndThreads = true, SceneSummary = true, PreviousScenes = true, Recap = true, Recall = true, Director = true },
        ContextTask.NpcReply => new() { Task = task, Viewer = Viewer.Npc, SeedCards = true },
        ContextTask.OpenScene => new() { Task = task, Brief = true, DmOnly = true, SeedCards = true, Hops = true, DueAndThreads = true, PreviousScenes = true, Director = true, AllClocksAndThreads = true },
        ContextTask.CombatNarration => new() { Task = task, Viewer = Viewer.Dm, RecentExchanges = true },
        ContextTask.SummariseScene => new() { Task = task, Viewer = Viewer.Dm, PresentCards = false, RecentExchanges = true },
        ContextTask.AdvanceWorld => new() { Task = task, Brief = true, DmOnly = true, PresentCards = false, RecentExchanges = false, Recap = true, AllClocksAndThreads = true, Director = true },
        ContextTask.PlanAdventure => new() { Task = task, Brief = true, DmOnly = true, PresentCards = false, RecentExchanges = false, Recap = true, PreviousScenes = true, AllClocksAndThreads = true },
        _ => new() { Task = task },
    };
}

/// <summary>Token budgets per layer (tokens are estimated as characters / 4). Defaults follow the research; every number is configuration.</summary>
public sealed class ContextBudgets
{
    public int Brief { get; set; } = 2200;
    public int Cards { get; set; } = 2500;
    public int MaxFullCards { get; set; } = 8;
    /// <summary>npc_reply only: facts the speaker knows about other things.</summary>
    public int NpcKnowledge { get; set; } = 800;
    public int SceneStory { get; set; } = 900;
    public int RecentExchanges { get; set; } = 1500;
    /// <summary>Lines, not turns: one turn is five or six lines, so 12 of them reached back two turns and a census-taker forgot whom he had written down.</summary>
    public int MaxRecentExchanges { get; set; } = 30;
    /// <summary>Older lines by and to the people present.</summary>
    public int SaidEarlier { get; set; } = 700;
    public int SceneSummary { get; set; } = 300;
    public int PreviousScenes { get; set; } = 700;
    /// <summary>Older scenes brought back because the player's words point at them.</summary>
    public int Recall { get; set; } = 400;
    public int Recap { get; set; } = 300;
    public int Director { get; set; } = 300;
}

public sealed class ContextRequest
{
    public ContextTask Task { get; set; } = ContextTask.AdjudicateAction;
    public string? PlayerUtterance { get; set; }
    /// <summary>For npc_reply: whose knowledge bounds the context.</summary>
    public string? SpeakerNpcId { get; set; }
    /// <summary>Entities the interpret step already resolved as targets; loaded as full cards.</summary>
    public List<string> ExtraSeedIds { get; set; } = new();
    public ContextBudgets Budgets { get; set; } = new();
    public DirectorNote? DirectorNote { get; set; }
    public TaskContract? Contract { get; set; }
}

public static class Layers
{
    public const string Brief = "L1", SceneStory = "L2S", Cards = "L3", History = "L4", Director = "H";
}

public sealed class ContextSection
{
    public string Layer { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public int Tokens { get; set; }
}

public sealed class SelectedCard
{
    public string Id { get; set; } = "";
    public CardForm Form { get; set; }
    /// <summary>present | speaker | seed:&lt;alias&gt; | target | hop:&lt;from&gt;:&lt;link&gt; | due | thread_here | secret_here | world</summary>
    public string Reason { get; set; } = "";
    public int Tokens { get; set; }
}

public sealed class TrimRecord
{
    public string Id { get; set; } = "";
    public string Layer { get; set; } = "";
    /// <summary>dropped | degraded_to_brief | truncated</summary>
    public string Action { get; set; } = "dropped";
    public string Reason { get; set; } = "";
}

public sealed class LayerManifest
{
    public string Layer { get; set; } = "";
    public List<string> Ids { get; set; } = new();
    public int Tokens { get; set; }
    public int Budget { get; set; }
}

/// <summary>Telemetry by id for one assembled context: no prompt text, just what was loaded, what fired and what was trimmed.</summary>
public sealed class ContextManifest
{
    public string Task { get; set; } = "";
    public string SceneId { get; set; } = "";
    public List<LayerManifest> Layers { get; set; } = new();
    public List<SelectedCard> Cards { get; set; } = new();
    public List<SeedHit> AliasHits { get; set; } = new();
    public List<SeedMiss> Misses { get; set; } = new();
    public List<TrimRecord> Trimmed { get; set; } = new();
    public int TotalTokens { get; set; }

    /// <summary>Every id that appeared in the prompt: the set a response may cite.</summary>
    public HashSet<string> AllIds()
    {
        var set = new HashSet<string>();
        foreach (var l in Layers) foreach (var id in l.Ids) set.Add(id);
        return set;
    }

    public bool Loaded(string id) => Layers.Any(l => l.Ids.Contains(id));
    public SelectedCard? Card(string id) => Cards.FirstOrDefault(c => c.Id == id);
    public LayerManifest? Layer(string layer) => Layers.FirstOrDefault(l => l.Layer == layer);
}

public sealed class ContextPacket
{
    public List<ContextSection> Sections { get; set; } = new();
    public ContextManifest Manifest { get; set; } = new();

    public string Section(string layer) => string.Join("\n\n", Sections.Where(s => s.Layer == layer).Select(s => s.Text));

    /// <summary>The story-owned part of the prompt in loading order: brief, cards, history, scene, director.</summary>
    public string Render() => string.Join("\n\n", Sections.Where(s => s.Text.Length > 0).Select(s => $"# {s.Title}\n{s.Text}"));

    // An id is "shown" when it appears in brackets or as the heading of a full card ("## npc:x — Name").
    internal static readonly Regex IdPattern = new(@"(?:\[|^\#\# )((?:npc|pc|loc|item|fac|thr|prm|sec|clk|f|ev|utt|scn|tru|clue|end|sum):[A-Za-z0-9_\-]+)(?:\]| — )", RegexOptions.Compiled | RegexOptions.Multiline);

    public static List<string> IdsIn(string text)
    {
        var ids = new List<string>();
        foreach (Match m in IdPattern.Matches(text))
            if (!ids.Contains(m.Groups[1].Value)) ids.Add(m.Groups[1].Value);
        return ids;
    }
}
