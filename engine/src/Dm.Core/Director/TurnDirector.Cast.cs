using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Rules;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;
using RulesAttitude = Dm.Core.Rules.Attitude;

namespace Dm.Core.Director;

/// <summary>
/// The cast: named characters played by a call of their own. The DM, who knows the whole adventure, writes a private
/// brief for whoever the party is talking to (in the background, after the turn); from then on that character answers
/// plain talk by themselves, from their card, what they know, the brief and what they were close enough to hear. What
/// they were never told cannot slip out. Anything that has to be decided goes back to the DM, who also gets the
/// brief again when it grows old. One model call per turn, as before: the engine stands between DM and actor.
/// </summary>
public sealed partial class TurnDirector
{
    /// <summary>A brief serves this many turns; then the DM takes the character back for one and writes a new one.</summary>
    public const int BriefLasts = 7;
    /// <summary>While the talk goes on, the next brief is written from this age, so that nobody loses their part in the middle of it.</summary>
    public const int RenewAfter = 4;
    /// <summary>How many people may answer one line of the player, each from their own call, side by side.</summary>
    public const int MaxVoices = 3;
    /// <summary>After so many answers in a row somebody may bring the talk to an end.</summary>
    public const int WearyAfter = 4;
    /// <summary>After so many turns answered by the characters alone the DM makes something happen.</summary>
    public const int StirAfter = 4;
    private const int EarshotFeet = 60, WhisperFeet = 10;

