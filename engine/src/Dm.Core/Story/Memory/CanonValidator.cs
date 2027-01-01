using System.Text.RegularExpressions;
using Dm.Core.Story.Names;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Memory;

public sealed class CanonLimits
{
    /// <summary>Largest clock change the DM may request in one proposal.</summary>
    public int MaxClockDelta { get; set; } = 1;
    /// <summary>Share of a secret's content words that must appear in one sentence to count as a leak.</summary>
    public double LeakOverlap { get; set; } = 0.6;
    public int LeakMinTokens { get; set; } = 3;
    /// <summary>Share for the whole response taken together (catches a secret spread over several sentences).</summary>
    public double LeakOverlapWholeText { get; set; } = 0.85;
    /// <summary>Shortest quote that counts as evidence.</summary>
    public int MinQuoteLength { get; set; } = 8;
}

public sealed class ValidationContext
{
    public StoryState State { get; set; } = new();
    /// <summary>Ids that were in the prompt (from <c>ContextManifest.AllIds</c>). Null skips the "was supplied" check.</summary>
    public IReadOnlySet<string>? SuppliedIds { get; set; }
    /// <summary>Event id that will commit this response.</summary>
    public string EventId { get; set; } = "";
    /// <summary>Set for npc_reply: the only speaker allowed, and DM-only proposals are refused.</summary>
    public string? SpeakerNpcId { get; set; }
    /// <summary>False for tasks whose contract forbids DM-only facts (npc_reply, combat_narration, summarise_scene).</summary>
    public bool AllowDmOnlyFacts { get; set; } = true;
    public BanList? BanList { get; set; }
    /// <summary>What the player typed this turn, and who plays: a promise by that character needs the player's own words. Null on a beat.</summary>
    public string? PlayerText { get; set; }
    public string? PlayerId { get; set; }
    /// <summary>People the same response brings to the party: a clue they carry is here as soon as they are.</summary>
    public IReadOnlyCollection<string> ArrivingIds { get; set; } = Array.Empty<string>();
    /// <summary>Secrets whose words may be told here: the event being told was written to show them.</summary>
    public IReadOnlySet<string>? MayShow { get; set; }
    public CanonLimits Limits { get; set; } = new();
    /// <summary>Whether a (lower-case) word is an everyday word in this telling; null = nothing is known about that.</summary>
    public Func<string, bool>? OrdinaryWord { get; set; }
}

/// <summary>
/// Deterministic checks on a DM response before anything is committed. Each rejection has a stable code and a
/// repair hint. Order follows the research: schema → citations → names → quotes → functional conflicts →
/// visibility → bounded deltas.
/// </summary>
public static class CanonValidator
{
    public static ValidationResult Validate(DmResponse response, ValidationContext ctx)
    {
        var result = new ValidationResult();
        var s = ctx.State;
        var proposals = response.Proposals;
        string delivered = TextNorm.Squash(string.Join("\n", response.AllText()));

        void Reject(string code, int? proposal, string message, string hint, params string?[] ids) =>
            result.Rejections.Add(new Rejection { Code = code, Proposal = proposal, Message = message, Hint = hint, Ids = ids.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).ToList() });
        void Warn(string code, int? proposal, string message, string hint, params string?[] ids) =>
            result.Warnings.Add(new Rejection { Code = code, Proposal = proposal, Message = message, Hint = hint, Ids = ids.Where(x => !string.IsNullOrEmpty(x)).Select(x => x!).ToList() });

        // Temporary references created by introduce_entity in this response.
        var introduced = new Dictionary<string, Proposal>();
        foreach (var p in proposals)
            if (p.Kind == ProposalKinds.IntroduceEntity && !string.IsNullOrWhiteSpace(p.EntityId)) introduced.TryAdd(p.EntityId!, p);

        bool Exists(string id) =>
            id is Ids.Party or Ids.Everyone or StoryBootstrap.World || introduced.ContainsKey(id) || s.Register.Contains(id) || s.Facts.Get(id) is not null
            || s.Trackers.Thread(id) is not null || s.Trackers.Promise(id) is not null || s.Trackers.Secret(id) is not null || s.Trackers.Clock(id) is not null
            || s.Bible.Clues.Any(c => c.Id == id) || s.Transcript.Get(id) is not null || s.Summaries.Items.Any(x => x.Id == id);
        bool Supplied(string id) =>
            ctx.SuppliedIds is null || ctx.SuppliedIds.Contains(id) || id is Ids.Party or Ids.Everyone or StoryBootstrap.World || introduced.ContainsKey(id)
            || s.Scene.Present.Contains(id) || id == s.Scene.LocationId || Ids.Is(id, Ids.Pc);

        // The live fact that stands against this very proposal may always be replaced: FUNCTIONAL_CONFLICT names its id and asks for that. Refusing it
        // afterwards as "not in your context" cost a player a whole turn.
        bool ReplacesItsOwnKind(Proposal p) =>
            p.Supersedes is { Length: > 0 } old && p.Subject is not null && s.Facts.Get(old) is { } f && f.Subject == p.Subject && f.Predicate == p.Predicate;

