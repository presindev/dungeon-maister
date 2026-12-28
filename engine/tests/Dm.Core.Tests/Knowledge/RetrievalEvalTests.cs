using System.Globalization;
using System.Text;
using System.Text.Json;
using Dm.Core.Knowledge;
using Xunit.Abstractions;

namespace Dm.Core.Tests.Knowledge;

/// <summary>
/// Retrieval recall on the community-sourced rules questions (evals/rules-questions-research.json) against
/// builder-authored gold card ids (knowledge/rules/eval/retrieval-gold.json). Neither is expert material.
/// The dev split runs always and guards against regressions. The heldout split runs only when
/// DM_EVAL_HELDOUT=1, so that it is not looked at while tuning; its numbers are recorded in knowledge/rules/EVAL.md.
/// </summary>
public class RetrievalEvalTests(ITestOutputHelper output)
{
    private sealed record Case(string Id, string Question, string Context, string[] Intents, string[] Tags, string[] GoldCards, string[] GoldSections);

    public sealed record Result(int Cases, int CasesWithCards, int GoldCards, int FoundCards, int FullHits, int SectionCases, int SectionHits, double MeanTokens);

    private static string[] Arr(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) ? v.EnumerateArray().Select(x => x.GetString()!).ToArray() : [];

    private static List<Case> LoadCases(string split)
    {
        var root = KnowledgePaths.RepoRoot;
        using var questions = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "evals", "rules-questions-research.json")));
        using var gold = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "knowledge", "rules", "eval", "retrieval-gold.json")));
        var byId = questions.RootElement.GetProperty("questions").EnumerateArray().ToDictionary(q => q.GetProperty("id").GetString()!);
        var cases = new List<Case>();
        foreach (var g in gold.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (g.GetProperty("split").GetString() != split) continue;
            var id = g.GetProperty("question_id").GetString()!;
            var q = byId[id];
            // The gold file must not move a question between splits.
            Assert.Equal(split, q.GetProperty("split").GetString());
            cases.Add(new Case(id, q.GetProperty("question").GetString()!, q.GetProperty("context").GetString() ?? "",
                Arr(g, "intents"), Arr(g, "scene_tags"), Arr(g, "gold_cards"), Arr(g, "gold_sections")));
        }
        return cases;
    }

    private Result Run(string split, bool withIntents, int budget)
    {
        var lib = KnowledgePaths.Library;
        var retriever = new RuleRetriever(lib);
        var cases = LoadCases(split);
        int gold = 0, found = 0, full = 0, withCards = 0, secCases = 0, secHits = 0;
        double tokens = 0;
        var log = new StringBuilder();
        foreach (var c in cases)
        {
            var text = c.Question + " " + c.Context;
            var sel = retriever.Select(new RuleQuery
            {
                Intents = withIntents ? c.Intents : ["ask_rule"],
                SceneTags = withIntents ? c.Tags : [],
                Text = text,
                TokenBudget = budget,
            });
            var ids = sel.Cards.Select(x => x.Card.Id).ToHashSet();
            tokens += sel.TokensUsed;
            if (c.GoldCards.Length > 0)
            {
                foreach (var g in c.GoldCards) Assert.True(lib.Cards.ContainsKey(g), $"gold names unknown card {g}");
                var hit = c.GoldCards.Count(ids.Contains);
                withCards++;
                gold += c.GoldCards.Length;
                found += hit;
                if (hit == c.GoldCards.Length) full++;
                log.AppendLine(CultureInfo.InvariantCulture,
                    $"  {c.Id} {hit}/{c.GoldCards.Length} tokens={sel.TokensUsed} missing=[{string.Join(", ", c.GoldCards.Where(g => !ids.Contains(g)).Select(g => g[7..]))}] got=[{string.Join(", ", sel.Cards.Select(x => x.Card.Id[7..]))}]");
            }
            if (c.GoldSections.Length > 0)
            {
                secCases++;
                var hits = lib.Search(text, 5).Select(h => h.Id).ToHashSet();
                var ok = c.GoldSections.All(hits.Contains);
                if (ok) secHits++;
                log.AppendLine(CultureInfo.InvariantCulture, $"  {c.Id} section search top-5 {(ok ? "hit" : "MISS")} for [{string.Join(", ", c.GoldSections)}]");
            }
        }
        var r = new Result(cases.Count, withCards, gold, found, full, secCases, secHits, cases.Count == 0 ? 0 : tokens / cases.Count);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"EVAL split={split} mode={(withIntents ? "intents+text" : "text-only")} budget={budget}: cases={r.Cases} recall={r.FoundCards}/{r.GoldCards} ({(r.GoldCards == 0 ? 0 : 100.0 * r.FoundCards / r.GoldCards):F1}%) all-gold={r.FullHits}/{r.CasesWithCards} sections={r.SectionHits}/{r.SectionCases} mean-tokens={r.MeanTokens:F0}"));
        output.WriteLine(log.ToString());
        return r;
    }

    [Fact]
    public void Dev_split_recall_at_budget()
    {
        var withIntents = Run("dev", withIntents: true, budget: 1600);
        var textOnly = Run("dev", withIntents: false, budget: 1600);
        Run("dev", withIntents: true, budget: 800);
        Run("dev", withIntents: false, budget: 800);

        Assert.Equal(20, withIntents.Cases);
        // Regression floors, set just under the values recorded in knowledge/rules/EVAL.md.
        Assert.True(withIntents.FoundCards >= withIntents.GoldCards * 0.90, $"intents+text recall fell: {withIntents.FoundCards}/{withIntents.GoldCards}");
        Assert.True(textOnly.FoundCards >= textOnly.GoldCards * 0.75, $"text-only recall fell: {textOnly.FoundCards}/{textOnly.GoldCards}");
    }

    [Fact]
    public void Heldout_split_recall_at_budget_reported_only()
    {
        if (Environment.GetEnvironmentVariable("DM_EVAL_HELDOUT") != "1")
        {
            output.WriteLine("heldout not run (set DM_EVAL_HELDOUT=1); see knowledge/rules/EVAL.md for the recorded run");
            return;
        }
        // No thresholds: heldout is a report, never a tuning target.
        Run("heldout", withIntents: true, budget: 1600);
        Run("heldout", withIntents: false, budget: 1600);
        Run("heldout", withIntents: true, budget: 800);
        Run("heldout", withIntents: false, budget: 800);
    }
}
