using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace DmGame.Actors.Vfx;

/// <summary>Parameters of one effect. Origin and Target are ground (feet) positions; the effect adds hand/chest height itself.</summary>
public sealed record VfxParams
{
    public Vector3 Origin;             // caster / start (world, at the feet)
    public Vector3 Target;             // target point (world, at the feet); == Origin for self effects
    public Color? Color;               // optional override tint
    public float Scale = 1f;           // size multiplier (areas: 1 = the spell's SRD size)
    public float Speed = 1f;           // projectile speed multiplier
    public Node3D? Follow;             // optional node an aura/shell follows
    public Action? OnImpact;           // invoked when the projectile lands / the burst goes off
    public Action<float>? CameraShake; // hook: strength 0..1
    public float OriginHeight = 1.3f;  // hand height of the caster above Origin
    public float TargetHeight = 1.0f;  // chest height of the target above Target
    public float? Duration;            // lifetime of persistent auras (default 6 s) unless Stop() is called
}

/// <summary>Single entry point for combat and spell effects. Everything it spawns frees itself.</summary>
public static partial class VfxLibrary
{
    internal readonly struct Ctx
    {
        public readonly Vector3 O, T, Dir, Right, Hand, Chest, Hit;
        public readonly float Dist, S;
        public Ctx(VfxParams p)
        {
            O = p.Origin; T = p.Target; S = MathF.Max(0.05f, p.Scale);
            var d = T - O; d.Y = 0;
            Dir = d.LengthSquared() > 1e-6f ? d.Normalized() : Vector3.Forward;
            Right = Dir.Cross(Vector3.Up).Normalized();
            Hand = O + Vector3.Up * p.OriginHeight + Dir * 0.45f;
            Chest = T + Vector3.Up * p.TargetHeight;
            Dist = Hand.DistanceTo(Chest);
            // Surface point facing the attacker, so impacts are not buried inside the target's body.
            Hit = Dist > 0.8f ? Chest - Dir * 0.3f : Chest;
        }
        public float Flight(float speed, float min = 0.08f) => MathF.Max(min, Dist / speed);
    }

    private sealed record Def(Func<Ctx, float> Impact, Action<VfxInstance, VfxParams, Ctx, float> Build, bool Persistent = false, bool SpeedScales = false);

    private static readonly Dictionary<string, Def> Defs = new()
    {
        ["melee_slash"] = new(_ => 0.12f, MeleeSlash),
        ["hit_sparks"] = new(_ => 0f, HitSparks),
        ["impact_puff"] = new(_ => 0f, ImpactPuff),
        ["arrow"] = new(c => c.Flight(30f), Arrow, SpeedScales: true),
        ["fire_bolt"] = new(c => c.Flight(20f), FireBolt, SpeedScales: true),
        ["magic_missile"] = new(c => Mathf.Clamp(c.Dist / 13f, 0.4f, 1.0f), MagicMissile, SpeedScales: true),
        ["ray_of_frost"] = new(_ => 0.12f, RayOfFrost),
        ["sacred_flame"] = new(_ => 0.35f, SacredFlame),
        ["guiding_bolt"] = new(c => c.Flight(28f), GuidingBolt, SpeedScales: true),
        ["burning_hands"] = new(_ => 0.25f, BurningHands),
        ["thunderwave"] = new(_ => 0.08f, Thunderwave),
        ["fireball"] = new(c => c.Flight(26f, 0.2f), Fireball, SpeedScales: true),
        ["cure_wounds"] = new(_ => 0.5f, CureWounds),
        ["healing_word"] = new(_ => 0.3f, HealingWord),
        ["bless"] = new(_ => 0.3f, Bless, Persistent: true),
        ["shield_of_faith"] = new(_ => 0.3f, ShieldOfFaith, Persistent: true),
        ["mage_armor"] = new(_ => 0.4f, MageArmor, Persistent: true),
        ["shield"] = new(_ => 0.05f, Shield),
        ["misty_step"] = new(_ => 0.3f, MistyStep),
        ["sleep"] = new(_ => 0.5f, Sleep),
        ["hold_person"] = new(_ => 0.3f, HoldPerson, Persistent: true),
        ["spiritual_weapon"] = new(_ => 0.35f, SpiritualWeapon, Persistent: true),
        ["eldritch_blast"] = new(_ => 0.14f, EldritchBlast),
        ["lightning"] = new(_ => 0.06f, Lightning),
        ["hellish_rebuke"] = new(_ => 0.2f, HellishRebuke),
        ["shapeshift"] = new(_ => 0.6f, Shapeshift),
        ["vines"] = new(_ => 0.35f, Vines),
        ["flaming_sphere"] = new(_ => 0.4f, FlamingSphere, Persistent: true),
        ["moonbeam"] = new(_ => 0.4f, Moonbeam, Persistent: true),
        ["storm_cloud"] = new(_ => 0.4f, StormCloud, Persistent: true),
        ["lightning_strike"] = new(_ => 0.05f, LightningStrike),
        ["spirit_pack"] = new(_ => 0.4f, SpiritPack, Persistent: true),
        ["buff"] = new(_ => 0.3f, Buff),
        ["debuff"] = new(_ => 0.3f, Debuff),
        ["undead_dissolve"] = new(_ => 0.2f, UndeadDissolve),
        ["level_up"] = new(_ => 0.35f, LevelUp),
        ["generic_cast"] = new(_ => 0.5f, GenericCast),
    };