        // Returns false (and records the rejection) when an id cannot be used.
        bool Cite(string? id, int? proposal, string what)
        {
            if (string.IsNullOrWhiteSpace(id)) return true;
            if (!Exists(id))
            {
                Reject("CITATION_UNKNOWN", proposal, $"{what} '{id}' does not exist.", "Use an id that appears in the context you were given, or introduce the entity first.", id);
                return false;
            }
            if (!Supplied(id))
            {
                Reject("CITATION_NOT_SUPPLIED", proposal, $"{what} '{id}' exists but was not in your context.", "You may only rely on ids you were shown. Remove the reference or ask for the card.", id);
                return false;
            }
            return true;
        }

        // ---- 1. schema: closed proposal kinds, required fields -------------------------------------------
        foreach (var id in response.CitedIds) Cite(id, null, "Cited id");

        if (ctx.SpeakerNpcId is not null)
            foreach (var line in response.Lines)
                if (line.SpeakerId != ctx.SpeakerNpcId)
                    Reject("SPEAKER_NOT_ALLOWED", null, $"This reply is {ctx.SpeakerNpcId}'s alone, but a line is spoken by '{line.SpeakerId}'.", "Write only this character's words.", line.SpeakerId);

        // ---- 2. speakers: exist, alive, present -----------------------------------------------------------
        foreach (var line in response.Lines)
        {
            if (introduced.ContainsKey(line.SpeakerId)) continue;
            var speaker = s.Register.Get(line.SpeakerId);
            if (speaker is null)
            {
                Reject("SPEAKER_UNKNOWN", null, $"Speaker '{line.SpeakerId}' is not in the register.", "Use the id of someone present, or introduce them with introduce_entity.", line.SpeakerId);
                continue;
            }
            var status = s.Facts.LiveTruth(line.SpeakerId, Predicates.Status);
            if (status?.Value is "dead" or "destroyed")
            {
                Reject("DEAD_SPEAKER", null, $"{speaker.Name} is dead (fact {status.Id}) and cannot speak.", "Remove the line, or give it to someone alive and present.", line.SpeakerId, status.Id);
                continue;
            }
            if (!s.Scene.Present.Contains(line.SpeakerId))
            {
                var where = s.Facts.LiveTruth(line.SpeakerId, Predicates.LocatedAt);
                if (where is not null && where.Object != s.Scene.LocationId)
                    Reject("SPEAKER_NOT_PRESENT", null, $"{speaker.Name} is at {s.Register.NameOf(where.Object)} (fact {where.Id}), not in this scene.", "An entity cannot be in two places. Remove the line or have someone present speak.", line.SpeakerId, where.Id);
                else
                    Reject("SPEAKER_NOT_PRESENT", null, $"{speaker.Name} is not present in this scene.", "Only those present can speak. Remove the line or bring them in through the engine first.", line.SpeakerId);
            }
        }

        // ---- 3. names in prose resolve ----------------------------------------------------------------------
        var introducedNames = proposals.Where(p => p.Kind == ProposalKinds.IntroduceEntity && !string.IsNullOrWhiteSpace(p.Name)).Select(p => p.Name!).ToList();
        var reported = new HashSet<string>();
        foreach (var text in response.AllText())
            foreach (var c in ProperNouns.Find(text))
            {
                if (NameResolves(c, s.Register, introducedNames, ctx.OrdinaryWord)) continue;
                if (!reported.Add(TextNorm.Fold(c.Phrase))) continue;
                string? nearest = s.Register.NearestByName(c.Phrase);
                result.UnknownNames.Add(new UnknownName { Phrase = c.Phrase, Strong = c.Strong, NearestId = nearest });
                string near = nearest is null ? "" : $" Nearest known name: {s.Register.NameOf(nearest)} [{nearest}].";
                if (c.Strong)
                    Reject("NAME_UNKNOWN", null, $"'{c.Phrase}' is not a known name.{near}",
                        "Use the exact registered name, or add an introduce_entity proposal with a name minted by the engine (mint_name). Never invent a proper noun in prose.");
                else
                    Warn("NAME_SUSPECT", null, $"'{c.Phrase}' opens a sentence and is not a known name.{near}", "If it is a name, introduce the entity.");
            }

        if (ctx.BanList is not null)
            foreach (var text in response.AllText())
                foreach (var v in ctx.BanList.FindViolations(text))
                    Reject("BANNED_TOKEN", null, $"'{v.Token}' is on the ban-list ({v.Category}).", "Rewrite the passage without it.");

