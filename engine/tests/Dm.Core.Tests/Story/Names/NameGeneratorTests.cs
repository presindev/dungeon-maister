using System.Text.RegularExpressions;
using Dm.Core.Common;
using Dm.Core.Story.Names;

namespace Dm.Core.Tests.Story.Names;

public class NameGeneratorTests
{
    internal static readonly Lazy<NamePack> SharedPack = new(() => NamePack.LoadFromDirectory(TestPaths.NamesDir));
    private static NamePack Pack => SharedPack.Value;
    private static NameGenerator Gen => new(Pack);
    private static readonly NameKind[] Kinds = Enum.GetValues<NameKind>();

    public static IEnumerable<object[]> CultureIds() =>
        NamePack.LoadFromDirectory(TestPaths.NamesDir).CultureIds.Select(c => new object[] { c });

    [Fact]
    public void Pack_has_six_to_eight_cultures_and_the_banlist()
    {
        Assert.InRange(Pack.CultureIds.Count, 6, 8);
        Assert.Equal(Pack.CultureIds.OrderBy(x => x, StringComparer.Ordinal), Pack.CultureIds);
        Assert.Equal("banlist_v1", Pack.BanList.Version);
    }

    [Fact]
    public void Same_seed_gives_same_names()
    {
        var a = MintMany(new Rng(123), 300);
        var b = MintMany(new Rng(123), 300);
        Assert.Equal(a, b);
        Assert.NotEqual(a, MintMany(new Rng(124), 300));
    }

    private static List<string> MintMany(Rng rng, int n)
    {
        var gen = Gen; var reg = new NameRegistry(); var list = new List<string>();
        for (int i = 0; i < n; i++)
        {
            var req = new NameRequest(Kinds[i % Kinds.Length], Pack.CultureIds[i % Pack.CultureIds.Count]);
            var m = gen.Mint(req, rng, reg);
            list.Add($"{m.Kind}|{m.Culture}|{m.Full}|{m.Short}");
        }
        return list;
    }

    [Fact]
    public void Ten_thousand_draws_contain_no_banned_token()
    {
        var gen = Gen; var rng = new Rng(2026); var reg = new NameRegistry();
        string[] hints = { null!, "village", "ruin", "swamp", "guild", "cult", "militia" };
        var offenders = new List<string>();
        for (int i = 0; i < 10_000; i++)
        {
            if (i % 350 == 0) reg = new NameRegistry(); // a fresh world now and then
            var req = new NameRequest(Kinds[i % Kinds.Length], Pack.CultureIds[(i / Kinds.Length) % Pack.CultureIds.Count],
                hint: hints[(i / 35) % hints.Length]);
            var m = gen.Mint(req, rng, reg);
            Assert.False(string.IsNullOrWhiteSpace(m.Full));
            foreach (var v in Pack.BanList.FindViolations(m.Full)) offenders.Add($"{m.Full}: {v}");
            foreach (var v in Pack.BanList.FindViolations(m.Short)) offenders.Add($"{m.Short}: {v}");
        }
        Assert.True(offenders.Count == 0, string.Join("\n", offenders.Take(20)));
    }

