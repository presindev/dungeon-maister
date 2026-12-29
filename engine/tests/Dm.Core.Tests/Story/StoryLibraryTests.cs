using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Tests.Story;

public class StoryLibraryTests
{
    [Fact]
    public void Cards_are_complete_credited_and_never_name_their_source_in_a_prompt()
    {
        var library = GamePacks.Load().Stories;
        Assert.True(library.Stories.Count >= 8);
        foreach (var card in library.Stories)
        {
            Assert.False(string.IsNullOrEmpty(card.Source!.Author));
            string prompt = card.ConflictForForge() + card.SecretForForge();
            Assert.DoesNotContain(card.Source.Title, prompt);
            Assert.DoesNotContain(card.Source.Author, prompt);
            Assert.DoesNotContain(card.Summary, prompt);
        }
    }

    [Fact]
    public void The_draw_mixes_two_cards_is_repeatable_and_leaves_out_recent_ones()
    {
        var packs = GamePacks.Load();
        (StoryCard Conflict, StoryCard Secret) Draw(string seed, OracleHistory h) => packs.Stories.Draw(Rng.FromSeed(seed, RngStreams.Oracle), h)!.Value;
        Assert.Equal(Draw("a", new()).Conflict.Id, Draw("a", new()).Conflict.Id);
        Assert.Null(Draw("a", new()).Conflict.Source);

        var hand = packs.Tables.Draw(Rng.FromSeed("a", RngStreams.Oracle), null);
        int plain = hand.Elements().Count;
        Assert.DoesNotContain("story.", hand.RenderForPrompt());
        hand.Story = Draw("a", new()).Conflict;   // the normal case: ideas for play, nothing for the forge
        Assert.Equal(plain, hand.Elements().Count);
        Assert.DoesNotContain("story.", hand.RenderForPrompt());
        (hand.Story, hand.SecretStory) = Draw("a", new());
        Assert.Equal(plain + 2, hand.Elements().Count);
        Assert.Contains("story.secret: ", hand.RenderForPrompt());

        var history = new OracleHistory();
        history.Record(hand);
        foreach (int i in Enumerable.Range(0, 100))
        {
            var (c, s) = Draw("s" + i, history);
            Assert.NotEqual(c.Id, s.Id);
            Assert.DoesNotContain(c.Id, new[] { hand.Story.Id, hand.SecretStory.Id });
            Assert.DoesNotContain(s.Id, new[] { hand.Story.Id, hand.SecretStory.Id });
        }
    }

    [Fact]
    public void Without_the_file_there_is_no_card() =>
        Assert.Null(StoryLibrary.Load("/nonexistent/library.json").Draw(Rng.FromSeed("a", RngStreams.Oracle), new()));
}
