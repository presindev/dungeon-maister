using System.Text.RegularExpressions;
using Dm.Core.Story.Text;

namespace Dm.Core.Story.Context;

public sealed class Utterance
{
    public string Id { get; set; } = "";
    /// <summary>player | dm | npc | system</summary>
    public string Kind { get; set; } = "dm";
    /// <summary>Entity id of the speaker: a pc, an npc, or null for the DM voice.</summary>
    public string? SpeakerId { get; set; }
    public string Speaker { get; set; } = "";
    public string Text { get; set; } = "";
    public long Seq { get; set; }
    public string SceneId { get; set; } = "";
    public long WorldMinutes { get; set; }
    /// <summary>Characters close enough to hear or see it. Null in older saves: only those who took part are assumed.</summary>
    public List<string>? Heard { get; set; }
    public string? LocationId { get; set; }
}

/// <summary>Ring of the most recent exchanges, verbatim. Older text lives in the event log and in summaries.</summary>
public sealed partial class Transcript
{
    /// <summary>
    /// What one character has heard, oldest first: everything told where they could hear it. An exchange recorded without its hearers
    /// counts only if they spoke in it.
    /// </summary>
    public List<Utterance> HeardBy(string npcId, int max)
    {
        var heard = new List<Utterance>();
        var exchange = new List<Utterance>();
        void Close()
        {
            bool took = exchange.Any(u => u.SpeakerId == npcId);
            heard.AddRange(exchange.Where(u => u.Heard?.Contains(npcId) ?? took));
            exchange.Clear();
        }
        foreach (var u in Items)
        {
            if (u.Kind == "player") Close();
            exchange.Add(u);
        }
        Close();
        return heard.TakeLast(max).ToList();
    }

    public int Capacity { get; set; } = 200;
    public List<Utterance> Items { get; set; } = new();
    public long NextId { get; set; } = 1;

    public Utterance Add(string kind, string? speakerId, string speaker, string text, long seq, string sceneId, long worldMinutes)
    {
        var u = new Utterance { Id = $"utt:{NextId++:00000}", Kind = kind, SpeakerId = speakerId, Speaker = speaker, Text = text, Seq = seq, SceneId = sceneId, WorldMinutes = worldMinutes };
        Items.Add(u);
        if (Items.Count > Capacity) Items.RemoveRange(0, Items.Count - Capacity);
        return u;
    }

    public Utterance? Get(string id) => Items.FirstOrDefault(u => u.Id == id);

    /// <summary>
    /// Things the telling keeps coming back to: words in at least <paramref name="times"/> of the DM's last
    /// <paramref name="window"/> passages of this scene, the most worn first, as last written.
    /// <paramref name="needed"/>: stems the scene cannot do without (its places, its people, what the player just named).
    /// </summary>
    public List<string> WornThings(string? sceneId, IReadOnlySet<string> needed, int window = 8, int times = 3, int max = 5)
    {
        var last = Items.Where(u => u.Kind == "dm" && (sceneId is null || u.SceneId == sceneId)).TakeLast(window).ToList();
        var seen = new Dictionary<string, (int Count, string Word, int At)>(StringComparer.Ordinal);
        for (int i = 0; i < last.Count; i++)
            foreach (var g in TextNorm.Tokens(last[i].Text).Where(w => w.Length >= 4 && !TextNorm.IsStopword(w) && !Plain.Contains(w)).GroupBy(TextNorm.Stem))
                if (!needed.Contains(g.Key)) seen[g.Key] = (seen.TryGetValue(g.Key, out var s) ? s.Count + 1 : 1, g.Last(), i);
        return seen.Values.Where(s => s.Count >= times).OrderByDescending(s => s.Count).ThenByDescending(s => s.At).ThenBy(s => s.Word, StringComparer.Ordinal).Take(max).Select(s => s.Word).ToList();
    }

    /// <summary>
    /// Onlookers and props the telling lives off all day ("window", "customers"), across scenes: words in at least
    /// <paramref name="times"/> of the DM's last <paramref name="window"/> passages at one place.
    /// </summary>
    public List<string> StockThings(string? locationId, IReadOnlySet<string> needed, int window = 30, int times = 5, int max = 4)
    {
        var last = Items.Where(u => u.Kind == "dm" && u.LocationId == locationId).TakeLast(window);
        var seen = new Dictionary<string, (int Count, string Word)>(StringComparer.Ordinal);
        foreach (var u in last)
            foreach (var g in TextNorm.Tokens(u.Text).Where(w => w.Length >= 5 && !TextNorm.IsStopword(w) && !Plain.Contains(w)).GroupBy(TextNorm.Stem))
                if (!needed.Contains(g.Key)) seen[g.Key] = ((seen.TryGetValue(g.Key, out var s) ? s.Count : 0) + 1, g.Last());
        return seen.Values.Where(s => s.Count >= times).OrderByDescending(s => s.Count).ThenBy(s => s.Word, StringComparer.Ordinal).Take(max).Select(s => s.Word).ToList();
    }

