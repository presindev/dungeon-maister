using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DmGame.Actors;

/// <summary>Data row for a non-humanoid-rig creature.</summary>
public sealed record CreatureDef
{
    public required string Kind { get; init; }
    /// <summary>Model scene, or "" for fully procedural creatures (bats).</summary>
    public string Path { get; init; } = "";
    /// <summary>Target size in metres along <see cref="FitAxis"/> (2 = Z length, 1 = Y height).</summary>
    public float Size { get; init; } = 1f;
    public int FitAxis { get; init; } = 2;
    public Vector3 Stretch { get; init; } = Vector3.One;
    public Color Tint { get; init; } = Colors.White;
    public float TintAmount { get; init; }
    public Color EyeGlow { get; init; } = Colors.Black;
    public float EyeGlowEnergy { get; init; }
    public float Fuzz { get; init; } = 0.4f;
    public string ClipPrefix { get; init; } = "";
    public string Idle { get; init; } = "Idle";
    public string Walk { get; init; } = "Walk";
    public string Run { get; init; } = "";
    public string[] Attacks { get; init; } = { "Attack" };
    public string[] Hits { get; init; } = Array.Empty<string>();
    public string Death { get; init; } = "Death";
    public float WalkSpeed { get; init; } = 1.6f;   // m/s at the final size, for no-slide playback
    public float RunSpeed { get; init; } = 4.5f;
    public float HitFraction { get; init; } = 0.45f;
    public float Hover { get; init; }                // metres above ground (flyers)
    public string StandInNote { get; init; } = "";   // non-empty: this is a stand-in, say so in docs
    public string[] ExtraAnimFiles { get; init; } = Array.Empty<string>();
    public string MainHand { get; init; } = "";
    public string OffHand { get; init; } = "";
    public float HeadScale { get; init; } = 1f;
    public string HeadBone { get; init; } = "";
    /// <summary>Non-empty: a body sculpted and moved in code (<see cref="SculptBeast"/>); Size is then a plain scale.</summary>
    public string Shape { get; init; } = "";
    /// <summary>Non-empty: a swarm of <see cref="Count"/> small creatures of this kind.</summary>
    public string Swarm { get; init; } = "";
    public int Count { get; init; } = 1;             // swarm size for procedural flocks
}

public sealed class CreatureRig
{
    public required Node3D Root { get; init; }      // unparented; faces +Z
    public required Node3D Body { get; init; }      // procedural motion is applied here
    public required CreatureDef Def { get; init; }
    public Skeleton3D? Skeleton;
    public AnimationPlayer? Player;
    public SculptBeast? Beast;
    public readonly List<AnimationPlayer> Crowd = new();   // the members of a swarm
    public float Height = 1f, Length = 1f;
}

/// <summary>Builds animals and monsters from the CC0 legacy Quaternius animals and KayKit skeletons, plus procedural bats.</summary>
public static class CreatureFactory
{
    const string An = "res://assets/kits/characters/quaternius_legacy/animals/";
    const string Kk = "res://assets/kits/characters/kaykit_skeletons/";

    static readonly string[] KayAnims = { Kk + "anim/Rig_Medium_General.glb", Kk + "anim/Rig_Medium_MovementBasic.glb", Kk + "anim/Rig_Medium_CombatMelee.glb", Kk + "anim/Rig_Medium_CombatRanged.glb", Kk + "anim/Rig_Medium_Special.glb" };

    static CreatureDef Skel(string kind, string model, string main, string off, string[] attacks) => new()
    {
        Kind = kind, Path = Kk + "characters/" + model + ".glb", Size = 1.62f, FitAxis = 1, Idle = "Skeletons_Idle", Walk = "Skeletons_Walking", Run = "Running_A",
        Attacks = attacks, Hits = new[] { "Hit_A", "Hit_B" }, Death = "Skeletons_Death", WalkSpeed = 1.15f, RunSpeed = 3.4f, HitFraction = 0.42f,
        ExtraAnimFiles = KayAnims, MainHand = main, OffHand = off, HeadScale = 0.62f, Stretch = new Vector3(0.84f, 1f, 0.84f), HeadBone = "head", Fuzz = 0f,
        EyeGlow = new Color(0.55f, 1f, 0.6f), EyeGlowEnergy = 3f,
    };

