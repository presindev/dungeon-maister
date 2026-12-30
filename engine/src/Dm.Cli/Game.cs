using System.Diagnostics;
using System.Text;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Llm;
using Dm.Core.Rules;
using Dm.Core.Rules.Combat;
using Dm.Core.World;

namespace Dm.Cli;

/// <summary>Text-mode client of <see cref="GameSession"/>: `dm new`, `dm play`, `dm script`.</summary>
public static class Game
{
    internal static string? Opt(string[] args, string name)
    {
        int i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    internal static bool Flag(string[] args, string name) => Array.IndexOf(args, name) >= 0;

    internal static List<string> Positional(string[] args)
    {
        var list = new List<string>();
        string[] flags = { "--forge", "--no-opening", "--quiet", "--show-dc" };
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--", StringComparison.Ordinal)) { if (Array.IndexOf(flags, args[i]) < 0) i++; continue; }
            list.Add(args[i]);
        }
        return list;
    }

    internal static (GamePacks Packs, CampaignStore Store, IChatModel Model) OpenAll(string[] args)
    {
        var packs = GamePacks.Load();
        string db = Opt(args, "--db") ?? packs.DefaultSavePath;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(db))!);
        var store = new CampaignStore(db);
        IChatModel model = ModelRouter.CreateDefault(ModelRoutingConfig.Load(packs.ModelsConfigPath));
        return (packs, store, model);
    }

    public static int List(string[] args)
    {
        var packs = GamePacks.Load();
        string db = Opt(args, "--db") ?? packs.DefaultSavePath;
        if (!File.Exists(db)) { Console.WriteLine("No saves yet."); return 0; }
        using var store = new CampaignStore(db);
        foreach (var c in store.ListCampaigns())
            Console.WriteLine($"{c.CampaignId}/{c.BranchId}  rev {c.Revision}  {Dm.Core.Story.WorldTime.Format(c.WorldMinutes)}  {c.Title}");
        return 0;
    }

    public static async Task<int> New(string[] args)
    {
        var (packs, store, model) = OpenAll(args);
        using var _ = store;
        var request = new NewCampaignRequest
        {
            Seed = Opt(args, "--seed") ?? (Flag(args, "--forge") ? Guid.NewGuid().ToString("N")[..8] : ""),
            Language = Opt(args, "--lang") ?? "en", Premise = Opt(args, "--premise") ?? "", BiblePath = Opt(args, "--bible"), Forge = Flag(args, "--forge"),
            StartLevel = int.TryParse(Opt(args, "--level"), out int lv) ? lv : 1, CampaignId = Opt(args, "--id"), NarrateOpening = !Flag(args, "--no-opening"),
            Hero = new HeroSpec
            {
                Name = Opt(args, "--name") ?? "", Species = Opt(args, "--species"), Lineage = Opt(args, "--lineage"), Class = Opt(args, "--class"), Background = Opt(args, "--background"),
                FreeText = Opt(args, "--hero"),
            },
        };
        try
        {
            var created = await CampaignFactory.CreateAsync(packs, store, model, request, new Progress(), null);
            var session = created.Session;
            foreach (var note in created.Notes) Console.Error.WriteLine("note: " + note);
            var console = new ConsoleView(session, Console.Out, quiet: false);
            Console.WriteLine($"# {session.State.Meta.Title}");
            Console.WriteLine($"campaign: {session.CampaignId}   hero: {session.State.Player.Name} [{session.State.PlayerId}]\n");
            foreach (var u in created.OpeningUpdates) console.Show(u);
            Console.WriteLine($"\nPlay it with: dm play {session.CampaignId}");
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("error: " + (Environment.GetEnvironmentVariable("DM_DEBUG") == "1" ? e.ToString() : e.Message));
            return 1;
        }
    }

    private sealed class Progress : IProgress<string>
    {
        public void Report(string value) => Console.Error.WriteLine("· " + value);
    }

    public static async Task<int> Play(string[] args)
    {
        var pos = Positional(args);
        if (pos.Count < 1) { Console.Error.WriteLine("usage: dm play <campaign> [--branch B]"); return 2; }
        var (packs, store, model) = OpenAll(args);
        using var _ = store;
        GameSession session;
        try { session = GameSession.Open(packs, store, model, pos[0], Opt(args, "--branch") ?? "main"); }
        catch (KeyNotFoundException e) { Console.Error.WriteLine("error: " + e.Message); return 1; }
        var view = new ConsoleView(session, Console.Out, quiet: false);
        Console.WriteLine($"# {session.State.Meta.Title} — {Dm.Core.Story.WorldTime.Format(session.State.WorldMinutes)}");
        Console.WriteLine("Type what you do or say. /help lists commands. /quit leaves (the game is saved after every action).\n");
        view.Look();
        await view.Beats();
        while (true)
        {
            Console.Write(view.Prompt());
            string? line = Console.ReadLine();
            if (line is null) break;
            line = line.Trim();
            if (line.Length == 0) continue;
            if (line is "/quit" or "/q" or "/exit") break;
            await view.Handle(line);
        }
        await session.FlushBackgroundAsync();
        return 0;
    }

    public static async Task<int> Script(string[] args)
    {
        var pos = Positional(args);
        if (pos.Count < 2) { Console.Error.WriteLine("usage: dm script <campaign> <file> [--out FILE.md]"); return 2; }
        var (packs, store, model) = OpenAll(args);
        using var _ = store;
        GameSession session;
        try { session = GameSession.Open(packs, store, model, pos[0], Opt(args, "--branch") ?? "main"); }
        catch (KeyNotFoundException e) { Console.Error.WriteLine("error: " + e.Message); return 1; }
        if (Flag(args, "--show-dc")) session.UpdateSettings(s => s.ShowDcs = true);
        var sb = new StringWriter();
        var tee = new TeeWriter(Console.Out, sb);
        var view = new ConsoleView(session, tee, quiet: Flag(args, "--quiet")) { Markdown = true };
        tee.WriteLine($"# Session transcript — {session.State.Meta.Title}");
        tee.WriteLine($"\nCampaign `{session.CampaignId}`, protagonist {session.State.Player.Name}. Script: `{Path.GetFileName(pos[1])}`.\n");
        if (!session.HasPendingBeats)
            foreach (var j in session.View().RecentJournal.TakeLast(6))
                tee.WriteLine(j.Kind switch { "player" => $"**> {j.Text}**\n", "speech" => $"> **{j.Speaker}:** “{j.Text}”\n", "narration" => j.Text + "\n", _ => $"*{j.Text}*\n" });
        await view.Beats();
        foreach (var raw in File.ReadAllLines(pos[1]))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            tee.WriteLine($"\n**> {line}**\n");
            await view.Handle(line);
            if (session.State.Ended is not null) break;
        }
        await session.FlushBackgroundAsync();
        tee.WriteLine("\n---\n");
        tee.WriteLine(view.StatsMarkdown());
        if (Opt(args, "--out") is { } outFile)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outFile))!);
            File.WriteAllText(outFile, sb.ToString());
        }
        if (Opt(args, "--stats") is { } statsFile) File.WriteAllText(statsFile, Json.Serialize(view.Stats, indented: true));
        return 0;
    }

    private sealed class TeeWriter(TextWriter a, TextWriter b) : TextWriter
    {
        public override Encoding Encoding => a.Encoding;
        public override void Write(char value) { a.Write(value); b.Write(value); }
        public override void Write(string? value) { a.Write(value); b.Write(value); }
        public override void WriteLine(string? value) { a.WriteLine(value); b.WriteLine(value); }
        public override void Flush() { a.Flush(); b.Flush(); }
    }
}

