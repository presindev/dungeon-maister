using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dm.Core.Common;
using Godot;

namespace DmGame.Actors;

public enum ActorHighlight { None, Hover, Selected, Enemy, Ally }
public enum AttackKind { Melee, Ranged, Spell, Unarmed }

/// <summary>
/// The one node the game layer drives for any creature on the board. Forward is -Z (Godot convention).
/// It never decides rules: every method is a presentation request, and the awaitable ones complete when the
/// animation has finished so the caller can sequence engine events.
/// </summary>
public partial class ActorView : Node3D
{
    /// <summary>Metres per grid cell (5 ft).</summary>
    public const float CellSize = 2.0f;
    /// <summary>Grid → world mapping; the level view may replace it (e.g. to add terrain height).</summary>
    public static Func<GridPos, Vector3> CellToWorld = c => new Vector3((c.X + 0.5f) * CellSize, 0, (c.Y + 0.5f) * CellSize);
    /// <summary>Optional glue to the VFX library: (caster, spell or effect id, target point, onImpact) → seconds until impact.</summary>
    public static Func<ActorView, string, Vector3, Action?, float>? SpellVfx;

    public string DisplayName { get; private set; } = "";
    public ActorLook? Look { get; private set; }
    public string CreatureKind { get; private set; } = "";
    public CharacterRig? Character { get; private set; }
    public CreatureRig? Creature { get; private set; }
    public IActorAnimator Animator { get; private set; } = null!;
    /// <summary>Anchor above the head for speech bubbles, name plates and floating numbers.</summary>
    public Marker3D BubbleAnchor { get; private set; } = null!;
    /// <summary>Chest-height point: where projectiles should land.</summary>
    public Vector3 AimPoint => GlobalPosition + new Vector3(0, Height * 0.62f, 0);
    public float Height { get; private set; } = 1.8f;
    public float Radius { get; private set; } = 0.4f;
    public GridPos Cell { get; private set; }
    public bool IsDead { get; private set; }
    public bool IsProne { get; private set; }
    public bool IsMoving => _move != null;
    public bool InCombat { get => _inCombat; set { _inCombat = value; SeeToWeapons(); RefreshBase(); } }
    /// <summary>Among people, with nothing to fear: weapons hang at the belt until a fight starts.</summary>
    public bool AtEase { get => _atEase; set { if (_atEase == value) return; _atEase = value; SeeToWeapons(); } }
    bool _atEase;
    void SeeToWeapons() { if (Character != null) CharacterFactory.Stow(Character, _atEase && !_inCombat); }
    public bool Wounded { get => _wounded; set { _wounded = value; RefreshBase(); } }
    public string LastSaid { get; private set; } = "";

    /// <summary>Fired on every footfall while moving (world position, move kind) — hook audio/dust here.</summary>
    public event Action<Vector3, MoveKind>? Footstep;
    /// <summary>Fired by <see cref="Say"/>; UI attaches a bubble to <see cref="BubbleAnchor"/>.</summary>
    public event Action<ActorView, string>? Said;

    Node3D _model = null!;       // rotated 180° so +Z-facing art faces -Z
    Node3D _sway = null!;        // procedural offsets (shiver, dodge, recoil)
    bool _inCombat, _wounded, _stealth, _talking, _sitting;
    readonly Dictionary<string, ActorConditions.Effect> _conditions = new();
    readonly Dictionary<MeshInstance3D, (Material? over, Material?[] surf)> _ghostBackup = new();
    ActorHighlight _highlight;
    MoveState? _move;
    float _yaw, _targetYaw;
    bool _turning;
    double _clock;
    Tween? _overlayTween, _swayTween, _fadeTween;
    Color _condOverlay;
    float _fade = 1f;

    sealed class MoveState
    {
        public List<Vector3> Pts = new();
        public List<float> Cum = new();
        public float Dist, Total, Speed, StepLen, NextStep;
        public MoveKind Kind;
        public TaskCompletionSource Tcs = new();
    }

    public override void _Ready() => EnsureNodes();

    void EnsureNodes()
    {
        if (_sway != null) return;
        _sway = new Node3D { Name = "Sway" };
        AddChild(_sway);
        _model = new Node3D { Name = "Model", Rotation = new Vector3(0, Mathf.Pi, 0) };
        _sway.AddChild(_model);
        BubbleAnchor = new Marker3D { Name = "BubbleAnchor" };
        AddChild(BubbleAnchor);
    }

