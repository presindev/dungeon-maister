using System.Text.Json.Nodes;
using Dm.Core.Common;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.World;

namespace Dm.Core.Tests.Story.Bible;

public class BibleValidatorTests
{
    [Fact]
    public void Sample_draft_is_valid_as_written_by_the_model()
    {
        var report = Sample.Validate(Sample.Draft(), BibleStage.Draft);
        Assert.True(report.Problems.Count == 0, report.RenderRepairInstructions());
    }

    [Fact]
    public void Sample_named_bible_is_valid()
    {
        var report = Sample.Validate(Sample.Named());
        Assert.True(report.Problems.Count == 0, report.RenderRepairInstructions());
        Assert.True(report.Ok);
    }

    [Fact]
    public void Coverage_report_lists_every_hand_element_as_used()
    {
        var report = Sample.Validate(Sample.Named());
        var hand = Sample.Hand();
        Assert.NotNull(report.Coverage);
        Assert.Equal(hand.Elements().Count, report.Coverage!.Items.Count);
        Assert.Equal(1.0, report.Coverage.Ratio);
        Assert.Contains(report.Coverage.Items, i => i.Key == "twist" && i.How == "declared" && i.Refs.Contains("sec:alive"));
        Assert.Contains(report.Coverage.Items, i => i.Key == "location:4" && i.How == "structural" && i.Refs.Contains("loc:works"));
    }

    [Fact]
    public void Coverage_reports_unused_elements()
    {
        var b = Sample.Named();
        b.OracleUsage.RemoveAll(u => u.Element is "twist" or "spark:1");
        var report = Sample.Validate(b);
        Assert.Equal(new[] { "spark:1", "twist" }, report.Coverage!.Unused.Select(u => u.Key).OrderBy(k => k).ToArray());
        Assert.True(report.Coverage.Ratio < 1);
        Assert.Equal(2, report.Problems.Count(p => p.Code == "ORACLE_ELEMENT_UNUSED"));
    }

    [Fact]
    public void Sample_passes_against_the_real_world_catalog_and_rulepack_when_present()
    {
        string catalogPath = Path.Combine(TestPaths.WorldPack, "catalog.json");
        if (!File.Exists(catalogPath)) return;
        var catalog = WorldCatalog.Load(catalogPath);
        var options = Sample.Options();
        options.Catalog = catalog;
        var stat = new HashSet<string>(Sample.StatBlocks);
        string monsters = Path.Combine(TestPaths.RepoRoot, "rulepack", "srd-5.2.1", "monsters.json");
        if (File.Exists(monsters))
        {
            string text = File.ReadAllText(monsters);
            foreach (var id in Sample.Named().ContentBounds.StatBlocks) Assert.Contains($"\"id\": \"{id}\"", text);
        }
        var report = BibleValidator.Validate(Sample.Named(), stat, catalog.LocationKinds.Keys.ToList(), options);
        Assert.True(report.Problems.Count == 0, report.RenderRepairInstructions());
    }

