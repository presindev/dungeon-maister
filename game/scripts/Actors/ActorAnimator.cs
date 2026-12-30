using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DmGame.Actors;

/// <summary>Looping base states an actor rests in.</summary>
public enum BaseState { Idle, IdleCombat, IdleWounded, IdleFoldArms, Move, Sneak, Talk, Sit, SitTalk, CastLoop, Block, Dead, Prone, Stunned, Kneel, Harvest }

/// <summary>One-shot actions layered over the base state.</summary>
public enum ActionKind
{
    MeleeAttack, MeleeAttackTwoHanded, UnarmedAttack, ShieldBash, RangedAttack, CastStart, CastRelease,
    Hit, Dodge, BlockHit, Death, ProneDown, ProneUp, Interact, PickUp, OpenChest, Drink, SitDown, StandUp, Cheer, Taunt, Yes, No,
}

public enum MoveKind { Walk, Jog, Sneak }

/// <summary>Result of starting an action: total seconds, and the second at which the blow/release lands.</summary>
public readonly record struct ActionInfo(float Duration, float HitTime, string Clip);

/// <summary>What ActorView needs from any animation backend (humanoid tree, creature clips, procedural).</summary>
public interface IActorAnimator
{
    void SetBase(BaseState state);
    BaseState Base { get; }
    /// <summary>jog01: 0 walk … 1 jog; timeScale multiplies locomotion playback.</summary>
    void SetLocomotion(MoveKind kind, float timeScale);
    ActionInfo Play(ActionKind kind, int variant = -1);
    int VariantCount(ActionKind kind);
    /// <summary>World ground speed (m/s) at which the feet do not slide at time scale 1.</summary>
    float NaturalSpeed(MoveKind kind);
    /// <summary>Seconds between footfalls at time scale 1.</summary>
    float StepInterval(MoveKind kind);
    void SetLookTarget(Vector3? worldPoint);
    /// <summary>Stops all animation at the current pose (petrified, time stop).</summary>
    void SetFrozen(bool frozen);
}

/// <summary>Per-clip facts derived once from the animation data.</summary>
public sealed record ClipInfo(string Name, float Length, float HitTime, float StrideSpeed, float StepInterval);

/// <summary>
/// The shared Universal Animation Library for the Quaternius rig plus derived clips (dead pose, prone,
/// lie-down, wounded idle), with hit times and no-slide stride speeds measured from the data by forward kinematics.
/// </summary>
public static class HumanoidClips
{
    public const string Kit = "res://assets/kits/characters/quaternius_universal/anim/";
    static AnimationLibrary? _lib;
    static readonly Dictionary<string, ClipInfo> Infos = new();
    // rest data of the library skeleton, for FK sampling
    static string[] _boneNames = Array.Empty<string>();
    static int[] _parents = Array.Empty<int>();
    static Transform3D[] _rest = Array.Empty<Transform3D>();
    static readonly Dictionary<string, int> BoneIndex = new();
    const string TrackPrefix = "Armature/Skeleton3D:";

    /// <summary>Hand-tuned overrides (seconds) where the FK estimate is not the visual contact frame.</summary>
    static readonly Dictionary<string, float> HitOverride = new()
    {
        ["Spell_Simple_Shoot"] = 0.28f, ["OverhandThrow"] = 0.62f, ["Zombie_Scratch"] = 0.55f,
    };

    public static AnimationLibrary Library
    {
        get { if (_lib == null) Build(); return _lib!; }
    }

    public static ClipInfo Info(string clip)
    {
        _ = Library;
        return Infos.TryGetValue(clip, out var i) ? i : new ClipInfo(clip, 1f, 0.4f, 1.4f, 0.5f);
    }

    public static bool Has(string clip) => Library.HasAnimation(clip);

    static float Len(Animation a) => (float)a.Length;
    static string Canon(string n) => n.EndsWith("_Loop") ? n[..^5] : n;

