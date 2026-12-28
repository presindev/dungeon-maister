using Dm.Core.Common;

namespace Dm.Core.Story.Memory;

public enum FactKind { Truth, Belief, Rumor, Intent, Claim }

/// <summary>dm_only: the party does not know it. party: the party knows it. known_by: exactly the listed knowers know it.</summary>
public enum FactVisibility { DmOnly, Party, KnownBy }

public static class FactSources
{
    public const string Engine = "engine", Generator = "generator", DmProposal = "dm_proposal", Summariser = "summariser";
    public static readonly string[] All = { Engine, Generator, DmProposal, Summariser };
}

public sealed class FactKnower
{
    public string EntityId { get; set; } = "";
    public string LearnedEvent { get; set; } = "";
    public string? How { get; set; }
}

/// <summary>
/// One narrative fact. A fact is not state: HP, position on the grid, inventory and conditions live in the
/// rules engine. Facts are never overwritten; a newer fact supersedes an older one and end-dates it.
/// </summary>
public sealed class Fact
{
    public string Id { get; set; } = "";
    public string Subject { get; set; } = "";
    public string Predicate { get; set; } = "";
    /// <summary>Entity id the fact points to, or null when <see cref="Value"/> is used.</summary>
    public string? Object { get; set; }
    public string? Value { get; set; }
    /// <summary>Optional rendered sentence; when empty the card renderer builds one from subject/predicate/object.</summary>
    public string? Text { get; set; }
    public FactKind Kind { get; set; } = FactKind.Truth;
    /// <summary>Who believes, repeats, intends or claims it. Null for truths.</summary>
    public string? Holder { get; set; }
    public FactVisibility Visibility { get; set; } = FactVisibility.DmOnly;
    public List<FactKnower> Knowers { get; set; } = new();
    /// <summary>World time in minutes from which it holds; null = since before the campaign.</summary>
    public long? ValidFrom { get; set; }
    public long? ValidTo { get; set; }
    /// <summary>Observation order; never revised.</summary>
    public long RecordedSeq { get; set; }
    public string Source { get; set; } = FactSources.Engine;
    public string EventId { get; set; } = "";
    public string? EvidenceUtt { get; set; }
    public string? EvidenceQuote { get; set; }
    /// <summary>Fact ids a DM-only fact rests on.</summary>
    public List<string> Basis { get; set; } = new();
    public string? Supersedes { get; set; }
    public string? SupersededBy { get; set; }
    /// <summary>1 colour, 2 normal, 3 load-bearing.</summary>
    public int Importance { get; set; } = 2;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsLive => SupersededBy is null && ValidTo is null;

    public bool PartyKnows() => Visibility == FactVisibility.Party || HasKnower(Ids.Party) || HasKnower(Ids.Everyone);

    public bool HasKnower(string entityId)
    {
        foreach (var k in Knowers) if (k.EntityId == entityId) return true;
        return false;
    }

    /// <summary>An NPC knows a fact when listed as a knower, when it is common knowledge, or when it is their own belief/intent/claim.</summary>
    public bool KnownTo(string entityId) =>
        entityId == Ids.Party ? PartyKnows() : HasKnower(entityId) || HasKnower(Ids.Everyone) || (Holder == entityId && Kind != FactKind.Truth);

    [System.Text.Json.Serialization.JsonIgnore]
    public string ObjectOrValue => Object ?? Value ?? "";
}

/// <summary>Input to <see cref="FactStore.Assert"/>; the store assigns id and sequence.</summary>
public sealed class FactDraft
{
    public string Subject { get; set; } = "";
    public string Predicate { get; set; } = "";
    public string? Object { get; set; }
    public string? Value { get; set; }
    public string? Text { get; set; }
    public FactKind Kind { get; set; } = FactKind.Truth;
    public string? Holder { get; set; }
    public FactVisibility Visibility { get; set; } = FactVisibility.DmOnly;
    public List<string> Knowers { get; set; } = new();
    public long? ValidFrom { get; set; }
    public string Source { get; set; } = FactSources.Engine;
    public string EventId { get; set; } = "";
    public string? EvidenceUtt { get; set; }
    public string? EvidenceQuote { get; set; }
    public List<string> Basis { get; set; } = new();
    /// <summary>Id of the live fact this one replaces. Required to change a functional predicate.</summary>
    public string? Supersedes { get; set; }
    /// <summary>Engine-sourced state changes may replace whatever is live without naming it.</summary>
    public bool AutoSupersede { get; set; }
    public int Importance { get; set; } = 2;
    /// <summary>Optional fixed id (bible truths keep their bible ids).</summary>
    public string? Id { get; set; }
}