public sealed class TurnStat
{
    public string Input { get; set; } = "";
    public string Task { get; set; } = "";
    public bool Ok { get; set; }
    public long LatencyMs { get; set; }
    public long FirstTextMs { get; set; }
    public int Repairs { get; set; }
    public bool Degraded { get; set; }
    public string Resolution { get; set; } = "";
    public string? Outcome { get; set; }
    public List<string> Rejections { get; set; } = new();
    public string Path { get; set; } = "";
    public long RollAtMs { get; set; } = -1;
    public long StakesShownMs { get; set; } = -1;
    public List<StageTiming> Stages { get; set; } = new();
}

/// <summary>Prints a session to a text writer and turns typed lines into session calls.</summary>
public sealed class ConsoleView(GameSession session, TextWriter output, bool quiet)
{
    public bool Markdown { get; set; }
    public List<TurnStat> Stats { get; } = new();
    private bool _streaming;

    public string Prompt()
    {
        var v = session.View();
        string mode = v.Mode.ToString().ToLowerInvariant();
        if (v.Pending?.Kind == "stakes") return "[stakes: /yes or /no] > ";
        if (v.Combat is { PlayerToAct: true } c) return $"[combat r{c.Round}: {session.State.Creatures[c.ActiveId].Name}] > ";
        return $"[{mode}] > ";
    }

