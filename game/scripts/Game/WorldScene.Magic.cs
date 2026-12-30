using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Campaign;
using Dm.Core.Common;
using DmGame.Actors;
using DmGame.Actors.Vfx;
using Godot;

namespace DmGame.Game;

/// <summary>What spells leave standing in the world (a spectral weapon, a beam, a storm, a pack), and bodies that change shape.</summary>
public partial class WorldScene
{
    sealed class Summoned { public Node3D Holder = null!; public VfxHandle Fx = null!; public GridPos Pos; public string Kind = ""; }

    readonly Dictionary<string, Summoned> _summoned = new();

    static string EffectOf(string kind) => kind switch { "call_lightning" => "storm_cloud", "conjure_animals" => "spirit_pack", _ => VfxLibrary.EffectIds.Contains(kind) ? kind : "spiritual_weapon" };

    public void Summon(string owner, string kind, GridPos pos)
    {
        string key = owner + ":" + kind;
        if (Level == null || _summoned.TryGetValue(key, out var there) && IsInstanceValid(there.Holder)) return;
        var holder = new Node3D { Name = "Summon_" + kind };
        _actorRoot.AddChild(holder);
        holder.GlobalPosition = Level.CellToWorld(pos);
        var fx = VfxLibrary.Play(_actorRoot, EffectOf(kind), new VfxParams { Origin = holder.GlobalPosition, Target = holder.GlobalPosition, Follow = holder, Duration = 1e9f });
        _summoned[key] = new Summoned { Holder = holder, Fx = fx, Pos = pos, Kind = kind };
    }

    public async Task MoveSummon(string owner, string kind, GridPos to)
    {
        Summon(owner, kind, to);
        if (!_summoned.TryGetValue(owner + ":" + kind, out var s) || s.Pos == to || Level == null) return;
        s.Pos = to;
        var goal = Level.CellToWorld(to);
        float seconds = Mathf.Clamp(s.Holder.GlobalPosition.DistanceTo(goal) / 9f, 0.25f, 0.9f);
        var tween = s.Holder.CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(s.Holder, "global_position", goal, seconds);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    /// <summary>The blow itself, on the spot where it stands.</summary>
    public void SummonStrikes(string owner, string kind, GridPos pos, ActorView? target)
    {
        if (Level == null) return;
        var at = Level.CellToWorld(pos);
        var p = new VfxParams { Origin = at, Target = target?.GlobalPosition ?? at, CameraShake = a => Rig.Shake(a), OriginHeight = 1.2f, TargetHeight = (target?.Height ?? 1.7f) * 0.6f };
        switch (kind)
        {
            case "call_lightning": VfxLibrary.Play(_actorRoot, "lightning_strike", p with { Target = at }); break;
            case "moonbeam": VfxLibrary.Play(_actorRoot, "sacred_flame", p with { Target = at, Color = new Color(0.62f, 0.78f, 1f), Scale = 1.5f }); break;
            case "flaming_sphere": VfxLibrary.Play(_actorRoot, "fire_bolt", p); break;
            default: VfxLibrary.Play(_actorRoot, "melee_slash", p with { Color = kind == "conjure_animals" ? new Color(0.5f, 0.9f, 0.75f) : new Color(0.4f, 0.85f, 1f) }); break;
        }
    }

    public void EndSummon(string owner, string kind)
    {
        if (!_summoned.Remove(owner + ":" + kind, out var s)) return;
        s.Fx.Stop();
        if (IsInstanceValid(s.Holder)) s.Holder.GetTree().CreateTimer(2.5).Timeout += () => { if (IsInstanceValid(s.Holder)) s.Holder.QueueFree(); };
    }

    void SyncSummons(SceneView v)
    {
        var wanted = v.Summons.ToDictionary(s => s.OwnerId + ":" + s.Kind);
        foreach (var (key, s) in _summoned.Where(x => !wanted.ContainsKey(x.Key)).ToList()) EndSummon(key[..^(s.Kind.Length + 1)], s.Kind);
        foreach (var s in v.Summons)
        {
            Summon(s.OwnerId, s.Kind, s.Pos);
            if (_summoned[s.OwnerId + ":" + s.Kind] is { } there && there.Pos != s.Pos && Level != null) { there.Pos = s.Pos; there.Holder.GlobalPosition = Level.CellToWorld(s.Pos); }
        }
    }

    void ClearSummons()
    {
        foreach (var s in _summoned.Values) { s.Fx.Stop(); if (IsInstanceValid(s.Holder)) s.Holder.QueueFree(); }
        _summoned.Clear();
    }

    /// <summary>Another body where this one stood: leaves whirl, and it is a wolf.</summary>
    public async Task ChangeShape(string id, string kind)
    {
        if (!Actors.TryGetValue(id, out var a) || _actorKind.GetValueOrDefault(id) == kind) return;
        var changed = new TaskCompletionSource();
        Rig.FocusOn(a.GlobalPosition, 0.3f);
        VfxLibrary.Play(_actorRoot, "shapeshift", new VfxParams { Origin = a.GlobalPosition, Target = a.GlobalPosition, OnImpact = () => { Reshape(id, kind); changed.TrySetResult(); } });
        await changed.Task;
    }

    void Reshape(string id, string kind)
    {
        if (!Actors.TryGetValue(id, out var a)) return;
        _actorKind[id] = kind;
        _actorConditions.Remove(id);
        string name = View.Party.Find(p => p.Sheet.Id == id)?.Sheet.Name ?? a.DisplayName;
        try { a.ConfigureKind(kind, SeedOf(id), name); }
        catch (Exception e) { GD.Print($"[game] actor {id} could not change into '{kind}': {e.Message}"); }
        App.RequestPortrait(Adapters.PortraitKey(id), kind, SeedOf(id), PortraitMood.Friendly);
    }
}