    static void Build()
    {
        var lib = new AnimationLibrary();
        foreach (var file in new[] { "UAL1_Standard.glb", "UAL2_Standard.glb" })
        {
            var scene = GD.Load<PackedScene>(Kit + file);
            if (scene == null) { GD.PushError("HumanoidClips: missing " + file); continue; }
            var inst = scene.Instantiate();
            var ap = inst.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().First();
            if (_rest.Length == 0)
            {
                var sk = inst.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().First();
                int n = sk.GetBoneCount();
                _boneNames = new string[n]; _parents = new int[n]; _rest = new Transform3D[n];
                for (int i = 0; i < n; i++) { _boneNames[i] = sk.GetBoneName(i); _parents[i] = sk.GetBoneParent(i); _rest[i] = sk.GetBoneRest(i); BoneIndex[_boneNames[i]] = i; }
            }
            foreach (var name in ap.GetAnimationList())
            {
                string canon = Canon(name);
                if (canon.Contains("TPose") || lib.HasAnimation(canon)) continue;
                var a = ap.GetAnimation(name);
                bool loop = name.EndsWith("_Loop") || a.LoopMode != Animation.LoopModeEnum.None || canon is "Fixing_Kneeling" or "Farm_Harvest" or "Idle" or "Walk" or "Jog_Fwd" or "Crouch_Fwd" or "Crouch_Idle" or "Sword_Idle" or "Dance";
                a.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
                lib.AddAnimation(canon, a);
            }
            inst.Free();
        }
        _lib = lib;

        // derived clips
        if (lib.HasAnimation("Death01")) lib.AddAnimation("Dead_Pose", PoseOf(lib.GetAnimation("Death01"), (float)lib.GetAnimation("Death01").Length - 0.001f));
        if (lib.HasAnimation("LayToIdle"))
        {
            lib.AddAnimation("Prone_Pose", PoseOf(lib.GetAnimation("LayToIdle"), 0f));
            lib.AddAnimation("IdleToLay", Reversed(lib.GetAnimation("LayToIdle")));
        }
        if (lib.HasAnimation("Idle")) lib.AddAnimation("Idle_Wounded", Wounded(lib.GetAnimation("Idle")));
        if (lib.HasAnimation("Hit_Head")) lib.AddAnimation("Stunned", Stunned(lib.GetAnimation("Idle")));

        foreach (var name in lib.GetAnimationList())
        {
            var a = lib.GetAnimation(name);
            string n = name;
            float hit = HitOverride.TryGetValue(n, out var ov) ? ov : EstimateHit(a, n);
            var (speed, step) = EstimateStride(a);
            Infos[n] = new ClipInfo(n, Len(a), hit, speed, step);
        }
    }

    static Animation PoseOf(Animation src, float time)
    {
        var a = new Animation { Length = 0.5f, LoopMode = Animation.LoopModeEnum.Linear };
        for (int t = 0; t < src.GetTrackCount(); t++)
        {
            var type = src.TrackGetType(t);
            if (type == Animation.TrackType.Position3D)
            {
                int nt = a.AddTrack(type); a.TrackSetPath(nt, src.TrackGetPath(t));
                var p = src.PositionTrackInterpolate(t, time);
                a.PositionTrackInsertKey(nt, 0, p); a.PositionTrackInsertKey(nt, 0.5, p);
            }
            else if (type == Animation.TrackType.Rotation3D)
            {
                int nt = a.AddTrack(type); a.TrackSetPath(nt, src.TrackGetPath(t));
                var q = src.RotationTrackInterpolate(t, time);
                a.RotationTrackInsertKey(nt, 0, q); a.RotationTrackInsertKey(nt, 0.5, q);
            }
        }
        return a;
    }

