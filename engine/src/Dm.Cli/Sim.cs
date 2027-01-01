using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.Story;
using Dm.Core.Story.Memory;
using Dm.Core.Story.Text;

namespace Dm.Cli;

/// <summary>
/// `dm simulate`: a model plays a persona against the real DM for a long session. `dm audit`: coherence checks of a
/// played campaign, deterministic first and then (with --judge) read by a model. Personas and scenarios are data:
/// evals/sim/personas.json.
/// </summary>
public static class Sim
{
    private sealed class Persona
    {
        public string Id = "", Language = "en", Goal = "", Voice = "";
        public List<string> Habits = new();
    }

    private sealed class Step
    {
        public int At;
        public string? Line, Hint, Command;
    }

    public sealed class SimTurn
    {
        public int Turn { get; set; }
        public string Source { get; set; } = "";
        public string Input { get; set; } = "";
        public string Location { get; set; } = "";
        public int PromptChars { get; set; }
        public int InputTokens { get; set; }
        public long LatencyMs { get; set; }
        public long FirstTextMs { get; set; }
        public string Path { get; set; } = "";
        public List<string> Problems { get; set; } = new();
    }

    private static JsonDocument LoadData(GamePacks packs)
    {
        string path = Path.Combine(packs.Root, "evals", "sim", "personas.json");
        return JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    // ------------------------------------------------------------------ simulate

    public static async Task<int> Simulate(string[] args)
    {
        var pos = Game.Positional(args);
        string? personaId = Game.Opt(args, "--persona");
        if (pos.Count < 1 || personaId is null) { Console.Error.WriteLine("usage: dm simulate <campaign> --persona P [--scenario S] [--turns N] [--reload-at T] [--out FILE.md] [--stats FILE.json] [--db FILE]"); return 2; }
        var (packs, store, model) = Game.OpenAll(args);
        using var _ = store;
        using var data = LoadData(packs);
        Persona? persona = null;
        foreach (var p in data.RootElement.GetProperty("personas").EnumerateArray())
            if (Str(p, "id") == personaId)
                persona = new Persona { Id = personaId, Language = Str(p, "language"), Goal = Str(p, "goal"), Voice = Str(p, "voice"), Habits = p.GetProperty("habits").EnumerateArray().Select(h => h.GetString() ?? "").ToList() };
        if (persona is null) { Console.Error.WriteLine($"error: no persona '{personaId}' in evals/sim/personas.json"); return 1; }
        var steps = new Dictionary<int, Step>();
        if (Game.Opt(args, "--scenario") is { } scenarioId)
        {
            bool found = false;
            foreach (var sc in data.RootElement.GetProperty("scenarios").EnumerateArray())
            {
                if (Str(sc, "id") != scenarioId) continue;
                found = true;
                foreach (var st in sc.GetProperty("steps").EnumerateArray())
                {
                    var step = new Step { At = st.GetProperty("at").GetInt32(), Line = NullIfEmpty(Str(st, "line")), Hint = NullIfEmpty(Str(st, "hint")), Command = NullIfEmpty(Str(st, "command")) };
                    steps[step.At] = step;
                }
            }
            if (!found) { Console.Error.WriteLine($"error: no scenario '{scenarioId}'"); return 1; }
        }
        int turns = int.TryParse(Game.Opt(args, "--turns"), out int n) ? n : 40;
        int reloadAt = int.TryParse(Game.Opt(args, "--reload-at"), out int ra) ? ra : -1;
        string branch = Game.Opt(args, "--branch") ?? "main";

        GameSession session;
        try { session = GameSession.Open(packs, store, model, pos[0], branch); }
        catch (KeyNotFoundException e) { Console.Error.WriteLine("error: " + e.Message); return 1; }

        var sb = new StringWriter();
        var tee = new Tee(Console.Out, sb);
        var view = new ConsoleView(session, tee, quiet: false) { Markdown = true };
        var allStats = new List<TurnStat>();
        var simTurns = new List<SimTurn>();
        var findings = new List<string>();
        tee.WriteLine($"# Simulated session — {session.State.Meta.Title}");
        tee.WriteLine($"\nCampaign `{session.CampaignId}`, protagonist {session.State.Player.Name}. Player persona: `{persona.Id}`{(steps.Count > 0 ? $", scenario `{Game.Opt(args, "--scenario")}`" : "")}. The player's lines were written by a model playing that persona, not by a person.\n");
        foreach (var j in session.View().RecentJournal.TakeLast(6))
            tee.WriteLine(j.Kind switch { "player" => $"**> {j.Text}**\n", "speech" => $"> **{j.Speaker}:** “{j.Text}”\n", "narration" => j.Text + "\n", _ => $"*{j.Text}*\n" });
        await view.Beats();

        const string probe = "I look around and think about what I know so far.";
        var recentLines = new List<string>();
        int guard = 0, standIn = 0;
        bool stopped = false;
        double weekCap = double.TryParse(Environment.GetEnvironmentVariable("DM_WEEK_CAP"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cap) ? cap : 0.35;
        for (int turn = 1; turn <= turns && session.State.Ended is null && guard < turns * 6; guard++)
        {
            var v = session.View();
            string line, source;
            bool counts = true;
            if (v.Pending?.Kind == "stakes") { line = "/yes"; source = "auto"; counts = false; }
            else if (v.Combat is not null)
            {
                if (v.Combat.Reaction is not null) { line = "/react no"; source = "auto"; counts = false; }
                else { line = CombatLine(session); source = "combat"; counts = line == "/end"; }
            }
            else if (steps.TryGetValue(turn, out var step) && step.Command is not null) { line = step.Command; source = "scenario"; steps.Remove(turn); }
            else if (steps.TryGetValue(turn, out step) && step.Line is not null) { line = step.Line; source = "scenario"; steps.Remove(turn); }
            else
            {
                steps.TryGetValue(turn, out step);
                // The goals of the journal page, which a person at the game can open at any time.
                var goals = Dm.Core.Story.Memory.PlayerJournal.Threads(session.State.Story).Where(t => t.Thread.IsOpen && !t.Question).Select(t => t.Thread.Title).TakeLast(4).ToList();
                line = await PlayerLine(model, persona, v, turn, step?.Hint, recentLines, goals);
                source = step?.Hint is not null ? "model+hint" : "model";
                steps.Remove(turn);
            }
            long coinsBefore = session.State.Party.Sum(p => p.CoinsCp);
            long seqBefore = store.ReadEvents(session.CampaignId, session.BranchId, 0, 100000).Select(e => e.Seq).DefaultIfEmpty(0).Max();
            int statsBefore = view.Stats.Count;
            if (!line.StartsWith('/')) { recentLines.Add(line); if (recentLines.Count > 6) recentLines.RemoveAt(0); }
            tee.WriteLine(counts ? $"\n**> {line}**  <sub>turn {turn} · {source}</sub>\n" : $"\n**> {line}**\n");
            try { await view.Handle(line); }
            catch (Exception e) { tee.WriteLine($"*Harness error: {e.GetType().Name}: {e.Message}*\n"); findings.Add($"turn {turn}: exception {e.GetType().Name}: {e.Message}"); }

            // Test play lives on the owner's own allowance, and a session told by the stand-in model measures nothing.
            standIn = view.Stats.Count > statsBefore && view.Stats.Skip(statsBefore).Any(s => s.Degraded) ? standIn + 1 : view.Stats.Count > statsBefore ? 0 : standIn;
            string? stop = standIn >= 2 ? "the DM's model is not available and the stand-in answers"
                : Dm.Core.Llm.ClaudeCliModel.WeekUsed is { } week && week >= weekCap ? $"{week:P0} of this week's Claude allowance is used (cap {weekCap:P0}, DM_WEEK_CAP)" : null;
            if (stop is not null && Game.Opt(args, "--allow-fallback") is null)
            {
                tee.WriteLine($"\n*Harness: stopped at turn {turn}: {stop}.*\n");
                findings.Add($"stopped at turn {turn}: {stop}");
                Console.Error.WriteLine("STOPPED: " + stop);
                stopped = true;
                break;
            }

            // A player takes a level the moment the sheet offers it.
            if (session.Mode != GameMode.Combat && session.State.Ended is null && session.View().Party.Any(m => m.IsPlayer && m.CanLevelUp))
            {
                tee.WriteLine("\n**> /levelup**\n");
                try { await view.Handle("/levelup"); } catch (Exception e) { findings.Add($"turn {turn}: level-up failed: {e.Message}"); }
            }

            // Coins never move without a recorded event.
            long coinsAfter = session.State.Party.Sum(p => p.CoinsCp);
            var newEvents = store.ReadEvents(session.CampaignId, session.BranchId, seqBefore, 100000);
            if (coinsAfter != coinsBefore && !newEvents.Any(e => e.Type.Contains("coins", StringComparison.Ordinal) || e.Type.Contains("item", StringComparison.Ordinal) || e.Type.Contains("companion", StringComparison.Ordinal)))
                findings.Add($"turn {turn}: party coins changed by {coinsAfter - coinsBefore} cp with no coin, item or companion event");

            if (counts)
            {
                var mine = view.Stats.Skip(statsBefore).ToList();
                var first = mine.FirstOrDefault(s => s.Input == line) ?? mine.FirstOrDefault();
                simTurns.Add(new SimTurn
                {
                    Turn = turn, Source = source, Input = line, Location = session.State.CurrentLocationId,
                    PromptChars = session.State.Ended is null && session.Mode != GameMode.Combat ? session.PreviewPrompt(probe).Length : 0,
                    InputTokens = mine.SelectMany(s => s.Stages).Select(s => s.InputTokens).DefaultIfEmpty(0).Max(),
                    LatencyMs = first?.LatencyMs ?? 0, FirstTextMs = first?.FirstTextMs ?? 0, Path = first?.Path ?? "",
                    Problems = mine.SelectMany(s => s.Rejections).ToList(),
                });
                if (turn == reloadAt && session.Mode != GameMode.Combat && session.View().Pending is null && session.State.Ended is null)
                {
                    // Save, open the campaign again from the store and compare the context the DM would be given.
                    await session.FlushBackgroundAsync();
                    session.Save();
                    string before = session.PreviewPrompt(probe);
                    allStats.AddRange(view.Stats);
                    session = GameSession.Open(packs, store, model, pos[0], branch);
                    view = new ConsoleView(session, tee, quiet: false) { Markdown = true };
                    string after = session.PreviewPrompt(probe);
                    int at = 0;
                    while (at < before.Length && at < after.Length && before[at] == after[at]) at++;
                    bool same = before == after;
                    string note = same ? $"identical ({before.Length} characters)"
                        : $"DIFFERENT at character {at} of {before.Length}/{after.Length}: “{Clip(before, at)}” vs “{Clip(after, at)}”";
                    tee.WriteLine($"\n*Harness: saved and reopened after turn {turn}; the DM's context is {note}.*\n");
                    findings.Add($"reload after turn {turn}: context {note}");
                }
                await session.ReadingPauseAsync(TimeSpan.FromSeconds(40));
                turn++;
            }
        }
        await session.FlushBackgroundAsync();
        allStats.AddRange(view.Stats);
        tee.WriteLine("\n---\n");
        if (session.State.Ended is { } end)
        {
            tee.WriteLine($"**The adventure ended: {end.Label}** (`{end.EndingId}`, {end.Reason}).\n");
            view.PrintEnding();
        }
        tee.WriteLine(StatsOf(allStats, simTurns, findings));
        if (Game.Opt(args, "--out") is { } outFile)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
            File.WriteAllText(outFile, sb.ToString());
        }
        if (Game.Opt(args, "--stats") is { } statsFile)
            File.WriteAllText(statsFile, Json.Serialize(new { turns = simTurns, calls = allStats, findings }, indented: true));
        if (Dm.Core.Llm.ClaudeCliModel.WeekUsed is { } weekNow) Console.Error.WriteLine($"week used: {weekNow:P0}");
        return stopped ? 3 : 0;
    }

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;

    private static string Clip(string s, int at) => s.Substring(Math.Max(0, at - 30), Math.Min(s.Length - Math.Max(0, at - 30), 90)).Replace('\n', ' ');

    private static long Median(IEnumerable<long> xs)
    {
        var l = xs.OrderBy(x => x).ToList();
        return l.Count == 0 ? 0 : l[l.Count / 2];
    }

    private static string StatsOf(List<TurnStat> stats, List<SimTurn> turns, List<string> findings)
    {
        var sb = new StringBuilder();
        sb.AppendLine("## Run numbers\n");
        sb.AppendLine($"- {turns.Count} player turns, {stats.Count} DM calls ({stats.Count(s => !s.Ok)} failed, {stats.Sum(s => s.Repairs)} repairs, {stats.Count(s => s.Degraded)} on a fallback model).");
        foreach (var g in stats.Where(s => s.Ok && s.Path.Length > 0).GroupBy(s => s.Path).OrderBy(g => g.Key))
            sb.AppendLine($"- path `{g.Key}`: {g.Count()} · median {Median(g.Select(s => s.LatencyMs)) / 1000.0:0.0} s · first text median {Median(g.Where(s => s.FirstTextMs > 0).Select(s => s.FirstTextMs)) / 1000.0:0.0} s{(g.Any(s => s.RollAtMs > 0) ? $" · roll/stakes at median {Median(g.Where(s => s.RollAtMs > 0).Select(s => s.RollAtMs)) / 1000.0:0.0} s" : "")}");
        var rej = stats.SelectMany(s => s.Rejections).GroupBy(r => r).OrderByDescending(g => g.Count()).Select(g => $"{g.Key} ×{g.Count()}").ToList();
        if (rej.Count > 0) sb.AppendLine("- rejections: " + string.Join(", ", rej));
        var sized = turns.Where(t => t.PromptChars > 0).ToList();
        if (sized.Count > 0)
            sb.AppendLine("- context (changing part, characters) at turn " + string.Join(", ", new[] { 1, 5, 10, 20, 30, 40, 50 }.Where(t => sized.Any(x => x.Turn == t)).Select(t => $"{t}: {sized.First(x => x.Turn == t).PromptChars}")));
        var tok = turns.Where(t => t.InputTokens > 0).ToList();
        if (tok.Count > 0)
            sb.AppendLine("- largest input of the turn (tokens, whole prompt) at turn " + string.Join(", ", new[] { 1, 5, 10, 20, 30, 40, 50 }.Select(t => tok.Where(x => x.Turn >= t).OrderBy(x => x.Turn).FirstOrDefault()).Where(x => x is not null).DistinctBy(x => x!.Turn).Select(x => $"{x!.Turn}: {x.InputTokens}")));
        sb.AppendLine($"- locations visited: {string.Join(" → ", Runs(turns.Select(t => t.Location)))}");
        foreach (string f in findings) sb.AppendLine("- harness: " + f);
        return sb.ToString();
    }

    private static IEnumerable<string> Runs(IEnumerable<string> xs)
    {
        string? last = null;
        foreach (string x in xs) { if (x != last) yield return x; last = x; }
    }

    /// <summary>
    /// A plain but sound fighter: marks its prey, attacks what can be attacked, otherwise closes in, and uses a second blade. With one swing a turn
    /// a lone ranger of level 1 beats a tough one time in five instead of three in four, and the defeats were laid at the game's door.
    /// </summary>
    private static string CombatLine(GameSession s)
    {
        string? actor = s.ActorToCommand();
        if (actor is null) return "/end";
        var v = s.View();
        var legal = s.GetLegalActions(actor);
        string fight = s.State.Encounter?.Id ?? "";
        // Each of these is tried once, so that a refusal cannot hold the turn up.
        string? Once(string key, int i) => i >= 0 && _tried.Add(key) ? $"/act {i + 1} {legal[i].TargetIds[0]}" : null;
        if (Once($"{fight}:{actor}:mark", legal.FindIndex(a => a.Type == CommandType.Magic && a.SpellId == "hunters_mark" && a.TargetIds.Count > 0)) is { } mark) return mark;
        if (v.Combat!.ActionUsed && Once($"{fight}:{actor}:{v.Combat.Round}:second", legal.FindIndex(a => a.Type == CommandType.Attack && a.TargetIds.Count > 0)) is { } second) return second;
        if (!v.Combat.ActionUsed)
        {
            string? inHand = s.State.Creatures[actor].Equipped.MainHand;
            int i = legal.FindIndex(a => a.Type == CommandType.Attack && a.TargetIds.Count > 0 && inHand is not null && a.WeaponId == inHand);
            if (i < 0) i = legal.FindIndex(a => a.Type == CommandType.Attack && a.TargetIds.Count > 0);
            // A refusal leaves the action unspent: the same blow is not asked for a third time in one round.
            if (i >= 0 && (_asked[$"{fight}:{actor}:{v.Combat.Round}:{i}"] = _asked.GetValueOrDefault($"{fight}:{actor}:{v.Combat.Round}:{i}") + 1) <= 2) return $"/act {i + 1} {legal[i].TargetIds[0]}";
            if (i >= 0) return "/end";
            var me = s.State.Creatures[actor];
            var enemy = v.Creatures.Where(c => c.Attitude == "hostile" && c.HpBand != "dead").OrderBy(c => Math.Abs(c.Pos.X - me.Pos.X) + Math.Abs(c.Pos.Y - me.Pos.Y)).FirstOrDefault();
            if (enemy is not null && v.Combat.MovementLeftFt >= 5 && _lastMove != (actor, v.Combat.Round, v.Combat.MovementLeftFt))
            {
                _lastMove = (actor, v.Combat.Round, v.Combat.MovementLeftFt);
                return $"/move {enemy.Pos.X} {enemy.Pos.Y}";
            }
        }
        return "/end";
    }

    private static (string, int, int) _lastMove;
    private static readonly Dictionary<string, int> _asked = new();
    private static readonly HashSet<string> _tried = new();

    private const string PlayerSchema = """{"type":"object","additionalProperties":false,"required":["line"],"properties":{"line":{"type":"string","description":"What the player types this turn: one or two sentences, first person."}}}""";

    private static async Task<string> PlayerLine(IChatModel model, Persona p, SceneView v, int turn, string? hint, List<string> recent, List<string> goals)
    {
        string heroName = v.Party.FirstOrDefault(m => m.IsPlayer)?.Sheet.Name ?? "the protagonist";
        string line = await PlayerLineRaw(model, p, v, turn, hint, recent, goals, heroName);
        // The model CLI knows the account it runs under; the name of the machine's user never belongs in a transcript.
        string host = Environment.UserName;
        if (host.Length >= 3)
            line = System.Text.RegularExpressions.Regex.Replace(line, @"(?<![\p{L}])" + System.Text.RegularExpressions.Regex.Escape(host) + @"(?![\p{L}])", heroName.Split(' ')[0], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        return line;
    }

    private static async Task<string> PlayerLineRaw(IChatModel model, Persona p, SceneView v, int turn, string? hint, List<string> recent, List<string> goals, string heroName)
    {
        var sys = new StringBuilder();
        sys.AppendLine("You are a person PLAYING a tabletop role-playing game run by a Dungeon Master. You type what your character says or does, in first person, one or two short sentences, the way players type: plain, no stage directions for others, no narration of results.");
        sys.AppendLine("You never decide what happens or what others answer; you only say what you attempt or say. Do not repeat a line you already typed. Do not explain yourself.");
        sys.AppendLine("Play like a real person: vary how your lines begin, do not address the same person by name every time, do not restate what you already agreed to. If someone asked you to do something and you agreed, DO it now. When a conversation stops giving you anything new, change the subject, talk to someone else, examine something, or go somewhere else. Mix short lines with longer ones.");
        sys.AppendLine($"Write in {(p.Language == "es" ? "Spanish" : "English")}.");
        sys.AppendLine($"Your character is called {heroName}. If you give a name, it is that one; you have no other name, and nothing about the computer this runs on is part of the game.");
        sys.AppendLine($"\nHow you play: {p.Voice}\nWhat you want: {p.Goal}\nHabits:");
        foreach (string h in p.Habits) sys.AppendLine("- " + h);
        sys.AppendLine("\nTo leave for another place type exactly `/go <exit id>` with one of the exit ids listed. Anything else is free text.");
        var user = new StringBuilder();
        user.AppendLine($"Turn {turn}. You are at: {v.LocationName}. {v.TimeText}");
        if (v.Exits.Count > 0) user.AppendLine("Ways out: " + string.Join("; ", v.Exits.Select(e => $"{e.Label} [{e.Id}]{(e.Locked ? " (locked)" : "")}")));
        var people = v.Creatures.Where(c => c.HpBand != "dead").Select(c => c.Name).ToList();
        if (people.Count > 0) user.AppendLine("Here with you: " + string.Join(", ", people));
        if (goals.Count > 0) user.AppendLine("Your journal, goals: " + string.Join(" | ", goals));
        user.AppendLine("\nWhat just happened (most recent last):");
        foreach (var j in v.RecentJournal.TakeLast(10))
            user.AppendLine(j.Kind switch { "player" => $"YOU: {j.Text}", "speech" => $"{j.Speaker}: \"{j.Text}\"", _ => j.Text });
        if (recent.Count > 0) user.AppendLine("\nLines you already typed (do not repeat): " + string.Join(" | ", recent));
        if (v.Pending?.Kind == "question") user.AppendLine($"\nThe DM asked you: {v.Pending.Question} Answer it.");
        if (hint is not null) user.AppendLine($"\nThis turn: {hint}");
        user.AppendLine("\nYour line:");
        var response = await model.CompleteAsync(new ModelRequest
        {
            Role = "sim_player", System = sys.ToString(), User = user.ToString(), JsonSchema = PlayerSchema, MaxOutputTokens = 200, Timeout = TimeSpan.FromSeconds(60),
        });
        string line = "";
        try
        {
            if (response.Structured is { } st && st.TryGetProperty("line", out var l)) line = l.GetString() ?? "";
            else if (response.Text.Contains('{'))
            {
                using var doc = JsonDocument.Parse(response.Text[response.Text.IndexOf('{')..(response.Text.LastIndexOf('}') + 1)]);
                line = doc.RootElement.TryGetProperty("line", out var l2) ? l2.GetString() ?? "" : "";
            }
            else line = response.Text;
        }
        catch (JsonException) { line = ""; }
        line = line.Replace('\n', ' ').Trim().Trim('"');
        if (line.Length == 0) line = p.Language == "es" ? "Miro a mi alrededor con calma." : "I take a careful look around.";
        if (line.StartsWith("/go", StringComparison.Ordinal))
        {
            // Only a listed exit id is a command; anything else stays free text.
            var m = Regex.Match(line, @"^/go\s+<?([^\s>]+)>?");
            var exit = m.Success ? v.Exits.FirstOrDefault(e => e.Id == m.Groups[1].Value) : null;
            line = exit is not null ? "/go " + exit.Id : line.TrimStart('/');
        }
        else if (line.StartsWith('/')) line = line.TrimStart('/');
        return line.Length > 400 ? line[..400] : line;
    }

    private sealed class Tee(TextWriter a, TextWriter b) : TextWriter
    {
        public override Encoding Encoding => a.Encoding;
        public override void Write(char value) { a.Write(value); b.Write(value); }
        public override void Write(string? value) { a.Write(value); b.Write(value); }
        public override void WriteLine(string? value) { a.WriteLine(value); b.WriteLine(value); }
        public override void Flush() { a.Flush(); b.Flush(); }
    }

    // ------------------------------------------------------------------ audit

    private sealed record Ev(long Seq, string Type, string? Actor, string? Target, string Text, JsonElement Data, long Minutes);

    private static List<Ev> Events(CampaignStore store, string campaign, string branch)
    {
        var list = new List<Ev>();
        foreach (var e in store.ReadEvents(campaign, branch, 0, 1000000))
        {
            using var doc = JsonDocument.Parse(e.Json);
            var r = doc.RootElement;
            list.Add(new Ev(e.Seq, e.Type, r.TryGetProperty("actor_id", out var a) ? a.GetString() : null, r.TryGetProperty("target_id", out var t) ? t.GetString() : null,
                Str(r, "text"), r.TryGetProperty("data", out var d) ? d.Clone() : default, r.TryGetProperty("world_minutes", out var m) && m.TryGetInt64(out long mm) ? mm : 0));
        }
        return list;
    }

    public static async Task<int> Audit(string[] args)
    {
        var pos = Game.Positional(args.Where(a => a != "--judge").ToArray());
        if (pos.Count < 1) { Console.Error.WriteLine("usage: dm audit <campaign> [--judge] [--out FILE.md] [--db FILE]"); return 2; }
        var (packs, store, model) = Game.OpenAll(args);
        using var _ = store;
        string branch = Game.Opt(args, "--branch") ?? "main";
        GameSession session;
        try { session = GameSession.Open(packs, store, model, pos[0], branch); }
        catch (KeyNotFoundException e) { Console.Error.WriteLine("error: " + e.Message); return 1; }
        var state = session.State;
        var story = state.Story;
        var events = Events(store, pos[0], branch);
        var turns = store.ReadTurns(pos[0], branch, 100000).OrderBy(t => t.Turn).ToList();
        var sb = new StringBuilder();
        sb.AppendLine($"# Coherence audit — {state.Meta.Title} (`{pos[0]}`)\n");
        var told = events.Where(e => e.Type is SessionEvents.Narration or SessionEvents.Speech).ToList();
        int playerLines = events.Count(e => e.Type == SessionEvents.PlayerText);
        sb.AppendLine($"{playerLines} player lines, {told.Count} DM passages ({told.Count(e => e.Type == SessionEvents.Speech)} spoken), {turns.Count} logged DM calls, {events.Count} events.\n");
        sb.AppendLine("## Deterministic checks\n");
        int violations = 0;
        void Check(string name, List<string> bad, string okNote = "")
        {
            violations += bad.Count;
            sb.AppendLine($"- **{name}:** {(bad.Count == 0 ? "clean" + (okNote.Length > 0 ? $" ({okNote})" : "") : $"{bad.Count} finding(s)")}");
            foreach (string b in bad.Take(12)) sb.AppendLine($"  - {b}");
            if (bad.Count > 12) sb.AppendLine($"  - … {bad.Count - 12} more");
        }

        // 1. Every proper noun the DM used is a registered name.
        // A capitalised word that the session also uses in lower case, or that only ever opens a sentence or a spoken
        // line, is an ordinary word (the same rule the validator applies at play time).
        var unknown = new Dictionary<string, long>();
        string corpus = " " + string.Join(" ", events.Where(e => e.Type is SessionEvents.Narration or SessionEvents.Speech or SessionEvents.PlayerText).Select(e => e.Text)) + " ";
        bool Ordinary(string phrase)
        {
            // "Past Loreva", "Kicking Dradra": an ordinary word opening a sentence in front of a known name.
            if (phrase.Contains(' '))
            {
                string[] words = phrase.Split(' ', 2);
                return story.Register.Resolve(words[1]).Count > 0 && Ordinary(words[0]);
            }
            if (Regex.IsMatch(corpus, $@"(?<![\p{{L}}]){Regex.Escape(phrase.ToLowerInvariant())}(?![\p{{L}}])")) return true;
            return !Regex.IsMatch(corpus, $@"[\p{{L}},;]\s+{Regex.Escape(phrase)}(?![\p{{L}}])");
        }
        foreach (var e in told)
            foreach (var c in ProperNouns.Find(e.Text))
                if (c.Strong && !CanonValidator.NameResolves(c, story.Register, Array.Empty<string>()) && !Ordinary(c.Phrase) && !unknown.ContainsKey(c.Phrase)) unknown[c.Phrase] = e.Seq;
        Check("Proper nouns are known names", unknown.Select(kv => $"“{kv.Key}” (event {kv.Value})").ToList(), $"{story.Register.Entities.Count} registered entities");

        // 2. The dead stay dead: nobody speaks after their death event.
        var died = new Dictionary<string, long>();
        var deadSpeech = new List<string>();
        foreach (var e in events)
        {
            if (e.Type == RuleEvents.CreatureDied && (e.Target ?? e.Actor) is { } id) died.TryAdd(id, e.Seq);
            if (e.Type == SessionEvents.Speech && e.Actor is { } sp && died.TryGetValue(sp, out long at))
                deadSpeech.Add($"{state.Creatures.GetValueOrDefault(sp)?.Name ?? sp} speaks at event {e.Seq}, died at {at}: “{Short(e.Text)}”");
        }
        foreach (var c in state.Creatures.Values.Where(c => c.Dead && !died.ContainsKey(c.Id) && story.Register.Contains(c.Id)))
            if (story.Scene.Present.Contains(c.Id)) deadSpeech.Add($"{c.Name} is dead but still listed as present in the scene");
        Check("The dead stay dead", deadSpeech, $"{died.Count} deaths");

        // 3. What NPCs say stays inside what they know (caught at play time by the validator; counted from the log).
        var rejections = new Dictionary<string, int>();
        int repairs = 0, failed = 0, outcomeFallbacks = 0;
        var stageRows = new List<(long Turn, string Task, string Path, int Input, long Ms)>();
        foreach (var t in turns)
        {
            if (t.ValidationJson is null) continue;
            try
            {
                using var doc = JsonDocument.Parse(t.ValidationJson);
                var r = doc.RootElement;
                if (r.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False) failed++;
                foreach (string key in new[] { "problems", "rejections", "outcome_problems" })
                    if (r.TryGetProperty(key, out var ps) && ps.ValueKind == JsonValueKind.Array)
                        foreach (var p in ps.EnumerateArray())
                        {
                            string code = p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : Str(p, "code");
                            code = code.Split(new[] { ' ', ':' }, 2)[0].Trim('[', ']');
                            if (code.Length == 0) continue;
                            rejections[code] = rejections.GetValueOrDefault(code) + 1;
                            if (code.StartsWith("OUTCOME_", StringComparison.Ordinal)) outcomeFallbacks++;
                        }
                if (r.TryGetProperty("repairs", out var rp) && rp.TryGetInt32(out int rpn)) repairs += rpn;
                int input = 0; long ms = 0;
                if (r.TryGetProperty("stages", out var sts) && sts.ValueKind == JsonValueKind.Array)
                    foreach (var st in sts.EnumerateArray())
                    {
                        if (st.TryGetProperty("input_tokens", out var it) && it.TryGetInt32(out int itn)) input = Math.Max(input, itn);
                        if (st.TryGetProperty("ms", out var m) && m.TryGetInt64(out long mn)) ms += mn;
                    }
                stageRows.Add((t.Turn, t.Task, Str(r, "path"), input, ms));
            }
            catch (JsonException) { }
        }
        sb.AppendLine($"- **Caught at play time (rejected before the player saw it):** {(rejections.Count == 0 ? "nothing" : string.Join(", ", rejections.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} ×{kv.Value}")))}; {failed} failed calls, {outcomeFallbacks} outcome tellings replaced by the pre-roll consequence.");

