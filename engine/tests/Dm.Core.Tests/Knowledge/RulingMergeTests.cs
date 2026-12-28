using Dm.Core.Knowledge;

namespace Dm.Core.Tests.Knowledge;

public class RulingMergeTests
{
    private const string Target = "srd521:test.card";

    private static Dictionary<string, RuleCard> Base() => new()
    {
        [Target] = new RuleCard { Id = Target, Title = "Test card", Rule = "SRD says A.", DmDecides = "The DC." },
    };

    private static Ruling R(string id, PrecedenceTier tier, RulingSlot slot, string text, string? replaces = null,
        string target = Target, string date = "2026-12-28") =>
        new() { Id = id, Target = target, Tier = tier, Slot = slot, Text = text, Author = "tester", Date = date, Replaces = replaces };

    [Fact]
    public void Campaign_house_beats_expert_and_the_loser_is_reported()
    {
        var result = RulingMerger.Merge(Base(),
        [
            R("ruling:expert", PrecedenceTier.Expert, RulingSlot.Rule, "Expert says B."),
            R("ruling:house", PrecedenceTier.CampaignHouse, RulingSlot.Rule, "House says C."),
        ]);

        Assert.Equal("House says C.", result.Cards[Target].Rule);
        var lost = Assert.Single(result.Lost);
        Assert.Equal("ruling:expert", lost.RulingId);
        Assert.Equal("ruling:house", lost.LostTo);
        Assert.Contains("ruling:house", result.Cards[Target].ToPromptText());
    }

    [Fact]
    public void Expert_replaces_the_srd_summary_but_research_provisional_cannot()
    {
        var expert = RulingMerger.Merge(Base(), [R("ruling:e", PrecedenceTier.Expert, RulingSlot.Rule, "Expert says B.")]);
        Assert.Equal("Expert says B.", expert.Cards[Target].Rule);

        var provisional = RulingMerger.Merge(Base(), [R("ruling:p", PrecedenceTier.ResearchProvisional, RulingSlot.Rule, "Research says D.")]);
        Assert.Equal("SRD says A.", provisional.Cards[Target].Rule);
        var lost = Assert.Single(provisional.Lost);
        Assert.Equal("srd_text", lost.LostTo);
    }

    [Fact]
    public void Notes_from_any_tier_are_added_in_precedence_order()
    {
        var result = RulingMerger.Merge(Base(),
        [
            R("ruling:p", PrecedenceTier.ResearchProvisional, RulingSlot.Note, "Provisional reading."),
            R("ruling:h", PrecedenceTier.CampaignHouse, RulingSlot.Note, "House note."),
        ]);

        var card = result.Cards[Target];
        Assert.Equal("SRD says A.", card.Rule);
        Assert.Equal(["ruling:h", "ruling:p"], card.Notes.Select(n => n.RulingId));
        Assert.Empty(result.Lost);
        Assert.Contains("Ruling (research_provisional, ruling:p): Provisional reading.", card.ToPromptText());
    }

    [Fact]
    public void Replaces_supersedes_an_equal_or_lower_ruling_only()
    {
        var ok = RulingMerger.Merge(Base(),
        [
            R("ruling:p", PrecedenceTier.ResearchProvisional, RulingSlot.Note, "Old reading."),
            R("ruling:e", PrecedenceTier.Expert, RulingSlot.Note, "Expert reading.", replaces: "ruling:p"),
        ]);
        Assert.Equal(["ruling:e"], ok.Cards[Target].Notes.Select(n => n.RulingId));
        Assert.Equal("ruling:e", Assert.Single(ok.Lost).LostTo);

        var refused = RulingMerger.Merge(Base(),
        [
            R("ruling:e", PrecedenceTier.Expert, RulingSlot.Note, "Expert reading."),
            R("ruling:p", PrecedenceTier.ResearchProvisional, RulingSlot.Note, "Tries to replace.", replaces: "ruling:e"),
        ]);
        Assert.Equal(["ruling:e"], refused.Cards[Target].Notes.Select(n => n.RulingId));
        Assert.Equal("ruling:p", Assert.Single(refused.Lost).RulingId);
    }

    [Fact]
    public void Same_tier_conflict_is_won_by_the_later_date()
    {
        var result = RulingMerger.Merge(Base(),
        [
            R("ruling:old", PrecedenceTier.CampaignHouse, RulingSlot.DmDecides, "Old.", date: "2026-01-01"),
            R("ruling:new", PrecedenceTier.CampaignHouse, RulingSlot.DmDecides, "New.", date: "2026-06-01"),
        ]);
        Assert.Equal("New.", result.Cards[Target].DmDecides);
        Assert.Equal("ruling:old", Assert.Single(result.Lost).RulingId);
    }

    [Fact]
    public void New_card_and_disable_follow_the_same_order()
    {
        var result = RulingMerger.Merge(Base(),
        [
            R("ruling:new", PrecedenceTier.ResearchProvisional, RulingSlot.NewCard, "Fishing takes an hour.", target: "house:fishing"),
            R("ruling:off-low", PrecedenceTier.ResearchProvisional, RulingSlot.Disable, ""),
        ]);
        Assert.Equal("research_provisional", result.Cards["house:fishing"].Provenance);
        Assert.EndsWith("— house:fishing", result.Cards["house:fishing"].ToPromptText());
        Assert.True(result.Cards.ContainsKey(Target));
        Assert.Equal("ruling:off-low", Assert.Single(result.Lost).RulingId);

        var off = RulingMerger.Merge(Base(), [R("ruling:off", PrecedenceTier.CampaignHouse, RulingSlot.Disable, "")]);
        Assert.False(off.Cards.ContainsKey(Target));
    }

    [Fact]
    public void Ruling_on_a_missing_card_is_reported_not_dropped()
    {
        var result = RulingMerger.Merge(Base(), [R("ruling:x", PrecedenceTier.Expert, RulingSlot.Note, "?", target: "srd521:nope")]);
        Assert.Contains("does not exist", Assert.Single(result.Lost).Reason);
    }
}