    static Animation Reversed(Animation src)
    {
        var a = new Animation { Length = src.Length, LoopMode = Animation.LoopModeEnum.None };
        for (int t = 0; t < src.GetTrackCount(); t++)
        {
            var type = src.TrackGetType(t);
            if (type != Animation.TrackType.Position3D && type != Animation.TrackType.Rotation3D) continue;
            int nt = a.AddTrack(type); a.TrackSetPath(nt, src.TrackGetPath(t));
            int kc = src.TrackGetKeyCount(t);
            for (int k = kc - 1; k >= 0; k--)
            {
                double time = src.Length - src.TrackGetKeyTime(t, k);
                if (type == Animation.TrackType.Position3D) a.PositionTrackInsertKey(nt, time, src.TrackGetKeyValue(t, k).AsVector3());
                else a.RotationTrackInsertKey(nt, time, src.TrackGetKeyValue(t, k).AsQuaternion());
            }
        }
        return a;
    }

    static Animation Modified(Animation src, Dictionary<string, Func<double, Quaternion>> bends, Func<double, Vector3>? pelvisOffset = null)
    {
        var a = (Animation)src.Duplicate(true);
        for (int t = 0; t < a.GetTrackCount(); t++)
        {
            string bone = a.TrackGetPath(t).ToString();
            bone = bone[(bone.LastIndexOf(':') + 1)..];
            if (a.TrackGetType(t) == Animation.TrackType.Rotation3D && bends.TryGetValue(bone, out var bend))
                for (int k = 0; k < a.TrackGetKeyCount(t); k++)
                    a.TrackSetKeyValue(t, k, a.TrackGetKeyValue(t, k).AsQuaternion() * bend(a.TrackGetKeyTime(t, k)));
            else if (a.TrackGetType(t) == Animation.TrackType.Position3D && bone == "pelvis" && pelvisOffset != null)
                for (int k = 0; k < a.TrackGetKeyCount(t); k++)
                    a.TrackSetKeyValue(t, k, a.TrackGetKeyValue(t, k).AsVector3() + pelvisOffset(a.TrackGetKeyTime(t, k)));
        }
        return a;
    }

    static Quaternion Rx(float deg) => new(Vector3.Right, Mathf.DegToRad(deg));
    static Quaternion Rz(float deg) => new(Vector3.Back, Mathf.DegToRad(deg));

    // hunched, head down, one arm drawn in: a hurt creature guarding itself
    static Animation Wounded(Animation idle) => Modified(idle, new()
    {
        ["spine_01"] = _ => Rx(9), ["spine_02"] = _ => Rx(11), ["spine_03"] = _ => Rx(10) * Rz(5), ["neck_01"] = _ => Rx(12), ["Head"] = _ => Rx(6),
        ["clavicle_l"] = _ => Rz(-6), ["clavicle_r"] = _ => Rz(4),
    }, _ => new Vector3(0, 0, -0.035f));

    // swaying, head lolling
    static Animation Stunned(Animation idle) => Modified(idle, new()
    {
        ["spine_02"] = t => Rx(6 + 4 * Mathf.Sin((float)t * 2.1f)) * Rz(5 * Mathf.Sin((float)t * 1.57f)),
        ["neck_01"] = t => Rx(14) * Rz(10 * Mathf.Sin((float)t * 1.57f + 1f)),
        ["Head"] = t => Rz(8 * Mathf.Sin((float)t * 3.14f)),
    });

    // ---------------- forward kinematics over clip data ----------------

    static Dictionary<int, (int pos, int rot)> TrackMap(Animation a)
    {
        var map = new Dictionary<int, (int, int)>();
        for (int t = 0; t < a.GetTrackCount(); t++)
        {
            string p = a.TrackGetPath(t).ToString();
            int c = p.LastIndexOf(':');
            if (c < 0 || !BoneIndex.TryGetValue(p[(c + 1)..], out int b)) continue;
            var cur = map.TryGetValue(b, out var v) ? v : (-1, -1);
            if (a.TrackGetType(t) == Animation.TrackType.Position3D) cur.Item1 = t;
            else if (a.TrackGetType(t) == Animation.TrackType.Rotation3D) cur.Item2 = t;
            map[b] = cur;
        }
        return map;
    }