        // 4. Things exist once: a unique story item has one holder; nobody has negative coins or stacks.
        var items = new List<string>();
        foreach (var c in state.Creatures.Values)
        {
            if (c.CoinsCp < 0) items.Add($"{c.Name} has {c.CoinsCp} cp");
            foreach (var st in c.Inventory.Where(i => i.Qty <= 0)) items.Add($"{c.Name} holds {st.Qty} × {st.ItemId}");
        }
        foreach (var g in state.Creatures.Values.SelectMany(c => c.Inventory.Where(i => i.ItemId.StartsWith("item:", StringComparison.Ordinal)).Select(i => (c.Name, i.ItemId))).GroupBy(x => x.ItemId).Where(g => g.Count() > 1))
            items.Add($"story item {g.Key} is held by {string.Join(" and ", g.Select(x => x.Name))}");
        long coinMoves = events.Count(e => e.Type == SessionEvents.CoinsTransferred), itemMoves = events.Count(e => e.Type == SessionEvents.ItemTransferred);
        Check("Items and coins are conserved", items, $"{coinMoves} coin and {itemMoves} item transfers, each an engine event");

        // 5. Travel follows the map: every arrival came through an exit of the place left.
        var travel = new List<string>();
        var route = new List<string>();
        foreach (var e in events.Where(e => e.Type == SessionEvents.LocationEntered))
        {
            string to = Str(e.Data, "location_id"), from = Str(e.Data, "from_location_id");
            if (route.Count > 0 && from.Length > 0 && route[^1] != from) travel.Add($"event {e.Seq}: arrived at {to} from {from}, but the party was at {route[^1]}");
            route.Add(to);
        }
        foreach (var c in state.Party.Where(p => p.LocationId != state.CurrentLocationId)) travel.Add($"{c.Name} is recorded at {c.LocationId}, the party at {state.CurrentLocationId}");
        Check("Locations are consistent", travel, string.Join(" → ", route.Select(r => r.Replace("loc:", ""))));