    [Fact]
    public void Names_are_unique_within_a_world()
    {
        var gen = Gen; var rng = new Rng(5); var reg = new NameRegistry();
        var full = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < 1500; i++)
        {
            var m = gen.Mint(new NameRequest(Kinds[i % Kinds.Length], Pack.CultureIds[i % Pack.CultureIds.Count]), rng, reg);
            Assert.True(full.Add(m.Full), $"duplicate {m.Full}");
            Assert.True(reg.IsUsed(m.Full));
        }
    }

    [Theory]
    [MemberData(nameof(CultureIds))]
    public void Given_names_are_distinct_for_a_campaign_sized_cast(string culture)
    {
        var gen = Gen; var rng = new Rng(77); var reg = new NameRegistry();
        var given = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < 120; i++)
        {
            var m = gen.Mint(new NameRequest(NameKind.Person, culture), rng, reg);
            Assert.True(given.Add(m.Short), $"given name {m.Short} minted twice ({m.Full})");
            Assert.StartsWith(m.Short + " ", m.Full);
        }
    }

    [Fact]
    public void Exhausted_space_still_returns_unique_names()
    {
        // One tiny culture: 2 given names x 1 family name.
        var tiny = new CultureNamePack
        {
            Culture = "tiny",
            Lists = { ["g"] = new() { "abo", "ube" }, ["f"] = new() { "tok" }, ["w"] = new() { "lamp" } },
            Patterns =
            {
                ["given_f"] = new() { "{g}" }, ["given_m"] = new() { "{g}" }, ["family"] = new() { "{f}" },
                ["place"] = new() { "{f}{g}" }, ["tavern"] = new() { "the {w}" }, ["shop"] = new() { "{w} shop" }, ["faction"] = new() { "the {w} band" },
            },
        };
        var gen = new NameGenerator(new NamePack(new[] { tiny }, BanList.Empty));
        var rng = new Rng(1); var reg = new NameRegistry();
        var names = Enumerable.Range(0, 8).Select(_ => gen.Mint(new NameRequest(NameKind.Person, "tiny"), rng, reg).Full).ToList();
        Assert.Equal(8, names.Distinct().Count());
        Assert.Contains("Abo Tok", names);
        Assert.Contains("Ube Tok", names);
        Assert.Contains(names, n => n.EndsWith(" II"));
        var taverns = Enumerable.Range(0, 3).Select(_ => gen.Mint(new NameRequest(NameKind.Tavern, "tiny"), rng, reg)).ToList();
        Assert.Equal(new[] { "The Lamp", "The Lamp II", "The Lamp III" }, taverns.Select(t => t.Full).ToArray());
        Assert.Equal("Lamp", taverns[0].Short);
    }

    // Independent restatement of the rule, so a regression in NameText.IsPronounceable is caught too.
    private static readonly HashSet<string> AllowedClusters = new()
    {
        "str", "thr", "shr", "sch", "spr", "scr", "ndr", "ntr", "mbr", "mpl", "ngl", "ngr", "nth", "rth", "lth",
        "rch", "tch", "ght", "ndl", "rst", "rsh", "nch", "ldr", "rdl", "ckl", "nsh", "rnh", "ndw", "rnw", "rdw",
        "ldw", "tht", "thw", "rnf", "ndf", "ckw", "ckf", "ckh", "rks", "sth", "rsk", "lkh",
    };

    private static string? PronounceProblem(string name)
    {
        foreach (Match w in Regex.Matches(name.ToLowerInvariant(), "[a-z]+"))
        {
            string word = w.Value;
            if (word.Length is < 2 or > 16) return $"length of '{word}'";
            if (Regex.IsMatch(word, @"(.)\1\1")) return $"triple letter in '{word}'";
            if (!Regex.IsMatch(word, "[aeiouy]")) return $"no vowel in '{word}'";
            if (Regex.IsMatch(word, "[aeiouy]{4}")) return $"four vowels in '{word}'";
            foreach (Match c in Regex.Matches(word, "[^aeiouy]{3,}"))
                if (c.Length > 3 || !AllowedClusters.Contains(c.Value)) return $"cluster '{c.Value}' in '{word}'";
        }
        return null;
    }

    [Theory]
    [MemberData(nameof(CultureIds))]
    public void Person_and_place_names_are_pronounceable(string culture)
    {
        var gen = Gen; var rng = new Rng(31337); var reg = new NameRegistry();
        for (int i = 0; i < 600; i++)
        {
            var kind = i % 3 == 0 ? NameKind.Place : NameKind.Person;
            var m = gen.Mint(new NameRequest(kind, culture, i % 2 == 0 ? "f" : "m"), rng, reg);
            if (m.Full.EndsWith(" II") || Regex.IsMatch(m.Full, " [IVXLC]+$")) continue; // numbered overflow of a small place space
            Assert.True(PronounceProblem(m.Full) is null, $"{m.Full}: {PronounceProblem(m.Full)}");
            Assert.True(NameText.IsPronounceable(m.Full));
            Assert.Matches(@"^[\p{Lu}]", m.Short);
            Assert.InRange(m.Full.Length, 4, 40);
            Assert.DoesNotMatch(@"[{}@_]", m.Full);
            if (kind == NameKind.Person) Assert.InRange(m.Short.Length, 3, 12);
        }
    }

    [Theory]
    [InlineData("Kelvaanen", true)]
    [InlineData("Candlewright", true)]
    [InlineData("yn Tazem", true)]
    [InlineData("Brakkdun", false)]   // kkd
    [InlineData("Aaalto", false)]     // triple letter
    [InlineData("Xqtlr", false)]      // no vowel, long cluster
    [InlineData("Maoeia", false)]     // five vowels running
    [InlineData("Q", false)]
    public void Pronounceability_rule(string name, bool ok)
    {
        Assert.Equal(ok, NameText.IsPronounceable(name));
        Assert.Equal(ok, PronounceProblem(name) is null);
    }

    private static Dictionary<string, double> BigramProfile(string culture)
    {
        var gen = Gen; var rng = new Rng(4242); var reg = new NameRegistry();
        var counts = new Dictionary<string, double>();
        double total = 0;
        for (int i = 0; i < 400; i++)
        {
            string name = "^" + gen.Mint(new NameRequest(NameKind.Person, culture), rng, reg).Full.ToLowerInvariant().Replace(" ", "$^") + "$";
            for (int k = 0; k + 1 < name.Length; k++)
            {
                string bg = name.Substring(k, 2);
                counts[bg] = counts.GetValueOrDefault(bg) + 1;
                total++;
            }
        }
        foreach (string k in counts.Keys.ToList()) counts[k] /= total;
        return counts;
    }

    private static double Cosine(Dictionary<string, double> a, Dictionary<string, double> b)
    {
        double dot = 0, na = 0, nb = 0;
        foreach (var (k, v) in a) { na += v * v; if (b.TryGetValue(k, out double w)) dot += v * w; }
        foreach (double v in b.Values) nb += v * v;
        return dot / Math.Sqrt(na * nb);
    }

    private const double MaxCrossCultureSimilarity = 0.75;

    [Fact]
    public void Cultures_sound_different_from_each_other()
    {
        var profiles = Pack.CultureIds.ToDictionary(c => c, BigramProfile);
        var sims = new List<(string Pair, double Sim)>();
        foreach (string a in Pack.CultureIds)
            foreach (string b in Pack.CultureIds)
                if (string.CompareOrdinal(a, b) < 0) sims.Add(($"{a}/{b}", Cosine(profiles[a], profiles[b])));
        string report = string.Join(", ", sims.OrderByDescending(x => x.Sim).Select(x => $"{x.Pair} {x.Sim:0.00}"));
        // Same-culture samples score above 0.99; every cross-culture pair must be far below that.
        Assert.True(sims.Max(x => x.Sim) < MaxCrossCultureSimilarity, report);
        Assert.True(sims.Average(x => x.Sim) < 0.55, report);
        // And a culture resembles itself across different seeds.
        Assert.True(Cosine(profiles[Pack.CultureIds[0]], BigramProfile(Pack.CultureIds[0])) > 0.99);
    }

    [Fact]
    public void Cultures_do_not_share_person_names()
    {
        var gen = Gen;
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string c in Pack.CultureIds)
        {
            var rng = new Rng(9); var reg = new NameRegistry();
            for (int i = 0; i < 150; i++)
            {
                string g = gen.Mint(new NameRequest(NameKind.Person, c), rng, reg).Short;
                Assert.False(seen.TryGetValue(g, out string? other) && other != c, $"{g} minted by both {c} and {other}");
                seen[g] = c;
            }
        }
    }

    [Fact]
    public void Unknown_culture_falls_back_to_the_first_culture()
    {
        var gen = Gen;
        string first = Pack.CultureIds[0];
        Assert.Equal(first, gen.ResolveCulture("martian"));
        Assert.Equal(first, gen.ResolveCulture(null));
        var a = gen.Mint(new NameRequest(NameKind.Person, "martian"), new Rng(6), new NameRegistry());
        var b = gen.Mint(new NameRequest(NameKind.Person, first), new Rng(6), new NameRegistry());
        Assert.Equal(first, a.Culture);
        Assert.Equal(b.Full, a.Full);
    }

    [Fact]
    public void Gender_request_is_honoured_and_optional()
    {
        var gen = Gen;
        var f = gen.Mint(new NameRequest(NameKind.Person, "ostrel", "f"), new Rng(1), new NameRegistry());
        var m = gen.Mint(new NameRequest(NameKind.Person, "ostrel", "m"), new Rng(1), new NameRegistry());
        Assert.NotEqual(f.Short, m.Short);
        var fEnds = Pack.Culture("ostrel").Lists["f_end"];
        var mEnds = Pack.Culture("ostrel").Lists["m_end"];
        Assert.Contains(fEnds, e => f.Short.EndsWith(e));
        Assert.Contains(mEnds, e => m.Short.EndsWith(e));
        Assert.False(string.IsNullOrEmpty(gen.Mint(new NameRequest(NameKind.Person, "ostrel"), new Rng(1), new NameRegistry()).Full));
    }

    [Fact]
    public void Kinds_have_their_shapes()
    {
        var gen = Gen; var rng = new Rng(808); var reg = new NameRegistry();
        foreach (string c in Pack.CultureIds)
        {
            var person = gen.Mint(new NameRequest(NameKind.Person, c), rng, reg);
            Assert.True(person.Full.Split(' ').Length >= 2);
            Assert.Equal(NameKind.Person, person.Kind);
            var tavern = gen.Mint(new NameRequest(NameKind.Tavern, c), rng, reg);
            Assert.False(tavern.Short.StartsWith("The "));
            var shop = gen.Mint(new NameRequest(NameKind.Shop, c), rng, reg);
            Assert.True(shop.Full.Split(' ').Length >= 2, shop.Full);
            var guild = gen.Mint(new NameRequest(NameKind.Faction, c, hint: "guild"), rng, reg);
            var anyFaction = gen.Mint(new NameRequest(NameKind.Faction, c, hint: "no-such-hint"), rng, reg);
            Assert.NotEqual(guild.Full, anyFaction.Full);
            var place = gen.Mint(new NameRequest(NameKind.Place, c, hint: "village"), rng, reg);
            Assert.Equal(c, place.Culture);
        }
    }

    [Fact]
    public void Shops_taverns_and_factions_never_have_triple_letters_or_template_residue()
    {
        var gen = Gen; var rng = new Rng(64); var reg = new NameRegistry();
        var kinds = new[] { NameKind.Tavern, NameKind.Shop, NameKind.Faction };
        for (int i = 0; i < 3000; i++)
        {
            if (i % 300 == 0) reg = new NameRegistry();
            var m = gen.Mint(new NameRequest(kinds[i % 3], Pack.CultureIds[i % Pack.CultureIds.Count]), rng, reg);
            Assert.DoesNotMatch(@"(\p{L})\1\1", m.Full.ToLowerInvariant());
            Assert.DoesNotMatch(@"[{}@_]|  ", m.Full);
            Assert.Matches(@"^\p{Lu}", m.Full);
            Assert.InRange(m.Full.Length, 5, 40);
        }
    }

    [Fact]
    public void Lower_words_stay_lower_inside_names()
    {
        var gen = Gen; var rng = new Rng(17); var reg = new NameRegistry();
        for (int i = 0; i < 40; i++)
        {
            var p = gen.Mint(new NameRequest(NameKind.Person, "ysmai"), rng, reg);
            Assert.Matches(@"^\p{Lu}\p{Ll}+ yn \p{Lu}\p{Ll}+$", p.Full);
            var t = gen.Mint(new NameRequest(NameKind.Tavern, "pellish"), rng, reg);
            Assert.DoesNotMatch(@" (And|Of|The) ", t.Full);
            Assert.Matches(@"^\p{Lu}", t.Full);
        }
    }

    [Fact]
    public void Registry_round_trips_and_blocks_reuse()
    {
        var gen = Gen; var rng = new Rng(55); var reg = new NameRegistry();
        var first = gen.Mint(new NameRequest(NameKind.Person, "karruk"), rng, reg);
        Assert.False(reg.Reserve(first.Full));
        Assert.True(reg.IsUsed(first.Full.ToUpperInvariant()));
        Assert.True(reg.IsGivenUsed(first.Short));
        Assert.True(reg.Reserve("Señora Añil"));
        Assert.True(reg.IsUsed("senora anil"));

        var back = Json.Deserialize<NameRegistry>(Json.Serialize(reg));
        Assert.True(back.IsUsed(first.Full));
        Assert.True(back.IsGivenUsed(first.Short));
        Assert.Equal(Json.Serialize(reg), Json.Serialize(back));

        // Continuing from the restored registry and a cloned rng gives the same next name.
        var rng2 = rng.Clone();
        Assert.Equal(gen.Mint(new NameRequest(NameKind.Person, "karruk"), rng, reg).Full,
            gen.Mint(new NameRequest(NameKind.Person, "karruk"), rng2, back).Full);
    }

    [Fact]
    public void A_reserved_name_is_never_minted()
    {
        var gen = Gen;
        var probe = gen.Mint(new NameRequest(NameKind.Place, "oloa"), new Rng(3), new NameRegistry());
        var reg = new NameRegistry();
        reg.Reserve(probe.Full);
        var second = gen.Mint(new NameRequest(NameKind.Place, "oloa"), new Rng(3), reg);
        Assert.NotEqual(probe.Full, second.Full);
    }

    [Fact]
    public void Request_and_minted_name_serialise_in_snake_case()
    {
        string json = Json.Serialize(new NameRequest(NameKind.Tavern, "pellish", hint: "dockside"));
        Assert.Contains("\"kind\":\"tavern\"", json);
        var back = Json.Deserialize<NameRequest>(json);
        Assert.Equal(NameKind.Tavern, back.Kind);
        Assert.Equal("dockside", back.Hint);
    }
}

