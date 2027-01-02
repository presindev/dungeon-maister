using System.Text;
using System.Text.Json;
using Dm.Core.Llm;
using Dm.Core.Story;
using Dm.Core.Story.Context;
using Dm.Core.Story.Text;
using Dm.Core.Story.Memory;

namespace Dm.Core.Director;

/// <summary>
/// One file per character: what each has come to know in play. A model writes it from the lines that character was
/// close enough to hear, the engine decides who heard what, and the file is what the DM is shown and what the
/// character's own voice speaks from. It is recall, never canon: facts, promises and secrets stay where they are.
/// </summary>
public sealed partial class TurnDirector
{
    public const int FileLines = 40, FileShownToDm = 6, FileShownToOwner = 16, FiledAtOnce = 60;
    private static readonly string[] Hows = ["heard", "saw", "was_promised", "promised", "told", "agreed", "refused", "ruled", "owes", "note"];
    private const string FilingSchema = """{"type":"object","properties":{"files":{"type":"array","items":{"type":"object","properties":{"who":{"type":"string"},"learned":{"type":"array","items":{"type":"object","properties":{"how":{"type":"string"},"text":{"type":"string"}},"required":["how","text"],"additionalProperties":false}}},"required":["who","learned"],"additionalProperties":false}},"established":{"type":"array","items":{"type":"object","properties":{"about":{"type":"string"},"text":{"type":"string"}},"required":["about","text"],"additionalProperties":false}},"announced":{"type":"array","items":{"type":"object","properties":{"who":{"type":"string"},"what":{"type":"string"},"when":{"type":"string"}},"required":["who","what","when"],"additionalProperties":false}},"came":{"type":"array","items":{"type":"string"}}},"required":["files","established","announced","came"],"additionalProperties":false}""";

    public sealed record Filing(long UpTo, int Turn, string SceneId, Dictionary<string, HashSet<string>> Heard, List<(string Who, string How, string Text)> Lines)
    {
        public List<(string About, string Text)> Established { get; } = new();
        public List<(string Who, string What, string When)> Announced { get; } = new();
        public List<string> Came { get; } = new();
        public string LocationId { get; init; } = "";
    }

    /// <summary>Whose file is kept: the adventure's named people and whoever travels with the party.</summary>
    private bool HasFile(string id) => id != State.PlayerId && (Story.Bible.Npc(id) is not null || _g.IsPartyMember(id));