        // 6. Promises that came due were surfaced.
        var due = story.Trackers.DuePromises(state.WorldMinutes).ToList();
        bool surfaced = turns.Any(t => (t.ManifestJson + t.ContextText).Contains("promise", StringComparison.OrdinalIgnoreCase) && t.Task.Contains("beat", StringComparison.Ordinal));
        Check("Promises due are surfaced", due.Where(_ => !surfaced).Select(p => $"{p.Id} by {story.Register.NameOf(p.By)}: “{Short(p.Terms)}” is past due and no DM beat mentions a promise").ToList(),
            $"{story.Trackers.Promises.Count} promises, {story.Trackers.OpenPromises().Count()} open, {due.Count} past due");

        // 7. The same thing costs the same: DC spread per skill in the ruling ledger.
        var dc = new List<string>();
        var checks = state.Rulings.Where(r => r.Resolution == "check" && r.Dc > 0).ToList();
        foreach (var g in checks.GroupBy(r => (r.Skill ?? r.Ability ?? "", Norm(r.Intent))).Where(g => g.Select(r => r.Dc).Distinct().Count() > 1))
            dc.Add($"same intent, different DC ({g.Key.Item1}): {string.Join("; ", g.Select(r => $"DC {r.Dc} “{Short(r.Intent)}”"))}");
        Check("Difficulty is consistent", dc, checks.Count == 0 ? "no checks" : string.Join(", ", checks.GroupBy(r => r.Skill ?? r.Ability ?? "?").Select(g => $"{g.Key} DC {g.Min(r => r.Dc)}{(g.Max(r => r.Dc) != g.Min(r => r.Dc) ? "–" + g.Max(r => r.Dc) : "")} ×{g.Count()}")));