    private void EndStream()
    {
        if (_streaming) { output.WriteLine(); _streaming = false; }
    }

    public void Show(TurnUpdate u)
    {
        switch (u.Kind)
        {
            case TurnUpdateKind.Thinking:
                break;
            case TurnUpdateKind.NarrationDelta:
                if (!Markdown && !quiet) { output.Write(u.Text); _streaming = true; }
                break;
            case TurnUpdateKind.NarrationReset:
                if (_streaming) { output.WriteLine("  […]"); _streaming = false; }
                break;
            case TurnUpdateKind.Narration:
                // The streamed draft was the same paragraph; print the final text only when nothing was streamed.
                if (_streaming) { output.WriteLine(); _streaming = false; }
                else output.WriteLine(u.Text);
                if (Markdown) output.WriteLine();
                break;
            case TurnUpdateKind.Speech:
                EndStream();
                output.WriteLine(Markdown ? $"> **{u.SpeakerName}:** “{u.Text}”\n" : $"  {u.SpeakerName}: “{u.Text}”");
                break;
            case TurnUpdateKind.StakesOffered:
                EndStream();
                output.WriteLine(Markdown
                    ? $"*Stakes — {u.Check!.Label}, {u.Check.Difficulty}{Dc(u.Check)}{Adv(u.Check)}: {u.Text}* (waiting: go ahead or withdraw)\n"
                    : $"  ⚖ {u.Check!.Label}, {u.Check.Difficulty}{Dc(u.Check)}{Adv(u.Check)} — {u.Text}\n  Go ahead? /yes or /no");
                break;
            case TurnUpdateKind.StakesDraft:
                // Text mode shows the validated stakes that follow; a graphical client shows this card early.
                break;
            case TurnUpdateKind.CheckRolling:
                EndStream();
                output.WriteLine(Markdown
                    ? $"*Check — {u.Check!.Label}, {u.Check.Difficulty}{Dc(u.Check)}{Adv(u.Check)}: {u.Text}*\n"
                    : $"  ⚄ {u.Check!.Label}, {u.Check.Difficulty}{Dc(u.Check)}{Adv(u.Check)} — {u.Text}");
                break;
            case TurnUpdateKind.RollResult:
            {
                var r = u.Roll!;
                string dice = r.OtherDie is int o ? $"d20 {r.Natural} (other die {o})" : $"d20 {r.Natural}";
                string line = $"{dice} {string.Join(" ", r.Modifiers)} = {r.Total}{(r.Dc is int dc ? $" vs DC {dc}" : "")} → {r.Band.Replace('_', ' ')}";
                output.WriteLine(Markdown ? $"*Roll: {line}*\n" : $"  ⚄ {line}");
                break;
            }
            case TurnUpdateKind.Events:
                EndStream();
                if (!quiet)
                    foreach (var e in u.Events!)
                        if (e.Public && ShowEvent(e.Type)) output.WriteLine(Markdown ? $"- `{e.Type}` {e.Text}" : $"    · {e.Text}");
                if (Markdown && !quiet) output.WriteLine();
                break;
            case TurnUpdateKind.Question:
                EndStream();
                output.WriteLine(Markdown ? $"*The DM asks: {u.Text}*\n" : $"  ? {u.Text}");
                break;
            case TurnUpdateKind.Degraded:
                output.WriteLine(Markdown ? "*(a fallback model is narrating)*\n" : "  (the DM is resting — a stand-in narrates)");
                break;
            case TurnUpdateKind.Failed:
                EndStream();
                output.WriteLine(Markdown ? $"*Turn failed: {u.Text}*\n" : $"  ✗ {u.Text}");
                break;
            case TurnUpdateKind.Completed:
                EndStream();
                break;
        }
    }

    private static string Dc(CheckInfo c) => c.Dc is int dc ? $" (DC {dc})" : "";
    private static string Adv(CheckInfo c) => c.Advantage == "none" ? "" : $", {c.Advantage}";

    private static bool ShowEvent(string type) => type is not (SessionEvents.Narration or SessionEvents.Speech or SessionEvents.PlayerText or SessionEvents.StakesOffered
        or SessionEvents.CreatureSighted or SessionEvents.SceneStarted or RuleEvents.TurnStarted or RuleEvents.TurnEnded or RuleEvents.RoundStarted or RuleEvents.ActionUsed
        or RuleEvents.ResourceChanged);

