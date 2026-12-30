using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using Dm.Core.Common;
using Dm.Core.Rules.Combat;
using Dm.Core.World.Spatial;
using DmGame.Actors;
using DmGame.UI;
using DmGame.UI.Models;
using Godot;

namespace DmGame.Game;

// Combat presentation: initiative ribbon, action bar from the engine's legal actions, movement overlay,
// target selection, reactions. The rules engine decides everything; this only asks and shows.
public partial class WorldScene
{
    List<LegalAction> _legal = new();
    string? _legalActor;
    long _legalRevision = -1;
    LegalAction? _targeting;
    string _targetSlot = "";
    /// <summary>Targets clicked so far for a spell that takes several (a creature may appear more than once for darts and rays).</summary>
    readonly List<string> _picks = new();
    TargetPreviewTip? _previewTip;
    Control? _reactionPrompt;
    string? _ringId;
    bool _wasCombat;

    public IReadOnlyList<LegalAction> LegalActions => _legal;
    public bool ReactionOpen => _reactionPrompt != null && IsInstanceValid(_reactionPrompt);
    public bool PlayerToAct => View.Combat is { PlayerToAct: true } && !Busy;

    void WireCombat()
    {
        Hud.Actions.ActionChosen += slot => _ = ChooseAction(slot);
        Hud.Actions.EndTurnRequested += () => _ = EndTurn();
        Hud.Target.Cancelled += CancelTargeting;
        Hud.Target.Confirmed += () => { if (_targeting is { } a && _picks.Count > 0) _ = Execute(a, _picks[0], null, _picks.ToList()); };
        Hud.Target.Undone += UndoPick;
        Hud.Initiative.CombatantClicked += id => { if (Actors.TryGetValue(id, out var a)) { _cameraHeld = true; Rig.FocusOn(a.GlobalPosition); } };
        Hud.Initiative.CombatantHovered += id => { };
        Hud.Log.RuleRequested += rule => OpenJournal(JournalTab.Rules, rule);
    }

    ActorHighlight TargetHighlight(string id)
    {
        if (_targeting is not null && _targeting.TargetIds.Contains(id)) return IsParty(id) ? ActorHighlight.Ally : ActorHighlight.Enemy;
        return ActorHighlight.None;
    }

    void RefreshCombatUi()
    {
        if (Hud == null) return;
        var combat = View.Combat;
        if (combat is null)
        {
            if (_wasCombat)
            {
                _wasCombat = false;
                Rig.Lift = 0f;
                CancelTargeting();
                Grid.ClearReachable();
                foreach (var id in _foeRings) Grid.ClearRing(id);
                _foeRings.Clear();
                if (Mathf.IsEqualApprox(Rig.Zoom, _fightZoom)) Rig.Zoom = _zoomBefore;   // still ours: give back the view from before
                if (_ringId != null) { Grid.ClearRing(_ringId); _ringId = null; }
                _legal = new(); _legalActor = null; _legalRevision = -1;
                _reactionPrompt?.QueueFree(); _reactionPrompt = null;
            }
            return;
        }
        FrameFight(!_wasCombat);
        Rig.Lift = 0.085f;
        _wasCombat = true;
        Hud.Initiative.SetModel(Adapters.Initiative(Packs, View));
        if (_ringId != combat.ActiveId)
        {
            if (_ringId != null) Grid.ClearRing(_ringId);
            _ringId = combat.ActiveId;
            if (Actors.TryGetValue(combat.ActiveId, out var active))
                Grid.SetRing(combat.ActiveId, active, active.GlobalPosition, 0.85f, IsParty(combat.ActiveId) ? new Color(0.95f, 0.8f, 0.4f) : new Color(0.9f, 0.3f, 0.25f));
        }
        RingFoes(combat.ActiveId);
        CloseCamp();
        bool mine = combat.PlayerToAct && !Busy && combat.Reaction is null;
        if (mine && (_legalRevision != View.Revision || _legalActor != combat.ActiveId)) { _ = LoadLegal(View.Revision); }
        ShowActionBar();
        ShowReachable();
        if (combat.Reaction is not null && _reactionPrompt == null && !Busy) ShowReaction();
    }

    readonly HashSet<string> _foeRings = new();
    float _zoomBefore, _fightZoom = -1f;
    ulong _surrenderUntil;