    // Each rule has a failing mutation of the valid sample.
    public static IEnumerable<object[]> Mutations()
    {
        (string, Action<AdventureBible>)[] list =
        {
            ("ID_DUPLICATE", b => b.Npcs[1].Id = b.Npcs[0].Id),
            ("ID_PREFIX", b => b.Secrets[0].Id = "secret_alive"),
            ("ID_MISSING", b => b.Clues[0].Id = ""),
            ("REF_UNKNOWN", b => b.Npcs[0].HomeLocationId = "loc:nowhere"),
            ("REF_WRONG_KIND", b => b.Npcs[0].FactionId = "loc:town"),
            ("PREMISE_INCOMPLETE", b => b.Premise.Stakes = ""),
            ("TRUTHS_FEW", b => b.Truths.RemoveRange(2, b.Truths.Count - 2)),
            ("FACTION_INCOMPLETE", b => b.Factions[0].Goal = ""),
            ("CLOCK_SEGMENTS", b => { b.Factions[0].Clock!.Segments = 5; b.Factions[0].Clock!.Portents.RemoveAt(0); }),
            ("CLOCK_PORTENTS", b => b.Factions[0].Clock!.Portents.RemoveAt(2)),
            ("CLOCK_FILLED", b => b.Factions[0].Clock!.Filled = 6),
            ("CLOCK_TRIGGER_UNKNOWN", b => b.Factions[0].Clock!.TickOn.Add("when_the_dm_feels_like_it")),
            ("CLOCK_NO_PARTY_TRIGGER", b => { b.Factions[0].Clock!.TickOn = new() { "day_passes", "faction_turn" }; b.Factions[0].Clock!.ReduceOn.Clear(); }),
            ("CLOCK_NO_CONSEQUENCE", b => b.Factions[1].Clock!.ConsequenceAtFull = ""),
            ("NPC_INCOMPLETE", b => b.Npcs[2].Want = ""),
            ("NPC_INCOMPLETE", b => b.Npcs[2].Method = " "),
            ("NPC_INCOMPLETE", b => b.Npcs[6].Secret = ""),
            ("NPC_SECRET_SHARED", b => b.Secrets.First(s => s.Id == "sec:alive").Shared = false),
            ("NPC_SECRET_NOT_KNOWN", b => b.Npcs[0].Knows.Remove("sec:within_tolerance")),
            ("NPC_VOICE_INCOMPLETE", b => b.Npcs[3].Voice.Sample = ""),
            ("NPC_ZONE_UNKNOWN", b => b.Npcs[0].HomeZoneId = "attic"),
            ("NPC_STATUS", b => b.Npcs[0].Status = "asleep"),
            ("NPC_NO_STATBLOCK", b => b.Npcs[0].StatBlockRef = ""),
            ("STATBLOCK_UNKNOWN", b => b.Npcs[0].StatBlockRef = "srd:tarrasque_of_legend"),
            ("STATBLOCK_NOT_ALLOWED", b => b.Npcs[0].StatBlockRef = "cultist"),
            ("STATBLOCK_OVER_LEVEL", b => b.ContentBounds.StatBlocks.Add("guard_captain")),
            ("LOCATION_KIND_UNKNOWN", b => b.Locations[0].Spec.Kind = "floating_castle"),
            ("LOCATION_SIZE", b => b.Locations[0].Spec.Size = "colossal"),
            ("LOCATION_NO_SUMMARY", b => b.Locations[2].Summary = ""),
            ("ZONE_ID", b => b.Locations[0].Spec.Zones[1].Id = b.Locations[0].Spec.Zones[0].Id),
            ("ENTRANCE_SELF", b => b.Locations[0].Entrances.Add(new BibleEntrance { From = b.Locations[0].Id, Kind = "a loop" })),
            ("ENCOUNTER_KIND", b => b.Locations[0].EncounterSlots[0].Kind = "cutscene"),
            ("GRAPH_START_UNKNOWN", b => b.StartLocationId = "loc:tavern"),
            ("GRAPH_DISCONNECTED", b => { b.Locations.First(l => l.Id == "loc:works").Entrances.Clear(); b.Locations.First(l => l.Id == "loc:causeway").Entrances.RemoveAll(e => e.From == "loc:works"); b.Locations.First(l => l.Id == "loc:marsh").Entrances.RemoveAll(e => e.From == "loc:works"); }),
            ("NODE_FEW_ENTRANCES", b => { b.Locations.First(l => l.Id == "loc:works").Entrances.RemoveAt(1); b.Locations.First(l => l.Id == "loc:marsh").Entrances.RemoveAll(e => e.From == "loc:works"); }),
            ("GRAPH_NO_KEY_NODE", b => b.Locations.ForEach(l => l.Key = false)),
            ("OPENING_INCOMPLETE", b => b.Opening.FirstBeat = ""),
            ("ITEM_NO_NAME", b => b.Items[0].Name = ""),
            ("SECRET_EMPTY", b => b.Secrets[2].Text = ""),
            ("SECRET_IMPORTANCE", b => b.Secrets[2].Importance = 5),
            ("SECRET_KEY_TERMS", b => b.Secrets[0].KeyTerms = new() { "alive" }),
            ("SECRET_CLUES_FEW", b => b.Clues.RemoveAll(c => c.Id is "clue:coiled_line" or "clue:night_lamp")),
            ("SECRET_ANCHORS_FEW", b => { foreach (var c in b.Clues.Where(c => c.Reveals == "sec:alive" && !c.Floating)) c.Anchors = new() { "loc:town" }; }),
            ("SECRET_NO_FLOATING_CLUE", b => b.Clues.RemoveAll(c => c.Id == "clue:fresh_tally")),
            ("SECRET_NO_KEY", b => b.Secrets.ForEach(s => s.Importance = 2)),
            ("CLUE_FLOATING_ANCHORED", b => b.Clues.First(c => c.Floating).Anchors.Add("loc:town")),
            ("CLUE_NO_ANCHOR", b => b.Clues.First(c => !c.Floating).Anchors.Clear()),
            ("CLUE_NO_FORM", b => b.Clues[0].Form = ""),
            ("ENDINGS_FEW", b => b.Endings.RemoveRange(1, b.Endings.Count - 1)),
            ("ENDING_PREDICATE_INVALID", b => b.Endings[0].Predicate = "when the players are satisfied"),
            ("REF_UNKNOWN", b => b.Endings[0].Predicate = "clock(clk:doom).full"),
            ("REF_UNKNOWN", b => b.Endings[0].Predicate = "thread(thr:side_quest).resolved"),
            ("BOUNDS_LEVEL_RANGE", b => { b.ContentBounds.LevelMin = 4; b.ContentBounds.LevelMax = 2; }),
            ("COMPANION_VALUES_FEW", b => b.Companions[0].Values.RemoveRange(1, 2)),
            ("COMPANION_VALUE_EMPTY", b => b.Companions[0].Values[0].Statement = ""),
            ("COMPANION_TAG_UNKNOWN", b => b.Companions[0].Values[0].Approves.Add("being_nice")),
            ("BANNED_TOKEN", b => b.Premise.Hook += " Elara the lighthouse keeper watches from the Whispering Woods."),
            ("NAME_TOKEN_UNKNOWN", b => b.Premise.Hook += " {npc:nobody} is watching."),
            ("NAME_TOKEN_UNRESOLVED", b => b.Premise.Hook += " {npc:chair} is watching."),
            ("NAME_MISSING", b => b.Npcs[0].Name = ""),
            ("ORACLE_HAND_MISMATCH", b => b.OracleHandId = "oh_other"),
            ("ORACLE_TONE_MISMATCH", b => b.Tone = new() { "grimdark", "tender" }),
            ("ORACLE_CULTURE_UNKNOWN", b => b.Npcs[0].Culture = "karruk"),
            ("ORACLE_ELEMENT_UNUSED", b => b.OracleUsage.RemoveAll(u => u.Element == "macguffin")),
            ("ORACLE_ELEMENT_UNUSED", b => b.OracleUsage.First(u => u.Element == "twist").Refs.Clear()),
            ("ORACLE_USE_REF_UNKNOWN", b => b.OracleUsage[0].Refs.Add("npc:ghost")),
            ("ORACLE_LOCATION_MISSING", b => b.Locations.First(l => l.Id == "loc:marsh").OracleLocationIndex = -1),
            ("ORACLE_LOCATION_KIND", b => b.Locations.First(l => l.Id == "loc:marsh").Spec.Kind = "forest"),
        };
        for (int i = 0; i < list.Length; i++) yield return new object[] { i, list[i].Item1 };
        Table = list;
    }

