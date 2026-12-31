using System.Text.Json;
using System.Text.Json.Nodes;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Director;
using Dm.Core.Llm;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Oracle;
using Dm.Core.Tests.Story;

namespace Dm.Core.Tests.Director;

/// <summary>The forge: repairs as edits, an example that cannot be echoed, openings that do not repeat.</summary>
public class ForgeTests
{
    private static readonly GamePacks Packs = GamePacks.Load(TestPaths.RepoRoot);
    private static string Draft => File.ReadAllText(Path.Combine(TestPaths.FixturesDir, "forge-draft-wow-002.json"));

    /// <summary>The draft was written for a hand drawn when there were fewer place sets: a set added since would deal seed wow-002 another one.</summary>
    private static ForgePacks PacksOfTheDraft()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"oracle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            foreach (string f in Directory.GetFiles(Path.Combine(TestPaths.RepoRoot, "worldpack", "oracle"))) File.Copy(f, Path.Combine(dir, Path.GetFileName(f)));
            string sets = Path.Combine(dir, "location_sets.json");
            var table = JsonNode.Parse(File.ReadAllText(sets))!;
            var rows = table["rows"]!.AsArray();
            while ((string)rows[^1]!["id"]! != "hospice_rock") rows.RemoveAt(rows.Count - 1);
            File.WriteAllText(sets, table.ToJsonString());
            var now = Packs.ForgePacks();
            return new ForgePacks
            {
                Tables = Dm.Core.Story.Oracle.OracleTables.LoadFromDirectory(dir), Names = now.Names, Catalog = now.Catalog, Stories = now.Stories, StatBlockCr = now.StatBlockCr, ItemIds = now.ItemIds,
                CharterText = now.CharterText, ExampleBibleJson = now.ExampleBibleJson, ExampleHandText = now.ExampleHandText,
            };
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static BibleEdit Edit(string op, string path, string? valueJson = null) =>
        new() { Op = op, Path = path, Value = valueJson is null ? null : JsonDocument.Parse(valueJson).RootElement.Clone() };

    [Fact]
    public void Pointer_edits_replace_add_and_remove_and_report_what_cannot_be_applied()
    {
        var doc = JsonNode.Parse("""{"npcs":[{"id":"npc:a","voice":{"tics":["hums"]}},{"id":"npc:b"}],"tone":["dry"]}""")!;
        var problems = BiblePatch.Apply(doc, new[]
        {
            Edit("replace", "/npcs/0/voice/tics", """["taps the table","hums"]"""),
            Edit("add", "/npcs/1/voice", """{"tics":[]}"""),
            Edit("add", "/npcs/1/voice/tics/-", "\"whistles\""),
            Edit("add", "/tone/0", "\"warm\""),
            Edit("remove", "/npcs/0/id"),
            Edit("replace", "/npcs/7/id", "\"npc:z\""),
            Edit("replace", "/npcs/1/nothing", "1"),
            Edit("replace", "", "{}"),
        });
        Assert.Equal("""{"npcs":[{"voice":{"tics":["taps the table","hums"]}},{"id":"npc:b","voice":{"tics":["whistles"]}}],"tone":["warm","dry"]}""", doc.ToJsonString());
        Assert.Equal(3, problems.Count);
        Assert.Contains("edit 6", problems[0]);
        Assert.Contains("use add", problems[1]);
        Assert.Contains("whole draft", problems[2]);
    }

