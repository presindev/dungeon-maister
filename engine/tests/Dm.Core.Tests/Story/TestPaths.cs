namespace Dm.Core.Tests.Story;

/// <summary>Locates repo-root data packs from the test binary directory.</summary>
public static class TestPaths
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "engine", "Dm.sln"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Repository root (engine/Dm.sln) not found above " + AppContext.BaseDirectory);
    });

    public static string RepoRoot => Root.Value;
    public static string WorldPack => Path.Combine(RepoRoot, "worldpack");
    public static string OracleDir => Path.Combine(WorldPack, "oracle");
    public static string NamesDir => Path.Combine(WorldPack, "names");
    public static string FixturesDir => Path.Combine(RepoRoot, "engine", "tests", "Dm.Core.Tests", "Story", "Fixtures");
    public static string SampleBiblePath => Path.Combine(FixturesDir, "sample-bible.json");
}