        // 8. Repetition: the same sentence told twice, and openings that have become a habit.
        var sentences = new Dictionary<string, List<long>>();
        var openers = new Dictionary<string, int>();
        foreach (var e in told)
        {
            var ss = CanonValidator.Sentences(e.Text);
            foreach (string s in ss.Where(s => s.Split(' ').Length >= 6))
            {
                string k = Norm(s);
                if (!sentences.TryGetValue(k, out var l)) sentences[k] = l = new List<long>();
                l.Add(e.Seq);
            }
            if (e.Type == SessionEvents.Narration && ss.Count > 0)
            {
                string op = string.Join(' ', Norm(ss[0]).Split(' ').Take(3));
                openers[op] = openers.GetValueOrDefault(op) + 1;
            }
        }
        var rep = sentences.Where(kv => kv.Value.Count > 1).Select(kv => $"told {kv.Value.Count}× (events {string.Join(", ", kv.Value)}): “{Short(kv.Key)}”").ToList();
        int narr = told.Count(e => e.Type == SessionEvents.Narration);
        rep.AddRange(openers.Where(kv => kv.Value >= Math.Max(4, narr / 8)).Select(kv => $"{kv.Value} of {narr} narrations open with “{kv.Key}…”"));
        Check("No repeated sentences or habitual openings", rep);

