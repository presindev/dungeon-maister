using Dm.Core.Story.Bible;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.Story.Oracle;

namespace Dm.Core.Story;

/// <summary>Builds the initial <see cref="StoryState"/> from a named, validated bible: register, canon, trackers, relationships.</summary>
public static class StoryBootstrap
{
    /// <summary>Subject id for facts about the world at large.</summary>
    public const string World = "world";

    public static StoryState Create(OracleHand hand, AdventureBible bible, PredicateCatalog predicates, NameRegistry names,
        IEnumerable<PartyMember>? party = null, IEnumerable<string>? vocabulary = null)
    {
        var s = new StoryState { Hand = hand, Bible = bible, Facts = new FactStore(predicates), Names = names };
        const string ev = Ids.GenesisEvent;
        var opening = new HashSet<string>(bible.Opening.PresentNpcIds);
        if (vocabulary is not null) s.Register.Vocabulary.AddRange(vocabulary);

        void Fact(FactDraft d)
        {
            d.Source = FactSources.Generator;
            d.EventId = ev;
            var r = s.Facts.Assert(d);
            if (!r.Ok) throw new InvalidOperationException($"Bootstrap fact rejected ({r.Code}): {r.Message}");
        }

        // People who know a truth or secret: those who list it, plus members of a faction that knows it.
        var knowers = new Dictionary<string, List<string>>();
        void Knows(string factId, string who)
        {
            if (!knowers.TryGetValue(factId, out var list)) knowers[factId] = list = new List<string>();
            if (!list.Contains(who)) list.Add(who);
        }
        foreach (var n in bible.Npcs) foreach (var k in n.Knows) Knows(k, n.Id);
        foreach (var f in bible.Factions)
            foreach (var k in f.Knows)
            {
                Knows(k, f.Id);
                foreach (var n in bible.Npcs.Where(n => n.FactionId == f.Id)) Knows(k, n.Id);
            }
        List<string> KnowersOf(string id) => knowers.TryGetValue(id, out var l) ? new List<string>(l) : new List<string>();

        foreach (var m in party ?? Enumerable.Empty<PartyMember>())
        {
            s.Party.Add(m);
            var e = s.Register.Add(new Entity { Id = m.Id, Kind = EntityKinds.Pc, Name = m.Name, OneLine = m.OneLine, IntroducedEvent = ev });
            foreach (var a in m.Aliases) s.Register.AddAlias(e.Id, a);
        }

        foreach (var t in bible.Truths)
        {
            bool pub = t.Visibility == "public";
            var k = KnowersOf(t.Id);
            if (pub) k.Add(Ids.Everyone);
            Fact(new FactDraft { Id = t.Id, Subject = World, Predicate = Predicates.StatesThat, Value = t.Text, Text = t.Text, Visibility = pub ? FactVisibility.Party : FactVisibility.DmOnly, Knowers = k, Importance = 3 });
        }

        foreach (var f in bible.Factions)
        {
            var e = s.Register.Add(new Entity { Id = f.Id, Kind = EntityKinds.Faction, Name = f.Name, OneLine = f.OneLine.Length > 0 ? f.OneLine : f.Kind, IntroducedEvent = ev, KnownToParty = false });
            if (f.Kind.Length > 0) s.Register.AddAlias(e.Id, "the " + f.Kind, AliasKinds.Description, ev);
            Fact(new FactDraft { Subject = f.Id, Predicate = Predicates.Wants, Value = f.Goal, Knowers = bible.Npcs.Where(n => n.FactionId == f.Id).Select(n => n.Id).ToList() });
            s.Relationships.Ensure(f.Id, Ids.Party, f.AttitudeToParty);
            if (f.Clock is { } c)
            {
                s.Trackers.Clocks.Add(new StoryClock
                {
                    Id = c.Id, Name = c.Label, OwnerId = f.Id, Segments = c.Segments, Filled = c.Filled, Portents = new List<string>(c.Portents),
                    AdvancesOn = new List<string>(c.TickOn), ReducesOn = new List<string>(c.ReduceOn), ConsequenceAtFull = c.ConsequenceAtFull, EndingId = c.EndingId,
                    PortentsDelivered = c.Filled,
                });
                s.Register.Add(new Entity { Id = c.Id, Kind = EntityKinds.Clock, Name = c.Label, OneLine = c.ConsequenceAtFull, IntroducedEvent = ev, KnownToParty = false });
            }
        }

        foreach (var l in bible.Locations)
        {
            bool start = l.Id == bible.StartLocationId;
            var e = s.Register.Add(new Entity { Id = l.Id, Kind = EntityKinds.Location, Name = l.Name, OneLine = l.Summary, IntroducedEvent = ev, KnownToParty = start });
            if (l.Epithet.Length > 0) s.Register.AddAlias(e.Id, l.Epithet, AliasKinds.Description, ev);
            string kind = l.Spec.Theme is { Length: > 0 } theme ? $"{l.Spec.Kind} ({theme})" : l.Spec.Kind;
            Fact(new FactDraft { Subject = l.Id, Predicate = Predicates.IsA, Value = kind, Visibility = start ? FactVisibility.Party : FactVisibility.DmOnly });
            Fact(new FactDraft { Subject = l.Id, Predicate = Predicates.Describes, Value = l.Summary, Visibility = start ? FactVisibility.Party : FactVisibility.DmOnly });
        }

        foreach (var n in bible.Npcs)
        {
            bool met = opening.Contains(n.Id);
            var vis = met ? FactVisibility.Party : FactVisibility.DmOnly;
            var e = s.Register.Add(new Entity
            {
                Id = n.Id, Kind = EntityKinds.Npc, Name = n.Name, ShortName = n.ShortName, OneLine = n.OneLine, IntroducedEvent = ev, KnownToParty = met,
                Sheet = new NpcSheet
                {
                    Role = n.Role, Culture = n.Culture, Gender = n.Gender, FactionId = n.FactionId, Method = n.Method, Appearance = n.Appearance,
                    Voice = Dm.Core.Common.Json.Clone(n.Voice), StatBlockRef = n.StatBlockRef, Companion = bible.Companions.Any(c => c.NpcId == n.Id),
                },
            });
            if (n.Occupation.Length > 0)
            {
                s.Register.AddAlias(e.Id, "the " + n.Occupation, AliasKinds.Description, ev);
                Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.HoldsRole, Value = n.Occupation, Visibility = vis, Knowers = { n.Id } });
            }
            Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.Status, Value = n.Status, Visibility = vis, Knowers = { n.Id } });
            if (n.Status != "dead" && n.Status != "missing")
                Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.LocatedAt, Object = n.HomeLocationId, Visibility = vis, Knowers = { n.Id } });
            if (n.FactionId is not null)
            {
                Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.MemberOf, Object = n.FactionId, Visibility = vis, Knowers = { n.Id } });
                if (bible.Faction(n.FactionId)?.LeaderNpcId == n.Id)
                    Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.Leads, Object = n.FactionId, Visibility = vis, Knowers = { n.Id } });
            }
            Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.Wants, Value = n.Want, Knowers = { n.Id } });
            if (n.Fear.Length > 0) Fact(new FactDraft { Subject = n.Id, Predicate = Predicates.Fears, Value = n.Fear, Knowers = { n.Id } });
            s.Relationships.Ensure(n.Id, Ids.Party, n.AttitudeToParty);
        }

        foreach (var i in bible.Items)
        {
            // Things on show where play begins are known to the party from the first scene.
            bool seen = i.HeldBy == bible.StartLocationId || opening.Contains(i.HeldBy);
            var vis = seen ? FactVisibility.Party : FactVisibility.DmOnly;
            // The one-line is what anyone can see; the full description may hold what is inside.
            s.Register.Add(new Entity { Id = i.Id, Kind = EntityKinds.Item, Name = i.Name, OneLine = i.Kind, IntroducedEvent = ev, KnownToParty = seen });
            Fact(new FactDraft { Subject = i.Id, Predicate = Predicates.HeldBy, Object = i.HeldBy, Visibility = vis });
            Fact(new FactDraft { Subject = i.Id, Predicate = Predicates.Describes, Value = i.Description });
            Fact(new FactDraft { Subject = i.Id, Predicate = Predicates.Status, Value = "intact", Visibility = vis });
        }

        foreach (var sec in bible.Secrets)
        {
            var k = KnowersOf(sec.Id);
            Fact(new FactDraft { Id = sec.Id, Subject = sec.PointsTo.FirstOrDefault() ?? World, Predicate = Predicates.StatesThat, Value = sec.Text, Text = sec.Text, Knowers = k, Importance = sec.Importance });
            s.Trackers.Secrets.Add(new SecretTrack
            {
                Id = sec.Id, Text = sec.Text, TruthFactId = sec.Id, Importance = sec.Importance, PointsTo = new List<string>(sec.PointsTo), KnownBy = k,
                KeyTerms = new List<string>(sec.KeyTerms), RevealConditions = sec.RevealConditions,
            });
            s.Register.Add(new Entity { Id = sec.Id, Kind = EntityKinds.Secret, Name = sec.Id, OneLine = sec.Text, IntroducedEvent = ev, KnownToParty = false });
        }
        // Personal secrets written as free text become DM-only secrets of their own, so leak detection covers them.
        foreach (var n in bible.Npcs.Where(n => n.Secret.Length > 0 && !n.Secret.StartsWith("sec:", StringComparison.Ordinal)))
        {
            string id = "sec:own_" + Ids.Local(n.Id);
            Fact(new FactDraft { Id = id, Subject = n.Id, Predicate = Predicates.StatesThat, Value = n.Secret, Text = n.Secret, Knowers = { n.Id } });
            s.Trackers.Secrets.Add(new SecretTrack { Id = id, Text = n.Secret, TruthFactId = id, Importance = 1, PointsTo = { n.Id }, KnownBy = { n.Id } });
            s.Register.Add(new Entity { Id = id, Kind = EntityKinds.Secret, Name = id, OneLine = n.Secret, IntroducedEvent = ev, KnownToParty = false });
        }

        foreach (var c in bible.Companions)
            s.Relationships.Companions.Add(new CompanionModel
            {
                NpcId = c.NpcId, Values = Dm.Core.Common.Json.Clone(c.Values), Fears = new List<string>(c.Fears), Expertise = new List<string>(c.Expertise),
                Bonds = new List<string>(c.Bonds), Hook = c.Hook,
            });

        string title = bible.Opening.OpeningThread.Length > 0 ? bible.Opening.OpeningThread : bible.Premise.CentralQuestion;
        var thread = s.Trackers.OpenThread(title, "quest", ev, 0, 0, BibleValidator.OpeningThreadId);
        thread.Stakes = bible.Premise.Stakes;
        thread.ActiveAt.Add(bible.StartLocationId);
        thread.Linked.AddRange(bible.Opening.PresentNpcIds);
        s.Register.Add(new Entity { Id = thread.Id, Kind = EntityKinds.Thread, Name = title, OneLine = bible.Premise.Stakes, IntroducedEvent = ev });

        s.Drama.ChaosFactor = 5;
        return s;
    }
}
