using Dm.Core.Common;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Tests.Story.Oracle;

public class OracleDrawTests
{
    private static OracleTables Tables => OracleTablesTests.Shared.Value;

    private static OracleHand Draw(ulong seed, OracleHistory? h = null) => Tables.Draw(new Rng(seed), h ?? new OracleHistory());

    [Fact]
    public void Same_seed_and_history_give_identical_hand()
    {
        var history = new OracleHistory();
        history.Record(Draw(1));
        history.Record(Draw(2));
        string a = Json.Serialize(Tables.Draw(Rng.FromSeed("campaign-x", RngStreams.Oracle), Json.Clone(history)));
        string b = Json.Serialize(Tables.Draw(Rng.FromSeed("campaign-x", RngStreams.Oracle), Json.Clone(history)));
        Assert.Equal(a, b);
        Assert.NotEqual(a, Json.Serialize(Tables.Draw(Rng.FromSeed("campaign-y", RngStreams.Oracle), history)));
    }

    [Fact]
    public void Static_convenience_matches_instance_draw()
    {
        Assert.Equal(Json.Serialize(Draw(5)), Json.Serialize(OracleTables.Draw(Tables, new Rng(5), null)));
    }

    [Fact]
    public void Hand_is_complete()
    {
        var h = Draw(42);
        Assert.StartsWith("oh_", h.Id);
        Assert.Equal(2, h.Tones.Count);
        Assert.NotEqual(h.Tones[0].Id, h.Tones[1].Id);
        Assert.Equal(3, h.Constraints.Count);
        Assert.Equal(3, h.Constraints.Select(c => c.Id).Distinct().Count());
        Assert.Equal(3, h.SparkWords.Count);
        Assert.Equal(3, h.SparkWords.Select(s => s.Action).Distinct().Count());
        Assert.InRange(h.PartyHooks.Count, 1, 2);
        Assert.InRange(h.Cultures.Count, 2, 3);
        Assert.Equal(h.Cultures.Count, h.Cultures.Distinct().Count());
        Assert.All(h.Cultures, c => Assert.NotNull(Tables.FindCulture(c)));
        Assert.InRange(h.LocationSet.Entries.Count, 4, 6);
        foreach (var p in new[] { h.Theme, h.Antagonist.Archetype, h.Antagonist.Motive, h.Antagonist.Method, h.Antagonist.Scale,
                     h.Twist, h.FactionConflict, h.Macguffin.Kind, h.Macguffin.Property, h.OpeningSituation, h.GraphShape })
        {
            Assert.False(string.IsNullOrWhiteSpace(p.Id));
            Assert.False(string.IsNullOrWhiteSpace(p.Text));
            Assert.Contains(Tables.Table(p.Table), r => r.Id == p.Id && r.Text == p.Text);
        }
        Assert.Equal("banlist_v1", h.BanListVersion);
    }

    [Fact]
    public void Hand_round_trips_through_json()
    {
        var h = Draw(77);
        string json = Json.Serialize(h);
        Assert.Contains("\"opening_situation\"", json);
        Assert.Contains("\"location_set\"", json);
        var back = Json.Deserialize<OracleHand>(json);
        Assert.Equal(json, Json.Serialize(back));
        Assert.Equal(h.Elements(), back.Elements());
    }

    [Fact]
    public void Element_keys_are_unique_stable_and_cover_everything()
    {
        var h = Draw(11);
        var keys = h.Elements().Select(e => e.Key).ToList();
        Assert.Equal(keys.Count, keys.Distinct().Count());
        foreach (string k in new[] { "theme", "antagonist.archetype", "antagonist.motive", "antagonist.method", "antagonist.scale",
                     "twist", "faction_conflict", "macguffin", "opening", "graph_shape", "spark:0", "spark:1", "spark:2", "location:0" })
            Assert.Contains(k, keys);
        Assert.Equal(2, keys.Count(k => k.StartsWith("tone:")));
        Assert.Equal(3, keys.Count(k => k.StartsWith("constraint:")));
        Assert.Equal(h.LocationSet.Entries.Count, keys.Count(k => k.StartsWith("location:")));
        Assert.Equal(h.PartyHooks.Count, keys.Count(k => k.StartsWith("party_hook:")));
        Assert.Equal(h.Cultures.Count, keys.Count(k => k.StartsWith("culture:")));
        Assert.All(h.Elements(), e => Assert.False(string.IsNullOrWhiteSpace(e.Text)));
        Assert.Equal(keys, Draw(11).Elements().Select(e => e.Key).ToList());
    }