    /// <summary>Spell id (snake_case, SRD names) → effect id. Unknown spells fall back to "generic_cast".</summary>
    public static readonly IReadOnlyDictionary<string, string> SpellEffects = new Dictionary<string, string>
    {
        ["fire_bolt"] = "fire_bolt", ["produce_flame"] = "fire_bolt", ["scorching_ray"] = "fire_bolt",
        ["magic_missile"] = "magic_missile",
        ["ray_of_frost"] = "ray_of_frost",
        ["sacred_flame"] = "sacred_flame",
        ["guiding_bolt"] = "guiding_bolt",
        ["burning_hands"] = "burning_hands",
        ["thunderwave"] = "thunderwave",
        ["fireball"] = "fireball",
        ["cure_wounds"] = "cure_wounds", ["mass_cure_wounds"] = "cure_wounds", ["lesser_restoration"] = "cure_wounds",
        ["healing_word"] = "healing_word", ["mass_healing_word"] = "healing_word",
        ["bless"] = "bless",
        ["shield_of_faith"] = "shield_of_faith",
        ["mage_armor"] = "mage_armor",
        ["shield"] = "shield",
        ["misty_step"] = "misty_step",
        ["sleep"] = "sleep",
        ["hold_person"] = "hold_person",
        // what these call stays in the world by itself (see SummonNodes): the cast is only the gesture
        ["spiritual_weapon"] = "generic_cast", ["flaming_sphere"] = "generic_cast", ["moonbeam"] = "generic_cast", ["call_lightning"] = "generic_cast", ["conjure_animals"] = "generic_cast",
        ["entangle"] = "vines", ["ice_knife"] = "ray_of_frost", ["sleet_storm"] = "ray_of_frost", ["barkskin"] = "buff", ["shillelagh"] = "buff", ["goodberry"] = "buff", ["pass_without_trace"] = "buff", ["protection_from_poison"] = "cure_wounds",
        ["guidance"] = "buff", ["resistance"] = "buff", ["aid"] = "buff", ["heroism"] = "buff",
        ["bane"] = "debuff", ["vicious_mockery"] = "debuff", ["dissonant_whispers"] = "debuff", ["command"] = "debuff",
        ["hideous_laughter"] = "debuff", ["charm_person"] = "sleep", ["suggestion"] = "sleep", ["hypnotic_pattern"] = "sleep", ["starry_wisp"] = "guiding_bolt",
        ["bardic_inspiration"] = "buff", ["inflict_wounds"] = "debuff",
        ["eldritch_blast"] = "eldritch_blast", ["lightning_bolt"] = "lightning", ["shocking_grasp"] = "lightning", ["hellish_rebuke"] = "hellish_rebuke", ["hex"] = "debuff", ["mind_spike"] = "debuff", ["ray_of_enfeeblement"] = "debuff",
        ["vampiric_touch"] = "debuff", ["protection_from_evil_and_good"] = "shield_of_faith", ["sorcerous_burst"] = "fire_bolt", ["chromatic_orb"] = "guiding_bolt",
        ["innate_sorcery"] = "buff", ["blur"] = "buff", ["fear"] = "debuff", ["blindness_deafness"] = "debuff", ["chill_touch"] = "debuff", ["ray_of_sickness"] = "debuff",
    };

