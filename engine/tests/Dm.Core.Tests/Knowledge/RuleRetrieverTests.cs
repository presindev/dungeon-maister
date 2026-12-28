using Dm.Core.Knowledge;

namespace Dm.Core.Tests.Knowledge;

public class RuleRetrieverTests
{
    private static readonly RuleRetriever Retriever = new(KnowledgePaths.Library);

    private static List<string> Ids(RuleSelection s) => s.Cards.Select(c => c.Card.Id).ToList();

    [Fact]
    public void Intent_routing_comes_first_then_requires()
    {
        var s = Retriever.Select(new RuleQuery { Intents = ["climb"] });

        Assert.False(s.Miss);
        Assert.Equal("srd521:move.climbing", s.Cards[0].Card.Id);
        Assert.Equal(SelectionSource.Intent, s.Cards[0].Source);
        Assert.Equal("intent climb", s.Cards[0].Reason);
        var climbing = KnowledgePaths.Library.Cards["srd521:move.climbing"];
        foreach (var r in climbing.Requires)
        {
            var sel = Assert.Single(s.Cards, c => c.Card.Id == r);
            Assert.Equal(SelectionSource.Requires, sel.Source);
            Assert.Contains("srd521:move.climbing", sel.Reason);
        }
    }

    [Fact]
    public void Requires_are_followed_one_level_only()
    {
        var lib = KnowledgePaths.Library;
        var s = Retriever.Select(new RuleQuery { Intents = ["hide"], TokenBudget = 100_000 });
        var routed = s.Cards.Where(c => c.Source == SelectionSource.Intent).Select(c => c.Card).ToList();
        var allowed = routed.SelectMany(c => c.Requires).ToHashSet();
        foreach (var c in s.Cards.Where(c => c.Source == SelectionSource.Requires))
            Assert.Contains(c.Card.Id, allowed);
    }

    [Fact]
    public void Scene_tags_add_their_cards()
    {
        var s = Retriever.Select(new RuleQuery { Intents = ["attack_melee"], SceneTags = ["underwater", "in_combat"] });
        Assert.Contains("srd521:combat.underwater-combat", Ids(s));
        Assert.Contains(s.Cards, c => c.Source == SelectionSource.SceneTag && c.Reason == "scene tag underwater");
    }

    [Fact]
    public void Text_search_adds_cards_routing_did_not()
    {
        var s = Retriever.Select(new RuleQuery { Intents = ["improvised_stunt"], Text = "I swing from the chandelier and jump onto the ogre" });
        Assert.Contains("srd521:core.improvised-actions", Ids(s));
        Assert.Contains("srd521:move.jumping", Ids(s));
        Assert.Contains(s.Cards, c => c.Source == SelectionSource.Text && c.Score > 0);
    }

    [Theory]
    [InlineData("quiero trepar por el muro del castillo", "srd521:move.climbing")]
    [InlineData("intento esconderme detrás de los barriles", "srd521:action.hide")]
    [InlineData("fuerzo la cerradura con mis ganzúas", "srd521:explore.locks-and-bonds")]
    [InlineData("agarro al goblin y lo empujo por el acantilado", "srd521:combat.grappling")]
    [InlineData("nado bajo el agua hasta la otra orilla", "srd521:move.swimming")]
    [InlineData("salto sobre el foso", "srd521:move.jumping")]
    [InlineData("le miento al guardia", "srd521:action.influence")]
    public void Spanish_free_text_reaches_the_right_card_without_an_intent(string text, string expected)
    {
        var s = Retriever.Select(new RuleQuery { Text = text });
        Assert.False(s.Miss);
        Assert.Contains(expected, Ids(s));
    }

    [Theory]
    [InlineData("I try to pick the lock on the chest", "srd521:explore.locks-and-bonds")]
    [InlineData("I throw a flask of oil at the troll", "srd521:combat.thrown-substances")]
    [InlineData("can I knock him out instead of killing him", "srd521:combat.knocking-out")]
    [InlineData("how long can I hold my breath", "srd521:hazard.suffocation")]
    public void English_free_text_reaches_the_right_card_without_an_intent(string text, string expected)
    {
        var s = Retriever.Select(new RuleQuery { Text = text });
        Assert.Contains(expected, Ids(s));
    }

