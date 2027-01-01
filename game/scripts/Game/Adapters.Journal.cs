using System;
using System.Collections.Generic;
using System.Linq;
using Dm.Core.Campaign;
using Dm.Core.Knowledge;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Memory;
using DmGame.UI;
using DmGame.UI.Models;

namespace DmGame.Game;

// Journal view models. Everything here is filtered to what the party knows:
//   entities        Entity.KnownToParty (met = seen in a scene or in view now)
//   facts           FactStore.About(id, Viewer.Party), live only
//   threads         StoryThread.KnownToParty
//   clocks          only those with at least one portent delivered; consequence at full is never shown
//   promises        those made by or to a party member
//   summaries       Summary.PartyVisible
//   rulings         the party's own resolved checks; the DC only when the show-DCs setting is on
// Secrets (Trackers.Secrets), DM-only facts, dm_notes, bible truths and pending plans are never read.
public static partial class Adapters
{
    static string JWhen(long minutes) => When(minutes);

    /// <summary>World time in the interface language ("Day 1, 08:02 (morning)" / "Día 1, 08:02 (mañana)").</summary>
    public static string When(long minutes)
    {
        if (Loc.Language != "es" || minutes < 0)
        {
            string s = WorldTime.Format(minutes);
            return s.Length > 0 ? char.ToUpperInvariant(s[0]) + s[1..] : s;
        }
        long inDay = minutes % 1440;
        int hour = (int)(inDay / 60);
        string part = hour switch { < 5 => "noche", < 8 => "amanecer", < 12 => "mañana", < 14 => "mediodía", < 18 => "tarde", < 21 => "anochecer", _ => "noche" };
        return $"Día {WorldTime.Day(minutes)}, {hour:00}:{inDay % 60:00} ({part})";
    }

    /// <summary>An attitude as a word for a label (the key stays English for colours and logic).</summary>
    public static string AttitudeWord(string attitude) => Loc.Language != "es" ? attitude : attitude switch
    {
        "hostile" => "hostil", "unfriendly" => "receloso", "indifferent" => "indiferente", "friendly" => "amistoso", "helpful" => "servicial", "party" => "grupo", _ => attitude,
    };

    static string HereNow => Loc.Language == "es" ? "Aquí ahora" : "Here now";

    static bool JIsParty(GameSession session, string? id) =>
        id is not null && (id == Ids.Party || session.State.PartyIds.Contains(id) || id == session.State.PlayerId);

    /// <summary>
    /// A fact as a sentence on the page of <paramref name="pageId"/>. On the subject's own page the subject is left
    /// out ("Serves as census taker"); on any other page (the fact was found through its object) the subject is
    /// named, so "ledger held_by Grag" reads "The ledger is held by Grag" on Grag's page, not "Is held by Grag".
    /// </summary>
    static string JFactText(StoryState story, Fact f, string? pageId = null)
    {
        if (!string.IsNullOrWhiteSpace(f.Text)) return Sentence(f.Text!.Trim().TrimStart('—', '–', '-', ' '));
        string obj = f.Object is { Length: > 0 } o ? story.Register.NameOf(o) : f.Value ?? "";
        string phrase = Loc.Language == "es" && EsPhrases.TryGetValue(f.Predicate, out var es) ? es : story.Facts.Predicates.Find(f.Predicate)?.Phrase is { Length: > 0 } p ? p : f.Predicate.Replace('_', ' ');
        string subject = pageId is not null && f.Subject != pageId && f.Subject.Length > 0 ? story.Register.NameOf(f.Subject) : "";
        if (subject == f.Subject && subject.Contains(':')) subject = "";   // an unnamed id is not something to print
        return Sentence($"{subject} {phrase} {obj}".Trim().TrimStart('—', '–', '-', ' '));
    }

