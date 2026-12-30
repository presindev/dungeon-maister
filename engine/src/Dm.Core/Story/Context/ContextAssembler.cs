using System.Text;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Context;

/// <summary>
/// Deterministic context assembly. Order of selection: present entities (brief) → seeds from the player's
/// words (full) → one hop along typed links → due promises and clocks → threads active here. Then visibility
/// filtering per task, budget trimming with a record of what was cut, and an explicit line for every miss.
/// </summary>
public static class ContextAssembler
{
    private sealed class Pick
    {
        public string Id = "";
        public CardForm Form;
        public string Reason = "";
        /// <summary>Lower is kept longer. 0 = never trimmed.</summary>
        public int Priority;
        public int Order;
    }

    public static ContextPacket Assemble(StoryState s, ContextRequest req)
    {
        var contract = req.Contract ?? TaskContract.For(req.Task);
        var budgets = req.Budgets;
        var cards = new CardRenderer(s);
        var packet = new ContextPacket();
        var manifest = packet.Manifest;
        manifest.Task = req.Task.ToString();
        manifest.SceneId = s.Scene.SceneId;
        var viewer = contract.Viewer;
        string? npcViewer = viewer == Viewer.Npc ? req.SpeakerNpcId : null;
        if (viewer == Viewer.Npc && npcViewer is null) throw new ArgumentException("An npc_reply context needs SpeakerNpcId.");
        long now = s.Scene.WorldMinutes;

        void AddSection(string layer, string title, string text, int budget)
        {
            if (text.Length == 0) return;
            int tokens = TextNorm.EstimateTokens(text);
            packet.Sections.Add(new ContextSection { Layer = layer, Title = title, Text = text, Tokens = tokens });
            var lm = manifest.Layer(layer);
            if (lm is null) manifest.Layers.Add(lm = new LayerManifest { Layer = layer, Budget = budget });
            else lm.Budget += budget;
            lm.Tokens += tokens;
            foreach (var id in ContextPacket.IdsIn(text)) if (!lm.Ids.Contains(id)) lm.Ids.Add(id);
        }

        // ---- L1 brief ------------------------------------------------------------------------------------
        if (contract.Brief)
            AddSection(Layers.Brief, "CAMPAIGN BRIEF", BibleBrief.Render(s, contract.DmOnly, budgets.Brief, manifest.Trimmed), budgets.Brief);

        // ---- L3 card selection ---------------------------------------------------------------------------
        var picks = new List<Pick>();
        int order = 0;
        bool Knows(string id)
        {
            if (viewer == Viewer.Dm) return true;
            if (s.Scene.Present.Contains(id) || id == s.Scene.LocationId) return true;
            if (viewer == Viewer.Party) return s.Register.Get(id)?.KnownToParty ?? false;
            return id == npcViewer || s.Facts.About(id, Viewer.Npc, npcViewer).Any();
        }
        void Add(string id, CardForm form, string reason, int priority)
        {
            if (!s.Register.Contains(id)) return;
            var existing = picks.FirstOrDefault(p => p.Id == id);
            if (existing is not null)
            {
                if (form == CardForm.Full && existing.Form == CardForm.Brief) { existing.Form = CardForm.Full; existing.Reason = reason; }
                existing.Priority = Math.Min(existing.Priority, priority);
                return;
            }
            picks.Add(new Pick { Id = id, Form = form, Reason = reason, Priority = priority, Order = order++ });
        }

        // 1. everyone and everything present: brief, always
        if (contract.PresentCards)
        {
            if (s.Scene.LocationId.Length > 0) Add(s.Scene.LocationId, CardForm.Brief, "present", 0);
            foreach (var id in s.Scene.Present)
                Add(id, id == npcViewer ? CardForm.Full : CardForm.Brief, id == npcViewer ? "speaker" : "present", 0);
        }
        if (npcViewer is not null) Add(npcViewer, CardForm.Full, "speaker", 0);

        // 2. seeds from the player's utterance: full cards
        var seeds = new List<string>();
        if (contract.SeedCards)
        {
            int Prefer(string id) =>
                (s.Scene.Present.Contains(id) || id == s.Scene.LocationId ? 8 : 0) + (s.IsAlive(id) ? 4 : 0)
                + (s.Register.Get(id) is { LastSeenScene: >= 0 } e && s.Scene.Number - e.LastSeenScene <= 3 ? 1 : 0);
            var seedResult = s.Register.Seed(req.PlayerUtterance, Prefer, partyOnly: viewer == Viewer.Party);
            foreach (var hit in seedResult.Hits)
            {
                // Finished business is history, not context: a kept promise or a closed thread is never seeded by a stray word.
                if (s.Trackers.Promise(hit.EntityId) is { Status: not PromiseStatus.Open } || s.Trackers.Thread(hit.EntityId) is { IsOpen: false }) continue;
                if (!Knows(hit.EntityId))
                {
                    manifest.Misses.Add(new SeedMiss { Phrase = hit.Alias, NearestId = null });
                    continue;
                }
                manifest.AliasHits.Add(hit);
                if (seeds.Count < contract.MaxSeeds) { seeds.Add(hit.EntityId); Add(hit.EntityId, CardForm.Full, "seed:" + hit.Alias, 2); }
                else
                {
                    Add(hit.EntityId, CardForm.Brief, "seed:" + hit.Alias, 3);
                    manifest.Trimmed.Add(new TrimRecord { Id = hit.EntityId, Layer = Layers.Cards, Action = "degraded_to_brief", Reason = $"more than {contract.MaxSeeds} seeds" });
                }
            }
            foreach (var miss in seedResult.Misses)
                manifest.Misses.Add(miss.NearestId is not null && !Knows(miss.NearestId) ? new SeedMiss { Phrase = miss.Phrase } : miss);
            foreach (var id in req.ExtraSeedIds)
                if (Knows(id)) { if (!seeds.Contains(id)) seeds.Add(id); Add(id, CardForm.Full, "target", 2); }
        }

        // 3. one hop forward from the seeds along typed links (never through hubs)
        if (contract.Hops)
        {
            foreach (var seed in seeds.ToList())
            {
                foreach (var f in s.Facts.About(seed, viewer, npcViewer))
                {
                    if (f.Subject != seed || f.Object is null || f.Kind != FactKind.Truth) continue;
                    if (!(s.Facts.Predicates.Find(f.Predicate)?.Link ?? false)) continue;
                    Add(f.Object, CardForm.Brief, $"hop:{seed}:{f.Predicate}", 5);
                }
                foreach (var t in s.Trackers.Threads.Where(t => t.IsOpen && (t.Linked.Contains(seed) || t.Giver == seed)))
                    Add(t.Id, CardForm.Brief, $"hop:{seed}:thread", 4);
                foreach (var p in s.Trackers.Promises.Where(p => p.Status == PromiseStatus.Open && (p.By == seed || p.To == seed || p.Linked.Contains(seed))))
                    Add(p.Id, CardForm.Brief, $"hop:{seed}:promise", 4);
                if (Ids.Is(seed, Ids.Location))
                {
                    int n = 0;
                    foreach (var f in s.Facts.Facts.Where(f => f.IsLive && f.Kind == FactKind.Truth && f.Predicate == Predicates.LocatedAt && f.Object == seed))
                    {
                        if (!s.IsAlive(f.Subject) || !FactStore.Visible(f, viewer, npcViewer)) continue;
                        if (++n > 5) break;
                        Add(f.Subject, CardForm.Brief, $"hop:{seed}:inhabitant", 6);
                    }
                }
            }
        }

        // 4. due promises and clocks, whether or not anyone mentioned them; 5. threads active here
        if (contract.DueAndThreads)
        {
            foreach (var p in s.Trackers.DuePromises(now)) Add(p.Id, CardForm.Full, "due", 0);
            foreach (var c in s.Trackers.Clocks.Where(c => c.PendingPortents().Any())) Add(c.Id, CardForm.Brief, "due", 0);
            foreach (var t in s.Trackers.Threads.Where(t => t.IsOpen && t.ActiveAt.Contains(s.Scene.LocationId))) Add(t.Id, CardForm.Brief, "thread_here", 3);
            if (contract.DmOnly)
            {
                var around = new HashSet<string>(s.Scene.Present) { s.Scene.LocationId };
                foreach (var seed in seeds) around.Add(seed);
                foreach (var sec in s.Trackers.Secrets.Where(x => !x.Revealed && x.Importance >= 2 && x.PointsTo.Any(around.Contains)))
                    Add(sec.Id, sec.Importance >= 3 ? CardForm.Full : CardForm.Brief, "secret_here", 3);
            }
        }
        if (contract.AllClocksAndThreads)
        {
            foreach (var c in s.Trackers.Clocks) Add(c.Id, CardForm.Full, "world", 2);
            foreach (var t in s.Trackers.Threads.Where(t => t.IsOpen)) Add(t.Id, CardForm.Brief, "world", 3);
        }

        // Visibility is filtered at selection, not after: non-DM viewers never get secret or clock cards.
        if (viewer != Viewer.Dm)
            picks.RemoveAll(p => p.Reason != "present" && p.Reason != "speaker" && (s.Register.Get(p.Id)?.Kind is EntityKinds.Secret or EntityKinds.Clock || !Knows(p.Id)));

        // ---- budget: cap full cards, then trim lowest priority first; never present, never due ------------
        string RenderPick(Pick p) => cards.Render(p.Id, p.Form, viewer, npcViewer);
        var fulls = picks.Where(p => p.Form == CardForm.Full && p.Priority > 0).OrderBy(p => p.Priority).ThenBy(p => p.Order).ToList();
        int fixedFull = picks.Count(p => p.Form == CardForm.Full && p.Priority == 0);
        foreach (var extra in fulls.Skip(Math.Max(0, budgets.MaxFullCards - fixedFull)))
        {
            extra.Form = CardForm.Brief;
            manifest.Trimmed.Add(new TrimRecord { Id = extra.Id, Layer = Layers.Cards, Action = "degraded_to_brief", Reason = $"more than {budgets.MaxFullCards} full cards" });
        }
        var rendered = picks.ToDictionary(p => p.Id, RenderPick);
        picks.RemoveAll(p => rendered[p.Id].Length == 0);
        int Total() => picks.Sum(p => TextNorm.EstimateTokens(rendered[p.Id]) + 1);
        while (Total() > budgets.Cards)
        {
            var victim = picks.Where(p => p.Priority > 0).OrderByDescending(p => p.Priority).ThenByDescending(p => p.Order).FirstOrDefault();
            if (victim is null) break;
            if (victim.Form == CardForm.Full)
            {
                victim.Form = CardForm.Brief;
                rendered[victim.Id] = RenderPick(victim);
                // A degraded card is trimmed after other brief cards of its priority on the next pass.
                victim.Priority += 10;
                manifest.Trimmed.Add(new TrimRecord { Id = victim.Id, Layer = Layers.Cards, Action = "degraded_to_brief", Reason = $"cards budget {budgets.Cards}" });
            }
            else
            {
                picks.Remove(victim);
                manifest.Trimmed.RemoveAll(t => t.Id == victim.Id && t.Layer == Layers.Cards);
                manifest.Trimmed.Add(new TrimRecord { Id = victim.Id, Layer = Layers.Cards, Action = "dropped", Reason = $"cards budget {budgets.Cards} ({victim.Reason})" });
            }
        }

        var cardText = new StringBuilder();
        foreach (var group in new[] { CardForm.Full, CardForm.Brief })
            foreach (var p in picks.Where(p => p.Form == group).OrderBy(p => p.Priority % 10).ThenBy(p => p.Order))
            {
                string text = rendered[p.Id];
                cardText.Append(text).Append(group == CardForm.Full ? "\n\n" : "\n");
                manifest.Cards.Add(new SelectedCard { Id = p.Id, Form = p.Form, Reason = p.Reason, Tokens = TextNorm.EstimateTokens(text) });
            }
        foreach (var hit in manifest.AliasHits.Where(h => h.Alternatives.Count > 0))
            cardText.Append($"register: \"{hit.Alias}\" could also mean {string.Join(", ", hit.Alternatives.Select(a => $"{s.Register.NameOf(a)} [{a}]{(s.IsAlive(a) ? "" : " (dead)")}"))}; assumed {s.Register.NameOf(hit.EntityId)} [{hit.EntityId}]. Ask if unsure.\n");
        foreach (var miss in manifest.Misses)
        {
            cardText.Append("register: no entity matches \"").Append(miss.Phrase).Append("\".");
            if (miss.NearestId is not null)
            {
                var e = s.Register.Get(miss.NearestId)!;
                cardText.Append(" Nearest: ").Append(e.Name).Append(" [").Append(e.Id).Append(']').Append(e.OneLine.Length > 0 && viewer == Viewer.Dm ? $" ({e.OneLine})" : "").Append('.');
            }
            cardText.Append(" Ask the player what they mean or introduce it; do not invent a history.\n");
        }
        AddSection(Layers.Cards, "ENTITY CARDS", cardText.ToString().TrimEnd(), budgets.Cards);
        // Miss lines mention the nearest entity by id for the DM's convenience, but that is not a loaded card.
        if (manifest.Layer(Layers.Cards) is { } cardLayer)
            foreach (var miss in manifest.Misses)
                if (miss.NearestId is not null && picks.All(p => p.Id != miss.NearestId)) cardLayer.Ids.Remove(miss.NearestId);
        foreach (var hit in manifest.AliasHits)
            foreach (var alt in hit.Alternatives)
                if (picks.All(p => p.Id != alt)) manifest.Layer(Layers.Cards)?.Ids.Remove(alt);

        // An NPC speaks from what they know about others, not only from their own card.
        if (npcViewer is not null)
        {
            var known = new StringBuilder();
            int used = 0, dropped = 0;
            foreach (var f in s.Facts.KnownTo(npcViewer).Where(f => f.Subject != npcViewer).OrderByDescending(f => f.Importance).ThenBy(f => f.RecordedSeq))
            {
                string line = "- " + cards.FactLine(f, false);
                int cost = TextNorm.EstimateTokens(line) + 1;
                if (used + cost > budgets.NpcKnowledge) { dropped++; continue; }
                known.Append(line).Append('\n');
                used += cost;
            }
            if (dropped > 0) manifest.Trimmed.Add(new TrimRecord { Id = "npc_knowledge", Layer = Layers.Cards, Action = "truncated", Reason = $"dropped {dropped} least important known facts (budget {budgets.NpcKnowledge})" });
            AddSection(Layers.Cards, "WHAT YOU KNOW", known.ToString().TrimEnd(), budgets.NpcKnowledge);
        }

        // ---- L4 history ----------------------------------------------------------------------------------
        bool partyOnly = viewer != Viewer.Dm;
        if (contract.Recap && s.Summaries.Latest(SummaryLevel.Adventure, partyOnly) is { } recap)
            AddSection(Layers.History, "ADVENTURE RECAP", Clip($"[{recap.Id}] (events {recap.FromSeq}–{recap.ToSeq}) {recap.Text}", budgets.Recap, recap.Id, manifest), budgets.Recap);
        if (contract.PreviousScenes)
        {
            var prev = s.Summaries.PreviousScenes(3, s.Scene.SceneId, partyOnly);
            var sb = new StringBuilder();
            int used = 0;
            foreach (var sum in Enumerable.Reverse(prev))   // newest first when budget is short
            {
                string line = $"[{sum.Id}] {sum.SceneId} (events {sum.FromSeq}–{sum.ToSeq}): {sum.Text}";
                int cost = TextNorm.EstimateTokens(line);
                if (used > 0 && used + cost > budgets.PreviousScenes) { manifest.Trimmed.Add(new TrimRecord { Id = sum.Id, Layer = Layers.History, Reason = $"previous-scenes budget {budgets.PreviousScenes}" }); continue; }
                sb.Insert(0, line + "\n");
                used += cost;
            }
            AddSection(Layers.History, "PREVIOUS SCENES", sb.ToString().TrimEnd(), budgets.PreviousScenes);
        }
        if (contract.Recall && !string.IsNullOrWhiteSpace(req.PlayerUtterance))
        {
            // What the player is asking about may lie further back than the last scenes: bring back the older scene
            // summaries that share distinctive words with the utterance. Deterministic (no embedding call).
            var shown = contract.PreviousScenes ? s.Summaries.PreviousScenes(3, s.Scene.SceneId, partyOnly).Select(x => x.Id).ToHashSet() : new HashSet<string>();
            var asked = RecallStems(req.PlayerUtterance!);
            var hits = s.Summaries.Items
                .Where(x => x.Level == SummaryLevel.Scene && x.SceneId != s.Scene.SceneId && !shown.Contains(x.Id) && (!partyOnly || x.PartyVisible))
                .Select(x => (Sum: x, Score: RecallStems(x.Text).Count(asked.Contains)))
                .Where(x => x.Score >= 2).OrderByDescending(x => x.Score).ThenByDescending(x => x.Sum.ToSeq).Take(2).ToList();
            var sb = new StringBuilder();
            int used = 0;
            foreach (var (sum, _) in hits)
            {
                string line = $"[{sum.Id}] {sum.SceneId} (events {sum.FromSeq}–{sum.ToSeq}): {sum.Text}";
                int cost = TextNorm.EstimateTokens(line);
                if (used > 0 && used + cost > budgets.Recall) break;
                sb.Append(line).Append('\n');
                used += cost;
            }
            AddSection(Layers.History, "EARLIER SCENES THE PLAYER'S WORDS POINT AT", sb.ToString().TrimEnd(), budgets.Recall);
        }
        if (contract.SceneSummary && s.Summaries.ForScene(s.Scene.SceneId, partyOnly) is { } sceneSum)
        {
            string text = $"[{sceneSum.Id}] (events {sceneSum.FromSeq}–{sceneSum.ToSeq}) {sceneSum.Text}" + (sceneSum.OpenPoints.Count > 0 ? "\nopen points: " + string.Join("; ", sceneSum.OpenPoints) : "");
            AddSection(Layers.History, "THIS SCENE SO FAR", Clip(text, budgets.SceneSummary, sceneSum.Id, manifest), budgets.SceneSummary);
        }
        if (contract.RecentExchanges)
        {
            int total = s.Transcript.Items.Count;
            var recent = s.Transcript.Recent(budgets.MaxRecentExchanges, budgets.RecentExchanges);
            int wanted = Math.Min(total, budgets.MaxRecentExchanges);
            if (recent.Count < wanted)
                manifest.Trimmed.Add(new TrimRecord { Id = "recent_exchanges", Layer = Layers.History, Action = "truncated", Reason = $"kept {recent.Count} of {wanted} within {budgets.RecentExchanges} tokens" });
            if (contract.Director && viewer != Viewer.Npc)
                AddSection(Layers.History, "SAID EARLIER BY AND TO THE PEOPLE HERE (they remember it, and mind when it is contradicted)", SaidEarlier(s, recent, budgets.SaidEarlier), budgets.SaidEarlier);
            AddSection(Layers.History, "RECENT EXCHANGES (verbatim, oldest first)", s.Transcript.RenderFresh(recent), budgets.RecentExchanges);
        }

        // ---- L2S scene story ---------------------------------------------------------------------------
        AddSection(Layers.SceneStory, "SCENE — STORY STATE", SceneStory(s, cards, contract, viewer, npcViewer), budgets.SceneStory);

        // ---- H director --------------------------------------------------------------------------------
        if (contract.Director && req.DirectorNote is not null)
            AddSection(Layers.Director, "DIRECTOR NOTE", req.DirectorNote.Render(), budgets.Director);

        manifest.TotalTokens = packet.Sections.Sum(x => x.Tokens);
        return packet;
    }