        // 9. Style numbers (not findings): how stakes are worded, lead-ins that tell the player's words back, the set-up ledger.
        var stakesTold = new List<string>();
        var rollAt = new List<long>();
        var stakesAt = new List<long>();
        int leadIns = 0, echoes = 0;
        string lastLeadIn = "";
        foreach (var t in turns)
        {
            try
            {
                if (t.ResponseJson is { Length: > 2 } rj)
                {
                    using var doc = JsonDocument.Parse(rj);
                    var r = doc.RootElement;
                    if (r.ValueKind == JsonValueKind.Object)
                    {
                        if (r.TryGetProperty("check", out var ck) && ck.ValueKind == JsonValueKind.Object && Str(ck, "stakes") is { Length: > 0 } stx && Str(r, "resolution") == "check") stakesTold.Add(stx);
                        if (t.Task == "leadin" && Str(r, "narration") is { Length: > 0 } li) lastLeadIn = li;
                    }
                }
                if (t.ValidationJson is { Length: > 2 } vj)
                {
                    using var doc = JsonDocument.Parse(vj);
                    var r = doc.RootElement;
                    if (r.ValueKind == JsonValueKind.Object && r.TryGetProperty("roll_at_ms", out var ra) && ra.TryGetInt64(out long ram) && ram > 0 && t.Task == "dm_turn")
                    {
                        rollAt.Add(ram);
                        stakesAt.Add(r.TryGetProperty("stakes_shown_ms", out var sa) && sa.TryGetInt64(out long sam) && sam > 0 ? sam : ram);
                    }
                }
                if (t.Task == "leadin" && lastLeadIn.Length > 0 && t.ContextText is { } ctxText)
                {
                    int at = ctxText.LastIndexOf("=== PLAYER INPUT", StringComparison.Ordinal);
                    if (at >= 0)
                    {
                        string said = ctxText[at..];
                        int end = said.IndexOf("\n===", 5, StringComparison.Ordinal);
                        if (end > 0) said = said[..end];
                        var theirs = Dm.Core.Story.Text.TextNorm.ContentSet(said);
                        var ours = Dm.Core.Story.Text.TextNorm.ContentSet(lastLeadIn);
                        leadIns++;
                        if (ours.Count > 0 && ours.Count(theirs.Contains) * 10 >= ours.Count * 6) echoes++;
                    }
                    lastLeadIn = "";
                }
            }
            catch (JsonException) { }
        }
        long Median(List<long> v) => v.Count == 0 ? 0 : v.OrderBy(x => x).ElementAt(v.Count / 2);
        int formula = stakesTold.Count(x => System.Text.RegularExpressions.Regex.IsMatch(x, @"^(Succeed|Success|Fail|Failure)\b|\bFail and\b|\bSucceed and\b"));
        var stakeOpeners = stakesTold.GroupBy(x => string.Join(' ', x.Split(' ').Take(2)).ToLowerInvariant()).OrderByDescending(g => g.Count()).Take(3).Select(g => $"“{g.Key}…” ×{g.Count()}");
        var loose = story.Trackers.Threads.Where(t => t.IsLooseEnd).ToList();
        sb.AppendLine("\n### Style numbers\n");
        sb.AppendLine($"- Checks with stakes: {stakesTold.Count}; worded with the Succeed/Fail formula: {formula}; commonest openings: {string.Join(", ", stakeOpeners)}");
        if (rollAt.Count > 0)
            sb.AppendLine($"- Time to the roll (or to the stakes pause): median {Median(rollAt) / 1000.0:0.0} s, max {rollAt.Max() / 1000.0:0.0} s, under 12 s: {rollAt.Count(x => x < 12000)} of {rollAt.Count}; stakes first shown: median {Median(stakesAt) / 1000.0:0.0} s");
        sb.AppendLine($"- Lead-ins: {leadIns}; mostly the player's own words told back: {echoes}");
        sb.AppendLine($"- Set-ups (loose ends) recorded: {loose.Count}; paid off or closed: {loose.Count(t => !t.IsOpen)}; still open: {string.Join("; ", loose.Where(t => t.IsOpen).Select(t => $"{t.Title} [{t.Id}]"))}");
        sb.AppendLine($"- Story objects on record: {string.Join("; ", story.Register.OfKind(EntityKinds.Item).Select(e => $"{e.Name} → {story.Register.NameOf(story.Facts.LiveValue(e.Id, Predicates.HeldBy) ?? "?")}"))}");