    [Fact]
    public void Prompt_rendering_lists_every_element_key()
    {
        var h = Draw(3);
        string text = h.RenderForPrompt();
        Assert.Contains(h.Id, text);
        Assert.Contains(h.Twist.Text, text);
        Assert.Contains(h.Macguffin.Property.Text, text);
        foreach (var c in h.Constraints) Assert.Contains("constraint:" + c.Id + ":", text);
        foreach (var e in h.LocationSet.Entries) Assert.Contains($"kind={e.Kind} flavour=\"{e.Flavour}\"", text);
        foreach (string c in h.Cultures) Assert.Contains(c, text);
        Assert.True(text.Length < 4000, "hand block should stay compact");
    }

    [Fact]
    public void Graph_shape_always_fits_the_location_set()
    {
        for (ulong seed = 0; seed < 500; seed++)
        {
            var h = Draw(seed);
            var shape = Tables.Table(OracleTableNames.GraphShapes).Single(s => s.Id == h.GraphShape.Id);
            Assert.True(int.Parse(shape.Tag("min_nodes")!) <= h.LocationSet.Entries.Count);
        }
    }

    [Fact]
    public void Thousand_seeds_give_broad_variety()
    {
        var tuples = new HashSet<string>();
        var twists = new Dictionary<string, int>();
        var sets = new Dictionary<string, int>();
        var archetypes = new Dictionary<string, int>();
        var openings = new HashSet<string>();
        var shapes = new HashSet<string>();
        var hands = new HashSet<string>();
        for (ulong seed = 1; seed <= 1000; seed++)
        {
            var h = Draw(seed);
            tuples.Add($"{h.Antagonist.Archetype.Id}|{h.Antagonist.Motive.Id}|{h.Antagonist.Method.Id}|{h.Antagonist.Scale.Id}");
            twists[h.Twist.Id] = twists.GetValueOrDefault(h.Twist.Id) + 1;
            sets[h.LocationSet.Id] = sets.GetValueOrDefault(h.LocationSet.Id) + 1;
            archetypes[h.Antagonist.Archetype.Id] = archetypes.GetValueOrDefault(h.Antagonist.Archetype.Id) + 1;
            openings.Add(h.OpeningSituation.Id);
            shapes.Add(h.GraphShape.Id);
            hands.Add(h.Id);
        }
        Assert.True(tuples.Count > 950, $"only {tuples.Count} distinct antagonist tuples");
        Assert.Equal(Tables.Table(OracleTableNames.Twists).Count, twists.Count);
        Assert.Equal(Tables.LocationSets.Count, sets.Count);
        Assert.Equal(Tables.Table(OracleTableNames.OpeningSituations).Count, openings.Count);
        Assert.Equal(Tables.Table(OracleTableNames.GraphShapes).Count, shapes.Count);
        Assert.True(hands.Count > 990);
        AssertNoRowDominates(twists, Tables.Table(OracleTableNames.Twists).Count);
        AssertNoRowDominates(sets, Tables.LocationSets.Count);
        AssertNoRowDominates(archetypes, Tables.Table(OracleTableNames.AntagonistArchetypes).Count);
    }

    private static void AssertNoRowDominates(Dictionary<string, int> counts, int rows)
    {
        double expected = 1000.0 / rows;
        foreach (var (id, n) in counts)
            Assert.True(n <= expected * 3 && n >= expected / 4, $"row {id} drawn {n} times; expected about {expected:0}");
    }

    [Fact]
    public void Recently_used_rows_are_down_weighted()
    {
        var first = Draw(2024);
        var history = new OracleHistory();
        history.Record(first);
        int twistRepeats = 0, setRepeats = 0, themeRepeats = 0, baselineTwist = 0;
        for (ulong seed = 1; seed <= 2000; seed++)
        {
            var h = Draw(seed, history);
            if (h.Twist.Id == first.Twist.Id) twistRepeats++;
            if (h.LocationSet.Id == first.LocationSet.Id) setRepeats++;
            if (h.Theme.Id == first.Theme.Id) themeRepeats++;
            if (Draw(seed).Twist.Id == first.Twist.Id) baselineTwist++;
        }
        Assert.True(baselineTwist > 25, $"baseline {baselineTwist}");
        Assert.True(twistRepeats * 5 < baselineTwist, $"twist repeated {twistRepeats} vs baseline {baselineTwist}");
        Assert.True(setRepeats < 20, $"location set repeated {setRepeats}");
        Assert.True(themeRepeats < 15, $"theme repeated {themeRepeats}");
    }