public sealed class FactPredicate
{
    public string Id { get; set; } = "";
    public string Definition { get; set; } = "";
    /// <summary>Reading direction, e.g. "subject is located at object".</summary>
    public string Direction { get; set; } = "";
    /// <summary>A functional predicate has at most one live value per subject (per holder for beliefs).</summary>
    public bool Functional { get; set; }
    /// <summary>"entity", "value" or "either".</summary>
    public string Object { get; set; } = "either";
    /// <summary>Short verb phrase used when rendering a fact line, e.g. "is at".</summary>
    public string Phrase { get; set; } = "";
    /// <summary>Whether one-hop card expansion may follow this predicate from subject to object.</summary>
    public bool Link { get; set; }
}

/// <summary>The closed predicate vocabulary. Loaded from data (worldpack/oracle/fact-predicates.json) and carried in the save.</summary>
public sealed class PredicateCatalog
{
    public string Version { get; set; } = "";
    public List<FactPredicate> Predicates { get; set; } = new();

    public FactPredicate? Find(string id)
    {
        foreach (var p in Predicates) if (p.Id == id) return p;
        return null;
    }

    public bool IsFunctional(string id) => Find(id)?.Functional ?? false;

    public static PredicateCatalog FromJson(string json)
    {
        var catalog = Json.Deserialize<PredicateCatalog>(json);
        var problems = catalog.Validate();
        if (problems.Count > 0) throw new FormatException("Invalid predicate catalog: " + string.Join("; ", problems));
        return catalog;
    }

    public static PredicateCatalog Load(string path) => FromJson(File.ReadAllText(path));

    /// <summary>The manual's lint: closed, defined, directed, no duplicates.</summary>
    public List<string> Validate()
    {
        var problems = new List<string>();
        if (Predicates.Count == 0) problems.Add("no predicates");
        var seen = new HashSet<string>();
        foreach (var p in Predicates)
        {
            if (string.IsNullOrWhiteSpace(p.Id)) { problems.Add("predicate without id"); continue; }
            if (!seen.Add(p.Id)) problems.Add($"duplicate predicate '{p.Id}'");
            if (string.IsNullOrWhiteSpace(p.Definition)) problems.Add($"predicate '{p.Id}' has no definition");
            if (string.IsNullOrWhiteSpace(p.Direction)) problems.Add($"predicate '{p.Id}' has no direction");
            if (p.Object is not ("entity" or "value" or "either")) problems.Add($"predicate '{p.Id}' has object type '{p.Object}'");
        }
        return problems;
    }
}

public static class Predicates
{
    public const string IsA = "is_a", LocatedAt = "located_at", Status = "status", HoldsRole = "holds_role", MemberOf = "member_of",
        Wants = "wants", Fears = "fears", RelatedTo = "related_to", OwnsLore = "owns_lore", Caused = "caused", Witnessed = "witnessed",
        Owes = "owes", HeldBy = "held_by", Did = "did", StatesThat = "states_that", Leads = "leads", Describes = "describes";
}

public sealed class AssertResult
{
    public bool Ok { get; set; }
    public Fact? Fact { get; set; }
    public string? Code { get; set; }
    public string? Message { get; set; }
    /// <summary>The live fact(s) the draft conflicts with.</summary>
    public List<string> ConflictsWith { get; set; } = new();
    public static AssertResult Fail(string code, string message, params string[] conflicts) =>
        new() { Ok = false, Code = code, Message = message, ConflictsWith = conflicts.ToList() };
}

public enum Viewer { Dm, Party, Npc }

/// <summary>
/// The canon. In-memory and serialisable; the persistence layer stores it with campaign state.
/// Writes go through <see cref="Assert"/>, which enforces the closed predicate list, provenance and functional predicates.
/// </summary>
public sealed class FactStore
{
    public PredicateCatalog Predicates { get; set; } = new();
    public List<Fact> Facts { get; set; } = new();
    public long NextSeq { get; set; } = 1;
    public int NextId { get; set; } = 1;

    private Dictionary<string, Fact>? _byId;

    public FactStore() { }
    public FactStore(PredicateCatalog predicates) { Predicates = predicates; }

    private Dictionary<string, Fact> Index()
    {
        if (_byId is null || _byId.Count != Facts.Count)
        {
            _byId = new Dictionary<string, Fact>(Facts.Count);
            foreach (var f in Facts) _byId[f.Id] = f;
        }
        return _byId;
    }