    public static readonly Dictionary<string, CreatureDef> Defs = new CreatureDef[]
    {
        new() { Kind = "wolf", Path = An + "Wolf.glb", Size = 1.6f, ClipPrefix = "AnimalArmature|", Run = "Gallop", Hits = new[] { "Idle_HitReact_Left", "Idle_HitReact_Right" }, WalkSpeed = 1.3f, RunSpeed = 5.5f, Tint = new Color("5a5852"), TintAmount = 0.7f },
        new() { Kind = "dire_wolf", Path = An + "Wolf.glb", Size = 2.5f, Stretch = new Vector3(1.12f, 1.08f, 1f), ClipPrefix = "AnimalArmature|", Run = "Gallop", Hits = new[] { "Idle_HitReact_Left", "Idle_HitReact_Right" }, WalkSpeed = 2.0f, RunSpeed = 7.5f, Tint = new Color("2a2a30"), TintAmount = 0.75f, EyeGlow = new Color(1f, 0.35f, 0.1f), EyeGlowEnergy = 3f },
        new() { Kind = "brown_bear", Shape = "brown_bear", Size = 1.12f, WalkSpeed = 1.5f, RunSpeed = 5.0f, Attacks = Array.Empty<string>() },
        new() { Kind = "black_bear", Shape = "black_bear", Size = 0.86f, WalkSpeed = 1.4f, RunSpeed = 4.8f, Attacks = Array.Empty<string>() },
        new() { Kind = "owlbear", Shape = "owlbear", Size = 1.3f, WalkSpeed = 1.6f, RunSpeed = 5.2f, Attacks = Array.Empty<string>() },
        new() { Kind = "boar", Shape = "boar", Size = 0.95f, WalkSpeed = 1.3f, RunSpeed = 5.0f, Attacks = Array.Empty<string>() },
        new() { Kind = "giant_boar", Shape = "boar", Size = 1.7f, WalkSpeed = 1.6f, RunSpeed = 5.5f, Attacks = Array.Empty<string>() },
        new() { Kind = "crocodile", Shape = "crocodile", Size = 1.05f, WalkSpeed = 0.9f, RunSpeed = 2.6f, Attacks = Array.Empty<string>() },
        new() { Kind = "giant_centipede", Shape = "giant_centipede", Size = 1.0f, WalkSpeed = 1.2f, RunSpeed = 3.0f, Attacks = Array.Empty<string>() },
        new() { Kind = "rat", Path = An + "Rat.glb", Size = 0.5f, ClipPrefix = "RatArmature|Rat_", Run = "Run", WalkSpeed = 0.7f, RunSpeed = 2.4f, Tint = new Color("4a3f38"), TintAmount = 0.4f },
        new() { Kind = "swarm_of_rats", Swarm = "rat", Count = 9, Size = 1.5f, WalkSpeed = 1.0f, RunSpeed = 2.6f, Attacks = Array.Empty<string>() },
        new() { Kind = "giant_wolf_spider", Path = An + "Spider.glb", Size = 1.7f, ClipPrefix = "SpiderArmature|Spider_", WalkSpeed = 2.0f, RunSpeed = 4.2f, Fuzz = 0.9f, Tint = new Color("6a5a44"), TintAmount = 0.55f },
        new() { Kind = "giant_rat", Path = An + "Rat.glb", Size = 1.0f, ClipPrefix = "RatArmature|Rat_", Run = "Run", WalkSpeed = 1.2f, RunSpeed = 3.6f, Tint = new Color("5a4a40"), TintAmount = 0.3f },
        new() { Kind = "giant_spider", Path = An + "Spider.glb", Size = 2.4f, ClipPrefix = "SpiderArmature|Spider_", WalkSpeed = 2.2f, RunSpeed = 4.4f, Fuzz = 0.7f, EyeGlow = new Color(1f, 0.1f, 0.05f), EyeGlowEnergy = 2.5f },
        new() { Kind = "snake", Path = An + "Snake.glb", Size = 0.75f, FitAxis = 1, ClipPrefix = "SnakeArmature|Snake_", Death = "", WalkSpeed = 1.0f, RunSpeed = 2.4f, Fuzz = 0f },
        new() { Kind = "giant_snake", Path = An + "Snake_angry.glb", Size = 1.7f, FitAxis = 1, ClipPrefix = "SnakeArmature|Snake_", Death = "", WalkSpeed = 1.6f, RunSpeed = 3.2f, Fuzz = 0f, Tint = new Color("3a5a2a"), TintAmount = 0.4f },
        new() { Kind = "giant_wasp", Path = An + "Wasp.glb", Size = 1.1f, ClipPrefix = "WaspArmature|Wasp_", Idle = "Flying", Walk = "Flying", Hover = 1.1f, WalkSpeed = 3f, RunSpeed = 6f, Fuzz = 0f },
        new() { Kind = "bat", Hover = 1.5f, Count = 1, Size = 1.1f, WalkSpeed = 4f, RunSpeed = 7f, Attacks = Array.Empty<string>(), StandInNote = "procedural body and flapping membrane wings" },
        new() { Kind = "swarm_of_bats", Hover = 1.3f, Count = 16, Size = 0.38f, WalkSpeed = 4f, RunSpeed = 7f, Attacks = Array.Empty<string>(), StandInNote = "procedural flock" },
        Skel("skeleton", "Skeleton_Warrior", "skel_blade", "skel_shield", new[] { "Melee_1H_Attack_Chop", "Melee_1H_Attack_Slice_Diagonal", "Melee_1H_Attack_Stab" }),
        Skel("skeleton_minion", "Skeleton_Minion", "skel_axe", "", new[] { "Melee_1H_Attack_Chop", "Melee_1H_Attack_Slice_Horizontal" }),
        Skel("skeleton_archer", "Skeleton_Rogue", "skel_crossbow", "", new[] { "Ranged_1H_Shoot" }),
        Skel("skeleton_mage", "Skeleton_Mage", "skel_staff", "", new[] { "Ranged_Magic_Shoot" }),
    }.ToDictionary(d => d.Kind);