    [Fact]
    public void No_duplicates_even_when_several_routes_name_a_card()
    {
        var s = Retriever.Select(new RuleQuery
        {
            Intents = ["hide", "sneak_past", "ambush"], SceneTags = ["hidden", "dark"], Text = "hide in the shadows and sneak past", TokenBudget = 100_000,
        });
        Assert.Equal(Ids(s).Count, Ids(s).Distinct().Count());
    }

    [Fact]
    public void Budget_trims_from_the_end_and_reports_what_was_dropped()
    {
        var q = new RuleQuery { Intents = ["cast_spell", "attack_ranged"], SceneTags = ["in_combat", "underwater"], Text = "cast a spell at the target behind cover" };
        var full = Retriever.Select(q with { TokenBudget = 100_000 });
        var tight = Retriever.Select(q with { TokenBudget = 500 });

        Assert.Empty(full.Dropped);
        Assert.True(tight.TokensUsed <= 500);
        Assert.NotEmpty(tight.Dropped);
        Assert.Equal(full.Cards.Count, tight.Cards.Count + tight.Dropped.Count);
        Assert.Equal(full.Cards[0].Card.Id, tight.Cards[0].Card.Id);
        Assert.All(tight.Dropped, d => Assert.Contains("token budget", d.Reason));
        Assert.Equal(tight.TokensUsed, tight.Cards.Sum(c => c.Card.Tokens));
    }

    [Fact]
    public void A_budget_smaller_than_one_card_still_returns_the_first_card()
    {
        var s = Retriever.Select(new RuleQuery { Intents = ["climb"], TokenBudget = 10 });
        Assert.Single(s.Cards);
    }

    [Theory]
    [InlineData("I bake a cake for the king")]
    [InlineData("xyzzy plugh")]
    [InlineData("")]
    public void A_miss_is_explicit_and_names_the_fallback_card(string text)
    {
        var s = Retriever.Select(new RuleQuery { Text = text });

        Assert.True(s.Miss);
        Assert.Equal("no rule card matches; use a discretionary ability check per srd521:core.ability-checks", s.MissMessage);
        Assert.Equal("srd521:core.ability-checks", s.Cards[0].Card.Id);
        Assert.All(s.Cards, c => Assert.Equal(SelectionSource.MissFallback, c.Source));
        Assert.StartsWith("no rule card matches", s.ToPromptText());
    }

    [Fact]
    public void Unknown_intents_and_tags_are_reported_and_do_not_route()
    {
        var s = Retriever.Select(new RuleQuery { Intents = ["do_a_barrel_roll"], SceneTags = ["on_the_moon"] });
        Assert.Equal(["do_a_barrel_roll"], s.UnknownIntents);
        Assert.Equal(["on_the_moon"], s.UnknownSceneTags);
        Assert.True(s.Miss);
    }

    [Fact]
    public void Ask_rule_is_answered_by_text_search_alone()
    {
        var s = Retriever.Select(new RuleQuery { Intents = ["ask_rule"], Text = "How does concentration work when I take damage?" });
        Assert.False(s.Miss);
        Assert.Equal("srd521:magic.concentration", s.Cards[0].Card.Id);
        Assert.Equal(SelectionSource.Text, s.Cards[0].Source);
    }

    [Fact]
    public void Selection_is_deterministic_and_renders_every_card_with_its_id()
    {
        var q = new RuleQuery { Intents = ["grapple"], Text = "grab the cultist and drag him away", SceneTags = ["in_combat"] };
        var a = Retriever.Select(q);
        var b = Retriever.Select(q);
        Assert.Equal(Ids(a), Ids(b));
        var text = a.ToPromptText();
        foreach (var id in Ids(a)) Assert.Contains("— " + id, text);
    }

    [Fact]
    public void Every_intent_routes_to_at_least_one_card_within_the_default_budget()
    {
        foreach (var intent in KnowledgePaths.Library.Intents.Where(i => i != "ask_rule"))
        {
            var s = Retriever.Select(new RuleQuery { Intents = [intent] });
            Assert.False(s.Miss, intent);
            Assert.True(s.TokensUsed <= 1600, $"{intent}: {s.TokensUsed} tokens");
            Assert.Empty(s.Dropped);
        }
    }
}