    /// <summary>Every standing foe keeps a thin red ring: bone on snow or a rat in the grass must still be found at a glance.</summary>
    void RingFoes(string activeId)
    {
        var foes = View.Creatures.Where(c => c.InCombat && c.Attitude == "hostile" && c.HpBand is not ("down" or "dead") && c.Id != activeId).Select(c => c.Id).ToHashSet();
        foreach (var id in _foeRings.Where(i => !foes.Contains(i)).ToList()) { _foeRings.Remove(id); if (id != activeId) Grid.ClearRing(id); }
        foreach (var id in foes)
            if (Actors.TryGetValue(id, out var a) && _foeRings.Add(id)) Grid.SetRing(id, a, a.GlobalPosition, Mathf.Clamp(a.Height * 0.42f, 0.55f, 1.2f), new Color(0.85f, 0.16f, 0.12f));
    }

    /// <summary>Brings the camera in to the size of the fight. The player's own zoom wins: once they turn the wheel it is left alone.</summary>
    void FrameFight(bool starting)
    {
        if (starting) _zoomBefore = _fightZoom = Rig.Zoom;
        else if (!Mathf.IsEqualApprox(Rig.Zoom, _fightZoom)) return;
        var at = View.Creatures.Where(c => c.InCombat && c.HpBand is not ("down" or "dead")).Select(c => c.Id).Concat(View.Party.Select(p => p.Sheet.Id))
            .Where(Actors.ContainsKey).Select(id => Actors[id].GlobalPosition).ToList();
        if (at.Count < 2) return;
        float spread = at.Max(a => at.Max(b => a.DistanceTo(b)));
        _fightZoom = Rig.Zoom = Mathf.Min(_zoomBefore, Rig.ZoomFor(Mathf.Max(14f, (spread + 2.5f) / 0.36f)));
    }

    void ShowActionBar()
    {
        if (View.Combat is null) return;
        bool mine = View.Combat.PlayerToAct && _legalRevision == View.Revision;
        try { Hud.Actions.SetModel(Adapters.ActionBar(Host.Session, View, mine ? _legal : new List<LegalAction>(), _targetSlot, DmThinking)); }
        catch (Exception e) { GD.PushError("[game] action bar: " + e.Message); }
    }

    async Task LoadLegal(long revision)
    {
        var (actor, legal) = await Host.Run(s => (s.ActorToCommand(), s.GetLegalActions()));
        if (View.Revision != revision || View.Combat is null) return;
        _legalActor = actor; _legal = legal; _legalRevision = revision;
        ShowActionBar();
        ShowReachable();
        if (App.Settings.Vm.AutoEndTurn && PlayerToAct && View.Combat.ActionUsed && View.Combat.MovementLeftFt < 5 && !legal.Any(a => a.Cost is "bonus" or "attack" && a.Type != CommandType.EndTurn))
            _ = EndTurn();
    }

    void ShowReachable()
    {
        if (View.Combat is not { PlayerToAct: true } combat || Busy || _grid == null || _targeting is not null) { Grid.ClearReachable(); return; }
        var me = View.Party.FirstOrDefault(p => p.Sheet.Id == combat.ActiveId);
        if (me is null || combat.MovementLeftFt < 5) { Grid.ClearReachable(); return; }
        var occupied = OccupiedCells(me.Sheet.Id);
        var reach = Pathfinder.ReachableCells(_grid, me.Sheet.Pos, combat.MovementLeftFt, new PathOptions { Occupied = p => occupied.Contains(p) });
        Grid.ShowReachable(reach.Keys.Where(c => c != me.Sheet.Pos && CellExplored(c)).ToList());
    }

    LegalAction? SlotAction(string slotId) =>
        slotId.Length > 1 && slotId[0] == 'a' && int.TryParse(slotId[1..], out int i) && i >= 0 && i < _legal.Count ? _legal[i] : null;

    async Task ChooseAction(string slotId)
    {
        if (!PlayerToAct || _legalActor is null) return;
        var action = SlotAction(slotId);
        if (action is null) return;
        if (_targetSlot == slotId) { CancelTargeting(); return; }
        CancelTargeting();
        if (action.Type == CommandType.Surrender && Time.GetTicksMsec() > _surrenderUntil)
        {
            bool es = Loc.Language == "es";
            _surrenderUntil = Time.GetTicksMsec() + 5000;
            Hud.Toasts.Push(new ToastVm(ToastKind.Info, es ? "¿Rendirse?" : "Surrender?", es ? "El combate acaba en derrota. Púlsalo otra vez para confirmarlo." : "The fight ends in defeat. Press it again to confirm."));
            return;
        }
        _surrenderUntil = 0;
        bool needsTarget = action.TargetIds.Count > 0 && !(action.TargetIds.Count == 1 && action.TargetIds[0] == _legalActor);
        if (!needsTarget && !action.NeedsPoint)
        {
            string? self = action.TargetIds.Count == 1 ? action.TargetIds[0] : null;
            await Execute(action, self, null);
            return;
        }
        _targeting = action; _targetSlot = slotId; _picks.Clear();
        Hud.BeginTargeting(TargetPromptNow());
        foreach (var id in action.TargetIds) if (Actors.TryGetValue(id, out var a)) a.SetHighlight(TargetHighlight(id));
        Grid.ClearReachable();
        ShowActionBar();
    }