    static Transform3D GlobalAt(Animation a, Dictionary<int, (int pos, int rot)> map, int bone, double time)
    {
        var xf = Transform3D.Identity;
        for (int b = bone; b >= 0; b = _parents[b])
        {
            var local = _rest[b];
            if (map.TryGetValue(b, out var tr))
            {
                var q = tr.rot >= 0 ? a.RotationTrackInterpolate(tr.rot, time) : local.Basis.GetRotationQuaternion();
                var p = tr.pos >= 0 ? a.PositionTrackInterpolate(tr.pos, time) : local.Origin;
                local = new Transform3D(new Basis(q), p);
            }
            xf = local * xf;
        }
        return xf;
    }

    /// <summary>The blow lands where the leading hand is furthest forward of the pelvis (model +Z).</summary>
    static float EstimateHit(Animation a, string name)
    {
        if (Len(a) < 0.2f || !BoneIndex.ContainsKey("hand_r")) return Len(a) * 0.4f;
        var map = TrackMap(a);
        int hr = BoneIndex["hand_r"], hl = BoneIndex["hand_l"], pel = BoneIndex["pelvis"];
        float best = float.MinValue, bestT = Len(a) * 0.4f;
        int samples = Mathf.Clamp((int)(Len(a) * 30), 12, 90);
        for (int i = 1; i < samples; i++)
        {
            double t = Len(a) * i / samples;
            if (t > Len(a) * 0.85) break;
            var pz = GlobalAt(a, map, pel, t).Origin;
            float reach = Mathf.Max(GlobalAt(a, map, hr, t).Origin.Z, name.Contains("Shield") || name.Contains("Hook") ? GlobalAt(a, map, hl, t).Origin.Z : float.MinValue) - pz.Z;
            if (reach > best) { best = reach; bestT = (float)t; }
        }
        return bestT;
    }

    static (float speed, float step) EstimateStride(Animation a)
    {
        if (a.LoopMode == Animation.LoopModeEnum.None || !BoneIndex.ContainsKey("foot_l")) return (0f, 0.5f);
        var map = TrackMap(a);
        int f = BoneIndex["foot_l"];
        float min = float.MaxValue, max = float.MinValue;
        const int samples = 32;
        for (int i = 0; i < samples; i++)
        {
            float z = GlobalAt(a, map, f, Len(a) * i / samples).Origin.Z;
            min = Mathf.Min(min, z); max = Mathf.Max(max, z);
        }
        float stride = max - min;
        // clips hold 1 or 2 full cycles; a cycle is roughly 1.0–1.3 s for walks, 0.6–0.8 for jogs
        float cycles = Mathf.Max(1f, Mathf.Round(Len(a) / (stride > 0.9f ? 0.7f : 1.1f)));
        float cycle = Len(a) / cycles;
        return (2f * stride / cycle, cycle / 2f);
    }
}

/// <summary>
/// AnimationTree driver for Quaternius-rig humanoids: a state machine of looping base states (cross-faded),
/// a one-shot action layer, a one-shot hit-reaction layer, and a head look-at modifier.
/// </summary>
public partial class ActorAnimator : Node, IActorAnimator
{
    static readonly Dictionary<string, AnimationNodeStateMachine> Machines = new();

    AnimationTree _tree = null!;
    AnimationNodeAnimation _actionAnim = null!, _hitAnim = null!;
    AnimationNodeOneShot _actionShot = null!, _hitShot = null!;
    AnimationNodeStateMachinePlayback? _playback;
    HeadLookModifier? _look;
    CharacterRig _rig = null!;
    BaseState _base = BaseState.Idle;
    bool _zombie, _armed, _shield, _twoHanded;
    int _variantCursor;
    public BaseState Base => _base;

