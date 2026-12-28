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

## Audio

`scripts/Audio` plays everything the game sounds like: ambience beds, adaptive music, one-shot effects, positional emitters, ducking and volume settings. Sounds are asked for by meaning (`"melee.hit.blade.metal"`, `"door.iron.locked"`), never by file. **No sound has been checked by ear yet**; see `docs/gallery/audio-report.md` for what is a plain recording, what is processed and what is synthesised.

### Using it

```csharp
using DmGame.Audio;

var audio = AudioDirector.Ensure(this);      // creates the node under the root on first use; AudioDirector.Instance afterwards
audio.SetAmbience(map.Ambience.SoundBed, map.Ambience.Weather, map.Ambience.TimeOfDay, map.Ambience.Outdoors);
audio.SetMusicMood("explore_calm", 0.4f);
audio.PlaySfx("door.wood.open", doorWorldPos);
audio.PlaySfx("ui.click");                    // no position: flat, on the UI bus
audio.PlayStinger("discovery");

int fire = audio.AddEmitter(hearthPos, "fire");    // looping positional source; RemoveEmitter(fire) / ClearEmitters()

audio.BeginNarrationDuck();                   // music -9 dB, ambience -3 dB while the DM speaks
// … narration text streams; audio.PlaySfx("ui.type") per character is rate-limited by the table …
audio.EndNarrationDuck();

actor.Footstep += (pos, kind) => audio.PlaySfx(EventSfxMap.Footstep(EventSfxMap.SurfaceOf(tileMaterial), EventSfxMap.GaitOf(kind.ToString())), pos);

var plan = EventSfxMap.Map(gameEvent, new SfxContext { TargetArmour = EventSfxMap.ArmourOf(kind, armorId), TargetVoice = EventSfxMap.VoiceOf(kind) });
audio.PlayPlan(plan, actorPos, targetPos, pointPos);   // or read plan.Cues and fire them from animation moments
```

`EventSfxMap.Map` is a pure function of one event. Two things stay with the caller: timing (cue delays are defaults; firing cues from `Attack(onHitMoment: …)` or `Cast(onImpact: …)` looks better), and de-duplication across events of one resolution: set `SfxContext.ImpactHandled` on the `damage.applied` that follows an `attack.rolled` or an area `spell.cast`, or the impact sounds twice.

To make it a real autoload instead, add `AudioDirector="*res://scripts/Audio/AudioDirector.cs"` under `[autoload]` in `project.godot`; `Ensure` then returns that instance.

| Call | What it does |
|---|---|
| `SetAmbience(soundBed, weather, timeOfDay, outdoors)` | Crossfades to the layered bed for a map-catalog key: forest, cave, tavern, wind, crypt, village, swamp, river, dungeon, camp, sewer, mine, temple, road (plus `interior`, and aliases such as town, inn, ruins). Weather: clear, overcast, rain, storm, fog, snow. Dusk and night swap birds for crickets and owls. Indoors, weather plays muffled; underground it does not play. Unknown keys fall back to wind (outdoors) or interior and are logged. Also picks the reverb. |
| `SetAmbienceLayer(name, level)` | Extra loop on top of the bed: fire, rain, rain_light, storm, crickets, wind, drips, crowd, water, birds. Level 0 removes it. `StopAmbience()` fades everything out. |
| `AddEmitter(pos, kind)` | fire (campfire, fireplace, brazier), torch, water (fountain, well), stream (river, waterfall), forge (anvil), crowd (murmur, market), drip. Only the nearest 8 in range play. `MoveEmitter`, `RemoveEmitter`, `ClearEmitters`. |
| `SetMusicMood(mood, intensity)` | explore_calm, explore_tense, town, tavern, mystery, sacred, dread, combat, combat_boss, victory, defeat, title, silence. Moods crossfade; a mood left less than five minutes ago resumes where it stopped. Intensity 0..1 raises the level up to 3 dB, shortens the silence between tracks and brings in the mood's extra layer above its threshold. A track never follows itself; `victory` plays once and returns to the pre-combat mood, `defeat` ends in silence. `StopMusic()`, `MusicGapScale`. |
| `PlayStinger(id)` | discovery, danger, quest, level_up, death, roll_success, roll_failure, crit. Music dips under it. |
| `PlaySfx(id, at = null, volumeDb = 0, pitchJitter = 0.06f)` | One-shot from `assets/audio/sfx.json`. Returns false when skipped (cooldown, instance cap, out of range, pool full of more important sounds). `PlaySfxDelayed`, `StopAllSfx`. |
| `BeginNarrationDuck(duckDb = -9)` / `EndNarrationDuck()` | Nesting duck of music (and a third as much of ambience). |
| `SetEnvironment(preset)` / `SetMuffled(on, cutoffHz)` | Reverb preset by hand (outdoors, interior, hall, cave, dungeon); low-pass on SFX, ambience and music for underwater, deafened or a menu over the game. |
| `SetLowHealth(severity)` | Heartbeat that speeds up and gets louder from 0 to 1. |
| `SetListener(focus, yaw)`, `FocusProvider`, `ListenerPlaneY` | The listener sits 3 m above the point the camera looks at on the ground, turned like the camera, so distance and panning follow what is on screen and not how far the camera has zoomed out. By default this is found by ray/plane from the active `Camera3D`; set `FocusProvider = () => rig.Pivot` for the exact point. |
| `AudioSettings.SetVolume(bus, 0..1)`, `SetMuted`, `Save()`, `Load()` | Per-bus volume (Master, Music, Ambience, SFX, UI, Voice) in the `[audio]` section of `user://settings.cfg`; other sections are preserved. |