    public static bool Has(string kind) => Defs.ContainsKey(kind);
    public static IEnumerable<string> Kinds => Defs.Keys;

    public static CreatureRig Build(string kind)
    {
        var def = Defs.TryGetValue(kind, out var d) ? d : Defs["wolf"];
        var root = new Node3D { Name = "Creature_" + def.Kind };
        var body = new Node3D { Name = "Body" };
        root.AddChild(body);
        var rig = new CreatureRig { Root = root, Body = body, Def = def };
        if (def.Shape != "")
        {
            rig.Beast = SculptBeast.Create(def.Shape, def.Size);
            body.AddChild(rig.Beast);
            rig.Height = rig.Beast.Height; rig.Length = rig.Beast.Length;
            CharMaterials.ForEachMesh(root, mi => mi.ExtraCullMargin = 1.5f);
            return rig;
        }
        if (def.Swarm != "")
        {
            var rng = new LookRng(977UL);
            for (int i = 0; i < def.Count; i++)
            {
                var one = Build(def.Swarm);
                float a = i * 2.4f, rad = def.Size * 0.5f * Mathf.Sqrt(i / (float)def.Count);
                one.Root.Position = new Vector3(Mathf.Cos(a) * rad, 0, Mathf.Sin(a) * rad);
                one.Root.Rotation = new Vector3(0, rng.Range(-0.7f, 0.7f), 0);
                one.Root.Scale = Vector3.One * rng.Range(0.8f, 1.15f);
                body.AddChild(one.Root);
                if (one.Player is not { } pl) continue;
                string walk = one.Def.ClipPrefix + one.Def.Walk;
                if (!pl.HasAnimation(walk)) continue;
                pl.GetAnimation(walk).LoopMode = Animation.LoopModeEnum.Linear;
                pl.Play(walk); pl.Seek(rng.Range(0f, 0.8f)); pl.SpeedScale = rng.Range(0.6f, 1.1f);
                rig.Crowd.Add(pl);
            }
            rig.Height = 0.45f; rig.Length = def.Size;
            return rig;
        }
        if (def.Path == "")
        {
            var flock = new BatFlock { Name = "Bats" };
            flock.Setup(def.Count, def.Size, def.Hover);
            body.AddChild(flock);
            rig.Height = def.Hover + 0.5f; rig.Length = def.Count > 1 ? 1.6f : def.Size;
            return rig;
        }
        var model = GD.Load<PackedScene>(def.Path).Instantiate<Node3D>();
        body.AddChild(model);
        rig.Skeleton = model.FindChildren("*", "Skeleton3D", true, false).OfType<Skeleton3D>().FirstOrDefault();
        rig.Player = model.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();

        if (def.ExtraAnimFiles.Length > 0)
        {
            if (rig.Player == null) { rig.Player = new AnimationPlayer { Name = "AnimationPlayer" }; model.AddChild(rig.Player); }
            rig.Player.RootNode = rig.Player.GetPathTo(model);
            rig.Player.AddAnimationLibrary("x", ExtraLibrary(def.ExtraAnimFiles));
        }
        if (rig.Skeleton != null && def.HeadBone != "" && def.HeadScale != 1f)
        {
            int hb = rig.Skeleton.FindBone(def.HeadBone);
            if (hb >= 0) rig.Skeleton.SetBonePoseScale(hb, Vector3.One * def.HeadScale);
        }

        // materials
        CharMaterials.ConvertAll(model, $"creature|{def.Kind}", (m, src) =>
        {
            string n = (src?.ResourceName ?? "").ToLowerInvariant();
            bool eye = n.Contains("eye") || n.Contains("glow");
            var c = m.GetShaderParameter("base_color").AsColor();
            bool flat = m.GetShaderParameter("albedo_tex").As<Texture2D>() == null;
            if (eye && def.EyeGlowEnergy > 0)
            {
                m.SetShaderParameter("base_color", def.EyeGlow); m.SetShaderParameter("emission_color", def.EyeGlow); m.SetShaderParameter("emission_energy", def.EyeGlowEnergy);
                return;
            }
            if (flat)
            {
                // legacy models: flat colours with odd metallic values — make them matte, slightly richer
                m.SetShaderParameter("metallic", 0f);
                m.SetShaderParameter("roughness", eye ? 0.2f : 0.82f);
                if (!eye) c = c.Lerp(def.Tint * (0.35f + c.Luminance * 2.2f), def.TintAmount);
                m.SetShaderParameter("base_color", c);
            }
            else if (def.TintAmount > 0) m.SetShaderParameter("base_color", c.Lerp(def.Tint, def.TintAmount));
            m.SetShaderParameter("fuzz", eye ? 0f : def.Fuzz);
        });

        // size normalisation: feet on the ground, centred, target size along the fit axis
        var bb = ItemCatalog.TreeAabb(model);
        float s = def.Size / Mathf.Max(bb.Size[def.FitAxis], 1e-4f);
        if (def.HeadScale < 1f && def.FitAxis == 1) s *= 1f + (1f - def.HeadScale) * 0.25f;
        var scale = def.Stretch * s;
        model.Scale = scale;
        model.Position = new Vector3(-bb.GetCenter().X * scale.X, -bb.Position.Y * scale.Y + def.Hover, -bb.GetCenter().Z * scale.Z);
        rig.Height = bb.Size.Y * scale.Y + def.Hover; rig.Length = bb.Size.Z * scale.Z;

        if (rig.Skeleton != null && (def.MainHand != "" || def.OffHand != ""))
        {
            void Put(string id, string bone)
            {
                var item = ItemCatalog.Instantiate(id);
                if (item == null || rig.Skeleton.FindBone(bone) < 0) return;
                var att = AddOns.Attach(rig.Skeleton, bone, "Slot_" + bone.Replace('.', '_'));
                att.AddChild(item);
            }
            Put(def.MainHand, "handslot.r");
            Put(def.OffHand, "handslot.l");
        }
        CharMaterials.ForEachMesh(root, mi => mi.ExtraCullMargin = 1.5f);
        return rig;
    }

