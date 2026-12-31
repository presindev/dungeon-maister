using System.Text;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Memory;

public enum CardForm { Brief, Full }

/// <summary>
/// Entity cards: compact text projections of the register, facts, trackers and relationships. Cards are never
/// edited; to change one, commit an event. Every line that states a fact ends with its fact id so the model
/// can cite it and the validator can check the citation.
/// </summary>
public sealed class CardRenderer
{
    private readonly StoryState _s;
    public CardRenderer(StoryState state) { _s = state; }

    /// <summary>
    /// A voice sheet's tics are occasional. Each character shows one on one turn in three, a different one each
    /// time; on the other turns the prompt does not carry them at all, so they cannot be on every line.
    /// </summary>
    public string? TicNow(string id, IReadOnlyList<string> tics)
    {
        if (tics.Count == 0 || IsWorn(id)) return null;
        int offset = 0;
        foreach (char ch in id) offset = (offset * 31 + ch) & 0xffff;
        int turn = _s.Drama.Turn + offset;
        return turn % 3 == 0 ? tics[(turn / 3) % tics.Count] : null;
    }

    private bool IsWorn(string id) => _s.Transcript.WornOpener(id) is not null || _s.Transcript.WornTags(id).Count > 0 || _s.Transcript.CountsOff(id);

    private string Worn(string id) => (_s.Transcript.WornOpener(id) is { } w ? $"; worn out, start their line another way: \"{w}…\"" : "")
        + (_s.Transcript.WornTags(id) is { Count: > 0 } tags ? "; worn out, say none of it for now, nor a new pet name or aside in its place: " + string.Join(", ", tags.Select(t => $"\"{t}\"")) : "")
        + (_s.Transcript.CountsOff(id) ? "; worn out, no counting off of points (one, two, three)" : "");

    public string Name(string? id) => id switch
    {
        null => "",
        Ids.Party => "the party",
        Ids.Everyone => "everyone",
        StoryBootstrap.World => "the world",
        _ => _s.Register.NameOf(id),
    };

    private string Ref(string? id) => id is null ? "" : _s.Register.Contains(id) ? $"{Name(id)} [{id}]" : id;

    /// <summary>One fact as a line ending with its id. Beliefs, rumours, intents and claims say whose they are.</summary>
    public string FactLine(Fact f, bool markDmOnly = true)
    {
        var sb = new StringBuilder();
        if (f.Kind != FactKind.Truth) sb.Append(f.Kind.ToString().ToLowerInvariant()).Append(" of ").Append(Name(f.Holder)).Append(": ");
        if (!string.IsNullOrWhiteSpace(f.Text)) sb.Append(f.Text);
        else
        {
            var p = _s.Facts.Predicates.Find(f.Predicate);
            sb.Append(Name(f.Subject)).Append(' ').Append(p?.Phrase is { Length: > 0 } ph ? ph : f.Predicate).Append(' ');
            if (f.Object is not null && f.Value is not null) sb.Append(f.Value.Replace('_', ' ')).Append(' ').Append(Name(f.Object));
            else sb.Append(f.Object is not null ? Name(f.Object) : f.Value);
        }
        if (f.ValidFrom is long from && from > 0) sb.Append(" (since ").Append(WorldTime.Format(from)).Append(')');
        if (markDmOnly && !f.PartyKnows()) sb.Append(" (DM-only)");
        sb.Append(" [").Append(f.Id).Append(']');
        return sb.ToString();
    }

    public string Render(string id, CardForm form, Viewer viewer = Viewer.Dm, string? npcViewer = null) =>
        form == CardForm.Brief ? Brief(id, viewer, npcViewer) : Full(id, viewer, npcViewer);