    private async Task Run(IAsyncEnumerable<TurnUpdate> updates, string input)
    {
        var clock = Stopwatch.StartNew();
        await foreach (var u in updates)
        {
            Show(u);
            if (u.Kind is TurnUpdateKind.Completed or TurnUpdateKind.Failed && u.Result is not null)
            {
                var r = u.Result!;
                Stats.Add(new TurnStat
                {
                    Input = input, Task = r.Task, Ok = r.Ok && u.Kind == TurnUpdateKind.Completed, LatencyMs = r.LatencyMs > 0 ? r.LatencyMs : clock.ElapsedMilliseconds,
                    FirstTextMs = r.FirstTextMs, Repairs = r.Repairs, Degraded = r.Degraded, Resolution = r.Resolution, Outcome = r.Outcome, Rejections = r.Rejections,
                    Path = r.Path, RollAtMs = r.RollAtMs, StakesShownMs = r.StakesShownMs, Stages = r.Stages,
                });
                if (Markdown) output.WriteLine($"<sub>{r.Task}{(r.Path.Length > 0 ? $" [{r.Path}]" : "")} · {r.LatencyMs / 1000.0:0.0}s{(r.FirstTextMs > 0 ? $" (first text {r.FirstTextMs / 1000.0:0.0}s)" : "")}{(r.StakesShownMs > 0 && r.StakesShownMs < r.RollAtMs ? $" · stakes shown at {r.StakesShownMs / 1000.0:0.0}s" : "")}{(r.RollAtMs > 0 ? $" · roll/stakes at {r.RollAtMs / 1000.0:0.0}s" : "")}{(r.Repairs > 0 ? $" · {r.Repairs} repair(s): {string.Join(", ", r.Rejections)}" : "")}{(r.Degraded ? " · fallback model" : "")}</sub>\n");
                clock.Restart();
            }
        }
    }

    public async Task Beats()
    {
        if (session.HasPendingBeats) await Run(session.PendingDmBeatsAsync(), "(dm beat)");
    }

    private void Outcome(CommandOutcome o)
    {
        if (!o.Ok) { output.WriteLine(Markdown ? $"*Refused: {o.Error}*\n" : $"  ✗ {o.Error}"); return; }
        foreach (var line in o.Narration) output.WriteLine(Markdown ? line + "\n" : "  " + line);
        if (!quiet)
            foreach (var e in o.Events)
                if (e.Public && ShowEvent(e.Type) && e.Type != RuleEvents.Moved) output.WriteLine(Markdown ? $"- `{e.Type}` {e.Text}" : $"    · {e.Text}");
        if (o.StopReason is not null) output.WriteLine(Markdown ? $"*(stopped: {o.StopReason.Replace('_', ' ')})*\n" : $"  (stopped: {o.StopReason.Replace('_', ' ')})");
    }

