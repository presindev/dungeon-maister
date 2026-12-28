using Dm.Core.Common;
using Dm.Core.Story;
using Dm.Core.Story.Bible;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Tests.Story;

/// <summary>The sample adventure, loaded and named the way the Director does it at campaign creation.</summary>
public static class Sample
{
    public static readonly string[] StatBlocks = { "commoner", "noble", "scout", "guard", "guard_captain", "tough", "bandit", "giant_rat", "swarm_of_rats", "cultist" };
    public static readonly string[] LocationKinds = OracleTables.DefaultLocationKinds.ToArray();

    private static readonly Lazy<NamePack> LazyNames = new(() => NamePack.LoadFromDirectory(TestPaths.NamesDir));
    private static readonly Lazy<OracleTables> LazyTables = new(() => OracleTables.LoadFromDirectory(TestPaths.OracleDir));
    private static readonly Lazy<string> NamedJson = new(() => Json.Serialize(Name(Draft(), new NameRegistry()).Bible));

    public static NamePack Names => LazyNames.Value;
    public static OracleTables Tables => LazyTables.Value;
    public static PredicateCatalog Predicates() => PredicateCatalog.Load(Path.Combine(TestPaths.OracleDir, "fact-predicates.json"));
    public static OracleHand Hand() => Json.Deserialize<OracleHand>(File.ReadAllText(Path.Combine(TestPaths.FixturesDir, "sample-hand.json")));
    public static AdventureBible Draft() => Json.Deserialize<AdventureBible>(File.ReadAllText(TestPaths.SampleBiblePath));

    public static NamingResult Name(AdventureBible draft, NameRegistry registry, string seed = "sample-seed") =>
        BibleNaming.Apply(draft, new NameGenerator(Names), Rng.FromSeed(seed, "names"), registry);

    /// <summary>A fresh copy of the named sample bible (same names every time).</summary>
    public static AdventureBible Named() => Json.Deserialize<AdventureBible>(NamedJson.Value);

    public static BibleValidationOptions Options(BibleStage stage = BibleStage.Named) =>
        new() { Stage = stage, Hand = Hand(), BanList = Names.BanList };

    public static BibleReport Validate(AdventureBible bible, BibleStage stage = BibleStage.Named) =>
        BibleValidator.Validate(bible, StatBlocks, LocationKinds, Options(stage));

    public static readonly PartyMember[] Party =
    {
        new() { Id = "pc:juno", Name = "Juno", OneLine = "a ferry-hand turned sellsword (fighter 1)" },
        new() { Id = "pc:brannoc", Name = "Brannoc", OneLine = "a hedge scholar with a borrowed spellbook (wizard 1)" },
    };

    /// <summary>The campaign state right after creation, with the opening scene begun on the quay.</summary>
    public static StoryState State(bool beginScene = true)
    {
        var registry = new NameRegistry();
        var named = Name(Draft(), registry).Bible;
        var state = StoryBootstrap.Create(Hand(), named, Predicates(), registry, Party, Tables.Cultures.Select(c => c.Name));
        if (beginScene)
            state.BeginScene(named.StartLocationId, named.Opening.PresentNpcIds.Concat(Party.Select(p => p.Id)), worldMinutes: 10 * 60, eventSeq: 1, eventId: "ev:0001");
        return state;
    }
}