    /// <summary>One to three lines: enough to keep someone present consistent.</summary>
    public string Brief(string id, Viewer viewer = Viewer.Dm, string? npcViewer = null)
    {
        var e = _s.Register.Get(id);
        if (e is null) return $"[{id}] (unknown id)";
        var sb = new StringBuilder();
        switch (e.Kind)
        {
            case EntityKinds.Npc or EntityKinds.Pc:
            {
                sb.Append('[').Append(id).Append("] ").Append(e.Name);
                if (e.OneLine.Length > 0) sb.Append(" — ").Append(e.OneLine);
                var bits = new List<string>();
                if (VisibleValue(id, Predicates.Status, viewer, npcViewer) is { } st) bits.Add(st);
                if (VisibleTruth(id, Predicates.LocatedAt, viewer, npcViewer) is { } loc) bits.Add("at " + Name(loc.Object));
                if (e.Kind == EntityKinds.Npc && _s.Relationships.Find(id) is { } r && viewer == Viewer.Dm) bits.Add(r.Attitude.ToString().ToLowerInvariant());
                if (bits.Count > 0) sb.Append(" (").Append(string.Join("; ", bits)).Append(')');
                if (e.Sheet is { } sheet && sheet.Voice.Register.Length > 0 && viewer != Viewer.Party)
                    sb.Append("\n  voice: ").Append(sheet.Voice.Register).Append(TicNow(id, sheet.Voice.Tics) is { } tic ? "; this once: " + tic : "").Append(Worn(id));
                break;
            }
            case EntityKinds.Thread:
            {
                var t = _s.Trackers.Thread(id);
                sb.Append('[').Append(id).Append("] thread: ").Append(t?.Title ?? e.Name);
                if (t is not null) sb.Append(" (").Append(Lower(t.Status)).Append(", last touched scene ").Append(t.LastTouchedScene).Append(')');
                break;
            }
            case EntityKinds.Promise:
            {
                var p = _s.Trackers.Promise(id);
                if (p is null) { sb.Append('[').Append(id).Append("] promise"); break; }
                sb.Append('[').Append(id).Append("] promise by ").Append(Name(p.By)).Append(" to ").Append(Name(p.To)).Append(": ").Append(p.Terms)
                    .Append(" (").Append(Lower(p.Status)).Append("; due ").Append(DueText(p.Due)).Append(')');
                break;
            }
            case EntityKinds.Clock:
            {
                var c = _s.Trackers.Clock(id);
                if (c is null) { sb.Append('[').Append(id).Append("] clock"); break; }
                sb.Append('[').Append(id).Append("] clock: ").Append(c.Name).Append(' ').Append(c.Filled).Append('/').Append(c.Segments);
                if (c.NextPortent is { } next) sb.Append(" — next portent: ").Append(next);
                break;
            }
            case EntityKinds.Secret:
            {
                var sec = _s.Trackers.Secret(id);
                if (viewer != Viewer.Dm && !(sec?.Revealed ?? false)) return "";
                sb.Append('[').Append(id).Append("] secret").Append(sec is { Revealed: true } ? " (revealed)" : " (DM-only)").Append(": ").Append(sec?.Text ?? e.OneLine);
                break;
            }
            default:
                sb.Append('[').Append(id).Append("] ").Append(e.Name);
                if (e.OneLine.Length > 0 && (viewer == Viewer.Dm || e.KnownToParty)) sb.Append(" — ").Append(e.OneLine);
                if (e.Kind == EntityKinds.Item && VisibleTruth(id, Predicates.HeldBy, viewer, npcViewer) is { } held) sb.Append(" (held by ").Append(Name(held.Object)).Append(')');
                break;
        }
        return sb.ToString();
    }