    /// <summary>
    /// What people keep bringing up: words spoken by somebody in at least <paramref name="times"/> of the last <paramref name="window"/>
    /// answers to the player ("the surveyor", "the tent"), the most worn first. <paramref name="asked"/>: stems the player has just named.
    /// </summary>
    public List<string> WornTopics(IReadOnlySet<string> asked, int window = 8, int times = 4, int max = 3)
    {
        var answers = new List<Dictionary<string, string>>();
        foreach (var u in Items)
            if (u.Kind == "player") answers.Add(new(StringComparer.Ordinal));
            else if (u.Kind == "npc" && answers.Count > 0)
                foreach (var w in TextNorm.Tokens(u.Text).Where(w => w.Length >= 4 && !TextNorm.IsStopword(w) && !Plain.Contains(w))) answers[^1][TextNorm.Stem(w)] = w;
        return answers.TakeLast(window).SelectMany(a => a).Where(w => !asked.Contains(w.Key)).GroupBy(w => w.Key).Where(g => g.Count() >= times)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(max).Select(g => g.Last().Value).ToList();
    }

    /// <summary>What one person keeps coming back to: words in at least <paramref name="times"/> of their last <paramref name="window"/> answers that the player has not just named.</summary>
    public List<string> WornBy(string speakerId, IReadOnlySet<string> asked, int window = 10, int times = 3, int max = 4)
    {
        var answers = new List<Dictionary<string, string>>();
        bool fresh = true;
        foreach (var u in Items)
            if (u.Kind == "player") fresh = true;
            else if (u.Kind == "npc" && u.SpeakerId == speakerId)
            {
                if (fresh) answers.Add(new(StringComparer.Ordinal));
                fresh = false;
                foreach (var w in TextNorm.Tokens(u.Text).Where(w => w.Length >= 4 && !TextNorm.IsStopword(w) && !Plain.Contains(w))) answers[^1][TextNorm.Stem(w)] = w;
            }
        return answers.TakeLast(window).SelectMany(a => a).Where(w => !asked.Contains(w.Key)).GroupBy(w => w.Key).Where(g => g.Count() >= times)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(max).Select(g => g.Last().Value).ToList();
    }

    /// <summary>Words any telling is made of: repeating them is no habit.</summary>
    private static readonly HashSet<string> Plain = new(StringComparer.Ordinal)
    {
        "with", "from", "your", "them", "they", "their", "into", "over", "back", "down", "only", "more", "than", "then", "through", "again", "along", "under", "between", "other", "each", "every",
        "against", "still", "without", "like", "once", "upon", "very", "nothing", "anything", "something", "somebody", "nobody", "across", "away", "toward", "towards", "himself", "herself", "themselves",
        "stand", "stands", "look", "looks", "turn", "turns", "take", "takes", "come", "comes", "goes", "going", "keep", "keeps", "give", "gives", "hold", "holds", "leave", "leaves", "make", "makes",
        "hand", "hands", "face", "eyes", "head", "word", "words", "voice", "side", "time", "long", "enough", "little", "first", "another", "until", "together", "among", "half", "both", "answer", "answers",
        "question", "says", "said", "speaks", "walks", "loud", "last", "next", "same", "around", "near", "before", "after", "where", "while", "stays", "puts", "sets", "lets", "whole", "close",
        "para", "como", "pero", "sobre", "entre", "hasta", "desde", "hacia", "cuando", "donde", "mientras", "antes", "despues", "mano", "manos", "cara", "ojos", "cabeza", "palabra", "palabras",
        "tiempo", "lado", "nada", "nadie", "alguien", "deja", "mira", "vuelve", "queda", "tiene", "hace", "pone", "sigue", "misma", "mismo", "cada", "sino", "aunque", "respuesta",
    };

    /// <summary>The newest utterances that fit the token budget, oldest first. Always returns at least the newest one.</summary>
    public List<Utterance> Recent(int maxCount, int tokenBudget, string? sceneId = null)
    {
        var picked = new List<Utterance>();
        int tokens = 0;
        for (int i = Items.Count - 1; i >= 0 && picked.Count < maxCount; i--)
        {
            var u = Items[i];
            if (sceneId is not null && u.SceneId != sceneId) continue;
            int cost = TextNorm.EstimateTokens(u.Text) + 6;
            if (picked.Count > 0 && tokens + cost > tokenBudget) break;
            tokens += cost;
            picked.Add(u);
        }
        picked.Reverse();
        return picked;
    }