    /// <summary>
    /// Lines older than the verbatim window that the people present spoke, or that the player addressed to them by name:
    /// what the protagonist claimed to them, and what they answered. The newest that fit, oldest first.
    /// </summary>
    private static string SaidEarlier(StoryState s, List<Utterance> recent, int budget)
    {
        if (recent.Count == 0) return "";
        var here = s.Scene.Present.Where(id => Ids.Is(id, Ids.Npc)).ToHashSet();
        var names = here.Select(id => s.Register.Get(id)).Where(e => e is not null).SelectMany(e => new[] { e!.ShortName, e.Name.Split(' ')[0] })
            .Where(n => n is { Length: >= 3 }).Select(n => TextNorm.Fold(n!)).Where(n => n is not ("the" or "una" or "uno")).Distinct().ToList();
        var lines = new List<string>();
        int used = 0;
        foreach (var u in s.Transcript.Items.Take(s.Transcript.Items.IndexOf(recent[0])).Reverse())
        {
            bool theirs = u.SpeakerId is not null && here.Contains(u.SpeakerId);
            bool toThem = u.Kind == "player" && names.Any(n => TextNorm.Fold(u.Text).Contains(n));
            if (!theirs && !toThem) continue;
            string text = s.Transcript.Fresh(u);
            string line = $"{(u.Speaker.Length > 0 ? u.Speaker : u.Kind)}: {(text.Length > 260 ? text[..260] + "…" : text)}";
            int cost = TextNorm.EstimateTokens(line) + 1;
            if (used + cost > budget) break;
            used += cost;
            lines.Add(line);
        }
        lines.Reverse();
        return string.Join('\n', lines);
    }