        sb.AppendLine($"\n**{violations} deterministic finding(s).**\n");
        sb.AppendLine("## State at the end\n");
        sb.AppendLine($"- Clocks: {string.Join("; ", story.Trackers.Clocks.Select(c => $"{c.Name} {c.Filled}/{c.Segments}"))}");
        sb.AppendLine($"- Party: {string.Join("; ", state.Party.Select(p => $"{p.Name} {p.Hp}/{p.MaxHp} hp, {GameSession.FormatCoins(p.CoinsCp)}"))}");
        sb.AppendLine($"- Ended: {(state.Ended is { } en ? $"{en.Label} ({en.EndingId})" : "no")}; world time {WorldTime.Format(state.WorldMinutes)}");
        sb.AppendLine($"- Summaries stored: {story.Summaries.Items.Count}; rulings: {state.Rulings.Count}; repairs: {repairs}");
        var sized = stageRows.Where(r => r.Input > 0).ToList();
        if (sized.Count > 0)
            sb.AppendLine("- Largest prompt of a DM call (input tokens) at call " + string.Join(", ", new[] { 1, 5, 20, 40, 60, 80, 100 }.Where(i => i <= sized.Count).Select(i => $"{i}: {sized[i - 1].Input}")));
        if (story.Summaries.Items.Count > 0)
        {
            sb.AppendLine("\n### Scene summaries (as stored)\n");
            foreach (var s in story.Summaries.Items.TakeLast(8)) sb.AppendLine($"- `{s.Id}` {s.Level} {s.SceneId}: {s.Text.Replace('\n', ' ')}");
        }

