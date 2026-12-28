# Dungeon mAIster — Godot client (`game/`)

One section per subsystem; append, do not overwrite.

## Actors

Characters, creatures, animation, portraits and combat VFX live in `scripts/Actors` (namespace `DmGame.Actors`), with assets in `assets/kits/characters` and shaders in `shaders/character*.gdshader`. Art never decides rules: the engine resolves an action, then the game layer plays it on an `ActorView`.

### Using an actor

```csharp
var a = new ActorView();
parent.AddChild(a);
a.ConfigureKind("goblin", seed, "Snik");   // archetype or creature kind; or Configure(ActorLook, name) / Configure(creatureKind, name)
a.SetCell(new GridPos(4, 7));              // 1 cell = ActorView.CellSize = 2.0 m; CellToWorld(GridPos) is static
await a.MoveAlong(cells, MoveKind.Jog);    // GridPos or Vector3 path; Footstep event fires per step
await a.Attack(target.GlobalPosition, AttackKind.Melee, onHitMoment: () => target.PlayHit());
await a.Cast(point, "fire_bolt", channelSeconds: 0.3f, onRelease: null, onImpact: () => target.PlayHit());
await a.Die();                             // Die(dissolve: true) for undead; Revive(), SetDeadImmediate() for loading saves
```

Other calls: `Facing`, `FaceTowards`, `LookAtPoint` (head look-at), `PeekHitTime`, `PlayDodge`, `SetProne`, `PlayAction(ActionKind)`, `SetTalking`, `SetSitting`, `Say(text)` (raises `Said`; `BubbleAnchor` is the Marker3D for the speech bubble), `SetHighlight(ActorHighlight.Hover|Selected|Enemy|Ally)` (fresnel rim), `SetStealth`, `Flash`, `SetConditionVisual(id, on)`, `Equip(main, off)`, `AimPoint`, `Height`, `Radius`, and the flags `InCombat`, `Wounded`, `IsDead`, `IsProne`, `IsMoving`. The forward axis of an `ActorView` is −Z.

`Attack` returns when the animation ends; `onHitMoment` fires at the clip's contact frame, which is measured from the clip (furthest forward reach of the weapon hand) and exposed as `ActionInfo.HitTime`. Movement speed comes from the measured stride of the walk/jog clip, so feet do not slide.

For spell and weapon effects call `Vfx.ActorVfxBridge.Install()` once at start-up. After that `Cast` launches the mapped effect from the caster's hand. `ActorVfxBridge.Slash`, `Shot`, `On` and `PlaySpell` cover the other combat beats, and `VfxLibrary.Play(parent, effectId, VfxParams)` is the low-level call. The spell → effect table is `VfxLibrary.SpellEffects`; unknown spells fall back to `generic_cast`.

Portraits: `await PortraitStudio.Get(anyNode).RenderKind(kind, seed, 256, PortraitMood.Friendly)` returns a cached `Texture2D` (also `Render(look, …)`, `RenderCreature(kind, …)`, `TryGetCached`, `ClearCache`). Sizes 256 and 512 are tested.

### What exists

| Group | Kinds | How it is built |
|---|---|---|
| Player classes | `fighter`, `rogue`, `wizard`, `cleric` | Quaternius universal body + modular outfit parts, recoloured by shader, plus procedural add-ons and held items |
| Townsfolk | `commoner`, `villager`, `guard`, `noble`, `merchant`, `innkeeper`, `priest` | same; `Archetypes.FromSeed(seed, archetype)` varies body, skin, hair, beard, colours, proportions and props |
| Humanoid foes | `bandit`, `cultist`, `zombie`, `ghoul`, `shadow`, `animated_armor` | same rig; zombie/ghoul use the zombie clips, shadow uses the ghost shader, animated armour is an all-metal recolour with a closed helm |
| Goblinoids and giants | `goblin`, `kobold`, `hobgoblin`, `bugbear`, `orc`, `ogre` | **stand-ins**: the human body with skin recolour, bone-scale proportions and procedural ears, tusks, snout, horns and tail |
| Skeletons | `skeleton`, `skeleton_minion`, `skeleton_archer`, `skeleton_mage` | KayKit skeletons with their own clips. **Different art style** (chunky, cartoon) from the humanoids |
| Beasts | `wolf`, `dire_wolf`, `giant_rat`, `giant_spider`, `snake`, `giant_snake`, `giant_wasp` | Quaternius legacy animals with their clips; missing clips are filled procedurally (lunge, squash, tip-over) |
| Beast stand-ins | `bear`, `owlbear` | **weak stand-ins**: a stretched, recoloured canine (owlbear adds a beak and crest). Replace when a CC0 bear exists |
| Bats | `bat`, `swarm_of_bats` | fully procedural `BatFlock` |