Buses are created in code (`AudioBuses`): Master ← Music, Ambience (← AmbienceMuffled), SFX, UI, Voice. SFX and Ambience carry a low-pass and a reverb; Voice is reserved for speech and has no assets yet.

### Sound ids

Dotted, most general part first. An id that is not in the table falls back to its parent (`footstep.lava.walk` → `footstep`), then to a synthesised placeholder (`ProcSynth`), and each case is printed once with an `[audio]` prefix. `AudioDirector.Sfx.SynthesisedIds` and `.ParentFallbacks` list them.

| Group | Ids |
|---|---|
| Footsteps | `footstep.{stone,wood,grass,dirt,mud,water,snow,sand,gravel,leaves,carpet}.{walk,run,sneak}` |
| Melee | `melee.swing.{blade,blunt,pierce,unarmed}`, `melee.hit.{class}.{flesh,leather,metal,bone}`, `melee.miss`, `melee.parry`, `melee.crit`, `shield.block`, `weapon.draw`, `weapon.sheathe` |
| Ranged | `bow.release`, `crossbow.release`, `thrown.release`, `arrow.fly`, `arrow.impact.{flesh,leather,metal,bone,wood,stone}` |
| Spells | `spell.{fire,frost,radiant,necrotic,thunder,force,healing,buff,debuff,teleport,acid,generic}.{cast,release,impact}`, `spell.fizzle`; aliases cold, lightning, poison, psychic, holy |
| Creatures | `creature.{wolf,rat,spider,zombie,skeleton,goblin,ogre,giant,slime,ghost,beast,bear,insect,snake,bat,humanoid,generic}.{idle,attack,hurt,death}` |
| World | `door.{wood,iron,portcullis}.{open,close,locked}`, `door.stone.{open,close}`, `chest.{open,close,locked}`, `lever`, `trap.trigger`, `lock.pick`, `lock.unlock`, `splash`, `weather.thunder` |
| Items | `coins`, `item.pickup`, `item.drop`, `item.gem`, `item.equip.{cloth,leather,metal,weapon}`, `potion.drink`, `potion.pickup`, `torch.ignite`, `torch.extinguish`, `book.{open,close,page}`, `scroll.read` |
| Dice and UI | `dice.roll`, `dice.settle`, `dice.shake`, `ui.{hover,click,confirm,cancel,error,panel_open,panel_close,message,type,tab,toggle,turn,drop}` |
| Character | `level_up`, `xp.gain`, `death.thud`, `body.fall`, `heartbeat` |
| Ambience spots | `amb.{drip,creak,pick,bell,hammer,bubble,dishes,chain,stones,owl,frog,gust,rat,thunder}` |

### Data and assets

- `assets/audio/sfx.json`, `ambience.json`, `music.json`: the tables the director loads. `analysis.json`: duration, peak, loudness, sources and processing of every file.
- **The tables and all OGG files are generated** by `assets/audio/_tools/build_audio.py` from the local CC0 downloads in `assets/third_party/`. Change the manifest in that script and rebuild; a hand edit to the JSON is overwritten by the next build.

```sh
python3 -m venv /tmp/av && /tmp/av/bin/pip install numpy scipy soundfile      # once; the Homebrew ffmpeg here has no Vorbis encoder, libsndfile does
/tmp/av/bin/python game/assets/audio/_tools/build_audio.py                     # about a minute; --only sfx|ambience|music|stingers for a part
. tools/env.sh && "$GODOT" --path game --headless --import
```

- To add a sound: add an `add('my.id', [...])` line (a list of `'pack:file'` references or small recipes) or an `alias(...)` in `build_sfx()`, rebuild, re-import. To add a bed, mood or emitter, edit the dictionaries in `build_ambience()` / `build_music()`.
- Loudness is normalised per category (one-shots −18 dB RMS over the loudest 200 ms, footsteps −23, UI −22, beds −24 LUFS, music −17 LUFS, stingers −16 LUFS) with peak ceilings; the mix between ids is the `volumeDb` column.

### Lab and report

```sh
. tools/env.sh
"$GODOT" --path game --headless res://scenes/lab/AudioLab.tscn                 # 87 checks, about 40 s, writes docs/gallery/audio-report.md, exit code 1 on failure
DM_AUDIO_LISTEN=1 DM_AUDIO_FILTER=creature. "$GODOT" --path game res://scenes/lab/AudioLab.tscn   # audition: plays ids one by one through the speakers and prints their names
```

The headless run uses Godot's dummy audio driver: it proves that ids resolve, files load, the voice pool, crossfades, ducking, reverb switching and settings behave, and (from the offline analysis) that no file clips. It does not render or judge sound. `DM_AUDIO_LISTEN=1` without a filter also walks through stingers, beds and moods.

### Known limits

- Nothing has been auditioned. The processed creature voices (wolf, rat, spider, goblin, zombie, skeleton, and the humanoid stand-in), the synthesised bow string and the five procedural music pieces are the likeliest to need replacing.
- Recorded music covers explore_calm, town, tavern, combat (one track), victory, defeat and title. explore_tense, mystery, sacred, dread and combat_boss are procedural pads, drones and drums.
- No speech assets; no per-surface creature footsteps; no bow draw or reload sounds; one chest and few lever/trap variants.
- Reverb is one bus-wide preset per location, not per room, and there is no occlusion by walls.
- Godot prints "resources still in use at exit" after the lab; these are streams still referenced from C# when the process quits.