    // base state → clip per gait
    static string BaseClip(BaseState s, bool zombie, bool armed, bool shield) => s switch
    {
        BaseState.Idle => zombie ? "Zombie_Idle" : "Idle",
        BaseState.IdleCombat => zombie ? "Zombie_Idle" : shield ? "Idle_Shield" : armed ? "Sword_Idle" : "Spell_Simple_Idle",
        BaseState.IdleWounded => "Idle_Wounded",
        BaseState.IdleFoldArms => "Idle_FoldArms",
        BaseState.Talk => "Idle_Talking",
        BaseState.Sit => "Sitting_Idle",
        BaseState.SitTalk => "Sitting_Talking",
        BaseState.CastLoop => "Spell_Simple_Idle",
        BaseState.Block => shield ? "Idle_Shield" : "Sword_Block",
        BaseState.Dead => "Dead_Pose",
        BaseState.Prone => "Prone_Pose",
        BaseState.Stunned => "Stunned",
        BaseState.Kneel => "Fixing_Kneeling",
        BaseState.Harvest => "Farm_Harvest",
        _ => "Idle",
    };

    static string[] ActionClips(ActionKind k, bool zombie, bool armed, bool shield) => k switch
    {
        ActionKind.MeleeAttack => zombie ? new[] { "Zombie_Scratch" } : armed ? new[] { "Sword_Attack", "Sword_Regular_A", "Sword_Regular_B", "Sword_Regular_C" } : new[] { "Punch_Cross", "Punch_Jab", "Melee_Hook" },
        ActionKind.MeleeAttackTwoHanded => zombie ? new[] { "Zombie_Scratch" } : new[] { "Sword_Regular_Combo", "Sword_Heavy_Combo", "Sword_Regular_C" },
        ActionKind.UnarmedAttack => zombie ? new[] { "Zombie_Scratch" } : new[] { "Punch_Cross", "Punch_Jab", "Melee_Hook" },
        ActionKind.ShieldBash => new[] { "Shield_Dash" },
        ActionKind.RangedAttack => new[] { "OverhandThrow" },
        ActionKind.CastStart => new[] { "Spell_Simple_Enter" },
        ActionKind.CastRelease => new[] { "Spell_Simple_Shoot" },
        ActionKind.Hit => new[] { "Hit_Chest", "Hit_Head", "Hit_Knockback" },
        ActionKind.Dodge => shield ? new[] { "Shield_OneShot" } : new[] { "Sword_Block" },
        ActionKind.BlockHit => shield ? new[] { "Idle_Shield_Break" } : new[] { "Sword_Block" },
        ActionKind.Death => new[] { "Death01" },
        ActionKind.ProneDown => new[] { "IdleToLay" },
        ActionKind.ProneUp => new[] { "LayToIdle" },
        ActionKind.Interact => new[] { "Interact" },
        ActionKind.PickUp => new[] { "PickUp_Table" },
        ActionKind.OpenChest => new[] { "Chest_Open" },
        ActionKind.Drink => new[] { "Consume" },
        ActionKind.SitDown => new[] { "Sitting_Enter" },
        ActionKind.StandUp => new[] { "Sitting_Exit" },
        ActionKind.Cheer => new[] { "Dance" },
        ActionKind.Taunt => new[] { "Idle_Rail_Call" },
        ActionKind.Yes => new[] { "Yes" },
        ActionKind.No => new[] { "Idle_No" },
        _ => new[] { "Interact" },
    };

    public static ActorAnimator Attach(CharacterRig rig)
    {
        var a = new ActorAnimator { Name = "Animator" };
        a._rig = rig;
        rig.Root.AddChild(a);
        a.Setup();
        return a;
    }

