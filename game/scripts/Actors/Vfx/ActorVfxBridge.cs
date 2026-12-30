using System;
using System.Linq;
using Godot;

namespace DmGame.Actors.Vfx;

/// <summary>
/// Glue between <see cref="ActorView"/> and <see cref="VfxLibrary"/>. Call <see cref="Install"/> once at start-up;
/// afterwards <c>actor.Cast(target, "fire_bolt", …)</c> launches the matching effect from the caster's hand and
/// reports impact. Helpers cover the common combat beats so the game layer needs one call per engine event.
/// </summary>
public static class ActorVfxBridge
{
    /// <summary>Optional camera-shake sink (strength 0..1) shared by all effects played through the bridge.</summary>
    public static Action<float>? CameraShake;

    public static void Install()
    {
        ActorView.SpellVfx = (caster, spellOrEffect, target, onImpact) =>
        {
            var h = PlaySpell(caster, spellOrEffect, target, null, onImpact);
            return h.ImpactTime;
        };
    }

    static Node SceneOf(ActorView a) => a.GetParent() ?? a.GetTree().CurrentScene;

    /// <summary>Plays the effect for a spell id (or a raw effect id) from caster to a point or target actor.</summary>
    public static VfxHandle PlaySpell(ActorView caster, string spellOrEffect, Vector3 targetFeet, ActorView? targetActor = null, Action? onImpact = null, float scale = 1f)
    {
        string effect = VfxLibrary.EffectIds.Contains(spellOrEffect) ? spellOrEffect : VfxLibrary.EffectForSpell(spellOrEffect);
        bool persistent = VfxLibrary.IsPersistent(effect);
        var p = new VfxParams
        {
            Origin = caster.GlobalPosition, Target = targetFeet, Scale = scale, OnImpact = onImpact, CameraShake = CameraShake,
            OriginHeight = caster.Height * 0.72f, TargetHeight = (targetActor?.Height ?? 1.7f) * 0.6f,
            Follow = persistent ? targetActor ?? (targetFeet.DistanceTo(caster.GlobalPosition) < 0.5f ? caster : null) : null,
        };
        return VfxLibrary.Play(SceneOf(caster), effect, p);
    }

    /// <summary>Melee swing arc from attacker towards the target; call at the attack's hit moment.</summary>
    public static void Slash(ActorView attacker, ActorView target, bool hit, Color? color = null)
    {
        var scene = SceneOf(attacker);
        VfxLibrary.Play(scene, "melee_slash", new VfxParams { Origin = attacker.GlobalPosition, Target = target.GlobalPosition, Color = color, OriginHeight = attacker.Height * 0.65f, TargetHeight = target.Height * 0.6f });
        if (hit) VfxLibrary.Play(scene, "hit_sparks", new VfxParams { Origin = attacker.GlobalPosition, Target = target.GlobalPosition, TargetHeight = target.Height * 0.6f });
        else VfxLibrary.Play(scene, "impact_puff", new VfxParams { Origin = attacker.GlobalPosition, Target = target.GlobalPosition, TargetHeight = target.Height * 0.5f });
    }

    /// <summary>A fist or a foot: no blade in the air, only what it lands on.</summary>
    public static void Punch(ActorView attacker, ActorView target, bool hit) =>
        VfxLibrary.Play(SceneOf(attacker), "impact_puff", new VfxParams { Origin = attacker.GlobalPosition, Target = target.GlobalPosition, TargetHeight = target.Height * (hit ? 0.65f : 0.5f) });

    /// <summary>Arrow/bolt/thrown weapon; onImpact fires when it lands.</summary>
    public static VfxHandle Shot(ActorView attacker, ActorView target, Action? onImpact = null) =>
        VfxLibrary.Play(SceneOf(attacker), "arrow", new VfxParams { Origin = attacker.GlobalPosition, Target = target.GlobalPosition, OnImpact = onImpact, OriginHeight = attacker.Height * 0.75f, TargetHeight = target.Height * 0.6f });

    /// <summary>Self-centred one-shots: "level_up", "buff", "debuff", "undead_dissolve", "cure_wounds"…</summary>
    public static VfxHandle On(ActorView actor, string effectId, Color? color = null) =>
        VfxLibrary.Play(SceneOf(actor), effectId, new VfxParams { Origin = actor.GlobalPosition, Target = actor.GlobalPosition, Color = color, Follow = VfxLibrary.IsPersistent(effectId) ? actor : null, TargetHeight = actor.Height * 0.6f });
}
