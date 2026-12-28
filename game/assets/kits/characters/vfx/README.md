# Combat and spell VFX (`game/assets/kits/characters/vfx`)

Sprites used by `game/scripts/Actors/Vfx` (`VfxLibrary`).

| File | Source | Licence | Used for |
|---|---|---|---|
| `smoke_04.png`, `smoke_07.png` | Kenney Particle Pack 1.1, `PNG_Transparent/` (https://kenney.nl/assets/particle-pack) | CC0 1.0, `License_Kenney_ParticlePack.txt` | dust puffs, explosion smoke, mist |
| `flame_01.png`, `fire_01.png` | same pack | CC0 1.0 | flame trails, Burning Hands, Fireball |

Files are unmodified copies (512×512, 8-bit palette PNG, white on transparent). Everything else the effects draw is procedural: dot, spark, star, shard and ring sprites are generated at runtime in `VfxTextures`, and rings, arcane circles, wards, beams, slash arcs, the fireball body, the spectral weapon and status glyphs are the `game/shaders/character_vfx_*.gdshader` shaders.

## Adding an effect

1. In `VfxEffects.cs` write `private static void MyEffect(VfxInstance fx, VfxParams p, Ctx c, float impact)`. `c` gives `O`/`T` (feet), `Hand`, `Chest`, `Hit` (target surface facing the caster), `Dir`, `Right`, `Dist` and `S` (scale). Build with the kit: `fx.Emit(new P { … })` for particles, `fx.Glow`, `fx.Ground(MakeRingMaterial(…))`, `Beam`, `fx.Flash`/`fx.Lamp` for lights, `fx.Projectile` for anything that flies, and `fx.At` / `fx.After` / `fx.Track` / `fx.Tween` / `fx.Loop` for timing. Set `fx.Life` (seconds until the instance frees itself). For effects that sit on an actor call `Anchor(fx, p, p.Target)` first and use positions local to the actor.
2. Register it in `Defs` in `VfxLibrary.cs`: `["my_effect"] = new(c => impactSeconds, MyEffect)`; add `Persistent: true` for auras that run until `Stop()` and `SpeedScales: true` when the impact time is a flight time.
3. Map spells to it in `VfxLibrary.SpellEffects`.
4. Check it: `DM_VFX=my_effect DM_SHOT_DIR=/some/dir "$GODOT" --path game --resolution 1600x900 res://scenes/lab/ActorVfxLab.tscn` (add `DM_VFX_CAM=close` for the low camera). `DM_VFX=all` rewrites `docs/gallery/actors-vfx-*.png`.

Rules that keep effects readable: colour × energy above 1 so glow picks it up; keep big additive stacks at low energy or they clip to white; spawn impacts at `c.Hit`, not `c.Chest`, or the body hides them; give particles a generous `P.Aabb`; trail emitters on projectiles use `.Smear(speed)`.