    public Fact? Get(string id) => Index().TryGetValue(id, out var f) ? f : null;

    /// <summary>The functional slot a draft would occupy: subject + predicate + kind + holder.</summary>
    private static bool SameSlot(Fact f, string subject, string predicate, FactKind kind, string? holder) =>
        f.Subject == subject && f.Predicate == predicate && f.Kind == kind && f.Holder == holder;

    /// <summary>Live facts that a draft would conflict with (functional predicate, same slot, different value).</summary>
    public List<Fact> FindConflicts(string subject, string predicate, FactKind kind, string? holder, string? obj, string? value)
    {
        var list = new List<Fact>();
        if (!Predicates.IsFunctional(predicate)) return list;
        foreach (var f in Facts)
        {
            if (!f.IsLive || !SameSlot(f, subject, predicate, kind, holder)) continue;
            if (f.Object == obj && string.Equals(f.Value, value, StringComparison.OrdinalIgnoreCase)) continue;
            list.Add(f);
        }
        return list;
    }

    public AssertResult Assert(FactDraft d)
    {
        var pred = Predicates.Find(d.Predicate);
        if (pred is null) return AssertResult.Fail("FACT_PREDICATE_UNKNOWN", $"'{d.Predicate}' is not in the closed predicate list ({string.Join(", ", Predicates.Predicates.Select(p => p.Id))}).");
        if (string.IsNullOrWhiteSpace(d.Subject)) return AssertResult.Fail("FACT_NO_SUBJECT", "A fact needs a subject id.");
        if (string.IsNullOrWhiteSpace(d.EventId)) return AssertResult.Fail("FACT_NO_EVENT", "A fact needs the id of the event that commits it; provenance is never optional.");
        if (d.Object is null && string.IsNullOrWhiteSpace(d.Value)) return AssertResult.Fail("FACT_NO_OBJECT", "A fact needs an object id or a value.");
        if (d.Object is not null && d.Value is not null && pred.Object != "either") return AssertResult.Fail("FACT_OBJECT_AND_VALUE", "Give an object id or a value, not both.");
        if (pred.Object == "entity" && d.Object is null) return AssertResult.Fail("FACT_OBJECT_TYPE", $"Predicate '{d.Predicate}' needs an entity id as object.");
        if (d.Kind != FactKind.Truth && string.IsNullOrWhiteSpace(d.Holder))
            return AssertResult.Fail("FACT_HOLDER_REQUIRED", $"A {d.Kind.ToString().ToLowerInvariant()} needs a holder: who believes, repeats, intends or claims it.");
        if (d.Kind == FactKind.Truth && d.Holder is not null) return AssertResult.Fail("FACT_TRUTH_WITH_HOLDER", "A truth has no holder; use belief, rumor, intent or claim.");
        if (d.Id is not null && Get(d.Id) is not null) return AssertResult.Fail("FACT_DUPLICATE_ID", $"Fact id '{d.Id}' already exists.");

        Fact? replaced = null;
        if (d.Supersedes is not null)
        {
            replaced = Get(d.Supersedes);
            if (replaced is null) return AssertResult.Fail("FACT_SUPERSEDES_UNKNOWN", $"Superseded fact '{d.Supersedes}' does not exist.");
            if (!replaced.IsLive) return AssertResult.Fail("FACT_SUPERSEDES_DEAD", $"Fact '{d.Supersedes}' is already superseded by '{replaced.SupersededBy}'.", replaced.SupersededBy ?? "");
            if (replaced.Subject != d.Subject || replaced.Predicate != d.Predicate)
                return AssertResult.Fail("FACT_SUPERSEDES_MISMATCH", $"Fact '{d.Supersedes}' is about {replaced.Subject} {replaced.Predicate}, not {d.Subject} {d.Predicate}.");
        }

        var conflicts = FindConflicts(d.Subject, d.Predicate, d.Kind, d.Holder, d.Object, d.Value);
        var toEnd = new List<Fact>();
        foreach (var c in conflicts)
        {
            if (c == replaced || d.AutoSupersede) toEnd.Add(c);
            else
                return AssertResult.Fail("FACT_FUNCTIONAL_CONFLICT",
                    $"'{d.Predicate}' is functional: {d.Subject} already has the live value '{c.ObjectOrValue}' (fact {c.Id}). Supersede {c.Id} explicitly or drop this fact.", c.Id);
        }
        if (replaced is not null && !toEnd.Contains(replaced)) toEnd.Add(replaced);

        var fact = new Fact
        {
            Id = d.Id ?? NewId(),
            Subject = d.Subject, Predicate = d.Predicate, Object = d.Object, Value = d.Value, Text = d.Text, Kind = d.Kind, Holder = d.Holder,
            Visibility = d.Visibility, ValidFrom = d.ValidFrom, RecordedSeq = NextSeq++, Source = d.Source, EventId = d.EventId,
            EvidenceUtt = d.EvidenceUtt, EvidenceQuote = d.EvidenceQuote, Basis = new List<string>(d.Basis), Importance = d.Importance,
            Supersedes = toEnd.Count > 0 ? toEnd[0].Id : null,
        };
        foreach (var k in d.Knowers.Distinct()) fact.Knowers.Add(new FactKnower { EntityId = k, LearnedEvent = d.EventId });
        foreach (var old in toEnd)
        {
            old.SupersededBy = fact.Id;
            old.ValidTo = d.ValidFrom ?? old.ValidFrom ?? 0;
        }
        Facts.Add(fact);
        _byId = null;
        return new AssertResult { Ok = true, Fact = fact };
    }

