using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Common;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

/// <summary>
/// <c>DM_AUTOPLAY=&lt;script file&gt;</c>: drives the real game without a person so it can be verified and
/// photographed. One step per line (# comments). Steps go through the same code paths as the mouse and keyboard.
/// See the Game section of game/README.md for the step list.
/// </summary>
public partial class Autoplay : Node
{
    readonly GameApp _app;
    readonly string _file;
    string _outDir = "";
    double _worst, _sum; int _frames;
    double _thinkWorst, _thinkSum; int _thinkFrames;

    public Autoplay(GameApp app, string file) { _app = app; _file = file; Name = "Autoplay"; }

    WorldScene World => _app.World ?? throw new InvalidOperationException("no world yet");

    public override async void _Ready()
    {
        _outDir = GameApp.Env("DM_OUT", Path.Combine(_app.RepoRoot, "docs", "gallery"));
        Directory.CreateDirectory(_outDir);
        string[] lines;
        try { lines = File.ReadAllLines(_file); }
        catch (Exception e) { GD.PushError("[auto] cannot read script: " + e.Message); GetTree().Quit(1); return; }
        int n = 0;
        foreach (var raw in lines)
        {
            n++;
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            GD.Print($"[auto] {n}: {line}");
            try { if (!await Step(line)) break; }
            catch (Exception e) { GD.PushError($"[auto] line {n} '{line}' failed: {e}"); }
        }
        GD.Print("[auto] script finished");
        await _app.QuitGame();
    }

    public override void _Process(double delta)
    {
        _frames++; _sum += delta; _worst = Math.Max(_worst, delta);
        if (_app.World is { DmThinking: true }) { _thinkFrames++; _thinkSum += delta; _thinkWorst = Math.Max(_thinkWorst, delta); }
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Seconds(double s) => await ToSignal(GetTree().CreateTimer(s), SceneTreeTimer.SignalName.Timeout);

    async Task<bool> Until(Func<bool> done, double timeout, string what)
    {
        ulong start = Time.GetTicksMsec();
        while (!done())
        {
            if (_app.World is { View.Ended: not null, Busy: false }) { GD.Print($"[auto] the adventure has ended; not waiting for {what}"); return false; }
            if ((Time.GetTicksMsec() - start) / 1000.0 > timeout) { GD.Print($"[auto] timed out waiting for {what}"); return false; }
            await Frames(2);
        }
        return true;
    }

    Task<bool> Idle(double timeout = 240) => Until(() => _app.World is { } w && !w.Busy && !w.StakesPending, timeout, "idle");

    static Dictionary<string, string> Options(IEnumerable<string> parts) =>
        parts.Where(p => p.Contains('=')).ToDictionary(p => p[..p.IndexOf('=')], p => p[(p.IndexOf('=') + 1)..]);

    static float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);

    async Task Shot(string name)
    {
        await Frames(2);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        string path = Path.Combine(_outDir, name.EndsWith(".png") ? name : name + ".png");
        GetViewport().GetTexture().GetImage().SavePng(path);
        GD.Print("[auto] screenshot " + path);
    }

