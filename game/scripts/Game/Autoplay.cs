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
    string _step = "";
    int _ignoreFrames;
    readonly bool _frameLog = OS.GetEnvironment("DM_FRAMELOG") == "1";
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
            _step = line;
            try { if (!await Step(line)) break; }
            catch (Exception e) { GD.PushError($"[auto] line {n} '{line}' failed: {e}"); }
        }
        GD.Print("[auto] script finished");
        await _app.QuitGame();
    }

    public override void _Process(double delta)
    {
        if (_ignoreFrames > 0) { _ignoreFrames--; return; }
        _frames++; _sum += delta; _worst = Math.Max(_worst, delta);
        // DM_FRAMELOG=1: name every long frame (what the script and the world were doing), to find the cause of a hitch
        if (_frameLog && delta > 0.07 && _frames > 3)
            GD.Print($"[frame] {delta * 1000:0} ms at step '{_step}'; world {(_app.World is { } w ? $"busy {w.Busy} thinking {w.DmThinking} combat {w.InCombat} panel {w.Hud.Panel?.GetType().Name ?? "-"}" : "none")} screen {_app.CurrentScreen?.GetType().Name ?? "-"}");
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
        _ignoreFrames = 2;   // reading the frame back and writing the PNG stalls this frame (about 140 ms): the tool's cost, not the game's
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
            case "pick":         // pick <text of a toggle button on screen>
            {
                string want = string.Join(' ', parts.Skip(1));
                Button? found = null;
                void Find(Node n) { if (n is Button { ToggleMode: true } b && b.IsVisibleInTree() && b.Text.Equals(want, StringComparison.OrdinalIgnoreCase)) found ??= b; foreach (var c in n.GetChildren()) Find(c); }
                Find(GetTree().Root);
                if (found is null) { GD.Print($"[auto] nothing to pick called '{want}'"); return false; }
                await Mouse(found.GetGlobalRect().GetCenter(), "left");
                await Seconds(0.8);
                break;
            }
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
                    "guided", "", o.GetValueOrDefault("species", "human"), o.GetValueOrDefault("class", "fighter"), o.GetValueOrDefault("background", _app.Packs.Rules.Classes.GetValueOrDefault(o.GetValueOrDefault("class", "fighter"))?.Defaults.Background ?? "soldier"), o.GetValueOrDefault("name", "Mara Voss").Replace('_', ' '), o.GetValueOrDefault("lineage", ""));
                _app.DevPreparedSpells = o.TryGetValue("spells", out var sp) ? sp.Split(',').ToList() : null;
                _app.AutoBeginDelay = o.TryGetValue("hold", out var hold) ? F(hold) : 0;
                var create = _app.CreateCampaign(req, ready, o.GetValueOrDefault("seed", "wow-001"), true, o.GetValueOrDefault("id"));
                if (o.TryGetValue("forging_shot", out var shot)) { await Seconds(o.TryGetValue("shot_after", out var sa) ? F(sa) : 5); await Shot(shot); }
                if (!await create) return false;
                await Until(() => _app.World is { } w && w.Level != null, 60, "world");
                break;
            }
            case "load":
            {
                var open = _app.LoadCampaign(rest);
                await Until(() => open.IsCompleted || _app.World is { StakesPending: true }, 240, "load");   // a save may open on a roll that waits for the player
                if (open.IsCompleted) await open;
                break;
            }
            case "continue":
            {
                var vm = Adapters.Title(_app.Packs, _app.Store, _app.Settings.Vm.Model);
                if (vm.Continue is null) { GD.Print("[auto] nothing to continue"); return false; }
                var load = _app.LoadCampaign(vm.Continue.CampaignId);
                await Until(() => load.IsCompleted || _app.World is { StakesPending: true }, 240, "load");   // a save may open on a roll that waits for the player
                if (load.IsCompleted) await load;
                break;
            }
            case "dump": Dump(); break;
            case "move":
                await Idle();
                await World.ScriptMove(new GridPos(int.Parse(parts[1]), int.Parse(parts[2])));
                break;
            case "go": await Idle(); _ = World.ScriptMove(new GridPos(int.Parse(parts[1]), int.Parse(parts[2]))); await Frames(3); break;   // sets off, and the script goes on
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
            case "stakes":
                for (int w0 = 0; w0 < 100 && !World.StakesPending && (w0 < 20 || World.Busy); w0++) await Seconds(0.1);   // the card of a high-stakes roll comes up a moment after the turn ends
                World.AnswerStakesFromScript(parts.Length < 2 || parts[1] is "yes" or "go"); await Frames(4); break;
            case "panel":
            {
                var w = World;
                switch (parts.Length > 1 ? parts[1] : "none")
                {
                    case "journal": w.OpenJournal(parts.Length > 2 && Enum.TryParse<JournalTab>(parts[2], true, out var tab) ? tab : JournalTab.Story, parts.Length > 3 ? parts[3] : ""); break;
                    case "sheet": w.OpenSheet(w.View.PlayerId); if (parts.Length > 2 && w.Hud.Panel is DmGame.UI.CharacterSheetPanel sheet) sheet.ShowTab(parts[2], parts.Skip(3)); break;
                    case "inventory": w.OpenInventory(w.View.PlayerId); break;
                    case "map": w.OpenMap(); break;
                    case "pause": w.OpenPause(); break;
                    case "camp": w.OpenCamp(); break;
                    case "saves": w.OpenSaves(); break;
                    case "levelup": w.OpenLevelUp(w.View.PlayerId); break;
                    default: w.Hud.ClosePanel(); w.CloseCamp(); if (_app.CurrentScreen is { } open) _app.CloseScreen(open); break;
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
            case "act": await Until(() => World.PlayerToAct || !World.InCombat, 60, "my turn"); if (!World.InCombat) break; await World.ScriptAct(parts[1].Replace('_', ' '), parts.Length > 2 ? parts[2] : null); break;
            case "aim": await Until(() => World.PlayerToAct || !World.InCombat, 60, "my turn"); if (!World.InCombat) break; await World.ScriptAct(parts[1].Replace('_', ' '), parts.Length > 2 ? parts[2] : null, true); await Frames(4); break;
            case "attack_shot":
            {
                await Until(() => World.PlayerToAct || !World.InCombat, 60, "my turn"); if (!World.InCombat) break;
                string name = parts[1];
                World.Events.OnHitMoment = async () => { await Seconds(0.12); await Shot(name); };
                await World.ScriptAct(parts.Length > 2 ? parts[2].Replace('_', ' ') : "", null);
                break;
            }
            case "shot_on_hit": { string name = parts[1]; World.Events.OnHitMoment = async () => { await Seconds(0.12); await Shot(name); }; break; }
            case "end_turn": await Until(() => World.PlayerToAct || !World.InCombat, 60, "my turn"); if (!World.InCombat) break; await World.EndTurn(); break;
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
                if (o.TryGetValue("on", out var on) && w.Actors.TryGetValue(on, out var upon)) { w.Rig.FollowTarget = null; w.Rig.FocusOn(upon.GlobalPosition); await Seconds(0.6); }
                if (o.TryGetValue("zoom", out var zoom)) w.Rig.Zoom = F(zoom);
                if (o.TryGetValue("dist", out var dist)) w.Rig.OverrideDistance = F(dist) > 0 ? F(dist) : null;
                if (o.TryGetValue("pitch", out var pitch)) w.Rig.OverridePitch = F(pitch) > 0 ? F(pitch) : null;
                await Seconds(1.0);
                break;
            }
            // ── real input: these go through the viewport exactly as the mouse would ──
            case "mouse_cell":   // mouse_cell <dx> <dy> [left|right|hover]  (relative to the leader or the active combatant)
            {
                var w = World;
                var p = w.Leader!.Sheet.Pos;
                if (w.InCombat && w.View.Party.FirstOrDefault(m => m.Sheet.Id == w.View.Combat!.ActiveId) is { } act) p = act.Sheet.Pos;
                var world = w.Level!.CellToWorld(new GridPos(p.X + int.Parse(parts[1]), p.Y + int.Parse(parts[2])));
                await Mouse(w.Rig.Camera.UnprojectPosition(world), parts.Length > 3 ? parts[3] : "left");
                break;
            }
            case "mouse_abs":    // mouse_abs <cell x> <cell y> [left|right|hover]
                await Mouse(World.Rig.Camera.UnprojectPosition(World.Level!.CellToWorld(new GridPos(int.Parse(parts[1]), int.Parse(parts[2])))), parts.Length > 3 ? parts[3] : "left");
                break;
            case "mouse_actor":  // mouse_actor <id|npc|hostile> [left|right|hover]
            {
                var w = World;
                string id = parts[1] switch
                {
                    "npc" => w.View.Creatures.FirstOrDefault(c => c.Attitude != "hostile")?.Id ?? "",
                    "hostile" => w.View.Creatures.FirstOrDefault(c => c.Attitude == "hostile" && c.HpBand is not ("dead" or "down"))?.Id ?? "",
                    _ => parts[1],
                };
                if (!w.Actors.TryGetValue(id, out var a)) { GD.Print("[auto] no actor " + parts[1]); break; }
                await Mouse(w.Rig.Camera.UnprojectPosition(a.GlobalPosition + new Vector3(0, a.Height * 0.5f, 0)), parts.Length > 2 ? parts[2] : "left");
                break;
            }
            case "mouse_object": // mouse_object <object id> [left|right|hover]
            {
                var o = World.View.Objects.FirstOrDefault(x => x.Id == parts[1] || x.Kind == parts[1]);
                if (o is null) { GD.Print("[auto] no object " + parts[1]); break; }
                await Mouse(World.Rig.Camera.UnprojectPosition(World.Level!.CellToWorld(o.Pos) + new Vector3(0, 0.3f, 0)), parts.Length > 2 ? parts[2] : "left");
                break;
            }
            case "mouse_at": await Mouse(new Vector2(F(parts[1]), F(parts[2])), parts.Length > 3 ? parts[3] : "left"); break;
            case "click_ui":     // click_ui <text on a button, or its node name or tooltip>   (underscores are spaces)
            {
                string want = rest.Replace('_', ' ');
                var target = FindButton(GetTree().Root, want);
                if (target is null) { GD.Print($"[auto] no visible button '{want}'"); break; }
                GD.Print($"[auto] clicking '{want}' at {target.GetGlobalRect().GetCenter()}");
                await Mouse(target.GetGlobalRect().GetCenter(), "left");
                await Frames(4);
                break;
            }
            case "radial":       // radial <verb id or label>: a real click on that verb of the open context radial
            {
                RadialVerb? Find(Node n) { if (n is RadialVerb r && (r.VerbId == parts[1] || r.VerbLabel.Equals(rest, StringComparison.OrdinalIgnoreCase))) return r; foreach (var c in n.GetChildren()) if (Find(c) is { } f) return f; return null; }
                var verb = Find(GetTree().Root);
                if (verb is null) { GD.Print("[auto] no radial verb " + rest); break; }
                await Mouse(verb.GetGlobalRect().GetCenter(), "left");
                await Frames(4);
                break;
            }
            case "click_slot":   // click_slot <label of an action-bar slot or spell row | spellbook> [hover]
            {
                bool hover = rest.EndsWith(" hover", StringComparison.Ordinal);
                string want = (hover ? rest[..^6] : rest).Replace('_', ' ');
                var found = new List<(Control C, string Label)>();
                void Walk(Node n)
                {
                    if (n is CanvasItem { Visible: false }) return;
                    if (n is ActionSlot a) found.Add((a, a.Label)); else if (n is SpellRow r) found.Add((r, r.Label)); else if (n is SpellbookTile t) found.Add((t, "spellbook"));
                    foreach (var c in n.GetChildren()) Walk(c);
                }
                Walk(GetTree().Root);
                var hit = found.FirstOrDefault(f => f.Label.Equals(want, StringComparison.OrdinalIgnoreCase));
                if (hit.C is null) hit = found.FirstOrDefault(f => f.Label.Contains(want, StringComparison.OrdinalIgnoreCase));
                if (hit.C is null) { GD.Print($"[auto] no slot '{want}'; slots: {string.Join(", ", found.Select(f => f.Label))}"); break; }
                GD.Print($"[auto] slot '{hit.Label}' at {hit.C.GetGlobalRect().GetCenter()}");
                await Mouse(hit.C.GetGlobalRect().GetCenter(), hover ? "hover" : "left");
                await Frames(4);
                break;
            }
            case "key":          // key <Godot key name, e.g. Escape, Space, F5, J>
            {
                var k = OS.FindKeycodeFromString(parts[1]);
                Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = true });
                await Frames(2);
                Input.ParseInputEvent(new InputEventKey { Keycode = k, PhysicalKeycode = k, Pressed = false });
                await Frames(3);
                break;
            }
            case "ui_dump":
                foreach (var b in Buttons(GetTree().Root)) GD.Print($"[auto]   button '{Label(b)}' {b.GetGlobalRect()}");
                break;
            case "end_until_reaction":   // ends turns (at most n) until an enemy hit offers a reaction
            {
                int n = parts.Length > 1 ? int.Parse(parts[1]) : 8;
                bool Offered() => World.ReactionOpen || World.View.Combat?.Reaction is not null;
                for (int i = 0; i < n && World.InCombat && !Offered(); i++)
                {
                    await Until(() => World.PlayerToAct || Offered() || !World.InCombat, 60, "my turn");
                    if (Offered() || !World.InCombat) break;
                    await World.EndTurn();
                    await Seconds(0.4);
                    await Until(() => World.PlayerToAct || Offered() || !World.InCombat, 60, "reaction or my turn");
                }
                if (Offered()) await Until(() => World.ReactionOpen, 10, "reaction prompt");
                GD.Print($"[auto] reaction open: {World.ReactionOpen}");
                break;
            }
            case "until_reaction": await Until(() => World.ReactionOpen || !World.InCombat, parts.Length > 1 ? F(parts[1]) : 60, "reaction"); break;
            case "lang": _app.Settings.Set("language", parts[1]); _app.Settings.ApplyGlobal(_app); await Frames(3); break;
            case "equip": await World.ScriptInventory("equip", parts[1], parts.Length > 2 ? parts[2] : ""); break;
            case "unequip": await World.ScriptInventory("unequip", parts[1], ""); break;
            case "use": await World.ScriptInventory("use", parts[1], ""); break;
            case "give": await World.ScriptInventory("give", parts[1], parts.Length > 2 ? parts[2] : ""); break;
            case "pass": await Idle(); await World.DoWait(int.Parse(parts[1])); break;
            case "power": await Idle(); await World.UsePower(parts.Length > 4 ? parts[4] : World.View.PlayerId, parts[1] == "spell", parts[2], parts.Length > 3 && parts[3] != "-" ? parts[3] == "me" ? World.View.PlayerId : parts[3] : "", false); break;
            case "rest": await Idle(); await World.DoRest(parts.Length > 1 && parts[1] == "long"); break;
            case "level":        // level <n> [spell,spell...]: the hero grows to that level with the class defaults (scratch saves only)
            {
                await Idle();
                int goal = int.Parse(parts[1]);
                var known = parts.Length > 2 ? parts[2].Split(',') : Array.Empty<string>();
                await World.Host.Run(s =>
                {
                    var hero = s.State.Player;
                    if (s.RaiseParty(goal) is { Ok: false } r) GD.Print($"[auto] level up refused: {r.Error}");
                    foreach (string id in known) if (s.Packs.Rules.Spells.ContainsKey(id) && !hero.PreparedSpells.Contains(id)) hero.PreparedSpells.Add(id);
                    return true;
                });
                await World.ApplyView(World.Host.ViewNow());
                break;
            }
            case "xp":           // xp <level>: enough experience for that level, so the player's own level-up screen can be opened
            {
                await Idle();
                int goal = int.Parse(parts[1]);
                await World.Host.Run(s => { var hero = s.State.Player; hero.Xp = Math.Max(hero.Xp, s.Packs.Rules.XpForLevel(goal)); return true; });
                await World.ApplyView(World.Host.ViewNow());
                break;
            }
            case "restore_first": await World.ScriptRestoreFirst(); break;
            case "items": foreach (var m in World.View.Party) GD.Print($"[auto]   {m.Sheet.Id} hp {m.Sheet.Hp}/{m.Sheet.MaxHp} xp {m.Sheet.Xp} lvl {m.Sheet.Level} items: {string.Join(", ", m.Sheet.Inventory.Select(i => i.ItemId + "x" + i.Qty))} equipped: main {m.Sheet.Equipped.MainHand} off {m.Sheet.Equipped.OffHand} armor {m.Sheet.Equipped.Armor} shield {m.Sheet.Equipped.Shield}"); break;
            case "fps_reset": _frames = 0; _sum = 0; _worst = 0; _thinkFrames = 0; _thinkSum = 0; _thinkWorst = 0; break;
            case "fps":
                GD.Print($"[auto] 3D resolution x{GetViewport().Scaling3DScale:0.00} of {GetViewport().GetVisibleRect().Size} / window {DisplayServer.WindowGetSize()} ({GetViewport().Scaling3DMode})");
                GD.Print($"[auto] frames: {_frames} avg {(_frames > 0 ? _sum / _frames * 1000 : 0):0.0} ms worst {_worst * 1000:0.0} ms; while the DM was thinking: {_thinkFrames} frames avg {(_thinkFrames > 0 ? _thinkSum / _thinkFrames * 1000 : 0):0.0} ms worst {_thinkWorst * 1000:0.0} ms");
                _frames = 0; _sum = 0; _worst = 0;   // each reading covers the time since the one before
                break;
            case "gpu":   // where the frame goes: GPU and CPU time of the main view and of the mirror, and what is drawn
            {
                var views = new List<(string Name, Rid Rid)> { ("main", GetViewport().GetViewportRid()) };
                foreach (var v in GetTree().Root.FindChildren("*", "SubViewport", true, false).Cast<SubViewport>()) views.Add((v.Name, v.GetViewportRid()));
                foreach (var v in views) RenderingServer.ViewportSetMeasureRenderTime(v.Rid, true);
                await Frames(4);
                var gpu = new double[views.Count]; var cpu = new double[views.Count];
                const int n = 60;
                for (int f = 0; f < n; f++) { await Frames(1); for (int i = 0; i < views.Count; i++) { gpu[i] += RenderingServer.ViewportGetMeasuredRenderTimeGpu(views[i].Rid) / n; cpu[i] += RenderingServer.ViewportGetMeasuredRenderTimeCpu(views[i].Rid) / n; } }
                for (int i = 0; i < views.Count; i++) if (gpu[i] + cpu[i] > 0.05) GD.Print($"[auto] {views[i].Name}: gpu {gpu[i]:0.0} ms, cpu {cpu[i]:0.0} ms");
                int Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo what) => RenderingServer.ViewportGetRenderInfo(views[0].Rid, type, what);
                GD.Print($"[auto] visible: {Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws, {Info(RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame) / 1000}k tris; shadow: {Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} draws, {Info(RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame) / 1000}k tris; process {Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000:0.0} ms");
                break;
            }
            case "vsync": DisplayServer.WindowSetVsyncMode(parts[1] == "off" ? DisplayServer.VSyncMode.Disabled : DisplayServer.VSyncMode.Enabled); break;   // off: true costs (with vsync the chip idles and slows down)
            case "supersample": Render.QualityPreset.PretendScale(GetViewport(), float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)); break;   // the weight of a bigger screen
            case "off": Off(parts[1]); break;   // what does this effect cost? "fps", "off ssil", "wait 4", "fps"
            default: GD.Print("[auto] unknown step: " + parts[0]); break;
        }
        return true;
    }

    /// <summary>Switches one effect off for the rest of the run, to weigh it (with <c>fps</c> before and after).</summary>
    void Off(string what)
    {
        var tree = GetTree().Root;
        var env = GetViewport().GetCamera3D()?.Environment ?? tree.FindChildren("*", "WorldEnvironment", true, false).Cast<WorldEnvironment>().First().Environment;
        switch (what)
        {
            case "reflection": foreach (var v in tree.FindChildren("ReflectionView", "SubViewport", true, false).Cast<SubViewport>()) { v.GetParent().ProcessMode = ProcessModeEnum.Disabled; v.RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled; } break;
            case "sun": foreach (var l in tree.FindChildren("*", "DirectionalLight3D", true, false).Cast<DirectionalLight3D>()) l.ShadowEnabled = false; break;
            case "lamps": foreach (var l in tree.FindChildren("*", "OmniLight3D", true, false).Cast<OmniLight3D>()) l.ShadowEnabled = false; break;
            case "grass": foreach (var m in tree.FindChildren("*", "MultiMeshInstance3D", true, false).Cast<MultiMeshInstance3D>()) m.Visible = false; break;
            case "particles": foreach (var m in tree.FindChildren("*", "GPUParticles3D", true, false).Cast<GpuParticles3D>()) m.Visible = false; break;
            case "ssao": env.SsaoEnabled = false; break;
            case "ssil": env.SsilEnabled = false; break;
            case "ssr": env.SsrEnabled = false; break;
            case "volfog": env.VolumetricFogEnabled = false; break;
            case "glow": env.GlowEnabled = false; break;
            case "softsun": RenderingServer.DirectionalSoftShadowFilterSetQuality(RenderingServer.ShadowQuality.SoftLow); break;   // fewer samples in the penumbra
            case "pcss": foreach (var l in tree.FindChildren("*", "DirectionalLight3D", true, false).Cast<DirectionalLight3D>()) l.LightAngularDistance = 0f; break;
            case "terrain": foreach (var m in tree.FindChildren("*Terrain*", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) m.Visible = false; break;
            case "props": foreach (var m in tree.FindChildren("Objects", "Node3D", true, false).Cast<Node3D>()) m.Visible = false; break;
            case "dof": if (GetViewport().GetCamera3D() is { } cam) cam.Attributes = null; break;
            case "fow": foreach (var m in tree.FindChildren("*Fog*", "GeometryInstance3D", true, false).Cast<GeometryInstance3D>()) m.Visible = false; break;
            case "hud": foreach (var m in tree.FindChildren("*", "CanvasLayer", true, false).Cast<CanvasLayer>()) m.Visible = false; break;
            case "water": foreach (var m in tree.FindChildren("Water", "MeshInstance3D", true, false).Cast<MeshInstance3D>()) m.Visible = false; break;
            default: GD.Print("[auto] nothing called " + what); break;
        }
    }

    Vector2 _mouse = new(800, 450);

    /// <summary>Moves the real pointer there (a few motion events on the way) and optionally clicks: the events enter through Input like a device's.</summary>
    async Task Mouse(Vector2 to, string how)
    {
        var from = _mouse;
        for (int i = 1; i <= 4; i++)
        {
            var p = from.Lerp(to, i / 4f);
            Input.ParseInputEvent(new InputEventMouseMotion { Position = p, GlobalPosition = p, Relative = (to - from) / 4f });
            await Frames(1);
        }
        _mouse = to;
        await Frames(2);
        if (how == "hover") return;
        var button = how == "right" ? MouseButton.Right : MouseButton.Left;
        var mask = how == "right" ? MouseButtonMask.Right : MouseButtonMask.Left;
        Input.ParseInputEvent(new InputEventMouseButton { Position = to, GlobalPosition = to, ButtonIndex = button, Pressed = true, ButtonMask = mask });
        await Frames(2);
        Input.ParseInputEvent(new InputEventMouseButton { Position = to, GlobalPosition = to, ButtonIndex = button, Pressed = false });
        await Frames(3);
    }

    static string Label(BaseButton b) => b is Button { Text.Length: > 0 } t ? t.Text : b.TooltipText.Length > 0 ? b.TooltipText : b.Name.ToString();

    static IEnumerable<BaseButton> Buttons(Node n)
    {
        if (n is CanvasItem { Visible: false }) yield break;
        if (n is BaseButton { Disabled: false } b && b.IsVisibleInTree() && b.GetGlobalRect().Size.X > 2) yield return b;
        foreach (var c in n.GetChildren()) foreach (var x in Buttons(c)) yield return x;
    }

    static string TextsUnder(Node n)
    {
        var sb = new System.Text.StringBuilder();
        void Walk(Node x) { if (x is Label l) sb.Append(l.Text).Append(' '); else if (x is RichTextLabel r) sb.Append(r.Text).Append(' '); foreach (var c in x.GetChildren()) Walk(c); }
        Walk(n);
        return sb.ToString();
    }

    /// <summary>The top-most visible button whose text, child label text, tooltip or node name contains <paramref name="want"/>.</summary>
    static BaseButton? FindButton(Node root, string want)
    {
        BaseButton? best = null;
        foreach (var b in Buttons(root))
        {
            string all = Label(b) + " " + b.Name + " " + b.TooltipText + " " + TextsUnder(b);
            if (all.Contains(want, StringComparison.OrdinalIgnoreCase)) best = b;   // later in tree order = drawn on top
        }
        return best;
    }

    void Dump()
    {
        var v = World.View;
        GD.Print($"[auto] {v.LocationName} [{v.LocationId}] {v.TimeText} mode {v.Mode} rev {v.Revision}; leader at {World.Leader?.Sheet.Pos}");
        foreach (var c in v.Creatures) GD.Print($"[auto]   creature {c.Id} '{c.Name}' {c.Attitude} {c.HpBand} at {c.Pos} template {c.TemplateId} type {c.CreatureType} -> {World.KindOf(c.Id)}");
        foreach (var f in v.Folk) GD.Print($"[auto]   folk {f.Id} {f.Look}, {f.Who}, {f.Pose} at {f.Pos} -> {World.KindOf(f.Id)}");
        foreach (var e in v.Exits) GD.Print($"[auto]   exit {e.Id} '{e.Label}' -> {e.ToLocationId} at {e.Cells.FirstOrDefault()}");
        var lead = World.Leader?.Sheet.Pos ?? default;
        foreach (var o in v.Objects.Where(o => o.Pos.DistanceTo(lead) <= 8 || o.Kind is "door" or "chest" or "container" or "torch" or "lantern" or "brazier" or "lever")) GD.Print($"[auto]   object {o.Id} {o.Kind} '{o.Name}' at {o.Pos} {string.Join(",", o.State.Select(kv => kv.Key + "=" + kv.Value))}");
        if (v.Combat is { } cb) GD.Print($"[auto]   combat round {cb.Round} active {cb.ActiveId} playerToAct {cb.PlayerToAct} move {cb.MovementLeftFt}; legal: {string.Join(", ", World.LegalActions.Select(a => a.Label))}");
    }
}