    bool MayRepeat(LegalAction action) => action.SpellId is { } id && Packs.Rules.Spells.TryGetValue(id, out var sp) && sp.Targeting?.AllowRepeat == true;

    /// <summary>How many clicks the action takes: every dart, or as many different creatures as there are.</summary>
    int PicksWanted(LegalAction action) => action.Type != CommandType.Magic ? 1 : MayRepeat(action) ? Math.Max(1, action.MaxTargets) : Math.Max(1, Math.Min(action.MaxTargets, action.TargetIds.Count));

    TargetPromptVm TargetPromptNow()
    {
        string picks = string.Join(", ", _picks.GroupBy(x => x).Select(g => (Actors.TryGetValue(g.Key, out var a) ? a.DisplayName : g.Key) + (g.Count() > 1 ? $" ×{g.Count()}" : "")));
        return Adapters.TargetPrompt(Host.Session.Packs, _targeting!, _targetSlot, PicksWanted(_targeting!)) with { Chosen = _picks.Count, Picks = picks };
    }

    void UndoPick()
    {
        if (_targeting is null || _picks.Count == 0) return;
        _picks.RemoveAt(_picks.Count - 1);
        Audio.PlaySfx("ui.cancel");
        Hud.Target.SetModel(TargetPromptNow());
    }

    public void CancelTargeting()
    {
        if (_targeting is null) return;
        var old = _targeting;
        _targeting = null; _targetSlot = ""; _picks.Clear();
        foreach (var id in old.TargetIds) if (Actors.TryGetValue(id, out var a)) a.SetHighlight(ActorHighlight.None);
        Hud.EndTargeting();
        HideTargetPreview();
        Grid.SetHoverCell(null);
        if (InCombat) { ShowActionBar(); ShowReachable(); }
    }

    void ShowTargetPreview(string targetId)
    {
        if (_targeting is null || _legalActor is null || !_targeting.TargetIds.Contains(targetId)) return;
        TargetPreviewVm? vm = null;
        try { vm = Adapters.TargetPreview(Host.Session, View, _targeting, _legalActor, targetId); } catch (Exception e) { GD.Print("[game] preview: " + e.Message); }
        if (vm is null || !Actors.TryGetValue(targetId, out var a)) return;
        if (_previewTip == null) { _previewTip = new TargetPreviewTip(); Hud.AddChild(_previewTip); }
        _previewTip.Visible = true;
        _previewTip.SetModel(vm);
        _previewTip.PlaceNear(Rig.Camera.UnprojectPosition(a.AimPoint));
    }

    void HideTargetPreview() { if (_previewTip != null) _previewTip.Visible = false; }

    async Task ClickTarget()
    {
        var action = _targeting;
        if (action is null) return;
        if (action.NeedsPoint)
        {
            if (_hoverCell is { } cell) await Execute(action, null, cell);
            else if (_hoverActor is { } onActor && Actors.TryGetValue(onActor, out var a)) await Execute(action, null, a.Cell);
            return;
        }
        if (_hoverActor is { } id && action.TargetIds.Contains(id) && (MayRepeat(action) || !_picks.Contains(id)))
        {
            _picks.Add(id);
            if (_picks.Count >= PicksWanted(action)) { await Execute(action, _picks[0], null, _picks.ToList()); return; }
            Audio.PlaySfx("ui.click");
            Hud.Target.SetModel(TargetPromptNow());
        }
        else Audio.PlaySfx("ui.error");
    }

    async Task DefaultAttack(string targetId)
    {
        if (!PlayerToAct || _legalActor is null) return;
        var attack = _legal.FirstOrDefault(a => a.Type == CommandType.Attack && a.TargetIds.Contains(targetId));
        if (attack is null) { SystemLine(Loc.Language == "es" ? "Fuera de alcance: acércate o elige otra acción." : "Out of reach: move closer or pick another action.", "info"); return; }
        await Execute(attack, targetId, null);
    }

