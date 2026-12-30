using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.World;
using Dm.Core.World.Spatial;
using DmGame.Actors;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

// Mouse and keyboard in the world: hover (tooltips, path preview), click to move, objects, exits, creatures.
public partial class WorldScene
{
    string? _hoverActor, _hoverObject, _hoverExit;
    GridPos? _hoverCell;
    Vector2 _lastMouse = new(-1, -1);

    bool InputBlocked => !_ready || Level == null || App.CurrentScreen != null || Hud.Panel != null || Hud.Dice.IsOpen || View.Ended is not null;

    /// <summary>A label-sized name: the DM's parenthetical directions ("(gangplank from the west hatch…)") belong in prose, not on a plate.</summary>
    public static string ShortName(string name)
    {
        int i = name.IndexOf(" (", StringComparison.Ordinal);
        return i > 0 ? name[..i] : name;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!_ready || Level == null) return;
        if (e is InputEventKey { Pressed: true, Echo: false } key)
        {
            if (key.Keycode == Key.Escape && App.CurrentScreen == null && Hud.Panel == null && !Hud.Dice.IsOpen)
            {
                GetViewport().SetInputAsHandled();
                if (Hud.World.RadialOpen) Hud.World.CloseRadial();
                else if (_targeting is not null) CancelTargeting();
                else OpenPause();
            }
            else if (key.Keycode == Key.F5 && App.CurrentScreen == null) { GetViewport().SetInputAsHandled(); QuickSave(); }
            else if (key.Keycode == Key.Home || key.Keycode == Key.Space && !InCombat) { _cameraHeld = false; Rig.Recenter(); if (Leader is { } l && Actors.TryGetValue(l.Sheet.Id, out var la)) Rig.FollowTarget = la; }
            return;
        }
        if (InputBlocked) return;
        if (e is InputEventMouseMotion motion) { _lastMouse = motion.Position; UpdateHover(motion.Position); }
        else if (e is InputEventMouseButton { Pressed: true } click)
        {
            if (click.ButtonIndex == MouseButton.Left) { UpdateHover(click.Position); _ = OnClick(click.Position); }
            else if (click.ButtonIndex == MouseButton.Right)
            {
                if (_picks.Count > 0) UndoPick();
                else if (_targeting is not null) CancelTargeting();
                else { UpdateHover(click.Position); OpenContext(); }
            }
        }
    }

    // ── picking ────────────────────────────────────────────────────────────────────────────────────────────

    string? PickActor(Vector2 screen)
    {
        var cam = Rig.Camera;
        string? best = null; float bestD = float.MaxValue;
        foreach (var (id, a) in Actors)
        {
            if (cam.IsPositionBehind(a.GlobalPosition)) continue;
            bool dead = a.IsDead;
            Vector2 feet = cam.UnprojectPosition(a.GlobalPosition), head = cam.UnprojectPosition(a.GlobalPosition + new Vector3(0, dead ? 0.4f : a.Height, 0));
            float height = Mathf.Max(8f, feet.DistanceTo(head));
            float radius = Mathf.Max(14f, height * 0.28f);
            var ab = head - feet;
            float t = ab.LengthSquared() < 0.01f ? 0 : Mathf.Clamp((screen - feet).Dot(ab) / ab.LengthSquared(), 0, 1);
            float d = screen.DistanceTo(feet + ab * t);
            if (d < radius && d < bestD) { best = id; bestD = d; }
        }
        return best;
    }

    static readonly string[] Decor = { "tree", "bush", "rock", "boulder", "grass", "stump", "rubble", "pillar", "column", "fence", "wall" };

    List<VerbVm> VerbsFor(MapObject o)
    {
        var def = Packs.Catalog.ObjectKinds.TryGetValue(o.Kind, out var d) ? d : null;
        bool door = MapGrid.IsDoor(o);
        bool container = def?.Container == true || o.Tags.Contains("container");
        bool open = o.Flag("open"), locked = o.Flag("locked");
        var verbs = new List<VerbVm>();
        if (door || container) verbs.Add(open ? new VerbVm("close", Loc.Language == "es" ? "Cerrar" : "Close", "door") : new VerbVm("open", Loc.Language == "es" ? (locked ? "Abrir (cerrado)" : "Abrir") : (locked ? "Open (locked)" : "Open"), locked ? "lock" : "door"));
        if (container && !o.Flag("looted")) verbs.Add(new VerbVm("loot", Loc.Language == "es" ? "Registrar" : "Search", "search"));
        if (o.LightRadius > 0) verbs.Add(LightModel.IsLit(o) ? new VerbVm("douse", Loc.Language == "es" ? "Apagar" : "Douse", "fire") : new VerbVm("light", Loc.Language == "es" ? "Encender" : "Light", "fire"));
        if (o.State.ContainsKey("text") || (def?.Verbs.Contains("read") ?? false)) verbs.Add(new VerbVm("read", Loc.Language == "es" ? "Leer" : "Read", "book"));
        foreach (var extra in def?.Verbs ?? new List<string>())
            if (extra is not ("open" or "close" or "loot" or "search" or "light" or "douse" or "read" or "examine") && verbs.All(v => v.Id != extra))
                verbs.Add(new VerbVm(extra, char.ToUpperInvariant(extra[0]) + extra[1..].Replace('_', ' '), "hand"));
        verbs.Add(new VerbVm("examine", Loc.Language == "es" ? "Examinar" : "Examine", "eye"));
        return verbs.Select(v => Icons.Has(v.Icon) ? v : v with { Icon = "info" }).ToList();
    }

    bool Interesting(MapObject o)
    {
        if (!CellExplored(o.Pos)) return false;
        var def = Packs.Catalog.ObjectKinds.TryGetValue(o.Kind, out var d) ? d : null;
        if (MapGrid.IsDoor(o) || def?.Container == true || o.Tags.Contains("container") || o.LightRadius > 0 || o.State.ContainsKey("text")) return true;
        if ((def?.Verbs.Count ?? 0) > 0) return true;
        return o.Description.Length > 0 && !Decor.Any(o.Kind.Contains);
    }

    MapObject? PickObject(GridPos cell) =>
        View.Objects.Where(o => Interesting(o) && o.Cells().Contains(cell)).OrderByDescending(o => MapGrid.IsDoor(o) ? 3 : o.LightRadius > 0 || o.State.ContainsKey("lit") || o.Tags.Contains("container") ? 2 : o.BlocksMove ? 1 : 0).FirstOrDefault();

    ExitView? PickExit(GridPos cell) => View.Exits.FirstOrDefault(x => x.Cells.Any(c => c.DistanceTo(cell) <= 0));

    GridPos? NearestFreeCellBeside(MapObject o)
    {
        if (_grid == null || Leader is not { } lead) return null;
        var occupied = OccupiedCells(lead.Sheet.Id);
        GridPos? best = null; int bestCost = int.MaxValue;
        foreach (var c in o.Cells())
            foreach (var d in GridPos.Neighbours8)
            {
                var n = c + d;
                if (!_grid.InBounds(n) || !_grid.IsPassable(n, true) || occupied.Contains(n) || !CellExplored(n)) continue;
                var path = Pathfinder.FindPath(_grid, lead.Sheet.Pos, n, new PathOptions { Occupied = p => occupied.Contains(p), ThroughClosedDoors = true });
                if (path.Found && path.CostFeet < bestCost) { best = n; bestCost = path.CostFeet; }
            }
        return best;
    }

    HashSet<GridPos> OccupiedCells(string? except)
    {
        var set = new HashSet<GridPos>();
        foreach (var c in View.Creatures) if (c.HpBand != "dead") set.Add(c.Pos);
        if (InCombat) foreach (var p in View.Party) if (p.Sheet.Id != except && !p.Sheet.Dead) set.Add(p.Sheet.Pos);
        return set;
    }

    // ── hover ──────────────────────────────────────────────────────────────────────────────────────────────

    void ClearHover()
    {
        if (_hoverActor is not null && Actors.TryGetValue(_hoverActor, out var a) && a.Highlight == ActorHighlight.Hover) a.SetHighlight(TargetHighlight(_hoverActor));
        string? was = _hoverActor;
        _hoverActor = null; _hoverObject = null; _hoverExit = null; _hoverCell = null;
        if (was != null) RefreshPlate(was);
        Hud.World.HideCreatureTip(); Hud.World.HidePrompt();
        Grid.SetHoverCell(null); Grid.ClearPath();
        HideTargetPreview();
    }

    void RefreshPlate(string id)
    {
        var w = WantedActors(View).FirstOrDefault(x => x.Id == id);
        if (w != null && Actors.TryGetValue(id, out var a)) UpdateNameplate(w, a);
    }

    void UpdateHover(Vector2 screen)
    {
        if (Level == null || Hud.World.RadialOpen) return;
        string? actor = PickActor(screen);
        bool hasCell = Level.PickCell(Rig.Camera, screen, out var cell, out _);
        if (actor == _hoverActor && (actor != null || (hasCell ? cell : (GridPos?)null) == _hoverCell)) return;
        ClearHover();
        if (actor != null)
        {
            _hoverActor = actor;
            var a = Actors[actor];
            if (a.Highlight is ActorHighlight.None) a.SetHighlight(ActorHighlight.Hover);
            RefreshPlate(actor);
            var c = View.Creatures.FirstOrDefault(x => x.Id == actor);
            if (_targeting is not null) ShowTargetPreview(actor);
            else if (c != null)
                Hud.World.ShowCreatureTip(new CreatureTipVm(c.Id, c.Name, Sentence(c.CreatureType.Length > 0 ? c.CreatureType : c.Kind), c.Attitude, Loc.Has("world.attitude." + c.Attitude) ? Loc.T("world.attitude." + c.Attitude) : Sentence(c.Attitude),
                    BandIndex(c.HpBand), Loc.Has("combat.band." + c.HpBand) ? Loc.T("combat.band." + c.HpBand) : Sentence(c.HpBand),
                    c.Conditions.Select(x => new ConditionTagVm(x, Sentence(x))).ToList(), c.Look.Length > 0 ? new[] { c.Look } : Array.Empty<string>()),
                    a.GlobalPosition + new Vector3(0, a.TopHeight + 0.2f, 0));
            return;
        }
        if (!hasCell || !Level.Map.InBounds(cell) || !CellExplored(cell)) return;
        _hoverCell = cell;
        if (_targeting is { NeedsPoint: true }) { Grid.SetHoverCell(cell, new Color(1f, 0.45f, 0.3f)); return; }
        if (_targeting is not null) return;
        if (PickExit(cell) is { } exit && !InCombat)
        {
            _hoverExit = exit.Id;
            Grid.SetHoverCell(cell, new Color(0.55f, 0.8f, 1f));
            Hud.World.ShowPrompt(new InteractableVm(exit.Id, exit.Label, "exit", new[] { new VerbVm("travel", Loc.Language == "es" ? "Viajar" : "Travel", Icons.Has("exit") ? "exit" : "door", "", exit.Locked ? (Loc.Language == "es" ? "Cerrado" : "Locked") : "") }, "travel"),
                Level.CellToWorld(cell) + new Vector3(0, 1.2f, 0));
            return;
        }
        if (PickObject(cell) is { } obj)
        {
            _hoverObject = obj.Id;
            var verbs = VerbsFor(obj);
            Grid.SetHoverCell(cell, new Color(1f, 0.85f, 0.45f));
            Hud.World.ShowPrompt(new InteractableVm(obj.Id, ShortName(obj.Name), obj.Kind, verbs, verbs[0].Id), Level.CellToWorld(obj.Pos) + new Vector3(0, 1.3f, 0));
            return;
        }
        if (_grid == null || !_grid.IsPassable(cell, true)) return;
        Grid.SetHoverCell(cell);
        if (Busy) return;
        string? moverId = InCombat ? (View.Combat!.PlayerToAct ? View.Combat.ActiveId : null) : LeaderId;
        var mover = View.Party.FirstOrDefault(p => p.Sheet.Id == moverId);
        if (mover is null) return;
        var occupied = OccupiedCells(mover.Sheet.Id);
        var path = Pathfinder.FindPath(_grid, mover.Sheet.Pos, cell, new PathOptions { Occupied = p => occupied.Contains(p), ThroughClosedDoors = !InCombat });
        if (!path.Found || path.Cells.Count < 2) return;
        if (InCombat)
        {
            var within = path.TrimToBudget(View.Combat!.MovementLeftFt);
            if (within.Cells.Count >= 2) Grid.ShowPath(within.Cells.ToList());
        }
        else Grid.ShowPath(path.Cells.ToList());
    }

    static string Sentence(string id) => string.IsNullOrEmpty(id) ? "" : char.ToUpperInvariant(id[0]) + id[1..].Replace('_', ' ');

    // ── clicks ─────────────────────────────────────────────────────────────────────────────────────────────

    async Task OnClick(Vector2 screen)
    {
        if (Hud.World.RadialOpen) { Hud.World.CloseRadial(); return; }
        if (_targeting is not null) { await ClickTarget(); return; }
        if (_hoverActor is { } actorId)
        {
            if (IsParty(actorId)) { SelectMember(actorId); return; }
            var c = View.Creatures.FirstOrDefault(x => x.Id == actorId);
            if (c is null)
            {
                // one of the nameless: the words go through the DM, who makes them somebody
                if (View.Folk.FirstOrDefault(f => f.Id == actorId) is { } f && !InCombat)
                {
                    Hud.Composer.SetAddressee("dm");
                    Hud.Composer.FocusInput(Loc.Language == "es" ? $"Hablo con {f.Look} ({f.Who}): " : $"I speak to {f.Look} ({f.Who}): ");
                    Audio.PlaySfx("ui.click");
                }
                return;
            }
            if (InCombat && c.Attitude == "hostile") { await DefaultAttack(actorId); return; }
            if (c.HpBand is "dead" or "down") return;
            Hud.Composer.SetAddressee(actorId);
            Hud.Composer.FocusInput();
            Audio.PlaySfx("ui.click");
            return;
        }
        if (Busy) return;
        if (_hoverExit is { } exitId) { Grid.ClearPath(); await Command(s => s.UseExit(exitId)); return; }
        if (_hoverObject is { } objectId)
        {
            var obj = View.Objects.FirstOrDefault(o => o.Id == objectId);
            if (obj is null) return;
            var verbs = VerbsFor(obj);
            if (verbs.Count == 1) { await OnVerb(objectId, verbs[0].Id); return; }
            Hud.World.HidePrompt();
            Hud.World.OpenRadial(new InteractableVm(obj.Id, ShortName(obj.Name), obj.Kind, verbs, verbs[0].Id), Level!.CellToWorld(obj.Pos) + new Vector3(0, 1.0f, 0));
            return;
        }
        if (_hoverCell is { } cell)
        {
            if (InCombat && !(View.Combat!.PlayerToAct)) return;
            Grid.ClearPath();
            _cameraHeld = false;
            if (!InCombat) Rig.Recenter();
            await Command(s => s.MoveTo(cell));
        }
    }

    void OpenContext()
    {
        if (_hoverActor is { } id && !IsParty(id) && View.Creatures.FirstOrDefault(c => c.Id == id) is { } c && c.HpBand != "dead")
        {
            bool es = Loc.Language == "es";
            var verbs = new List<VerbVm> { new("talk", es ? "Hablar" : "Talk", Icons.Has("speech") ? "speech" : "info"), new("examine", es ? "Observar" : "Study", Icons.Has("eye") ? "eye" : "info") };
            if (!InCombat) verbs.Add(new VerbVm("attack", es ? "Atacar" : "Attack", Icons.Has("attack") ? "attack" : "info"));
            Hud.World.HideCreatureTip();
            Hud.World.OpenRadial(new InteractableVm(c.Id, c.Name, c.Kind, verbs, "talk"), Actors[id].GlobalPosition + new Vector3(0, 1.1f, 0));
        }
        else if (_hoverObject is { } oid && View.Objects.FirstOrDefault(o => o.Id == oid) is { } obj)
        {
            var verbs = VerbsFor(obj);
            Hud.World.HidePrompt();
            Hud.World.OpenRadial(new InteractableVm(obj.Id, ShortName(obj.Name), obj.Kind, verbs, verbs[0].Id), Level!.CellToWorld(obj.Pos) + new Vector3(0, 1.0f, 0));
        }
    }

    void SelectMember(string id)
    {
        _selectedMember = id;
        RefreshPartyBar();
        if (Actors.TryGetValue(id, out var a)) Rig.FocusOn(a.GlobalPosition);
    }

    // ── automation hooks ───────────────────────────────────────────────────────────────────────────────────

    public Task<CommandOutcome?> ScriptMove(GridPos cell) { _cameraHeld = false; Rig.Recenter(); return Command(s => s.MoveTo(cell)); }
    public Task<CommandOutcome?> ScriptExit(string exitId) => Command(s => s.UseExit(exitId));
    public Task ScriptVerb(string objectId, string verb) => OnVerb(objectId, verb);
    public void ScriptHover(Vector2 screen) { _lastMouse = screen; UpdateHover(screen); }
}