    static readonly Dictionary<string, string> EsPhrases = new()
    {
        ["is_a"] = "es", ["located_at"] = "está en", ["status"] = "está", ["holds_role"] = "trabaja de", ["member_of"] = "pertenece a", ["leads"] = "dirige", ["wants"] = "quiere:",
        ["fears"] = "teme:", ["related_to"] = "tiene que ver con", ["owes"] = "debe", ["held_by"] = "está en manos de", ["owns_lore"] = "saber:", ["describes"] = "detalle:", ["did"] = "hizo:",
        ["caused"] = "causó", ["witnessed"] = "presenció", ["states_that"] = "—",
    };

    static string PlaceKind(string kind) => Loc.Language != "es" ? kind : kind switch
    {
        "dungeon" => "mazmorra", "crypt" => "cripta", "temple" => "templo", "sewer" => "alcantarillas", "mine" => "mina", "cave" => "cueva", "forest" => "bosque", "swamp" => "pantano",
        "road" => "camino", "camp" => "campamento", "village" => "pueblo", "interior" => "interior", "tavern" => "taberna", "house" => "casa", "shop" => "tienda", "manor" => "casona",
        "tower" => "torre", "ruin" => "ruinas", _ => kind,
    };

    static string JFactSource(Fact f)
    {
        bool es = Loc.Language == "es";
        return f.Kind switch
        {
            FactKind.Rumor => es ? "rumor" : "rumour", FactKind.Claim => es ? "según dicen" : "claimed",
            FactKind.Belief => es ? "se cree" : "believed", FactKind.Intent => es ? "intención" : "intent", _ => "",
        };
    }

    static List<FactVm> JFacts(StoryState story, string id, int max = 12)
    {
        var list = new List<FactVm>();
        foreach (var f in story.Facts.About(id, Viewer.Party).Where(f => f.IsLive && PlayerJournal.WorthWriting(f)).OrderByDescending(f => f.Importance).ThenByDescending(f => f.RecordedSeq))
        {
            string text = JFactText(story, f, id);
            if (text.Length == 0 || list.Any(x => x.Text == text)) continue;
            list.Add(new FactVm(text, JFactSource(f)));
            if (list.Count >= max) break;
        }
        return list;
    }