    static AnimationNodeStateMachine Machine(bool zombie, bool armed, bool shield)
    {
        string key = $"{zombie}|{armed}|{shield}";
        if (Machines.TryGetValue(key, out var m)) return m;
        m = new AnimationNodeStateMachine();
        var names = new List<string>();
        foreach (BaseState s in Enum.GetValues<BaseState>())
        {
            AnimationNode node;
            if (s == BaseState.Move)
            {
                if (zombie) node = new AnimationNodeAnimation { Animation = "Zombie_Walk_Fwd" };
                else
                {
                    var bs = new AnimationNodeBlendSpace1D { MinSpace = 0, MaxSpace = 1 };
                    bs.AddBlendPoint(new AnimationNodeAnimation { Animation = "Walk" }, 0f, -1, "walk");
                    bs.AddBlendPoint(new AnimationNodeAnimation { Animation = "Jog_Fwd" }, 1f, -1, "jog");
                    node = bs;
                }
            }
            else if (s == BaseState.Sneak)
            {
                var bs = new AnimationNodeBlendSpace1D { MinSpace = 0, MaxSpace = 1 };
                bs.AddBlendPoint(new AnimationNodeAnimation { Animation = "Crouch_Idle" }, 0f, -1, "idle");
                bs.AddBlendPoint(new AnimationNodeAnimation { Animation = zombie ? "Zombie_Walk_Fwd" : "Crouch_Fwd" }, 1f, -1, "move");
                node = bs;
            }
            else node = new AnimationNodeAnimation { Animation = Existing(BaseClip(s, zombie, armed, shield)) };
            m.AddNode(s.ToString(), node);
            names.Add(s.ToString());
        }
        foreach (var from in names)
            foreach (var to in names)
            {
                if (from == to) continue;
                float x = (from, to) switch
                {
                    (_, "Dead") => 0.12f, ("Dead", _) => 0.4f, (_, "Prone") => 0.15f, ("Prone", _) => 0.3f,
                    ("Move", _) => 0.22f, (_, "Move") => 0.18f, _ => 0.3f,
                };
                m.AddTransition(from, to, new AnimationNodeStateMachineTransition { XfadeTime = x, AdvanceMode = AnimationNodeStateMachineTransition.AdvanceModeEnum.Enabled });
            }
        m.AddTransition("Start", "Idle", new AnimationNodeStateMachineTransition { AdvanceMode = AnimationNodeStateMachineTransition.AdvanceModeEnum.Auto });
        Machines[key] = m;
        return m;
    }

    static string Existing(string clip) => HumanoidClips.Has(clip) ? clip : "Idle";

    void Setup()
    {
        var look = _rig.Look;
        _zombie = look.Gait == "zombie";
        var main = ItemCatalog.Find(look.MainHand); var off = ItemCatalog.Find(look.OffHand);
        _armed = main != null && main.Kind is ItemKind.Weapon or ItemKind.Staff;
        _shield = off?.Kind == ItemKind.Shield;
        _twoHanded = look.TwoHanded || (main?.TwoHanded ?? false);

        _tree = new AnimationTree { Name = "AnimationTree" };
        _tree.AddAnimationLibrary("", HumanoidClips.Library);
        AddChild(_tree);
        _tree.RootNode = _tree.GetPathTo(_rig.Root);

        var bt = new AnimationNodeBlendTree();
        bt.AddNode("base", Machine(_zombie, _armed, _shield), new Vector2(0, 0));
        bt.AddNode("ts", new AnimationNodeTimeScale(), new Vector2(200, 0));
        _actionAnim = new AnimationNodeAnimation { Animation = "Interact" };
        _hitAnim = new AnimationNodeAnimation { Animation = "Hit_Chest" };
        _actionShot = new AnimationNodeOneShot { FadeInTime = 0.12f, FadeOutTime = 0.22f };
        _hitShot = new AnimationNodeOneShot { FadeInTime = 0.06f, FadeOutTime = 0.25f };
        bt.AddNode("actionAnim", _actionAnim, new Vector2(200, 200));
        bt.AddNode("hitAnim", _hitAnim, new Vector2(400, 200));
        bt.AddNode("action", _actionShot, new Vector2(400, 0));
        bt.AddNode("hit", _hitShot, new Vector2(600, 0));
        bt.ConnectNode("ts", 0, "base");
        bt.ConnectNode("action", 0, "ts");
        bt.ConnectNode("action", 1, "actionAnim");
        bt.ConnectNode("hit", 0, "action");
        bt.ConnectNode("hit", 1, "hitAnim");
        bt.ConnectNode("output", 0, "hit");
        _tree.TreeRoot = bt;
        _tree.Active = true;
        _playback = _tree.Get("parameters/base/playback").As<AnimationNodeStateMachinePlayback>();
        // desynchronise idles so a crowd does not breathe in unison
        _tree.Advance(((_rig.Look.StableHash() >> 8) % 1000) / 1000.0 * 3.0);

        _look = new HeadLookModifier { Name = "HeadLook" };
        _rig.Skeleton.AddChild(_look);
        _look.Setup(_rig.Skeleton, new[] { ("neck_01", 0.35f), ("Head", 0.65f) }, Vector3.Back);
    }