    async Task<bool> Step(string line)
    {
        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string rest = line.Length > parts[0].Length ? line[(parts[0].Length + 1)..].Trim() : "";
        switch (parts[0])
        {
            case "quit": return false;
            case "wait": await Seconds(F(parts[1])); break;
            case "idle": await Idle(parts.Length > 1 ? F(parts[1]) : 240); break;
            case "shot": await Shot(parts[1]); break;
            case "title": _app.ShowTitle(); await Seconds(1.2); break;
            case "shelf": _app.ShowShelf(); await Seconds(0.8); break;
            case "choice": _app.ShowAdventureChoice(); await Seconds(0.8); break;
            case "newflow":
            {
                var flow = _app.ShowNewCampaign(parts.Length < 2 || parts[1] != "forge");
                await Seconds(0.6);
                if (parts.Length > 2 && int.TryParse(parts[2], out int step)) { flow.GoToStep(step, false); await Seconds(0.6); }
                break;
            }
            case "settings": _app.ShowSettings(parts.Length > 1 ? parts[1] : "gameplay"); await Seconds(0.6); break;
            case "close": if (_app.CurrentScreen is { } top) _app.CloseScreen(top); await Frames(3); break;
            case "new":
            {
                var o = Options(parts);
                bool ready = parts.Length < 2 || parts[1] != "forge";
                var req = new NewCampaignRequestVm(o.GetValueOrDefault("premise", "").Replace('_', ' '), false, o.GetValueOrDefault("lang", _app.Settings.Vm.Language), Array.Empty<string>(), "short", "standard",
                    "guided", "", o.GetValueOrDefault("species", "human"), o.GetValueOrDefault("class", "fighter"), o.GetValueOrDefault("background", "soldier"), o.GetValueOrDefault("name", "Mara Voss").Replace('_', ' '));
                _app.AutoBeginDelay = o.TryGetValue("hold", out var hold) ? F(hold) : 0;
                var create = _app.CreateCampaign(req, ready, o.GetValueOrDefault("seed", "wow-001"), true, o.GetValueOrDefault("id"));
                if (o.TryGetValue("forging_shot", out var shot)) { await Seconds(o.TryGetValue("shot_after", out var sa) ? F(sa) : 5); await Shot(shot); }
                if (!await create) return false;
                await Until(() => _app.World is { } w && w.Level != null, 60, "world");
                break;
            }
            case "load": await _app.LoadCampaign(rest); break;
            case "continue":
            {
                var vm = Adapters.Title(_app.Packs, _app.Store, _app.Settings.Vm.Model);
                if (vm.Continue is null) { GD.Print("[auto] nothing to continue"); return false; }
                await _app.LoadCampaign(vm.Continue.CampaignId);
                break;
            }
            case "dump": Dump(); break;
            case "move":
                await Idle();
                await World.ScriptMove(new GridPos(int.Parse(parts[1]), int.Parse(parts[2])));
                break;
            case "move_rel":
            {
                await Idle();
                var p = World.Leader!.Sheet.Pos;
                if (World.InCombat && World.View.Party.FirstOrDefault(m => m.Sheet.Id == World.View.Combat!.ActiveId) is { } act) p = act.Sheet.Pos;
                await World.ScriptMove(new GridPos(p.X + int.Parse(parts[1]), p.Y + int.Parse(parts[2])));
                break;
            }
            case "exit":
            {
                await Idle();
                var exit = World.View.Exits.FirstOrDefault(e => e.Id == rest || e.ToLocationId == rest) ?? World.View.Exits.FirstOrDefault();
                if (exit is null) { GD.Print("[auto] no exit"); break; }
                await World.ScriptExit(exit.Id);
                break;
            }
            case "verb": await Idle(); await World.ScriptVerb(parts[1], parts[2]); break;
            // text/say start the turn and return: follow with "until ..." or "idle"
            case "text": await Idle(); _ = World.SubmitText(rest, null); await Frames(3); break;
            case "say": await Idle(); _ = World.SubmitText(line[(parts[0].Length + parts[1].Length + 2)..].Trim(), parts[1]); await Frames(3); break;
            case "type": World.Hud.Composer.FocusInput(rest); await Frames(3); break;
            case "until":
            {
                var w = World;
                int speech = w.SpeechCount, turns = w.TurnsCompleted;
                double timeout = parts.Length > 2 ? F(parts[2]) : 180;
                switch (parts[1])
                {
                    case "speech": await Until(() => w.SpeechCount > speech || (!w.Busy && w.TurnsCompleted > turns), timeout, "speech"); break;
                    case "stakes": await Until(() => w.StakesPending || (!w.Busy && w.TurnsCompleted > turns), timeout, "stakes"); break;
                    case "thinking": await Until(() => w.DmThinking, timeout, "thinking"); break;
                    case "narration": await Until(() => w.Busy && !w.DmThinking, timeout, "narration"); break;
                    case "dice": await Until(() => w.Hud.Dice.IsOpen, timeout, "dice"); break;
                    case "combat": await Until(() => w.InCombat, timeout, "combat"); break;
                    case "myturn": await Until(() => !w.InCombat || w.PlayerToAct, timeout, "my turn"); break;
                    case "turn": await Until(() => !w.Busy && w.TurnsCompleted > turns, timeout, "turn"); break;
                }
                break;
            }
            case "stakes": World.AnswerStakesFromScript(parts.Length < 2 || parts[1] is "yes" or "go"); await Frames(4); break;
            case "panel":
            {
                var w = World;
                switch (parts.Length > 1 ? parts[1] : "none")
                {
                    case "journal": w.OpenJournal(parts.Length > 2 && Enum.TryParse<JournalTab>(parts[2], true, out var tab) ? tab : JournalTab.Story, parts.Length > 3 ? parts[3] : ""); break;
                    case "sheet": w.OpenSheet(w.View.PlayerId); break;
                    case "inventory": w.OpenInventory(w.View.PlayerId); break;
                    case "map": w.OpenMap(); break;
                    case "pause": w.OpenPause(); break;
                    case "camp": w.OpenCamp(); break;
                    case "saves": w.OpenSaves(); break;
                    case "levelup": w.OpenLevelUp(w.View.PlayerId); break;
                    default: w.Hud.ClosePanel(); if (_app.CurrentScreen is { } open) _app.CloseScreen(open); break;
                }
                await Seconds(0.9);
                break;
            }
            case "save": World.QuickSave(); await Seconds(0.5); break;
            case "hover_actor":
            {
                var w = World;
                string id = parts[1] == "npc" ? w.View.Creatures.FirstOrDefault()?.Id ?? "" : parts[1];
                if (w.Actors.TryGetValue(id, out var a)) w.ScriptHover(w.Rig.Camera.UnprojectPosition(a.AimPoint));
                await Frames(4);
                break;
            }
            case "hover_cell":
            {
                var w = World;
                var p = w.Leader!.Sheet.Pos;
                if (w.InCombat && w.View.Party.FirstOrDefault(m => m.Sheet.Id == w.View.Combat!.ActiveId) is { } act) p = act.Sheet.Pos;
                w.ScriptHover(w.Rig.Camera.UnprojectPosition(w.Level!.CellToWorld(new GridPos(p.X + int.Parse(parts[1]), p.Y + int.Parse(parts[2])))));
                await Frames(4);
                break;
            }
            case "act": await Until(() => World.PlayerToAct, 60, "my turn"); await World.ScriptAct(parts[1].Replace('_', ' '), parts.Length > 2 ? parts[2] : null); break;
            case "aim": await Until(() => World.PlayerToAct, 60, "my turn"); await World.ScriptAct(parts[1].Replace('_', ' '), parts.Length > 2 ? parts[2] : null, true); await Frames(4); break;
            case "attack_shot":
            {
                await Until(() => World.PlayerToAct, 60, "my turn");
                string name = parts[1];
                World.Events.OnHitMoment = async () => { await Seconds(0.12); await Shot(name); };
                await World.ScriptAct(parts.Length > 2 ? parts[2].Replace('_', ' ') : "", null);
                break;
            }
            case "end_turn": await Until(() => World.PlayerToAct, 60, "my turn"); await World.EndTurn(); break;
            case "fight":
            {
                // plays the fight out with plain attacks (for reaching the end of an encounter)
                for (int guard = 0; guard < 60 && World.InCombat; guard++)
                {
                    if (!await Until(() => !World.InCombat || World.PlayerToAct, 60, "my turn")) break;
                    if (!World.InCombat) break;
                    if (!await World.ScriptAct(parts.Length > 1 ? parts[1].Replace('_', ' ') : "", null)) { await World.EndTurn(); continue; }
                    await Idle(60);
                    if (World.InCombat && World.PlayerToAct && World.View.Combat!.ActionUsed) await World.EndTurn();
                }
                break;
            }
            case "cam":
            {
                var w = World;
                var o = Options(parts);
                if (o.TryGetValue("yaw", out var yaw)) w.Rig.Yaw = F(yaw);
                if (o.TryGetValue("zoom", out var zoom)) w.Rig.Zoom = F(zoom);
                if (o.TryGetValue("dist", out var dist)) w.Rig.OverrideDistance = F(dist) > 0 ? F(dist) : null;
                if (o.TryGetValue("pitch", out var pitch)) w.Rig.OverridePitch = F(pitch) > 0 ? F(pitch) : null;
                await Seconds(1.0);
                break;
            }
            case "fps_reset": _frames = 0; _sum = 0; _worst = 0; _thinkFrames = 0; _thinkSum = 0; _thinkWorst = 0; break;
            case "fps":
                GD.Print($"[auto] frames: {_frames} avg {(_frames > 0 ? _sum / _frames * 1000 : 0):0.0} ms worst {_worst * 1000:0.0} ms; while the DM was thinking: {_thinkFrames} frames avg {(_thinkFrames > 0 ? _thinkSum / _thinkFrames * 1000 : 0):0.0} ms worst {_thinkWorst * 1000:0.0} ms");
                break;
            default: GD.Print("[auto] unknown step: " + parts[0]); break;
        }
        return true;
    }

