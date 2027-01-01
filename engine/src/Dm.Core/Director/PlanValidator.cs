using Dm.Core.Story.Drama;
using System.Text.RegularExpressions;
using Dm.Core.Campaign;
using Dm.Core.Rules;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Names;
using Dm.Core.Story.Text;

namespace Dm.Core.Director;

/// <summary>What the validator found: human-readable repair instructions and their codes.</summary>
public sealed class PlanProblems
{
    public List<string> Messages { get; } = new();
    public List<string> Codes { get; } = new();
    /// <summary>Every problem concerns story proposals only (the prose and effects themselves are sound).</summary>
    public bool ProposalsOnly { get; set; } = true;
    public bool Ok => Messages.Count == 0;

    public void Add(string code, string message, bool proposalOnly = false)
    {
        Messages.Add($"[{code}] {message}");
        if (!Codes.Contains(code)) Codes.Add(code);
        if (!proposalOnly) ProposalsOnly = false;
    }
}

/// <summary>
/// Makes a model's <see cref="TurnPlan"/> safe to apply: normalises it, lets the engine mint the names it asked
/// for, and checks everything — structure, the SRD difficulty ladder, both branches of a check, every engine
/// effect, canon consistency and knowledge boundaries — before a single die is rolled or fact written.
/// </summary>
public static class PlanValidator
{
    private static readonly Regex Token = new(@"\{(new:[a-z0-9_]+)(\.short)?\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex StoryId = new(@"^(?:npc|pc|loc|item|fac|thr|prm|sec|clk|f|ev|utt|scn|tru|clue|end|sum):[A-Za-z0-9_\-]+$", RegexOptions.Compiled);
    private static readonly Regex SpanishContraction = new(@"(?<![\p{L}])([Dd]e|[Aa]) el (?=\p{Ll})", RegexOptions.Compiled);
    private static readonly Regex AnyBrace = new(@"\{[^{}]{0,40}\}", RegexOptions.Compiled);
    private static readonly Regex InventedNumber = new(
        @"\b(?:DC|CD)\s*\d+|\b\d+\s*(?:points?\s+of\s+(?:\w+\s+)?damage|(?:\w+\s+)?damage\b|hit\s+points?|HP\b|puntos?\s+de\s+(?:daño|golpe|vida)|de\s+daño)|\b(?:roll(?:s|ed)?|saca(?:s|n)?|tira(?:s|n)?)\s+(?:a|an|un)\s+\d+",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex Boilerplate = new(
        @"(what\s+(?:do|will|would)\s+you\s+(?:do|like\s+to\s+do)\s*(?:now|next)?\s*\?|¿\s*qu[ée]\s+(?:haces|har[áa]s|quieres\s+hacer)\s*(?:ahora)?\s*\?)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex GoesUpTo = new(
        @"\b(sit|sits|kneel|crouch|lean|touch|approach|bend|stoop|join|lay (a|my) hand|take (his|her|their) hand|(go|walk|step|cross|come|move) (over|up|across|to)|nearest|me siento|me acerco|me arrodillo|me agacho|me inclino|toco|le (cojo|tomo) la mano|pongo la mano|voy (hacia|hasta|al?)|m[aá]s cercan[oa])\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Somebody met before who turns up again is the same person, not a second one of the same name: where the DM creates
    /// them anew, the one there is comes in instead, and the plan's placeholder stands for them everywhere.
    /// </summary>
    public static IReadOnlyCollection<string> ReturningIntoPlan(GameSession g, TurnPlan plan)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        void Bring(List<DmEffect> effects)
        {
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                var e = effects[i];
                if (e.Type != "spawn_creature" || string.IsNullOrWhiteSpace(e.Name) || Dm.Core.Story.Text.ProperNouns.Find("x " + e.Name).Count == 0) continue;
                var same = g.State.Creatures.Values.Where(c => string.Equals(c.Name, e.Name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
                if (same.Count != 1) continue;
                var known = same[0];
                if (e.NewId is not null) ids[e.NewId] = known.Id;
                if (g.IsPartyMember(known.Id)) { effects.RemoveAt(i); continue; }
                effects[i] = new DmEffect { Type = "move_creature", TargetIds = { known.Id }, Where = string.IsNullOrEmpty(e.Where) ? "near:" + g.State.Leader.Id : e.Where, Reason = e.Reason };
            }
        }
        Bring(plan.Effects);
        foreach (var (_, branch) in plan.Branches()) Bring(branch.Effects);
        if (ids.Count == 0) return ids.Values;

        string? Id(string? s) => s is null ? null : ids.TryGetValue(s, out var real) ? real : s.StartsWith("near:", StringComparison.Ordinal) && ids.TryGetValue(s[5..], out var by) ? "near:" + by : s;
        void Everywhere(List<DmEffect> effects, List<SpokenLine> speech, List<Proposal> proposals)
        {
            foreach (var e in effects)
            {
                for (int i = 0; i < e.TargetIds.Count; i++) e.TargetIds[i] = Id(e.TargetIds[i])!;
                for (int i = 0; i < e.HostileIds.Count; i++) e.HostileIds[i] = Id(e.HostileIds[i])!;
                for (int i = 0; i < e.SurprisedIds.Count; i++) e.SurprisedIds[i] = Id(e.SurprisedIds[i])!;
                (e.SourceId, e.FromId, e.ToId, e.CompanionId, e.Where) = (Id(e.SourceId), Id(e.FromId), Id(e.ToId), Id(e.CompanionId), Id(e.Where));
            }
            foreach (var line in speech) line.SpeakerId = Id(line.SpeakerId);
            proposals.RemoveAll(p => p.Kind == ProposalKinds.IntroduceEntity && p.EntityId is not null && ids.ContainsKey(p.EntityId));
            for (int i = 0; i < proposals.Count; i++)
            {
                string json = Dm.Core.Common.Json.Serialize(proposals[i]), told = json;
                foreach (var (from, to) in ids) told = told.Replace($"\"{from}\"", $"\"{to}\"", StringComparison.Ordinal);
                if (told != json) proposals[i] = Dm.Core.Common.Json.Deserialize<Proposal>(told);
            }
        }
        Everywhere(plan.Effects, plan.Speech, plan.Proposals);
        foreach (var (_, branch) in plan.Branches()) Everywhere(branch.Effects, branch.Speech, branch.Proposals);
        foreach (var act in plan.Interpretation.Acts)
            for (int i = 0; i < act.TargetIds.Count; i++) act.TargetIds[i] = Id(act.TargetIds[i])!;
        return ids.Values;
    }

    /// <summary>
    /// A nameless figure that speaks is made somebody even when the DM forgets to say so, and a protagonist who says they
    /// sit down beside that person is walked there, so that the picture shows what the words tell.
    /// </summary>
    public static void FolkIntoPlan(GameSession g, TurnPlan plan, string? playerText)
    {
        if (g.State.Map.Folk.Count == 0) return;
        foreach (var line in plan.Speech.Where(l => l.SpeakerId is not null).ToList())
        {
            string id = line.SpeakerId!;
            Dm.Core.World.FolkFigure? figure = null;
            if (id.StartsWith("folk:", StringComparison.Ordinal))
            {
                figure = g.FolkMeant(id, null);
                line.SpeakerId = "new:" + id.Replace(':', '_');
            }
            else if (id.StartsWith("new:", StringComparison.Ordinal) && !plan.Proposals.Any(p => p.Kind == "introduce_entity"))
                figure = g.FolkMeant(null, null, id[4..]);
            if (figure is null || plan.Effects.Any(e => e.NewId == line.SpeakerId)) continue;
            plan.Effects.Insert(0, new DmEffect { Type = "spawn_creature", NewId = line.SpeakerId, StatBlock = "commoner", FromId = figure.Id });
        }
        // Without a role or a name they could not speak: they are what their group is.
        foreach (var e in plan.Effects.Where(e => e.Type == "spawn_creature" && string.IsNullOrWhiteSpace(e.Role) && string.IsNullOrWhiteSpace(e.Name)))
            if (g.FolkMeant(e.FromId, e.Where, e.OneLine, e.NewId) is { } one) (e.Role, e.FromId) = (GameSession.OneOf(one.Who), one.Id);
        if (playerText is null || g.State.Encounter is { Over: false } || !GoesUpTo.IsMatch(playerText)
            || plan.Effects.Any(e => e.Type == "travel_to" || (e.Type == "walk_to" && e.Where?.StartsWith("zone:", StringComparison.Ordinal) != true))) return;
        var met = plan.Effects.FirstOrDefault(e => e.Type == "spawn_creature" && e.NewId is not null && g.FolkMeant(e.FromId, e.Where, e.Role, e.OneLine, e.Name, e.NewId) is { } f && f.Pos.DistanceFeet(g.State.Leader.Pos) > 5);
        if (met is null) return;
        plan.Effects.RemoveAll(e => e.Type == "walk_to");   // "along the beds" was only the way to this one bed
        plan.Effects.Insert(plan.Effects.IndexOf(met) + 1, new DmEffect { Type = "walk_to", Where = "near:" + met.NewId });
        plan.Interpretation.Acts.Add(new PlanAct { Kind = "attempt", ActorId = g.State.PlayerId, Goal = "go up to them" });
    }

    private static readonly Regex LaysHands = new(
        @"\b(grab|seize|hold|search|frisk|shove|push|pull|block|corner|hug|embrace|shake|tap|(stand|step|get|plant myself) (between|in front|before|beside|next|behind|in)|agarro|cojo|sujeto|registro|cacheo|empujo|abrazo|bloqueo|me (pongo|planto|coloco|interpongo) (entre|delante|frente|al lado|junto|detr[aá]s))\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex Quoted = new("[\"“”«»][^\"“”«»]*[\"“”«»]", RegexOptions.Compiled);

    /// <summary>
    /// The person the player's own words take them up to (a hand on the wrist, standing in someone's way) when the plan
    /// forgets the walk: the party is there before the dice, so that the picture shows what the words tell. Null when
    /// nobody has to move: already close, a plan that moves them itself, something done unseen, or an enemy.
    /// </summary>
    public static Dm.Core.Rules.Creature? GoneUpTo(GameSession g, TurnPlan plan, string? playerText)
    {
        if (playerText is null || g.State.Encounter is { Over: false } || plan.Resolution is not ("check" or "auto_success" or "none")) return null;
        if (plan.Effects.Any(e => e.Type is "walk_to" or "travel_to" or "start_encounter") || plan.Check?.Skill is "stealth" or "sleight_of_hand") return null;
        string deeds = Quoted.Replace(playerText, " ");
        if (!GoesUpTo.IsMatch(deeds) && !LaysHands.IsMatch(deeds)) return null;
        var id = plan.Interpretation.Acts.Where(a => a.Kind == "attempt").SelectMany(a => a.TargetIds).FirstOrDefault(t => g.State.Creatures.ContainsKey(t) && !g.IsPartyMember(t));
        if (id is null) return null;
        var c = g.State.Creatures[id];
        return !c.Dead && c.LocationId == g.State.CurrentLocationId && c.Attitude != Dm.Core.Rules.Attitude.Hostile && g.PartySees(c) && c.Pos.DistanceFeet(g.State.Leader.Pos) > 5 ? c : null;
    }

    private static readonly Regex Asks = new(@"\?|\b(tell me|show me|let me know|explain|dime|decidme|cu[eé]ntame|ens[eé]ñame|expl[ií]came)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex GoesAfterwards = new(
        @"\b((then|and|after that|afterwards|before) (i('ll| will| shall| am going to|'m going to)? |we('ll| will)? )(go|walk|head|leave|set off|return|make my way|be off|be on my way|climb|cross)|(luego|despu[eé]s|y|entonces) (me (voy|marcho|ir[eé])|voy|vuelvo|ir[eé]|volver[eé]|salgo|bajo|subo))\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>"Tell me what he was counting, and I'll walk back to the well": an answer first, a walk afterwards.</summary>
    public static bool AsksThenGoes(string? playerText) => playerText is not null && Asks.IsMatch(playerText) && GoesAfterwards.IsMatch(playerText);

    /// <summary>How far off somebody can be and still be talking with the party rather than calling to it.</summary>
    private const int TalkingFeet = 30;

    /// <summary>
    /// Whoever was asked something and answers in a plan that has already walked the party out of talking distance: the
    /// words would reach the player from a place they have left. Null when they come along or the walk goes to them.
    /// </summary>
    public static Dm.Core.Rules.Creature? LeftBehind(GameSession g, TurnPlan plan, string? playerText)
    {
        if (playerText is null || g.State.Encounter is { Over: false } || !Asks.IsMatch(playerText)) return null;
        if (plan.Effects.LastOrDefault(e => e.Type == "walk_to") is not { } walk || plan.Effects.Any(e => e.Type == "travel_to")) return null;
        if (EffectOps.ResolveWhere(g, walk.Where, id => id ?? "", g.State.PlayerId) is not { } goal) return null;
        var from = g.State.Leader.Pos;
        return plan.Speech.Select(l => g.State.Creatures.GetValueOrDefault(l.SpeakerId ?? "")).FirstOrDefault(c => c is { Dead: false } && c.LocationId == g.State.CurrentLocationId && !g.IsPartyMember(c.Id)
            && c.Pos.DistanceFeet(from) <= TalkingFeet && c.Pos.DistanceFeet(goal) > TalkingFeet
            && !plan.Effects.Any(e => e.Type == "move_creature" && e.TargetIds.Contains(c.Id)));
    }

    private static readonly string[] SocialSkills = { "persuasion", "deception", "intimidation", "performance" };

    /// <summary>SRD 5.2.1, Influence: after a failed check one waits 24 hours before urging the same creature in the same way.</summary>
    public static bool RefusedToday(GameSession g, RulingRecord r) => r.Resolution == "check" && r.Outcome.EndsWith("failure", StringComparison.Ordinal)
        && SocialSkills.Contains(r.Skill) && g.State.WorldMinutes - r.WorldMinutes < 24 * 60;

    /// <summary>Everybody the failed words were meant for who is still here: the check names them all, and any of them may be the one who refused.</summary>
    public static List<Dm.Core.Rules.Creature> Refusers(GameSession g, RulingRecord r) => r.TargetIds.Select(id => g.State.Creatures.GetValueOrDefault(id))
        .Where(c => c is { Dead: false } && c.LocationId == g.State.CurrentLocationId && !g.IsPartyMember(c.Id)).Select(c => c!).Distinct().ToList();

    /// <summary>Who gives up a secret unrolled today after refusing on a failed check: the dice would have counted for nothing.</summary>
    public static Dm.Core.Rules.Creature? RefusalUndone(GameSession g, TurnPlan plan)
    {
        if (plan.Resolution == "check" || plan.Effects.Any(e => e.Type is "give_item" or "transfer_coins")) return null;
        var told = plan.Proposals.Where(p => p.Kind == ProposalKinds.RevealSecret).Select(p => p.Quote ?? "").Where(q => q.Length > 0).ToList();
        if (told.Count == 0) return null;
        return g.State.Rulings.Where(r => RefusedToday(g, r)).SelectMany(r => Refusers(g, r))
            .FirstOrDefault(c => plan.Speech.Any(l => l.SpeakerId == c.Id && told.Any(q => l.Text.Contains(q.Trim(), StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>Who has already refused the same thing twice today on failed checks and is about to be rolled against a third time.</summary>
    public static Dm.Core.Rules.Creature? ThirdAsking(GameSession g, TurnPlan plan)
    {
        if (plan.Resolution != "check" || plan.Check is not { } c || !SocialSkills.Contains(c.Skill)) return null;
        var asked = plan.Interpretation.Acts.SelectMany(a => a.TargetIds).ToHashSet(StringComparer.Ordinal);
        return RefusedBefore(g, plan).SelectMany(r => Refusers(g, r))
            .Where(x => asked.Contains(x.Id)).GroupBy(x => x.Id).FirstOrDefault(x => x.Count() >= 2)?.First();
    }

    /// <summary>
    /// What was refused does not get easier for being asked again: the same thing of the same person by the same skill, on the day
    /// it was refused, is at least as hard as it was.
    /// </summary>
    public static void HoldTheDifficulty(GameSession g, TurnPlan plan)
    {
        if (plan.Resolution != "check" || plan.Check is not { } c || !SocialSkills.Contains(c.Skill)) return;
        var asked = plan.Interpretation.Acts.SelectMany(a => a.TargetIds).ToHashSet(StringComparer.Ordinal);
        int before = RefusedBefore(g, plan).Where(r => r.Skill == c.Skill && r.TargetIds.Any(asked.Contains)).Select(r => r.Dc).DefaultIfEmpty(0).Max();
        if (before > c.Dc) c.Dc = before;
    }

    /// <summary>Today's refusals that were about what this plan is about.</summary>
    private static List<RulingRecord> RefusedBefore(GameSession g, TurnPlan plan)
    {
        var names = TextNorm.ContentSet(string.Join(' ', g.State.Creatures.Values.Where(x => x.LocationId == g.State.CurrentLocationId).Select(x => x.Name)) + " ask asks tell told answer offers offer trade");
        HashSet<string> About(string text) => TextNorm.ContentSet(text).Where(w => !names.Contains(w)).ToHashSet(StringComparer.Ordinal);
        var now = About(plan.Interpretation.Summary);
        return g.State.Rulings.Where(r => RefusedToday(g, r) && About(r.Intent).Count(now.Contains) >= 2).ToList();
    }

    /// <summary>Whether a question comes with something said to move the other: a full sentence that is not itself a question.</summary>
    public static bool Presses(string? playerText) => playerText is not null && playerText.Contains('?')
        && Regex.Matches(playerText, @"[^.!?…]+[.!?…]?").Any(m => !m.Value.EndsWith('?') && m.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 5);

    public static void Normalise(TurnPlan plan)
    {
        plan.Narration = (plan.Narration ?? "").Trim();
        plan.LeadIn = (plan.LeadIn ?? "").Trim();
        // An epilogue may run on to spring; the clock stops where the story does.
        if (plan.Effects is not null && plan.Effects.Any(e => e.Type == "end_adventure")) plan.TimeMinutes = 0;
        plan.Speech ??= new();
        plan.Interpretation ??= new();
        plan.Interpretation.Acts ??= new();
        plan.Interpretation.ActTags ??= new();
        plan.Interpretation.Summary ??= "";
        plan.Resolution = string.IsNullOrWhiteSpace(plan.Resolution) ? "none" : plan.Resolution.Trim().ToLowerInvariant();
        plan.Question = (plan.Question ?? "").Trim();
        plan.Cost = (plan.Cost ?? "").Trim().ToLowerInvariant();
        plan.Effects ??= new();
        plan.Proposals ??= new();
        plan.CitedIds ??= new();
        plan.DmNotes ??= "";
        if (plan.Resolution != "check") plan.Check = null;
        foreach (var act in plan.Interpretation.Acts)
        {
            act.Kind = (act.Kind ?? "").Trim().ToLowerInvariant();
            act.TargetIds ??= new();
            act.ActorId ??= ""; act.Goal ??= ""; act.Approach ??= "";
        }
        if (plan.Check is { } c)
        {
            c.ActorId = (c.ActorId ?? "").Trim();
            c.Ability = (c.Ability ?? "").Trim().ToLowerInvariant();
            c.Skill = (c.Skill ?? "").Trim().ToLowerInvariant().Replace(' ', '_');
            if (c.Skill is "none" or "null") c.Skill = "";
            c.Advantage = string.IsNullOrWhiteSpace(c.Advantage) ? "none" : c.Advantage.Trim().ToLowerInvariant();
            c.Risk = string.IsNullOrWhiteSpace(c.Risk) ? "low" : c.Risk.Trim().ToLowerInvariant();
            c.Basis ??= ""; c.Stakes = (c.Stakes ?? "").Trim();
            c.RuleIds ??= new();
            c.OnSuccess ??= new(); c.OnFailure ??= new();
            // An empty optional branch is the same as none.
            if (c.OnGreatSuccess is { } g && string.IsNullOrWhiteSpace(g.Narration) && string.IsNullOrWhiteSpace(g.Consequence)) c.OnGreatSuccess = null;
            if (c.OnBadFailure is { } b && string.IsNullOrWhiteSpace(b.Narration) && string.IsNullOrWhiteSpace(b.Consequence)) c.OnBadFailure = null;
        }
        foreach (var (_, branch) in plan.Branches())
        {
            branch.Narration = (branch.Narration ?? "").Trim();
            branch.Consequence = (branch.Consequence ?? "").Trim();
            branch.Speech ??= new(); branch.Effects ??= new(); branch.Proposals ??= new();
        }
        foreach (var e in AllEffects(plan))
        {
            e.Type = (e.Type ?? "").Trim().ToLowerInvariant();
            e.TargetIds ??= new(); e.HostileIds ??= new(); e.SurprisedIds ??= new(); e.FactIds ??= new();
            // The schema makes every field a string; "" means absent.
            if (e.SourceId == "") e.SourceId = null;
            if (e.FromId == "") e.FromId = null;
            if (e.ToId == "") e.ToId = null;
            if (e.ItemId == "") e.ItemId = null;
            if (e.NewId == "") e.NewId = null;
            if (e.Where == "") e.Where = null;
            if (e.ExitId == "") e.ExitId = null;
            if (e.LocationId == "") e.LocationId = null;
            if (e.EndingId == "") e.EndingId = null;
            if (e.State is not null) e.State = e.State.Trim().ToLowerInvariant();
        }
        foreach (var p in AllProposals(plan))
        {
            p.Kind = (p.Kind ?? "").Trim().ToLowerInvariant();
            if (p.Object == "") p.Object = null;
            if (p.Value == "") p.Value = null;
            if (p.Holder == "") p.Holder = null;
            if (p.Supersedes == "") p.Supersedes = null;
            if (p.Quote == "") p.Quote = null;
            if (p.EntityId == "") p.EntityId = null;
            if (p.DueCondition == "") p.DueCondition = null;
            if (p.DueWorldMinutes is <= 0) p.DueWorldMinutes = null;
            if (p.Basis is { Count: 0 }) p.Basis = null;
            if (p.Knowers is { Count: 0 }) p.Knowers = null;
            if (p.ThreadType == "") p.ThreadType = null;
        }
    }

    private static IEnumerable<DmEffect> AllEffects(TurnPlan plan) => plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects));
    private static IEnumerable<Proposal> AllProposals(TurnPlan plan) => plan.Proposals.Concat(plan.Branches().SelectMany(b => b.Branch.Proposals));

    /// <summary>
    /// The engine mints every name the plan asks for (<c>introduce_entity</c> with an empty name, <c>spawn_creature</c>
    /// with a role), then replaces <c>{new:x}</c> / <c>{new:x.short}</c> tokens in all prose. A spawned creature that
    /// has a name or role also becomes a story entity so it can speak at once. <paramref name="minted"/> keeps names
    /// stable across repair attempts of the same turn.
    /// </summary>
    public static void MintAndSubstitute(GameSession g, TurnPlan plan, Dictionary<string, MintedName> minted)
    {
        var names = new Dictionary<string, (string Full, string Short)>();

        void Path(List<Proposal> proposals, List<DmEffect> effects, List<Proposal> inherited)
        {
            int auto = 0;
            foreach (var p in proposals.Where(p => p.Kind == ProposalKinds.IntroduceEntity))
            {
                p.EntityId ??= $"new:auto{++auto}";
                bool needsName = string.IsNullOrWhiteSpace(p.Name) || Token.IsMatch(p.Name!);
                if (needsName && p.EntityKind is EntityKinds.Npc or EntityKinds.Location or EntityKinds.Faction)
                {
                    var kind = p.EntityKind switch { EntityKinds.Location => NameKind.Place, EntityKinds.Faction => NameKind.Faction, _ => NameKind.Person };
                    if (!minted.TryGetValue(p.EntityId, out var m)) minted[p.EntityId] = m = g.MintName(kind, p.Culture, null, p.Role);
                    p.Name = m.Full;
                    p.ShortName = m.Short.Length > 0 && m.Short != m.Full ? m.Short : null;
                }
                if (!string.IsNullOrWhiteSpace(p.Name)) names[p.EntityId] = (p.Name!, p.ShortName ?? p.Name!);
            }
            foreach (var e in effects.Where(e => e.Type == "spawn_creature" && e.NewId is not null))
            {
                var all = proposals.Concat(inherited);
                if (all.Any(p => p.Kind == ProposalKinds.IntroduceEntity && p.EntityId == e.NewId))
                {
                    if (names.TryGetValue(e.NewId!, out var known)) e.Name = known.Full;
                    continue;
                }
                bool known2 = g.Packs.Rules.Monsters.TryGetValue(e.StatBlock ?? "", out var def);
                bool person = known2 && def!.Type.Equals("humanoid", StringComparison.OrdinalIgnoreCase);
                string? shortName = null;
                if (string.IsNullOrWhiteSpace(e.Name) && person && !string.IsNullOrWhiteSpace(e.Role))
                {
                    if (!minted.TryGetValue(e.NewId!, out var m)) minted[e.NewId!] = m = g.MintName(NameKind.Person, e.Culture, null, e.Role);
                    e.Name = m.Full;
                    shortName = m.Short.Length > 0 && m.Short != m.Full ? m.Short : null;
                }
                if (!string.IsNullOrWhiteSpace(e.Name))
                {
                    names[e.NewId!] = (e.Name!, shortName ?? e.Name!);
                    if (g.State.Story.Register.Resolve(e.Name!).Count == 0)
                        proposals.Add(new Proposal
                        {
                            Kind = ProposalKinds.IntroduceEntity, EntityId = e.NewId, Name = e.Name, ShortName = shortName, EntityKind = EntityKinds.Npc,
                            OneLine = !string.IsNullOrWhiteSpace(e.OneLine) ? e.OneLine : !string.IsNullOrWhiteSpace(e.Role) ? e.Role : def is not null ? g.Packs.MonsterName(def.Id, g.Lang).ToLowerInvariant() : "a newcomer",
                            Role = e.Role, Culture = e.Culture, StatBlockRef = e.StatBlock,
                        });
                }
                else if (known2)
                    names[e.NewId!] = (g.Packs.MonsterNameWithArticle(def!.Id, g.Lang), g.Packs.MonsterNameWithArticle(def.Id, g.Lang));
            }
        }

        Path(plan.Proposals, plan.Effects, new List<Proposal>());
        foreach (var (_, b) in plan.Branches()) Path(b.Proposals, b.Effects, plan.Proposals);

        string Sub(string? text)
        {
            if (string.IsNullOrEmpty(text) || text.IndexOf('{') < 0) return text ?? "";
            string put = Token.Replace(text, m => names.TryGetValue(m.Groups[1].Value.ToLowerInvariant(), out var n) ? (m.Groups[2].Success ? n.Short : n.Full) : m.Value);
            // "de" + "el lobo" is one word in Spanish.
            return g.Lang == "es" ? SpanishContraction.Replace(put, m => m.Groups[1].Value + "l ") : put;
        }
        void SubBranch(OutcomeBranch b)
        {
            b.Narration = Sub(b.Narration);
            b.Consequence = Sub(b.Consequence);
            foreach (var l in b.Speech) l.Text = Sub(l.Text);
            SubProposals(b.Proposals);
        }
        void SubProposals(List<Proposal> list)
        {
            foreach (var p in list)
            {
                p.Quote = p.Quote is null ? null : Sub(p.Quote);
                p.Text = p.Text is null ? null : Sub(p.Text);
                p.Value = p.Value is null ? null : Sub(p.Value);
                p.Terms = p.Terms is null ? null : Sub(p.Terms);
                p.OneLine = p.OneLine is null ? null : Sub(p.OneLine);
            }
        }
        plan.Narration = Sub(plan.Narration);
        plan.Question = Sub(plan.Question);
        foreach (var l in plan.Speech) l.Text = Sub(l.Text);
        SubProposals(plan.Proposals);
        if (plan.Check is { } c) c.Stakes = Sub(c.Stakes);
        foreach (var (_, b) in plan.Branches()) SubBranch(b);
    }

    /// <summary>
    /// A secret of the adventure told without a roll while the party holds too little that points to it. Being asked is no reason to tell:
    /// said in the charter it did not hold, so it is held here. What the dice bring out stands in a branch and is not looked at.
    /// </summary>
    public static string? UnearnedSecret(GameSession g, TurnPlan plan, IReadOnlySet<string>? mayShow = null)
    {
        var story = g.State.Story;
        // A shove or a leap wins ground and no confession: pushed aside at a door, a sentry blurted out the heart of the mystery.
        bool byForce = plan.Check?.Skill is "athletics" or "acrobatics" || plan.Check is { Skill.Length: 0, Ability: "str" or "dex" or "con" };
        var told = plan.Proposals.Concat(byForce ? plan.Branches().SelectMany(b => b.Branch.Proposals).Where(p => p.SecretId is not null
            && story.Trackers.Secret(p.SecretId)?.KnownBy.Any(k => k != Ids.Party && story.Scene.Present.Contains(k)) == true) : []);
        foreach (string id in told.Where(p => p.Kind == ProposalKinds.RevealSecret && p.SecretId is not null).Select(p => p.SecretId!).ToList())
        {
            if (mayShow?.Contains(id) == true) continue;
            if (story.Trackers.Secret(id) is not { Revealed: false, Importance: >= 2 } secret) continue;
            int clues = story.Bible.Clues.Count(c => c.Reveals == id);
            if (clues > 0 && secret.CluesPlanted.Count < Math.Min(clues, DramaManager.CluesForReveal)) return id;
        }
        return null;
    }

    /// <summary>Asked of the ruling only: when the outcome of a roll is told, the dice have already earned it.</summary>
    public static void SecretProblems(GameSession g, TurnPlan plan, PlanProblems problems, IReadOnlySet<string>? mayShow = null)
    {
        if (UnearnedSecret(g, plan, mayShow) is { } free)
            problems.Add("SECRET_UNEARNED", $"[{free}] is given away for the asking: the party has not found enough that points to it, and no roll was made to get it out of anybody (strength or speed wins ground, not a confession). Whoever knows it does not say it: they lie, name a price, "
                + "turn the talk, or say it is none of the protagonist's business. Take reveal_secret and those words out. If the player pressed them hard or showed proof, make it a check with the secret in on_success; if something here would give a hint of it, let it be seen, with plant_clue.");
    }

    /// <summary>Those here whom the player's own words or deed strike at: a declared blow, or harm the plan has a party member do to them.</summary>
    private static List<Creature> ChosenFoes(GameSession g, TurnPlan plan, string? playerText)
    {
        var all = plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)).ToList();
        bool blow = AttackIntent.Declared(playerText) || AttackIntent.Confirmed(playerText) || AttackIntent.Declared(g.State.Pending.Question?.PlayerText)
            || plan.Interpretation.ActTags.Contains("violence") && all.Any(e => e.Type == "start_encounter" || e.Type == "damage" && g.IsPartyMember(e.SourceId ?? plan.Check?.ActorId ?? ""));
        if (!blow) return new();
        return plan.Interpretation.Acts.Where(a => a.Kind == "attempt" && g.IsPartyMember(a.ActorId)).SelectMany(a => a.TargetIds).Distinct()
            .Select(id => g.State.Creatures.GetValueOrDefault(id)).OfType<Creature>()
            // Not by sight alone: a man watched from a doorway stood outside the map's line of sight, and the rush the player had been warned about
            // and confirmed was refused twice over. Whoever is in this place and not hiding can be gone for.
            .Where(v => !v.Dead && !g.IsPartyMember(v.Id) && (g.PartySees(v) || v.LocationId == g.State.CurrentLocationId && !Rules.Stats.ConditionIds(g.Packs.Rules, v).Any(c => c is "hidden" or "invisible"))).ToList();
    }

    public static PlanProblems Validate(GameSession g, TurnPlan plan, IReadOnlySet<string> suppliedIds, bool combat, bool dmInitiated, string? speakerOnly = null, Func<string, bool>? ordinaryWord = null, string? playerText = null,
        IReadOnlySet<string>? mayShow = null)
    {
        var problems = new PlanProblems();
        var state = g.State;
        var rules = g.Packs.Rules;
        var story = state.Story;

        // Citations are telemetry: anything that is not a story id the model was shown is dropped, not punished.
        plan.CitedIds.RemoveAll(id => !(suppliedIds.Contains(id) || story.Scene.Present.Contains(id) || id == story.Scene.LocationId || state.PartyIds.Contains(id)) || !StoryId.IsMatch(id));

        // ---- structure -------------------------------------------------------------------------------
        if (Array.IndexOf(PlanVocabulary.Resolutions, plan.Resolution) < 0)
            problems.Add("RESOLUTION_UNKNOWN", $"resolution '{plan.Resolution}' must be one of: {string.Join(", ", PlanVocabulary.Resolutions)}.");
        if (plan.Narration.Length == 0 && plan.Speech.Count == 0 && plan.LeadIn.Length == 0)
            problems.Add("NARRATION_EMPTY", "narration is empty. Say what the player perceives (or give a speech line).");
        if (plan.Narration.Length > 1600)
            problems.Add("NARRATION_TOO_LONG", "narration is far too long. Keep it to 2-5 sentences.");
        if (plan.Resolution == "ask_player" && plan.Question.Length == 0)
            problems.Add("QUESTION_MISSING", "resolution ask_player needs a question.");
        if (plan.Resolution == "check" && plan.Check is null)
            problems.Add("CHECK_MISSING", "resolution check needs the check object with both outcome branches.");
        if (plan.TimeMinutes is < 0 or > 720)
            problems.Add("TIME_OUT_OF_BOUNDS", "time_minutes must be between 0 and 720.");
        if (combat && plan.Cost is not ("action" or "bonus" or "free"))
            problems.Add("COST_MISSING", "In combat, cost must be action, bonus or free.");
        foreach (var act in plan.Interpretation.Acts)
            if (Array.IndexOf(PlanVocabulary.ActKinds, act.Kind) < 0)
                problems.Add("ACT_KIND_UNKNOWN", $"act kind '{act.Kind}' must be one of: {string.Join(", ", PlanVocabulary.ActKinds)}.");
        plan.Interpretation.ActTags.RemoveAll(t => !ActTags.IsKnown(t));

        // ---- prose rules -------------------------------------------------------------------------------
        foreach (var (where, text) in AllProse(plan))
        {
            if (AnyBrace.Match(text) is { Success: true } brace)
                problems.Add("TOKEN_UNKNOWN", $"{where} contains '{brace.Value}', which is not a placeholder declared by an introduce_entity proposal or spawn_creature effect in this plan.");
            if (InventedNumber.Match(text) is { Success: true } num)
                problems.Add("NUMBER_INVENTED", $"{where} states a game number (\"{num.Value}\"). Never state DCs, damage or roll numbers: the engine shows them. Describe it in the fiction.");
        }
        if (Boilerplate.IsMatch(plan.Narration) || plan.Speech.Any(l => Boilerplate.IsMatch(l.Text)))
            problems.Add("BOILERPLATE", "Do not end by asking what the player does. End on the situation itself.");

        // ---- agency: nobody speaks or decides for the protagonist ----------------------------------------
        foreach (var (where, lines) in AllSpeech(plan))
            foreach (var line in lines)
            {
                if (line.SpeakerId == state.PlayerId)
                    problems.Add("AGENCY", $"{where} has a line spoken by the protagonist [{state.PlayerId}]. Never write the player character's words.");
                else if (string.IsNullOrWhiteSpace(line.Text))
                    problems.Add("SPEECH_EMPTY", $"{where} has an empty line for {line.SpeakerId}.");
                else if (speakerOnly is not null && line.SpeakerId != speakerOnly)
                    problems.Add("SPEAKER_NOT_ALLOWED", $"Only [{speakerOnly}] speaks in this reply.");
                else if (state.Creatures.TryGetValue(line.SpeakerId, out var sp) && !g.IsPartyMember(sp.Id) && sp.LocationId == state.CurrentLocationId && !Stats.CanAct(rules, sp) && !sp.Dead)
                    problems.Add("SPEAKER_INCAPACITATED", $"{sp.Name} cannot speak right now (unconscious or incapacitated).");
            }

        // ---- questions do not act; offers do not transfer ---------------------------------------------------
        var kinds = plan.Interpretation.Acts.Select(a => a.Kind).ToList();
        bool anyAttempt = kinds.Contains("attempt");
        if (!dmInitiated && kinds.Count > 0 && !anyAttempt)
        {
            bool onlyAsk = kinds.All(k => k is "ask_dm" or "ask_npc" or "hypothetical" or "meta");
            // "Your palms are red with rust. Where did you get yours?" is a question with an argument behind it: words that work on
            // somebody who has something to lose may be rolled for. A bare question never is.
            bool pressed = kinds.Contains("ask_npc") && plan.Check?.Skill is "persuasion" or "intimidation" or "deception" or "insight" && Presses(playerText);
            if (onlyAsk && plan.Resolution == "check" && !pressed)
                problems.Add("QUESTION_ACTED", "The player only asked or wondered; nothing was attempted. Answer the question (resolution none); do not roll a check or change the world.");
            // Someone stepping up to answer, or a voice from the next bunk, is the world answering, not the player acting.
            bool Answering(DmEffect e) => e.Type is "advance_time" or "set_weather" || (e.Type == "walk_to" && playerText is not null && GoesUpTo.IsMatch(playerText)) || (e.Type == "spawn_creature" && e.FromId?.StartsWith("folk:", StringComparison.Ordinal) == true) || (e.Type is "spawn_creature" or "move_creature" && kinds.Contains("ask_npc") && !e.TargetIds.Any(g.IsPartyMember));
            if (onlyAsk && !plan.Effects.All(Answering))
                problems.Add("QUESTION_ACTED", "The player only asked or wondered. A question is not an action: remove the effects and just answer.");
            if (kinds.Contains("offer"))
                foreach (var e in plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)))
                    if (e.Type is "give_item" or "take_item" or "transfer_coins" && e.FromId is not null && g.IsPartyMember(e.FromId))
                    {
                        problems.Add("OFFER_NOT_TRANSFER", "The player made an offer; nothing has changed hands yet. Let the other side answer the offer. The transfer happens when the player actually hands it over.");
                        break;
                    }
        }

        if (!dmInitiated && LeftBehind(g, plan, playerText) is { } behind)
            problems.Add("LEFT_BEHIND", $"{behind.Name} answers from where the protagonist has just walked away. The answer comes first, face to face: tell it where they both stand and leave `walk_to` out (they can go with their next words); or, if {behind.Name} goes along, add move_creature for them to the same place.");

        if (!dmInitiated && !combat && ThirdAsking(g, plan) is { } weary)
            problems.Add("THIRD_ASKING", $"{weary.Name} has refused this twice today on failed checks: no third roll. Set resolution to none or auto_success and move the scene on: {weary.Name} names a price, sends the protagonist to somebody or something here that has the answer, or ends the talk and does something else.");
        if (!dmInitiated && !combat && RefusalUndone(g, plan) is { } refuser)
            problems.Add("REFUSAL_UNDONE", $"{refuser.Name} refused today on a failed check and now gives the secret up for the asking. Either they hold to their answer (no reveal_secret; they may show what it costs them), "
                + "or, if the player has brought something new, make it a check with stakes.");

        // A spell the hero really casts is paid for: telling it without the effect would make magic free.
        if (!dmInitiated && !combat && playerText is not null && plan.Resolution is "auto_success" or "check" && (kinds.Count == 0 || anyAttempt)
            && !plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)).Any(e => e.Type is "cast_spell" or "start_encounter")
            && g.CastDeclared(playerText) is { } cast)
            problems.Add("SPELL_NOT_CAST", $"The player casts {cast.Name}: add the effect {{\"type\":\"cast_spell\",\"spell_id\":\"{cast.Id}\"}} to the top-level effects so that it is paid for and seen (target_ids for the willing it is cast on; none when it is aimed at a thing). If it is not cast after all, say why with resolution impossible or none.");

        // ---- turning on someone who is not an enemy needs the player's eyes open ----------------------------
        if (!dmInitiated && !combat && state.Pending.Question is null && plan.Check?.Risk != "high" && !AttackIntent.Confirmed(playerText))
        {
            var victims = plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)).Where(e => e.Type == "start_encounter")
                .SelectMany(e => e.HostileIds).Distinct()
                .Select(id => state.Creatures.GetValueOrDefault(id)).Where(v => v is not null && !v.Dead && v.Attitude != Rules.Attitude.Hostile && !state.Story.DrewBlood.Contains(v.Id)).Select(v => v!.Name).ToList();
            if (victims.Count > 0 && plan.Interpretation.Acts.Any(a => a.Kind == "attempt"))
                problems.Add("ATTACK_UNCONFIRMED", $"The player is starting a fight with {string.Join(", ", victims)}, who is not hostile. That cannot be taken back. Do not start it yet: " +
                    "use resolution \"ask_player\" with no effects — narrate the moment before the blow, and put in `question` one plain sentence saying what this will cost (who turns against the party, what is lost) and asking whether they go through with it. " +
                    "If the attack itself is uncertain you may instead use a check with risk \"high\" whose stakes say the same.");
        }

        // ---- the player may pick a fight the table would never start, once they know what they face --------------
        var chosen = dmInitiated || combat ? new List<Creature>() : ChosenFoes(g, plan, playerText);
        var outmatched = chosen.Where(v => EffectOps.EncounterBudgetProblem(g, new[] { v.Id }, plan.Effects, new EffectScope()) is not null).ToList();
        if (outmatched.Count > 0 && state.Pending.Question is null && plan.Check?.Risk != "high" && !AttackIntent.Confirmed(playerText)
            && !problems.Messages.Any(m => m.Contains("ATTACK_UNCONFIRMED", StringComparison.Ordinal))
            && plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)).Any(e => e.Type == "start_encounter" && e.HostileIds.Any(id => outmatched.Any(o => o.Id == id))))
            problems.Add("OUTMATCHED", $"The player may fight {string.Join(" and ", outmatched.Select(o => o.Name))}, but that is a stronger foe than this party would normally meet and they should know it first. Use resolution \"ask_player\" with no effects: "
                + "narrate the instant before the blow, showing what makes the foe dangerous and any weakness the party has found, and let `question` say in one plain sentence that they may well lose and ask whether they go through with it.");

        // ---- a weapon swung at somebody is a fight, not a feat of skill ---------------------------------------
        if (state.Pending.Question is null && plan.Resolution is "check" or "auto_success"
            && !plan.Effects.Concat(plan.Branches().SelectMany(b => b.Branch.Effects)).Any(e => e.Type is "start_encounter" or "cast_spell")
            && chosen.FirstOrDefault(v => v.Attitude == Rules.Attitude.Hostile || state.Story.DrewBlood.Contains(v.Id)) is { } foe)
            problems.Add("BLOW_AS_CHECK", $"The player strikes at {foe.Name}, who is an enemy already: that is a fight, and the engine rolls its attacks. Use resolution \"auto_success\" with no check, narrate only the first movement (not whether it lands), "
                + $"and add {{\"type\":\"start_encounter\",\"hostile_ids\":[\"{foe.Id}\"]}}. What they are after besides (a thing in a hand, somebody to free) is won or lost in the fight."
                + (outmatched.Contains(foe) && !AttackIntent.Confirmed(playerText) ? $" But {foe.Name} is a stronger foe than this party would normally meet: this time use resolution \"ask_player\" with no effects instead, say in `question` that they may well lose, and ask whether they go through with it." : ""));

        // ---- the check ---------------------------------------------------------------------------------
        if (plan.Check is { } c)
        {
            if (!g.IsPartyMember(c.ActorId))
                problems.Add("CHECK_ACTOR", $"check.actor_id '{c.ActorId}' is not a party member. Party: {string.Join(", ", state.PartyIds)}.");
            else if (state.Creatures[c.ActorId].IsDown)
                problems.Add("CHECK_ACTOR", $"{state.Creatures[c.ActorId].Name} is down and cannot attempt this.");
            if (EffectOps.ParseAbility(c.Ability) is null)
                problems.Add("ABILITY_UNKNOWN", $"check.ability '{c.Ability}' must be one of str, dex, con, int, wis, cha.");
            if (c.Skill.Length > 0 && !rules.Skills.ContainsKey(c.Skill))
                problems.Add("SKILL_UNKNOWN", $"check.skill '{c.Skill}' is not a skill. Use one of: {string.Join(", ", rules.Skills.Keys.OrderBy(k => k, StringComparer.Ordinal))} — or leave it empty for a plain ability check.");
            if (!g.Packs.Policy.DcLadder.Contains(c.Dc))
                problems.Add("DC_OFF_LADDER", $"check.dc {c.Dc} is not on the difficulty ladder ({string.Join(", ", g.Packs.Policy.DcLadder)}).");
            if (Array.IndexOf(PlanVocabulary.AdvantageStates, c.Advantage) < 0)
                problems.Add("ADVANTAGE_UNKNOWN", "check.advantage must be none, advantage or disadvantage.");
            else if (c.Advantage != "none" && c.Basis.Trim().Length < 8)
                problems.Add("ADVANTAGE_NO_BASIS", "Advantage or disadvantage needs a basis: name the scene fact, help or circumstance that grants it.");
            if (Array.IndexOf(PlanVocabulary.Risks, c.Risk) < 0)
                problems.Add("RISK_UNKNOWN", "check.risk must be low or high.");
            if (c.Stakes.Length < 8)
                problems.Add("STAKES_MISSING", "check.stakes is required: say what success gets and what failure risks, before the roll.");
            if ((c.OnSuccess.Narration.Length == 0 && c.OnSuccess.Consequence.Length < 12) || (c.OnFailure.Narration.Length == 0 && c.OnFailure.Consequence.Length < 12))
                problems.Add("BRANCH_MISSING", "Both check.on_success and check.on_failure must say what happens (consequence). The outcomes are fixed before the dice are rolled.");
            // A miss that hands over what the hit was for leaves the dice nothing to decide.
            static IEnumerable<string> Reveals(OutcomeBranch? b) => b is null ? Array.Empty<string>()
                : b.Proposals.Where(p => p.Kind is ProposalKinds.RevealSecret or ProposalKinds.PlantClue).Select(p => p.ClueId ?? p.SecretId ?? "").Where(x => x.Length > 0);
            if (Reveals(c.OnFailure).Intersect(Reveals(c.OnSuccess)).FirstOrDefault() is { } both)
                problems.Add("MISS_GIVES_IT_AWAY", $"check.on_failure reveals {both} just as check.on_success does. A miss may not give what the roll was for, late or dearly either: write another on_failure in which it stays hidden and something else changes.");
            foreach (var (name, b) in plan.Branches())
                if (b.Consequence.Length > 500)
                    problems.Add("CONSEQUENCE_TOO_LONG", $"check.{name}.consequence is too long: one binding sentence, not the telling.");
            foreach (var id in c.RuleIds.ToList())
                if (g.Packs.Knowledge is not null && !suppliedIds.Contains(id)) c.RuleIds.Remove(id);   // not an error: just not citable
        }

        // ---- effects -----------------------------------------------------------------------------------
        HashSet<string> NewIdsOf(IEnumerable<Proposal> proposals, IEnumerable<DmEffect> effects)
        {
            var set = new HashSet<string>();
            foreach (var p in proposals) if (p.Kind == ProposalKinds.IntroduceEntity && p.EntityId is not null) set.Add(p.EntityId);
            foreach (var e in effects) if (e.Type == "spawn_creature" && e.NewId is not null) set.Add(e.NewId);
            return set;
        }
        string actor = plan.Check?.ActorId is { Length: > 0 } a && g.IsPartyMember(a) ? a : state.PlayerId;
        var topNew = NewIdsOf(plan.Proposals, plan.Effects);
        var topScope = new EffectScope { ActorId = actor, Path = "effects" };
        foreach (var v in chosen) topScope.ChosenFoes.Add(v.Id);
        foreach (var id in topNew) topScope.NewIds.Add(id);
        var newBlocks = plan.Effects.Concat(plan.Branches().SelectMany(x => x.Item2.Effects)).Where(e => e.Type == "spawn_creature" && e.NewId is not null && e.StatBlock is not null)
            .GroupBy(e => e.NewId!).ToDictionary(x => x.Key, x => x.First().StatBlock!);
        foreach (var kv in newBlocks) topScope.NewStatBlocks[kv.Key] = kv.Value;
        foreach (var m in EffectOps.Validate(g, plan.Effects, topScope)) problems.Messages.Add(m);
        foreach (var (name, branch) in plan.Branches())
        {
            var scope = new EffectScope { ActorId = actor, Path = $"check.{name}.effects", InBranch = true };
            foreach (var v in chosen) scope.ChosenFoes.Add(v.Id);
            foreach (var id in topNew.Concat(NewIdsOf(branch.Proposals, branch.Effects))) scope.NewIds.Add(id);
            foreach (var kv in newBlocks) scope.NewStatBlocks[kv.Key] = kv.Value;
            foreach (var m in EffectOps.Validate(g, branch.Effects, scope)) problems.Messages.Add(m);
        }
        foreach (var m in problems.Messages)
        {
            int close = m.IndexOf(']');
            if (m.StartsWith('[') && close > 1 && !problems.Codes.Contains(m[1..close])) { problems.Codes.Add(m[1..close]); problems.ProposalsOnly = false; }
        }
        // new: ids used as speakers must be declared in the same path.
        foreach (var (where, lines) in AllSpeech(plan))
            foreach (var line in lines)
                if (line.SpeakerId.StartsWith("new:", StringComparison.Ordinal))
                {
                    var declared = new HashSet<string>(topNew);
                    foreach (var (name, b) in plan.Branches())
                        if (where.Contains(name)) foreach (var id in NewIdsOf(b.Proposals, b.Effects)) declared.Add(id);
                    if (!declared.Contains(line.SpeakerId))
                        problems.Add("SPEAKER_UNKNOWN", $"{where}: speaker '{line.SpeakerId}' is not declared by an introduce_entity proposal or spawn_creature effect on this path.");
                }

        // ---- canon: one composite response per path through the plan ----------------------------------------
        var tired = new List<string>();
        foreach (var (label, response) in Paths(plan))
        {
            var vctx = new ValidationContext
            {
                State = story, SuppliedIds = suppliedIds, EventId = g.NewEventId(), SpeakerNpcId = speakerOnly, BanList = g.Packs.Names.BanList,
                AllowDmOnlyFacts = speakerOnly is null, PlayerText = playerText, PlayerId = state.PlayerId,
                ArrivingIds = Arriving(state, plan, label), OrdinaryWord = ordinaryWord, MayShow = mayShow,
            };
            var result = CanonValidator.Validate(response, vctx);
            // Someone the plan itself walks up to the party may speak on arrival.
            var arriving = plan.Effects.Concat(plan.Branches().Where(b => label.Contains(b.Name)).SelectMany(b => b.Branch.Effects))
                .Where(e => e.Type == "move_creature").SelectMany(e => e.TargetIds.Select(id => (Who: state.Creatures.GetValueOrDefault(id), Where: e.Where ?? "")))
                // Near the party; or from elsewhere to any spot in sight here.
                .Where(x => x.Where.StartsWith("near:", StringComparison.Ordinal) || x.Who is not null && x.Who.LocationId != state.CurrentLocationId && x.Where is not ("" or "leave" or "out_of_sight"))
                .Select(x => x.Who).Where(c => c is { Dead: false, IsDown: false })
                .Select(c => c!.Name).ToList();
            var spawned = plan.Effects.Concat(plan.Branches().Where(b => label.Contains(b.Name)).SelectMany(b => b.Branch.Effects))
                .Where(e => e.Type == "spawn_creature" && !string.IsNullOrEmpty(e.NewId)).Select(e => e.NewId!).ToList();
            foreach (var r in result.Rejections)
            {
                if (r.Code == "SPEAKER_NOT_PRESENT" && arriving.Any(n => r.Message.StartsWith(n + " is not present", StringComparison.Ordinal) || r.Message.StartsWith(n + " is at ", StringComparison.Ordinal))) continue;
                // A speaker brought in by a spawn on this path is registered when the plan is applied.
                if (r.Code == "SPEAKER_UNKNOWN" && spawned.Any(id => r.Message.StartsWith($"Speaker '{id}'", StringComparison.Ordinal))) continue;
                // The ban-list is for names the DM invents; a name already in canon (the player's own character, say) is allowed.
                if (r.Code == "BANNED_TOKEN" && g.State.Creatures.Values.Any(c => r.Message.StartsWith("'", StringComparison.Ordinal)
                        && (" " + c.Name + " ").Contains(" " + r.Message[1..Math.Max(1, r.Message.IndexOf('\'', 1))] + " ", StringComparison.OrdinalIgnoreCase)))
                    continue;
                // The proper-noun finder flags any capitalised word. One that the DM's own material uses as an ordinary
                // lower-case word ("Debts", "Miss", "Ella") is not an invented name.
                if (r.Code == "NAME_UNKNOWN" && ordinaryWord is not null && QuotedPhrase(r.Message) is { Length: > 0 } phrase
                    && phrase.Split(new[] { ' ', '-', '\u2019', '\'' }, StringSplitOptions.RemoveEmptyEntries).All(w => w.Length <= 2 || ordinaryWord(w.ToLowerInvariant())))
                    continue;
                // A single capitalised word that only ever opens a sentence or a spoken line ("Entry, day one.") is not a name.
                if (r.Code == "NAME_UNKNOWN" && QuotedPhrase(r.Message) is { Length: > 0 } single && !single.Contains(' ')
                    && !AllProse(plan).Any(t => Regex.IsMatch(t.Text, @"[\p{L}\p{N},;]\s+" + Regex.Escape(single) + @"(?![\p{L}])")))
                    continue;
                // A tired phrase alone is not worth the player's wait; it goes along when the answer is sent back anyway.
                if (r.Code == "BANNED_TOKEN" && r.Message.EndsWith("(phrase).", StringComparison.Ordinal)) { if (!tired.Contains(r.Message)) tired.Add(r.Message); continue; }
                string msg = $"{label}{(r.Proposal is int i ? $" proposal #{i} ({(i < response.Proposals.Count ? response.Proposals[i].Kind : "?")})" : "")}: {r.Message} {r.Hint}";
                bool proposalOnly = r.Proposal is not null && r.Code is not ("KNOWLEDGE_BOUNDARY" or "NAME_NOT_MINTED");
                if (!problems.Messages.Any(m => m.EndsWith(r.Message + " " + r.Hint, StringComparison.Ordinal)))
                    problems.Add(r.Code, msg.Trim(), proposalOnly);
            }
        }
        if (!problems.Ok && !problems.ProposalsOnly) foreach (string phrase in tired) problems.Add("BANNED_TOKEN", phrase + " Rewrite the passage without it.", false);
        return problems;
    }

    private static string? QuotedPhrase(string message)
    {
        if (!message.StartsWith('\'')) return null;
        int end = message.IndexOf("' is not", StringComparison.Ordinal);
        return end > 1 ? message[1..end] : null;
    }

    private static readonly Regex LowerWord = new(@"(?<![\p{L}])\p{Ll}[\p{L}]+", RegexOptions.Compiled);

    /// <summary>The words a text uses in lower case (so: ordinary words, not names).</summary>
    public static HashSet<string> LowerCaseWords(IEnumerable<string> texts)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in texts)
            foreach (Match m in LowerWord.Matches(t))
            {
                if (!set.Add(m.Value)) continue;
                // Stems too ("~danc" from "dance"), so an inflected form such as "Dancing" is recognised.
                for (int n = 4; n < m.Value.Length; n++) set.Add("~" + m.Value[..n]);
            }
        return set;
    }

    /// <summary>True when <paramref name="word"/> (lower case) or its stem is in a set built by <see cref="LowerCaseWords"/>.</summary>
    public static bool IsOrdinary(HashSet<string> words, string word)
    {
        if (words.Contains(word) || Exclamations.Contains(word)) return true;
        // Inflections: "dancing" ~ "dance", "debts" ~ "debt", "correction" ~ "correct".
        for (int cut = 1; cut <= 4 && word.Length - cut >= 4; cut++)
        {
            string stem = word[..^cut];
            if (words.Contains(stem) || words.Contains("~" + stem)) return true;
        }
        return false;
    }

    /// <summary>Capitalised by habit, never a character: oaths, forms of address, and the game's own vocabulary.</summary>
    private static readonly HashSet<string> Exclamations = new(StringComparer.Ordinal)
    {
        "god", "gods", "lord", "lady", "sir", "madam", "miss", "mister", "master", "mistress", "dios", "señor", "señora", "don", "doña",
        "dumpling", "duckling", "pudding", "child", "cousin", "darling", "dear", "love", "sweetheart", "lad", "lass", "cariño", "cielo", "niña", "niño", "hija", "hijo", "guapa", "guapo",
        "easy", "medium", "hard", "strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma",
        "fuerza", "destreza", "constitución", "inteligencia", "sabiduría", "carisma", "fácil", "media", "difícil",
    };

    /// <summary>
    /// A count stated in the plan's prose that appears nowhere in what the DM was shown: the model has done the
    /// adventure's arithmetic itself (or made a figure up). One problem at most; the message lists nothing hidden.
    /// </summary>
    public static void FigureProblems(TurnPlan plan, IReadOnlySet<int> record, PlanProblems problems, string ledger = "")
    {
        foreach (var (where, text) in AllProse(plan))
            if (Figures.FirstOffRecord(text, record) is { } f)
            {
                problems.Add("FIGURE_NOT_ON_RECORD", $"{where} states the figure \"{f.Text}\", which is nowhere on record. Counts come only from the figures you were given: " +
                    "repeat one of those exactly, or say it without a number (\"most of them\", \"too few\"). Do not add, subtract or estimate." + (ledger.Length > 0 ? "\n" + ledger.Trim() : ""));
                return;
            }
    }

    private static IEnumerable<(string Where, string Text)> AllProse(TurnPlan plan)
    {
        yield return ("narration", plan.Narration);
        foreach (var l in plan.Speech) yield return ("speech", l.Text ?? "");
        if (plan.Check is { } c) yield return ("check.stakes", c.Stakes);
        if (plan.Question.Length > 0) yield return ("question", plan.Question);
        foreach (var (name, b) in plan.Branches())
        {
            yield return ($"check.{name}.narration", b.Narration);
            if (b.Consequence.Length > 0) yield return ($"check.{name}.consequence", b.Consequence);
            foreach (var l in b.Speech) yield return ($"check.{name}.speech", l.Text ?? "");
        }
    }

    private static IEnumerable<(string Where, List<SpokenLine> Lines)> AllSpeech(TurnPlan plan)
    {
        yield return ("speech", plan.Speech);
        foreach (var (name, b) in plan.Branches()) yield return ($"check.{name}.speech", b.Speech);
    }

    /// <summary>The top level alone when there is no check; otherwise the top level joined with each branch.</summary>
    public static IEnumerable<(string Label, DmResponse Response)> Paths(TurnPlan plan)
    {
        if (plan.Check is null)
        {
            yield return ("", Compose(plan, null));
            yield break;
        }
        foreach (var (name, b) in plan.Branches()) yield return ($"check.{name}:", Compose(plan, b));
    }

    /// <summary>Ids of the people whom the plan (its top level and the branch the label names) walks up to the party.</summary>
    internal static List<string> Arriving(CampaignState state, TurnPlan plan, string label) =>
        plan.Effects.Concat(plan.Branches().Where(b => label.Contains(b.Name)).SelectMany(b => b.Branch.Effects))
            .Where(e => e.Type == "move_creature" && (e.Where ?? "").StartsWith("near:", StringComparison.Ordinal)).SelectMany(e => e.TargetIds)
            .Where(id => state.Creatures.TryGetValue(id, out var c) && c.LocationId == state.CurrentLocationId && !c.IsDown).Distinct().ToList();

    /// <summary>What the story layer sees for one path: narration, lines and proposals of the top level plus the branch taken.</summary>
    public static DmResponse Compose(TurnPlan plan, OutcomeBranch? branch)
    {
        var r = new DmResponse { Narration = plan.LeadIn.Length > 0 ? plan.LeadIn + "\n" + plan.Narration : plan.Narration, CitedIds = plan.CitedIds.ToList() };
        if (plan.Check is { } c && c.Stakes.Length > 0) r.Narration += "\n" + c.Stakes;
        r.Lines.AddRange(plan.Speech);
        r.Proposals.AddRange(plan.Proposals);
        if (branch is not null)
        {
            // The consequence is binding text fixed before the roll; a quote may rest on it as well as on the telling.
            if (branch.Consequence.Length > 0) r.Narration += "\n" + branch.Consequence;
            if (branch.Narration.Length > 0) r.Narration += "\n" + branch.Narration;
            r.Lines.AddRange(branch.Speech);
            r.Proposals.AddRange(branch.Proposals);
        }
        return r;
    }
}
