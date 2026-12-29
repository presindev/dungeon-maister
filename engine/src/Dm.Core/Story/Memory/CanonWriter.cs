using Dm.Core.Story.Text;

namespace Dm.Core.Story.Memory;

public sealed class AppliedChange
{
    public int Proposal { get; set; }
    public string Kind { get; set; } = "";
    /// <summary>Id of the thing created or changed (fact, entity, promise, thread, clock…).</summary>
    public string Id { get; set; } = "";
    public string Note { get; set; } = "";
}

public sealed class ApplyResult
{
    public List<AppliedChange> Applied { get; set; } = new();
    /// <summary>Proposals that passed validation but were refused by a store at commit (should be rare; logged, not retried).</summary>
    public List<Rejection> Refused { get; set; } = new();
    /// <summary>Temporary reference → minted entity id.</summary>
    public Dictionary<string, string> NewIds { get; set; } = new();
    public List<ClockTickResult> ClockTicks { get; set; } = new();
}

/// <summary>
/// Commits the accepted proposals of a validated response into the story state. The engine writes; the model
/// only proposed. Call inside the same transaction that persists the committing event.
/// </summary>
public static class CanonWriter
{
    public static ApplyResult Apply(DmResponse response, ValidationResult validation, ValidationContext ctx)
    {
        var s = ctx.State;
        var result = new ApplyResult();
        string ev = ctx.EventId;
        if (string.IsNullOrWhiteSpace(ev)) throw new ArgumentException("ValidationContext.EventId is required to commit.");
        long now = s.Scene.WorldMinutes;
        int scene = s.Scene.Number;
        string Map(string? id) => id is not null && result.NewIds.TryGetValue(id, out var real) ? real : id ?? "";
        string? MapN(string? id) => id is null ? null : Map(id);
        void Done(int i, string kind, string id, string note = "") => result.Applied.Add(new AppliedChange { Proposal = i, Kind = kind, Id = id, Note = note });
        void Refuse(int i, string code, string message) => result.Refused.Add(new Rejection { Code = code, Proposal = i, Message = message });

        // Introductions first, so later proposals can refer to the new entities.
        for (int i = 0; i < response.Proposals.Count; i++)
        {
            var p = response.Proposals[i];
            if (p.Kind != ProposalKinds.IntroduceEntity || validation.IsRejected(i)) continue;
            string prefix = p.EntityKind switch { EntityKinds.Location => Ids.Location, EntityKinds.Item => Ids.Item, EntityKinds.Faction => Ids.Faction, _ => Ids.Npc };
            string slug = TextNorm.Slug(p.Role is { Length: > 0 } ? p.Role : p.Name).Replace('-', '_');
            if (slug.Length == 0) slug = "entity";
            string id = Ids.Make(prefix, slug);
            for (int n = 2; s.Register.Contains(id); n++) id = Ids.Make(prefix, $"{slug}_{n}");
            var e = s.Register.Add(new Entity
            {
                Id = id, Kind = p.EntityKind!, Name = p.Name!.Trim(), ShortName = p.ShortName, OneLine = p.OneLine ?? "", IntroducedEvent = ev, KnownToParty = true,
                LastSeenScene = scene, LastSeenWorldMinutes = now,
                Sheet = p.EntityKind == EntityKinds.Npc ? new NpcSheet { Role = p.Role ?? "", Culture = p.Culture, Voice = p.Voice ?? new VoiceSheet(), StatBlockRef = p.StatBlockRef } : null,
            });
            if (!string.IsNullOrWhiteSpace(p.EntityId)) result.NewIds[p.EntityId!] = id;
            if (p.EntityKind == EntityKinds.Npc)
            {
                string presence = p.PresenceOf(response.Lines.Any(l => l.SpeakerId == p.EntityId || l.SpeakerId == id));
                s.Facts.Assert(new FactDraft { Subject = id, Predicate = Predicates.Status, Value = presence == "dead" ? "dead" : "alive", Visibility = FactVisibility.Party, Knowers = { id }, ValidFrom = now, Source = FactSources.Engine, EventId = ev });
                if (p.Role is { Length: > 0 })
                {
                    s.Register.AddAlias(id, "the " + p.Role, AliasKinds.Description, ev);
                    s.Facts.Assert(new FactDraft { Subject = id, Predicate = Predicates.HoldsRole, Value = p.Role, Visibility = FactVisibility.Party, Knowers = { id }, ValidFrom = now, Source = FactSources.Engine, EventId = ev });
                }
                if (presence == "here") s.EnterScene(id, ev);
                if (presence != "dead") s.Relationships.Ensure(id);
            }
            Done(i, p.Kind, e.Id, e.Name);
        }

        for (int i = 0; i < response.Proposals.Count; i++)
        {
            var p = response.Proposals[i];
            if (validation.IsRejected(i)) continue;
            switch (p.Kind)
            {
                case ProposalKinds.EstablishFact:
                {
                    var vis = p.Visibility ?? FactVisibility.Party;
                    var r = s.Facts.Assert(new FactDraft
                    {
                        Subject = Map(p.Subject), Predicate = p.Predicate!, Object = MapN(p.Object), Value = p.Value, Text = p.Text, Kind = p.FactKind ?? FactKind.Truth,
                        Holder = MapN(p.Holder), Visibility = vis, Knowers = (p.Knowers ?? new List<string>()).Select(Map).ToList(), ValidFrom = now, Source = FactSources.DmProposal,
                        EventId = ev, EvidenceQuote = p.Quote, EvidenceUtt = null, Basis = p.Basis ?? new List<string>(), Supersedes = p.Supersedes, Importance = 2,
                    });
                    if (!r.Ok) { Refuse(i, r.Code!, r.Message!); break; }
                    // Everyone present witnessed what was said or shown aloud.
                    if (vis == FactVisibility.Party)
                        foreach (var witness in s.Scene.Present.Where(x => Ids.Is(x, Ids.Npc))) s.Facts.AddKnower(r.Fact!.Id, witness, ev, "present");
                    s.Scene.FactsEstablished.Add(r.Fact!.Id);
                    Done(i, p.Kind, r.Fact.Id);
                    break;
                }
                case ProposalKinds.RevealSecret:
                {
                    var sec = s.Trackers.Secret(p.SecretId);
                    string factId = sec?.TruthFactId ?? p.SecretId!;
                    if (sec is not null) s.Trackers.RevealSecret(sec.Id, ev);
                    var fact = s.Facts.Get(factId);
                    if (fact is not null)
                    {
                        s.Facts.AddKnower(factId, Ids.Party, ev, "revealed");
                        fact.EvidenceQuote ??= p.Quote;
                        foreach (var witness in s.Scene.Present.Where(x => Ids.Is(x, Ids.Npc)))
                        {
                            s.Facts.AddKnower(factId, witness, ev, "present at reveal");
                            if (sec is not null && !sec.KnownBy.Contains(witness)) sec.KnownBy.Add(witness);
                        }
                    }
                    if (s.Register.Get(p.SecretId) is { } e) e.KnownToParty = true;
                    Done(i, p.Kind, p.SecretId!);
                    break;
                }
                case ProposalKinds.PlantClue:
                {
                    var clue = s.Bible.Clues.FirstOrDefault(c => c.Id == p.ClueId);
                    string secretId = clue?.Reveals ?? p.SecretId!;
                    if (!s.Trackers.PlantClue(secretId, clue?.Id, p.Quote ?? clue?.Form ?? "", ev, scene, now, s.Scene.LocationId)) { Refuse(i, "CLUE_NOT_PLANTED", $"Clue for '{secretId}' could not be recorded."); break; }
                    if (clue is not null) s.CluesUsed.Add(clue.Id);
                    Done(i, p.Kind, clue?.Id ?? secretId);
                    break;
                }
                case ProposalKinds.MakePromise:
                {
                    var promise = s.Trackers.MakePromise(Map(p.By), Map(p.To), p.Terms!, new Deadline { WorldMinutes = p.DueWorldMinutes, Condition = p.DueCondition }, ev, now,
                        p.Quote is null ? null : new QuotedTerms { Text = p.Quote });
                    promise.Witnesses = (p.Witnesses ?? s.Scene.Present.Where(x => x != promise.By && x != promise.To).ToList()).Select(Map).ToList();
                    promise.Linked = (p.Linked ?? new List<string>()).Select(Map).ToList();
                    s.Register.Add(new Entity { Id = promise.Id, Kind = EntityKinds.Promise, Name = p.Terms!, OneLine = $"promise by {s.Register.NameOf(promise.By)}", IntroducedEvent = ev });
                    Done(i, p.Kind, promise.Id);
                    break;
                }
                case ProposalKinds.ResolvePromise:
                {
                    var outcome = p.Outcome switch { "kept" => PromiseStatus.Kept, "broken" => PromiseStatus.Broken, _ => PromiseStatus.Released };
                    if (!s.Trackers.ResolvePromise(p.PromiseId!, outcome, ev, p.Reason)) { Refuse(i, "PROMISE_NOT_OPEN", $"Promise '{p.PromiseId}' could not be resolved."); break; }
                    Done(i, p.Kind, p.PromiseId!, p.Outcome!);
                    break;
                }
                case ProposalKinds.OpenThread:
                {
                    if (p.ThreadType == ThreadTypes.LooseEnd && s.Trackers.OpenLooseEnds().Count >= ThreadTypes.MaxOpenLooseEnds)
                    {
                        Refuse(i, "LOOSE_END_CAP", "Enough loose ends are open; pay one off or close it before recording another.");
                        break;
                    }
                    var t = s.Trackers.OpenThread(p.Title!, p.ThreadType ?? "thread", ev, scene, now);
                    t.OpenedTurn = t.LastTouchedTurn = s.Drama.Turn;
                    if (t.IsLooseEnd) t.KnownToParty = false;   // the DM's bookkeeping, not a goal the party holds
                    t.Stakes = p.Stakes ?? "";
                    t.Linked = (p.Linked ?? new List<string>()).Select(Map).ToList();
                    t.Objectives = (p.Objectives ?? new List<string>()).Select(o => new Objective { Text = o }).ToList();
                    if (s.Scene.LocationId.Length > 0) t.ActiveAt.Add(s.Scene.LocationId);
                    if (p.DueWorldMinutes is not null || p.DueCondition is not null || p.ClockId is not null)
                        t.Deadline = new Deadline { WorldMinutes = p.DueWorldMinutes, Condition = p.DueCondition, ClockId = p.ClockId };
                    s.Register.Add(new Entity { Id = t.Id, Kind = EntityKinds.Thread, Name = t.Title, OneLine = t.Stakes, IntroducedEvent = ev });
                    Done(i, p.Kind, t.Id);
                    break;
                }
                case ProposalKinds.AdvanceThread:
                    if (s.Trackers.AdvanceThread(p.ThreadId!, p.Reason!, ev, scene, now, p.ObjectiveDone)) { s.Trackers.Thread(p.ThreadId)!.LastTouchedTurn = s.Drama.Turn; Done(i, p.Kind, p.ThreadId!); }
                    else Refuse(i, "THREAD_NOT_OPEN", $"Thread '{p.ThreadId}' could not be advanced.");
                    break;
                case ProposalKinds.CloseThread:
                    if (s.Trackers.CloseThread(p.ThreadId!, p.Resolved ?? false, p.Reason!, ev, scene, now)) Done(i, p.Kind, p.ThreadId!, p.Resolved == true ? "resolved" : "failed");
                    else Refuse(i, "THREAD_NOT_OPEN", $"Thread '{p.ThreadId}' could not be closed.");
                    break;
                case ProposalKinds.RequestClockTick:
                {
                    var tick = s.Trackers.TickClock(p.ClockId!, p.Delta ?? 0, p.Why ?? "", ev, now, scene);
                    result.ClockTicks.Add(tick);
                    if (s.Trackers.Clock(p.ClockId) is { } clock) clock.LastEngagedScene = scene;
                    Done(i, p.Kind, p.ClockId!, $"{tick.Applied:+0;-0;0}");
                    break;
                }
                case ProposalKinds.AdjustAttitude:
                {
                    var r = s.Relationships.ShiftAttitude(p.NpcId!, p.Delta ?? 0, ev, p.Why ?? "", scene, now);
                    if (r.Ok) Done(i, p.Kind, p.NpcId!); else Refuse(i, r.Code!, r.Message!);
                    break;
                }
                case ProposalKinds.AdjustRelationship:
                {
                    var r = s.Relationships.ApplyDelta(p.NpcId!, p.Axis!.Value, p.Delta ?? 0, ev, p.Why ?? "", scene, now);
                    if (r.Ok) Done(i, p.Kind, p.NpcId!, $"{p.Axis} {r.Applied:+0;-0;0}"); else Refuse(i, r.Code!, r.Message!);
                    break;
                }
                case ProposalKinds.NpcLearns:
                    s.Facts.AddKnower(p.FactId!, Map(p.NpcId), ev, p.Why);
                    if (s.Trackers.Secrets.FirstOrDefault(x => x.TruthFactId == p.FactId) is { } learned && !learned.KnownBy.Contains(Map(p.NpcId))) learned.KnownBy.Add(Map(p.NpcId));
                    Done(i, p.Kind, p.FactId!);
                    break;
                case ProposalKinds.AddAlias:
                    if (s.Register.AddAlias(Map(p.EntityId), p.Alias!, AliasKinds.PlayerPhrase, ev)) Done(i, p.Kind, Map(p.EntityId), p.Alias!);
                    break;
                case ProposalKinds.SetFlag:
                    if (!s.Flags.Contains(p.Flag!)) s.Flags.Add(p.Flag!);
                    Done(i, p.Kind, p.Flag!);
                    break;
            }
        }
        return result;
    }

    /// <summary>
    /// Engine-side state changes that are not proposals: a death, a move, an item changing hands. They supersede
    /// whatever was live. Returns the new fact.
    /// </summary>
    public static Fact SetState(StoryState s, string subject, string predicate, string? obj, string? value, string eventId, FactVisibility visibility = FactVisibility.Party)
    {
        var r = s.Facts.Assert(new FactDraft
        {
            Subject = subject, Predicate = predicate, Object = obj, Value = value, Visibility = visibility, ValidFrom = s.Scene.WorldMinutes,
            Source = FactSources.Engine, EventId = eventId, AutoSupersede = true,
        });
        if (!r.Ok) throw new InvalidOperationException($"State fact rejected ({r.Code}): {r.Message}");
        if (visibility == FactVisibility.Party)
            foreach (var witness in s.Scene.Present.Where(x => Ids.Is(x, Ids.Npc))) s.Facts.AddKnower(r.Fact!.Id, witness, eventId, "present");
        s.Scene.FactsEstablished.Add(r.Fact!.Id);
        return r.Fact;
    }
}