    // ------------------------------------------------------------------ configuration

    /// <summary>Builds (or rebuilds) the actor from a look.</summary>
    public void Configure(ActorLook look, string displayName)
    {
        Reset();
        Look = look; DisplayName = displayName; CreatureKind = "";
        Character = CharacterFactory.Build(look);
        _model.AddChild(Character.Root);
        SeeToWeapons();
        Animator = ActorAnimator.Attach(Character);
        Height = Character.HeadHeight;
        Radius = 0.36f * look.Scale * Mathf.Max(look.TorsoWidth, 1f);
        Finish();
    }

    /// <summary>Builds (or rebuilds) the actor as a creature kind from <see cref="CreatureFactory.Defs"/>.</summary>
    public void Configure(string creatureKind, string displayName)
    {
        Reset();
        Look = null; DisplayName = displayName; CreatureKind = creatureKind;
        Creature = CreatureFactory.Build(creatureKind);
        _model.AddChild(Creature.Root);
        Animator = CreatureAnimator.Attach(Creature);
        Height = Creature.Height;
        Radius = Mathf.Clamp(Creature.Length * 0.4f, 0.3f, 1.6f);
        Finish();
    }

    /// <summary>Convenience: a creature kind if one exists by that name, otherwise the humanoid archetype.</summary>
    public void ConfigureKind(string kindOrArchetype, ulong seed, string displayName)
    {
        if (CreatureFactory.Has(kindOrArchetype)) Configure(kindOrArchetype, displayName);
        else Configure(Archetypes.FromSeed(seed, kindOrArchetype), displayName);
    }

    void Reset()
    {
        EnsureNodes();
        foreach (var c in _model.GetChildren()) { _model.RemoveChild(c); c.QueueFree(); }
        foreach (var e in _conditions.Values) e.Node?.QueueFree();
        _conditions.Clear(); _ghostBackup.Clear();
        Character = null; Creature = null;
        IsDead = IsProne = false; _stealth = false; _highlight = ActorHighlight.None; _fade = 1f; _condOverlay = default;
        _move?.Tcs.TrySetResult(); _move = null;
    }

    void Finish()
    {
        Name = string.IsNullOrEmpty(DisplayName) ? "Actor" : DisplayName.Replace(' ', '_').Replace('/', '_').Replace(':', '_').Replace('@', '_').Replace('%', '_').Replace('.', '_');
        BubbleAnchor.Position = new Vector3(0, Height + 0.3f, 0);
        RefreshBase();
    }

    // ------------------------------------------------------------------ placement & facing

    public void SetCell(GridPos cell)
    {
        Cell = cell;
        SnapTo(CellToWorld(cell));
    }

    public void SnapTo(Vector3 world)
    {
        _move?.Tcs.TrySetResult(); _move = null;
        GlobalPosition = world;
        if (!IsDead) RefreshBase();
    }

    BaseState? _pose;
    /// <summary>What somebody is found doing (lying in bed, sitting, at work), at a spot that need not be a cell's centre. Null ends it.</summary>
    public void SetPose(BaseState? pose, Vector3 at, Vector3 facing)
    {
        _pose = pose;
        if (pose is not null) { SnapTo(at); Facing = facing; }
        else { SetBlanket(null); RefreshBase(); }
    }
    public bool IsPosed => _pose is not null;
    /// <summary>How far above their place a name or a speech bubble hangs: low over somebody lying down.</summary>
    public float TopHeight => _pose == BaseState.Prone ? 0.55f : Height;

