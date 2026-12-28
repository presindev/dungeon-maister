using System.Text;

namespace Dm.Core.Knowledge;

/// <summary>What the DM needs rules for: classified intents, the player's own words and the engine's scene tags.</summary>
public sealed record RuleQuery
{
    /// <summary>Intent ids from <c>knowledge/rules/intents.json</c>, most important first.</summary>
    public IReadOnlyList<string> Intents { get; init; } = [];

    /// <summary>The player's text (any language; Spanish terms are mapped for search).</summary>
    public string? Text { get; init; }

    /// <summary>Scene tag ids from <c>intents.json</c> that the engine reports as true now.</summary>
    public IReadOnlyList<string> SceneTags { get; init; } = [];

    /// <summary>Upper bound on the estimated tokens of the returned cards.</summary>
    public int TokenBudget { get; init; } = 1600;

    /// <summary>How many cards the text search may add beyond routing.</summary>
    public int MaxTextCards { get; init; } = 4;
}

public enum SelectionSource
{
    Intent,
    SceneTag,
    Requires,
    Text,
    MissFallback,
}

public sealed record SelectedCard(RuleCard Card, SelectionSource Source, string Reason, double Score);

public sealed record DroppedCard(string CardId, string Reason);

public sealed record RuleSelection
{
    /// <summary>Cards in the order they should be sent, each with the reason it was chosen.</summary>
    public required IReadOnlyList<SelectedCard> Cards { get; init; }

    /// <summary>True when neither routing nor text search found a rule. <see cref="Cards"/> then holds only the fallback.</summary>
    public bool Miss { get; init; }

    /// <summary>
    /// True when nothing was routed and the best text match was weak. The cards may not be the rule the player needs,
    /// so the discretionary-check card is included as well.
    /// </summary>
    public bool WeakMatch { get; init; }

    /// <summary>The explicit instruction for a miss; null otherwise.</summary>
    public string? MissMessage { get; init; }

    /// <summary>Cards that qualified but did not fit the token budget.</summary>
    public IReadOnlyList<DroppedCard> Dropped { get; init; } = [];

    public IReadOnlyList<string> UnknownIntents { get; init; } = [];
    public IReadOnlyList<string> UnknownSceneTags { get; init; } = [];
    public int TokensUsed { get; init; }

    /// <summary>The cards as one prompt block, with the miss instruction first when there is one.</summary>
    public string ToPromptText()
    {
        var sb = new StringBuilder();
        if (Miss && MissMessage is not null) sb.Append(MissMessage).Append("\n\n");
        sb.AppendJoin("\n\n", Cards.Select(c => c.Card.ToPromptText()));
        return sb.ToString();
    }
}

/// <summary>
/// Chooses the rule cards for a moment of play. Named routing first, then BM25 over the card text, then one level of <c>requires</c> of the routed cards;
/// duplicates removed; trimmed to the token budget from the end; a miss is stated, never papered over.
/// Pure function of the library and the query.
/// </summary>
public sealed class RuleRetriever(RuleLibrary library)
{
    /// <summary>A text hit at or above this BM25 score qualifies on its own.</summary>
    public double MinTextScore { get; init; } = 8.0;

    /// <summary>A weaker hit still qualifies when a query term is in the card's title, aliases or intents.</summary>
    public double MinHeadMatchScore { get; init; } = 6.0;

    /// <summary>Below this best score, an unrouted selection is marked <see cref="RuleSelection.WeakMatch"/>.</summary>
    public double StrongTextScore { get; init; } = 11.0;

    /// <summary>Text hits weaker than this fraction of the best hit are not added.</summary>
    public double RelativeCut { get; init; } = 0.5;

    /// <summary>Score multiplier for a card listed under <c>also</c> for one of the query's intents.</summary>
    public double AlsoBoost { get; init; } = 1.6;

    /// <summary>Score multiplier for a card that carries one of the query's scene tags.</summary>
    public double TagBoost { get; init; } = 1.2;