    static readonly Dictionary<string, AnimationLibrary> ExtraLibs = new();

    static AnimationLibrary ExtraLibrary(string[] files)
    {
        string key = string.Join("|", files);
        if (ExtraLibs.TryGetValue(key, out var lib)) return lib;
        lib = new AnimationLibrary();
        foreach (var f in files)
        {
            var scene = GD.Load<PackedScene>(f);
            if (scene == null) continue;
            var inst = scene.Instantiate();
            var ap = inst.FindChildren("*", "AnimationPlayer", true, false).OfType<AnimationPlayer>().FirstOrDefault();
            if (ap != null)
                foreach (var name in ap.GetAnimationList())
                {
                    if (name.ToString().Contains("T-Pose") || lib.HasAnimation(name)) continue;
                    var a = ap.GetAnimation(name);
                    // drop scale tracks so bone-scale reproportioning survives
                    for (int t = a.GetTrackCount() - 1; t >= 0; t--)
                        if (a.TrackGetType(t) == Animation.TrackType.Scale3D) a.RemoveTrack(t);
                    lib.AddAnimation(name, a);
                }
            inst.Free();
        }
        ExtraLibs[key] = lib;
        return lib;
    }
}

/// <summary>Clip-map animation for creatures, with procedural fallbacks (lunge, squash, tip-over) where a clip is missing.</summary>
public partial class CreatureAnimator : Node, IActorAnimator
{
    CreatureRig _rig = null!;
    BaseState _base = BaseState.Idle;
    MoveKind _moveKind;
    string _current = "";
    int _cursor;
    Tween? _proc;
    double _actionUntil;
    double _clock;
    float _phase;
    HeadLookModifier? _look;
    public BaseState Base => _base;