    /// <summary>
    /// The way of starting a line that somebody has worn out: the first three words of at least two of their last few
    /// lines ("Let it be…"). Null when they vary. A few lines without it and it is theirs to use again.
    /// </summary>
    public string? WornOpener(string? speakerId, int window = 4)
    {
        if (speakerId is null) return null;
        var openers = new List<string>();
        for (int i = Items.Count - 1; i >= 0 && openers.Count < window; i--)
            if (Items[i].SpeakerId == speakerId && Items[i].Kind == "npc" && Opener(Items[i].Text) is { } o) openers.Add(o);
        return openers.GroupBy(Bare).Where(g => g.Count() >= 2).Select(g => g.First()).FirstOrDefault();
    }

    private static string? Opener(string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length < 4 ? null : string.Join(' ', words.Take(3));
    }

    private static string Bare(string text) => new(TextNorm.Fold(text).Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray());

    /// <summary>
    /// The exchanges as the DM reads them. A model writes the next line like the last ones it was shown, so a worn-out opener is
    /// left out of the lines that carry it ("… One: you may wait."), and for longer than it is off limits; the record itself keeps every word.
    /// </summary>
    public string RenderFresh(IEnumerable<Utterance> items) => Render(items.Select(u => new Utterance { Id = u.Id, Kind = u.Kind, Speaker = u.Speaker, Text = Fresh(u) }));

    public string Fresh(Utterance u)
    {
        string text = FreshOpener(u);
        if (u.Kind != "npc") return text;
        foreach (var tag in WornTags(u.SpeakerId, 16))
            text = tag[0] == '(' ? Regex.Replace(text, @"\s*\([^()]{1,40}\)", m => Bare(m.Value).Trim() == Bare(tag).Trim() ? "" : m.Value)
                : Regex.Replace(text, @",\s+" + Regex.Escape(tag) + @"(?=[,.!?…;:])", "", RegexOptions.IgnoreCase);
        return text.Trim();
    }

    [GeneratedRegex(@"\([^()]{1,40}\)")] private static partial Regex Aside();
    [GeneratedRegex(@",\s+(?<w>\p{L}{4,})(?=[,.!?…;:])")] private static partial Regex Address();

    /// <summary>
    /// Pet names and asides that somebody hangs on line after line ("noodle", "(Shh, lamb.)"): those in at least three of
    /// their last <paramref name="window"/> lines. Charming once; on every line it is all one hears.
    /// </summary>
    public List<string> WornTags(string? speakerId, int window = 8)
    {
        if (speakerId is null) return new();
        var lines = Items.Where(u => u.Kind == "npc" && u.SpeakerId == speakerId).TakeLast(window).ToList();
        return lines.SelectMany(u => Aside().Matches(u.Text).Select(m => m.Value).Concat(Address().Matches(Aside().Replace(u.Text, "")).Select(m => m.Groups["w"].Value))
                .Where(t => t[0] == '(' || !TextNorm.IsStopword(TextNorm.Fold(t)) && !Plain.Contains(TextNorm.Fold(t))).DistinctBy(t => Bare(t).Trim()))
            .GroupBy(t => (t[0] == '(', Bare(t).Trim())).Where(g => g.Count() >= 3).OrderByDescending(g => g.Count()).Select(g => g.Last()).Take(3).ToList();
    }

    /// <summary>Whether they have taken to counting off their points ("One, … Two, …") line after line.</summary>
    public bool CountsOff(string? speakerId, int window = 8) => speakerId is not null
        && Items.Where(u => u.Kind == "npc" && u.SpeakerId == speakerId).TakeLast(window).Count(u => Counting().IsMatch(u.Text)) >= 3;

