namespace Dm.Core.Knowledge;

/// <summary>
/// Authority of a rules statement, highest precedence first. The order is the whole precedence policy:
/// a campaign house ruling beats an expert-approved ruling, which beats the SRD text as pinned, which
/// beats a research-provisional reading.
/// </summary>
public enum PrecedenceTier
{
    CampaignHouse = 0,
    Expert = 1,
    SrdText = 2,
    ResearchProvisional = 3,
}

/// <summary>What a ruling changes on its target card.</summary>
public enum RulingSlot
{
    /// <summary>Replace the Rule section.</summary>
    Rule,
    DmDecides,
    EngineResolves,
    CommonMistakes,
    /// <summary>Add a note; the card's own text stays.</summary>
    Note,
    /// <summary>Remove the card from the library.</summary>
    Disable,
    /// <summary>Create a card for a topic that has none; <c>target</c> is the new card id.</summary>
    NewCard,
}

/// <summary>One entry of the override layer (<c>knowledge/rules/rulings/*.json</c>).</summary>
public sealed record Ruling
{
    public required string Id { get; init; }
    public required string Target { get; init; }
    public required PrecedenceTier Tier { get; init; }
    public required RulingSlot Slot { get; init; }
    public string Text { get; init; } = "";
    public string Author { get; init; } = "";
    public string Date { get; init; } = "";
    /// <summary>Id of an earlier ruling this one supersedes.</summary>
    public string? Replaces { get; init; }
    /// <summary>Title for a <see cref="RulingSlot.NewCard"/> ruling.</summary>
    public string? Title { get; init; }
    public IReadOnlyList<string> Intents { get; init; } = [];
    public string? Source { get; init; }
    /// <summary>File the ruling was read from, for reports.</summary>
    public string? File { get; init; }
}

/// <summary>What happened to one ruling in the merge. Losing rulings are kept here, never dropped silently.</summary>
public sealed record RulingOutcome(string RulingId, string Target, RulingSlot Slot, PrecedenceTier Tier, bool Applied, string Reason, string? LostTo = null);

public sealed record RulingMergeResult(IReadOnlyDictionary<string, RuleCard> Cards, IReadOnlyList<RulingOutcome> Outcomes)
{
    public IEnumerable<RulingOutcome> Lost => Outcomes.Where(o => !o.Applied);

    public string ToReportText() =>
        Outcomes.Count == 0
            ? "rulings: none"
            : string.Join('\n', Outcomes.Select(o =>
                $"{(o.Applied ? "applied" : "LOST   ")} {o.RulingId} [{RulingMerger.TierName(o.Tier)}] {o.Slot} -> {o.Target}: {o.Reason}"));
}

/// <summary>Applies rulings to cards by precedence. The only place the precedence policy is implemented.</summary>
public static class RulingMerger
{
    public static string TierName(PrecedenceTier t) => t switch
    {
        PrecedenceTier.CampaignHouse => "campaign_house",
        PrecedenceTier.Expert => "expert",
        PrecedenceTier.SrdText => "srd_text",
        _ => "research_provisional",
    };

    public static PrecedenceTier ParseTier(string s) => s.Trim().ToLowerInvariant().Replace('-', '_') switch
    {
        "campaign_house" or "house" => PrecedenceTier.CampaignHouse,
        "expert" or "expert_approved" => PrecedenceTier.Expert,
        "srd_text" or "srd" => PrecedenceTier.SrdText,
        "research_provisional" or "provisional" => PrecedenceTier.ResearchProvisional,
        _ => throw new FormatException($"Unknown precedence tier '{s}'."),
    };

    public static RulingSlot ParseSlot(string s) => s.Trim().ToLowerInvariant().Replace('-', '_') switch
    {
        "rule" => RulingSlot.Rule,
        "dm_decides" => RulingSlot.DmDecides,
        "engine_resolves" => RulingSlot.EngineResolves,
        "common_mistakes" => RulingSlot.CommonMistakes,
        "note" => RulingSlot.Note,
        "disable" => RulingSlot.Disable,
        "new_card" => RulingSlot.NewCard,
        _ => throw new FormatException($"Unknown ruling slot '{s}'."),
    };

    /// <summary>Higher precedence first; within a tier the later date wins, then the id, so the order is total.</summary>
    private static int Compare(Ruling a, Ruling b)
    {
        var c = a.Tier.CompareTo(b.Tier);
        if (c != 0) return c;
        c = string.CompareOrdinal(b.Date, a.Date);
        return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
    }