    public RuleSelection Select(RuleQuery query)
    {
        var picked = new List<SelectedCard>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unknownIntents = new List<string>();
        var unknownTags = new List<string>();
        var also = new HashSet<string>(StringComparer.Ordinal);

        void Add(string id, SelectionSource source, string reason, double score = 0)
        {
            var card = library.GetCard(id);
            if (card is null || !seen.Add(id)) return;
            picked.Add(new SelectedCard(card, source, reason, score));
        }

        // 1. Named routing.
        foreach (var intent in query.Intents.Distinct(StringComparer.Ordinal))
        {
            if (!library.Routing.Intents.TryGetValue(intent, out var route))
            {
                unknownIntents.Add(intent);
                continue;
            }
            foreach (var id in route.Always) Add(id, SelectionSource.Intent, $"intent {intent}");
            foreach (var id in route.Also) also.Add(id);
        }
        var tags = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tag in query.SceneTags.Distinct(StringComparer.Ordinal))
        {
            if (!library.SceneTags.Contains(tag))
            {
                unknownTags.Add(tag);
                continue;
            }
            tags.Add(tag);
            if (library.Routing.SceneTags.TryGetValue(tag, out var ids))
                foreach (var id in ids) Add(id, SelectionSource.SceneTag, $"scene tag {tag}");
        }

        // 2. Text search over the cards. It runs before requires are added so that, under a tight budget, a card the
        //    player's words point at outranks a prerequisite of a routed card.
        var routed = picked.ToList();
        var bestText = 0.0;
        if (!string.IsNullOrWhiteSpace(query.Text) && query.MaxTextCards > 0)
        {
            var hits = library.RankCards(library.Analyze(query.Text))
                .Select(h =>
                {
                    var card = library.GetCard(h.Id)!;
                    var s = h.Score;
                    if (also.Contains(h.Id)) s *= AlsoBoost;
                    if (tags.Count > 0 && card.Tags.Any(tags.Contains)) s *= TagBoost;
                    return h with { Score = s };
                })
                .Where(h => h.Score >= MinTextScore || (h.Score >= MinHeadMatchScore && h.HeadMatch))
                .OrderByDescending(h => h.Score).ThenBy(h => h.Id, StringComparer.Ordinal)
                .ToList();
            if (hits.Count > 0)
            {
                bestText = hits[0].Score;
                var floor = hits[0].Score * RelativeCut;
                var added = 0;
                // The best hit leads; then cards the query names outright, which are kept even when a long question
                // makes the best hit tower over them; then the rest by score.
                var ordered = hits.Take(1)
                    .Concat(hits.Skip(1).Where(h => h.Named))
                    .Concat(hits.Skip(1).Where(h => !h.Named));
                foreach (var h in ordered)
                {
                    if (added >= query.MaxTextCards) break;
                    if (h.Score < floor && !h.Named) continue;
                    if (seen.Contains(h.Id)) continue;
                    var why = h.Named ? "text names this card" : "text match";
                    Add(h.Id, SelectionSource.Text, also.Contains(h.Id) ? why + ", related to the intent" : why, h.Score);
                    added++;
                }
            }
        }

        // 3. One level of requires, for the routed cards only. With nothing routed, the best text match stands in.
        if (routed.Count == 0 && picked.Count > 0) routed.Add(picked[0]);
        var nothingRouted = picked.Count == 0 || picked[0].Source == SelectionSource.Text;
        foreach (var parent in routed)
            foreach (var id in parent.Card.Requires)
                Add(id, SelectionSource.Requires, $"required by {parent.Card.Id}");

        // 4. Miss: say so, and hand over the discretionary-check card. A weak text match with no routing is not a
        //    miss, but the discretionary-check card goes along with it.
        var miss = picked.Count == 0;
        var weak = !miss && nothingRouted && bestText < StrongTextScore;
        string? missMessage = null;
        if (miss)
        {
            var fb = library.Routing.MissFallback;
            missMessage = $"no rule card matches; use a discretionary ability check per {fb}";
            Add(fb, SelectionSource.MissFallback, "miss fallback");
            foreach (var id in library.Routing.MissFallbackAlso) Add(id, SelectionSource.MissFallback, "miss fallback");
        }
        else if (weak)
        {
            Add(library.Routing.MissFallback, SelectionSource.MissFallback, "weak text match; discretionary check fallback");
        }

        // 5. Budget. Order is priority; the first card is always kept so the DM never gets an empty answer.
        var kept = new List<SelectedCard>();
        var dropped = new List<DroppedCard>();
        var used = 0;
        foreach (var p in picked)
        {
            var t = p.Card.Tokens;
            if (kept.Count == 0 || used + t <= query.TokenBudget)
            {
                kept.Add(p);
                used += t;
            }
            else
            {
                dropped.Add(new DroppedCard(p.Card.Id, $"token budget ({p.Reason})"));
            }
        }

        return new RuleSelection
        {
            Cards = kept,
            Miss = miss,
            WeakMatch = weak,
            MissMessage = missMessage,
            Dropped = dropped,
            UnknownIntents = unknownIntents,
            UnknownSceneTags = unknownTags,
            TokensUsed = used,
        };
    }
}