    async Task Execute(LegalAction action, string? targetId, GridPos? point, List<string>? picks = null)
    {
        string actor = _legalActor!;
        var cmd = action.ToCommand(actor, targetId);
        if (point is { } p) cmd.Point = p;
        if (targetId is not null && action.Type == CommandType.Magic)
        {
            var targets = new List<string> { targetId };
            bool repeat = MayRepeat(action);
            if (picks is { Count: > 0 })
            {
                targets = picks;
                if (repeat) while (targets.Count < action.MaxTargets) targets.Add(targets[^1]);   // cast early: the darts left follow the last one
            }
            // no picks (scripts, single click paths): all darts at the target, or the nearest others
            else if (repeat) for (int i = 1; i < action.MaxTargets; i++) targets.Add(targetId);
            else if (action.MaxTargets > 1 && Actors.TryGetValue(targetId, out var first))
                targets.AddRange(action.TargetIds.Where(t => t != targetId && Actors.ContainsKey(t)).OrderBy(t => Actors[t].GlobalPosition.DistanceTo(first.GlobalPosition)).Take(action.MaxTargets - 1));
            cmd.TargetIds = targets;
        }
        if (action.SlotLevels.Count > 0) cmd.SlotLevel = action.SlotLevels[0];
        CancelTargeting();
        Grid.ClearReachable(); Grid.ClearPath();
        await Command(s => s.ExecuteCombat(cmd));
    }

    public async Task EndTurn()
    {
        if (!PlayerToAct) return;
        CancelTargeting();
        Grid.ClearReachable(); Grid.ClearPath();
        await Command(s => s.EndTurn());
    }

    void ShowReaction()
    {
        ReactionPromptVm? vm = null;
        try { vm = Adapters.Reaction(Host.Session, View); } catch (Exception e) { GD.Print("[game] reaction: " + e.Message); }
        if (vm is null) return;
        var prompt = new DmGame.UI.ReactionPrompt();
        prompt.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        prompt.GrowHorizontal = Control.GrowDirection.Both; prompt.GrowVertical = Control.GrowDirection.End;
        prompt.OffsetTop = prompt.OffsetBottom = 132;   // under the initiative ribbon
        Hud.ShowModal(prompt);
        prompt.SetModel(vm);
        _reactionPrompt = prompt;
        GD.Print($"[game] reaction offered: {vm.Title}");
        Audio.PlaySfx("ui.message");
        prompt.Answered += (id, accept) =>
        {
            GD.Print($"[game] reaction {id} answered: {accept}");
            prompt.QueueFree();
            _reactionPrompt = null;
            _ = Command(s => accept ? s.AnswerReaction(id) : s.AnswerReaction((string?)null));
        };
    }

    // ── automation hooks ───────────────────────────────────────────────────────────────────────────────────

    /// <summary>Picks the first legal action whose label contains <paramref name="label"/> and (optionally) aims it.</summary>
    public async Task<bool> ScriptAct(string label, string? targetId, bool targetingOnly = false)
    {
        for (int i = 0; i < 100 && (_legalRevision != View.Revision || Busy); i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        int index = _legal.FindIndex(a => a.Label.Contains(label, StringComparison.OrdinalIgnoreCase) && a.Type is not (CommandType.Move or CommandType.EndTurn or CommandType.Surrender) && (label != "" || a.Type == CommandType.Attack && a.TargetIds.Count > 0));
        if (index < 0) { GD.Print($"[auto] no legal action matching '{label}' among: {string.Join(", ", _legal.Select(a => a.Label))}"); return false; }
        var action = _legal[index];
        targetId ??= action.TargetIds.OrderBy(t => Actors.TryGetValue(t, out var a) && Actors.TryGetValue(_legalActor ?? "", out var me) ? a.GlobalPosition.DistanceTo(me.GlobalPosition) : 99f).FirstOrDefault();
        if (targetingOnly) { await ChooseAction("a" + index); if (targetId != null) { _hoverActor = targetId; ShowTargetPreview(targetId); } return true; }
        GridPos? point = action.NeedsPoint && View.Creatures.Where(c => c.Attitude == "hostile").Select(c => (GridPos?)c.Pos).FirstOrDefault() is { } foe ? foe : null;
        await Execute(action, action.TargetIds.Count > 0 ? targetId : null, point);
        return true;
    }
}
