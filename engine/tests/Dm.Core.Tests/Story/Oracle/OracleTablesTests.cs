using Dm.Core.Common;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Tests.Story.Oracle;

public class OracleTablesTests
{
    internal static readonly Lazy<OracleTables> Shared = new(() => OracleTables.LoadFromDirectory(TestPaths.OracleDir));
    private static OracleTables Tables => Shared.Value;

    [Fact]
    public void Pack_loads_and_validates()
    {
        Assert.Empty(Tables.Validate(OracleTables.DefaultLocationKinds));
        Assert.Equal(OracleTables.TableSpecs.Count, Tables.TableNames.Count);
    }

    [Theory]
    [InlineData(OracleTableNames.Tones)]
    [InlineData(OracleTableNames.Themes)]
    [InlineData(OracleTableNames.AntagonistArchetypes)]
    [InlineData(OracleTableNames.AntagonistMotives)]
    [InlineData(OracleTableNames.AntagonistMethods)]
    [InlineData(OracleTableNames.AntagonistScales)]
    [InlineData(OracleTableNames.Twists)]
    [InlineData(OracleTableNames.FactionConflicts)]
    [InlineData(OracleTableNames.MacguffinKinds)]
    [InlineData(OracleTableNames.MacguffinProperties)]
    [InlineData(OracleTableNames.OpeningSituations)]
    [InlineData(OracleTableNames.Constraints)]
    [InlineData(OracleTableNames.PartyHooks)]
    [InlineData(OracleTableNames.NpcTraits)]
    [InlineData(OracleTableNames.NpcTics)]
    [InlineData(OracleTableNames.NpcVoices)]
    public void Content_tables_have_24_to_60_unique_rows(string table)
    {
        var rows = Tables.Table(table);
        Assert.InRange(rows.Count, 24, 60);
        Assert.Equal(rows.Count, rows.Select(r => r.Id).Distinct().Count());
        Assert.All(rows, r => Assert.False(string.IsNullOrWhiteSpace(r.Text)));
        Assert.All(rows, r => Assert.Matches("^[a-z0-9_]+$", r.Id));
    }

    [Fact]
    public void Spark_tables_have_at_least_100_single_words_each()
    {
        foreach (string t in new[] { OracleTableNames.SparkActions, OracleTableNames.SparkSubjects })
        {
            var rows = Tables.Table(t);
            Assert.True(rows.Count >= 100, $"{t} has {rows.Count}");
            Assert.All(rows, r => Assert.Matches("^[a-z]+$", r.Text));
        }
    }

    [Fact]
    public void Event_focus_is_exactly_the_closed_set()
    {
        var ids = Tables.Table(OracleTableNames.EventFocus).Select(r => r.Id).OrderBy(x => x).ToList();
        Assert.Equal(EventFocusIds.All.OrderBy(x => x).ToList(), ids);
    }

    [Fact]
    public void Graph_shapes_carry_machine_readable_hints()
    {
        var shapes = Tables.Table(OracleTableNames.GraphShapes);
        Assert.InRange(shapes.Count, 8, 12);
        Assert.All(shapes, s => Assert.InRange(int.Parse(s.Tag("min_nodes")!), 2, 6));
        Assert.All(shapes, s => Assert.Contains(s.Tag("cycle"), new[] { "required", "none", "any" }));
        Assert.Contains(shapes, s => s.Id == "hub");
        Assert.Contains(shapes, s => s.Id == "loop");
        Assert.Contains(shapes, s => s.Id == "chain_with_shortcut");
        Assert.Contains(shapes, s => s.Id == "two_poles");
    }

    [Fact]
    public void Location_sets_are_well_formed_and_spread_over_kinds()
    {
        Assert.True(Tables.LocationSets.Count >= 24);
        var kindsUsed = new HashSet<string>();
        foreach (var set in Tables.LocationSets)
        {
            Assert.InRange(set.Entries.Count, 4, 6);
            Assert.Single(set.Entries, e => e.Role == "start");
            Assert.All(set.Entries, e => Assert.Contains(e.Kind, OracleTables.DefaultLocationKinds));
            Assert.All(set.Entries, e => Assert.Contains(e.Role, OracleTables.LocationRoles));
            Assert.All(set.Entries, e => Assert.True(e.Flavour.Split(' ').Length >= 2, $"flavour too thin: {e.Flavour}"));
            foreach (var e in set.Entries) kindsUsed.Add(e.Kind);
        }
        // The thirteen original kinds are all reachable through some set.
        foreach (string k in new[] { "dungeon", "crypt", "cave", "mine", "ruin", "temple", "forest", "swamp", "road", "camp", "village", "interior", "sewer" })
            Assert.Contains(k, kindsUsed);
        var flavours = Tables.LocationSets.SelectMany(s => s.Entries).Select(e => e.Flavour).ToList();
        Assert.Equal(flavours.Count, flavours.Distinct().Count());
    }

