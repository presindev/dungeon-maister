using System.Text;
using Dm.Core.Common;
using Dm.Core.Story.Context;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Export;

public sealed record ExportFile(string Path, string Text);

public sealed class ExportOptions
{
    public string CampaignSlug { get; set; } = "campaign";
    public string Branch { get; set; } = "main";
    public long Revision { get; set; }
    public string Rulepack { get; set; } = "";
}

/// <summary>Integrity pass over a story state: the checks the export's check.md reports.</summary>
public static class IntegrityCheck
{
    public static List<string> Run(StoryState s)
    {
        var problems = new List<string>();
        bool Resolves(string? id) =>
            id is null or Ids.Party or Ids.Everyone or StoryBootstrap.World || s.Register.Contains(id) || s.Facts.Get(id) is not null
            || s.Trackers.Promise(id) is not null || s.Trackers.Thread(id) is not null || s.Trackers.Clock(id) is not null || s.Trackers.Secret(id) is not null;

        var seen = new HashSet<string>();
        foreach (var f in s.Facts.Facts)
        {
            if (!seen.Add(f.Id)) problems.Add($"fact {f.Id}: duplicate id");
            if (string.IsNullOrWhiteSpace(f.EventId)) problems.Add($"fact {f.Id}: no committing event");
            if (s.Facts.Predicates.Find(f.Predicate) is null) problems.Add($"fact {f.Id}: predicate '{f.Predicate}' is not in the catalog");
            if (!Resolves(f.Subject)) problems.Add($"fact {f.Id}: subject '{f.Subject}' does not resolve");
            if (!Resolves(f.Object)) problems.Add($"fact {f.Id}: object '{f.Object}' does not resolve");
            if (!Resolves(f.Holder)) problems.Add($"fact {f.Id}: holder '{f.Holder}' does not resolve");
            if (f.Kind != FactKind.Truth && f.Holder is null) problems.Add($"fact {f.Id}: {f.Kind.ToString().ToLowerInvariant()} without a holder");
            foreach (var k in f.Knowers) if (!Resolves(k.EntityId)) problems.Add($"fact {f.Id}: knower '{k.EntityId}' does not resolve");
            foreach (var b in f.Basis) if (s.Facts.Get(b) is null) problems.Add($"fact {f.Id}: basis '{b}' does not resolve");
            if (f.SupersededBy is not null && s.Facts.Get(f.SupersededBy) is null) problems.Add($"fact {f.Id}: superseded_by '{f.SupersededBy}' does not resolve");
            if (f.Supersedes is not null && s.Facts.Get(f.Supersedes) is null) problems.Add($"fact {f.Id}: supersedes '{f.Supersedes}' does not resolve");
            if (f.SupersededBy is not null && f.ValidTo is null) problems.Add($"fact {f.Id}: superseded but not end-dated");
            if (f.Source == FactSources.DmProposal && f.PartyKnows() && f.Visibility == FactVisibility.Party && string.IsNullOrWhiteSpace(f.EvidenceQuote))
                problems.Add($"fact {f.Id}: party-visible DM fact without an evidence quote");
        }
        foreach (var (subject, predicate, ids) in s.Facts.FunctionalViolations())
            problems.Add($"functional predicate '{predicate}' has {ids.Count} live values for {subject}: {string.Join(", ", ids)}");

        foreach (var p in s.Trackers.Promises)
        {
            if (!Resolves(p.By) || p.By.Length == 0) problems.Add($"promise {p.Id}: promiser '{p.By}' does not resolve");
            if (!Resolves(p.To) || p.To.Length == 0) problems.Add($"promise {p.Id}: promisee '{p.To}' does not resolve");
            if (string.IsNullOrWhiteSpace(p.Terms)) problems.Add($"promise {p.Id}: no terms");
            if (p.Status == PromiseStatus.Open && !p.Due.IsSet) problems.Add($"promise {p.Id}: open without a due condition");
            if (p.Status != PromiseStatus.Open && p.ResolvedEvent is null) problems.Add($"promise {p.Id}: {p.Status.ToString().ToLowerInvariant()} without a resolving event");
            if (string.IsNullOrWhiteSpace(p.MadeAtEvent)) problems.Add($"promise {p.Id}: no event");
        }
        foreach (var t in s.Trackers.Threads)
        {
            foreach (var l in t.Linked.Concat(t.ActiveAt)) if (!Resolves(l)) problems.Add($"thread {t.Id}: link '{l}' does not resolve");
            if (!t.IsOpen && string.IsNullOrWhiteSpace(t.CloseReason)) problems.Add($"thread {t.Id}: closed without a reason");
            if (string.IsNullOrWhiteSpace(t.IntroducedEvent)) problems.Add($"thread {t.Id}: no event");
        }
        foreach (var c in s.Trackers.Clocks)
        {
            if (c.OwnerId is not null && !Resolves(c.OwnerId)) problems.Add($"clock {c.Id}: owner '{c.OwnerId}' does not resolve");
            if (c.Filled < 0 || c.Filled > c.Segments) problems.Add($"clock {c.Id}: filled {c.Filled} outside 0..{c.Segments}");
            if (c.History.Sum(h => h.Delta) > c.Filled) problems.Add($"clock {c.Id}: tick history exceeds its fill");
            if (c.History.Any(h => string.IsNullOrWhiteSpace(h.EventId))) problems.Add($"clock {c.Id}: a tick has no event");
        }
        foreach (var sec in s.Trackers.Secrets)
        {
            if (sec.TruthFactId is not null && s.Facts.Get(sec.TruthFactId) is null) problems.Add($"secret {sec.Id}: truth fact '{sec.TruthFactId}' does not resolve");
            foreach (var p in sec.PointsTo.Concat(sec.KnownBy)) if (!Resolves(p)) problems.Add($"secret {sec.Id}: '{p}' does not resolve");
            if (sec.Revealed && s.Facts.Get(sec.TruthFactId ?? "") is { } tf && !tf.PartyKnows()) problems.Add($"secret {sec.Id}: revealed but the party is not a knower of {tf.Id}");
        }
        foreach (var r in s.Relationships.Items)
        {
            if (!Resolves(r.NpcId)) problems.Add($"relationship: '{r.NpcId}' does not resolve");
            if (r.History.Any(h => string.IsNullOrWhiteSpace(h.EventId))) problems.Add($"relationship {r.NpcId}: a change has no event");
        }
        foreach (var c in s.Relationships.Companions) if (!Resolves(c.NpcId)) problems.Add($"companion '{c.NpcId}' does not resolve");
        foreach (var sum in s.Summaries.Items) if (sum.ToSeq < sum.FromSeq) problems.Add($"summary {sum.Id}: inverted event range");
        foreach (var id in s.Scene.Present) if (!Resolves(id)) problems.Add($"scene: present '{id}' does not resolve");
        return problems;
    }
}