    private static readonly HashSet<string> RecallStop = new(StringComparer.Ordinal)
    {
        "about", "after", "again", "before", "being", "could", "every", "first", "there", "their", "these", "thing", "think", "those", "where", "which", "while", "would", "should",
        "thinking", "remember", "things", "something", "anything", "nothing", "because", "through", "people", "other", "another", "still", "going", "know", "what", "when", "with", "from",
        "have", "that", "this", "they", "them", "then", "than", "were", "been", "into", "back", "many", "much", "some", "your", "will", "here", "just", "like", "said", "tell", "told",
        "sobre", "antes", "después", "donde", "cuando", "porque", "como", "para", "pero", "este", "esta", "esto", "algo", "nada", "tiene", "tengo", "había", "pienso", "recuerdo",
    };

    /// <summary>Distinctive words of a text reduced to five-letter stems, for cheap lexical recall.</summary>
    internal static HashSet<string> RecallStems(string text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (string raw in TextNorm.Fold(text).Split(new[] { ' ', ',', '.', ';', ':', '?', '!', '"', '\'', '(', ')', '-', '—', '\n', '¿', '¡', '“', '”', '’' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.Length < 4 || RecallStop.Contains(raw)) continue;
            set.Add(raw.Length > 5 ? raw[..5] : raw);
        }
        return set;
    }

    private static string Clip(string text, int tokenBudget, string id, ContextManifest manifest)
    {
        if (TextNorm.EstimateTokens(text) <= tokenBudget) return text;
        manifest.Trimmed.Add(new TrimRecord { Id = id, Layer = Layers.History, Action = "truncated", Reason = $"budget {tokenBudget}" });
        return text[..Math.Max(0, tokenBudget * 4 - 1)] + "…";
    }

    /// <summary>The story-owned part of the scene card: time, what was established here, what is due, which clues may surface.</summary>
    private static string SceneStory(StoryState s, CardRenderer cards, TaskContract contract, Viewer viewer, string? npcViewer)
    {
        var sb = new StringBuilder();
        sb.Append("scene: ").Append(s.Scene.SceneId).Append(" (#").Append(s.Scene.Number).Append(") · where: ").Append(s.Register.NameOf(s.Scene.LocationId));
        if (s.Scene.LocationId.Length > 0) sb.Append(" [").Append(s.Scene.LocationId).Append(']');
        sb.Append(" · when: ").Append(WorldTime.Format(s.Scene.WorldMinutes)).Append('\n');
        if (s.Scene.Present.Count > 0) sb.Append("present: ").Append(string.Join(", ", s.Scene.Present.Select(id => $"{s.Register.NameOf(id)} [{id}]"))).Append('\n');

        var established = s.Scene.FactsEstablished.Select(s.Facts.Get).Where(f => f is not null && f.IsLive && FactStore.Visible(f, viewer, npcViewer)).ToList();
        if (established.Count > 0)
        {
            sb.Append("established this scene:\n");
            foreach (var f in established.TakeLast(12)) sb.Append("- ").Append(cards.FactLine(f!, viewer == Viewer.Dm)).Append('\n');
        }
        if (viewer != Viewer.Dm || !contract.DueAndThreads) return sb.ToString().TrimEnd();

        // What the party has promised, or been promised, is never out of mind: a player may ask about it at any time.
        foreach (var p in s.Trackers.OpenPromises().Where(p => !p.IsDue(s.Scene.WorldMinutes) && (Ids.Is(p.By, Ids.Pc) || Ids.Is(p.To, Ids.Pc) || p.By == Ids.Party || p.To == Ids.Party)).TakeLast(6))
            sb.Append("open promise — ").Append(cards.Name(p.By)).Append(" to ").Append(cards.Name(p.To)).Append(": ").Append(p.Terms).Append(" [").Append(p.Id).Append("]\n");
        foreach (var p in s.Trackers.DuePromises(s.Scene.WorldMinutes))
            sb.Append("DUE: promise ").Append(p.Id).Append(" — ").Append(cards.Name(p.By)).Append(" to ").Append(cards.Name(p.To)).Append(": ").Append(p.Terms).Append(" [").Append(p.Id).Append("]\n");
        foreach (var c in s.Trackers.Clocks)
            foreach (var (segment, text) in c.PendingPortents())
                sb.Append("PORTENT to show (").Append(c.Id).Append(" segment ").Append(segment).Append("): ").Append(text).Append(" [").Append(c.Id).Append("]\n");
        if (contract.DmOnly)
        {
            var here = s.Bible.Clues.Where(c => !s.CluesUsed.Contains(c.Id) && !(s.Trackers.Secret(c.Reveals)?.Revealed ?? false)).ToList();
            var anchored = here.Where(c => c.Anchors.Contains(s.Scene.LocationId) || c.Anchors.Any(s.Scene.Present.Contains)).ToList();
            foreach (var c in anchored) sb.Append("clue available here → ").Append(c.Reveals).Append(": ").Append(c.Form).Append(" [").Append(c.Id).Append("]\n");
            foreach (var c in here.Where(c => c.Floating).Take(3)) sb.Append("floating clue (place if the scene allows) → ").Append(c.Reveals).Append(": ").Append(c.Form).Append(" [").Append(c.Id).Append("]\n");
            foreach (var debt in s.CorrectionDebts) sb.Append("correct in passing: ").Append(debt).Append('\n');
        }
        return sb.ToString().TrimEnd();
    }
}

/// <summary>
/// What one NPC may speak from: their own card, the facts they know, and the public scene. Built for
/// <c>npc_reply</c>, where the context *is* the view — a secret that is not in it cannot leak, whichever model writes the line.
/// </summary>
public sealed class NpcView
{
    public string NpcId { get; set; } = "";
    public string OwnCard { get; set; } = "";
    public List<Fact> KnownFacts { get; set; } = new();
    public string PublicScene { get; set; } = "";
    /// <summary>Secrets most likely to leak: about present people or this place, unknown to the speaker. For the validator's deny list, never for the prompt.</summary>
    public List<string> DoesNotKnow { get; set; } = new();
    public string Text { get; set; } = "";
    public HashSet<string> Ids { get; set; } = new();

