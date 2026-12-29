using Dm.Core.Common;

namespace Dm.Core.Story.Oracle;

/// <summary>Where a card comes from: credit for people, never part of a prompt.</summary>
public sealed class StorySource
{
    public string Title { get; set; } = "";
    public string Author { get; set; } = "";
    public int Year { get; set; }
    public string Licence { get; set; } = "";
}

public sealed class StorySkeleton
{
    public List<string> Wants { get; set; } = new();
    public string Dilemma { get; set; } = "";
    public string HiddenTruth { get; set; } = "";
    public List<string> ClueLadder { get; set; } = new();
    public string IfNobodyActs { get; set; } = "";
    public List<string> WaysOut { get; set; } = new();
}

/// <summary>A proven story reduced to what makes it work (<c>worldpack/stories/library.json</c>).</summary>
public sealed class StoryCard
{
    public string Id { get; set; } = "";
    public StorySource? Source { get; set; }
    public string Summary { get; set; } = "";
    public StorySkeleton Skeleton { get; set; } = new();
    public List<string> Concepts { get; set; } = new();
    public List<string> Twists { get; set; } = new();

    /// <summary>The pressure of this story: who wants what and the choice nobody likes. Never its plot.</summary>
    public string ConflictForForge() => $"wants: {string.Join(" / ", Skeleton.Wants)} — dilemma: {Skeleton.Dilemma} — if nobody acts, for example: {Skeleton.IfNobodyActs}";

    /// <summary>The shape of this story's secret: what is hidden and how the clues climb towards it.</summary>
    public string SecretForForge() => $"what is hidden: {Skeleton.HiddenTruth} — how clues climb: {string.Join(" / ", Skeleton.ClueLadder)}";
}

public sealed class StoryLibrary
{
    public const string Table = "stories";
    public List<StoryCard> Stories { get; set; } = new();

    /// <summary>A missing file is an empty library: adventures are then forged from the hand alone.</summary>
    public static StoryLibrary Load(string path)
    {
        if (!File.Exists(path)) return new StoryLibrary();
        var library = System.Text.Json.JsonSerializer.Deserialize<StoryLibrary>(File.ReadAllText(path), Json.Options) ?? new StoryLibrary();
        var bad = library.Stories.Where(s => s.Id.Length == 0 || s.Summary.Length == 0 || s.Skeleton.Dilemma.Length == 0 || s.Skeleton.HiddenTruth.Length == 0
            || s.Skeleton.Wants.Count < 2 || s.Skeleton.ClueLadder.Count < 3 || s.Concepts.Count == 0 || s.Twists.Count == 0 || string.IsNullOrEmpty(s.Source?.Licence))
            .Select(s => $"stories/{s.Id}: incomplete card").ToList();
        bad.AddRange(library.Stories.GroupBy(s => s.Id).Where(g => g.Count() > 1).Select(g => $"stories/{g.Key}: duplicate id"));
        if (bad.Count > 0) throw new OracleDataException(bad);
        return library;
    }

    /// <summary>Cards drawn by this many recent campaigns are not drawn again while others remain.</summary>
    public const int ExcludedCampaigns = 3;

    /// <summary>
    /// Draws two different cards: the first gives an adventure its conflict, the second the shape of its secret. One card
    /// for both was tried and rejected: blind readers named the original at once, and two adventures from the same card
    /// felt like the same adventure (docs/research/story-library.md). Null when the library has fewer than two cards.
    /// </summary>
    public (StoryCard Conflict, StoryCard Secret)? Draw(Rng rng, OracleHistory history)
    {
        if (Stories.Count < 2) return null;
        var recent = history.Campaigns.TakeLast(ExcludedCampaigns).SelectMany(c => c.Rows).ToHashSet();
        var pool = Stories.Where(s => !recent.Contains($"{Table}/{s.Id}")).ToList();
        if (pool.Count < 2) pool = Stories.ToList();
        StoryCard Take()
        {
            var card = rng.PickWeighted(pool, s => history.WeightFactor(Table, s.Id));
            pool.Remove(card);
            return new StoryCard { Id = card.Id, Summary = card.Summary, Skeleton = card.Skeleton, Concepts = card.Concepts, Twists = card.Twists };
        }
        var conflict = Take();
        return (conflict, Take());
    }
}