    private string NewId()
    {
        string id;
        do { id = $"f:{NextId++:0000}"; } while (Get(id) is not null);
        return id;
    }

    /// <summary>Ends a fact without a successor (a belief abandoned, a rumour dispelled).</summary>
    public bool Retire(string factId, long? worldMinutes)
    {
        var f = Get(factId);
        if (f is null || !f.IsLive) return false;
        f.ValidTo = worldMinutes ?? 0;
        return true;
    }

    public bool AddKnower(string factId, string entityId, string eventId, string? how = null)
    {
        var f = Get(factId);
        if (f is null || f.HasKnower(entityId)) return false;
        f.Knowers.Add(new FactKnower { EntityId = entityId, LearnedEvent = eventId, How = how });
        return true;
    }

    public IEnumerable<Fact> Live() => Facts.Where(f => f.IsLive);

    /// <summary>Facts with the entity as subject or object, filtered for a viewer. Superseded facts are excluded unless asked for.</summary>
    public IEnumerable<Fact> About(string entityId, Viewer viewer = Viewer.Dm, string? npcId = null, bool includeSuperseded = false)
    {
        foreach (var f in Facts)
        {
            if (f.Subject != entityId && f.Object != entityId) continue;
            if (!includeSuperseded && !f.IsLive) continue;
            if (!Visible(f, viewer, npcId)) continue;
            yield return f;
        }
    }

    public static bool Visible(Fact f, Viewer viewer, string? npcId = null) => viewer switch
    {
        Viewer.Dm => true,
        Viewer.Party => f.PartyKnows(),
        Viewer.Npc => npcId is not null && f.KnownTo(npcId),
        _ => false,
    };

    /// <summary>The single live truth for a functional predicate, e.g. where someone is or whether they are alive.</summary>
    public Fact? LiveTruth(string subject, string predicate)
    {
        Fact? best = null;
        foreach (var f in Facts)
            if (f.IsLive && f.Kind == FactKind.Truth && f.Subject == subject && f.Predicate == predicate && (best is null || f.RecordedSeq > best.RecordedSeq)) best = f;
        return best;
    }

    public string? LiveValue(string subject, string predicate) => LiveTruth(subject, predicate)?.ObjectOrValue;

    /// <summary>What was true at a past world time (bi-temporal read).</summary>
    public IEnumerable<Fact> AsOf(long worldMinutes) =>
        Facts.Where(f => (f.ValidFrom ?? long.MinValue) <= worldMinutes && (f.ValidTo is null || f.ValidTo > worldMinutes));

    public IEnumerable<Fact> KnownTo(string entityId) => Facts.Where(f => f.IsLive && f.KnownTo(entityId));

    /// <summary>Subjects with more than one live truth for a functional predicate. Empty in a healthy store.</summary>
    public List<(string Subject, string Predicate, List<string> FactIds)> FunctionalViolations()
    {
        var result = new List<(string, string, List<string>)>();
        var groups = Facts.Where(f => f.IsLive && Predicates.IsFunctional(f.Predicate))
            .GroupBy(f => (f.Subject, f.Predicate, f.Kind, f.Holder));
        foreach (var g in groups)
        {
            var distinct = g.Select(f => f.ObjectOrValue.ToLowerInvariant()).Distinct().Count();
            if (distinct > 1) result.Add((g.Key.Subject, g.Key.Predicate, g.Select(f => f.Id).ToList()));
        }
        return result;
    }
}