    MeshInstance3D? _blanket;
    /// <summary>A blanket over somebody lying in bed, from the waist down. Null takes it away.</summary>
    public void SetBlanket(Material? cloth, float width = 0.92f)
    {
        _blanket?.QueueFree(); _blanket = null;
        if (cloth is null) return;
        const int NX = 14, NZ = 18;
        float Y(float u, float v)
        {
            // u across (-1..1), v from the waist (0) to beyond the feet (1): two legs under wool, tucked in at the sides
            float body = Mathf.Exp(-u * u * 3.2f) * 0.23f, feet = Mathf.Exp(-u * u * u * u * 9f) * 0.2f * Mathf.Exp(-(v - 0.88f) * (v - 0.88f) * 70f);
            float fall = Mathf.SmoothStep(0.72f, 1f, Mathf.Abs(u)) * 0.1f + Mathf.SmoothStep(0.93f, 1f, v) * 0.2f;
            return 0.1f + body * (1f - 0.15f * v) + feet - fall + 0.008f * Mathf.Sin(u * 9f + v * 13f) + 0.006f * Mathf.Sin(v * 31f - u * 5f);
        }
        var st = new SurfaceTool(); st.Begin(Mesh.PrimitiveType.Triangles);
        for (int z = 0; z <= NZ; z++)
            for (int x = 0; x <= NX; x++)
            {
                float u = x * 2f / NX - 1f, v = z / (float)NZ;
                st.SetUV(new Vector2(u * 0.5f, v * 1.2f)); st.SetColor(Colors.White);
                st.AddVertex(new Vector3(u * width * 0.5f, Y(u, v), 0.38f - v * 1.24f));
            }
        for (int z = 0; z < NZ; z++)
            for (int x = 0; x < NX; x++)
            {
                int i = z * (NX + 1) + x;
                foreach (int k in new[] { i, i + NX + 1, i + 1, i + 1, i + NX + 1, i + NX + 2 }) st.AddIndex(k);
            }
        st.GenerateNormals(); st.GenerateTangents();
        _blanket = new MeshInstance3D { Name = "Blanket", Mesh = st.Commit(), MaterialOverride = cloth };
        AddChild(_blanket);
    }

    /// <summary>Unit vector the actor faces (XZ plane). Setting it snaps.</summary>
    public Vector3 Facing
    {
        get => new(-Mathf.Sin(_yaw), 0, -Mathf.Cos(_yaw));
        set
        {
            if (new Vector2(value.X, value.Z).LengthSquared() < 1e-6f) return;
            _yaw = _targetYaw = Mathf.Atan2(-value.X, -value.Z);
            Rotation = new Vector3(0, _yaw, 0);
        }
    }