    public void SetBase(BaseState state)
    {
        if (_base == state) return;
        _base = state;
        _playback?.Travel(state.ToString());
        if (state != BaseState.Move && state != BaseState.Sneak) _tree.Set("parameters/ts/scale", 1f);
        if (state == BaseState.Sneak) _tree.Set("parameters/base/Sneak/blend_position", 0f);
        if (_look != null) _look.Enabled = state is not (BaseState.Dead or BaseState.Prone or BaseState.Stunned or BaseState.Kneel or BaseState.Harvest);
    }

    public void SetLocomotion(MoveKind kind, float timeScale)
    {
        if (kind == MoveKind.Sneak)
        {
            SetBase(BaseState.Sneak);
            _tree.Set("parameters/base/Sneak/blend_position", 1f);
        }
        else
        {
            SetBase(BaseState.Move);
            if (!_zombie) _tree.Set("parameters/base/Move/blend_position", kind == MoveKind.Jog ? 1f : 0f);
        }
        _tree.Set("parameters/ts/scale", timeScale);
    }

    string MoveClip(MoveKind k) => _zombie ? "Zombie_Walk_Fwd" : k switch { MoveKind.Jog => "Jog_Fwd", MoveKind.Sneak => "Crouch_Fwd", _ => "Walk" };
    public float NaturalSpeed(MoveKind kind) { float s = HumanoidClips.Info(MoveClip(kind)).StrideSpeed; return (s > 0.2f ? s : 1.4f) * _rig.Look.Scale; }
    public float StepInterval(MoveKind kind) => HumanoidClips.Info(MoveClip(kind)).StepInterval;

    ActionKind Resolve(ActionKind k)
    {
        if (k == ActionKind.MeleeAttack && _twoHanded) return ActionKind.MeleeAttackTwoHanded;
        if (k == ActionKind.MeleeAttack && !_armed) return ActionKind.UnarmedAttack;
        return k;
    }

    public int VariantCount(ActionKind kind) => ActionClips(Resolve(kind), _zombie, _armed, _shield).Length;