    public static JournalVm Journal(GameSession session, SceneView v, string rulesQuery = "")
    {
        var state = session.State;
        var story = state.Story;
        var reg = story.Register;

        // ── story ──
        var told = PlayerJournal.Scenes(story);
        var scenes = told.Select((x, n) => new SceneSummaryVm(x.SceneId, x.WorldMinutes is long at ? JWhen(at) : "", "",
            x.LocationId.Length > 0 ? Sentence(reg.NameOf(x.LocationId)) : Loc.T("journal.story.scene_n", n + 1), x.Text, x.OpenPoints)).ToList();
        // without a summary of the whole, the last scenes told back in order are the story so far
        string recap = (story.Summaries.Latest(SummaryLevel.Adventure, true) ?? story.Summaries.Latest(SummaryLevel.Session, true))?.Text
            ?? (told.Count > 0 ? string.Join("\n\n", told.TakeLast(6).Select(x => x.Text)) : Loc.T("journal.story.none"));
        var storyVm = new StoryVm(recap, scenes);

        // ── threads ──
        var threads = new List<ThreadVm>();
        foreach (var (t, question, notes, outcome) in PlayerJournal.Threads(story))
        {
            string status = t.Status switch { ThreadStatus.Resolved => "resolved", ThreadStatus.Failed => "failed", _ => question ? "question" : "open" };
            string giver = t.Giver is { Length: > 0 } g && reg.Get(g) is { KnownToParty: true } ge ? ge.Name : "";
            string where = string.Join(", ", t.ActiveAt.Select(reg.Get).Where(e => e is { KnownToParty: true }).Select(e => e!.Name));
            var objectives = t.Objectives.Select(o => new ObjectiveVm(o.Text, o.DoneAtEvent is not null ? "done" : status == "failed" ? "failed" : "open")).ToList();
            threads.Add(new ThreadVm(t.Id, Sentence(t.Title), "", status, giver, giver.Length > 0 ? PortraitKey(t.Giver!) : "", where, false, objectives, outcome,
                notes.Select(n => new FactVm(n.Text, JWhen(n.WorldMinutes))).ToList()));
        }

        // ── clues: the words that showed them, never which secret they belong to ──
        var clues = story.Trackers.Secrets.SelectMany(s => s.CluesPlanted.Select((c, i) => (Clue: c, s.Revealed, Key: $"{s.Id}#{i}")))
            .Where(x => x.Clue.Text.Length > 0).OrderByDescending(x => x.Clue.WorldMinutes ?? 0).ThenByDescending(x => x.Clue.Scene)
            .Select(x => new ClueVm(x.Key, Sentence(x.Clue.Text.Trim()), x.Clue.WorldMinutes is long at ? JWhen(at) : "",
                x.Clue.LocationId.Length > 0 ? reg.NameOf(x.Clue.LocationId) : "", x.Revealed)).ToList();

        // ── people ──
        var inView = v.Creatures.ToDictionary(c => c.Id, c => c);
        var people = new List<PersonVm>();
        foreach (var e in reg.OfKind(EntityKinds.Npc))
        {
            bool visible = inView.TryGetValue(e.Id, out var cv);
            if (!e.KnownToParty && !visible) continue;
            if (state.PartyIds.Contains(e.Id)) continue;
            bool met = visible || e.LastSeenScene >= 0;
            var rel = story.Relationships.Find(e.Id);
            string attitude = cv?.Attitude ?? (rel is null ? "indifferent" : rel.Attitude.ToString().ToLowerInvariant());
            string faction = met && e.Sheet?.FactionId is { Length: > 0 } fid && reg.Get(fid) is { KnownToParty: true } fe ? fe.Name : "";
            string lastSeen = visible ? HereNow : e.LastSeenWorldMinutes is long m ? JWhen(m) : "";
            // A stranger's page carries what is seen and nothing that was told of the name they have not given.
            bool stranger = story.Unnamed.ContainsKey(e.Id);
            if (stranger && !met) continue;
            people.Add(new PersonVm(e.Id, story.PublicName(e.Id), met ? PlayerJournal.Occupation(story, e.Id) : "", PortraitKey(e.Id), met, attitude, AttitudeWord(attitude), faction,
                met ? PlayerJournal.Look(story, e.Id) : "", stranger ? Array.Empty<FactVm>() : JFacts(story, e.Id), "", lastSeen));
        }
        // someone in view the register does not know (a spawned creature)
        foreach (var c in v.Creatures)
            if (people.All(p => p.Id != c.Id) && c.Kind != "monster" && c.CreatureType == "humanoid")
                people.Add(new PersonVm(c.Id, c.Name, "", PortraitKey(c.Id), true, c.Attitude, AttitudeWord(c.Attitude), "", c.Look, Array.Empty<FactVm>(), "", HereNow));
        // companions travelling with the party
        foreach (var p in v.Party.Where(p => !p.IsPlayer))
        {
            var e = reg.Get(p.Sheet.Id);
            people.Insert(0, new PersonVm(p.Sheet.Id, p.Sheet.Name, PlayerJournal.Occupation(story, p.Sheet.Id), PortraitKey(p.Sheet.Id), true, "party", Loc.Language == "es" ? "te acompaña" : "companion", "",
                PlayerJournal.Look(story, p.Sheet.Id), JFacts(story, p.Sheet.Id), "", Loc.Language == "es" ? "Contigo" : "With you"));
        }

        // ── places ──
        var places = new List<PlaceVm>();
        var placeIds = new List<string>();
        foreach (var e in reg.OfKind(EntityKinds.Location))
            if (e.KnownToParty || state.Locations.ContainsKey(e.Id)) placeIds.Add(e.Id);
        foreach (var id in state.Locations.Keys) if (!placeIds.Contains(id)) placeIds.Add(id);
        foreach (string id in placeIds)
        {
            var e = reg.Get(id);
            state.Locations.TryGetValue(id, out var map);
            bool visited = map is not null && map.Explored.Any(x => x);
            var links = new List<PlaceLinkVm>();
            if (map is not null)
                foreach (var x in map.Exits)
                {
                    if (x.Hidden || x.ToLocationId is not { Length: > 0 } to) continue;
                    if (!x.Cells.Any(c => map.InBounds(c) && map.Explored[map.Index(c)])) continue;
                    string toName = state.Locations.TryGetValue(to, out var tm) ? tm.Name : reg.Get(to) is { KnownToParty: true } te ? te.Name : x.Label;
                    links.Add(new PlaceLinkVm(to, toName, x.Label));
                }
            string name = map?.Name is { Length: > 0 } mn ? mn : e?.Name ?? id;
            string summary = visited ? map!.Description : "";   // the one-line of a place is the DM's note on it
            places.Add(new PlaceVm(id, name, PlaceKind(map?.Kind ?? ""), summary, visited, id == state.CurrentLocationId, links, JFacts(story, id, 8).Select(f => f.Text).ToList()));
        }

        // ── clocks ──
        var clocks = new List<ClockVm>();
        foreach (var c in story.Trackers.Clocks)
        {
            int delivered = Math.Min(c.PortentsDelivered, c.Portents.Count);
            if (delivered <= 0) continue;
            string owner = c.OwnerId is { Length: > 0 } oid && reg.Get(oid) is { KnownToParty: true } oe ? oe.Name : "";
            clocks.Add(new ClockVm(c.Id, c.Name, owner, c.Segments, Math.Clamp(c.Filled, 0, c.Segments), c.Portents[delivered - 1], true, "",
                c.Portents.Take(delivered).ToList()));
        }

        // ── promises ──
        var promises = new List<PromiseVm>();
        foreach (var p in story.Trackers.Promises)
        {
            if (!JIsParty(session, p.By) && !JIsParty(session, p.To)) continue;
            string other = JIsParty(session, p.By) ? p.To : p.By;
            string status = p.Status switch { PromiseStatus.Kept => "kept", PromiseStatus.Broken => "broken", _ => "made" };
            string due = p.Due.WorldMinutes is long dm ? JWhen(dm) : p.Due.Condition ?? "";
            promises.Add(new PromiseVm(p.Id, p.Terms, reg.NameOf(other), JIsParty(session, other) ? "" : PortraitKey(other), status, JWhen(p.MadeAtWorldMinutes), due,
                p.Status is PromiseStatus.Kept or PromiseStatus.Broken ? p.ResolutionNote ?? "" : ""));
        }

        // ── rulings ──
        var rulings = new List<RulingVm>();
        var rules = session.Packs.Rules;
        foreach (var r in state.Rulings.AsEnumerable().Reverse().Take(60))
        {
            string check = r.Skill is { Length: > 0 } sk ? (rules.Skills.TryGetValue(sk, out var sd) ? sd.Name : Title(sk)) : r.Ability is { Length: > 0 } ab ? Title(ab) : "";
            string title = r.Intent.Length > 0 ? Sentence(r.Intent) : check;
            rulings.Add(new RulingVm("r" + r.Id, title, r.Basis, JWhen(r.WorldMinutes), r.RuleIds.Count > 0 ? "srd" : "house", check,
                state.Settings.ShowDcs ? r.Dc : 0, r.Outcome.Replace('_', ' '), r.Approach, r.RuleIds.FirstOrDefault() ?? ""));
        }

        return new JournalVm(state.Meta.Title, JWhen(state.WorldMinutes), storyVm, threads, people, places, clocks, promises, rulings, Rules(session.Packs, rulesQuery), clues);
    }