    public static CreatureAnimator Attach(CreatureRig rig)
    {
        var a = new CreatureAnimator { Name = "Animator" };
        a._rig = rig;
        rig.Root.AddChild(a);
        a._phase = (float)GD.RandRange(0, 6.28);
        foreach (var loop in new[] { rig.Def.Idle, rig.Def.Walk, rig.Def.Run })
        {
            var an = a.Find(loop);
            if (an != null) rig.Player!.GetAnimation(an).LoopMode = Animation.LoopModeEnum.Linear;
        }
        if (rig.Skeleton != null && rig.Def.HeadBone != "")
        {
            a._look = new HeadLookModifier { Name = "HeadLook", MaxYawDeg = 50 };
            rig.Skeleton.AddChild(a._look);
            a._look.Setup(rig.Skeleton, new[] { (rig.Def.HeadBone, 1f) }, Vector3.Back);
        }
        a.PlayLoop(rig.Def.Idle);
        if (rig.Player != null) rig.Player.Advance(GD.RandRange(0, 2.0));
        return a;
    }

    string? Find(string clip)
    {
        if (clip == "" || _rig.Player == null) return null;
        foreach (var cand in new[] { _rig.Def.ClipPrefix + clip, "x/" + clip, clip })
            if (_rig.Player.HasAnimation(cand)) return cand;
        return null;
    }

    void PlayLoop(string clip, float speed = 1f, float blend = 0.25f)
    {
        var name = Find(clip);
        if (name == null || _rig.Player == null) return;
        if (_current != name) { _rig.Player.Play(name, blend); _current = name; }
        _rig.Player.SpeedScale = speed;
    }

    public override void _Process(double delta)
    {
        _clock += delta;
        if (_base is BaseState.Dead) return;
        // breathing / hover bob for creatures (subtle; flyers more)
        float amp = _rig.Def.Hover > 0 ? 0.08f : 0.0f;
        if (_proc == null || !_proc.IsRunning())
            _rig.Body.Position = new Vector3(_rig.Body.Position.X, amp * Mathf.Sin((float)_clock * 3.1f + _phase), _rig.Body.Position.Z);
        if (_actionUntil > 0 && _clock >= _actionUntil) { _actionUntil = 0; ApplyBase(0.2f); }
    }

    void ApplyBase(float blend)
    {
        var d = _rig.Def;
        switch (_base)
        {
            case BaseState.Move: PlayLoop(_moveKind == MoveKind.Jog && Find(d.Run) != null ? d.Run : d.Walk, _moveScale, blend); break;
            case BaseState.Sneak: PlayLoop(_moveScale > 0 ? d.Walk : d.Idle, 0.6f, blend); break;
            case BaseState.Dead: break;
            default: PlayLoop(d.Idle, _base == BaseState.Stunned ? 0.4f : 1f, blend); break;
        }
    }

    float _moveScale = 1f;