    public static NpcView For(StoryState s, string npcId)
    {
        var cards = new CardRenderer(s);
        var view = new NpcView { NpcId = npcId, OwnCard = cards.Full(npcId, Viewer.Npc, npcId) };
        view.KnownFacts = s.Facts.KnownTo(npcId).OrderByDescending(f => f.Importance).ThenBy(f => f.RecordedSeq).ToList();

        var scene = new StringBuilder();
        scene.Append("where: ").Append(s.Register.NameOf(s.Scene.LocationId)).Append(" · when: ").Append(WorldTime.Format(s.Scene.WorldMinutes)).Append('\n');
        scene.Append("present: ").Append(string.Join(", ", s.Scene.Present.Where(id => id != npcId).Select(id => s.Register.NameOf(id)))).Append('\n');
        foreach (var f in s.Scene.FactsEstablished.Select(s.Facts.Get).Where(f => f is not null && f.IsLive && f.KnownTo(npcId)).TakeLast(8))
            scene.Append("- ").Append(cards.FactLine(f!, false)).Append('\n');
        view.PublicScene = scene.ToString().TrimEnd();

        var around = new HashSet<string>(s.Scene.Present) { s.Scene.LocationId };
        view.DoesNotKnow = s.Trackers.Secrets.Where(x => !x.Revealed && x.PointsTo.Any(around.Contains) && !(s.Facts.Get(x.TruthFactId ?? x.Id)?.KnownTo(npcId) ?? false)).Select(x => x.Id).ToList();

        var sb = new StringBuilder();
        sb.Append("# YOU\n").Append(view.OwnCard).Append("\n\n# WHAT YOU KNOW\n");
        foreach (var f in view.KnownFacts.Where(f => f.Subject != npcId)) sb.Append("- ").Append(cards.FactLine(f, false)).Append('\n');
        sb.Append("\n# THE SCENE\n").Append(view.PublicScene);
        view.Text = sb.ToString();
        view.Ids = new HashSet<string>(ContextPacket.IdsIn(view.Text)) { npcId };
        return view;
    }
}