    /// <summary>The call that files what was told after <paramref name="after"/>; null when there is nothing to file.</summary>
    internal Task<Filing>? FilingFor(long after)
    {
        var lines = Story.Transcript.Items.Where(u => u.Seq > after && u.Kind != "system" && u.Heard is not null).TakeLast(FiledAtOnce).ToList();
        if (lines.Count < 2) return null;
        // Who heard what is the engine's record; the model only puts into words what they took away.
        var heard = new Dictionary<string, HashSet<string>>();
        foreach (var u in lines)
            foreach (string id in u.Heard!.Append(u.SpeakerId ?? "").Where(HasFile))
                (heard.TryGetValue(id, out var set) ? set : heard[id] = new HashSet<string>()).Add(u.Id);
        var sb = new StringBuilder("# Characters (id: name)\n");
        foreach (string id in heard.Keys.OrderBy(x => x, StringComparer.Ordinal)) sb.Append(id).Append(": ").Append(Story.Register.NameOf(id)).Append('\n');
        sb.Append($"The protagonist is {State.Player.Name}; no file is kept for them.\n\n# Their files so far\n");
        foreach (string id in heard.Keys.OrderBy(x => x, StringComparer.Ordinal))
            sb.Append(id).Append(": ").Append(Story.Files.TryGetValue(id, out var old) && old.Count > 0 ? string.Join(" / ", old.TakeLast(10).Select(l => l.Text)) : "nothing yet").Append('\n');
        if (Story.AsTold.Count > 0) sb.Append("\n# Settled so far about things and nameless people\n").AppendJoin('\n', Story.AsTold.TakeLast(30).Select(a => $"- {a.About}: {a.Text}")).Append('\n');
        if (Story.Announced.Any(a => !a.Done)) sb.Append("\n# Announced and not yet come\n").AppendJoin('\n', Story.Announced.Where(a => !a.Done).Select(a => $"{a.Id}: {a.Who}: {a.What} ({a.When})")).Append('\n');
        sb.Append("\n# The telling\n");
        foreach (var u in lines)
            sb.Append('[').Append(u.Id).Append("] ").Append(u.Speaker.Length > 0 ? u.Speaker : u.Kind).Append(": ").Append(Clip(u.Text, 700))
              .Append("  (heard by: ").Append(string.Join(", ", u.Heard!.Append(u.SpeakerId ?? "").Where(HasFile).Distinct().OrderBy(x => x, StringComparer.Ordinal)) is { Length: > 0 } who ? who : "nobody with a file").Append(")\n");
        sb.Append(_g.Lang == "es" ? "\nEscribe cada `text` en español." : "\nWrite every `text` in English.");
        var filing = new Filing(lines[^1].Seq, Story.Drama.Turn, Story.Scene.SceneId, heard, new()) { LocationId = State.CurrentLocationId };
        string user = sb.ToString();
        return Task.Run(async () =>
        {
            try
            {
                var response = await _g.Model.CompleteAsync(new ModelRequest
                {
                    Role = "casefile", System = "You keep the character files of a role-playing game. Answer with one JSON object.",
                    StablePrefix = new[] { Packs.Task("casefile") }, User = user, JsonSchema = FilingSchema, MaxOutputTokens = 1200, Timeout = TimeSpan.FromSeconds(90),
                }).ConfigureAwait(false);
                if (!response.Ok) return filing with { UpTo = -1 };
                if (response.Structured is not { } root && !JsonExtractor.TryExtractObject(response.Text, out root)) return filing with { UpTo = -1 };
                if (root.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Array)
                    foreach (var f in files.EnumerateArray())
                    {
                        if (f.ValueKind != JsonValueKind.Object || !f.TryGetProperty("who", out var w) || !f.TryGetProperty("learned", out var l) || l.ValueKind != JsonValueKind.Array) continue;
                        foreach (var e in l.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Take(4))
                            filing.Lines.Add((w.GetString() ?? "", e.TryGetProperty("how", out var h) ? h.GetString() ?? "" : "", e.TryGetProperty("text", out var t) ? t.GetString() ?? "" : ""));
                    }
                if (root.TryGetProperty("established", out var est) && est.ValueKind == JsonValueKind.Array)
                    foreach (var e in est.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Take(8))
                        filing.Established.Add((e.TryGetProperty("about", out var a) ? a.GetString() ?? "" : "", e.TryGetProperty("text", out var t) ? t.GetString() ?? "" : ""));
                if (root.TryGetProperty("announced", out var ann) && ann.ValueKind == JsonValueKind.Array)
                    foreach (var e in ann.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Take(4))
                    {
                        string G(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
                        filing.Announced.Add((G("who"), G("what"), G("when")));
                    }
                if (root.TryGetProperty("came", out var came) && came.ValueKind == JsonValueKind.Array)
                    filing.Came.AddRange(came.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!));
                return filing;
            }
            catch (Exception) { return filing with { UpTo = -1 }; }
        });
    }