    void Dump()
    {
        var v = World.View;
        GD.Print($"[auto] {v.LocationName} [{v.LocationId}] {v.TimeText} mode {v.Mode} rev {v.Revision}; leader at {World.Leader?.Sheet.Pos}");
        foreach (var c in v.Creatures) GD.Print($"[auto]   creature {c.Id} '{c.Name}' {c.Attitude} {c.HpBand} at {c.Pos} template {c.TemplateId} type {c.CreatureType} -> {World.KindOf(c.Id)}");
        foreach (var e in v.Exits) GD.Print($"[auto]   exit {e.Id} '{e.Label}' -> {e.ToLocationId} at {e.Cells.FirstOrDefault()}");
        var lead = World.Leader?.Sheet.Pos ?? default;
        foreach (var o in v.Objects.Where(o => o.Pos.DistanceTo(lead) <= 8)) GD.Print($"[auto]   object {o.Id} {o.Kind} '{o.Name}' at {o.Pos} {string.Join(",", o.State.Select(kv => kv.Key + "=" + kv.Value))}");
        if (v.Combat is { } cb) GD.Print($"[auto]   combat round {cb.Round} active {cb.ActiveId} playerToAct {cb.PlayerToAct} move {cb.MovementLeftFt}; legal: {string.Join(", ", World.LegalActions.Select(a => a.Label))}");
    }
}