    /// <summary>Handles one typed line: a slash command or free text for the DM.</summary>
    public async Task Handle(string line)
    {
        if (!line.StartsWith('/'))
        {
            await Run(session.SubmitTextAsync(line), line);
            await Beats();
            return;
        }
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string rest = line.Length > parts[0].Length ? line[(parts[0].Length + 1)..].Trim() : "";
        switch (parts[0])
        {
            case "/help":
                output.WriteLine("""
                    free text            say, ask or attempt anything (the DM answers)
                    /say <id> <text>     address one character
                    /look                map and what is in view          /status   time, place, mode
                    /move X Y            walk the party leader            /go <exit>   leave through an exit
                    /do <object> <verb>  open | close | loot | light | douse | read | examine
                    /sheet  /inv  /journal
                    /yes  /no            go ahead with stated stakes, or withdraw
                    /act                 list combat actions   /act N [target|x y]   take one   /end   end turn
                    /react <option|no>   answer a reaction prompt
                    /rest short|long   /wait <hours|Nm|day>   /ending     /equip <who> <slot> <item|none>   /use <who> <item> [target]   /levelup [who]
                    /save  /checkpoint <label>  /checkpoints  /restore <id>  /export  /debug last  /quit
                    """);
                break;
            case "/look": Look(); break;
            case "/status":
            {
                var v = session.View();
                output.WriteLine($"{v.TimeText} · {v.LocationName} [{v.LocationId}] · {v.Mode} · rev {v.Revision}");
                break;
            }
            case "/move":
                if (parts.Length < 3 || !int.TryParse(parts[1], out int x) || !int.TryParse(parts[2], out int y)) { output.WriteLine("usage: /move X Y"); break; }
                await Do(session.MoveTo(new GridPos(x, y)));
                break;
            case "/go":
            {
                var v = session.View();
                var exit = v.Exits.FirstOrDefault(e => e.Id == rest) ?? v.Exits.FirstOrDefault(e => e.ToLocationId == rest)
                           ?? v.Exits.FirstOrDefault(e => e.Label.Contains(rest, StringComparison.OrdinalIgnoreCase) || e.Id.Contains(rest, StringComparison.OrdinalIgnoreCase));
                if (exit is null) { output.WriteLine($"No known exit '{rest}'. Known: {string.Join(", ", v.Exits.Select(e => e.Id))}"); break; }
                await Do(session.UseExit(exit.Id));
                break;
            }
            case "/do":
                if (parts.Length < 3) { output.WriteLine("usage: /do <object id> <verb>"); break; }
                await Do(session.Interact(parts[1], parts[2]));
                break;
            case "/say":
                if (parts.Length < 3) { output.WriteLine("usage: /say <id> <text>"); break; }
                await Run(session.SubmitTextAsync(line[(parts[0].Length + parts[1].Length + 2)..].Trim(), ResolveCreature(parts[1])), line);
                await Beats();
                break;
            case "/yes": await Run(session.AnswerStakesAsync(true), line); await Beats(); break;
            case "/no": await Run(session.AnswerStakesAsync(false), line); await Beats(); break;
            case "/sheet": Sheet(); break;
            case "/inv": Inventory(); break;
            case "/journal":
                foreach (var j in session.View().RecentJournal.TakeLast(20))
                    output.WriteLine(j.Kind switch { "player" => $"> {j.Text}", "speech" => $"  {j.Speaker}: “{j.Text}”", "roll" => $"  ⚄ {j.Speaker} — {j.Text}", _ => j.Text });
                break;
            case "/act": await Act(parts); break;
            case "/end": await Do(session.EndTurn()); break;
            case "/react": await Do(session.AnswerReaction(rest is "no" or "decline" or "" ? null : rest)); break;
            case "/wait":
            {
                // "/wait 6" is six hours; "/wait 30m" half an hour; "/wait day" a full day.
                int minutes = rest is "day" or "" ? 1440 : rest.EndsWith('m') && int.TryParse(rest[..^1], out int m) ? m : int.TryParse(rest.TrimEnd('h'), out int h) ? h * 60 : -1;
                await Do(session.Wait(minutes));
                break;
            }
            case "/ending": PrintEnding(); break;
            case "/rest": await Do(session.Rest(rest.StartsWith('l') ? RestKind.Long : RestKind.Short)); break;
            case "/levelup": await Do(session.LevelUp(parts.Length > 1 ? ResolveCreature(parts[1]) ?? parts[1] : session.State.PlayerId)); break;
            case "/equip":
                if (parts.Length < 4) { output.WriteLine("usage: /equip <who> <main_hand|off_hand|shield|armor> <item|none>"); break; }
                await Do(session.Equip(ResolveCreature(parts[1]) ?? parts[1], parts[3] == "none" ? null : parts[3], parts[2]));
                break;
            case "/use":
                if (parts.Length < 3) { output.WriteLine("usage: /use <who> <item> [target]"); break; }
                await Do(session.UseItem(ResolveCreature(parts[1]) ?? parts[1], parts[2], parts.Length > 3 ? ResolveCreature(parts[3]) : null));
                break;
            case "/save": Outcome(session.Save()); output.WriteLine($"Saved (rev {session.Revision})."); break;
            case "/checkpoint":
            {
                var cp = session.CreateCheckpoint(rest.Length > 0 ? rest : "manual");
                output.WriteLine($"Checkpoint {cp.CheckpointId}");
                break;
            }
            case "/checkpoints":
                foreach (var cp in session.ListCheckpoints()) output.WriteLine($"{cp.CheckpointId}  [{cp.BranchId} rev {cp.Revision}] {cp.Label}{(cp.Auto ? " (auto)" : "")}");
                break;
            case "/restore":
            {
                var o = session.RestoreCheckpoint(rest);
                output.WriteLine(o.Ok ? $"Now on branch {session.BranchId}, rev {session.Revision}." : $"  ✗ {o.Error}");
                break;
            }
            case "/export": output.WriteLine("Exported to " + session.Export()); break;
            case "/debug": Debug(); break;
            default: output.WriteLine("Unknown command. /help lists them."); break;
        }
    }