    private static (string Code, Action<AdventureBible> Mutate)[] Table = Array.Empty<(string, Action<AdventureBible>)>();

    [Theory]
    [MemberData(nameof(Mutations))]
    public void Each_rule_has_a_failing_mutation(int index, string code)
    {
        if (Table.Length == 0) _ = Mutations().ToList();
        var bible = Sample.Named();
        Table[index].Mutate(bible);
        var options = Sample.Options();
        options.StatBlockCr = new Dictionary<string, double> { ["guard_captain"] = 5, ["noble"] = 0.125, ["tough"] = 0.5 };
        var report = BibleValidator.Validate(bible, Sample.StatBlocks, Sample.LocationKinds, options);
        Assert.True(report.Has(code), $"expected {code}, got: {string.Join(" | ", report.Problems.Select(p => p.Code))}");
        Assert.False(report.Ok);
        var problem = report.Problems.First(p => p.Code == code);
        Assert.False(string.IsNullOrWhiteSpace(problem.Message));
        Assert.False(string.IsNullOrWhiteSpace(problem.Path));
    }

    [Fact]
    public void The_hands_own_element_keys_are_not_prose_for_the_ban_list()
    {
        // A drawn constraint is called "constraint:no_mysterious_stranger"; the bible has to echo that key in
        // oracle_usage, and the ban-list must not reject the bible for it (a forge failed after 15 minutes on this).
        var bible = Sample.Named();
        var options = Sample.Options();
        var before = BibleValidator.Validate(bible, Sample.StatBlocks, Sample.LocationKinds, options);
        bible.OracleUsage.Add(new() { Element = "Elara the lighthouse keeper", Refs = bible.OracleUsage[0].Refs.ToList(), Note = "an engine key, echoed" });
        var after = BibleValidator.Validate(bible, Sample.StatBlocks, Sample.LocationKinds, options);
        Assert.Equal(before.Has("BANNED_TOKEN"), after.Has("BANNED_TOKEN"));
        bible.OracleUsage[^1].Note = "Elara the lighthouse keeper watches from the Whispering Woods.";
        Assert.True(BibleValidator.Validate(bible, Sample.StatBlocks, Sample.LocationKinds, options).Has("BANNED_TOKEN"));
    }

