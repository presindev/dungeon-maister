using Dm.Core.Knowledge;

namespace Dm.Core.Tests.Knowledge;

public class TextAndBm25Tests
{
    [Theory]
    [InlineData("hiding", "hide")]
    [InlineData("hidden", "hide")]
    [InlineData("grappled", "grapple")]
    [InlineData("grappling", "grapple")]
    [InlineData("climbs", "climb")]
    [InlineData("shoved", "shoving")]
    [InlineData("dropped", "drop")]
    [InlineData("abilities", "ability")]
    public void Stemming_joins_word_forms(string a, string b) =>
        Assert.Equal(KnowledgeText.Stem(b), KnowledgeText.Stem(a));

    [Fact]
    public void Tokens_fold_accents_and_drop_stop_words()
    {
        Assert.Equal(["percepcion", "sigilo"], KnowledgeText.Tokens("la Percepción y el sigilo"));
        Assert.Empty(KnowledgeText.Tokens("the of and to"));
    }

    [Fact]
    public void Bm25_ranks_the_document_that_matches_rare_terms_first()
    {
        var index = new Bm25Index();
        index.Add("a", KnowledgeText.Tokens("climbing a wall costs extra movement"));
        index.Add("b", KnowledgeText.Tokens("swimming costs extra movement in water"));
        index.Add("c", KnowledgeText.Tokens("a long rest restores hit points"));

        var hits = index.Search(KnowledgeText.Tokens("climb the wall"), 3);

        Assert.Equal("a", hits[0].Id);
        Assert.DoesNotContain(hits, h => h.Id == "c");
        Assert.True(index.Idf("climb") > index.Idf("cost"));
    }

    [Fact]
    public void Bm25_prefers_the_shorter_document_and_breaks_ties_by_id()
    {
        var index = new Bm25Index();
        index.Add("long", KnowledgeText.Tokens("rope rope filler filler filler filler filler filler"));
        index.Add("short", KnowledgeText.Tokens("rope rope"));
        index.Add("z", KnowledgeText.Tokens("torch"));
        index.Add("y", KnowledgeText.Tokens("torch"));

        Assert.Equal("short", index.Search(KnowledgeText.Tokens("rope"), 2)[0].Id);
        Assert.Equal(["y", "z"], index.Search(["torch"], 2).Select(h => h.Id));
        Assert.Empty(index.Search(["unknown"], 5));
    }

    [Fact]
    public void Spanish_terms_map_to_the_card_vocabulary()
    {
        var map = KnowledgePaths.Library.QueryTerms;
        Assert.Contains("climb", map.Map("trepar"));
        Assert.Contains("climb", map.Map("trepo"));
        Assert.Contains("hide", map.Map("esconderme"));
        Assert.Contains("lock", map.Map("cerradura"));
        Assert.Empty(map.Map("zzz"));
    }

    [Fact]
    public void Spanish_mapping_leaves_english_sentences_alone()
    {
        var lib = KnowledgePaths.Library;
        // "record" would match the Spanish stem "record-" (recordar); in an English sentence it must not.
        var tokens = lib.QueryTokens("I record the time it takes");
        Assert.DoesNotContain("recall", tokens);
        // A lone Spanish verb with no marker word still maps, because it is not an English card term.
        Assert.Contains("hid", lib.QueryTokens("esconderme"));
    }
}