    public static RulingMergeResult Merge(IReadOnlyDictionary<string, RuleCard> baseCards, IEnumerable<Ruling> rulings)
    {
        var cards = new Dictionary<string, RuleCard>(baseCards, StringComparer.Ordinal);
        var outcomes = new List<RulingOutcome>();
        var all = rulings.OrderBy(r => r.Id, StringComparer.Ordinal).ToList();
        var byId = new Dictionary<string, Ruling>(StringComparer.Ordinal);
        foreach (var r in all)
        {
            if (!byId.TryAdd(r.Id, r))
                outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false, "duplicate ruling id", r.Id));
        }
        var live = byId.Values.ToList();

        // 1. Explicit supersession. A ruling may only replace one of equal or lower precedence.
        var superseded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in live.Where(r => r.Replaces is not null))
        {
            if (!byId.TryGetValue(r.Replaces!, out var old))
            {
                outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false, $"replaces unknown ruling {r.Replaces}"));
                superseded.Add(r.Id);
            }
            else if (r.Tier > old.Tier)
            {
                outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false,
                    $"cannot replace {old.Id}: {TierName(r.Tier)} is below {TierName(old.Tier)}", old.Id));
                superseded.Add(r.Id);
            }
            else if (superseded.Add(old.Id))
            {
                outcomes.Add(new RulingOutcome(old.Id, old.Target, old.Slot, old.Tier, false, $"superseded by {r.Id}", r.Id));
            }
        }
        live = live.Where(r => !superseded.Contains(r.Id)).ToList();

        // 2. New topics: the best ruling per new id creates the card.
        foreach (var group in live.Where(r => r.Slot == RulingSlot.NewCard).GroupBy(r => r.Target, StringComparer.Ordinal))
        {
            var ordered = group.ToList();
            ordered.Sort(Compare);
            if (baseCards.ContainsKey(group.Key))
            {
                foreach (var r in ordered)
                    outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false,
                        "a card with this id already exists; target a slot of it instead", group.Key));
                continue;
            }
            var win = ordered[0];
            cards[win.Target] = new RuleCard
            {
                Id = win.Target,
                Title = win.Title ?? win.Target,
                Kind = "ruling",
                Intents = win.Intents,
                Provenance = TierName(win.Tier),
                Status = TierName(win.Tier),
                Rule = win.Text,
                OverrideLines = [$"Source: ruling {win.Id} ({TierName(win.Tier)}; {win.Author}, {win.Date}); not SRD text."],
            };
            outcomes.Add(new RulingOutcome(win.Id, win.Target, win.Slot, win.Tier, true, "created card"));
            foreach (var r in ordered.Skip(1))
                outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false, $"outranked by {win.Id} ({TierName(win.Tier)})", win.Id));
        }

        // 3. Rulings on existing cards.
        foreach (var group in live.Where(r => r.Slot != RulingSlot.NewCard).GroupBy(r => r.Target, StringComparer.Ordinal))
        {
            if (!cards.TryGetValue(group.Key, out var card))
            {
                foreach (var r in group)
                    outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false, "target card does not exist"));
                continue;
            }
            var disabled = false;
            foreach (var slotGroup in group.GroupBy(r => r.Slot).OrderBy(g => g.Key))
            {
                var ordered = slotGroup.ToList();
                ordered.Sort(Compare);
                switch (slotGroup.Key)
                {
                    case RulingSlot.Note:
                        card = card with { Notes = [.. card.Notes, .. ordered.Select(r => new RuleNote(r.Id, r.Tier, r.Text))] };
                        foreach (var r in ordered)
                            outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, true, "note added"));
                        break;

                    case RulingSlot.Disable:
                    {
                        var win = ordered[0];
                        if (win.Tier < PrecedenceTier.SrdText)
                        {
                            disabled = true;
                            outcomes.Add(new RulingOutcome(win.Id, win.Target, win.Slot, win.Tier, true, "card disabled"));
                        }
                        else
                        {
                            outcomes.Add(new RulingOutcome(win.Id, win.Target, win.Slot, win.Tier, false,
                                $"{TierName(win.Tier)} cannot disable SRD text", "srd_text"));
                        }
                        foreach (var r in ordered.Skip(1))
                            outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false, $"outranked by {win.Id}", win.Id));
                        break;
                    }

                    default:
                    {
                        // A text slot has one winner. The card's own text competes at SrdText rank; a ruling of the
                        // same rank is a correction of our summary and wins over it.
                        var win = ordered[0];
                        if (win.Tier > PrecedenceTier.SrdText)
                        {
                            foreach (var r in ordered)
                                outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false,
                                    $"SRD text outranks {TierName(r.Tier)}; use slot 'note' to add guidance", "srd_text"));
                            break;
                        }
                        var line = $"Override: {SlotLabel(win.Slot)} replaced by ruling {win.Id} ({TierName(win.Tier)}; {win.Author}, {win.Date}); it replaces the SRD-text summary.";
                        card = win.Slot switch
                        {
                            RulingSlot.Rule => card with { Rule = win.Text },
                            RulingSlot.DmDecides => card with { DmDecides = win.Text },
                            RulingSlot.EngineResolves => card with { EngineResolves = win.Text },
                            _ => card with { CommonMistakes = win.Text },
                        };
                        card = card with { OverrideLines = [.. card.OverrideLines, line] };
                        outcomes.Add(new RulingOutcome(win.Id, win.Target, win.Slot, win.Tier, true, "replaced the card's SRD-text summary (kept in the card file)"));
                        foreach (var r in ordered.Skip(1))
                            outcomes.Add(new RulingOutcome(r.Id, r.Target, r.Slot, r.Tier, false,
                                $"outranked by {win.Id} ({TierName(win.Tier)})", win.Id));
                        break;
                    }
                }
            }
            if (disabled) cards.Remove(group.Key);
            else cards[group.Key] = card;
        }

        return new RulingMergeResult(cards, outcomes.OrderBy(o => o.RulingId, StringComparer.Ordinal).ToList());
    }

    private static string SlotLabel(RulingSlot s) => s switch
    {
        RulingSlot.Rule => "Rule",
        RulingSlot.DmDecides => "DM decides",
        RulingSlot.EngineResolves => "Engine resolves",
        RulingSlot.CommonMistakes => "Common mistakes",
        _ => s.ToString(),
    };
}