    [Fact]
    public void Draft_with_a_typed_name_is_rejected()
    {
        var draft = Sample.Draft();
        draft.Npcs[0].Name = "Ostrava";
        Assert.True(Sample.Validate(draft, BibleStage.Draft).Has("NAME_TYPED_BY_MODEL"));
    }

    [Fact]
    public void Catalog_checks_flag_unknown_theme_zone_and_feature()
    {
        string catalogPath = Path.Combine(TestPaths.WorldPack, "catalog.json");
        if (!File.Exists(catalogPath)) return;
        var b = Sample.Named();
        b.Locations[0].Spec.Theme = "candy_village";
        b.Locations[0].Spec.Zones[0].Kind = "helipad";
        b.Locations[0].Spec.Features.Add("volcano");
        var options = Sample.Options();
        options.Catalog = WorldCatalog.Load(catalogPath);
        var report = BibleValidator.Validate(b, Sample.StatBlocks, Sample.LocationKinds, options);
        Assert.True(report.Has("LOCATION_THEME_UNKNOWN"));
        Assert.True(report.Has("ZONE_KIND_UNKNOWN"));
        Assert.True(report.Has("FEATURE_UNKNOWN"));
    }

    [Fact]
    public void Voice_overlap_and_clue_slots_are_warnings_not_errors()
    {
        var b = Sample.Named();
        b.Npcs[1].Voice.Sample = b.Npcs[0].Voice.Sample;
        b.Locations.First(l => l.Id == "loc:counting_house").ClueSlots = 1;
        var report = Sample.Validate(b);
        Assert.True(report.Has("NPC_VOICE_OVERLAP"));
        Assert.True(report.Has("CLUE_SLOTS_EXCEEDED"));
        Assert.True(report.Ok);
    }

    [Fact]
    public void Repair_instructions_name_code_path_and_fix()
    {
        var b = Sample.Named();
        b.Clues.RemoveAll(c => c.Id == "clue:fresh_tally");
        string text = Sample.Validate(b).RenderRepairInstructions();
        Assert.Contains("[SECRET_NO_FLOATING_CLUE]", text);
        Assert.Contains("sec:alive", text);
        Assert.Contains("floating=true", text);
    }

    [Fact]
    public void Validation_does_not_mutate_the_bible()
    {
        var b = Sample.Named();
        string before = Json.Serialize(b);
        Sample.Validate(b);
        Assert.Equal(before, Json.Serialize(b));
    }
}

public class BibleNamingTests
{
    [Fact]
    public void Naming_fills_every_name_and_leaves_no_token()
    {
        var result = Sample.Name(Sample.Draft(), new NameRegistry());
        var b = result.Bible;
        Assert.Empty(result.UnresolvedTokens);
        Assert.True(b.Named);
        Assert.All(b.Npcs, n => Assert.False(string.IsNullOrWhiteSpace(n.Name)));
        Assert.All(b.Npcs, n => Assert.False(string.IsNullOrWhiteSpace(n.ShortName)));
        Assert.All(b.Factions, f => Assert.False(string.IsNullOrWhiteSpace(f.Name)));
        Assert.All(b.Locations, l => Assert.False(string.IsNullOrWhiteSpace(l.Name)));
        Assert.DoesNotContain("{npc:", Json.Serialize(b));
        Assert.DoesNotContain("{fac:", Json.Serialize(b));
        Assert.DoesNotContain("{loc:", Json.Serialize(b));
        Assert.Contains(b.Npc("npc:auctioneer")!.ShortName!, b.Opening.FirstBeat);
        Assert.Contains(b.Location("loc:town")!.Name, b.Premise.Hook);
    }