    static readonly string[] JDefaultRules = { "ability check", "advantage", "attack roll", "cover", "hiding", "grappled", "opportunity attack", "short rest", "long rest", "concentration" };

    static RuleCardVm JCard(RuleLibrary lib, RuleCard c)
    {
        var sb = new System.Text.StringBuilder();
        void Part(string head, string text) { if (!string.IsNullOrWhiteSpace(text)) { if (sb.Length > 0) sb.Append("\n\n"); if (head.Length > 0) sb.Append("[b]").Append(head).Append("[/b] "); sb.Append(UiKit.Esc(text.Trim())); } }
        Part("", c.Rule);
        Part("The DM decides:", c.DmDecides);
        Part("The engine resolves:", c.EngineResolves);
        Part("Common mistakes:", c.CommonMistakes);
        foreach (var n in c.Notes) Part("Ruling:", n.Text);
        int page = c.Anchors.Count > 0 ? c.Anchors[0].PdfPage : 0;
        var related = c.Requires.Select(lib.GetCard).Where(x => x is not null).Select(x => new RuleLinkVm(x!.Id, x.Title)).ToList();
        return new RuleCardVm(c.Id, c.Title, Sentence(c.Kind), sb.ToString(), c.Provenance == "srd-text" ? "SRD 5.2.1" : c.Provenance, page, related);
    }