    /// <summary>Puts a finished filing into the files. A failed one leaves the mark where it was, so the same lines are filed next time.</summary>
    internal void TakeInFiling(Filing filing)
    {
        if (filing.UpTo < 0) return;
        foreach (var (who, how, raw) in filing.Lines)
        {
            string id = filing.Heard.ContainsKey(who) ? who : filing.Heard.Keys.FirstOrDefault(k => string.Equals(Story.Register.NameOf(k), who.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "";
            string text = raw.Trim();
            if (id.Length == 0 || text.Length is < 8 or > 320) continue;       // nobody who heard any of it, or not a sentence
            if (CanonValidator.GivesAwaySecret(Story, text)) continue;          // a file never holds what was not yet said at the table
            WriteToFile(id, Hows.Contains(how) ? how : "heard", text, filing.Turn, filing.SceneId);
        }
        foreach (var (rawAbout, rawText) in filing.Established)
        {
            string about = rawAbout.Trim().TrimEnd('.', ':'), text = rawText.Trim();
            if (about.Length is < 3 or > 60 || text.Length is < 6 or > 240 || CanonValidator.GivesAwaySecret(Story, about + " " + text)) continue;
            var words = TextNorm.ContentSet(about + " " + text);
            if (Story.AsTold.Any(x => TextNorm.ContentSet(x.About + " " + x.Text) is { Count: > 0 } old && old.Intersect(words).Count() >= 0.8 * Math.Min(old.Count, words.Count))) continue;
            Story.AsTold.Add(new AsTold { About = about, Text = text, Turn = filing.Turn, LocationId = filing.LocationId });
            if (Story.AsTold.Count > AsToldLines) Story.AsTold.RemoveRange(0, Story.AsTold.Count - AsToldLines);
        }
        foreach (string id in filing.Came) if (Story.Announced.FirstOrDefault(a => a.Id == id) is { } over) over.Done = true;
        foreach (var (who, what, when) in filing.Announced)
        {
            if (what.Length is < 8 or > 200 || when.Length is < 2 or > 120 || CanonValidator.GivesAwaySecret(Story, what)) continue;
            var words = TextNorm.ContentSet(what);
            if (Story.Announced.Any(a => !a.Done && TextNorm.ContentSet(a.What) is { Count: > 0 } old && old.Intersect(words).Count() >= 0.7 * Math.Min(old.Count, words.Count))) continue;
            Story.Announced.Add(new Announced { Id = $"ann:{Story.Announced.Count + 1}", Who = Clip(who, 60), What = what, When = when, Turn = filing.Turn });
        }
        Story.FiledUpTo = Math.Max(Story.FiledUpTo, filing.UpTo);
    }

    /// <summary>For the DM: what was announced and has neither come nor been called off. After a while it is pressed.</summary>
    internal string AnnouncedAndWaiting()
    {
        var open = Story.Announced.Where(a => !a.Done && Story.Drama.Turn - a.Turn <= 40).TakeLast(6).ToList();
        if (open.Count == 0) return "";
        bool overdue = open.Any(a => Story.Drama.Turn - a.Turn >= 10);
        return "# Announced and not yet come (each of these arrives when its time or condition is there, or somebody calls it off aloud, or the telling shows what overtook it. None simply lapses"
            + (overdue ? "; the ones marked OVERDUE were announced long ago: bring one of them to its moment in this answer if its time or condition can be said to have come" : "") + ")\n"
            + string.Join('\n', open.Select(a => $"- {a.Who}: {a.What} ({a.When}; announced turn {a.Turn}{(Story.Drama.Turn - a.Turn >= 10 ? ", OVERDUE" : "")})")) + "\n";
    }

    public const int AsToldLines = 120, AsToldShown = 12, OwedFor = 10;

    /// <summary>For the DM: what was settled about the things now in play: those the player's words or the latest lines name, then those of this place.</summary>
    internal string AsToldHere(string? playerText)
    {
        if (Story.AsTold.Count == 0) return "";
        var now = TextNorm.ContentSet((playerText ?? "") + " " + string.Join(" ", Story.Transcript.Items.TakeLast(6).Select(u => u.Text)));
        var picked = Story.AsTold.Select((a, i) => (a, i, Hit: 2 * TextNorm.ContentSet(a.About).Count(now.Contains) + (TextNorm.ContentSet(a.Text).Count(now.Contains) >= 3 ? 1 : 0)))
            .Where(x => x.Hit > 0 || x.a.LocationId == State.CurrentLocationId)
            .OrderByDescending(x => x.Hit).ThenByDescending(x => x.i).Take(AsToldShown).OrderBy(x => x.i).ToList();
        // What was left going on in another place does not stop being so when the party walks away from it.
        var elsewhere = Story.AsTold.Where(a => a.LocationId.Length > 0 && a.LocationId != State.CurrentLocationId && Story.Drama.Turn - a.Turn <= 15 && !picked.Any(x => x.a == a)).TakeLast(4).ToList();
        string left = elsewhere.Count == 0 ? "" : "# Left as it was in other places (nobody has put it right since: people who were there or hear of it speak and act accordingly)\n"
            + string.Join('\n', elsewhere.Select(a => $"- {Story.Register.NameOf(a.LocationId)}: {a.About}: {a.Text} (turn {a.Turn})")) + "\n";
        if (picked.Count == 0) return left;
        return "# As it was told (settled in the telling, turns ago; it is still so unless play has changed it, and the answer never says otherwise: what a thing is made of, which way a place lies, what a nameless person concluded or was doing)\n"
            + string.Join('\n', picked.Select(x => $"- {x.a.About}: {x.a.Text} (turn {x.a.Turn})")) + "\n" + (left.Length > 0 ? "\n" + left : "");
    }

    /// <summary>Adds one line to a character's file unless it says what a line there already says.</summary>
    internal bool WriteToFile(string id, string how, string text, int turn, string sceneId)
    {
        var file = Story.Files.TryGetValue(id, out var have) ? have : Story.Files[id] = new List<Learned>();
        var words = TextNorm.ContentSet(text);
        if (file.Any(l => TextNorm.ContentSet(l.Text) is { Count: > 0 } old && old.Intersect(words).Count() >= 0.8 * Math.Min(old.Count, words.Count))) return false;
        file.Add(new Learned { How = how, Text = text, Turn = turn, SceneId = sceneId });
        if (file.Count > FileLines) file.RemoveRange(0, file.Count - FileLines);
        return true;
    }

    private static string FileLine(Learned l) => $"- ({l.How.Replace('_', ' ')}, turn {l.Turn}) {l.Text}";

    /// <summary>For the DM: the files of the people who are here.</summary>
    internal string FilesOfThoseHere()
    {
        var sb = new StringBuilder();
        foreach (string id in Story.Scene.Present.Where(id => HasFile(id) && Story.Files.TryGetValue(id, out var f) && f.Count > 0).Take(6))
        {
            sb.Append("## ").Append(Story.Register.NameOf(id)).Append('\n');
            foreach (var l in Story.Files[id].TakeLast(FileShownToDm)) sb.Append(FileLine(l)).Append('\n');
        }
        // One side of a bargain kept: the other side is due, for a while, in front of the DM.
        var owed = Story.Scene.Present.Where(HasFile).SelectMany(id => (Story.Files.TryGetValue(id, out var f) ? f : new List<Learned>()).Where(l => l.How == "owes" && Story.Drama.Turn - l.Turn <= OwedFor)
            .Select(l => $"- {Story.Register.NameOf(id)}: {l.Text} (since turn {l.Turn})")).ToList();
        string due = owed.Count == 0 ? "" : "# Owed now by people here (the other side has done its part: in this answer they pay it, or refuse in plain words, which somebody holds against them. It is not passed over in silence)\n" + string.Join('\n', owed) + "\n\n";
        return sb.Length == 0 ? due : due + "# What the people here have learned so far (their files, DM-only. Each of them knows this and acts on it: they hold others to what was promised, do not ask again what they were told, "
            + "and do not know what is in another's file unless it is in their own too. What somebody ruled, swore or forbade binds them until the telling shows it lifted: they keep to it in this answer or break it in plain sight, and somebody remarks on it. "
            + "A demand or offer already made and answered is not made again in the same words: it moves on, is acted on, or is dropped)\n" + sb;
    }

    /// <summary>For the character's own voice: all they have learned, before the newest lines they heard.</summary>
    internal string OwnFile(string npcId) =>
        Story.Files.TryGetValue(npcId, out var file) && file.Count > 0
            ? "\n# YOUR FILE (what you have learned since this began, oldest first; you remember it, and what you heard after it, below, is newer)\n" + string.Join('\n', file.TakeLast(FileShownToOwner).Select(FileLine)) + "\n"
            : "";

    /// <summary>For the DM: which of the latest lines somebody who is here was not near enough to hear.</summary>
    internal string NotHeardHere()
    {
        var recent = Story.Transcript.Items.Where(u => u.Heard is not null && u.Kind is "player" or "npc" && u.LocationId == State.CurrentLocationId).TakeLast(24).ToList();
        var sb = new StringBuilder();
        foreach (string id in Story.Scene.Present.Where(HasFile).Where(id => !_g.IsPartyMember(id)).Take(8))
        {
            var missed = recent.Where(u => u.SpeakerId != id && !u.Heard!.Contains(id)).Select(u => $"[{u.Id}]").ToList();
            if (missed.Count > 0 && missed.Count < recent.Count) sb.Append("- ").Append(Story.Register.NameOf(id)).Append(": ").AppendJoin(' ', missed.TakeLast(12)).Append('\n');
        }
        return sb.Length == 0 ? "" : "# Out of whose hearing (these lines were said low or before they came near: the person named does not know what was said in them, does not quote or answer them, and nobody here speaks as if they did)\n" + sb;
    }
}