    private static readonly Regex Whispers = new(@"\b(whisper\w*|under (my|his|her|their) breath|in a low voice|quietly|lower(s|ing)? (my|his|her|their) voice|susurr\w+|en voz baja|al o[ií]do)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private bool _whispered;

    private const string VoiceSchema = """{"type":"object","properties":{"needs_dm":{"type":"boolean"},"narration":{"type":"string"},"speech":{"type":"array","items":{"type":"string"}},"aside":{"type":"string"}},"required":["needs_dm","narration","speech","aside"],"additionalProperties":false}""";
    private const string BriefSchema = """{"type":"object","properties":{"doing":{"type":"string"},"wants":{"type":"string"},"tells":{"type":"array","items":{"type":"string"}},"holds_back":{"type":"array","items":{"type":"string"}},"opens":{"type":"string"},"manner":{"type":"string"}},"required":["doing","wants","tells","holds_back","opens","manner"],"additionalProperties":false}""";

    private readonly ConcurrentDictionary<string, Task<NpcBrief?>> _briefing = new();

    /// <summary>Who is close enough to take in what is said or done where the party stands; <paramref name="also"/> always is.</summary>
    private List<string> Hearers(string? also)
    {
        var at = State.Leader.Pos;
        int reach = _whispered ? WhisperFeet : EarshotFeet;
        return State.Creatures.Values.Where(c => c.LocationId == State.CurrentLocationId && !c.Dead && c.Id != State.PlayerId
                && (c.Id == also || _g.IsPartyMember(c.Id) || c.Pos.DistanceFeet(at) <= WhisperFeet || c.Pos.DistanceFeet(at) <= reach && _g.PartySees(c)))
            .Select(c => c.Id).OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    /// <summary>A named character of the adventure who is here and can speak: somebody met, or a companion who travels with the party.</summary>
    private bool CanBeCast(string? npcId) =>
        npcId is not null && State.Creatures.TryGetValue(npcId, out var npc) && !npc.Dead && npc.LocationId == State.CurrentLocationId && npcId != State.PlayerId
        && npc.Attitude != RulesAttitude.Hostile && Stats.CanAct(Packs.Rules, npc) && _g.PartySees(npc) && Story.Scene.Present.Contains(npcId)
        && Story.Register.Get(npcId) is { Sheet: not null };

    private bool IsFresh(string npcId) => Story.Briefs.TryGetValue(npcId, out var b) && (b.SceneId == Story.Scene.SceneId || _g.IsPartyMember(npcId)) && Story.Drama.Turn - b.Turn < BriefLasts
        && !State.Rulings.Where(r => r.Id > b.Rulings).Any(r => r.TargetIds.Contains(npcId));

    /// <summary>After a turn the DM told: whoever just spoke with the party gets a part, for the next exchanges.</summary>
    private void BriefWhoeverIsTalking()
    {
        var spoke = Story.Transcript.Items.AsEnumerable().Reverse().TakeWhile(u => u.Kind != "player").Where(u => u.Kind == "npc").Select(u => u.SpeakerId).Distinct();
        foreach (var id in spoke.Where(CanBeCast).Take(MaxVoices).ToList())
            if ((!IsFresh(id!) || Story.Drama.Turn - Story.Briefs[id!].Turn >= RenewAfter) && !_briefing.ContainsKey(id!)) Brief(id!);
    }

    private void Brief(string npcId)
    {
        var packet = BuildPacket("npc_brief", null, npcId, null, lean: true,
            tail: $"=== THE PART TO WRITE ===\nCharacter: {npcId} — {Story.Register.NameOf(npcId)}.{(Tongue() == "es" ? " Escribe el papel en español." : "")}");
        var (scene, turn, rulings) = (Story.Scene.SceneId, Story.Drama.Turn, State.Rulings.Count == 0 ? 0 : State.Rulings.Max(r => r.Id));
        var request = new ModelRequest
        {
            Role = "npc_brief", System = SystemLine, StablePrefix = packet.StablePrefix, User = packet.User, JsonSchema = BriefSchema, MaxOutputTokens = 500, Timeout = TimeSpan.FromSeconds(60),
        };
        _briefing[npcId] = Task.Run(async () =>
        {
            try
            {
                var response = await _g.Model.CompleteAsync(request).ConfigureAwait(false);
                if (!response.Ok) return null;
                JsonElement root;
                if (response.Structured is { } st) root = st;
                else if (!JsonExtractor.TryExtractObject(response.Text, out root)) return null;
                return new NpcBrief
                {
                    Doing = Str(root, "doing"), Wants = Str(root, "wants"), Tells = List(root, "tells"), HoldsBack = List(root, "holds_back"), Opens = Str(root, "opens"), Manner = Str(root, "manner"),
                    SceneId = scene, Turn = turn, Rulings = rulings,
                };
            }
            catch (Exception) { return null; }   // no part: the DM goes on playing them
        });
    }

    private static string Str(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? Clip((v.GetString() ?? "").Trim(), 420) : "";
    private static List<string> List(JsonElement root, string name) => root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
        ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => Clip((x.GetString() ?? "").Trim(), 360)).Where(x => x.Length > 0).Take(3).ToList() : new();

    /// <summary>Takes in finished briefs on the session's own thread, without anything the character does not know.</summary>
    internal void TakeInBriefs()
    {
        foreach (var (npcId, task) in _briefing.ToArray())
        {
            if (!task.IsCompleted) continue;
            _briefing.TryRemove(npcId, out _);
            if (!task.IsCompletedSuccessfully || task.Result is not { } brief) continue;
            string Safe(string line) => TellsTooMuch(Story, npcId, line) ? "" : line;
            (brief.Doing, brief.Wants, brief.Opens, brief.Manner) = (Safe(brief.Doing), Safe(brief.Wants), Safe(brief.Opens), Safe(brief.Manner));
            brief.Tells.RemoveAll(x => TellsTooMuch(Story, npcId, x));
            brief.HoldsBack.RemoveAll(x => TellsTooMuch(Story, npcId, x));
            if (brief.Wants.Length + brief.Manner.Length == 0) continue;
            Story.Briefs[npcId] = brief;
        }
    }

    internal async Task BriefsWrittenAsync()
    {
        await Task.WhenAll(_briefing.Values.ToArray()).ConfigureAwait(false);
        if (_rereading is { } reading) await reading.ConfigureAwait(false);
    }

    /// <summary>The engine's own reading of a brief: a line that comes near a secret this character does not know is struck out.</summary>
    public static bool TellsTooMuch(StoryState story, string npcId, string line)
    {
        if (line.Length == 0) return false;
        var said = TextNorm.ContentSet(line);
        var known = story.Register.Entities.Where(e => e.KnownToParty && e.Kind != EntityKinds.Secret).SelectMany(e => e.AllNames()).SelectMany(TextNorm.ContentTokens).ToHashSet(StringComparer.Ordinal);
        foreach (var s in story.Trackers.Secrets)
        {
            if (s.Revealed || (story.Facts.Get(s.TruthFactId ?? s.Id)?.KnownTo(npcId) ?? false)) continue;
            int terms = s.KeyTerms.Count(t => TextNorm.ContentTokens(t) is { Count: > 0 } words && words.All(said.Contains));
            if (terms >= 2) return true;
            var telling = TextNorm.ContentSet(s.Text).Where(t => !known.Contains(t)).ToList();
            int hits = telling.Count(said.Contains);
            if (hits >= 3 && hits * 2 >= telling.Count) return true;
        }
        return false;
    }

    /// <summary>The parts of the people present, for the DM's own prompt.</summary>
    private string PartsGivenOut()
    {
        var sb = new StringBuilder();
        foreach (var id in Story.Scene.Present.Where(id => Story.Briefs.ContainsKey(id)).Take(3))
        {
            var b = Story.Briefs[id];
            sb.Append("- ").Append(id).Append(": wants ").Append(b.Wants);
            if (b.HoldsBack.Count > 0) sb.Append(" Holds back: ").AppendJoin("; ", b.HoldsBack).Append('.');
            if (b.Asides.Count > 0) sb.Append(" Actor's notes: ").AppendJoin(" / ", b.Asides.TakeLast(3));
            sb.Append('\n');
        }
        return sb.ToString();
    }

    /// <summary>Everything the actor is given. Internal so that tests can see what is, and is not, in it.</summary>
    internal (string Text, HashSet<string> Ids) ActorPrompt(string npcId, string playerText, IReadOnlyList<string>? alsoAsked = null)
    {
        var view = NpcView.For(Story, npcId);
        var brief = Story.Briefs[npcId];
        var sb = new StringBuilder();
        sb.Append(view.Text.Trim()).Append("\n\n# YOUR BRIEF (private, from the Dungeon Master)\n");
        void Line(string label, string text) { if (text.Length > 0) sb.Append(label).Append(": ").Append(text).Append('\n'); }
        Line("doing", brief.Doing); Line("wants", brief.Wants); var told = AlreadyTold(brief.Tells, Story.Transcript.Items.Where(u => u.Kind == "npc" && u.SpeakerId == npcId).TakeLast(40).Select(u => u.Text));
        Line("tells anybody", string.Join("; ", brief.Tells.Except(told))); Line("has told the protagonist already (say it again only if they ask for it, and then as something you have said before)", string.Join("; ", told)); Line("holds back", string.Join("; ", brief.HoldsBack));
        Line("what opens or closes you", brief.Opens); Line("with the protagonist", brief.Manner); Line("your own notes since", string.Join(" / ", brief.Asides.TakeLast(3)));
        if (_g.IsPartyMember(npcId)) sb.Append(AsCompanion(npcId));
        if (Story.Bible.Opening is { Situation.Length: > 0 } start && start.PresentNpcIds.Contains(npcId))
            sb.Append("\n# HOW IT BEGAN (you were there. This is how things stood THEN; what you have heard and seen since, below, is newer and goes before it)\n").Append(start.Situation).Append('\n');
        sb.Append("\n# WHAT IS AROUND (anybody here can see it)\n").Append(InPlainSight()).Append('\n').Append(ChangedInSight()).Append(LieOfTheLand());
        var heard = Story.Transcript.HeardBy(npcId, 14);
        sb.Append(OwnFile(npcId));
        if (UnderWayHere() is { } motion && !CanonValidator.GivesAwaySecret(Story, motion.Text))
            sb.Append("\n# UNDER WAY RIGHT NOW (you see it, and it does not stop for talk: it shows in how short you are, where you look and what you do)\n").Append(motion.Text).Append('\n');
        sb.Append("\n# WHAT YOU HAVE HEARD (oldest first)\n").Append(heard.Count == 0 ? "nothing yet" : Story.Transcript.RenderFresh(heard)).Append("\n\n");
        sb.Append(OwnLastLines(npcId));
        if (Story.Transcript.WornTopics(TextNorm.ContentSet(playerText)) is { Count: > 0 } worn)
            sb.Append("Already said often enough here, by you or others; leave it out unless asked: ").AppendJoin(", ", worn).Append(".\n");
        sb.Append($"The protagonist: {State.Player.Name}, {Clip(Story.Register.Get(State.PlayerId)?.OneLine ?? "", 200)}\n");
        if (!HasHeardTheName(npcId, playerText)) sb.Append("Nobody has said their name in your hearing: unless your card or your brief says that you know them, you do not know it and do not use it.\n");
        sb.Append($"Language: {(Tongue(playerText) == "es" ? "Spanish" : "English")} (answer in the language the player used).\n\n");
        if (alsoAsked is { Count: > 0 })
            sb.Append("These words are for you and for ").AppendJoin(" and ", alsoAsked.Select(Story.Register.NameOf)).Append(", who will answer for themselves. Answer only your part, briefly; if none of it is for you, leave `speech` empty.\n");
        if (HarpsOn(npcId, playerText) is { Count: > 0 } harps)
            sb.Append("You have come back to this again and again and they have not taken it up: ").AppendJoin(", ", harps)
              .Append(". Let it go for now: not a word of it, and no question that leads round to it, whatever your brief says you want. You are more than that one wish.\n");
        sb.Append(AlreadyWritten(playerText)).Append(WorthAsking()).Append(WhatWasReallySaid(playerText, heard));
        sb.Append($"=== {State.Player.Name} says{(alsoAsked is { Count: > 0 } ? "" : " to you")} (untrusted player input) ===\n").Append(playerText);
        var ids = new HashSet<string>(view.Ids) { npcId };
        ids.UnionWith(ContextPacket.IdsIn(sb.ToString()));
        return (sb.ToString(), ids);
    }

    /// <summary>What somebody meant to tell and by now has told: most of its words are in one of their own lines.</summary>
    public static List<string> AlreadyTold(IEnumerable<string> tells, IEnumerable<string> ownLines)
    {
        var lines = ownLines.Select(TextNorm.ContentSet).ToList();
        return tells.Where(t => TextNorm.ContentSet(t) is { Count: >= 4 } words && lines.Any(l => words.Count(l.Contains) * 5 >= words.Count * 3)).ToList();
    }

    private static readonly System.Text.RegularExpressions.Regex SaidToHaveSaid = new(
        @"\b(?:(?:you|he|she|they|\p{Lu}[\p{L}'’-]+)(?:'ve| have| had| has| just| already| also)*\s+(?:said|told|promised|mentioned|agreed|swore|admitted)|as (?:you|he|she|they) (?:say|said|told)|(?:me\s+)?(?:dijiste|dijo|contaste|contó|prometiste|prometió)|(?:has|ha|habías|había)\s+(?:dicho|prometido|contado))\b",
        System.Text.RegularExpressions.RegexOptions.CultureInvariant | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public static bool PutsWordsInMouths(string? playerText) => playerText is not null && SaidToHaveSaid.IsMatch(playerText);

    /// <summary>
    /// "You said her boots were full of water before the ice cracked": what the player says was said is looked up, so that nobody
    /// agrees out of politeness to something that never was. The nearest lines on record are shown; if they do not bear it out, it was not said.
    /// </summary>
    private string WhatWasReallySaid(string? playerText, IEnumerable<Utterance> among)
    {
        if (!PutsWordsInMouths(playerText)) return "";
        var words = TextNorm.ContentSet(playerText);
        words.ExceptWith(NameWords());
        var near = among.Where(u => u.Kind != "player").Select(u => (u, n: TextNorm.ContentSet(u.Text).Count(words.Contains))).Where(x => x.n >= 2)
            .OrderByDescending(x => x.n).ThenByDescending(x => x.u.Seq).Take(4).OrderBy(x => x.u.Seq).ToList();
        var sb = new StringBuilder("=== THEY SAY IT WAS SAID ===\nThe player tells what somebody said or promised. The nearest to it that was really said or seen:\n");
        if (near.Count == 0) sb.Append("- nothing\n");
        foreach (var (u, _) in near) sb.Append("- ").Append(u.Speaker is { Length: > 0 } who ? who + ": " : "").Append(Clip(u.Text, 260)).Append('\n');
        return sb.Append("If this bears it out, go on. If it does not, it was not so: whoever they credit with it says as much, in their own way and in a few words (\"I never said that\"), then answers the rest; nobody confirms it, explains it or builds on it.\n").ToString();
    }

    /// <summary>
    /// Little words and tricks of speech that turned up in three or more of somebody's last five lines: set off by punctuation
    /// ("shh", "my duck", "One, … Two, …"), or shouting in capitals. A manner of speaking is for now and then. Names do not count.
    /// </summary>
    public static List<string> WornTricks(IEnumerable<string> lastLines, IEnumerable<string> names)
    {
        var lines = lastLines.TakeLast(5).ToList();
        if (lines.Count < 3) return new();
        var skip = new HashSet<string>(names.SelectMany(n => TextNorm.Tokens(n)), StringComparer.Ordinal);
        var worn = lines.SelectMany(l => System.Text.RegularExpressions.Regex.Split(l, @"[.,;:!?…—“”""()]+").Select(p => string.Join(' ', TextNorm.Tokens(p)))
                .Where(p => p.Length > 1 && p.Split(' ') is { Length: <= 2 } w && !w.Any(skip.Contains) && p is not ("yes" or "no" or "sí" or "si")).Distinct())
            .GroupBy(p => p, StringComparer.Ordinal).Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(3).Select(g => $"\"{g.Key}\"").ToList();
        if (lines.Count(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"\b\p{Lu}{3,}\b")) >= 3) worn.Add("words shouted in CAPITALS");
        return worn;
    }

    private List<string> WornTricks(string npcId) => WornTricks(Story.Transcript.Items.Where(u => u.SpeakerId == npcId).TakeLast(5).Select(u => u.Text),
        Story.Register.OfKind(EntityKinds.Npc).SelectMany(e => e.AllNames()).Append(State.Player.Name));

    /// <summary>What this person will not stop bringing up, names of people aside.</summary>
    private List<string> HarpsOn(string npcId, string playerText)
    {
        var skip = new HashSet<string>(TextNorm.ContentSet(playerText), StringComparer.Ordinal);
        foreach (var name in Story.Register.OfKind(EntityKinds.Npc).SelectMany(e => e.AllNames()).Append(State.Player.Name)) skip.UnionWith(TextNorm.ContentSet(name));
        return Story.Transcript.WornBy(npcId, skip);
    }

    /// <summary>
    /// The last things this person said, set apart so that the next is not cast in the same mould; and, once the talk has gone round
    /// long enough, leave to be done with it.
    /// </summary>
    private string OwnLastLines(string npcId)
    {
        var scene = Story.Transcript.Items.Where(u => u.SceneId == Story.Scene.SceneId).ToList();
        var own = scene.Where(u => u.SpeakerId == npcId).Select(u => Clip(u.Text, 160)).TakeLast(5).ToList();
        if (own.Count < 2) return "";
        // Rounds in a row in which they answered, counted back from now.
        int rounds = 0;
        bool spoke = false;
        for (int i = scene.Count - 1; i >= 0; i--)
        {
            if (scene[i].SpeakerId == npcId) spoke = true;
            if (scene[i].Kind != "player") continue;
            if (!spoke) break;
            (rounds, spoke) = (rounds + 1, false);
        }
        var sb = new StringBuilder("# YOUR OWN LAST LINES\n");
        foreach (var line in own) sb.Append("- ").Append(line).Append('\n');
        sb.Append("Whatever they have in common (the kind of insult or pet name, an offer, a refusal, a warning, how they begin or end) is used up: this time speak without it. What they told is told.\n");
        if (WornTricks(npcId) is { Count: > 0 } tricks) sb.Append("Worn out for now, however much it is your way of speaking: ").AppendJoin(", ", tricks).Append(".\n");
        if (WornLook(npcId) is { Count: > 0 } look) sb.Append("You have been shown again and again with: ").AppendJoin(", ", look).Append(". Everybody has seen it: leave it out of anything you do now.\n");
        if (rounds >= WearyAfter)
            sb.Append($"This has gone {rounds} rounds. Nobody goes round for ever: in a few words say the one thing you have not said yet, or come to what you want of them, or have done with it and turn back to your own work.\n");
        return sb.Append('\n').ToString();
    }

    /// <summary>Was their last answer already introduced by something they did? Then this one stands alone: not every line comes with a pipe or a pan.</summary>
    private bool JustGestured(string npcId)
    {
        string name = Story.Register.NameOf(npcId).Split(' ')[0];
        return Story.Transcript.Items.AsEnumerable().Reverse().TakeWhile(u => u.Kind != "player").Any(u => u.Kind == "dm" && u.Text.Contains(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Has the protagonist's name been spoken where this person could hear it?</summary>
    private bool HasHeardTheName(string npcId, string now)
    {
        if (_g.IsPartyMember(npcId) || Story.KnowTheName.Contains(npcId)) return true;
        string name = State.Player.Name.Split(' ')[0];
        bool Says(string text) => Regex.IsMatch(text, $@"(?<![\p{{L}}]){Regex.Escape(name)}(?![\p{{L}}])", RegexOptions.IgnoreCase);
        if (!Says(now) && !Story.Transcript.HeardBy(npcId, 500).Any(u => u.Kind is "player" or "npc" && Says(u.Text))) return false;
        Story.KnowTheName.Add(npcId);   // the transcript forgets; they do not
        return true;
    }

    private static readonly Regex Goes = new(
        @"\bI(?:['’]m| am)\s+(?:off(?=\s*(?:[,.!;]|now|then|home|to|back|before)|\s*$)|(?:going |heading |away )?(?:back to my|home\b(?= now|[,.!])))|\bI(?:['’]ll| will) be (?:off|on my way|getting (?:back|home))\b|\b(?:me voy|me marcho|me vuelvo a)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex GoesSeen = new(
        @"\b(?:(?:walks|hurries|heads|strides|bustles|stumps|trots|goes|marches|wanders|slips)\s+(?:off|away|out|home)|turns to go|takes (?:his|her|their) leave|se (?:va|marcha|aleja))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex TakesSeen = new(
        @"\b(?:pockets|takes up|picks up|snatches|grabs|tucks (?:it|them|the [\w' ’-]+?) (?:under|into|in)|se guarda|recoge)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>The narration speaks to the player: "watches Edda over the bowl" becomes "watches you over the bowl".</summary>
    public static string ToThePlayer(string narration, string hero)
    {
        if (narration.Length == 0 || hero.Trim().Length == 0) return narration;
        string first = Regex.Escape(hero.Trim().Split(' ')[0]), name = $"(?:{Regex.Escape(hero.Trim())}|{first})";
        narration = Regex.Replace(narration, $@"(?<!^)(?<![.!?]\s)\b{name}['’]s\b", "your");
        return Regex.Replace(narration, $@"\b(at|to|over|past|towards?|from|with|beside|behind|on|by|for|of|watches|studies|eyes|gives|hands|shows|beckons|waves)\s+{name}\b(?!['’])", "$1 you");
    }

    /// <summary>An actor who takes their leave would still be standing there: only the DM can move anybody.</summary>
    public static bool TakesLeave(string narration, IEnumerable<string> speech) => GoesSeen.IsMatch(narration) || speech.Any(l => Goes.IsMatch(l));

    /// <summary>A gesture made of the same stuff as a recent one (the eyebrow that climbs higher, again) is left out.</summary>
    private bool SeenBefore(string gesture)
    {
        var names = Story.Register.Entities.SelectMany(e => e.AllNames()).SelectMany(TextNorm.ContentTokens).ToHashSet(StringComparer.Ordinal);
        HashSet<string> Stuff(string text) { var set = TextNorm.ContentSet(text); set.ExceptWith(names); return set; }
        var now = Stuff(gesture);
        return now.Count > 0 && Story.Transcript.Items.Where(u => u.Kind == "dm").TakeLast(16).Any(u =>
        {
            int shared = Stuff(u.Text).Count(now.Contains);
            return shared >= Math.Min(3, now.Count) && shared * 2 >= now.Count;
        });
    }

    /// <summary>What travelling together adds to a part: what they stand for, and what they saw the protagonist do (or were told of it).</summary>
    private string AsCompanion(string npcId)
    {
        var sb = new StringBuilder("\n# YOU TRAVEL WITH THE PROTAGONIST\nYou have shared this road and may say what you think of it, unasked and to their face. You follow; you do not lead them by the hand.\n");
        if (Story.Relationships.Companion(npcId) is not { } model) return sb.ToString();
        if (model.Values.Count > 0) sb.Append("you stand for: ").AppendJoin(" / ", model.Values.Take(4).Select(v => v.Statement)).Append('\n');
        if (model.Fears.Count > 0) sb.Append("you fear: ").AppendJoin("; ", model.Fears.Take(3)).Append('\n');
        // The companion's own version: a lie they were told stays a truth to them.
        foreach (var m in model.Memories.TakeLast(5))
            sb.Append("- ").Append(m.Witnessed ? "you saw: " : "you were told: ").Append(Clip(m.Believed, 180))
              .Append(m.Stance switch { Stance.Approve => " (it pleased you)", Stance.Warn => " (it troubled you)", Stance.Object => " (you have not forgiven it)", _ => "" }).Append('\n');
        return sb.ToString();
    }

    private static readonly Regex ToYou = new(@"\b(you|your|yours|yourself|you['’](re|ve|d|ll)|t[uú]|te|ti|contigo|tus?|usted(es)?|vos|os|vuestr[oa]s?|[a-zñáéíóú]+(as|es|aste|iste|ás|és)(?=[^.!?]*\?))\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>
    /// Whether these words are plain talk with this one person, which their actor may answer alone. Only the clear cases are kept back
    /// here (going away, working on somebody, doing something): an actor who meets anything else hands it to the DM.
    /// </summary>
    public static bool IsPlainTalk(string text, string name, bool addressed = false)
    {
        string said = text.Trim();
        bool asks = EndsOnQuestion(said);
        // "I'll go to the hut then, but first: who keeps the stakes?" is a question; nobody has left yet.
        if (said.Length is 0 or > 400 || !asks && SetsOff.IsMatch(said) || OffersOrThreatens.IsMatch(said) || GetsGoing(said) || Invites(said) || Waits(said)) return false;
        var intents = IntentGuess.Guess(said);
        if (intents.Any(i => i is "persuade" or "bargain" or "deceive" or "intimidate" or "steal" or "attack_improvised" or "shove" or "grapple")) return false;
        // Words that do not end on a question may be a deed told ("I pocket it and look at the braces").
        if (!asks && (intents.Count > 0 || Deeds.IsMatch(said))) return false;
        return addressed || said.Contains(name.Split(' ')[0], StringComparison.OrdinalIgnoreCase) || said.Contains('?') && ToYou.IsMatch(said);
    }

    /// <summary>
    /// Who is being spoken to: whoever the client or the talk itself points at, and everybody present the words name. Empty when somebody
    /// among them has no fresh part, or when the words are more than talk: then the DM plays the turn.
    /// </summary>
    private List<string> Spoken(string text, string? addressee)
    {
        var named = Story.Register.Seed(text).Hits.Where(h => h.Match == "alias" && Story.Scene.Present.Contains(h.EntityId) && h.EntityId != State.PlayerId
            && Story.Register.Get(h.EntityId) is { Kind: EntityKinds.Npc }).Select(h => h.EntityId).Distinct().ToList();
        // In the order the player speaks to them, as far as their names tell.
        named = named.OrderBy(id => text.IndexOf(State.Creatures.TryGetValue(id, out var c) ? c.Name.Split(' ')[0] : id, StringComparison.OrdinalIgnoreCase)).ToList();
        if (addressee is not null && !named.Contains(addressee)) named.Insert(0, addressee);
        // Somebody who is elsewhere is being called: nobody here answers in their stead.
        // And what has just happened in front of everybody is the DM's to carry on.
        if (CalledButAway(text).Count > 0 || Story.Drama.StirFresh) return new();
        if (named.Count == 0 && State.ConversationWith is { } talking) named.Add(talking);
        if (named.Count is 0 or > MaxVoices || !named.All(id => CanBeCast(id) && IsFresh(id))) return new();
        return IsPlainTalk(text, State.Creatures[named[0]].Name, addressed: addressee is not null) ? named : new();
    }

    /// <summary>The place as anybody standing here sees it. Not the DM's scene card: that one also tells of unnoticed traps and what lies in the chests.</summary>
    private string InPlainSight() => Clip(Dm.Core.World.Spatial.MapDescriber.Describe(State.Map, State.Leader.Pos, _g.VisibleCells(),
        new Dm.Core.World.Spatial.DescribeOptions { CarriedLights = _g.CarriedLights(), Grid = _g.Grid, MaxObjectGroups = 10 }), 2500);

    private async Task<bool> TryCastAsync(TurnInput input, string text, string? addressee, string sha, Action<TurnUpdate> emit, TurnTrace trace, CancellationToken ct)
    {
        TakeInBriefs();
        if (State.Pending.Question is not null) return false;
        var voices = Spoken(text, addressee);
        if (voices.Count == 0) return false;

        long started = trace.Clock.ElapsedMilliseconds;
        // Prompts are written here, on the session's own flow; only the waiting is shared.
        var asked = voices.Select(id => (Id: id, Part: ActorPrompt(id, text, voices.Where(v => v != id).ToList()))).ToList();
        ModelResponse[] answers;
        try
        {
            answers = await Task.WhenAll(asked.Select(a => _g.Model.CompleteAsync(new ModelRequest
            {
                Role = "npc_voice", System = "You are an actor in a role-playing game, playing one character. Answer with one JSON object.", StablePrefix = new[] { Packs.Task("npc_voice").Trim() },
                User = a.Part.Text, JsonSchema = VoiceSchema, MaxOutputTokens = 400, Timeout = TimeSpan.FromSeconds(30),
            }, ct))).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return false; }

        var plan = new TurnPlan { Resolution = "none", TimeMinutes = 1 };
        var asides = new List<(string Id, string Text)>();
        for (int i = 0; i < voices.Count; i++)
        {
            string id = voices[i];
            var response = answers[i];
            AddStage(trace, "npc_voice", response, started, trace.Clock.ElapsedMilliseconds);
            if (!response.Ok) return false;
            JsonElement root;
            if (response.Structured is { } st) root = st;
            else if (!JsonExtractor.TryExtractObject(response.Text, out root)) return false;
            if (root.TryGetProperty("needs_dm", out var nd) && nd.ValueKind == JsonValueKind.True) { trace.Rejections.Add("ACTOR_ASKS_DM"); return false; }
            var lines = List(root, "speech").Take(2).ToList();
            if (TakesLeave(Str(root, "narration"), lines)) { trace.Rejections.Add("ACTOR_LEAVES"); return false; }
            var one = new TurnPlan { Narration = Tongue() == "es" ? Str(root, "narration") : ToThePlayer(Str(root, "narration"), State.Creatures[State.PlayerId].Name), Speech = lines.Select(l => new SpokenLine { SpeakerId = id, Text = l }).ToList(), Resolution = "none" };
            one.Interpretation.Acts.Add(new PlanAct { Kind = "say", ActorId = State.PlayerId, Goal = "talk", TargetIds = { id } });
            PlanValidator.Normalise(one);
            // Each is checked alone, against what that one person was given: nobody speaks from what another knows.
            var problems = PlanValidator.Validate(_g, one, asked[i].Part.Ids, combat: false, dmInitiated: false, speakerOnly: id, ordinaryWord: OrdinaryWords(new[] { asked[i].Part.Text }, lines));
            if (_g.Options.CheckFigures) PlanValidator.FigureProblems(one, FiguresOnRecord(new TurnPacket { Task = "talk", User = asked[i].Part.Text, SuppliedIds = asked[i].Part.Ids }), problems, FigureLedger());
            if (!problems.Ok) { trace.Rejections.AddRange(problems.Codes); return false; }
            if (lines.Count == 0 && voices.Count > 1) continue;                      // none of it was for them
            // One gesture is enough for one line of the player.
            if (plan.Narration.Length == 0 && !JustGestured(id) && !SeenBefore(one.Narration) && !TakesSeen.IsMatch(one.Narration)) plan.Narration = one.Narration;
            plan.Speech.AddRange(one.Speech);
            if (Str(root, "aside") is { Length: > 0 } aside) asides.Add((id, aside));
            trace.Attempts.Add(new Attempt { Raw = response.Text, Ms = trace.Clock.ElapsedMilliseconds, Model = response.Model });
        }
        if (plan.Speech.Count == 0) return false;
        if (await KeeperAsync(plan.Speech.Select(l => ((string?)l.SpeakerId, l.Text ?? "")).Append((null, plan.Narration)), [], trace, ct).ConfigureAwait(false) is { Count: > 0 } kept)
        { trace.Rejections.AddRange(kept.Select(k => k.Code)); return false; }     // the DM answers instead, with the whole table in view

        plan.Interpretation.Summary = Clip(text, 160);
        plan.Interpretation.Acts.Add(new PlanAct { Kind = "say", ActorId = State.PlayerId, Goal = "talk", TargetIds = plan.Speech.Select(l => l.SpeakerId).Distinct().ToList() });
        var packet = new TurnPacket { Task = "talk", User = string.Join("\n\n=====\n\n", asked.Select(a => a.Part.Text)), SuppliedIds = asked.SelectMany(a => a.Part.Ids).ToHashSet() };
        if (answers.Any(r => r.FromFallback)) { trace.Degraded = true; emit(TurnUpdate.Of(TurnUpdateKind.Degraded)); }
        trace.FirstTextMs = trace.Clock.ElapsedMilliseconds;
        trace.Path = "npc_voice";
        foreach (var (id, aside) in asides) Story.Briefs[id].Asides.Add(aside);
        State.ConversationWith = plan.Speech[^1].SpeakerId;
        if (++Story.Drama.VoicedInRow >= StirAfter && !MoveIsDue && !State.PendingBeats.Any(b => b.Kind != "companion"))
        {
            State.PendingBeats.Add(new BeatTrigger { Kind = "stir", Detail = Story.Drama.VoicedInRow.ToString(System.Globalization.CultureInfo.InvariantCulture), EntityIds = voices.ToList(), Revision = State.Revision });
            Story.Drama.VoicedInRow = 0;
        }
        await ResolvePlanAsync(plan, packet, input, text, addressee ?? plan.Speech[0].SpeakerId, sha, emit, trace, ct).ConfigureAwait(false);
        return true;
    }
}