    [Fact]
    public void Older_campaigns_weigh_less_than_recent_ones_and_fall_out_of_the_window()
    {
        var h = new OracleHistory { Window = 3 };
        var hands = Enumerable.Range(1, 5).Select(i => Draw((ulong)i * 1000)).ToList();
        foreach (var x in hands) h.Record(x);
        double newest = h.WeightFactor(OracleTableNames.Twists, hands[4].Twist.Id);
        double older = h.WeightFactor(OracleTableNames.Twists, hands[2].Twist.Id);
        Assert.True(newest < 0.1);
        if (hands[2].Twist.Id != hands[4].Twist.Id && hands[2].Twist.Id != hands[3].Twist.Id)
            Assert.True(older > newest && older < 1);
        if (!hands.Skip(2).Any(x => x.Twist.Id == hands[0].Twist.Id))
            Assert.Equal(1.0, h.WeightFactor(OracleTableNames.Twists, hands[0].Twist.Id));
        Assert.Equal(1.0, h.WeightFactor(OracleTableNames.Twists, "never_drawn"));
    }

    [Fact]
    public void Drawing_still_works_when_history_covers_all_but_one_row()
    {
        var twists = Tables.Table(OracleTableNames.Twists);
        string spare = twists[^1].Id;
        var history = new OracleHistory { Window = 6 };
        // Six fake campaigns that between them used every twist except one, and every location set.
        for (int c = 0; c < 6; c++)
            history.Campaigns.Add(new OracleHistoryEntry
            {
                HandId = "oh_fake" + c,
                Rows = twists.Where(t => t.Id != spare).Select(t => "twists/" + t.Id)
                    .Concat(Tables.LocationSets.Select(s => "location_sets/" + s.Id)).ToList(),
            });
        int spareHits = 0;
        for (ulong seed = 1; seed <= 300; seed++)
        {
            var h = Draw(seed, history);
            Assert.False(string.IsNullOrEmpty(h.LocationSet.Id)); // all down-weighted, still drawable
            if (h.Twist.Id == spare) spareHits++;
        }
        Assert.True(spareHits > 60, $"the unused twist came up only {spareHits}/300 times");
        Assert.True(spareHits < 300, "used rows stay possible");
    }

    [Fact]
    public void History_records_row_keys_and_is_capped()
    {
        var history = new OracleHistory();
        var hand = Draw(8);
        history.Record(hand);
        var rows = history.Campaigns[0].Rows;
        Assert.Contains("twists/" + hand.Twist.Id, rows);
        Assert.Contains("location_sets/" + hand.LocationSet.Id, rows);
        Assert.Contains("cultures/" + hand.Cultures[0], rows);
        Assert.Contains("antagonist_scales/" + hand.Antagonist.Scale.Id, rows);
        Assert.Equal(rows.Count, rows.Distinct().Count());
        for (ulong i = 0; i < 40; i++) history.Record(Draw(100 + i));
        Assert.Equal(OracleHistory.Cap, history.Campaigns.Count);
        var back = Json.Deserialize<OracleHistory>(Json.Serialize(history));
        Assert.Equal(Json.Serialize(history), Json.Serialize(back));
        Assert.Equal(history.Window, back.Window);
    }

    [Fact]
    public void A_chain_of_campaigns_rarely_repeats_within_the_window()
    {
        var history = new OracleHistory();
        var recentTwists = new Queue<string>();
        int repeats = 0;
        for (ulong seed = 1; seed <= 200; seed++)
        {
            var h = Draw(seed * 7919, history);
            if (recentTwists.Contains(h.Twist.Id)) repeats++;
            recentTwists.Enqueue(h.Twist.Id);
            if (recentTwists.Count > 6) recentTwists.Dequeue();
            history.Record(h);
        }
        // Unweighted, a 36-row table would repeat within the last six about 15% of the time (~30 of 200).
        Assert.True(repeats <= 14, $"{repeats} repeats inside the window");
    }

    [Fact]
    public void Zero_window_disables_history()
    {
        var history = new OracleHistory { Window = 0 };
        history.Record(Draw(1));
        Assert.Equal(Json.Serialize(Draw(9)), Json.Serialize(Draw(9, history)));
    }
}