    /// <summary>The closing screen's data, as text.</summary>
    public void PrintEnding()
    {
        if (session.EndingSummary() is not { } e) { output.WriteLine("The adventure has not ended."); return; }
        output.WriteLine(Markdown ? $"\n### The end — {e.Label}\n" : $"\n== The end: {e.Label} ==");
        output.WriteLine($"Ending `{e.EndingId}` on day {e.Day}; level {e.Level}, {e.Turns} turns, {e.Checks} checks rolled.");
        foreach (string para in e.Epilogue) output.WriteLine("\n" + para);
        if (e.Clocks.Count > 0) output.WriteLine("\nFronts: " + string.Join("; ", e.Clocks.Select(c => $"{c.Name} {c.Filled}/{c.Segments}{(c.Consequence.Length > 0 ? " — " + c.Consequence : "")}")));
        if (e.LooseThreads.Count > 0) output.WriteLine("Left open: " + string.Join("; ", e.LooseThreads));
        if (e.OpenPromises.Count > 0) output.WriteLine("Promises still standing: " + string.Join("; ", e.OpenPromises));
        if (e.Aftermath.Count > 0) output.WriteLine("What follows: " + string.Join("; ", e.Aftermath));
    }

    private async Task Do(CommandOutcome o)
    {
        Outcome(o);
        if (o.Ok && o.Escalate is { } text)
        {
            output.WriteLine(Markdown ? $"*(passed to the DM: “{text}”)*\n" : $"  → {text}");
            await Run(session.SubmitTextAsync(text), text);
        }
        await Beats();
    }

    private string? ResolveCreature(string token)
    {
        var v = session.View();
        if (session.State.Creatures.ContainsKey(token) && (v.Creatures.Any(c => c.Id == token) || v.Party.Any(p => p.Sheet.Id == token))) return token;
        var match = v.Creatures.FirstOrDefault(c => c.Id.EndsWith(":" + token, StringComparison.OrdinalIgnoreCase) || c.Name.Contains(token, StringComparison.OrdinalIgnoreCase));
        if (match is not null) return match.Id;
        return v.Party.FirstOrDefault(p => p.Sheet.Name.Contains(token, StringComparison.OrdinalIgnoreCase) || p.Sheet.Id.EndsWith(":" + token, StringComparison.OrdinalIgnoreCase))?.Sheet.Id;
    }

    private async Task Act(string[] parts)
    {
        string? actor = session.ActorToCommand();
        if (actor is null) { output.WriteLine("Not in combat, or not your turn."); return; }
        var legal = session.GetLegalActions(actor);
        if (parts.Length < 2 || !int.TryParse(parts[1], out int n))
        {
            for (int i = 0; i < legal.Count; i++)
            {
                var a = legal[i];
                string targets = a.TargetIds.Count > 0 ? "  → " + string.Join(", ", a.TargetIds.Select(t => $"{session.State.Creatures[t].Name} [{t}]")) : a.NeedsPoint ? "  → x y" : "";
                output.WriteLine($"  {i + 1,2}. {a.Label} ({a.Cost}){targets}");
            }
            output.WriteLine("  /act N [target]   ·   /move X Y   ·   /end   ·   or describe anything else in words");
            return;
        }
        if (n < 1 || n > legal.Count) { output.WriteLine("No such action."); return; }
        var chosen = legal[n - 1];
        CombatCommand cmd;
        if (chosen.NeedsPoint && parts.Length >= 4 && int.TryParse(parts[2], out int px) && int.TryParse(parts[3], out int py))
        {
            cmd = chosen.ToCommand(actor);
            cmd.Point = new GridPos(px, py);
        }
        else
        {
            string? target = parts.Length > 2 ? ResolveCreature(parts[2]) : chosen.TargetIds.Count == 1 ? chosen.TargetIds[0] : null;
            if (target is null && chosen.TargetIds.Count > 1) { output.WriteLine("Which target? " + string.Join(", ", chosen.TargetIds)); return; }
            cmd = chosen.ToCommand(actor, target);
            if (target is not null && chosen.Type == CommandType.Magic) cmd.TargetIds = new List<string> { target };
        }
        await Do(session.ExecuteCombat(cmd));
    }