        // Dead people do not act in narration either: a dead entity's name followed by an action verb.
        foreach (var dead in s.Facts.Facts.Where(f => f.IsLive && f.Predicate == Predicates.Status && f.Kind == FactKind.Truth && f.Value == "dead"))
        {
            var e = s.Register.Get(dead.Subject);
            if (e is null || e.Kind != EntityKinds.Npc) continue;
            var words = TextNorm.Words(response.Narration);
            var nameTokens = TextNorm.Tokens(e.ShortName ?? e.Name);
            if (nameTokens.Count == 0) continue;
            for (int i = 0; i + 1 < words.Count; i++)
            {
                if (words[i].Folded != nameTokens[^1] || !ProperNouns.IsSpeechVerb(words[i + 1].Folded) || words[i + 1].SentenceStart) continue;
                // If a living, present entity shares the name, the sentence is about them.
                var candidates = s.Register.Resolve(words[i].Raw);
                if (candidates.Any(id => id != e.Id && s.IsAlive(id) && s.Scene.Present.Contains(id))) continue;
                Warn("DEAD_ACTING", null, $"The narration has {e.Name} acting, but they are dead (fact {dead.Id}).", "If you mean someone else, use their full name.", e.Id, dead.Id);
                break;
            }
        }

        // ---- 4..7 per-proposal checks -----------------------------------------------------------------------
        var pendingFunctional = new List<(int Index, Proposal P)>();
        var revealing = new HashSet<string>(proposals.Where(p => p.Kind == ProposalKinds.RevealSecret && p.SecretId is not null).Select(p => p.SecretId!));

