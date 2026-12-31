namespace Dm.Core.Story.Memory;

/// <summary>The closed list of things a DM response may propose. Anything else is rejected.</summary>
public static class ProposalKinds
{
    public const string IntroduceEntity = "introduce_entity", EstablishFact = "establish_fact", RevealSecret = "reveal_secret", PlantClue = "plant_clue",
        MakePromise = "make_promise", ResolvePromise = "resolve_promise", OpenThread = "open_thread", AdvanceThread = "advance_thread",
        CloseThread = "close_thread", RequestClockTick = "request_clock_tick", AdjustAttitude = "adjust_attitude",
        AdjustRelationship = "adjust_relationship", NpcLearns = "npc_learns", AddAlias = "add_alias", SetFlag = "set_flag";

    public static readonly string[] All =
    {
        IntroduceEntity, EstablishFact, RevealSecret, PlantClue, MakePromise, ResolvePromise, OpenThread, AdvanceThread, CloseThread,
        RequestClockTick, AdjustAttitude, AdjustRelationship, NpcLearns, AddAlias, SetFlag,
    };
}

/// <summary>
/// One structured proposal from the DM model. A flat record (no polymorphism) so it fits schema-constrained
/// output; each kind reads only its own fields (see the Story README table).
/// </summary>
public sealed class Proposal
{
    public string Kind { get; set; } = "";

    // introduce_entity: the name must have been minted by the engine (mint_name tool) unless it is a plain descriptor ("the ferryman").
    /// <summary>For introduce_entity: a temporary reference ("new:guard") other proposals in the same response may use. Otherwise the target entity.</summary>
    public string? EntityId { get; set; }
    public string? Name { get; set; }
    public string? ShortName { get; set; }
    public string? EntityKind { get; set; }
    public string? OneLine { get; set; }
    /// <summary>For introduce_entity of a person: here (default) | elsewhere | dead. Only someone here gets a body and joins the scene.</summary>
    public string? Presence { get; set; }

    private static readonly System.Text.RegularExpressions.Regex SaysDead = new(
        @"\b(dead|deceased|drowned|buried|late (husband|wife|father|mother|brother|sister|son|daughter|uncle|aunt|master|captain)|muert[oa]|difunt[oa]|ahogad[oa]|fallecid[oa])\b",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Where the introduced person is. A field left out is read from the description ("her late husband, a drowned
    /// lock-hand"); whoever speaks in this answer (<paramref name="speaks"/>) is here whatever was declared.
    /// </summary>
    public string PresenceOf(bool speaks) => speaks ? "here"
        : Presence is "here" or "elsewhere" or "dead" ? Presence
        : SaysDead.IsMatch($"{Role} {OneLine}") ? "dead" : "here";
    public string? Role { get; set; }
    public string? Culture { get; set; }
    public VoiceSheet? Voice { get; set; }
    public string? StatBlockRef { get; set; }

    // establish_fact
    public string? Subject { get; set; }
    public string? Predicate { get; set; }
    public string? Object { get; set; }
    public string? Value { get; set; }
    public string? Text { get; set; }
    public FactKind? FactKind { get; set; }
    public string? Holder { get; set; }
    public FactVisibility? Visibility { get; set; }
    public List<string>? Knowers { get; set; }
    /// <summary>Verbatim span of the narration or a spoken line delivered in this response.</summary>
    public string? Quote { get; set; }
    public List<string>? Basis { get; set; }
    public string? Supersedes { get; set; }

    // reveal_secret / plant_clue / npc_learns
    public string? SecretId { get; set; }
    public string? ClueId { get; set; }
    public string? FactId { get; set; }

    // make_promise / resolve_promise
    public string? By { get; set; }
    public string? To { get; set; }
    public string? Terms { get; set; }
    public long? DueWorldMinutes { get; set; }
    public string? DueCondition { get; set; }
    public string? PromiseId { get; set; }
    /// <summary>kept | broken | released</summary>
    public string? Outcome { get; set; }
    public List<string>? Witnesses { get; set; }

    // threads
    public string? ThreadId { get; set; }
    public string? Title { get; set; }
    public string? ThreadType { get; set; }
    public string? Stakes { get; set; }
    public List<string>? Objectives { get; set; }
    public int? ObjectiveDone { get; set; }
    public bool? Resolved { get; set; }
    public string? Reason { get; set; }
    public List<string>? Linked { get; set; }

    // request_clock_tick / adjust_attitude / adjust_relationship
    public string? ClockId { get; set; }
    public int? Delta { get; set; }
    public string? Why { get; set; }
    public string? NpcId { get; set; }
    public RelationAxis? Axis { get; set; }

    // add_alias / set_flag
    public string? Alias { get; set; }
    public string? Flag { get; set; }
}

public sealed class SpokenLine
{
    /// <summary>Set by the engine: whoever says this only comes in with this turn, so it is heard after they have.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnArrival { get; set; }
    public string SpeakerId { get; set; } = "";
    public string Text { get; set; } = "";
}

/// <summary>What the Director parsed out of one model response, before validation.</summary>
public sealed class DmResponse
{
    public string Narration { get; set; } = "";
    public List<SpokenLine> Lines { get; set; } = new();
    /// <summary>Ids the model says it relied on.</summary>
    public List<string> CitedIds { get; set; } = new();
    public List<Proposal> Proposals { get; set; } = new();

    public IEnumerable<string> AllText()
    {
        if (Narration.Length > 0) yield return Narration;
        foreach (var l in Lines) yield return l.Text;
    }
}

public sealed class Rejection
{
    /// <summary>Stable machine code.</summary>
    public string Code { get; set; } = "";
    /// <summary>Index into <see cref="DmResponse.Proposals"/>, or null when the narration or a line is at fault.</summary>
    public int? Proposal { get; set; }
    public string Message { get; set; } = "";
    /// <summary>What to do about it, phrased for the model.</summary>
    public string Hint { get; set; } = "";
    public List<string> Ids { get; set; } = new();
    public override string ToString() => $"[{Code}]{(Proposal is int i ? $" proposal #{i}" : "")}: {Message} {Hint}";
}

public sealed class UnknownName
{
    public string Phrase { get; set; } = "";
    /// <summary>False when the only evidence is a capital at the start of a sentence; reported, not rejected.</summary>
    public bool Strong { get; set; }
    public string? NearestId { get; set; }
}

public sealed class ValidationResult
{
    public List<Rejection> Rejections { get; set; } = new();
    /// <summary>Findings that do not block the commit (weak name evidence, style flags).</summary>
    public List<Rejection> Warnings { get; set; } = new();
    public List<UnknownName> UnknownNames { get; set; } = new();
    public bool Ok => Rejections.Count == 0;
    public bool Has(string code) => Rejections.Any(r => r.Code == code);
    public bool IsRejected(int proposalIndex) => Rejections.Any(r => r.Proposal == proposalIndex);
    /// <summary>True when the prose itself must be rewritten (not just a proposal dropped).</summary>
    public bool NarrationRejected => Rejections.Any(r => r.Proposal is null);

    public string RenderRepairInstructions()
    {
        if (Ok) return "Accepted.";
        var sb = new System.Text.StringBuilder("Your response was rejected by the engine. Fix exactly these points and answer again:\n");
        foreach (var r in Rejections)
            sb.Append("- [").Append(r.Code).Append(']').Append(r.Proposal is int i ? $" proposal #{i}" : "").Append(": ").Append(r.Message).Append(' ').Append(r.Hint).Append('\n');
        return sb.ToString();
    }
}