    [Fact]
    public void Naming_is_deterministic_per_seed_and_differs_across_seeds()
    {
        string a = Json.Serialize(Sample.Name(Sample.Draft(), new NameRegistry(), "seed-a").Bible.NameMap);
        string a2 = Json.Serialize(Sample.Name(Sample.Draft(), new NameRegistry(), "seed-a").Bible.NameMap);
        string b = Json.Serialize(Sample.Name(Sample.Draft(), new NameRegistry(), "seed-b").Bible.NameMap);
        Assert.Equal(a, a2);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Names_are_unique_registered_and_free_of_banned_tokens()
    {
        var registry = new NameRegistry();
        var b = Sample.Name(Sample.Draft(), registry).Bible;
        var names = b.Npcs.Select(n => n.Name).Concat(b.Factions.Select(f => f.Name)).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal(b.Npcs.Count, b.Npcs.Select(n => n.ShortName).Distinct().Count());
        Assert.All(names, n => Assert.True(registry.IsUsed(n)));
        Assert.All(names, n => Assert.Empty(Sample.Names.BanList.FindViolations(n)));
    }

    [Fact]
    public void Plain_locations_keep_their_epithet_and_mint_no_proper_noun()
    {
        var b = Sample.Named();
        Assert.Equal("the counting house", b.Location("loc:counting_house")!.Name);
        Assert.Equal("the causeway", b.Location("loc:causeway")!.Name);
        Assert.NotEqual(b.Location("loc:town")!.Epithet, b.Location("loc:town")!.Name);
    }

    [Fact]
    public void Draft_is_not_modified_by_naming()
    {
        var draft = Sample.Draft();
        string before = Json.Serialize(draft);
        Sample.Name(draft, new NameRegistry());
        Assert.Equal(before, Json.Serialize(draft));
    }

    [Fact]
    public void Specs_are_synced_with_ids_names_exits_and_occupants()
    {
        var b = Sample.Named();
        var works = b.Location("loc:works")!;
        Assert.Equal("loc:works", works.Spec.Id);
        Assert.Equal(works.Name, works.Spec.Name);
        Assert.Contains(works.Spec.Exits, x => x.ToLocationId == "loc:causeway");
        Assert.Contains(works.Spec.Exits, x => x.ToLocationId == "loc:marsh" && !x.Hidden);
        // The hidden water-gate is hidden from the marsh side only.
        Assert.Contains(b.Location("loc:marsh")!.Spec.Exits, x => x.ToLocationId == "loc:works" && x.Hidden);
        Assert.Contains("npc:pilot", works.Spec.Zones.First(z => z.Id == "drowned_store").Occupants);
        Assert.Contains("npc:chair", b.Location("loc:counting_house")!.Spec.Zones.First(z => z.Id == "board_room").Occupants);
    }

    [Fact]
    public void Unknown_tokens_are_reported_and_left_in_place()
    {
        var draft = Sample.Draft();
        draft.Premise.Stakes += " {npc:stranger} knows.";
        var result = Sample.Name(draft, new NameRegistry());
        Assert.Equal(new[] { "{npc:stranger}" }, result.UnresolvedTokens);
        Assert.Contains("{npc:stranger}", result.Bible.Premise.Stakes);
    }

    [Fact]
    public void Fill_substitutes_tokens_in_late_text()
    {
        var b = Sample.Named();
        string text = BibleNaming.Fill("{npc:chair.short} wrote to {npc:clerk} about the {fac:board.short}.", b);
        Assert.Contains(b.Npc("npc:chair")!.ShortName!, text);
        Assert.Contains(b.Npc("npc:clerk")!.Name, text);
        Assert.DoesNotContain("{", text);
    }
}

public class BibleSchemaTests
{
    [Fact]
    public void Schema_is_valid_closed_json_without_recursion()
    {
        var schema = JsonNode.Parse(BibleSchema.Json)!.AsObject();
        Assert.Equal("object", schema["type"]!.GetValue<string>());
        Assert.False(schema["additionalProperties"]!.GetValue<bool>());
        Assert.DoesNotContain("$ref", BibleSchema.Json);
        Assert.DoesNotContain("minLength", BibleSchema.Json);
        Assert.InRange(BibleSchema.Depth(schema), 2, 5);
    }

    [Fact]
    public void Schema_omits_engine_owned_fields_and_requires_every_property()
    {
        var schema = JsonNode.Parse(BibleSchema.Json)!.AsObject();
        var props = schema["properties"]!.AsObject();
        Assert.False(props.ContainsKey("name_map"));
        Assert.False(props.ContainsKey("campaign_id"));
        Assert.False(props.ContainsKey("named"));
        var npc = props["npcs"]!["items"]!.AsObject();
        Assert.False(npc["properties"]!.AsObject().ContainsKey("name"));
        Assert.Equal(npc["properties"]!.AsObject().Count, npc["required"]!.AsArray().Count);
        var spec = props["locations"]!["items"]!["properties"]!["spec"]!["properties"]!.AsObject();
        Assert.False(spec.ContainsKey("exits"));
        Assert.True(spec.ContainsKey("zones"));
    }