public class NamePackValidationTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "dm-names-" + Guid.NewGuid().ToString("N"));

    public NamePackValidationTests()
    {
        Directory.CreateDirectory(_dir);
        foreach (string f in Directory.GetFiles(TestPaths.NamesDir, "*.json"))
            File.Copy(f, Path.Combine(_dir, Path.GetFileName(f)));
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void Copy_of_the_pack_loads()
    {
        Assert.InRange(NamePack.LoadFromDirectory(_dir).CultureIds.Count, 6, 8);
    }

    [Fact]
    public void Missing_banlist_is_an_error()
    {
        File.Delete(Path.Combine(_dir, "banlist.json"));
        var ex = Assert.Throws<NameDataException>(() => NamePack.LoadFromDirectory(_dir));
        Assert.Contains(ex.Problems, p => p.Contains("banlist.json"));
    }

    [Fact]
    public void Unknown_list_and_missing_pattern_are_reported_together()
    {
        string p = Path.Combine(_dir, "oloa.json");
        File.WriteAllText(p, File.ReadAllText(p).Replace("\"{boat}\"", "\"{canoe}\"").Replace("\"tavern\":", "\"taverna\":"));
        var ex = Assert.Throws<NameDataException>(() => NamePack.LoadFromDirectory(_dir));
        Assert.Contains(ex.Problems, x => x.Contains("unknown list 'canoe'"));
        Assert.Contains(ex.Problems, x => x.Contains("required pattern 'tavern'"));
    }

    [Fact]
    public void File_name_must_match_culture_id()
    {
        File.Move(Path.Combine(_dir, "qeth.json"), Path.Combine(_dir, "qethh.json"));
        var ex = Assert.Throws<NameDataException>(() => NamePack.LoadFromDirectory(_dir));
        Assert.Contains(ex.Problems, x => x.Contains("does not match the file name"));
    }
}