    public ActionInfo Play(ActionKind kind, int variant = -1)
    {
        kind = Resolve(kind);
        var clips = ActionClips(kind, _zombie, _armed, _shield);
        // Hit variant 2 is a full knock-down: only on request (critical hits, Thunderwave), never in the automatic cycle
        int auto = kind == ActionKind.Hit ? _variantCursor++ % 2 : _variantCursor++;
        string clip = Existing(clips[(variant < 0 ? auto : variant) % clips.Length]);
        var info = HumanoidClips.Info(clip);
        float len = info.Length;
        if (kind == ActionKind.Hit || kind == ActionKind.BlockHit)
        {
            _hitAnim.Animation = clip;
            _tree.Set("parameters/hit/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);
            return new ActionInfo(len, 0.1f, clip);
        }
        if (kind == ActionKind.Cheer) len = Mathf.Min(len, 2.6f);
        _actionAnim.Animation = clip;
        _actionShot.FadeInTime = kind is ActionKind.Death ? 0.08f : 0.12f;
        _actionShot.FadeOutTime = kind is ActionKind.Death or ActionKind.ProneDown or ActionKind.SitDown ? 0.05f : 0.25f;
        _tree.Set("parameters/action/request", (int)AnimationNodeOneShot.OneShotRequest.Fire);
        if (kind == ActionKind.Cheer) GetTree().CreateTimer(len).Timeout += () => { if (IsInstanceValid(this) && _actionAnim.Animation == clip) _tree.Set("parameters/action/request", (int)AnimationNodeOneShot.OneShotRequest.FadeOut); };
        switch (kind)
        {
            case ActionKind.Death: SetBase(BaseState.Dead); break;
            case ActionKind.ProneDown: SetBase(BaseState.Prone); break;
            case ActionKind.SitDown: SetBase(BaseState.Sit); break;
            case ActionKind.CastStart: SetBase(BaseState.CastLoop); break;
        }
        return new ActionInfo(len, Mathf.Min(info.HitTime, len), clip);
    }

    public void SetLookTarget(Vector3? worldPoint) { if (_look != null) _look.Target = worldPoint; }
    public void SetFrozen(bool frozen) => _tree.Active = !frozen;
    /// <summary>Jump the current action to its end (used to restore corpses without replaying the death).</summary>
    public void SkipAction() => _tree.Advance(10.0);
    public void AbortAction() => _tree.Set("parameters/action/request", (int)AnimationNodeOneShot.OneShotRequest.FadeOut);
}

/// <summary>Turns head/neck bones towards a world point after animation, with limits and smoothing.
/// Rig-agnostic: works in skeleton space, so it needs no knowledge of bone roll axes.</summary>
public partial class HeadLookModifier : SkeletonModifier3D
{
    public Vector3? Target;
    public bool Enabled = true;
    public float MaxYawDeg = 65f, MaxPitchDeg = 30f, Speed = 5f;
    (int bone, float share)[] _bones = Array.Empty<(int, float)>();
    Vector3 _forward = Vector3.Back;
    float _yaw, _pitch;

    public void Setup(Skeleton3D sk, (string bone, float share)[] bones, Vector3 modelForward)
    {
        _bones = bones.Select(b => (sk.FindBone(b.bone), b.share)).Where(b => b.Item1 >= 0).ToArray();
        _forward = modelForward;
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        var sk = GetSkeleton();
        if (sk == null || _bones.Length == 0) return;
        float yaw = 0, pitch = 0;
        if (Enabled && Target.HasValue)
        {
            var head = sk.GetBoneGlobalPose(_bones[^1].bone).Origin;
            var local = sk.GlobalTransform.AffineInverse() * Target.Value - head;
            if (local.LengthSquared() > 0.01f)
            {
                float fwdSign = _forward.Z >= 0 ? 1f : -1f;
                yaw = Mathf.Atan2(local.X * fwdSign, local.Z * fwdSign);
                pitch = -Mathf.Atan2(local.Y, new Vector2(local.X, local.Z).Length());
                if (Mathf.Abs(yaw) > Mathf.DegToRad(110)) { yaw = 0; pitch = 0; } // behind: don't break the neck
                yaw = Mathf.Clamp(yaw, -Mathf.DegToRad(MaxYawDeg), Mathf.DegToRad(MaxYawDeg));
                pitch = Mathf.Clamp(pitch, -Mathf.DegToRad(MaxPitchDeg), Mathf.DegToRad(MaxPitchDeg));
            }
        }
        float k = 1f - Mathf.Exp(-Speed * (float)delta);
        _yaw = Mathf.Lerp(_yaw, yaw, k); _pitch = Mathf.Lerp(_pitch, pitch, k);
        if (Mathf.Abs(_yaw) < 0.002f && Mathf.Abs(_pitch) < 0.002f) return;
        foreach (var (bone, share) in _bones)
        {
            var g = sk.GetBoneGlobalPose(bone);
            var rot = new Basis(Vector3.Up, _yaw * share) * new Basis(Vector3.Right, _pitch * share * (_forward.Z >= 0 ? 1f : -1f));
            sk.SetBoneGlobalPose(bone, new Transform3D(rot * g.Basis, g.Origin));
        }
    }
}