    public void Look()
    {
        var v = session.View();
        output.WriteLine($"{v.LocationName} — {v.TimeText}");
        if (v.Description.Length > 0) output.WriteLine(v.Description);
        if (!Markdown) output.WriteLine(Ascii(v));
        var leader = v.Party.FirstOrDefault(p => p.IsLeader)?.Sheet.Pos ?? default;
        foreach (var c in v.Creatures)
            output.WriteLine($"  {c.Name} [{c.Id}] — {c.Attitude}, {c.HpBand.Replace('_', ' ')}{(c.Conditions.Count > 0 ? ", " + string.Join(", ", c.Conditions) : "")} at ({c.Pos.X},{c.Pos.Y}), {leader.DistanceFeet(c.Pos)} ft");
        var near = v.Objects.Where(o => o.Pos.DistanceFeet(leader) <= 40 && (o.State.Count > 0 || o.BlocksMove)).OrderBy(o => o.Pos.DistanceTo(leader)).Take(12).ToList();
        if (near.Count > 0)
            output.WriteLine("  Nearby: " + string.Join("; ", near.Select(o => $"{o.Name} [{o.Id}] ({o.Pos.X},{o.Pos.Y}){(o.Flag("locked") ? " locked" : o.Flag("open") ? " open" : "")}")));
        if (v.Exits.Count > 0)
            output.WriteLine("  Exits: " + string.Join("; ", v.Exits.Select(e => $"{e.Label} [{e.Id}] at ({e.Cells.FirstOrDefault().X},{e.Cells.FirstOrDefault().Y}){(e.Locked ? " locked" : "")}")));
        output.WriteLine($"  You are at ({leader.X},{leader.Y}).");
    }