Animation states (humanoids): Idle, IdleCombat, IdleWounded, IdleFoldArms, Walk, Jog, Sneak, Talk, Sit, SitTalk, CastLoop, Block, Dead, Prone, Stunned as base states; melee (3 one-handed variants, two-handed, unarmed, shield bash), ranged, CastStart, CastRelease, Hit (2 flinches; variant 2 is a knock-down played only on request), Dodge, BlockHit, Death, ProneDown/Up, Interact, PickUp, OpenChest, Drink, SitDown/StandUp, Cheer, Taunt, Yes, No as one-shots. **Ranged is an overhand throw**: the library has no bow draw, so archers throw.

Condition visuals (`ActorConditions.Known`): poisoned, frightened, stunned, invisible, restrained, blessed, burning, charmed, paralyzed, petrified, sleeping, hasted, cursed, concentrating, blinded.

### Adding things

- **Archetype**: add a `case` in `Archetypes.FromSeed` (`ActorLook.cs`) that fills an `ActorLook` (outfit slots `""`, `"Peasant"`, `"Ranger"`; colours; proportions; `AddOns` csv; `MainHand`/`OffHand` item ids) and add the name to the matching list. `ActorLook.ToText()/FromText()` round-trips a look for saves.
- **Held item**: add an `ItemDef` row in `ItemCatalog.cs` (path, kind, length in metres, grip point along the handle, flip/roll). Items are normalised to grip space: +Y along the blade, X wide, Z thin. Check it with `DM_LAB=items`.
- **Add-on** (ears, hat, cloak…): add a `case` in `AddOns.Build`; skinned cloth uses `SkinnedCloth.Robe/Sheet`.
- **Creature**: add a `CreatureDef` in `CreatureFactory.Defs` (model path, target size and fit axis, clip prefix and clip names, speeds, tint). Clips that are missing fall back to procedural motion.
- **Condition**: add a `case` in `ActorConditions.Build` and the id to `Known`.
- **Effect**: see `assets/kits/characters/vfx/README.md`.

### Lab and gallery

`scenes/lab/ActorLab.tscn` is driven by environment variables and needs a real window:

```sh
. tools/env.sh
DM_LAB=lineup,attacks,states,conditions,portraits,skirmish,perf "$GODOT" --path game --resolution 1600x900 res://scenes/lab/ActorLab.tscn
```

Modes: `lineup`, `attacks`, `states` (`DM_ARCH=wizard` picks the actor), `conditions` (`DM_COND=a,b` filters), `portraits`, `skirmish`, `perf`, `items`, `one` (`DM_ARCH`, `DM_SEED`), `clip` (`DM_CLIP=Walk,Sword_Attack` prints length, hit time and stride). `DM_OUT` sets the output folder (default `docs/gallery`). VFX sheets come from `scenes/lab/ActorVfxLab.tscn` (`DM_VFX=all`). Output: `docs/gallery/actors-*.png`.

Measured on this Mac mini at 1600×900 with 20 mixed actors jogging (`DM_LAB=perf`): GPU 6.8–8.9 ms and render CPU 0.7–1.4 ms per frame, 1.36 M triangles, 1038 draw calls; first build of the 20 actors 1.0 s cold (asset loads), about 25 ms once assets are cached. There are no LODs and every outfit part is its own draw call, so triangle count and draw calls are the costs to watch.

### Known limits

- Goblinoids, orc, ogre, bear and owlbear are stand-ins (see table). Skeletons do not match the humanoid art style.
- No bow animation; no mounted, swimming, climbing or flying humanoid clips.
- Robes, capes and tabards are skinned to leg and spine bones without cloth simulation, so they stretch in deep lunges and when prone.
- The default idle is a fairly wide stance for everyone, townsfolk included.
- One run of the lab hung inside the renderer when 15 condition effects were created in a single frame; it did not recur once creation was staggered over frames. Spread large batches of new effects over a few frames.