    public static RulesInspectorVm Rules(GamePacks packs, string query, string selectedRef = "")
    {
        var lib = packs.Knowledge;
        if (lib is null) return new RulesInspectorVm(query ?? "", Array.Empty<RuleCardVm>(), selectedRef);
        query = (query ?? "").Trim();
        var cards = new List<RuleCard>();
        void Add(RuleCard? c) { if (c is not null && cards.All(x => x.Id != c.Id)) cards.Add(c); }
        try
        {
            if (query.Length > 0)
                foreach (var h in lib.SearchCards(query, 14)) Add(lib.GetCard(h.Id));
            else
                foreach (string q in JDefaultRules) Add(lib.SearchCards(q, 1).Select(h => lib.GetCard(h.Id)).FirstOrDefault());
        }
        catch (Exception) { /* an odd query must never break the journal */ }
        if (selectedRef.Length > 0) Add(lib.GetCard(selectedRef));
        return new RulesInspectorVm(query, cards.Select(c => JCard(lib, c)).ToList(), selectedRef);
    }

    public static List<NarrationLineVm> Transcript(SceneView v)
    {
        var list = new List<NarrationLineVm>();
        string playerName = v.Party.FirstOrDefault(p => p.IsPlayer)?.Sheet.Name ?? "";
        foreach (var j in v.RecentJournal)
        {
            string id = "j" + j.Seq;
            switch (j.Kind)
            {
                case "player":
                    list.Add(new NarrationLineVm(id, NarrationKind.Player, j.Text, v.PlayerId, playerName, PortraitKey(v.PlayerId)));
                    break;
                case "speech":
                {
                    string sid = j.SpeakerId ?? "";
                    bool companion = v.Party.Any(p => p.Sheet.Id == sid && !p.IsPlayer);
                    list.Add(new NarrationLineVm(id, companion ? NarrationKind.Companion : NarrationKind.NpcSpeech, j.Text, sid, j.Speaker, sid.Length > 0 ? PortraitKey(sid) : ""));
                    break;
                }
                case "narration":
                    list.Add(new NarrationLineVm(id, NarrationKind.Narration, j.Text));
                    break;
                case "roll":
                    list.Add(new NarrationLineVm(id, NarrationKind.Roll, j.Speaker.Length > 0 ? $"{j.Speaker} — {j.Text}" : j.Text));
                    break;
                default:
                    list.Add(new NarrationLineVm(id, NarrationKind.System, j.Text));
                    break;
            }
        }
        return list;
    }
}
