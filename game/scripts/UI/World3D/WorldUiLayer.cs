using System;
using System.Collections.Generic;
using DmGame.UI.Models;
using Godot;

namespace DmGame.UI;

/// <summary>A widget pinned to a 3D point: the layer hands it the projected screen point each frame.</summary>
public interface IWorldAnchored
{
    /// <summary>Position yourself for an anchor projected to <paramref name="point"/> (canvas px); stay inside <paramref name="screen"/>.</summary>
    void PlaceAt(Vector2 point, Vector2 screen);
}

/// <summary>
/// Full-rect, mouse-transparent layer for everything that floats over the 3D world: nameplates, speech bubbles,
/// the interact prompt, the context radial and the creature hover tip. The host gives world positions (or nodes to
/// follow) and visibility; the layer projects them through the active <see cref="Camera3D"/> every frame, hides
/// what is behind the camera, fades nameplates with distance, and never queries physics.
/// </summary>
public partial class WorldUiLayer : Control
{
    /// <summary>A verb of the context radial was chosen: (targetId, verbId).</summary>
    public event Action<string, string>? VerbChosen;
    /// <summary>"…or describe what you do": the host focuses the composer with this target as context.</summary>
    public event Action<string>? DescribeRequested;
    public event Action? RadialDismissed;
    /// <summary>A speaker's bubble (and queue) finished.</summary>
    public event Action<string>? SpeechFinished;

    /// <summary>Camera used for projection; null = the viewport's current 3D camera.</summary>
    public Camera3D? Camera { get; set; }
    /// <summary>Nameplates start fading at this distance (m) and are gone at <see cref="NameplateFadeEnd"/>.</summary>
    public float NameplateFadeStart { get; set; } = 30f;
    public float NameplateFadeEnd { get; set; } = 42f;

    sealed class Anchor
    {
        public Control View = null!;
        public Vector3 Pos;
        public Node3D? Follow;
        public Vector3 Offset;
        public float HostAlpha = 1f;
        public bool DistanceFade;
    }

    readonly Dictionary<string, Anchor> _plates = new();
    readonly Dictionary<string, Anchor> _bubbles = new();
    readonly Dictionary<string, Queue<SpeechBubbleVm>> _speechQueue = new();
    Anchor? _prompt, _radial, _tip;
    readonly Control _plateRoot, _bubbleRoot, _topRoot;