    [GeneratedRegex(@"\b(one|uno|primero)[,:.].*\b(two|dos|segundo)[,:.]", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Counting();

    /// <summary>
    /// Where a piece of news has already been told or said: the first passage that carries most of one of its sentences.
    /// Null when nobody has heard it yet.
    /// </summary>
    public Utterance? AlreadyTold(string news)
    {
        var parts = news.Split(['.', '!', '?', ';'], StringSplitOptions.RemoveEmptyEntries).Select(TextNorm.ContentSet).Where(p => p.Count >= 4).ToList();
        return parts.Count == 0 ? null : Items.Where(u => u.Kind is "dm" or "npc").FirstOrDefault(u =>
        {
            var said = TextNorm.ContentSet(u.Text);
            return parts.Any(p => p.Count(said.Contains) >= Math.Max(3, (int)Math.Ceiling(p.Count * 0.6)));
        });
    }

    private string FreshOpener(Utterance u)
    {
        if (u.Kind != "npc" || WornOpener(u.SpeakerId, 12) is not { } worn || Opener(u.Text) is not { } mine || Bare(mine) != Bare(worn)) return u.Text;
        int stop = u.Text.IndexOfAny(['.', '!', '?']);
        bool shortSentence = stop > 0 && stop < u.Text.Length - 1 && u.Text[..stop].Count(c => c == ' ') < 6;
        string rest = shortSentence ? u.Text[(stop + 1)..] : string.Join(' ', u.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(3));
        return "… " + rest.Trim();
    }

    public static string Render(IEnumerable<Utterance> items) =>
        string.Join('\n', items.Select(u => $"[{u.Id}] {(u.Speaker.Length > 0 ? u.Speaker : u.Kind)}: {u.Text}"));
}

public enum SummaryLevel { Scene, Session, Adventure }

public sealed class Summary
{
    public string Id { get; set; } = "";
    public SummaryLevel Level { get; set; }
    public string? SceneId { get; set; }
    /// <summary>Source event range. A summary is derived from events, never from another summary, and is replaceable.</summary>
    public long FromSeq { get; set; }
    public long ToSeq { get; set; }
    public string Text { get; set; } = "";
    public List<string> OpenPoints { get; set; } = new();
    public List<string> EntityIds { get; set; } = new();
    /// <summary>True when the text contains only what the party knows; DM-only summaries never reach player-facing tasks.</summary>
    public bool PartyVisible { get; set; } = true;
    public long CreatedSeq { get; set; }
}

/// <summary>Where and when a scene was set, kept after the scene is over.</summary>
public sealed class SceneStamp
{
    public string SceneId { get; set; } = "";
    public string LocationId { get; set; } = "";
    public long WorldMinutes { get; set; }
}

/// <summary>Hierarchical summaries: navigation aids only. Loading a campaign works with every summary missing.</summary>
public sealed class SummaryStore
{
    public List<Summary> Items { get; set; } = new();
    /// <summary>Every scene of the campaign, oldest first.</summary>
    public List<SceneStamp> Scenes { get; set; } = new();
    public int NextId { get; set; } = 1;

    /// <summary>Stores a summary; one with the same level, range and visibility replaces the old text.</summary>
    public Summary Put(SummaryLevel level, long fromSeq, long toSeq, string text, string? sceneId = null, bool partyVisible = true,
        IEnumerable<string>? openPoints = null, IEnumerable<string>? entityIds = null, long createdSeq = 0)
    {
        if (toSeq < fromSeq) throw new ArgumentException("A summary's event range must not be inverted.");
        var s = Items.FirstOrDefault(x => x.Level == level && x.FromSeq == fromSeq && x.ToSeq == toSeq && x.PartyVisible == partyVisible);
        if (s is null)
        {
            s = new Summary { Id = $"sum:{NextId++:0000}", Level = level, FromSeq = fromSeq, ToSeq = toSeq, PartyVisible = partyVisible };
            Items.Add(s);
        }
        s.SceneId = sceneId;
        s.Text = text;
        s.OpenPoints = openPoints?.ToList() ?? new List<string>();
        s.EntityIds = entityIds?.ToList() ?? new List<string>();
        s.CreatedSeq = createdSeq;
        return s;
    }

    public Summary? Latest(SummaryLevel level, bool partyOnly = false) =>
        Items.Where(s => s.Level == level && (!partyOnly || s.PartyVisible)).OrderByDescending(s => s.ToSeq).FirstOrDefault();

    /// <summary>The newest scene summaries, oldest first, excluding the given scene.</summary>
    public List<Summary> PreviousScenes(int count, string? excludeSceneId = null, bool partyOnly = false) =>
        Items.Where(s => s.Level == SummaryLevel.Scene && s.SceneId != excludeSceneId && (!partyOnly || s.PartyVisible))
            .OrderByDescending(s => s.ToSeq).Take(count).Reverse().ToList();

    public Summary? ForScene(string sceneId, bool partyOnly = false) =>
        Items.Where(s => s.Level == SummaryLevel.Scene && s.SceneId == sceneId && (!partyOnly || s.PartyVisible)).OrderByDescending(s => s.ToSeq).FirstOrDefault();

    /// <summary>Event ranges not covered by any scene summary up to <paramref name="headSeq"/>: what the summariser still owes.</summary>
    public List<(long From, long To)> Gaps(long headSeq)
    {
        var gaps = new List<(long, long)>();
        long cursor = 1;
        foreach (var s in Items.Where(s => s.Level == SummaryLevel.Scene).OrderBy(s => s.FromSeq))
        {
            if (s.FromSeq > cursor) gaps.Add((cursor, s.FromSeq - 1));
            cursor = Math.Max(cursor, s.ToSeq + 1);
        }
        if (cursor <= headSeq) gaps.Add((cursor, headSeq));
        return gaps;
    }

    public void DropAll() => Items.Clear();
}