    public static IReadOnlyList<string> EffectIds { get; } = Defs.Keys.ToArray();

    public static bool IsPersistent(string effectId) => Defs.TryGetValue(effectId, out var d) && d.Persistent;

    public static string EffectForSpell(string spellId)
    {
        var key = (spellId ?? "").Trim().ToLowerInvariant().Replace(' ', '_').Replace('-', '_').Replace("'", "");
        int colon = key.LastIndexOf(':');
        if (colon >= 0) key = key[(colon + 1)..];
        return SpellEffects.TryGetValue(key, out var e) ? e : "generic_cast";
    }

    public static float ImpactDelay(string effectId, VfxParams p)
    {
        var def = Defs.TryGetValue(effectId ?? "", out var d) ? d : Defs["generic_cast"];
        float t = def.Impact(new Ctx(p));
        return def.SpeedScales ? t / MathF.Max(0.1f, p.Speed) : t;
    }

    public static VfxHandle Play(Node sceneParent, string effectId, VfxParams p)
    {
        try
        {
            var def = Defs.TryGetValue(effectId ?? "", out var d) ? d : Defs["generic_cast"];
            var ctx = new Ctx(p);
            float impact = ImpactDelay(effectId ?? "", p);
            var fx = new VfxInstance { Name = $"Vfx_{effectId}", TopLevel = true, Persistent = def.Persistent };
            sceneParent.AddChild(fx);
            fx.GlobalTransform = Transform3D.Identity;
            def.Build(fx, p, ctx, impact);
            if (def.Persistent) fx.Life = p.Duration ?? 6f;
            if (p.OnImpact != null) fx.At(impact, p.OnImpact);
            return new VfxHandle(fx, impact);
        }
        catch (Exception e)
        {
            GD.PushError($"VfxLibrary.Play({effectId}): {e}");
            try { p.OnImpact?.Invoke(); } catch { /* caller's callback */ }
            return new VfxHandle(null, 0f);
        }
    }

    /// <summary>Unshaded additive billboard material; colour × energy goes above 1 so glow picks it up. One per call (animate AlbedoColor freely).</summary>
    public static StandardMaterial3D MakeGlowQuadMaterial(Color color, float energy, Texture2D? texture = null, bool billboard = true) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        AlbedoTexture = texture ?? VfxTextures.Dot,
        AlbedoColor = new Color(color.R * energy, color.G * energy, color.B * energy, color.A),
        BillboardMode = billboard ? BaseMaterial3D.BillboardModeEnum.Enabled : BaseMaterial3D.BillboardModeEnum.Disabled,
        BillboardKeepScale = true,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        DisableReceiveShadows = true,
    };

    /// <summary>Procedural ring / arcane-circle material for a flat quad (see character_vfx_ring.gdshader).</summary>
    public static ShaderMaterial MakeRingMaterial(Color color, float energy = 3f, float radius = 0.8f, float width = 0.08f, float runes = 0f, float fill = 0f, float spin = 0f, float segments = 0f)
        => VfxInstance.Mat("ring", ("color", color), ("energy", energy), ("radius", radius), ("width", width), ("runes", runes), ("fill", fill), ("spin", spin), ("segments", segments));

    /// <summary>Fresnel + hex shell material for a sphere/capsule (see character_vfx_shell.gdshader).</summary>
    public static ShaderMaterial MakeShellMaterial(Color color, float energy = 3f, float alpha = 1f, float hexScale = 9f, float hexStrength = 0.7f)
        => VfxInstance.Mat("shell", ("color", color), ("energy", energy), ("alpha", alpha), ("hex_scale", hexScale), ("hex_strength", hexStrength));
}