    [Fact]
    public void Schema_emits_enums_and_nullable_types()
    {
        var props = JsonNode.Parse(BibleSchema.Json)!["properties"]!.AsObject();
        var npc = props["npcs"]!["items"]!["properties"]!.AsObject();
        Assert.Equal(new[] { "alive", "dead", "missing", "unknown" }, npc["status"]!["enum"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
        Assert.Equal(new[] { "hostile", "indifferent", "friendly" }, npc["attitude_to_party"]!["enum"]!.AsArray().Select(x => x!.GetValue<string>()).ToArray());
        Assert.Equal("null", npc["faction_id"]!["type"]!.AsArray()[1]!.GetValue<string>());
        Assert.NotNull(props["clues"]!["items"]!["properties"]!["floating"]!["description"]);
    }

    [Fact]
    public void Sample_draft_uses_only_properties_the_schema_defines()
    {
        var schema = JsonNode.Parse(BibleSchema.Json)!.AsObject();
        var draft = JsonNode.Parse(File.ReadAllText(TestPaths.SampleBiblePath), null, new System.Text.Json.JsonDocumentOptions { CommentHandling = System.Text.Json.JsonCommentHandling.Skip })!;
        var problems = new List<string>();
        Check(draft, schema, "", problems);
        Assert.True(problems.Count == 0, string.Join("; ", problems));

        static void Check(JsonNode? value, JsonObject schema, string path, List<string> problems)
        {
            if (value is JsonObject obj && schema["properties"] is JsonObject props)
            {
                foreach (var (key, child) in obj)
                {
                    if (props[key] is not JsonObject sub) { problems.Add($"{path}.{key} not in schema"); continue; }
                    Check(child, sub, path + "." + key, problems);
                }
                foreach (var req in schema["required"]!.AsArray())
                    if (!obj.ContainsKey(req!.GetValue<string>())) problems.Add($"{path}.{req} missing");
            }
            else if (value is JsonArray arr && schema["items"] is JsonObject items)
                for (int i = 0; i < arr.Count; i++) Check(arr[i], items, $"{path}[{i}]", problems);
        }
    }
}

public class EndingPredicateTests
{
    [Theory]
    [InlineData("clock(clk:board_cut).full", 1)]
    [InlineData("secret(sec:short_chain).revealed and flag(cut_halted)", 2)]
    [InlineData("status(npc:chair)=dead or fact(item:tide_book, held_by, npc:chair) or thread(thr:opening).resolved", 3)]
    public void Parses_valid_predicates(string text, int atoms)
    {
        Assert.True(EndingPredicate.TryParse(text, out var p, out var error), error);
        Assert.Equal(atoms, p.Atoms().Count());
    }

    [Theory]
    [InlineData("")]
    [InlineData("the party wins")]
    [InlineData("clock(clk:x).half")]
    [InlineData("flag(Bad Name)")]
    public void Rejects_invalid_predicates(string text)
    {
        Assert.False(EndingPredicate.TryParse(text, out _, out var error));
        Assert.NotNull(error);
    }

    [Fact]
    public void Endings_evaluate_against_live_state()
    {
        var s = Sample.State();
        Assert.Empty(s.SatisfiedEndings());
        s.Trackers.TickClock("clk:pans_rising", 4, "test", "ev:t", 0, 1);
        Assert.Equal(new[] { "end:seized" }, s.SatisfiedEndings().Select(e => e.Id).ToArray());
        s.Trackers.RevealSecret("sec:short_chain", "ev:t2");
        Assert.DoesNotContain(s.SatisfiedEndings(), e => e.Id == "end:proved");   // "and": the flag is still missing
        s.Flags.Add("cut_halted");
        Assert.Contains(s.SatisfiedEndings(), e => e.Id == "end:proved");
    }

    [Fact]
    public void Status_and_fact_atoms_read_the_fact_store()
    {
        var s = Sample.State();
        Assert.True(EndingPredicate.TryParse("status(npc:pilot)=missing and fact(item:tide_book, held_by, npc:pilot)", out var p, out _));
        Assert.True(p.Evaluate(s));
        CanonWriter.SetState(s, "item:tide_book", Predicates.HeldBy, "npc:chair", null, "ev:t");
        Assert.False(p.Evaluate(s));
    }
}