    [Fact]
    public async Task A_draft_with_a_problem_is_repaired_by_edits_and_the_bible_is_not_written_again()
    {
        var model = new ScriptedModel { ValidateSchema = false };
        model.Enqueue(Draft);
        // The draft is older than forms and moves: the repair adds both.
        model.Enqueue("""{"edits":[{"op":"replace","path":"/oracle_usage/12/element","value":"constraint:no_mysterious_stranger"},{"op":"replace","path":"/moves","value":[{"kind":"attack","happens":"The gate goes down.","opens":"The yard can be crossed.","leads_to":"loc:village","who":[],"stat_blocks":[]},{"kind":"loss","happens":"The gate goes down.","opens":"The yard can be crossed.","leads_to":"loc:fulling_mill","who":[],"stat_blocks":[]},{"kind":"offer","happens":"The gate goes down.","opens":"The yard can be crossed.","leads_to":"loc:spring_head","who":[],"stat_blocks":[]},{"kind":"reversal","happens":"The gate goes down.","opens":"The yard can be crossed.","leads_to":"loc:leat_path","who":[],"stat_blocks":[]}]},{"op":"add","path":"/oracle_usage/-","value":{"element":"form","refs":["loc:village"],"note":"held"}}]}""");
        var forge = new AdventureForge(model, PacksOfTheDraft());
        var result = await forge.ForgeAsync(new ForgeRequest { CampaignSeed = "wow-002", PartyLines = { "A level 1 human fighter" } }, new OracleHistory());
        Assert.True(result.Ok, result.Error);
        Assert.Equal(1, result.Repairs);
        Assert.Equal(1, result.PatchRepairs);
        Assert.Equal(2, model.Requests.Count);
        var repair = model.Requests[1];
        Assert.Equal("bible_repair", repair.Role);
        Assert.Contains("ORACLE_ELEMENT_UNUSED", repair.User);
        Assert.Contains("MOVES_COUNT", repair.User);
        Assert.Equal(result.Hand.Form!.Id, result.Bible!.Form!.Id);
        Assert.Contains("# Your draft", repair.User);
        Assert.Equal(model.Requests[0].StablePrefix, repair.StablePrefix);
        Assert.NotNull(result.Bible);
        Assert.True(result.Bible!.Named);
    }

    [Fact]
    public async Task Edits_that_do_not_fix_the_draft_are_sent_back_and_the_forge_fails_after_the_last_round()
    {
        var model = new ScriptedModel { ValidateSchema = false };
        model.Enqueue(Draft);
        model.Enqueue("""{"edits":[{"op":"replace","path":"/oracle_usage/99/element","value":"x"}]}""");
        model.Enqueue("""{"edits":[]}""");
        var forge = new AdventureForge(model, PacksOfTheDraft());
        var result = await forge.ForgeAsync(new ForgeRequest { CampaignSeed = "wow-002", PartyLines = { "A level 1 human fighter" } }, new OracleHistory());
        Assert.False(result.Ok);
        Assert.Equal(2, result.PatchRepairs);
        Assert.Contains("nothing exists at /oracle_usage/99", model.Requests[2].User);
        Assert.Contains("No edits were returned", result.Error);
    }

