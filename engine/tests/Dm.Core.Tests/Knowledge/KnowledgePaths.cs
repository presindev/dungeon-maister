using Dm.Core.Knowledge;

namespace Dm.Core.Tests.Knowledge;

/// <summary>Locates the repository's knowledge directory and shares one loaded library between tests.</summary>
public static class KnowledgePaths
{
    private static readonly Lazy<string> Root = new(() =>
    {
        var env = Environment.GetEnvironmentVariable("DM_REPO_ROOT");
        if (!string.IsNullOrEmpty(env) && Directory.Exists(Path.Combine(env, "knowledge"))) return env;
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "engine", "Dm.sln"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Repository root (engine/Dm.sln) not found above " + AppContext.BaseDirectory);
    });

    private static readonly Lazy<RuleLibrary> Shared = new(() => RuleLibrary.Load(KnowledgeDir));

    public static string RepoRoot => Root.Value;
    public static string KnowledgeDir => Path.Combine(RepoRoot, "knowledge");
    public static RuleLibrary Library => Shared.Value;
}