    public string Full(string id, Viewer viewer = Viewer.Dm, string? npcViewer = null)
    {
        var e = _s.Register.Get(id);
        if (e is null) return $"[{id}] (unknown id)";
        bool dm = viewer == Viewer.Dm;
        bool self = viewer == Viewer.Npc && npcViewer == id;
        var sb = new StringBuilder();
        sb.Append("## ").Append(id).Append(" — ").Append(e.Name);
        var aka = e.Aliases.Select(a => a.Text).Concat(e.ShortName is { Length: > 0 } sn && sn != e.Name ? new[] { sn } : Array.Empty<string>()).Distinct().ToList();
        if (aka.Count > 0) sb.Append(" (aka ").Append(string.Join(", ", aka)).Append(')');
        sb.Append('\n').Append("kind: ").Append(e.Kind);
        if (e.Kind == EntityKinds.Npc && e.Sheet?.Gender is "f" or "m") sb.Append(e.Sheet!.Gender == "f" ? " · she" : " · he");
        if (e.OneLine.Length > 0 && e.Kind is not (EntityKinds.Secret or EntityKinds.Thread)) sb.Append(" · ").Append(e.OneLine);
        sb.Append('\n');

        switch (e.Kind)
        {
            case EntityKinds.Npc or EntityKinds.Pc:
            {
                if (_s.Relationships.Find(id) is { } r && (dm || self))
                    sb.Append("toward the party: ").Append(Lower(r.Attitude)).Append($" (trust {r.Trust:+0;-0;0}, affection {r.Affection:+0;-0;0}, respect {r.Respect:+0;-0;0}, fear {r.Fear})")
                        .Append(r.History.Count > 0 ? $" — last change {r.History[^1].EventId}: {r.History[^1].Why}" : "").Append('\n');
                if (e.Sheet is { } sh)
                {
                    if (sh.Appearance.Length > 0) sb.Append("appearance: ").Append(sh.Appearance).Append('\n');
                    if (viewer != Viewer.Party)
                    {
                        var v = sh.Voice;
                        sb.Append("voice: ").Append(v.Register);
                        if (v.Tics.Count > 0)
                            sb.Append(TicNow(id, v.Tics) is { } tic ? "; habit (may show once this turn, lightly): " + tic : "; no verbal habit or mannerism this turn: plain speech in this register");
                        if (v.NeverSays.Count > 0) sb.Append("; never says: ").Append(string.Join(", ", v.NeverSays.Select(x => $"\"{x}\"")));
                        sb.Append(Worn(id));
                        // Once they have a worn-out opener they have lines of their own to go by; the sample would only bring it back.
                        if (v.Sample.Length > 0 && !IsWorn(id)) sb.Append("; sample: \"").Append(v.Sample).Append('"');
                        sb.Append('\n');
                    }
                    if (sh.Method.Length > 0 && (dm || self)) sb.Append("method: ").Append(sh.Method).Append('\n');
                }
                if (_s.Relationships.Companion(id) is { } comp && (dm || self))
                {
                    sb.Append("values:\n");
                    foreach (var v in comp.Values) sb.Append("- ").Append(v.Statement).Append(" (weight ").Append(v.Weight).Append(")\n");
                    var recent = comp.Memories.TakeLast(3).ToList();
                    if (recent.Count > 0)
                    {
                        sb.Append("remembers:\n");
                        foreach (var m in recent)
                            sb.Append("- ").Append(m.Witnessed ? "saw: " : $"was told by {Name(m.ToldBy)}: ").Append(m.Believed)
                                .Append(dm && m.BelievesAFalsehood ? $" (DM-only: actually {m.Actual})" : "").Append(" [").Append(m.EventId).Append("]\n");
                    }
                }
                break;
            }
            case EntityKinds.Thread when _s.Trackers.Thread(id) is { } t:
            {
                sb.Append("status: ").Append(Lower(t.Status)).Append(" · type: ").Append(t.Type).Append(" · last touched scene ").Append(t.LastTouchedScene).Append('\n');
                if (t.Stakes.Length > 0) sb.Append("stakes: ").Append(t.Stakes).Append('\n');
                if (t.Giver is not null) sb.Append("giver: ").Append(Ref(t.Giver)).Append('\n');
                foreach (var o in t.Objectives) sb.Append(o.DoneAtEvent is null ? "- [ ] " : "- [x] ").Append(o.Text).Append(o.DoneAtEvent is null ? "" : $" [{o.DoneAtEvent}]").Append('\n');
                if (t.Deadline is { IsSet: true } d) sb.Append("deadline: ").Append(DueText(d)).Append('\n');
                if (t.Linked.Count > 0) sb.Append("linked: ").Append(string.Join(", ", t.Linked)).Append('\n');
                foreach (var h in t.History.TakeLast(3)) sb.Append("- ").Append(WorldTime.Format(h.WorldMinutes)).Append(": ").Append(h.Text).Append(" [").Append(h.EventId).Append("]\n");
                break;
            }
            case EntityKinds.Promise when _s.Trackers.Promise(id) is { } p:
            {
                sb.Append("by: ").Append(Ref(p.By)).Append(" · to: ").Append(Ref(p.To)).Append(" · status: ").Append(Lower(p.Status)).Append('\n');
                sb.Append("terms: ").Append(p.Terms).Append('\n');
                if (p.TermsQuote is { } q) sb.Append("said: \"").Append(q.Text).Append('"').Append(q.UtteranceId is null ? "" : $" [{q.UtteranceId}]").Append('\n');
                sb.Append("made: ").Append(WorldTime.Format(p.MadeAtWorldMinutes)).Append(" [").Append(p.MadeAtEvent).Append("] · due: ").Append(DueText(p.Due)).Append('\n');
                if (p.Witnesses.Count > 0) sb.Append("witnesses: ").Append(string.Join(", ", p.Witnesses.Select(Name))).Append('\n');
                if (p.ResolvedEvent is not null) sb.Append("resolved: ").Append(p.ResolutionNote).Append(" [").Append(p.ResolvedEvent).Append("]\n");
                break;
            }
            case EntityKinds.Clock when _s.Trackers.Clock(id) is { } c:
            {
                sb.Append("progress: ").Append(c.Filled).Append('/').Append(c.Segments).Append(c.Frozen ? " (frozen)" : "").Append(c.OwnerId is null ? "" : " · owner: " + Ref(c.OwnerId)).Append('\n');
                if (dm)
                {
                    sb.Append("advances on: ").Append(string.Join(", ", c.AdvancesOn)).Append(c.ReducesOn.Count > 0 ? " · reduced by: " + string.Join(", ", c.ReducesOn) : "").Append('\n');
                    sb.Append("at full: ").Append(c.ConsequenceAtFull).Append('\n');
                    if (c.NextPortent is { } next) sb.Append(_s.Transcript.AlreadyTold(next) is null ? "next portent (foreshadow): " : "next portent (word of it is already out: no news to anybody who told it or heard it): ").Append(next).Append('\n');
                }
                for (int i = 0; i < c.Filled && i < c.Portents.Count; i++) sb.Append("- happened: ").Append(c.Portents[i]).Append(i >= c.PortentsDelivered ? " (not yet perceived by the party)" : "").Append('\n');
                foreach (var h in c.History.TakeLast(3)) sb.Append("- tick ").Append($"{h.Delta:+0;-0}").Append(' ').Append(WorldTime.Format(h.WorldMinutes)).Append(": ").Append(h.Why).Append(" [").Append(h.EventId).Append("]\n");
                break;
            }
            case EntityKinds.Secret when _s.Trackers.Secret(id) is { } sec:
            {
                if (!dm && !sec.Revealed) return "";
                sb.Append(sec.Revealed ? $"REVEALED [{sec.RevealedAtEvent}]" : "DM-ONLY — do not narrate without reveal_secret").Append('\n');
                sb.Append("truth: ").Append(sec.Text).Append(sec.TruthFactId is null ? "" : $" [{sec.TruthFactId}]").Append('\n');
                sb.Append("known by: ").Append(sec.KnownBy.Count == 0 ? "nobody living" : string.Join(", ", sec.KnownBy.Select(Name))).Append(" · party: ").Append(Lower(sec.PartyKnows)).Append('\n');
                if (sec.RevealConditions.Length > 0) sb.Append("reveal when: ").Append(sec.RevealConditions).Append('\n');
                foreach (var c in sec.CluesPlanted) sb.Append("- clue planted: ").Append(c.Text).Append(" [").Append(c.EventId).Append("]\n");
                var remaining = _s.Bible.Clues.Where(c => c.Reveals == id && !_s.CluesUsed.Contains(c.Id)).ToList();
                foreach (var c in remaining) sb.Append("- clue available (").Append(c.Floating ? "floating" : "at " + string.Join(", ", c.Anchors)).Append("): ").Append(c.Form).Append(" [").Append(c.Id).Append("]\n");
                return sb.ToString().TrimEnd();
            }
        }

        var facts = _s.Facts.About(id, viewer, npcViewer).Where(f => f.Id != id && !(e.Kind == EntityKinds.Secret)).OrderByDescending(f => f.Importance).ThenBy(f => f.RecordedSeq).ToList();
        if (facts.Count > 0)
        {
            sb.Append("facts:\n");
            foreach (var f in facts) sb.Append("- ").Append(FactLine(f, dm)).Append('\n');
        }
        if (e.Kind is EntityKinds.Npc or EntityKinds.Pc or EntityKinds.Faction)
        {
            var promises = _s.Trackers.Promises.Where(p => (p.By == id || p.To == id) && p.Status == PromiseStatus.Open).ToList();
            if (promises.Count > 0) sb.Append("open promises: ").Append(string.Join("; ", promises.Select(p => $"{p.Terms} [{p.Id}]"))).Append('\n');
            if (dm)
            {
                var held = _s.Trackers.Secrets.Where(x => x.KnownBy.Contains(id) && !x.Revealed).Select(x => x.Id).ToList();
                if (held.Count > 0) sb.Append("secrets held (DM-only): ").Append(string.Join(", ", held)).Append('\n');
            }
        }
        if (e.Kind == EntityKinds.Location)
        {
            var here = _s.Facts.Facts.Where(f => f.IsLive && f.Kind == FactKind.Truth && f.Predicate == Predicates.LocatedAt && f.Object == id && FactStore.Visible(f, viewer, npcViewer)).Select(f => Name(f.Subject)).ToList();
            if (here.Count > 0) sb.Append("who is here: ").Append(string.Join(", ", here)).Append('\n');
        }
        if (e.LastSeenScene >= 0) sb.Append("last seen: scene ").Append(e.LastSeenScene).Append(", ").Append(WorldTime.Format(e.LastSeenWorldMinutes)).Append('\n');
        return sb.ToString().TrimEnd();
    }

    private Fact? VisibleTruth(string subject, string predicate, Viewer viewer, string? npc)
    {
        var f = _s.Facts.LiveTruth(subject, predicate);
        return f is not null && FactStore.Visible(f, viewer, npc) ? f : null;
    }

    private string? VisibleValue(string subject, string predicate, Viewer viewer, string? npc) => VisibleTruth(subject, predicate, viewer, npc)?.ObjectOrValue;

    private static string Lower<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();

    public string DueText(Deadline d)
    {
        var parts = new List<string>();
        if (d.WorldMinutes is long t) parts.Add(WorldTime.Format(t));
        if (!string.IsNullOrWhiteSpace(d.ClockId)) parts.Add("when " + d.ClockId + " fills");
        if (!string.IsNullOrWhiteSpace(d.Condition)) parts.Add(d.Condition!);
        return parts.Count == 0 ? "no due condition" : string.Join(" or ", parts);
    }

    public static int Tokens(string card) => TextNorm.EstimateTokens(card);
}