    [Fact]
    public void Location_sets_only_use_kinds_from_the_world_catalog_when_it_exists()
    {
        string catalog = Path.Combine(TestPaths.WorldPack, "catalog.json");
        var kinds = OracleTables.ReadCatalogLocationKinds(catalog);
        if (kinds is null) return; // catalog not written yet; the default list is asserted elsewhere
        Assert.Empty(Tables.Validate(kinds.ToList()));
        Assert.All(Tables.LocationSets.SelectMany(s => s.Entries), e => Assert.Contains(e.Kind, kinds));
    }

    [Fact]
    public void Cultures_are_six_to_eight_and_complete()
    {
        Assert.InRange(Tables.Cultures.Count, 6, 8);
        Assert.All(Tables.Cultures, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.Name));
            Assert.True(c.Summary.Length > 60);
            Assert.True(c.NamingStyle.Length > 40);
            Assert.True(c.Values.Count >= 2 && c.Customs.Count >= 2 && c.Taboos.Count >= 1);
            Assert.Same(c, Tables.FindCulture(c.Id));
        });
        Assert.Null(Tables.FindCulture("atlantean"));
    }

    [Fact]
    public void Culture_ids_match_name_packs_one_to_one()
    {
        var pack = NamePack.LoadFromDirectory(TestPaths.NamesDir);
        Assert.Equal(Tables.Cultures.Select(c => c.Id).OrderBy(x => x), pack.CultureIds.OrderBy(x => x));
    }

    [Fact]
    public void No_row_text_contains_a_banned_token()
    {
        var ban = BanList.Load(Path.Combine(TestPaths.NamesDir, "banlist.json"));
        var offenders = new List<string>();
        foreach (string t in Tables.TableNames)
            foreach (var r in Tables.Table(t))
                foreach (var v in ban.FindViolations(r.Text)) offenders.Add($"{t}/{r.Id}: {v}");
        foreach (var s in Tables.LocationSets)
        {
            foreach (var v in ban.FindViolations(s.Text)) offenders.Add($"location_sets/{s.Id}: {v}");
            foreach (var e in s.Entries)
                foreach (var v in ban.FindViolations(e.Flavour)) offenders.Add($"location_sets/{s.Id}: {v}");
        }
        foreach (var c in Tables.Cultures)
        {
            string all = string.Join(" | ", new[] { c.Name, c.Summary, c.NamingStyle, c.Speech, c.Dress }.Concat(c.Values).Concat(c.Customs).Concat(c.Taboos));
            foreach (var v in ban.FindViolations(all)) offenders.Add($"cultures/{c.Id}: {v}");
        }
        Assert.True(offenders.Count == 0, string.Join("\n", offenders));
    }

    [Fact]
    public void Opening_situations_do_not_default_to_a_tavern()
    {
        Assert.DoesNotContain(Tables.Table(OracleTableNames.OpeningSituations),
            r => r.Text.Contains("tavern", StringComparison.OrdinalIgnoreCase) || r.Text.Contains(" inn", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Slug_is_stable_and_bounded()
    {
        Assert.Equal("counts_things_aloud", OracleTables.Slug("counts things aloud"));
        Assert.Equal("says_as_my_mother_had_it_and_then_quotes_a", OracleTables.Slug("says 'as my mother had it' and then quotes a proverb nobody recognises"));
        Assert.True(OracleTables.Slug(new string('a', 200)).Length <= 48);
    }

    [Fact]
    public void Unknown_table_throws()
    {
        Assert.Throws<KeyNotFoundException>(() => Tables.Table("nope"));
    }

    [Fact]
    public void Event_focus_draw_respects_weights_and_is_deterministic()
    {
        var a = new Rng(7); var b = new Rng(7);
        var counts = new Dictionary<string, int>();
        for (int i = 0; i < 4000; i++)
        {
            var pa = Tables.DrawEventFocus(a);
            Assert.Equal(pa.Id, Tables.DrawEventFocus(b).Id);
            Assert.Contains(pa.Id, EventFocusIds.All);
            counts[pa.Id] = counts.GetValueOrDefault(pa.Id) + 1;
        }
        Assert.Equal(EventFocusIds.All.Count, counts.Count);
        Assert.True(counts[EventFocusIds.NpcAction] > counts[EventFocusIds.Ambiguous] * 2);
    }

    [Fact]
    public void Spark_and_quirk_draws_are_deterministic_and_varied()
    {
        var a = new Rng(99); var b = new Rng(99);
        var sparks = new HashSet<string>(); var quirks = new HashSet<string>();
        for (int i = 0; i < 500; i++)
        {
            var s = Tables.DrawSpark(a);
            Assert.Equal(s.ToString(), Tables.DrawSpark(b).ToString());
            sparks.Add(s.ToString());
            var q = Tables.DrawNpcQuirks(a); var q2 = Tables.DrawNpcQuirks(b);
            Assert.Equal((q.Trait, q.Tic, q.Voice), (q2.Trait, q2.Tic, q2.Voice));
            Assert.False(string.IsNullOrWhiteSpace(q.Trait) || string.IsNullOrWhiteSpace(q.Tic) || string.IsNullOrWhiteSpace(q.Voice));
            quirks.Add(q.Trait + q.Tic + q.Voice);
        }
        Assert.True(sparks.Count > 480);
        Assert.True(quirks.Count > 495);
    }
}

public class OracleValidationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dm-oracle-" + Guid.NewGuid().ToString("N"));

    public OracleValidationTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "oracle"));
        foreach (string f in Directory.GetFiles(TestPaths.OracleDir, "*.json"))
            File.Copy(f, Path.Combine(_dir, "oracle", Path.GetFileName(f)));
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private string Oracle => Path.Combine(_dir, "oracle");

    private void Rewrite(string table, Func<string, string> edit)
    {
        string p = Path.Combine(Oracle, table + ".json");
        File.WriteAllText(p, edit(File.ReadAllText(p)));
    }

    [Fact]
    public void Copied_pack_loads_without_a_catalog()
    {
        var t = OracleTables.LoadFromDirectory(Oracle);
        Assert.Equal("", t.BanListVersion); // no sibling names/ directory in the copy
    }

    [Fact]
    public void Bad_location_kind_is_reported()
    {
        Rewrite("location_sets", s => s.Replace("\"kind\": \"swamp\"", "\"kind\": \"volcano\""));
        var ex = Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Oracle));
        Assert.Contains(ex.Problems, p => p.Contains("volcano") && p.StartsWith("location_sets"));
    }

    [Fact]
    public void Kind_outside_a_supplied_catalog_is_reported()
    {
        var ex = Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Oracle, new[] { "village", "road" }));
        Assert.Contains(ex.Problems, p => p.Contains("'cave'"));
    }

    [Fact]
    public void Duplicate_id_is_reported()
    {
        Rewrite("twists", s => s.Replace("same_goal ::", "patron_injured_party ::"));
        var ex = Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Oracle));
        Assert.Contains(ex.Problems, p => p.Contains("duplicate row id 'patron_injured_party'"));
    }

    [Fact]
    public void Short_table_is_reported()
    {
        File.WriteAllText(Path.Combine(Oracle, "themes.json"), "{ \"table\": \"themes\", \"rows\": [\"one\", \"two\", \"three\"] }");
        var ex = Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Oracle));
        Assert.Contains(ex.Problems, p => p.StartsWith("themes: has 3 rows"));
    }

    [Fact]
    public void All_problems_are_listed_together()
    {
        File.Delete(Path.Combine(Oracle, "tones.json"));
        File.WriteAllText(Path.Combine(Oracle, "twists.json"), "{ not json");
        Rewrite("event_focus", s => s.Replace("\"npc_action\"", "\"npc_dances\""));
        Rewrite("location_sets", s => s.Replace("\"role\": \"start\"", "\"role\": \"site\""));
        var ex = Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Oracle));
        Assert.Contains(ex.Problems, p => p.Contains("tones.json is missing"));
        Assert.Contains(ex.Problems, p => p.StartsWith("twists: cannot parse"));
        Assert.Contains(ex.Problems, p => p.Contains("'npc_action' is missing"));
        Assert.Contains(ex.Problems, p => p.Contains("'npc_dances' is not in the closed set"));
        Assert.Contains(ex.Problems, p => p.Contains("0 entries with role 'start'"));
        Assert.True(ex.Problems.Count >= 5);
    }

    [Fact]
    public void Missing_directory_is_reported()
    {
        Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Path.Combine(_dir, "absent")));
    }

    [Fact]
    public void Graph_shape_without_min_nodes_is_reported()
    {
        Rewrite("graph_shapes", s => s.Replace("\"min_nodes:5\"", "\"nodes:5\""));
        var ex = Assert.Throws<OracleDataException>(() => OracleTables.LoadFromDirectory(Oracle));
        Assert.Contains(ex.Problems, p => p.Contains("min_nodes"));
    }
}