        for (int i = 0; i < proposals.Count; i++)
        {
            var p = proposals[i];
            switch (p.Kind)
            {
                case ProposalKinds.IntroduceEntity:
                {
                    if (string.IsNullOrWhiteSpace(p.Name) || string.IsNullOrWhiteSpace(p.EntityKind) || string.IsNullOrWhiteSpace(p.OneLine))
                    { Reject("INTRODUCE_INCOMPLETE", i, "introduce_entity needs name, entity_kind and one_line.", "Fill all three."); break; }
                    if (p.EntityKind is not (EntityKinds.Npc or EntityKinds.Location or EntityKinds.Item or EntityKinds.Faction))
                    { Reject("INTRODUCE_KIND", i, $"Cannot introduce an entity of kind '{p.EntityKind}'.", "Kinds: npc, location, item, faction. Threads, promises and clocks have their own proposals."); break; }
                    if (s.Register.Resolve(p.Name!).Count > 0)
                    { Reject("INTRODUCE_DUPLICATE", i, $"'{p.Name}' already names {string.Join(", ", s.Register.Resolve(p.Name!))}.", "Refer to the existing entity instead of introducing it again.", s.Register.Resolve(p.Name!)[0]); break; }
                    bool properNoun = ProperNouns.Find("x " + p.Name).Count > 0;
                    if (properNoun && p.EntityKind != EntityKinds.Item && !s.Names.IsUsed(p.Name!))
                        Reject("NAME_NOT_MINTED", i, $"The name '{p.Name}' was not minted by the engine.", "Request a name with mint_name(kind, culture) and use the one returned; or use a plain descriptor such as 'the ferryman'.");
                    break;
                }
                case ProposalKinds.EstablishFact:
                {
                    if (string.IsNullOrWhiteSpace(p.Subject) || string.IsNullOrWhiteSpace(p.Predicate) || (p.Object is null && string.IsNullOrWhiteSpace(p.Value)))
                    { Reject("FACT_INCOMPLETE", i, "establish_fact needs subject, predicate and an object or value.", "Fill them."); break; }
                    var pred = s.Facts.Predicates.Find(p.Predicate!);
                    if (pred is null)
                    { Reject("PREDICATE_UNKNOWN", i, $"'{p.Predicate}' is not a predicate.", $"Use one of: {string.Join(", ", s.Facts.Predicates.Predicates.Select(x => x.Id))}."); break; }
                    bool ok = Cite(p.Subject, i, "Subject") & Cite(p.Object, i, "Object") & Cite(p.Holder, i, "Holder") & (ReplacesItsOwnKind(p) || Cite(p.Supersedes, i, "Superseded fact"));
                    foreach (var b in p.Basis ?? new List<string>()) ok &= Cite(b, i, "Basis fact");
                    foreach (var k in p.Knowers ?? new List<string>()) ok &= Cite(k, i, "Knower");
                    if (!ok) break;
                    var kind = p.FactKind ?? FactKind.Truth;
                    var vis = p.Visibility ?? FactVisibility.Party;
                    if (kind != FactKind.Truth && string.IsNullOrWhiteSpace(p.Holder))
                    { Reject("FACT_HOLDER_REQUIRED", i, $"A {kind.ToString().ToLowerInvariant()} needs a holder.", "Say who believes, repeats, intends or claims it. What a character says is a claim held by that character, not a truth."); break; }
                    if (kind == FactKind.Truth && p.Holder is not null)
                    { Reject("FACT_TRUTH_WITH_HOLDER", i, "A truth has no holder.", "Use kind belief, rumor, intent or claim when someone merely holds it."); break; }
                    bool partyVisible = vis == FactVisibility.Party || (vis == FactVisibility.KnownBy && (p.Knowers?.Contains(Ids.Party) ?? false));
                    if (partyVisible)
                    {
                        if (string.IsNullOrWhiteSpace(p.Quote) || p.Quote!.Trim().Length < ctx.Limits.MinQuoteLength)
                            Reject("QUOTE_MISSING", i, "A party-visible fact needs a verbatim quote from this response as evidence.", "Copy the exact sentence or clause from your narration or dialogue that states it. No quote, no fact.");
                        else if (!delivered.Contains(TextNorm.Squash(p.Quote), StringComparison.Ordinal))
                            Reject("QUOTE_NOT_VERBATIM", i, $"The quote \"{Clip(p.Quote!)}\" does not appear verbatim in your narration or dialogue.", "Copy the span character for character, or state the fact in the narration first.");
                    }
                    else
                    {
                        if (!ctx.AllowDmOnlyFacts)
                            Reject("DM_ONLY_NOT_ALLOWED", i, "This task may not create DM-only facts.", "Drop the proposal; only what was said aloud can be established here.");
                        else if ((p.Basis is null || p.Basis.Count == 0) && vis == FactVisibility.DmOnly)
                            Reject("FACT_NO_BASIS", i, "A DM-only fact has no quote, so it must list the fact ids it rests on.", "Add basis: [fact ids from your context].");
                    }
                    if (pred.Object == "entity" && p.Object is null)
                        Reject("FACT_OBJECT_TYPE", i, $"Predicate '{pred.Id}' needs an entity id as object.", "Give the id, not a description.");
                    if (pred.Functional)
                    {
                        foreach (var c in s.Facts.FindConflicts(p.Subject!, pred.Id, kind, p.Holder, p.Object, p.Value))
                        {
                            if (c.Id == p.Supersedes) continue;
                            string msg = pred.Id == Predicates.LocatedAt
                                ? $"{s.Register.NameOf(p.Subject)} is already at {s.Register.NameOf(c.Object)} (fact {c.Id}); an entity cannot be in two places."
                                : $"{s.Register.NameOf(p.Subject)} already has {pred.Id} = '{c.ObjectOrValue}' (fact {c.Id}).";
                            Reject("FUNCTIONAL_CONFLICT", i, msg, $"If the world changed, set supersedes: \"{c.Id}\" on this proposal; otherwise drop it.", c.Id, $"proposal#{i}");
                        }
                        foreach (var (j, other) in pendingFunctional)
                            if (other.Subject == p.Subject && other.Predicate == p.Predicate && (other.FactKind ?? FactKind.Truth) == kind && other.Holder == p.Holder
                                && (other.Object != p.Object || !string.Equals(other.Value, p.Value, StringComparison.OrdinalIgnoreCase)))
                                Reject("FUNCTIONAL_CONFLICT", i, $"Proposals #{j} and #{i} give {p.Subject} two different values for '{pred.Id}'.", "Keep one.", $"proposal#{j}", $"proposal#{i}");
                        pendingFunctional.Add((i, p));
                    }
                    break;
                }
                case ProposalKinds.RevealSecret:
                {
                    if (!Cite(p.SecretId, i, "Secret")) break;
                    var sec = s.Trackers.Secret(p.SecretId);
                    var fact = sec is null ? s.Facts.Get(p.SecretId ?? "") : null;
                    if (sec is null && fact is null) { Reject("SECRET_UNKNOWN", i, $"'{p.SecretId}' is not a secret or DM-only fact.", "Use a sec: id or a DM-only fact id from your context."); break; }
                    if (sec is { Revealed: true } || (fact?.PartyKnows() ?? false)) { Reject("SECRET_ALREADY_REVEALED", i, $"'{p.SecretId}' is already known to the party.", "Drop the proposal."); break; }
                    if (ctx.SpeakerNpcId is not null && !(s.Facts.Get(sec?.TruthFactId ?? p.SecretId!)?.KnownTo(ctx.SpeakerNpcId) ?? false))
                    { Reject("KNOWLEDGE_BOUNDARY", i, $"{s.Register.NameOf(ctx.SpeakerNpcId)} does not know '{p.SecretId}' and cannot reveal it.", "A character can only reveal what is in their knows list."); break; }
                    if (string.IsNullOrWhiteSpace(p.Quote)) Reject("QUOTE_MISSING", i, "reveal_secret needs the verbatim passage that reveals it.", "Quote your own narration or dialogue.");
                    else if (!delivered.Contains(TextNorm.Squash(p.Quote), StringComparison.Ordinal))
                        Reject("QUOTE_NOT_VERBATIM", i, $"The quote \"{Clip(p.Quote!)}\" does not appear verbatim in your response.", "Copy the span exactly.");
                    break;
                }
                case ProposalKinds.PlantClue:
                {
                    var clue = s.Bible.Clues.FirstOrDefault(c => c.Id == p.ClueId);
                    if (clue is null && string.IsNullOrWhiteSpace(p.SecretId)) { Reject("CLUE_UNKNOWN", i, $"Clue '{p.ClueId}' is not in the bible and no secret_id was given.", "Use a clue id from the secret's card, or give secret_id for an improvised clue."); break; }
                    string secretId = clue?.Reveals ?? p.SecretId!;
                    if (!Cite(secretId, i, "Secret")) break;
                    if (clue is not null && s.CluesUsed.Contains(clue.Id)) { Reject("CLUE_ALREADY_USED", i, $"Clue '{clue.Id}' was already delivered.", "Pick a remaining clue or improvise one with secret_id."); break; }
                    if (clue is { Floating: false } && !clue.Anchors.Contains(s.Scene.LocationId) && !clue.Anchors.Any(s.Scene.Present.Contains) && !clue.Anchors.Any(ctx.ArrivingIds.Contains))
                    { Reject("CLUE_NOT_HERE", i, $"Clue '{clue.Id}' is anchored at {string.Join(", ", clue.Anchors)}, not in this scene.", "Use a floating clue here, or wait until the party reaches its anchor."); break; }
                    if (string.IsNullOrWhiteSpace(p.Quote)) Reject("QUOTE_MISSING", i, "plant_clue needs the verbatim passage where the party perceives the clue.", "Quote your narration.");
                    else if (!delivered.Contains(TextNorm.Squash(p.Quote), StringComparison.Ordinal))
                        Reject("QUOTE_NOT_VERBATIM", i, $"The quote \"{Clip(p.Quote!)}\" does not appear verbatim in your response.", "Copy the span exactly.");
                    break;
                }
                case ProposalKinds.MakePromise:
                {
                    var missing = new List<string>();
                    if (string.IsNullOrWhiteSpace(p.By)) missing.Add("by (promiser)");
                    if (string.IsNullOrWhiteSpace(p.To)) missing.Add("to (promisee)");
                    if (string.IsNullOrWhiteSpace(p.Terms)) missing.Add("terms");
                    if (missing.Count > 0) { Reject("PROMISE_INCOMPLETE", i, $"make_promise is missing {string.Join(", ", missing)}.", "A promise has a promiser, a promisee and terms. It is never inferred from tone."); break; }
                    if (!(Cite(p.By, i, "Promiser") & Cite(p.To, i, "Promisee"))) break;
                    if (p.DueWorldMinutes is null && string.IsNullOrWhiteSpace(p.DueCondition))
                        Reject("PROMISE_NO_DUE", i, "The promise has no due time or condition.", "Give due_world_minutes or a due_condition (e.g. 'when the ferry is repaired') so the engine can bring it back.");
                    if (p.DueWorldMinutes is long due && due < s.Scene.WorldMinutes)
                        Reject("PROMISE_DUE_PAST", i, $"The promise is due at {WorldTime.Format(due)}, which is already past ({WorldTime.Format(s.Scene.WorldMinutes)}).", "Give a future time.");
                    if (ctx.PlayerText is { Length: > 0 } said && ctx.PlayerId is not null && p.By == ctx.PlayerId)
                    {
                        // The protagonist is bound only by what the player said: a demand made of them is not their word.
                        if (string.IsNullOrWhiteSpace(p.Quote) || !TextNorm.Squash(said).Contains(TextNorm.Squash(p.Quote).Trim('"', '.', ' '), StringComparison.OrdinalIgnoreCase))
                            Reject("PROMISE_NOT_GIVEN", i, "A promise by the protagonist needs `quote`: the player's own words, copied from this turn's input, in which they commit themselves.",
                                "Copy those words. If the player did not commit (a demand, a condition or an offer made to them), drop the proposal: what others ask of the protagonist is not a promise.", p.By!);
                    }
                    else if (!string.IsNullOrWhiteSpace(p.Quote) && !delivered.Contains(TextNorm.Squash(p.Quote), StringComparison.Ordinal))
                        Reject("QUOTE_NOT_VERBATIM", i, $"The promise quote \"{Clip(p.Quote!)}\" does not appear verbatim in your response.", "Copy the words in which the promise was made, or omit the quote if the player made it.");
                    break;
                }
                case ProposalKinds.ResolvePromise:
                {
                    if (!Cite(p.PromiseId, i, "Promise")) break;
                    var promise = s.Trackers.Promise(p.PromiseId);
                    if (promise is null) { Reject("PROMISE_UNKNOWN", i, $"'{p.PromiseId}' is not a promise.", "Use a prm: id."); break; }
                    if (promise.Status != PromiseStatus.Open) { Reject("PROMISE_NOT_OPEN", i, $"Promise {promise.Id} is already {promise.Status.ToString().ToLowerInvariant()}.", "Drop the proposal.", promise.Id); break; }
                    if (p.Outcome is not ("kept" or "broken" or "released")) Reject("PROMISE_OUTCOME", i, $"Outcome '{p.Outcome}' is not valid.", "Use kept, broken or released.");
                    if (string.IsNullOrWhiteSpace(p.Reason)) Reject("PROMISE_NO_REASON", i, "Resolving a promise needs a reason.", "Say in one line what happened.");
                    break;
                }
                case ProposalKinds.OpenThread:
                    if (string.IsNullOrWhiteSpace(p.Title)) Reject("THREAD_INCOMPLETE", i, "open_thread needs a title.", "Title it as the party would put it.");
                    else if (s.Trackers.Threads.Any(t => t.IsOpen && TextNorm.Fold(t.Title) == TextNorm.Fold(p.Title))) Reject("THREAD_DUPLICATE", i, $"A thread titled '{p.Title}' is already open.", "Advance the existing thread instead.");
                    if (p.ThreadType is not null && Array.IndexOf(ThreadTypes.All, p.ThreadType) < 0) Reject("THREAD_TYPE", i, $"Thread type '{p.ThreadType}' is not valid.", "Use quest, thread, threat, mystery, debt or loose_end.");
                    foreach (var l in p.Linked ?? new List<string>()) Cite(l, i, "Linked entity");
                    break;
                case ProposalKinds.AdvanceThread or ProposalKinds.CloseThread:
                {
                    if (!Cite(p.ThreadId, i, "Thread")) break;
                    var t = s.Trackers.Thread(p.ThreadId);
                    if (t is null) { Reject("THREAD_UNKNOWN", i, $"'{p.ThreadId}' is not a thread.", "Use a thr: id."); break; }
                    if (!t.IsOpen) { Reject("THREAD_NOT_OPEN", i, $"Thread {t.Id} is already {t.Status.ToString().ToLowerInvariant()}.", "Drop the proposal or open a new thread.", t.Id); break; }
                    if (string.IsNullOrWhiteSpace(p.Reason))
                        Reject(p.Kind == ProposalKinds.CloseThread ? "THREAD_CLOSE_NO_REASON" : "THREAD_NO_NOTE", i, "A thread change needs a reason.", "Say in one line what happened; a thread never closes by silence.");
                    if (p.Kind == ProposalKinds.CloseThread && p.Resolved is null) Reject("THREAD_CLOSE_NO_OUTCOME", i, "close_thread needs resolved: true or false.", "true = resolved, false = failed.");
                    break;
                }
                case ProposalKinds.RequestClockTick:
                {
                    if (!Cite(p.ClockId, i, "Clock")) break;
                    var c = s.Trackers.Clock(p.ClockId);
                    if (c is null) { Reject("CLOCK_UNKNOWN", i, $"'{p.ClockId}' is not a clock.", "Use a clk: id."); break; }
                    int delta = p.Delta ?? 0;
                    if (delta == 0 || Math.Abs(delta) > ctx.Limits.MaxClockDelta)
                    { Reject("CLOCK_TICK_OUT_OF_BOUNDS", i, $"A tick request moves a clock by at most ±{ctx.Limits.MaxClockDelta}; got {delta}.", "Request one segment; the engine advances clocks further only on their declared triggers.", c.Id); break; }
                    if (c.Filled + delta > c.Segments || c.Filled + delta < 0)
                    { Reject("CLOCK_TICK_OUT_OF_BOUNDS", i, $"Clock {c.Id} is at {c.Filled}/{c.Segments}; it cannot move by {delta:+0;-0}.", "Drop the request.", c.Id); break; }
                    if (string.IsNullOrWhiteSpace(p.Why)) Reject("CLOCK_NO_REASON", i, "A tick request needs a reason.", "Say what in the fiction moved the clock.");
                    break;
                }
                case ProposalKinds.AdjustAttitude:
                {
                    if (!Cite(p.NpcId, i, "NPC")) break;
                    if (p.NpcId is null || !(Ids.Is(p.NpcId, Ids.Npc) || Ids.Is(p.NpcId, Ids.Faction))) { Reject("ATTITUDE_TARGET", i, "adjust_attitude needs an npc or faction id.", "Set npc_id."); break; }
                    var check = s.Relationships.CheckAttitudeShift(p.NpcId, p.Delta ?? 0, ctx.EventId, p.Why, s.Scene.Number);
                    if (!check.Ok) Reject(check.Code!, i, check.Message!, "Attitude (hostile / indifferent / friendly) moves one step, once per scene, with a reason.", p.NpcId);
                    break;
                }
                case ProposalKinds.AdjustRelationship:
                {
                    if (!Cite(p.NpcId, i, "NPC")) break;
                    if (p.NpcId is null || p.Axis is null) { Reject("REL_INCOMPLETE", i, "adjust_relationship needs npc_id and axis.", "Axis is trust, affection, respect or fear."); break; }
                    var check = s.Relationships.CheckDelta(p.NpcId, p.Axis.Value, p.Delta ?? 0, ctx.EventId, p.Why, s.Scene.Number);
                    if (!check.Ok) Reject(check.Code!, i, check.Message!, "Relationship axes move by small, event-backed steps.", p.NpcId);
                    break;
                }
                case ProposalKinds.NpcLearns:
                {
                    if (!(Cite(p.NpcId, i, "NPC") & Cite(p.FactId, i, "Fact"))) break;
                    if (s.Facts.Get(p.FactId ?? "") is null) Reject("FACT_UNKNOWN", i, $"'{p.FactId}' is not a fact.", "Use a fact id from your context.");
                    if (string.IsNullOrWhiteSpace(p.Why)) Reject("LEARN_NO_CHANNEL", i, "npc_learns needs the channel in 'why'.", "Say how they learned it: witnessed, was told by X, read it. Knowledge spreads only through events.");
                    break;
                }
                case ProposalKinds.AddAlias:
                    if (!Cite(p.EntityId, i, "Entity")) break;
                    if (string.IsNullOrWhiteSpace(p.Alias)) Reject("ALIAS_EMPTY", i, "add_alias needs an alias.", "Give the phrase the player used.");
                    else if (s.Register.Resolve(p.Alias!).Any(id => id != p.EntityId)) Reject("ALIAS_TAKEN", i, $"'{p.Alias}' already refers to {string.Join(", ", s.Register.Resolve(p.Alias!))}.", "Choose a phrase that is not ambiguous.");
                    break;
                case ProposalKinds.SetFlag:
                    if (string.IsNullOrWhiteSpace(p.Flag) || p.Flag!.Any(ch => !(char.IsAsciiLetterLower(ch) || char.IsAsciiDigit(ch) || ch == '_')))
                        Reject("FLAG_INVALID", i, $"Flag '{p.Flag}' is not a lower_snake_case name.", "Use a flag named in an ending predicate.");
                    else if (string.IsNullOrWhiteSpace(p.Why)) Reject("FLAG_NO_REASON", i, "set_flag needs a reason.", "Say which committed event justifies it.");
                    break;
                default:
                    Reject("PROPOSAL_KIND_UNKNOWN", i, $"'{p.Kind}' is not a proposal kind.", $"Use one of: {string.Join(", ", ProposalKinds.All)}.");
                    break;
            }
        }

