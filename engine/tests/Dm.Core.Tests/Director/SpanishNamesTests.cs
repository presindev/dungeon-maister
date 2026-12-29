using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Tests.Story;
using static Dm.Core.Tests.Director.Harness;

namespace Dm.Core.Tests.Director;

/// <summary>Creatures nobody has named carry the Spanish rulepack name in a Spanish campaign, and the English one otherwise.</summary>
public class SpanishNamesTests
{
    private const string Hero = "pc:mara_voss";

    /// <summary>Lets this adventure use the beast.</summary>
    private static void Allow(GameSession s, string stat)
    {
        var allowed = s.State.Story.Bible.ContentBounds.StatBlocks;
        if (allowed.Count > 0 && !allowed.Contains(stat)) allowed.Add(stat);
    }

    [Theory]
    [InlineData("es", "Rata gigante", "rata gigante")]
    [InlineData("en", "Giant Rat", "giant rat")]
    public async Task An_unnamed_creature_is_called_by_the_campaigns_language(string language, string name, string oneLine)
    {
        using var h = await StartAsync(language: language);
        var s = h.Session;
        Allow(s, "giant_rat");
        var arrival = PlanObject(language == "es" ? "Algo araña bajo las tablas." : "Something scratches under the boards.", "none", actor: Hero);
        ((JsonArray)arrival["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:beast"), ("stat_block", "giant_rat"), ("where", "near:" + Hero)));
        h.Model.Enqueue(arrival.ToJsonString());
        var first = Result(await h.Text(language == "es" ? "Doy un golpe en las tablas." : "I thump the boards."));
        Assert.True(first.Ok, first.Error + string.Join(" ", first.Rejections));
        var c = s.State.Creatures.Values.Single(x => x.Id.Contains("giant_rat"));
        Assert.Equal(name, c.Name);
        Assert.StartsWith("npc:giant_rat_", c.Id);
        Assert.Equal(name, s.State.Story.Register.Get(c.Id)!.Name);
        Assert.Equal(oneLine, s.State.Story.Register.Get(c.Id)!.OneLine);
        Assert.Contains(name, s.PreviewPrompt("Miro."));
        // The name is accepted as an ordinary game word in prose.
        h.Model.Enqueue(Plan(language == "es" ? "Oyes a la Rata Gigante roer bajo las tablas." : "You hear the Giant Rat gnaw under the boards."));
        var r = Result(await h.Text(language == "es" ? "Escucho." : "I listen."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Empty(r.Rejections);
    }

    [Theory]
    [InlineData("es", "wolf", "Se oye el jadeo de {new:beast} tras la lona.", "Se oye el jadeo del lobo tras la lona.")]
    [InlineData("es", "giant_rat", "Se oye el roer de {new:beast} tras la lona.", "Se oye el roer de la rata gigante tras la lona.")]
    [InlineData("en", "wolf", "Behind the canvas pants {new:beast}.", "Behind the canvas pants the wolf.")]
    public async Task A_placeholder_for_a_beast_reads_as_a_sentence(string language, string stat, string written, string told)
    {
        using var h = await StartAsync(language: language);
        var s = h.Session;
        Allow(s, stat);
        var plan = PlanObject(written, "none", actor: Hero);
        ((JsonArray)plan["effects"]!).Add(Effect("spawn_creature", ("new_id", "new:beast"), ("stat_block", stat), ("where", "near:" + Hero)));
        h.Model.Enqueue(plan.ToJsonString());
        var r = Result(await h.Text("Escucho."));
        Assert.True(r.Ok, r.Error + string.Join(" ", r.Rejections));
        Assert.Contains(told, r.Narration);
    }

    [Fact]
    public void Every_monster_has_a_spanish_name_and_a_missing_entry_stays_english()
    {
        var packs = GamePacks.Load(TestPaths.RepoRoot);
        Assert.All(packs.Rules.Monsters.Keys, id => Assert.True(packs.SpanishNames["monsters"].ContainsKey(id), id));
        Assert.Equal("la serpiente venenosa", packs.MonsterNameWithArticle("venomous_snake", "es"));
        Assert.Equal("el guardia", packs.MonsterNameWithArticle("guard", "es"));
        Assert.Equal("the guard", packs.MonsterNameWithArticle("guard", "en"));
        Assert.DoesNotContain("Rata gigante", packs.StoryVocabulary("en"));
        Assert.Contains("Rata gigante", packs.StoryVocabulary("es"));
    }
}
