using Dm.Core.Knowledge;

namespace Dm.Core.Tests.Knowledge;

public class RuleLibraryTests
{
    private static RuleLibrary Lib => KnowledgePaths.Library;

    [Fact]
    public void Loads_cards_routing_and_sections()
    {
        Assert.InRange(Lib.Cards.Count, 120, 200);
        Assert.True(Lib.SectionCount > 1500);
        Assert.Contains("climb", Lib.Intents);
        Assert.Contains("underwater", Lib.SceneTags);
        Assert.Equal("srd521:core.ability-checks", Lib.Routing.MissFallback);
        Assert.Equal("8974902d109d6e63672d7c490bde9ccf052410503d9cfa768237154fbc5e3d87", Lib.SourceSha256);
    }

    [Fact]
    public void Built_cards_are_not_stale()
    {
        Assert.True(Lib.CardSourcesMatchBuild(),
            "knowledge/rules/cards/*.md changed since the last build; run python3 tools/knowledge/build_cards.py");
    }

    [Fact]
    public void Every_card_is_complete_and_anchored_in_a_known_section()
    {
        foreach (var card in Lib.Cards.Values)
        {
            Assert.StartsWith("srd521:", card.Id);
            Assert.False(string.IsNullOrWhiteSpace(card.Rule), card.Id);
            Assert.NotEmpty(card.Anchors);
            foreach (var a in card.Anchors)
            {
                Assert.True(a.PdfPage > 0, card.Id);
                Assert.False(string.IsNullOrWhiteSpace(a.Quote), card.Id);
            }
            foreach (var r in card.Requires) Assert.True(Lib.Cards.ContainsKey(r), $"{card.Id} requires {r}");
            foreach (var i in card.Intents) Assert.Contains(i, Lib.Intents);
            Assert.EndsWith("— " + card.Id, card.ToPromptText());
            Assert.InRange(card.Tokens, 40, 420);
        }
    }

    [Fact]
    public void Anchor_quotes_appear_in_the_cited_section()
    {
        // The build tool checks every anchor against page and section; this re-checks a sample through the C# path.
        static string Norm(string s)
        {
            s = s.Replace('’', '\'').Replace('‘', '\'').Replace('“', '"').Replace('”', '"').Replace('−', '-').Replace('–', '-').Replace('\u00a0', ' ');
            foreach (var ch in "*|>#") s = s.Replace(ch, ' ');
            return string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        }

        var checkedCount = 0;
        foreach (var card in Lib.Cards.Values.OrderBy(c => c.Id, StringComparer.Ordinal).Where((_, i) => i % 5 == 0))
        {
            foreach (var a in card.Anchors)
            {
                var section = Lib.LookupSection(a.SectionId);
                Assert.NotNull(section);
                Assert.InRange(a.PdfPage, section!.PdfPageStart, section.PdfPageEnd);
                Assert.Contains(Norm(a.Quote), Norm(section.Text));
                checkedCount++;
            }
        }
        Assert.True(checkedCount > 50);
    }

    [Fact]
    public void Rulings_on_disk_merge_and_report()
    {
        Assert.NotEmpty(Lib.Rulings.Outcomes);
        Assert.Empty(Lib.Rulings.Lost);
        var hide = Lib.Cards["srd521:action.hide"];
        Assert.Contains(hide.Notes, n => n.Tier == PrecedenceTier.ResearchProvisional);
        Assert.Contains("research_provisional", hide.ToPromptText());
    }

    [Fact]
    public void Extra_rulings_passed_at_load_take_part_in_the_merge()
    {
        var lib = RuleLibrary.Load(KnowledgePaths.KnowledgeDir,
        [
            new Ruling
            {
                Id = "ruling:house-test", Target = "srd521:move.climbing", Tier = PrecedenceTier.CampaignHouse,
                Slot = RulingSlot.Rule, Text = "In this campaign climbing costs no extra movement.", Author = "test", Date = "2026-12-28",
            },
            new Ruling
            {
                Id = "ruling:weak-test", Target = "srd521:move.climbing", Tier = PrecedenceTier.ResearchProvisional,
                Slot = RulingSlot.Rule, Text = "Loses.", Author = "test", Date = "2026-12-28",
            },
        ]);

        Assert.StartsWith("In this campaign", lib.Cards["srd521:move.climbing"].Rule);
        Assert.Equal("ruling:weak-test", Assert.Single(lib.Rulings.Lost).RulingId);
        Assert.NotEqual(lib.Cards["srd521:move.climbing"].Rule, Lib.Cards["srd521:move.climbing"].Rule);
    }

    [Fact]
    public void Missing_directory_fails_loudly()
    {
        var e = Assert.Throws<KnowledgeLoadException>(() => RuleLibrary.Load(Path.Combine(Path.GetTempPath(), "no-such-knowledge-dir")));
        Assert.Contains("cards.json", e.Message);
    }

    [Fact]
    public void LookupSection_returns_text_and_position()
    {
        var s = Lib.LookupSection("srd521:sec.rules-glossary.rules-definitions.hide-action");
        Assert.NotNull(s);
        Assert.Equal(183, s!.PdfPageStart);
        Assert.Contains("DC 15 Dexterity (Stealth)", s.Text);
        Assert.DoesNotContain("sha256:", s.Text);
        Assert.Null(Lib.LookupSection("srd521:sec.nope"));
    }

    [Theory]
    [InlineData("fireball spell damage", "fireball")]
    [InlineData("goblin warrior stat block", "goblin")]
    [InlineData("potion of healing", "potion")]
    [InlineData("bola de fuego conjuro", "fire")]
    public void Section_search_finds_content_that_has_no_card(string query, string expectInId)
    {
        var hits = Lib.Search(query, 5);
        Assert.NotEmpty(hits);
        Assert.Contains(hits, h => h.Id.Contains(expectInId, StringComparison.Ordinal));
    }
}