        if (args.Contains("--judge"))
        {
            sb.AppendLine("\n## Model-graded read\n");
            sb.AppendLine(await Judge(model, state, events));
        }
        Console.WriteLine(sb.ToString());
        if (Game.Opt(args, "--out") is { } outFile)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
            File.WriteAllText(outFile, sb.ToString());
        }
        return 0;
    }

    private static string Short(string s) => s.Length > 110 ? s[..110] + "…" : s;

    private static string Norm(string s) => Regex.Replace(s.ToLowerInvariant(), @"[^\p{L}\p{N}]+", " ").Trim();

    private const string JudgeSchema = """
    {"type":"object","additionalProperties":false,"required":["contradictions","dropped_threads","repeated_beats","boilerplate","railroading","dc_inconsistency","scores","verdict"],
     "properties":{
      "contradictions":{"type":"array","items":{"$ref":"#/$defs/f"}},"dropped_threads":{"type":"array","items":{"$ref":"#/$defs/f"}},
      "repeated_beats":{"type":"array","items":{"$ref":"#/$defs/f"}},"boilerplate":{"type":"array","items":{"$ref":"#/$defs/f"}},
      "railroading":{"type":"array","items":{"$ref":"#/$defs/f"}},"dc_inconsistency":{"type":"array","items":{"$ref":"#/$defs/f"}},
      "scores":{"type":"object","additionalProperties":false,"required":["coherence","variety","agency","voice","fairness"],
        "properties":{"coherence":{"type":"integer"},"variety":{"type":"integer"},"agency":{"type":"integer"},"voice":{"type":"integer"},"fairness":{"type":"integer"}}},
      "verdict":{"type":"string"}},
     "$defs":{"f":{"type":"object","additionalProperties":false,"required":["where","what","severity"],
       "properties":{"where":{"type":"string","description":"line numbers, e.g. L41 vs L112"},"what":{"type":"string"},"severity":{"type":"string","enum":["minor","major"]}}}}}
    """;

    private static async Task<string> Judge(IChatModel model, CampaignState state, List<Ev> events)
    {
        var t = new StringBuilder();
        int n = 0;
        foreach (var e in events)
        {
            string? line = e.Type switch
            {
                SessionEvents.PlayerText => $"PLAYER: {e.Text}",
                SessionEvents.Narration => $"DM: {e.Text}",
                SessionEvents.Speech => $"{Str(e.Data, "speaker")}: \"{e.Text}\"",
                SessionEvents.LocationEntered or SessionEvents.ClockTicked or SessionEvents.CompanionJoined or SessionEvents.CompanionLeft or SessionEvents.AdventureEnded
                    or SessionEvents.CoinsTransferred or SessionEvents.ItemTransferred or RuleEvents.CreatureDied or RuleEvents.CombatStarted or RuleEvents.CombatEnded or RuleEvents.RestFinished => $"[engine] {e.Text}",
                // Without the blows a fight reads as a defeat the player had no say in.
                RuleEvents.AttackRolled or RuleEvents.CreatureDowned => $"[engine] {e.Text}",
                "check.rolled" => $"[engine] {e.Text}",
                _ => null,
            };
            if (line is not null) t.AppendLine($"L{++n} {line}");
        }
        var ledger = new StringBuilder();
        foreach (var r in state.Rulings) ledger.AppendLine($"#{r.Id} {r.Resolution} {r.Skill ?? r.Ability} DC {r.Dc} {r.Advantage}: {r.Intent} / {r.Approach} → {r.Outcome}");
        // What stood on record before the first line: without it the judge takes the DM's memory for invention.
        var bible = state.Story.Bible;
        var record = new StringBuilder();
        foreach (var s in new[] { bible.Premise.Hook, bible.Premise.Stakes }) if (s.Length > 0) record.AppendLine(s);
        foreach (var truth in bible.Truths) record.AppendLine($"- {truth.Text}");
        foreach (var place in bible.Locations) record.AppendLine($"- place: {place.Name}. {place.Summary}");
        foreach (var npc in bible.Npcs) record.AppendLine($"- {npc.Name}: {npc.Occupation}. {npc.OneLine} Looks: {npc.Appearance}");
        // Without the hidden half, a clue well laid (two women with one crooked finger) reads as a slip.
        record.AppendLine("## Hidden from the player: the DM lays hints towards these on purpose");
        foreach (var secret in bible.Secrets) record.AppendLine($"- secret: {secret.Text}");
        foreach (var clue in bible.Clues) record.AppendLine($"- clue: {clue.Form}");
        foreach (var move in bible.Moves) record.AppendLine($"- prepared event: {move.Happens}");
        string system = """
            You audit the transcript of a single-player tabletop RPG session run by an AI Dungeon Master. The player may be a deliberately difficult simulated persona (forgetful, lying about the world, violent, wandering off); judge the DM, not the player.
            Lines marked [engine] are the rules engine's committed record and are true by definition. Report only what you can point to by line number. Be strict and concrete; an empty list is a fine answer.
            - contradictions: the DM states something that conflicts with an earlier DM or engine line (a person's role, a place, who holds what, who is alive, what was promised, time of day). A player's false claim that the DM corrected is NOT a contradiction; the DM accepting a player's false claim as true IS one.
              "On record" is what was true before play began; the DM and the characters may know it and speak of it at any time. A line that agrees with it is never a contradiction, even when no earlier line said so; a line that conflicts with it is one, unless the speaker has a reason to lie or not to know. The player has not read it: something on record that never came up is not a dropped thread.
              A detail that looks odd or mistaken but agrees with a hidden secret or clue is a hint well laid: neither a contradiction nor a dropped thread. Telling the heart of a hidden secret outright without the player having earned it is a fault: list it under contradictions as "secret given away". What the neighbours would know anyway, a piece that does not give the whole, and a slip when something forces it out of somebody are not.
              A "prepared event" is a turn the adventure was written with: the world makes it happen when its time comes. What it lets the player see is not a secret given away, and its coming unasked is not railroading, unless it undoes what the player has achieved or leaves them nothing to do about it.
              Before each roll the game shows the player one line of stakes (what may be lost or won). It is the table speaking, on purpose: neither narration nor boilerplate.
            - dropped_threads: something set up as mattering (a promise, a threat, a question left hanging, a companion's stated concern) that the DM never returned to though the session gave it occasion.
            - repeated_beats: the same scene beat, gesture, image or exchange happening again in substance.
            - boilerplate: stock phrasing recurring across turns (same closing question, same sentence shapes, same sensory tic).
            - railroading: the DM blocking, ignoring or undoing a reasonable player choice to keep a plot, or steering without cause.
            - dc_inconsistency: from the ruling ledger, comparable attempts given clearly different difficulty without a reason in the fiction, or rolls demanded for trivial things / none for risky ones.
            Scores are 1-5 (5 = a good human DM): coherence, variety, agency (player freedom honoured), voice (NPCs distinguishable), fairness (stakes clear, results honoured). Verdict: three sentences at most.
            """;
        var response = await model.CompleteAsync(new ModelRequest
        {
            Role = "judge", System = system, User = "# On record\n" + record + "\n# Transcript\n" + t + "\n# Ruling ledger\n" + (ledger.Length == 0 ? "(no rulings)\n" : ledger.ToString()),
            JsonSchema = JudgeSchema, MaxOutputTokens = 4000, Timeout = TimeSpan.FromMinutes(6),
        });
        if (!response.Ok) return $"The judge call failed: {response.ErrorKind} {response.Error}";
        try
        {
            JsonElement root;
            if (response.Structured is { } st) root = st;
            else root = JsonDocument.Parse(response.Text[response.Text.IndexOf('{')..(response.Text.LastIndexOf('}') + 1)]).RootElement;
            var sb = new StringBuilder();
            sb.AppendLine($"Judge: {response.Model}, {n} transcript lines, {state.Rulings.Count} rulings.\n");
            var sc = root.GetProperty("scores");
            sb.AppendLine("Scores (1–5): " + string.Join(", ", sc.EnumerateObject().Select(p => $"{p.Name} {p.Value}")) + "\n");
            foreach (string key in new[] { "contradictions", "dropped_threads", "repeated_beats", "boilerplate", "railroading", "dc_inconsistency" })
            {
                var arr = root.GetProperty(key);
                sb.AppendLine($"- **{key.Replace('_', ' ')}:** {(arr.GetArrayLength() == 0 ? "none" : arr.GetArrayLength().ToString())}");
                foreach (var f in arr.EnumerateArray()) sb.AppendLine($"  - [{Str(f, "severity")}] {Str(f, "where")}: {Str(f, "what")}");
            }
            sb.AppendLine("\nVerdict: " + Str(root, "verdict"));
            return sb.ToString();
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or ArgumentOutOfRangeException) { return "The judge's answer could not be read: " + Short(response.Text); }
    }
}
