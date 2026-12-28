using System.Text.RegularExpressions;
using Dm.Core.Story.Memory;

namespace Dm.Core.Story.Bible;

/// <summary>One atom of an ending predicate.</summary>
public sealed record PredicateAtom(string Kind, string Arg1, string? Arg2 = null, string? Arg3 = null);

/// <summary>
/// Endings are predicates over facts, clocks and trackers, never scripted scenes. Grammar (no parentheses;
/// "and" binds tighter than "or"):
/// <code>
/// clock(clk:x).full | secret(sec:x).revealed | thread(thr:x).resolved | thread(thr:x).failed
/// status(npc:x)=dead | fact(subject, predicate, object-or-value) | flag(name)
/// </code>
/// </summary>
public sealed class EndingPredicate
{
    /// <summary>Disjunction of conjunctions.</summary>
    public List<List<PredicateAtom>> AnyOf { get; } = new();

    private static readonly Regex Clock = new(@"^clock\(\s*([^)\s]+)\s*\)\.full$", RegexOptions.Compiled);
    private static readonly Regex Secret = new(@"^secret\(\s*([^)\s]+)\s*\)\.revealed$", RegexOptions.Compiled);
    private static readonly Regex Thread = new(@"^thread\(\s*([^)\s]+)\s*\)\.(resolved|failed)$", RegexOptions.Compiled);
    private static readonly Regex Status = new(@"^status\(\s*([^)\s]+)\s*\)\s*=\s*([a-z_]+)$", RegexOptions.Compiled);
    private static readonly Regex FactRx = new(@"^fact\(\s*([^,]+?)\s*,\s*([a-z_]+)\s*,\s*(.+?)\s*\)$", RegexOptions.Compiled);
    private static readonly Regex Flag = new(@"^flag\(\s*([a-z0-9_]+)\s*\)$", RegexOptions.Compiled);

    public static bool TryParse(string? text, out EndingPredicate predicate, out string? error)
    {
        predicate = new EndingPredicate();
        error = null;
        if (string.IsNullOrWhiteSpace(text)) { error = "empty predicate"; return false; }
        foreach (var orPart in Regex.Split(text.Trim(), @"\s+or\s+"))
        {
            var conj = new List<PredicateAtom>();
            foreach (var raw in Regex.Split(orPart, @"\s+and\s+"))
            {
                string a = raw.Trim();
                Match m;
                if ((m = Clock.Match(a)).Success) conj.Add(new PredicateAtom("clock_full", m.Groups[1].Value));
                else if ((m = Secret.Match(a)).Success) conj.Add(new PredicateAtom("secret_revealed", m.Groups[1].Value));
                else if ((m = Thread.Match(a)).Success) conj.Add(new PredicateAtom("thread_" + m.Groups[2].Value, m.Groups[1].Value));
                else if ((m = Status.Match(a)).Success) conj.Add(new PredicateAtom("status", m.Groups[1].Value, m.Groups[2].Value));
                else if ((m = FactRx.Match(a)).Success) conj.Add(new PredicateAtom("fact", m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value));
                else if ((m = Flag.Match(a)).Success) conj.Add(new PredicateAtom("flag", m.Groups[1].Value));
                else { error = $"cannot parse '{a}'"; return false; }
            }
            predicate.AnyOf.Add(conj);
        }
        return true;
    }

    public IEnumerable<PredicateAtom> Atoms() => AnyOf.SelectMany(c => c);

    public bool Evaluate(StoryState state) => AnyOf.Any(conj => conj.All(a => EvaluateAtom(a, state)));

    private static bool EvaluateAtom(PredicateAtom a, StoryState s) => a.Kind switch
    {
        "clock_full" => s.Trackers.Clock(a.Arg1)?.IsFull ?? false,
        "secret_revealed" => s.Trackers.Secret(a.Arg1)?.Revealed ?? false,
        "thread_resolved" => s.Trackers.Thread(a.Arg1)?.Status == ThreadStatus.Resolved,
        "thread_failed" => s.Trackers.Thread(a.Arg1)?.Status == ThreadStatus.Failed,
        "status" => string.Equals(s.Facts.LiveValue(a.Arg1, Predicates.Status), a.Arg2, StringComparison.OrdinalIgnoreCase),
        "fact" => s.Facts.Facts.Any(f => f.IsLive && f.Kind == FactKind.Truth && f.Subject == a.Arg1 && f.Predicate == a.Arg2
                                         && string.Equals(f.ObjectOrValue, a.Arg3, StringComparison.OrdinalIgnoreCase)),
        "flag" => s.Flags.Contains(a.Arg1),
        _ => false,
    };
}