    /// <summary>ASCII map from the visibility projection only: unexplored cells stay blank.</summary>
    private static string Ascii(SceneView v)
    {
        if (v.Width == 0) return "";
        var grid = new char[v.Height, v.Width];
        for (int y = 0; y < v.Height; y++)
            for (int x = 0; x < v.Width; x++)
            {
                int i = y * v.Width + x;
                if (!v.Explored[i]) { grid[y, x] = ' '; continue; }
                var t = v.Tiles[i];
                char ch = t.Kind switch { TileKind.Wall => '#', TileKind.Floor => '.', TileKind.ShallowWater => '~', TileKind.DeepWater => '≈', _ => ' ' };
                if (ch == '.' && !v.Visible[i]) ch = ',';
                grid[y, x] = ch;
            }
        void Put(GridPos p, char ch) { if (p.X >= 0 && p.Y >= 0 && p.X < v.Width && p.Y < v.Height) grid[p.Y, p.X] = ch; }
        foreach (var o in v.Objects)
            Put(o.Pos, o.Kind.Contains("door") ? (o.Flag("open") ? '\'' : '+') : o.BlocksMove ? 'o' : grid[Math.Clamp(o.Pos.Y, 0, v.Height - 1), Math.Clamp(o.Pos.X, 0, v.Width - 1)]);
        foreach (var e in v.Exits) foreach (var c in e.Cells) Put(c, '>');
        foreach (var c in v.Creatures) Put(c.Pos, c.HpBand == "dead" ? 'x' : c.Attitude == "hostile" ? 'E' : 'n');
        int k = 0;
        foreach (var p in v.Party) Put(p.Sheet.Pos, k++ == 0 ? '@' : (char)('0' + k));
        // Crop to the explored area.
        int minX = v.Width, minY = v.Height, maxX = -1, maxY = -1;
        for (int y = 0; y < v.Height; y++)
            for (int x = 0; x < v.Width; x++)
                if (grid[y, x] != ' ') { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); }
        if (maxX < 0) return "";
        var sb = new StringBuilder();
        sb.Append($"   (x {minX}..{maxX}, y {minY}..{maxY};  @ you, n people, E enemies, > exits, + doors, o objects)\n");
        for (int y = minY; y <= maxY; y++)
        {
            sb.Append($"{y,3} ");
            for (int x = minX; x <= maxX; x++) sb.Append(grid[y, x]);
            sb.Append('\n');
        }
        return sb.ToString().TrimEnd('\n');
    }

    private void Sheet()
    {
        var rules = session.Packs.Rules;
        foreach (var p in session.View().Party)
        {
            var c = p.Sheet;
            output.WriteLine($"{c.Name} [{c.Id}] — {c.SpeciesId} {c.ClassId} {c.Level}{(p.CanLevelUp ? " (can level up: /levelup)" : "")}, XP {c.Xp}");
            output.WriteLine($"  HP {c.Hp}/{c.MaxHp}{(c.TempHp > 0 ? $" +{c.TempHp}" : "")}  AC {p.ArmorClass}  speed {p.Speed}  passive Perception {p.PassivePerception}{(c.HeroicInspiration ? "  ★ inspiration" : "")}");
            output.WriteLine($"  STR {c.Abilities.Str} DEX {c.Abilities.Dex} CON {c.Abilities.Con} INT {c.Abilities.Int} WIS {c.Abilities.Wis} CHA {c.Abilities.Cha}");
            if (c.SkillProficiencies.Count > 0) output.WriteLine("  Skills: " + string.Join(", ", c.SkillProficiencies.Select(s => $"{s} {Dm.Core.Rules.Stats.CheckBonus(rules, c, rules.Skill(s).Ability, s).Total:+0;-0}")));
            if (p.Conditions.Count > 0) output.WriteLine("  Conditions: " + string.Join(", ", p.Conditions));
            var res = c.Resources.Where(r => r.Value.Max > 0).Select(r => $"{r.Key} {r.Value.Current}/{r.Value.Max}").ToList();
            if (res.Count > 0) output.WriteLine("  " + string.Join(" · ", res));
            if (c.Cantrips.Count + c.PreparedSpells.Count > 0) output.WriteLine("  Spells: " + string.Join(", ", c.Cantrips.Concat(c.PreparedSpells)));
        }
    }

    private void Inventory()
    {
        foreach (var p in session.View().Party)
        {
            var c = p.Sheet;
            output.WriteLine($"{c.Name}: {GameSession.FormatCoins(c.CoinsCp)}");
            output.WriteLine($"  wielding {c.Equipped.MainHand ?? "nothing"}{(c.Equipped.OffHand is { } oh ? " + " + oh : "")}{(c.Equipped.Shield is not null ? " + shield" : "")}, wearing {c.Equipped.Armor ?? "no armor"}");
            output.WriteLine("  " + (c.Inventory.Count == 0 ? "(empty pack)" : string.Join(", ", c.Inventory.Select(s => s.Qty > 1 ? $"{s.ItemId} ×{s.Qty}" : s.ItemId))));
            foreach (var item in p.StoryItems) output.WriteLine($"  ◆ {item.Name} [{item.Id}] — {item.OneLine}");
        }
    }

    private void Debug()
    {
        var log = session.LastTurnLog();
        if (log is null) { output.WriteLine("No DM turn logged yet."); return; }
        output.WriteLine($"--- turn {log.Turn} (rev {log.Revision}, {log.Task}) ---");
        output.WriteLine("--- validation ---\n" + log.ValidationJson);
        output.WriteLine("--- plan ---\n" + log.ResponseJson);
        output.WriteLine($"--- context ({(log.ContextText?.Length ?? 0) / 4} tokens est.) ---\n" + log.ContextText);
    }

    public string StatsMarkdown()
    {
        var dm = Stats.Where(s => s.Task is "dm_turn" or "combat_turn" or "open_scene" or "beat" or "talk" or "stakes").ToList();
        if (dm.Count == 0) return "No DM turns.";
        var ok = dm.Where(s => s.Ok).ToList();
        long Median(IEnumerable<long> xs) { var l = xs.OrderBy(x => x).ToList(); return l.Count == 0 ? 0 : l[l.Count / 2]; }
        var sb = new StringBuilder();
        sb.Append($"**{dm.Count} DM calls**: {ok.Count} resolved, {dm.Count - ok.Count} failed; {dm.Count(s => s.Repairs > 0)} needed repair ({dm.Sum(s => s.Repairs)} repair calls); {dm.Count(s => s.Degraded)} on a fallback model.  \n");
        sb.Append($"Latency: median {Median(dm.Select(s => s.LatencyMs)) / 1000.0:0.0}s, max {dm.Max(s => s.LatencyMs) / 1000.0:0.0}s; first narration text median {Median(dm.Where(s => s.FirstTextMs > 0).Select(s => s.FirstTextMs)) / 1000.0:0.0}s.  \n");
        foreach (var g in dm.Where(s => s.Ok).GroupBy(s => s.Path.Length > 0 ? s.Path : s.Task).OrderBy(g => g.Key))
            sb.Append($"- {g.Key}: {g.Count()} turns, median {Median(g.Select(s => s.LatencyMs)) / 1000.0:0.0}s, first text median {Median(g.Where(s => s.FirstTextMs > 0).Select(s => s.FirstTextMs)) / 1000.0:0.0}s" +
                      $"{(g.Any(s => s.RollAtMs > 0) ? $", roll/stakes at median {Median(g.Where(s => s.RollAtMs > 0).Select(s => s.RollAtMs)) / 1000.0:0.0}s" : "")}  \n");
        var codes = dm.SelectMany(s => s.Rejections).GroupBy(c => c).OrderByDescending(g => g.Count()).Select(g => $"{g.Key}×{g.Count()}").ToList();
        if (codes.Count > 0) sb.Append("Rejections: " + string.Join(", ", codes) + "\n");
        return sb.ToString();
    }
}