    /// <summary>Turns smoothly to face a world point; completes when aligned.</summary>
    public async Task FaceTowards(Vector3 worldPoint, float maxSeconds = 0.35f)
    {
        if (_pose is BaseState.Prone or BaseState.Sit) return;   // turns the head, not the bed
        var d = worldPoint - GlobalPosition;
        if (new Vector2(d.X, d.Z).LengthSquared() < 1e-4f) return;
        _targetYaw = Mathf.Atan2(-d.X, -d.Z);
        _turning = true;
        double start = _clock;
        while (_turning && _clock - start < maxSeconds && IsInsideTree())
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    /// <summary>Head/eyes follow a point (speaker, attacker); null releases.</summary>
    public void LookAtPoint(Vector3? worldPoint) => Animator.SetLookTarget(worldPoint);

    // ------------------------------------------------------------------ movement

    /// <summary>Walks/jogs/sneaks along world points with corner smoothing and smooth turning.</summary>
    public Task MoveAlong(IReadOnlyList<Vector3> worldPath, MoveKind speedKind = MoveKind.Jog)
    {
        _pose = null; SetBlanket(null);
        _move?.Tcs.TrySetResult(); _move = null;
        if (IsDead || worldPath.Count == 0) return Task.CompletedTask;
        var raw = new List<Vector3> { GlobalPosition };
        foreach (var p in worldPath) if (p.DistanceSquaredTo(raw[^1]) > 1e-4f) raw.Add(p);
        if (raw.Count < 2) return Task.CompletedTask;
        var pts = Smooth(raw);
        var m = new MoveState { Pts = pts, Kind = _stealth ? MoveKind.Sneak : speedKind };
        float acc = 0; m.Cum.Add(0);
        for (int i = 1; i < pts.Count; i++) { acc += pts[i].DistanceTo(pts[i - 1]); m.Cum.Add(acc); }
        m.Total = acc;
        m.Speed = Animator.NaturalSpeed(m.Kind);
        m.StepLen = Mathf.Max(0.25f, m.Speed * Animator.StepInterval(m.Kind));
        m.NextStep = m.StepLen * 0.5f;
        _move = m;
        if (IsProne) SetProne(false);
        Animator.SetLocomotion(m.Kind, 1f);
        return m.Tcs.Task;
    }

    /// <summary>Convenience overload on grid cells.</summary>
    public Task MoveAlong(IReadOnlyList<GridPos> cells, MoveKind speedKind = MoveKind.Jog)
    {
        var t = MoveAlong(cells.Select(c => CellToWorld(c)).ToList(), speedKind);
        if (cells.Count > 0) Cell = cells[^1];
        return t;
    }

    // Chaikin corner cutting, endpoints preserved: rounds grid corners without leaving the cells much
    static List<Vector3> Smooth(List<Vector3> p)
    {
        for (int it = 0; it < 2 && p.Count > 2; it++)
        {
            var q = new List<Vector3> { p[0] };
            for (int i = 0; i < p.Count - 1; i++)
            {
                if (i > 0) q.Add(p[i].Lerp(p[i + 1], 0.25f));
                if (i < p.Count - 2) q.Add(p[i].Lerp(p[i + 1], 0.75f));
            }
            q.Add(p[^1]);
            p = q;
        }
        return p;
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        float dt = (float)delta;
        if (_move is { } m)
        {
            // ease in over the first 0.4 m and out over the last 0.5 m
            float ease = Mathf.Clamp(Mathf.Min((m.Dist + 0.12f) / 0.4f, (m.Total - m.Dist + 0.1f) / 0.5f), 0.3f, 1f);
            m.Dist = Mathf.Min(m.Total, m.Dist + m.Speed * ease * dt);
            int seg = 1;
            while (seg < m.Cum.Count - 1 && m.Cum[seg] < m.Dist) seg++;
            float segLen = Mathf.Max(1e-5f, m.Cum[seg] - m.Cum[seg - 1]);
            var pos = m.Pts[seg - 1].Lerp(m.Pts[seg], (m.Dist - m.Cum[seg - 1]) / segLen);
            var dir = m.Pts[seg] - m.Pts[seg - 1];
            GlobalPosition = pos;
            if (new Vector2(dir.X, dir.Z).LengthSquared() > 1e-6f) _targetYaw = Mathf.Atan2(-dir.X, -dir.Z);
            Animator.SetLocomotion(m.Kind, Mathf.Lerp(0.75f, 1f, ease));
            if (m.Dist >= m.NextStep) { m.NextStep += m.StepLen; Footstep?.Invoke(pos, m.Kind); }
            if (m.Dist >= m.Total - 1e-4f)
            {
                _move = null;
                RefreshBase();
                m.Tcs.TrySetResult();
            }
        }
        // smooth turning
        float diff = Mathf.Wrap(_targetYaw - _yaw, -Mathf.Pi, Mathf.Pi);
        if (Mathf.Abs(diff) > 0.002f)
        {
            float step = Mathf.Sign(diff) * Mathf.Min(Mathf.Abs(diff), (_move != null ? 9f : 12f) * dt * Mathf.Clamp(Mathf.Abs(diff) * 1.5f + 0.25f, 0.3f, 1.6f));
            _yaw += step;
            Rotation = new Vector3(0, _yaw, 0);
        }
        else if (_turning) { _yaw = _targetYaw; Rotation = new Vector3(0, _yaw, 0); _turning = false; }
        if (Mathf.Abs(diff) < 0.06f) _turning = false;

        // frightened shiver
        if (_shiver && (_swayTween == null || !_swayTween.IsRunning()))
            _sway.Position = new Vector3(Mathf.Sin((float)_clock * 61f) * 0.012f, 0, Mathf.Cos((float)_clock * 47f) * 0.01f);
    }

    bool _shiver;

    void RefreshBase()
    {
        if (Animator == null || IsDead) return;
        if (_move != null) return;
        if (IsProne) { Animator.SetBase(BaseState.Prone); return; }
        if (_conditions.ContainsKey("stunned") || _conditions.ContainsKey("sleeping")) { Animator.SetBase(BaseState.Stunned); return; }
        if (_stealth) { Animator.SetBase(BaseState.Sneak); return; }
        if (_pose is { } pose && (!_inCombat || pose == BaseState.Prone))
        {
            Animator.SetBase(pose == BaseState.Sit && _talking ? BaseState.SitTalk : _talking && pose is BaseState.Idle or BaseState.IdleFoldArms ? BaseState.Talk : pose);
            return;
        }
        if (_sitting) { Animator.SetBase(_talking ? BaseState.SitTalk : BaseState.Sit); return; }
        if (_talking) { Animator.SetBase(BaseState.Talk); return; }
        Animator.SetBase(_wounded ? BaseState.IdleWounded : _inCombat ? BaseState.IdleCombat : BaseState.Idle);
    }

    async Task Wait(float seconds)
    {
        if (seconds <= 0 || !IsInsideTree()) return;
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    // ------------------------------------------------------------------ actions

    /// <summary>Faces the target and plays an attack. <paramref name="onHitMoment"/> fires on the contact frame
    /// (melee), the release (ranged) or the cast release (spell) — apply damage numbers / VFX there.</summary>
    public async Task Attack(Vector3 targetPos, AttackKind kind = AttackKind.Melee, Action? onHitMoment = null, int variant = -1)
    {
        if (IsDead) { onHitMoment?.Invoke(); return; }
        await FaceTowards(targetPos, 0.25f);
        if (Character != null && kind is not (AttackKind.Spell or AttackKind.Unarmed)) CharacterFactory.Stow(Character, false);
        Animator.SetLookTarget(targetPos + new Vector3(0, 1.4f, 0));
        var info = Animator.Play(kind switch { AttackKind.Ranged => ActionKind.RangedAttack, AttackKind.Spell => ActionKind.CastRelease, AttackKind.Unarmed => ActionKind.UnarmedAttack, _ => ActionKind.MeleeAttack }, variant);
        await Wait(info.HitTime);
        onHitMoment?.Invoke();
        await Wait(Mathf.Max(0.05f, info.Duration - info.HitTime - 0.2f));
        Animator.SetLookTarget(null);
        SeeToWeapons();
    }

    /// <summary>Seconds from the start of the next attack of this kind to its contact frame (after the turn).</summary>
    public float PeekHitTime(AttackKind kind) => kind == AttackKind.Spell ? HumanoidClips.Info("Spell_Simple_Shoot").HitTime : 0.45f;

    /// <summary>Wind-up, hold, release. <paramref name="onRelease"/> fires as the spell leaves the hand. When
    /// <paramref name="spellId"/> is given and the VFX bridge is installed, the matching effect is launched and
    /// <paramref name="onImpact"/> fires when it lands.</summary>
    public async Task Cast(Vector3 targetPos, string? spellId = null, float channelSeconds = 0.5f, Action? onRelease = null, Action? onImpact = null)
    {
        if (IsDead) { onRelease?.Invoke(); onImpact?.Invoke(); return; }
        await FaceTowards(targetPos, 0.25f);
        var start = Animator.Play(ActionKind.CastStart);
        await Wait(Mathf.Min(start.Duration, 0.7f) + channelSeconds);
        var rel = Animator.Play(ActionKind.CastRelease);
        await Wait(rel.HitTime);
        onRelease?.Invoke();
        if (spellId != null && SpellVfx != null) SpellVfx(this, spellId, targetPos, onImpact);
        else onImpact?.Invoke();
        RefreshBaseAfterCast();
        await Wait(Mathf.Max(0.05f, rel.Duration - rel.HitTime - 0.2f));
    }

    void RefreshBaseAfterCast()
    {
        // CastStart parked the base state in CastLoop; return to the proper rest state under the release clip
        if (Animator.Base == BaseState.CastLoop) { Animator.SetBase(BaseState.Idle); RefreshBase(); }
    }

    /// <summary>Flinch + flash. Safe to call at any time, including mid-attack.</summary>
    public void PlayHit(Color? flash = null)
    {
        if (IsDead) return;
        Animator.Play(ActionKind.Hit);
        FlashOverlay(flash ?? new Color(1f, 0.3f, 0.22f), 0.5f, 0.3f);
        Recoil(0.12f);
    }

    /// <summary>Miss reaction: block with shield/weapon if held, plus a quick sway.</summary>
    public void PlayDodge()
    {
        if (IsDead) return;
        Animator.Play(ActionKind.Dodge);
        _swayTween?.Kill();
        _swayTween = CreateTween();
        _swayTween.TweenProperty(_sway, "position", new Vector3(0.16f, 0, 0.18f), 0.1f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _swayTween.TweenProperty(_sway, "position", Vector3.Zero, 0.3f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
    }

    void Recoil(float amount)
    {
        _swayTween?.Kill();
        _swayTween = CreateTween();
        _swayTween.TweenProperty(_sway, "position", new Vector3(0, 0, amount), 0.06f);
        _swayTween.TweenProperty(_sway, "position", Vector3.Zero, 0.25f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
    }

    /// <summary>Plays the death animation and holds the dead pose. With <paramref name="dissolve"/> (undead,
    /// summoned things) the body burns away afterwards and the node hides.</summary>
    public async Task Die(bool dissolve = false)
    {
        if (IsDead) return;
        IsDead = true;
        _move?.Tcs.TrySetResult(); _move = null;
        Animator.SetLookTarget(null);
        SetHighlight(ActorHighlight.None);
        foreach (var id in _conditions.Keys.ToList()) SetConditionVisual(id, false);
        var info = Animator.Play(ActionKind.Death);
        await Wait(info.Duration);
        if (dissolve) await Dissolve(1.4f);
    }

    /// <summary>Burn-away (or fade for translucent bodies); hides the actor at the end.</summary>
    public async Task Dissolve(float seconds = 1.4f, Color? edge = null)
    {
        if (edge.HasValue) SetParam("dissolve_edge", edge.Value);
        var t = CreateTween();
        t.TweenMethod(Callable.From<float>(v => SetParam("dissolve", v)), 0f, 1.05f, seconds);
        await ToSignal(t, Tween.SignalName.Finished);
        Visible = false;
    }

    /// <summary>Brings a dead/dissolved actor back (revivify, restore from save).</summary>
    public void Revive()
    {
        IsDead = false; Visible = true; IsProne = false;
        SetParam("dissolve", 0f);
        Animator.SetBase(BaseState.Idle);
        RefreshBase();
    }

    /// <summary>Marks the actor dead without animation (loading a save with corpses).</summary>
    public void SetDeadImmediate()
    {
        IsDead = true;
        Animator.Play(ActionKind.Death);
        if (Character != null) Character.Root.GetNodeOrNull<ActorAnimator>("Animator")?.SkipAction();
    }

    public void SetProne(bool prone)
    {
        if (IsDead || prone == IsProne) return;
        IsProne = prone;
        Animator.Play(prone ? ActionKind.ProneDown : ActionKind.ProneUp);
        if (!prone) RefreshBase();
    }

    /// <summary>Generic one-shots: Interact, PickUp, OpenChest, Drink, Cheer, Taunt, Yes, No, ShieldBash…</summary>
    public async Task PlayAction(ActionKind kind, int variant = -1)
    {
        if (IsDead) return;
        var info = Animator.Play(kind, variant);
        await Wait(info.Duration - 0.15f);
    }

    public void SetTalking(bool talking) { _talking = talking; RefreshBase(); }

    public async Task SetSitting(bool sitting)
    {
        if (IsDead || sitting == _sitting) return;
        _sitting = sitting;
        var info = Animator.Play(sitting ? ActionKind.SitDown : ActionKind.StandUp);
        if (!sitting) RefreshBase();
        await Wait(info.Duration - 0.1f);
    }

    /// <summary>Speech hook: remembers the line, raises <see cref="Said"/>, plays a talking gesture for its length.</summary>
    public void Say(string text)
    {
        LastSaid = text;
        Said?.Invoke(this, text);
        if (IsDead || string.IsNullOrEmpty(text)) return;
        SetTalking(true);
        float secs = Mathf.Clamp(text.Length * 0.055f, 1.2f, 7f);
        GetTree().CreateTimer(secs).Timeout += () => { if (IsInstanceValid(this) && LastSaid == text) SetTalking(false); };
    }

    // ------------------------------------------------------------------ state visuals

    void SetParam(string name, Variant value)
    {
        CharMaterials.ForEachMesh(_model, mi => mi.SetInstanceShaderParameter(name, value));
    }

    public void SetHighlight(ActorHighlight h)
    {
        _highlight = h;
        Color c = h switch
        {
            ActorHighlight.Hover => new Color(0.95f, 0.95f, 1f, 0.55f),
            ActorHighlight.Selected => new Color(1f, 0.82f, 0.35f, 1f),
            ActorHighlight.Enemy => new Color(1f, 0.22f, 0.15f, 1f),
            ActorHighlight.Ally => new Color(0.3f, 0.9f, 0.5f, 0.9f),
            _ => new Color(0, 0, 0, 0),
        };
        SetParam("rim_color", c);
    }

    public ActorHighlight Highlight => _highlight;

    /// <summary>Crouched and half-transparent (hidden from enemies but shown to the player).</summary>
    public void SetStealth(bool on)
    {
        if (_stealth == on) return;
        _stealth = on;
        FadeTo(on ? 0.55f : 1f, 0.35f);
        RefreshBase();
    }

    void FadeTo(float target, float seconds)
    {
        _fadeTween?.Kill();
        _fadeTween = CreateTween();
        _fadeTween.TweenMethod(Callable.From<float>(v => { _fade = v; SetParam("fade", v); }), _fade, target, seconds);
    }

    void FlashOverlay(Color c, float amount, float seconds)
    {
        _overlayTween?.Kill();
        _overlayTween = CreateTween();
        _overlayTween.TweenMethod(Callable.From<float>(v => SetParam("overlay", new Color(c.R, c.G, c.B, v).Lerp(_condOverlay, 1f - v / Mathf.Max(amount, 0.001f)))), amount, 0f, seconds);
    }

    /// <summary>Brief coloured flash (healing = green, radiant = gold…).</summary>
    public void Flash(Color c, float seconds = 0.5f) => FlashOverlay(c, 0.7f, seconds);

    /// <summary>Turns a condition's looping visual on or off. See <see cref="ActorConditions.Known"/>.</summary>
    public void SetConditionVisual(string condition, bool on)
    {
        condition = condition.ToLowerInvariant();
        if (condition == "unconscious") condition = "sleeping";
        if (condition == "prone") { SetProne(on); return; }
        if (condition == "hidden" || condition == "stealth") { SetStealth(on); return; }
        bool has = _conditions.TryGetValue(condition, out var cur);
        if (on == has) return;
        if (on)
        {
            var e = ActorConditions.Build(condition, Height, Mathf.Max(Radius, 0.35f));
            if (e.Node != null) AddChild(e.Node);
            _conditions[condition] = e;
            if (e.Ghost) SetGhosted(true);
            if (e.Freeze) Animator.SetFrozen(true);
        }
        else
        {
            cur.Node?.QueueFree();
            _conditions.Remove(condition);
            if (cur.Ghost) SetGhosted(false);
            if (cur.Freeze && !_conditions.Values.Any(c => c.Freeze)) Animator.SetFrozen(false);
        }
        _shiver = _conditions.Values.Any(c => c.Shiver);
        if (!_shiver) _sway.Position = Vector3.Zero;
        // strongest overlay wins
        _condOverlay = default;
        foreach (var c in _conditions.Values) if (c.Overlay.A > _condOverlay.A) _condOverlay = c.Overlay;
        SetParam("overlay", _condOverlay);
        RefreshBase();
    }

    public bool HasConditionVisual(string condition) => _conditions.ContainsKey(condition.ToLowerInvariant());

    /// <summary>Swaps every material for its translucent fresnel twin (invisibility as the owner sees it).</summary>
    void SetGhosted(bool on)
    {
        if (on)
        {
            if (_ghostBackup.Count > 0) return;
            var edge = new Color(0.55f, 0.8f, 1f);
            CharMaterials.ForEachMesh(_model, mi =>
            {
                if (mi.Mesh == null) return;
                var surf = new Material?[mi.Mesh.GetSurfaceCount()];
                for (int s = 0; s < surf.Length; s++) surf[s] = mi.GetSurfaceOverrideMaterial(s);
                _ghostBackup[mi] = (mi.MaterialOverride, surf);
                var src = mi.MaterialOverride ?? mi.GetActiveMaterial(0);
                mi.MaterialOverride = CharMaterials.GhostTwin(src, edge, 0.16f, 0.35f);
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
            });
        }
        else
        {
            foreach (var (mi, b) in _ghostBackup)
            {
                if (!IsInstanceValid(mi)) continue;
                mi.MaterialOverride = b.over;
                mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            }
            _ghostBackup.Clear();
        }
    }

    /// <summary>Swap held items at runtime (humanoids only). Ids from <see cref="ItemCatalog"/>.</summary>
    public void Equip(string mainHand, string offHand)
    {
        if (Character == null) return;
        CharacterFactory.Equip(Character, mainHand, offHand);
        if (_highlight != ActorHighlight.None) SetHighlight(_highlight);
    }
}