/// <summary>
/// Writes one campaign branch as an ICM-like folder (as path/text pairs; the host puts them on disk under var/exports).
/// Generated, read-only, never imported back. It contains DM secrets and the player's text.
/// </summary>
public static class CampaignExporter
{
    public static List<ExportFile> Export(StoryState s, ExportOptions? options = null)
    {
        options ??= new ExportOptions();
        var files = new List<ExportFile>();
        var cards = new CardRenderer(s);
        string root = $"campaign-{TextNorm.Slug(options.CampaignSlug)}/{TextNorm.Slug(options.Branch)}/";
        void Put(string path, string text) => files.Add(new ExportFile(root + path, text.TrimEnd() + "\n"));

        Put("AGENTS.md",
            $"# Campaign export (read-only)\n\nGenerated from the campaign save; never edited and never imported back.\n\n" +
            $"- campaign: {s.Bible.CampaignId}\n- adventure: {s.Bible.AdventureId}\n- branch: {options.Branch}\n- revision: {options.Revision}\n- rulepack: {options.Rulepack}\n" +
            $"- oracle hand: {s.Hand.Id}\n- scene: {s.Scene.SceneId} at {WorldTime.Format(s.Scene.WorldMinutes)}\n\n" +
            "This folder contains DM secrets and the player's text. Keep it under var/ and do not commit it.\n");
        Put("CONTEXT.md",
            "# How to walk this export\n\n" +
            "- `01_bible/bible.md` — the full adventure bible (DM-only).\n- `01_bible/brief.md` — exactly the L1 brief the DM model receives.\n" +
            "- `01_bible/clocks.md` — fronts and their clocks. `01_bible/secrets/` — one file per secret (DM-only).\n" +
            "- `02_scene/current.md` — the story part of the scene card at the head revision.\n" +
            "- `03_entities/` — one card per NPC, location, item, faction, thread and promise, with the facts behind it and their event ids.\n" +
            "- `04_history/` — summaries (derived, replaceable) and the recent transcript.\n- `facts.jsonl` — every fact row, superseded ones included.\n" +
            "- `check.md` — first line `pass` or `fail: <why>`.\n\n" +
            "When the DM contradicts itself, first ask: was the fact in the context? Compare the turn manifest with the cards here.\n");

        // 01_bible
        Put("01_bible/bible.md", BibleMarkdown(s));
        Put("01_bible/brief.md", BibleBrief.Render(s, dmOnly: true, tokenBudget: int.MaxValue));
        var clocks = new StringBuilder("# Clocks\n\n");
        foreach (var c in s.Trackers.Clocks) clocks.Append(cards.Full(c.Id)).Append("\n\n");
        Put("01_bible/clocks.md", clocks.ToString());
        foreach (var sec in s.Trackers.Secrets)
            Put($"01_bible/secrets/{Ids.FileSafe(sec.Id)}.md", "<!-- DM-ONLY -->\n" + Frontmatter(("id", sec.Id), ("kind", "secret"), ("importance", sec.Importance.ToString()),
                ("party_knows", sec.PartyKnows.ToString().ToLowerInvariant()), ("revealed_at_event", sec.RevealedAtEvent ?? "")) + cards.Full(sec.Id));

        // 02_scene
        var scene = ContextAssembler.Assemble(s, new ContextRequest { Task = ContextTask.OpenScene });
        Put("02_scene/current.md", scene.Section(Layers.SceneStory));

        // 03_entities
        var index = new StringBuilder("# Entities\n\n");
        foreach (var e in s.Register.Entities.OrderBy(e => e.Kind, StringComparer.Ordinal).ThenBy(e => e.Id, StringComparer.Ordinal))
        {
            string? folder = e.Kind switch
            {
                EntityKinds.Npc => "npcs", EntityKinds.Pc => "party", EntityKinds.Location => "locations", EntityKinds.Item => "items", EntityKinds.Faction => "factions",
                EntityKinds.Thread => "threads", EntityKinds.Promise => "promises", _ => null,
            };
            if (folder is null) continue;
            string status = e.Kind switch
            {
                EntityKinds.Thread => s.Trackers.Thread(e.Id)?.Status.ToString().ToLowerInvariant() ?? "",
                EntityKinds.Promise => s.Trackers.Promise(e.Id)?.Status.ToString().ToLowerInvariant() ?? "",
                _ => s.Facts.LiveValue(e.Id, Predicates.Status) ?? "",
            };
            string slug = TextNorm.Slug(e.Name);
            if (slug.Length > 40) slug = slug[..40].Trim('-');
            string path = $"03_entities/{folder}/{Ids.FileSafe(e.Id)}{(slug.Length > 0 ? "-" + slug : "")}.md";
            index.Append("- [").Append(e.Id).Append("] ").Append(e.Name).Append(status.Length > 0 ? $" — {status}" : "")
                .Append(e.LastSeenScene >= 0 ? $" — last seen scene {e.LastSeenScene}, {WorldTime.Format(e.LastSeenWorldMinutes)}" : "").Append(" — `").Append(path[12..]).Append("`\n");

            var body = new StringBuilder();
            body.Append(Frontmatter(("id", e.Id), ("kind", e.Kind), ("name", e.Name), ("aliases", string.Join("; ", e.Aliases.Select(a => a.Text))), ("status", status),
                ("known_to_party", e.KnownToParty ? "true" : "false"), ("introduced_event", e.IntroducedEvent)));
            body.Append(cards.Full(e.Id)).Append("\n\n## Facts (all, superseded included)\n\n");
            var facts = s.Facts.About(e.Id, Viewer.Dm, null, includeSuperseded: true).OrderBy(f => f.RecordedSeq).ToList();
            if (facts.Count == 0) body.Append("(none)\n");
            foreach (var f in facts)
                body.Append("- ").Append(f.IsLive ? "" : "~~").Append(cards.FactLine(f)).Append(f.IsLive ? "" : "~~").Append(" — ").Append(f.Kind.ToString().ToLowerInvariant()).Append(", ").Append(f.Source)
                    .Append(", event ").Append(f.EventId).Append(f.SupersededBy is null ? "" : $", superseded by {f.SupersededBy}").Append(f.EvidenceQuote is null ? "" : $", quote: \"{f.EvidenceQuote}\"").Append('\n');
            if (s.Relationships.Find(e.Id) is { History.Count: > 0 } rel)
            {
                body.Append("\n## Relationship history\n\n");
                foreach (var h in rel.History) body.Append("- ").Append(WorldTime.Format(h.WorldMinutes)).Append(": ").Append(h.What).Append(' ').Append($"{h.Delta:+0;-0}").Append(" — ").Append(h.Why).Append(" [").Append(h.EventId).Append("]\n");
            }
            Put(path, body.ToString());
        }
        Put("03_entities/_index.md", index.ToString());

        // 04_history
        var recap = s.Summaries.Latest(SummaryLevel.Adventure);
        Put("04_history/recap.md", recap is null ? "(no adventure recap yet; summaries are derived and optional)" : $"<!-- events {recap.FromSeq}–{recap.ToSeq} -->\n{recap.Text}");
        foreach (var sum in s.Summaries.Items.Where(x => x.Level != SummaryLevel.Adventure))
            Put($"04_history/{(sum.Level == SummaryLevel.Scene ? "scenes" : "sessions")}/{Ids.FileSafe(sum.SceneId ?? sum.Id)}{(sum.PartyVisible ? "" : "-dm")}.md",
                Frontmatter(("id", sum.Id), ("level", sum.Level.ToString().ToLowerInvariant()), ("events", $"{sum.FromSeq}-{sum.ToSeq}"), ("party_visible", sum.PartyVisible ? "true" : "false")) + sum.Text
                + (sum.OpenPoints.Count > 0 ? "\n\nOpen points:\n" + string.Join('\n', sum.OpenPoints.Select(o => "- " + o)) : ""));
        Put("04_history/transcript-recent.md", Transcript.Render(s.Transcript.Items));

        // facts.jsonl and the integrity pass
        Put("facts.jsonl", string.Join('\n', s.Facts.Facts.OrderBy(f => f.RecordedSeq).Select(f => Json.Serialize(f))));
        var problems = IntegrityCheck.Run(s);
        var check = new StringBuilder();
        check.Append(problems.Count == 0 ? "pass" : $"fail: {problems.Count} problem(s); first: {problems[0]}").Append("\n\n");
        check.Append($"- facts: {s.Facts.Facts.Count} ({s.Facts.Facts.Count(f => f.IsLive)} live)\n- entities: {s.Register.Entities.Count}\n- threads: {s.Trackers.Threads.Count} · promises: {s.Trackers.Promises.Count} · secrets: {s.Trackers.Secrets.Count} · clocks: {s.Trackers.Clocks.Count}\n");
        check.Append("- checks: every fact has an event; subjects, objects, holders, knowers and links resolve; no functional predicate has two live values; every open promise has a due condition; closed threads and promises have a reason and an event\n");
        foreach (var p in problems) check.Append("- FAIL ").Append(p).Append('\n');
        Put("check.md", check.ToString());
        return files;
    }