        // ---- 6. visibility: prose must not state what is DM-only without a reveal --------------------------
        CheckLeaks(response, ctx, revealing, Reject);
        return result;
    }

    /// <summary>A name candidate resolves when it is a registered alias, a vocabulary term, a title, or part of an entity introduced in this response.</summary>
    private static readonly HashSet<string> Calendar = new(StringComparer.Ordinal)
    {
        "monday","tuesday","wednesday","thursday","friday","saturday","sunday","mondays","tuesdays","wednesdays","thursdays","fridays","saturdays","sundays",
        "january","february","march","april","may","june","july","august","september","october","november","december",
        "lunes","martes","miercoles","jueves","viernes","sabado","sabados","domingo","domingos",
    };

    private static readonly Regex Joint = new(@"['’]s?\s+(?:the\s+)?|\s+(?:of|de|del|y)\s+(?:(?:the|la|las|los|el)\s+)?", RegexOptions.Compiled);

    public static bool NameResolves(NameCandidate c, EntityRegister register, IReadOnlyList<string> introducedNames, Func<string, bool>? ordinary = null)
    {
        if (KnownName(c, register, introducedNames)) return true;
        NameCandidate Piece(string phrase) => new() { Phrase = phrase, Tokens = TextNorm.Words(phrase).Select(w => w.Folded).ToList(), Strong = c.Strong };
        bool Fine(string phrase)
        {
            var piece = Piece(phrase);
            return piece.Tokens.Count == 0 || KnownName(piece, register, introducedNames) || ordinary is not null && piece.Tokens.All(t => t.Length <= 2 || ordinary(t));
        }
        // "Try Loreva Saleny", "Beside Grag": the first word is capitalised because the sentence starts there.
        string rest = c.Phrase;
        int space = rest.IndexOf(' ');
        if (c.OpensSentence && space > 0)
        {
            rest = rest[(space + 1)..];
            if (Fine(rest)) return true;
        }
        // "the Umpire's Dollock Fullerworth", "the Bunk of Loreva Saleny": every piece is known or an everyday word.
        foreach (string whole in new[] { c.Phrase, rest })
        {
            var pieces = Joint.Split(whole);
            if (pieces.Length > 1 && pieces.All(Fine) && pieces.Any(p => KnownName(Piece(p), register, introducedNames))) return true;
        }
        return false;
    }

    private static bool KnownName(NameCandidate c, EntityRegister register, IReadOnlyList<string> introducedNames)
    {
        if (register.Resolve(c.Phrase).Count > 0 || register.IsVocabulary(c.Phrase)) return true;
        var tokens = c.Tokens.Where(t => !EntityRegister.IsTitle(t) && !ProperNouns.IsParticle(t)).ToList();
        if (tokens.Count == 0) return true;   // "Captain", "Brother": a form of address
        // Every remaining word must belong to the names of one single entity ("Kell" → "Ostrava Kell").
        HashSet<string>? common = null;
        foreach (var t in tokens)
        {
            var ids = register.Resolve(t);
            if (ids.Count == 0) { common = null; break; }
            if (common is null) common = new HashSet<string>(ids);
            else common.IntersectWith(ids);
        }
        if (common is { Count: > 0 }) return true;
        if (tokens.All(Calendar.Contains) || register.IsPartOfAName(tokens)) return true;
        if (tokens.All(t => register.IsVocabulary(t))) return true;
        foreach (var name in introducedNames)
        {
            var nameTokens = new HashSet<string>(TextNorm.Tokens(name));
            if (tokens.All(nameTokens.Contains)) return true;
        }
        return false;
    }

    /// <summary>Whether a text shown to the player would give away something the party does not know (the same test as for narration).</summary>
    public static bool GivesAwaySecret(StoryState s, string text) => SecretsTold(s, text).Count > 0;

    /// <summary>The ids of the secrets whose substance stands in a text.</summary>
    public static HashSet<string> SecretsTold(StoryState s, string text)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        CheckLeaks(new DmResponse { Narration = text }, new ValidationContext { State = s }, new HashSet<string>(), (_, _, _, _, ids) => { if (ids is [{ } id, ..]) found.Add(id); });
        return found;
    }

    private static void CheckLeaks(DmResponse response, ValidationContext ctx, HashSet<string> revealing, Action<string, int?, string, string, string?[]> reject)
    {
        var s = ctx.State;
        var units = new List<(string Text, string? Speaker)>();
        foreach (var sentence in Sentences(response.Narration)) units.Add((sentence, null));
        foreach (var l in response.Lines) foreach (var sentence in Sentences(l.Text)) units.Add((sentence, l.SpeakerId));
        if (units.Count == 0) return;
        var unitSets = units.Select(u => TextNorm.ContentSet(u.Text)).ToList();
        var whole = new HashSet<string>(unitSets.SelectMany(x => x), StringComparer.Ordinal);

        // Words that are public anyway: names of entities the party knows. They do not count toward a leak.
        var publicWords = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in s.Register.Entities.Where(e => e.KnownToParty && e.Kind != EntityKinds.Secret))
            foreach (var n in e.AllNames()) foreach (var t in TextNorm.ContentTokens(n)) publicWords.Add(t);

        var targets = new List<(string Id, string Text, List<string> KeyTerms, string FactId)>();
        foreach (var sec in s.Trackers.Secrets)
            if (!sec.Revealed) targets.Add((sec.Id, sec.Text, sec.KeyTerms, sec.TruthFactId ?? sec.Id));
        foreach (var f in s.Facts.Facts)
            if (f.IsLive && f.Kind == FactKind.Truth && f.Importance >= 3 && !f.PartyKnows() && !string.IsNullOrWhiteSpace(f.Text) && s.Trackers.Secret(f.Id) is null)
                targets.Add((f.Id, f.Text!, new List<string>(), f.Id));

        foreach (var (id, text, keyTerms, factId) in targets)
        {
            if (revealing.Contains(id) || revealing.Contains(factId) || ctx.MayShow?.Contains(id) == true) continue;
            var secretSet = TextNorm.ContentSet(text);
            var distinctive = new HashSet<string>(secretSet.Where(t => !publicWords.Contains(t)), StringComparer.Ordinal);
            if (distinctive.Count < ctx.Limits.LeakMinTokens) distinctive = secretSet;
            if (distinctive.Count == 0) continue;

            int culprit = -1;
            string how = "";
            for (int u = 0; u < units.Count && culprit < 0; u++)
            {
                int hits = distinctive.Count(unitSets[u].Contains);
                if (hits >= ctx.Limits.LeakMinTokens && (double)hits / distinctive.Count >= ctx.Limits.LeakOverlap) { culprit = u; how = "restates it"; }
            }
            if (culprit < 0)
            {
                int hits = distinctive.Count(whole.Contains);
                if (hits >= ctx.Limits.LeakMinTokens && (double)hits / distinctive.Count >= ctx.Limits.LeakOverlapWholeText) { culprit = 0; how = "gives it away piece by piece"; }
            }
            if (culprit < 0 && keyTerms.Count >= 2)
            {
                int termHits = 0;
                int lastUnit = 0;
                foreach (var term in keyTerms)
                {
                    var termTokens = TextNorm.ContentTokens(term);
                    if (termTokens.Count == 0 || !termTokens.All(whole.Contains)) continue;
                    termHits++;
                    for (int u = 0; u < units.Count; u++) if (termTokens.All(unitSets[u].Contains)) lastUnit = u;
                }
                if (termHits >= Math.Max(2, (keyTerms.Count + 1) / 2)) { culprit = lastUnit; how = $"uses {termHits} of its key terms"; }
            }
            if (culprit < 0) continue;

            string? speaker = units[culprit].Speaker;
            var fact = s.Facts.Get(factId);
            if (speaker is not null && fact is not null && !fact.KnownTo(speaker))
                reject("KNOWLEDGE_BOUNDARY", null, $"{s.Register.NameOf(speaker)} speaks of something they do not know ({id}): \"{Clip(units[culprit].Text)}\".",
                    "Rewrite the line from what this character knows; their knows list does not include it.", new[] { id, speaker });
            else
                reject("SECRET_LEAK", null, $"The text {how}: DM-only {id} — \"{Clip(units[culprit].Text)}\".",
                    $"Either remove it from the prose, or add reveal_secret {{ secret_id: \"{id}\", quote }} if this is the moment the party learns it.", new[] { id });
        }
    }

    public static List<string> Sentences(string? text)
    {
        var list = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is '.' or '!' or '?' or '\n' or ';')
            {
                if (i > start && text[start..i].Trim().Length > 0) list.Add(text[start..i].Trim());
                start = i + 1;
            }
        }
        if (start < text.Length && text[start..].Trim().Length > 0) list.Add(text[start..].Trim());
        return list;
    }

    private static string Clip(string text) => text.Length <= 90 ? text : text[..87] + "…";
}