    [Fact]
    public void The_example_shown_to_the_forge_keeps_its_shape_and_none_of_its_story()
    {
        string example = Packs.ForgePacks().ExampleBibleJson;
        string skeleton = ForgeExample.Abstract(example);
        var full = JsonNode.Parse(example, null, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })!;
        var shape = JsonNode.Parse(skeleton)!;
        foreach (string list in new[] { "npcs", "locations", "secrets", "clues", "endings", "factions", "items" })
            Assert.Equal(full[list]!.AsArray().Count, shape[list]!.AsArray().Count);
        foreach (string word in new[] { "auction", "sluice", "tide", "pilot", "marsh", "chain", "quay", "eel", "salt", "keeper", "strongbox", "committee" })
            Assert.DoesNotContain(word, skeleton, StringComparison.OrdinalIgnoreCase);
        // Syntax survives with neutral ids; references stay consistent.
        string predicate = shape["endings"]![0]!["predicate"]!.GetValue<string>();
        Assert.Matches(@"^(secret|clock|flag)\(", predicate);
        var npcIds = shape["npcs"]!.AsArray().Select(n => n!["id"]!.GetValue<string>()).ToList();
        Assert.Equal(npcIds.Count, npcIds.Distinct().Count());
        Assert.All(shape["opening"]!["present_npc_ids"]!.AsArray(), id => Assert.Contains(id!.GetValue<string>(), npcIds));
        Assert.Contains("words of your own", skeleton);
        Assert.True(skeleton.Length < example.Length * 0.8);
    }

    [Fact]
    public void A_new_hand_never_takes_the_opening_of_a_recent_adventure_and_the_history_survives_a_restart()
    {
        string path = Path.Combine(Path.GetTempPath(), "dm-oracle-history-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var tables = Packs.Tables;
            var first = tables.Draw(Rng.FromSeed("wow-002", RngStreams.Oracle), new OracleHistory());
            // Without history another seed can draw the same opening (wow-003 did).
            var history = OracleHistoryStore.Load(path);
            Assert.Empty(history.Campaigns);
            OracleHistoryStore.Record(path, history, first);
            for (int i = 0; i < 200; i++)
            {
                var reloaded = OracleHistoryStore.Load(path);
                Assert.Single(reloaded.Campaigns);
                var next = tables.Draw(Rng.FromSeed("seed-" + i, RngStreams.Oracle), reloaded);
                Assert.NotEqual(first.OpeningSituation.Id, next.OpeningSituation.Id);
            }
            Assert.Equal(first.OpeningSituation.Id, tables.Draw(Rng.FromSeed("wow-003", RngStreams.Oracle), new OracleHistory()).OpeningSituation.Id);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void The_dice_offer_two_looks_for_each_place_and_over_many_seeds_every_theme_comes_up()
    {
        var seen = new HashSet<string>();
        for (int i = 0; i < 300; i++)
        {
            var set = Packs.Tables.Draw(Rng.FromSeed("look-" + i, RngStreams.Oracle), null).LocationSet;
            set.DrawLooks(Packs.Catalog, Rng.FromSeed("look-" + i + ":looks", RngStreams.Oracle));
            foreach (var e in set.Entries.Where(e => e.Looks.Count > 0))
            {
                Assert.Equal(e.Looks.Count, e.Looks.Distinct().Count());
                if (e.Flavour.StartsWith("fishing village", StringComparison.Ordinal)) Assert.Equal(new[] { "fishing_village" }, e.Looks);
                Assert.All(e.Looks, l => Assert.Contains(l, Packs.Catalog.LocationKinds[e.Kind].Themes));
                seen.UnionWith(e.Looks);
            }
        }
        foreach (string look in new[] { "autumn_forest", "ice_cave", "lava_cave", "burnt_ruin", "fishing_village" }) Assert.Contains(look, seen);
    }

    [Fact]
    public void The_dice_choose_the_season_unless_the_player_or_the_places_have_said_it()
    {
        var hand = Packs.Tables.Draw(Rng.FromSeed("season", RngStreams.Oracle), null);
        hand.LocationSet = new LocationSetDraw { Text = "one river, three mills", Entries = { new LocationSetEntry { Kind = "cave", Flavour = "spring head where the river rises" } } };
        var seen = new HashSet<string>();
        for (int i = 0; i < 60; i++) { hand.DrawSeason(Rng.FromSeed("s" + i, RngStreams.Oracle)); seen.Add(hand.Season); }
        Assert.Equal(4, seen.Count);
        hand.DrawSeason(Rng.FromSeed("s1", RngStreams.Oracle), "Una historia de invierno en la montaña");
        Assert.Equal("winter", hand.Season);
        hand.LocationSet.Text = "summer pastures and the way down";
        hand.LocationSet.Entries.Add(new LocationSetEntry { Kind = "village", Flavour = "winter village in the valley" });
        hand.DrawSeason(Rng.FromSeed("s1", RngStreams.Oracle));
        Assert.Equal("summer", hand.Season);
        Assert.Contains("season: summer", hand.RenderForPrompt());
    }
}