    public void SetBase(BaseState state)
    {
        if (state == _base) return;
        bool wasDown = _base is BaseState.Dead or BaseState.Prone;
        _base = state;
        if (state == BaseState.Prone) { TipOver(true); return; }
        if (wasDown && state != BaseState.Dead) TipOver(false);
        if (state is not (BaseState.Move or BaseState.Sneak)) _moveScale = 1f; else if (state == BaseState.Sneak) _moveScale = 0f;
        if (_actionUntil <= 0) ApplyBase(0.25f);
        if (_look != null) _look.Enabled = state is not (BaseState.Dead or BaseState.Prone);
    }

    public void SetLocomotion(MoveKind kind, float timeScale)
    {
        _moveKind = kind; _moveScale = timeScale;
        _base = kind == MoveKind.Sneak ? BaseState.Sneak : BaseState.Move;
        if (_actionUntil <= 0) ApplyBase(0.2f);
    }

    public float NaturalSpeed(MoveKind kind) => kind switch { MoveKind.Jog => Find(_rig.Def.Run) != null ? _rig.Def.RunSpeed : _rig.Def.WalkSpeed * 1.8f, MoveKind.Sneak => _rig.Def.WalkSpeed * 0.6f, _ => _rig.Def.WalkSpeed };
    public float StepInterval(MoveKind kind) => kind == MoveKind.Jog ? 0.22f : 0.35f;
    public int VariantCount(ActionKind kind) => kind is ActionKind.MeleeAttack ? Math.Max(1, _rig.Def.Attacks.Length) : kind is ActionKind.Hit ? Math.Max(1, _rig.Def.Hits.Length) : 1;
    public void SetLookTarget(Vector3? worldPoint) { if (_look != null) _look.Target = worldPoint; }
    public void SetFrozen(bool frozen) { if (_rig.Player != null) { if (frozen) _rig.Player.Pause(); else _rig.Player.Play(); } SetProcess(!frozen); _rig.Beast?.SetProcess(!frozen); foreach (var p in _rig.Crowd) { if (frozen) p.Pause(); else p.Play(); } }

    Tween NewProc()
    {
        _proc?.Kill();
        _proc = CreateTween();
        return _proc;
    }

    void TipOver(bool down)
    {
        _rig.Beast?.SetDead(down);
        if (_rig.Crowd.Count > 0)
        {
            // a swarm does not keel over as one: each member drops where it is
            foreach (var p in _rig.Crowd) { if (down) p.Pause(); else p.Play(); }
            foreach (var c in _rig.Body.GetChildren().OfType<Node3D>()) c.Rotation = new Vector3(0, c.Rotation.Y, down ? Mathf.Pi : 0f);
            foreach (var c in _rig.Body.GetChildren().OfType<Node3D>()) c.Position = new Vector3(c.Position.X, down ? 0.14f : 0f, c.Position.Z);
            return;
        }
        var t = NewProc();
        float lift = _rig.Height * 0.25f;
        t.SetParallel();
        t.TweenProperty(_rig.Body, "rotation:z", down ? Mathf.Pi * 0.5f : 0f, 0.45f).SetTrans(Tween.TransitionType.Back).SetEase(down ? Tween.EaseType.In : Tween.EaseType.Out);
        t.TweenProperty(_rig.Body, "position:y", down ? lift - _rig.Def.Hover : 0f, 0.45f);
    }

    ActionInfo OneShot(string? clip, float fallbackLen, float hitFrac, Action procedural)
    {
        if (clip != null && _rig.Player != null)
        {
            float len = (float)_rig.Player.GetAnimation(clip).Length;
            _rig.Player.Play(clip, 0.12f);
            _rig.Player.Seek(0, true);
            _rig.Player.SpeedScale = 1f;
            _current = clip;
            _actionUntil = _clock + len - 0.05f;
            return new ActionInfo(len, len * hitFrac, clip);
        }
        procedural();
        return new ActionInfo(fallbackLen, fallbackLen * hitFrac, "procedural");
    }