    public WorldUiLayer()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _plateRoot = Sub(); _bubbleRoot = Sub(); _topRoot = Sub();
    }

    Control Sub()
    {
        var c = new Control { MouseFilter = MouseFilterEnum.Ignore };
        c.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(c);
        return c;
    }

    // ── Nameplates ─────────────────────────────────────────────────────────────────────────────────────────
    /// <summary>Create or update the nameplate <c>vm.Id</c> at a world position (feet-to-head offset is the host's business).</summary>
    public Nameplate UpsertNameplate(NameplateVm vm, Vector3 worldPos)
    {
        if (!_plates.TryGetValue(vm.Id, out var a))
        {
            var plate = new Nameplate();
            _plateRoot.AddChild(plate);
            a = new Anchor { View = plate, DistanceFade = true };
            _plates[vm.Id] = a;
            Motion.FadeIn(plate, Motion.Normal);
        }
        a.Pos = worldPos;
        ((Nameplate)a.View).SetModel(vm);
        return (Nameplate)a.View;
    }

    /// <summary>Make a nameplate follow a node (plus offset) instead of a fixed point.</summary>
    public void FollowNameplate(string id, Node3D node, Vector3 offset)
    {
        if (_plates.TryGetValue(id, out var a)) { a.Follow = node; a.Offset = offset; }
    }

    public void MoveNameplate(string id, Vector3 worldPos) { if (_plates.TryGetValue(id, out var a)) { a.Follow = null; a.Pos = worldPos; } }
    /// <summary>Host-driven visibility (occlusion, fog of war): 0 hides, 1 shows; multiplied with the distance fade.</summary>
    public void SetNameplateFade(string id, float alpha) { if (_plates.TryGetValue(id, out var a)) a.HostAlpha = Mathf.Clamp(alpha, 0, 1); }

    public void RemoveNameplate(string id)
    {
        if (!_plates.Remove(id, out var a)) return;
        a.View.QueueFree();
    }

    public void ClearNameplates()
    {
        foreach (var a in _plates.Values) a.View.QueueFree();
        _plates.Clear();
    }

    // ── Speech ─────────────────────────────────────────────────────────────────────────────────────────────
    /// <summary>
    /// Show a bubble over a speaker. If that speaker already has one, the new line queues behind it (a Thinking
    /// bubble is replaced at once). <paramref name="follow"/> keeps it attached to a moving node.
    /// </summary>
    public void Say(SpeechBubbleVm vm, Vector3 worldPos, Node3D? follow = null, Vector3 followOffset = default)
    {
        if (_bubbles.TryGetValue(vm.SpeakerId, out var cur))
        {
            cur.Pos = worldPos; cur.Follow = follow; cur.Offset = followOffset;
            var bubble = (SpeechBubble)cur.View;
            if (bubble.Model.Kind == BubbleKind.Thinking) { bubble.Dismiss(); _bubbles.Remove(vm.SpeakerId); }
            else
            {
                if (!_speechQueue.TryGetValue(vm.SpeakerId, out var q)) _speechQueue[vm.SpeakerId] = q = new Queue<SpeechBubbleVm>();
                q.Enqueue(vm);
                bubble.Hurry();
                return;
            }
        }
        // One voice at a time: while somebody else is speaking, the line waits its turn (and the current one hurries).
        bool busy = false;
        foreach (var (id, other) in _bubbles)
            if (id != vm.SpeakerId && IsInstanceValid(other.View) && other.View is SpeechBubble sb && sb.Model.Kind != BubbleKind.Thinking) { busy = true; sb.Hurry(); }
        if (busy || _waiting.Count > 0) { _waiting.Enqueue((vm, worldPos, follow, followOffset)); return; }
        Spawn(vm, worldPos, follow, followOffset);
    }

    readonly Queue<(SpeechBubbleVm Vm, Vector3 Pos, Node3D? Follow, Vector3 Offset)> _waiting = new();
    /// <summary>True while a bubble is up or lines are waiting.</summary>
    public bool Speaking => _bubbles.Count > 0 || _waiting.Count > 0;

    void NextWaiting()
    {
        while (_waiting.Count > 0)
        {
            foreach (var other in _bubbles.Values) if (other.View is SpeechBubble { Model.Kind: not BubbleKind.Thinking }) return;
            var (vm, pos, follow, offset) = _waiting.Dequeue();
            if (follow != null && !IsInstanceValid(follow)) follow = null;
            if (_bubbles.ContainsKey(vm.SpeakerId)) { Say(vm, pos, follow, offset); return; }
            Spawn(vm, pos, follow, offset);
            if (_waiting.Count > 0) ((SpeechBubble)_bubbles[vm.SpeakerId].View).Hurry();
        }
    }

    void Spawn(SpeechBubbleVm vm, Vector3 pos, Node3D? follow, Vector3 offset)
    {
        var b = new SpeechBubble(vm);
        _bubbleRoot.AddChild(b);
        var a = new Anchor { View = b, Pos = pos, Follow = follow, Offset = offset };
        _bubbles[vm.SpeakerId] = a;
        b.Finished += () =>
        {
            if (_bubbles.TryGetValue(vm.SpeakerId, out var mine) && mine == a) _bubbles.Remove(vm.SpeakerId);
            if (_speechQueue.TryGetValue(vm.SpeakerId, out var q) && q.Count > 0) Spawn(q.Dequeue(), a.Pos, a.Follow, a.Offset);
            else { _speechQueue.Remove(vm.SpeakerId); SpeechFinished?.Invoke(vm.SpeakerId); NextWaiting(); }
        };
        Project(a, _plates.GetValueOrDefault(vm.SpeakerId));
    }

    /// <summary>Remove a speaker's bubble and queue (null = everyone's).</summary>
    public void ClearSpeech(string? speakerId = null)
    {
        if (speakerId == null) _waiting.Clear();
        foreach (var id in new List<string>(_bubbles.Keys))
        {
            if (speakerId != null && id != speakerId) continue;
            _speechQueue.Remove(id);
            ((SpeechBubble)_bubbles[id].View).Dismiss();
            _bubbles.Remove(id);
        }
    }

    // ── Prompt, radial, creature tip ───────────────────────────────────────────────────────────────────────
    /// <summary>Small "what a click does" prompt under a hovered object.</summary>
    public void ShowPrompt(InteractableVm vm, Vector3 worldPos)
    {
        if (_prompt?.View is InteractPrompt p && p.TargetId == vm.Id) { _prompt.Pos = worldPos; p.SetModel(vm); return; }
        HidePrompt();
        var view = new InteractPrompt();
        view.SetModel(vm);
        _topRoot.AddChild(view);
        _prompt = new Anchor { View = view, Pos = worldPos };
        Motion.FadeIn(view, Motion.Fast);
        Project(_prompt);
    }

    public void HidePrompt() { _prompt?.View.QueueFree(); _prompt = null; }

    /// <summary>Open the context radial on an object. Only one is open at a time.</summary>
    public ContextRadial OpenRadial(InteractableVm vm, Vector3 worldPos)
    {
        CloseRadial();
        HidePrompt();
        var r = new ContextRadial(vm);
        r.VerbChosen += (t, v) => { VerbChosen?.Invoke(t, v); CloseRadial(); };
        r.DescribeRequested += t => { DescribeRequested?.Invoke(t); CloseRadial(); };
        r.Dismissed += () => { RadialDismissed?.Invoke(); CloseRadial(); };
        _topRoot.AddChild(r);
        _radial = new Anchor { View = r, Pos = worldPos };
        Project(_radial);
        return r;
    }

    public void CloseRadial()
    {
        if (_radial == null) return;
        var v = _radial.View; _radial = null;
        if (IsInstanceValid(v)) Motion.FadeOut(v, Motion.Fast, thenFree: true);
    }

    public bool RadialOpen => _radial != null;

    public void ShowCreatureTip(CreatureTipVm vm, Vector3 worldPos)
    {
        if (_tip?.View is CreatureHoverTip t && t.CreatureId == vm.Id) { _tip.Pos = worldPos; t.SetModel(vm); return; }
        HideCreatureTip();
        var view = new CreatureHoverTip();
        view.SetModel(vm);
        _topRoot.AddChild(view);
        _tip = new Anchor { View = view, Pos = worldPos };
        Motion.FadeIn(view, Motion.Fast);
        Project(_tip);
    }

    public void HideCreatureTip() { _tip?.View.QueueFree(); _tip = null; }

    // ── Projection ─────────────────────────────────────────────────────────────────────────────────────────
    public override void _Process(double delta)
    {
        foreach (var a in _plates.Values) Project(a);
        SpreadPlates();
        foreach (var (id, a) in _bubbles) Project(a, _plates.GetValueOrDefault(id));
        if (_prompt != null) Project(_prompt);
        if (_radial != null) Project(_radial);
        if (_tip != null) Project(_tip);
    }

    readonly List<Control> _spread = new();

    /// <summary>Names never print over each other: the one lower on the screen (nearer) stays, the one behind it moves up.</summary>
    void SpreadPlates()
    {
        _spread.Clear();
        foreach (var a in _plates.Values) if (IsInstanceValid(a.View) && a.View.Visible) _spread.Add(a.View);
        _spread.Sort((p, q) => p.Position.Y != q.Position.Y ? q.Position.Y.CompareTo(p.Position.Y) : p.GetIndex().CompareTo(q.GetIndex()));
        for (int i = 1; i < _spread.Count; i++)
            for (int guard = 0; guard < i; guard++)
            {
                var r = new Rect2(_spread[i].Position, _spread[i].Size).GrowIndividual(-12, 0, -12, 0);   // the sides are empty margin
                int hit = _spread.FindIndex(0, i, o => r.Intersects(new Rect2(o.Position, o.Size).GrowIndividual(-12, 0, -12, 0)));
                if (hit < 0) break;
                _spread[i].Position = new Vector2(_spread[i].Position.X, _spread[hit].Position.Y - _spread[i].Size.Y);
            }
    }

    void Project(Anchor a, Anchor? above = null)
    {
        if (!IsInsideTree() || !IsInstanceValid(a.View)) return;
        var cam = Camera ?? GetViewport().GetCamera3D();
        if (cam == null) return;
        if (a.Follow != null && IsInstanceValid(a.Follow) && a.Follow.IsInsideTree()) a.Pos = a.Follow.GlobalPosition + a.Offset;
        bool behind = cam.IsPositionBehind(a.Pos);
        float alpha = a.HostAlpha;
        if (a.DistanceFade)
        {
            float d = cam.GlobalPosition.DistanceTo(a.Pos);
            alpha *= 1f - Mathf.Clamp((d - NameplateFadeStart) / Mathf.Max(0.01f, NameplateFadeEnd - NameplateFadeStart), 0, 1);
            a.View.SelfModulate = new Color(1, 1, 1, alpha);
        }
        a.View.Visible = !behind && alpha > 0.01f;
        if (behind) return;
        var point = cam.UnprojectPosition(a.Pos);
        // the name of somebody out of the picture would pile up at the edge and point at nothing
        if (a.View is Nameplate && (point.X < -20 || point.X > Size.X + 20 || point.Y < 0 || point.Y > Size.Y + 40)) { a.View.Visible = false; return; }
        // a bubble sits on top of its speaker's nameplate instead of covering it
        if (above != null && IsInstanceValid(above.View) && above.View.Visible)
            point = new Vector2(above.View.Position.X + above.View.Size.X / 2f, Mathf.Min(point.Y, above.View.Position.Y + 1));
        if (a.View is IWorldAnchored w) w.PlaceAt(point, Size);
    }
}