    private static string Frontmatter(params (string Key, string Value)[] pairs)
    {
        var sb = new StringBuilder("---\n");
        foreach (var (key, value) in pairs)
        {
            if (value.Length == 0) continue;
            bool quote = value.IndexOfAny(new[] { ':', '#', '"', '\'', '[', ']', '{', '}', ',', '\n' }) >= 0;
            sb.Append(key).Append(": ").Append(quote ? "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ") + "\"" : value).Append('\n');
        }
        return sb.Append("---\n\n").ToString();
    }

    private static string BibleMarkdown(StoryState s)
    {
        var b = s.Bible;
        var sb = new StringBuilder();
        sb.Append("<!-- DM-ONLY -->\n# Adventure bible\n\n");
        sb.Append("**Premise.** ").Append(b.Premise.Hook).Append("\n\n**Central question.** ").Append(b.Premise.CentralQuestion).Append("\n\n**Stakes.** ").Append(b.Premise.Stakes).Append("\n\n");
        sb.Append("**Tone:** ").Append(string.Join(", ", b.Tone)).Append(" · **Theme:** ").Append(b.Theme).Append("\n\n");
        if (b.Pillars.Count > 0) sb.Append("## Pillars\n\n").Append(string.Join('\n', b.Pillars.Select(p => "- " + p))).Append("\n\n");
        sb.Append("## Oracle hand\n\n```\n").Append(s.Hand.RenderForPrompt()).Append("\n```\n\n");
        sb.Append("## Truths\n\n");
        foreach (var t in b.Truths) sb.Append("- [").Append(t.Id).Append("] (").Append(t.Visibility).Append(") ").Append(t.Text).Append('\n');
        sb.Append("\n## Factions\n\n");
        foreach (var f in b.Factions)
        {
            sb.Append("### ").Append(f.Name).Append(" [").Append(f.Id).Append("]\n\n").Append(f.OneLine).Append("\n\n- goal: ").Append(f.Goal).Append("\n- method: ").Append(f.Method)
                .Append("\n- resources: ").Append(string.Join(", ", f.Resources)).Append('\n');
            if (f.Clock is { } c)
            {
                sb.Append("- clock [").Append(c.Id).Append("] ").Append(c.Label).Append(" (").Append(c.Segments).Append(" segments; ticks on ").Append(string.Join(", ", c.TickOn)).Append(")\n");
                for (int i = 0; i < c.Portents.Count; i++) sb.Append("  ").Append(i + 1).Append(". ").Append(c.Portents[i]).Append('\n');
            }
            sb.Append('\n');
        }
        sb.Append("## NPCs\n\n");
        foreach (var n in b.Npcs)
            sb.Append("### ").Append(n.Name).Append(" [").Append(n.Id).Append("] — ").Append(n.Role).Append("\n\n").Append(n.OneLine).Append("\n\n- want: ").Append(n.Want).Append("\n- method: ").Append(n.Method)
                .Append("\n- secret: ").Append(n.Secret).Append("\n- fear: ").Append(n.Fear).Append("\n- voice: ").Append(n.Voice.Register).Append("; tics: ").Append(string.Join(", ", n.Voice.Tics))
                .Append("; sample: \"").Append(n.Voice.Sample).Append("\"\n- knows: ").Append(string.Join(", ", n.Knows)).Append("\n- stat block: ").Append(n.StatBlockRef).Append(" · home: ").Append(n.HomeLocationId).Append("\n\n");
        sb.Append("## Locations\n\n");
        foreach (var l in b.Locations)
        {
            sb.Append("### ").Append(l.Name).Append(" [").Append(l.Id).Append("] — ").Append(l.Spec.Kind).Append(l.Key ? " (key)" : "").Append(l.Id == b.StartLocationId ? " (start)" : "").Append("\n\n").Append(l.Summary).Append("\n\n");
            foreach (var e in l.Entrances) sb.Append("- entrance from ").Append(e.From).Append(": ").Append(e.Kind).Append(e.Hidden ? " (hidden)" : "").Append(e.Locked ? " (locked)" : "").Append('\n');
            foreach (var slot in l.EncounterSlots) sb.Append("- encounter (").Append(slot.Kind).Append(slot.Optional ? ", optional" : "").Append("): ").Append(slot.Note).Append('\n');
            sb.Append('\n');
        }
        sb.Append("## Secrets and clues\n\n");
        foreach (var sec in b.Secrets)
        {
            sb.Append("- [").Append(sec.Id).Append("] (importance ").Append(sec.Importance).Append(") ").Append(sec.Text).Append('\n');
            foreach (var c in b.Clues.Where(c => c.Reveals == sec.Id))
                sb.Append("  - [").Append(c.Id).Append("] ").Append(c.Form).Append(c.Floating ? " (floating)" : " @ " + string.Join(", ", c.Anchors)).Append(s.CluesUsed.Contains(c.Id) ? " — delivered" : "").Append('\n');
        }
        sb.Append("\n## Endings\n\n");
        foreach (var e in b.Endings) sb.Append("- [").Append(e.Id).Append("] ").Append(e.Label).Append(" — `").Append(e.Predicate).Append("`\n");
        return sb.ToString();
    }
}