    public ActionInfo Play(ActionKind kind, int variant = -1)
    {
        var d = _rig.Def;
        switch (kind)
        {
            case ActionKind.MeleeAttack: case ActionKind.MeleeAttackTwoHanded: case ActionKind.UnarmedAttack: case ActionKind.ShieldBash:
            case ActionKind.RangedAttack: case ActionKind.CastRelease:
            {
                string? clip = d.Attacks.Length > 0 ? Find(d.Attacks[(variant < 0 ? _cursor++ : variant) % d.Attacks.Length]) : null;
                if (kind == ActionKind.CastRelease) clip = Find("Ranged_Magic_Shoot") ?? clip;
                return OneShot(clip, 0.6f, d.HitFraction, () =>
                {
                    // lunge forward and back
                    _rig.Beast?.Strike(0.6f);
                    var t = NewProc();
                    float reach = Mathf.Max(0.5f, _rig.Length * 0.45f);
                    t.TweenProperty(_rig.Body, "position:z", -0.15f * reach, 0.12f);
                    t.TweenProperty(_rig.Body, "position:z", reach, 0.14f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                    t.TweenProperty(_rig.Body, "position:z", 0f, 0.3f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.InOut);
                });
            }
            case ActionKind.CastStart:
                return OneShot(Find("Ranged_Magic_Raise") ?? Find("Ranged_Magic_Spellcasting"), 0.4f, 0.5f, () => { });
            case ActionKind.Hit: case ActionKind.BlockHit: case ActionKind.Dodge:
            {
                string? clip = kind == ActionKind.Dodge ? Find("Melee_Block") : d.Hits.Length > 0 ? Find(d.Hits[(variant < 0 ? _cursor++ : variant) % d.Hits.Length]) : null;
                // squash always accompanies a hit: it reads at tactical distance where clips are subtle
                var t = NewProc();
                if (kind == ActionKind.Dodge)
                {
                    t.TweenProperty(_rig.Body, "position:x", 0.35f, 0.12f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
                    t.TweenProperty(_rig.Body, "position:x", 0f, 0.25f);
                }
                else
                {
                    t.TweenProperty(_rig.Body, "scale", new Vector3(1.18f, 0.8f, 1.12f), 0.07f);
                    t.TweenProperty(_rig.Body, "scale", Vector3.One, 0.28f).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
                }
                return OneShot(clip, 0.4f, 0.2f, () => { });
            }
            case ActionKind.Death:
            {
                _base = BaseState.Dead;
                if (_look != null) _look.Enabled = false;
                var clip = Find(d.Death);
                var info = OneShot(clip, 0.7f, 0.5f, () =>
                {
                    _rig.Player?.Pause();
                    TipOver(true);
                    if (_rig.Def.Path == "") // flock: fall and scatter
                        foreach (var f in _rig.Body.GetChildren().OfType<BatFlock>()) f.Drop();
                });
                _actionUntil = 0; // hold the last frame
                return info;
            }
            case ActionKind.ProneDown: SetBase(BaseState.Prone); return new ActionInfo(0.45f, 0.4f, "procedural");
            case ActionKind.ProneUp: SetBase(BaseState.Idle); return new ActionInfo(0.45f, 0.4f, "procedural");
            case ActionKind.Taunt: case ActionKind.Cheer:
                return OneShot(Find("Skeletons_Taunt") ?? Find("Jump") ?? Find("Eating"), 0.6f, 0.5f, () =>
                {
                    var t = NewProc();
                    t.TweenProperty(_rig.Body, "position:y", 0.3f, 0.15f); t.TweenProperty(_rig.Body, "position:y", 0f, 0.2f);
                });
            default:
                return OneShot(Find("Interact") ?? Find("Eating"), 0.5f, 0.5f, () => { });
        }
    }
}

/// <summary>One bat or a swarm: procedural bodies with flapping membrane wings on wandering orbits.</summary>
public partial class BatFlock : Node3D
{
    readonly List<(Node3D node, Node3D wl, Node3D wr, float phase, float radius, float speed, float height)> _bats = new();
    double _t;
    bool _dropped;
    static ArrayMesh? _wing;

    static ArrayMesh Wing()
    {
        if (_wing != null) return _wing;
        // membrane wing in the XZ plane, root at origin, tip at +X; scalloped trailing edge
        var v = new List<Vector3> { new(0, 0, 0.12f), new(0.45f, 0, 0.2f), new(1f, 0, 0.05f), new(0.78f, 0, -0.18f), new(0.55f, 0, -0.08f), new(0.4f, 0, -0.26f), new(0.2f, 0, -0.1f), new(0, 0, -0.22f) };
        var idx = new List<int>();
        for (int i = 1; i < v.Count - 1; i++) { idx.Add(0); idx.Add(i); idx.Add(i + 1); }
        var n = Enumerable.Repeat(Vector3.Up, v.Count).ToArray();
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = v.ToArray(); arr[(int)Mesh.ArrayType.Normal] = n; arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        _wing = new ArrayMesh(); _wing.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        return _wing;
    }

    public void Setup(int count, float wingspan, float hover)
    {
        var bodyMat = CharMaterials.Flat(new Color("2a2226"), 0.85f, 0, 0.8f);
        var wingMat = CharMaterials.Flat(new Color("3a2a30"), 0.7f, 0, 0.3f);
        var eyeMat = CharMaterials.Flat(new Color(1f, 0.3f, 0.1f), 0.3f, 0, 0, new Color(1f, 0.3f, 0.1f), 3f);
        var rng = new LookRng((ulong)count * 7919UL + 13);
        for (int i = 0; i < count; i++)
        {
            var bat = new Node3D();
            float s = wingspan * 0.5f * (count > 1 ? rng.Range(0.8f, 1.2f) : 1f);
            bat.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 10, Rings = 6 }, Scale = new Vector3(0.22f, 0.2f, 0.42f) * s, MaterialOverride = bodyMat });
            bat.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 8, Rings = 5 }, Scale = Vector3.One * 0.2f * s, Position = new Vector3(0, 0.05f, 0.22f) * s, MaterialOverride = bodyMat });
            foreach (int e in new[] { -1, 1 })
            {
                bat.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.001f, BottomRadius = 0.05f, Height = 0.16f, RadialSegments = 5 }, Scale = Vector3.One * s, Position = new Vector3(e * 0.07f, 0.17f, 0.2f) * s, MaterialOverride = bodyMat });
                bat.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 6, Rings = 3 }, Scale = Vector3.One * 0.035f * s, Position = new Vector3(e * 0.05f, 0.08f, 0.31f) * s, MaterialOverride = eyeMat });
            }
            var wl = new Node3D(); var wr = new Node3D();
            wl.AddChild(new MeshInstance3D { Mesh = Wing(), Scale = Vector3.One * s, MaterialOverride = wingMat });
            wr.AddChild(new MeshInstance3D { Mesh = Wing(), Scale = new Vector3(-s, s, s), MaterialOverride = wingMat });
            bat.AddChild(wl); bat.AddChild(wr);
            AddChild(bat);
            _bats.Add((bat, wl, wr, rng.Range(0, 6.28f), count > 1 ? rng.Range(0.25f, 0.85f) : 0f, rng.Range(1.6f, 2.8f) * (rng.Chance(0.5f) ? 1 : -1), hover + (count > 1 ? rng.Range(-0.5f, 0.5f) : 0f)));
        }
    }

    public void Drop() => _dropped = true;

    public override void _Process(double delta)
    {
        _t += delta;
        float t = (float)_t;
        for (int i = 0; i < _bats.Count; i++)
        {
            var b = _bats[i];
            if (_dropped)
            {
                if (b.node.Position.Y > 0.06f) { b.node.Position += new Vector3(0, -3.5f * (float)delta, 0); b.node.Rotation += new Vector3(4f, 0, 3f) * (float)delta; }
                continue;
            }
            float a = b.phase + t * b.speed;
            var pos = new Vector3(Mathf.Cos(a) * b.radius, b.height + 0.18f * Mathf.Sin(t * 2.3f + b.phase * 3f), Mathf.Sin(a * 1.31f) * b.radius);
            var prev = b.node.Position;
            b.node.Position = pos;
            var vel = pos - prev;
            if (b.radius > 0 && vel.LengthSquared() > 1e-8f) b.node.Rotation = new Vector3(0, Mathf.Atan2(vel.X, vel.Z), 0);
            float flap = Mathf.Sin(t * (b.radius > 0 ? 22f : 11f) + b.phase) * 0.9f;
            b.wl.Rotation = new Vector3(0, 0, flap);
            b.wr.Rotation = new Vector3(0, 0, -flap);
        }
    }
}
