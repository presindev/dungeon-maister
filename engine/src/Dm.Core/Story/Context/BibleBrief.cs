using System.Text;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Context;

/// <summary>The L1 text: the slow-changing campaign brief that sits in the cached prefix of every DM call.</summary>
public static class BibleBrief
{
    /// <param name="dmOnly">Include DM truths and the secrets index. False gives the party-safe brief (recaps, player-facing tasks).</param>
    public static string Render(StoryState s, bool dmOnly, int tokenBudget, List<TrimRecord>? trimmed = null)
    {
        var cards = new CardRenderer(s);
        var blocks = new List<(string Name, string Text, bool Required)>();
        var b = s.Bible;

        var head = new StringBuilder();
        if (dmOnly && b.Form is { } form) head.Append("kind of game: ").Append(form.Name).Append(" — the player is here to ").Append(form.Text).Append(". How to run it: ").Append(form.Play).Append('\n');
        head.Append("premise: ").Append(b.Premise.Hook).Append('\n');
        head.Append("central question: ").Append(b.Premise.CentralQuestion).Append('\n');
        head.Append("stakes: ").Append(b.Premise.Stakes).Append('\n');
        head.Append("tone: ").Append(string.Join(", ", b.Tone)).Append(b.Theme.Length > 0 ? " · theme: " + b.Theme : "").Append('\n');
        if (b.Pillars.Count > 0) head.Append("pillars: ").Append(string.Join(" | ", b.Pillars)).Append('\n');
        if (dmOnly && s.Hand.Constraints.Count > 0) head.Append("constraints: ").Append(string.Join(" | ", s.Hand.Constraints.Select(c => c.Text))).Append('\n');
        blocks.Add(("head", head.ToString(), true));

        if (s.Party.Count > 0)
            blocks.Add(("party", "party:\n" + string.Join('\n', s.Party.Select(p => $"- {p.Name} [{p.Id}]{(p.OneLine.Length > 0 ? " — " + p.OneLine : "")}")) + "\n", true));

        var fac = new StringBuilder("factions:\n");
        foreach (var f in b.Factions)
        {
            if (!dmOnly && !(s.Register.Get(f.Id)?.KnownToParty ?? false)) continue;
            fac.Append("- ").Append(f.Name).Append(" [").Append(f.Id).Append("]");
            if (dmOnly) fac.Append(" wants ").Append(f.Goal).Append("; by ").Append(f.Method);
            else if (f.OneLine.Length > 0) fac.Append(" — ").Append(f.OneLine);
            if (dmOnly && s.Relationships.Find(f.Id) is { } r) fac.Append("; ").Append(r.Attitude.ToString().ToLowerInvariant()).Append(" to the party");
            fac.Append('\n');
        }
        if (fac.Length > "factions:\n".Length) blocks.Add(("factions", fac.ToString(), true));

        if (dmOnly && s.Trackers.Clocks.Count > 0)
        {
            var sb = new StringBuilder("clocks:\n");
            foreach (var c in s.Trackers.Clocks)
                sb.Append("- ").Append(c.Name).Append(" [").Append(c.Id).Append("] ").Append(c.Filled).Append('/').Append(c.Segments)
                    .Append(c.NextPortent is { } next ? (s.Transcript.AlreadyTold(next) is null ? " — next: " : " — next (word of it is already out): ") + next : " — FULL: " + c.ConsequenceAtFull).Append('\n');
            blocks.Add(("clocks", sb.ToString(), true));
        }

        var open = s.Trackers.Threads.Where(t => t.IsOpen && (dmOnly || t.KnownToParty)).ToList();
        if (open.Count > 0)
        {
            var sb = new StringBuilder("open threads:\n");
            foreach (var t in open) sb.Append("- ").Append(t.Title).Append(" [").Append(t.Id).Append("] ").Append(t.Status.ToString().ToLowerInvariant()).Append(", last touched scene ").Append(t.LastTouchedScene).Append('\n');
            blocks.Add(("threads", sb.ToString(), true));
        }

        var canon = new StringBuilder("established canon:\n");
        foreach (var t in b.Truths)
        {
            var f = s.Facts.Get(t.Id);
            if (f is null || !f.IsLive) continue;
            if (!dmOnly && !f.PartyKnows()) continue;
            canon.Append("- ").Append(f.Text ?? f.Value).Append(f.PartyKnows() ? "" : " (DM-only)").Append(" [").Append(f.Id).Append("]\n");
        }
        blocks.Add(("canon", canon.ToString(), false));

        if (dmOnly && s.Trackers.Secrets.Count > 0)
        {
            var sb = new StringBuilder("secrets index (DM-ONLY — never narrate without reveal_secret):\n");
            foreach (var sec in s.Trackers.Secrets.OrderByDescending(x => x.Importance))
            {
                sb.Append("- [").Append(sec.Id).Append("] ").Append(sec.Text);
                sb.Append(sec.Revealed ? " (revealed)" : $" (party: {sec.PartyKnows.ToString().ToLowerInvariant()}; known by: {(sec.KnownBy.Count == 0 ? "nobody" : string.Join(", ", sec.KnownBy.Select(cards.Name)))})");
                sb.Append('\n');
            }
            blocks.Add(("secrets", sb.ToString(), false));
        }

        // Required blocks always go in; optional ones are truncated line by line from the end when over budget.
        var outSb = new StringBuilder();
        int used = 0;
        foreach (var (_, text, required) in blocks.Where(x => x.Required))
        {
            outSb.Append(text);
            used += TextNorm.EstimateTokens(text);
        }
        foreach (var (name, text, _) in blocks.Where(x => !x.Required))
        {
            int cost = TextNorm.EstimateTokens(text);
            if (used + cost <= tokenBudget) { outSb.Append(text); used += cost; continue; }
            var lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            int kept = 0;
            var partial = new StringBuilder();
            foreach (var line in lines)
            {
                int lineCost = TextNorm.EstimateTokens(line) + 1;
                if (used + lineCost > tokenBudget) break;
                partial.Append(line).Append('\n');
                used += lineCost;
                kept++;
            }
            if (kept > 1) outSb.Append(partial);
            trimmed?.Add(new TrimRecord { Id = name, Layer = Layers.Brief, Action = "truncated", Reason = $"brief budget {tokenBudget}: kept {Math.Max(0, kept - 1)} of {lines.Length - 1} lines" });
        }
        return outSb.ToString().TrimEnd();
    }
}
