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
| Goblinoids and giants | `goblin`, `kobold`, `hobgoblin`, `bugbear`, `gnoll`, `orc`, `ogre`, `ogre_zombie` | the human body with skin recolour and bone-scale proportions, plus sculpted heads, bulk and fur (`MonsterParts.cs`, `Sculpt.cs`) |
| Skeletons | `skeleton`, `skeleton_minion`, `skeleton_archer`, `skeleton_mage` | `BoneBody.cs`: a human skeleton sculpted bone by bone on the shared humanoid rig (add-on `bones`), so it uses the same clips, weapons, helmets and clothes as people. The KayKit characters are no longer used |
| Pack and vermin | `wolf`, `dire_wolf`, `dog`, `rat`, `giant_rat`, `swarm_of_rats`, `snake`, `giant_snake`, `giant_spider`, `giant_wolf_spider`, `giant_wasp` | sculpted and moved in code (`SculptBeast.Pack.cs`); snakes lay their head down to die instead of tipping over |
| Sculpted beasts | `brown_bear`, `black_bear`, `owlbear`, `boar`, `giant_boar`, `crocodile`, `giant_centipede` | `SculptBeast.cs`: sculpted on a skeleton made in code; the stride follows the distance really travelled, so feet do not slide. No clips |
| Swarms | `swarm_of_rats` | nine small rats, each with its own clip |
| Bats | `bat`, `swarm_of_bats` | fully procedural `BatFlock` |

Animation states (humanoids): Idle, IdleCombat, IdleWounded, IdleFoldArms, Walk, Jog, Sneak, Talk, Sit, SitTalk, CastLoop, Block, Dead, Prone, Stunned as base states; melee (3 one-handed variants, two-handed, unarmed, shield bash), ranged, CastStart, CastRelease, Hit (2 flinches; variant 2 is a knock-down played only on request), Dodge, BlockHit, Death, ProneDown/Up, Interact, PickUp, OpenChest, Drink, SitDown/StandUp, Cheer, Taunt, Yes, No as one-shots. **Ranged is an overhand throw**: the library has no bow draw, so archers throw.

Condition visuals (`ActorConditions.Known`): poisoned, frightened, stunned, invisible, restrained, blessed, burning, charmed, paralyzed, petrified, sleeping, hasted, cursed, concentrating, blinded.

### Adding things

- **Rulepack monster**: `Game/ActorLooks.cs` maps a stat-block id to a model (`Templates`, exact ids). Add a row there for every new monster; the word list below it is only a fallback for improvised creatures.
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

Modes: `beasts` (sculpted animals standing, walking, dead), `lineup`, `attacks`, `states` (`DM_ARCH=wizard` picks the actor), `conditions` (`DM_COND=a,b` filters), `portraits`, `skirmish`, `perf`, `items`, `one` (`DM_ARCH`, `DM_SEED`), `clip` (`DM_CLIP=Walk,Sword_Attack` prints length, hit time and stride). `DM_OUT` sets the output folder (default `docs/gallery`). VFX sheets come from `scenes/lab/ActorVfxLab.tscn` (`DM_VFX=all`). Output: `docs/gallery/actors-*.png`.

Measured on this Mac mini at 1600×900 with 20 mixed actors jogging (`DM_LAB=perf`): GPU 6.8–8.9 ms and render CPU 0.7–1.4 ms per frame, 1.36 M triangles, 1038 draw calls; first build of the 20 actors 1.0 s cold (asset loads), about 25 ms once assets are cached. There are no LODs and every outfit part is its own draw call, so triangle count and draw calls are the costs to watch.

### Known limits

- Stirges are drawn as wasps, wights as ghouls.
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

## UI

Everything the player reads or clicks lives in `scripts/UI` (namespace `DmGame.UI`), built in code: no `.tscn` per widget, no 9-slice textures. Widgets are **dumb**: each renders a view model and raises C# events. View models (`scripts/UI/Models`, namespace `DmGame.UI.Models`) are plain records of primitives, strings and lists, so the session adapter is the only code that knows both the engine and the UI. Fonts are in `assets/fonts` (SIL OFL), strings in `ui/strings*.{en,es}.json`, dice shaders in `shaders/ui_dice*.gdshader`.

The design resolution is 1600×900 (the project stretches canvas items with `expand`), checked at 1440×900 and 1920×1080.

### Theme and kit (`scripts/UI/Kit`)

| File | What it gives you |
|---|---|
| `UiTheme.cs` | Tokens and the code-built `Theme` (`UiTheme.Theme`; set it on the root control). Colours: `Night0..4` (HUD glass), `Parchment*` and `Ink*` (documents and cards), `Brass*` (structure and emphasis), `Text/TextDim/TextFaint`, semantic `Success/Failure/Crit/Blood/Ember/Verdigris/Azure/Violet/Steel`, `DamageColor(type)`, `AttitudeColor(word)`, `VoiceColor(speakerId)`. Spacing `S1..S7` (4–48 px). Fonts: `Display()` Cinzel for titles and small-caps labels, `Deco()` Cinzel Decorative for the logo only, `Narration()` EB Garamond for the DM's prose, `Body()` Alegreya for UI text and numbers. Theme type variations: `LabelH1/H2/H3/Caps/Narration/Ink…`, `ButtonPrimary/Ghost/Danger/Ink/InkPrimary/Menu/Tab`. |
| `UiKit.cs` | Factories: `Label(text, TextStyle)`, `Caps`, `Rich` (BBCode), `Icon`, `Button(text, ButtonStyle, icon)`, `IconButton`, `Chip`, `Key`, `VBox/HBox/Margin/Spacer/Scroll/Scrim/Header`, `Esc` (escape model text before BBCode), and tooltips: `UiKit.Tip(control, new Tip(title, body, subtitle, footer, icon, warn))`. `UiServices.Portrait` resolves a view model's `PortraitKey` to a texture; `UiServices.Sound` receives every audio hook (`ui.click`, `dice.land`, `check.success`, `combat.turn`…). |
| `Controls.cs` | `Frame` (`Glass`, `GlassPlain`, `Parchment`, `Inset`, `Veil`; drawn procedurally), `Bar` (HP with temp layer, ticks, ghost trail), `ClockDial` (segmented clock, `Advance`), `PortraitFrame` (ring or tile, glow, dimmed, initial fallback), `Divider`, `Pips`. |
| `Icons.cs` | 152 icons on a 24 px grid as SVG path data, rasterised at run time and tinted. Ids follow the rules vocabulary (`poisoned`, `fire`, `evocation`, `str`…), so `Icons.Get(condition.Id)` needs no mapping. Add an icon by adding a row. |
| `Motion.cs` | `FadeIn/FadeOut/SlideIn/SlideOut/Pop/Breathe/Typewriter/CountTo`; all jump to the end state when `Motion.Reduced` is set. Also `Loc` (see below). |
| `TooltipLayer.cs`, `ModalDialog.cs` | The rich tooltip layer (add one per scene; `GameHud` does) and the confirmation dialog. |

### Widgets

| Area | Classes | Main API | Events |
|---|---|---|---|
| Narration (`Hud/`) | `NarrationPanel`, `QuillIndicator` | `AddLine(NarrationLineVm)`, `BeginLine` → `AppendDelta(string)` → `EndLine`, `SkipReveal`, `SetActivity(DmActivity)`, `SetBackend(DmBackend)`, `SetTranscript`, `Expanded`, `Compact`, `Place(left, bottom)` | `ExpandedChanged`, `SpeakerClicked(id)` |
| Composer (`Hud/`) | `Composer` | `SetModel(ComposerVm)`, `SetAddressee(id)`, `CycleAddressee`, `FocusInput(prefill)`, `Draft`, `Busy`, `CancelQueued`, `EnterReserved`, `Place(bottom)` | `TextSubmitted(text, addresseeId)`, `TextQueued`, `QueueCancelled`, `AddresseeChanged`, `DraftChanged`, `InputFocusChanged` |
| HUD (`Hud/`) | `GameHud`, `MenuDock`, `SceneCaption` | `Mode`, `OpenJournal/OpenSheet/OpenInventory/OpenMap/OpenPanel`, `ClosePanel`, `ShowModal`, `BeginTargeting/EndTargeting`; `Caption.ShowCaption(title, subtitle)`; `Dock.SetWhereWhen`, `SetJournalBadge` | `PanelClosed`; dock `JournalRequested/CharacterRequested/InventoryRequested/MapRequested/MenuRequested` |
| Dice (`Dice/`) | `DiceOverlay`, `DiceTray`, `D20Geometry` | `ShowCheck(CheckVm)`, `Task<bool> AskGoAhead()`, `Task PlayRoll(RollVm)`, `PlayRollCompact(RollVm)`, `Dismiss`, `Skin` (bone, brass, gem) | `Rolled`, `Answered`, `Dismissed` |
| Party (`Party/`) | `PartyBar`, `CharacterSheetPanel`, `InventoryPanel`, `LevelUpScreen` | `SetModel(…)`, `PartyBar.UpdateMember`, `CharacterSheetPanel.UpdateHp/ShowTab`, `InventoryPanel.Select/SetFilter` | `MemberSelected/MemberOpened/LevelUpRequested`; `Closed`, `SpellInspected`, `RuleRequested`, `InventoryRequested`; `ItemActivated`, `EquipRequested(item, slot)`, `UnequipRequested`, `DropRequested`, `ItemInspected`, `SheetRequested`; `Confirmed(LevelUpChoiceVm)`, `Cancelled` |
| Combat (`Combat/`) | `InitiativeRibbon`, `ActionBar`, `TargetBanner`, `TargetPreviewTip`, `ReactionPrompt`, `CombatBanner`, `FloatingTextLayer`, `CombatLog` | `SetModel(…)`, `InitiativeRibbon.Advance(activeId)`, `ActionBar.OpenFlyout`, `FloatingTextLayer.Spawn(worldPos, FloatingTextVm)`, `CombatLog.Append`, `TargetPreviewTip.PlaceNear` | `CombatantHovered/Clicked`; `ActionChosen(actionId)`, `EndTurnRequested`, `ActionHovered`; `Cancelled`; `Answered(reactionId, accept)`; `RuleRequested(ref)` |
| Journal (`Journal/`) | `JournalPanel` (tabs: story, threads, clues, people, places, clocks, promises, rulings, rules) | `SetModel(JournalVm)`, `Open(tab, selectId)`, `ShowRule(ref)` | `Closed`, `TabChanged`, `ThreadPinned`, `PersonSelected`, `RuleSearchChanged`, `AskDmAbout(text)` |
| World space (`World3D/`) | `WorldUiLayer` (`Nameplate`, `SpeechBubble`, `InteractPrompt`, `ContextRadial`, `CreatureHoverTip`), `Minimap`, `MapOverview`, `ToastStack` | `UpsertNameplate/FollowNameplate`, `Say(SpeechBubbleVm, pos)`, `ShowPrompt`, `OpenRadial`, `ShowCreatureTip`; `Minimap.SetModel(MinimapVm)`; `ToastStack.Push(ToastVm)` | `VerbChosen(targetId, verbId)`, `DescribeRequested(targetId)`, `SpeechFinished`; `CellClicked(x, y)`, `ExpandRequested`; `ToastActivated(kind, refId)` |
| Shell (`Screens/`) | `TitleScreen`, `PauseMenu`, `CampaignShelf`, `NewCampaignFlow`, `ForgingScreen`, `SettingsScreen`, `SaveBrowser`, `DeathDialog`, `EndingScreen` | `SetModel(…)`; `ForgingScreen.RevealCard/AddProgressLine/SetStage/Complete` | `ContinueRequested/NewRequested/…`, `PlayRequested(id)`, `DeleteConfirmed(id)`, `Submitted(NewCampaignRequestVm)`, `BeginRequested`, `Changed(key, value)`, `LoadRequested/BranchRequested`, `Chosen(kind, companionId)`, `ContinueWorldRequested` |

Rules the widgets keep:

- **The composer is always available.** It never takes focus by itself, never submits a partial draft, and keeps its draft through blur, panels and interruptions. Enter or `/` focuses it, Esc leaves it, Tab cycles the addressee, ↑ walks history. While `Busy` it still accepts text: Enter queues one message (shown as a cancellable chip, ↑ pulls it back) and sends it when `Busy` clears. Hints are open-ended examples, never a choice menu.
- **Hotkeys never fire while a text field has focus.** Widgets use `_UnhandledKeyInput` and check the focus owner.
- **No widget computes rules.** Totals, outcomes, legality, hit chances and disabled reasons arrive in the view model. The d20 lands on the `Natural` it is given.
- Text from the game or a model is plain and is escaped before it is shown; only fields documented as rules text (`RulesText`, `Description`, `MasteryText`, `Tip.Body`) are BBCode.
- Settings screens emit `Changed(key, value)` and apply nothing themselves; nothing in the UI enables paid model calls.

### Hooking the UI to a session

`GameHud` is the in-play root: add it over the 3D world, then write one adapter that maps session state to view models and UI events to session commands.

```csharp
var hud = new GameHud();
uiLayer.AddChild(hud);                                  // a CanvasLayer above the world
UiServices.Portrait = key => portraits.TryGetCached(key);
UiServices.Sound += id => audio.PlayUi(id);

hud.Composer.SetModel(new ComposerVm(speaker, addressees));
hud.Composer.TextSubmitted += async (text, to) =>
{
    hud.Composer.Busy = true;
    hud.Narration.AddLine(new NarrationLineVm(id, NarrationKind.Player, text, pcId, pcName, pcId, "to " + toName), false);
    hud.Narration.SetActivity(DmActivity.Thinking);
    await foreach (var ev in session.Submit(text, to))  // whatever the session streams
        switch (ev)
        {
            case NarrationDelta d: hud.Narration.AppendDelta(d.Text); break;
            case SpeechStarted s:  hud.Narration.BeginLine(new NarrationLineVm(s.Id, NarrationKind.NpcSpeech, "", s.NpcId, s.Name, s.NpcId)); break;
            case CheckOffered c:
                hud.Dice.ShowCheck(ToVm(c));
                if (c.HighRisk && !await hud.Dice.AskGoAhead()) { session.Withdraw(c); break; }
                await hud.Dice.PlayRoll(ToVm(session.Resolve(c)));   // the engine rolled; the die shows it
                break;
        }
    hud.Narration.EndLine();
    hud.Narration.SetActivity(DmActivity.Idle);
    hud.Composer.Busy = false;                          // a queued message is sent now
};
hud.Actions.ActionChosen += id => /* legal action → target mode or command */;
hud.World.VerbChosen += (target, verb) => /* context action */;
hud.Dock.JournalRequested += () => hud.OpenJournal(BuildJournalVm());
```

`GameHud` already wires the UI-only links: "…or describe what you do" focuses the composer, clicking a speaker in the narration sets the addressee, the journal's "Ask the DM" prefills a draft, Enter is reserved for the dice card while a check is pending, and the narration column shrinks while a panel is open. Shell screens are independent full-rect controls: add one over any 3D backdrop and listen to its events.

### Localisation

Interface strings are `Loc.T(key)` from `game/ui/strings.*.json`. Rule names (weapons, spells, skills, conditions, monsters…) come from `rulepack/srd-5.2.1/i18n/es.json` through `Game/LocalRules.cs`, which gives the client a display copy of the rulepack; the engine always works on the English one. Text built in the adapters uses `L("English", "Español")` and `LocalRules.Word(id)`. Rules descriptions stay in the SRD's English.

`Loc.T("combat.end_turn")` reads flat key → string tables: `ui/strings.{en,es}.json` plus the per-area fragments `ui/strings.<area>.{en,es}.json` (dice, party, combat, journal, world, shell), merged at load. Missing keys fall back to English, then to the key. `Loc.Language = "es"` switches (build screens after setting it; `Loc.Changed` fires for live rebuilds). Only chrome goes through `Loc`; narration, names and rules text arrive from the game in the play language. The JSON files are not Godot resources: add `ui/*.json` to the export filter when exporting.

### Lab and gallery

`scenes/lab/UiLab.tscn` renders every widget with mock data from the showcase adventure (`scripts/UI/Lab/Mock*.cs`) over a dim 3D backdrop and needs a real window:

```sh
. tools/env.sh
dotnet build game/DmGame.csproj
DM_UI=list "$GODOT" --path game res://scenes/lab/UiLab.tscn                       # print state ids
DM_UI=hud,hud-combat,dice-result-crit "$GODOT" --path game --resolution 1600x900 res://scenes/lab/UiLab.tscn
DM_UI=all DM_LANG=es DM_OUT=/tmp/ui-es "$GODOT" --path game --resolution 1440x900 res://scenes/lab/UiLab.tscn
DM_UI=hud-demo DM_UI_HOLD=1 "$GODOT" --path game res://scenes/lab/UiLab.tscn      # hands-on: type, Tab, J/C/I/M
```

States are methods marked `[LabState("id")]` in `scripts/UI/Lab/UiLab.*.cs`; each saves `docs/gallery/ui-<id>.png`. Groups: `kit`, `hud*` (composed HUD, narration, composer), `dice-*`, `party-*`, `combat-*`, `journal-*`, `world-*`, `shell-*`. `hud-demo` is a stand-in loop with no model behind it. `DM_UI=test-input` takes no screenshot: it drives the composed HUD with synthetic key events and prints PASS/FAIL for the keyboard contract (focus, send, queue, history, addressee, hotkeys silent while typing, Enter and Esc on a pending check).

### Known limits

- Screenshots verify layout and rendering. The keyboard contract of the composer, dock, action bar and dice card is covered by `test-input`; mouse paths (hover tooltips, drag and drop, radial, clicks) are wired but were not driven by automated input.
- Rule cards, page citations and all numbers in the lab are mock data, not the knowledge base.
- The d20 is a deterministic keyframed throw (no physics, dice do not collide); the gem skin is not refractive.
- World-space plates and bubbles do not avoid each other; the minimap is cell-blocky.
- Long content can outgrow fixed windows (very long names, a fifth sheet tab, more than about twelve combatants in the ribbon).

## World, levels and rendering

Turns the engine's semantic `LocationMap` into a 3D scene. Code is in `scripts/World` (namespace `DmGame.World`) and `scripts/Render` (`DmGame.Render`); shaders in `shaders/`; theme data in `assets/themes/`; art in `assets/kits/{pbr,quaternius,sky,fx}`. One grid cell (5 ft) is 2.0 m. Art never decides collision, rules or random draws: all cosmetic variation is hashed from `map.CosmeticSeed` and tile `Variant`.

### Using it

```csharp
var theme = ThemeKit.For(map.Theme, map.Kind);            // falls back by alias, then by location kind
var level = LevelBuilder.Build(map, theme, quality);      // returns a LevelView (Node3D); add it to the scene
level.Focus = partyWorldPosition;                          // nearest torches get the shadow budget
var env   = new EnvironmentDirector(); AddChild(env);
env.Apply(map.Ambience, quality, theme);                  // sky, sun or moon, fog, tone map, grade, rain or snow
var rig = new CameraRig(); AddChild(rig); rig.Bounds = level.MapRect.Grow(6f); rig.HeightAt = p => level.HeightAt(p);
var fog = new FogOfWar(); AddChild(fog); fog.Setup(level, explored); fog.Update(explored, visibleCells);
var grid = new GridOverlay(); AddChild(grid); grid.Setup(level);
```

- `LevelView`: `CellToWorld(GridPos)`, `WorldToCell(Vector3)`, `HeightAt(Vector3)`, `GroundHeight(x, z)`, `PickCell(camera, screenPos, out cell, out hit)`, `IsWaterCell`, `MapRect`, `PlayableBounds`, `SetDoorOpen(objectId, open)`, `SetObjectLit(objectId, lit)`, `RevealInteriorAt(cell)` (hides the roof and camera-side facades of the building the party is in), `SetBuildingOpen`, `SetAllBuildingsOpen`, `Cutaway` (wall cutaway on or off), `Focus`, `ApplyQuality(preset)`, `SyncReflectionEnvironment(env.Env)` (call after `env.Apply` when the level has water).
- `EnvironmentDirector`: `Apply(Ambience, QualityPreset, ThemeKit?)`, `World`, `Sun`, `Fill`, `Env`, `ToneMapper` (ACES by default; AgX is available). Moods: eerie, warm, sacred, oppressive, festive, desolate, neutral.
- `QualityPreset.High`, `.Medium`, `.Low`; `Apply(viewport)`. Switch at runtime with `level.ApplyQuality` and `env.Apply`. Scatter density and terrain resolution take effect on the next build.
- `FogOfWar`: `Setup`, `Update(explored, visible)`, `RevealAll`, `IsCellVisible`, `IsCellExplored`, `SnapNow`, `RevealSeconds`, `Enabled`.
- `CameraRig`: `Camera`, `Pivot`, `Zoom`, `Yaw`, `Bounds`, `FollowTarget`, `Snap`, `FocusOn(world, seconds)`, `Recenter`, `Shake`, `EdgePan`, `InputEnabled`, and `OverrideDistance`, `OverridePitch`, `OverrideFov` for cinematic shots. WASD or arrows pan, Q/E or middle drag rotate, wheel zooms.
- `GridOverlay`: `ShowReachable(cells, dashCells)`, `ShowTargetArea`, `SetHoverCell`, `ShowPath`, `SetRing(id, follow, position, radius, color)`, `SetHighlight(node, on, color)`, `ShowCells(layer, …)`, and the matching `Clear…` calls.

### Organisation

| File | Role |
|---|---|
| `World/LevelBuilder*.cs` | Build pipeline. `.cs` floors and masonry with cutaway; `.Terrain.cs` cave and outdoor heightfield, scatter (chunked MultiMesh), fog volumes; `.Buildings.cs` village houses (kit facades, thick inner walls, tiled gable roof, lit windows at night); `.Water.cs` water surface and bridges; `.Objects.cs` object placement, lights, flames. |
| `World/LevelView.cs` | The built scene: grid/world conversion, picking, doors, light flicker and shadow budget, roof fading. |
| `World/ThemeKit.cs`, `MaterialLibrary.cs` | Theme data model and loader; shared PBR and prop materials. |
| `World/ProcProps.cs`, `PropBuilder.cs`, `MeshBuilder.cs` | Procedural props and mesh helpers. |
| `Render/EnvironmentDirector.cs`, `QualityPreset.cs`, `PlanarReflection.cs`, `FogOfWar.cs`, `Fx.cs`, `ProcTextures.cs` | Lighting and post, presets, water mirror, fog of war, particles, generated textures. |
| `World/Lab/LevelLab.cs`, `scenes/lab/LevelLab.tscn` | Test scene. Maps come from `MapGenerator.Generate`. |

### Themes and object mappings

`assets/themes/<id>.json` holds one theme: `family` (`built`, `cave` or `outdoor`), `surfaces` (tile `Surface` name → PBR set, scale, tint, second blended layer, wetness), `wall`, `water`, `terrain` (margin, relief, scatter lists), `building`, `env`, and `objects` overrides. `aliases` and `kinds` decide which map themes and location kinds resolve to it. Existing: `stone_dungeon`, `crypt`, `temple`, `cave`, `mine`, `wild_forest`, `swamp`, `timber_village`, `interior_tavern`, `interior_stone`, `ruin`.

The theme files are generated: edit `assets/themes/_tools/make_themes.py` and run `python3 -I assets/themes/_tools/make_themes.py` from `game/`. To add a theme, add a `T["new_id"] = {…}` block there (copy the nearest one) and list the catalog theme names it should serve under `aliases`.

`assets/themes/_objects.json` maps every catalog object kind (all 189) to art, shared by all themes. An entry names a kit scene (`"scene": "props/Barrel"`, relative to `assets/kits/quaternius/`) or a procedural builder (`"proc": "table"`, a key of `ProcProps.Table`), plus optional `scale`, `scale_range`, `offset`, `tint`, `variants`, `mount` (`wall`, `in_wall`, `door`, `ceiling`), `random_rot`, `fire` (flame position and size), `fx`, `shadow`. To map a new kind, add one line there; to restyle a kind in one theme, put the entry under that theme's `objects`. An unmapped kind logs a message and gets the generic crate-like prop.

### Landmarks outdoors

Engine: `World/Gen/Landmarks.cs` (features `harbour`, `waterfall`, `quarry`; a place *named* after one gets it too).

- **Harbour.** Piers are `Surface.Bridge` tiles, so `LevelBuilder.Water.Crossing` draws them (level when only one end meets
  land); the ship is `ProcProps.Ships.cs`, 3 by 7 cells, afloat. Open water runs on past the map (`OpenWater`) and its bed falls away.
- **Waterfall.** `LevelBuilder.Falls.cs`: the rock gets a worn channel, a ribbon follows it to the lip and curves off it
  (`shaders/waterfall.gdshader`), with foam, spray and mist; in winter it stands frozen and silent.
- **Broken bridge.** `Landmarks.River` lays a deep river across the way in before anything else is placed and closes it to paths,
  so every trail comes down to the crossing; zones named as the far bank are placed over the water. `LevelBuilder.Water.Crossing`
  draws the two sagging stumps, `ProcProps.BridgeWreck` the timbers and the chain. Deep water can be swum: nothing is locked.
- **Quarry.** Two elevation steps of 3 m. The faces are walls flagged `TileFlags.Ledge`: impassable, but seen over; the
  heightfield squeezes the slope there into a cut face. Paths and zones crossing a step get a ramp.

### Seasons, occlusion, late objects

- **Winter.** A theme JSON may carry `"seasons": {"winter": {...}}`, deep-merged over the base theme (generated by
  `assets/themes/_tools/make_themes.py`; `wild_forest`, `timber_village`, `swamp` and `ruin` have one).
  `ThemeKit.ForMap(map[, season])` picks it (weather `snow` forces winter); the game sets `ThemeKit.DefaultSeason`
  from the adventure text with `ThemeKit.SeasonFromText`. Winter turns on: terrain snow (`terrain.snow`, thinner on
  paths, melted round lit fires), frozen water (`water.frozen` → `shaders/ice.gdshader`, no reflection pass), snow
  on roofs (`building.snow`), snow on crowns and branches (`LevelBuilder.FoliageSnow`), bare trees, sledges for
  carts, a canal barge for `boat`, snowed tents, a light snowfall and ground fog (`EnvironmentDirector`).
- **Occlusion.** Tree crowns, trunks and margin forest dissolve (screen-door dither) inside a cone from the camera to
  `LevelView.Focus`, and anything overhead within 6.5 m of the focus opens up. `shaders/occlude.gdshaderinc` is
  included by `foliage.gdshader` and `trunk.gdshader`; `LevelView` feeds `LevelBuilder.OccludeMaterials` each frame.
  `LevelView.OcclusionFade = false` turns it off. Outdoor maps only.
- **Late objects.** `LevelView.AddObject(MapObject)` places one object in a built level (art, light, cutaway) in
  well under a frame; `SyncObjects(objects)` adds whatever is missing; `RemoveObject(id)`; `HasObject(id)`. Tiles
  must not have changed. Lab check: `DM_LAB_ADDTEST=1` removes and re-adds every object and prints the timings.
- Lab: `DM_LAB_BIBLE=<adventure.json>` with `DM_LAB_LOC=<index|id>` builds an adventure's location with the real
  generator; `DM_LAB_SEASON=winter|summer` overrides the season.

### Lab scene

`godot --path game res://scenes/lab/LevelLab.tscn`, driven by environment variables: `DM_LAB_SHOT` (dungeon, crypt, cave, forest, swamp, village_day, village_night, tavern, ruins, temple, mine, camp, manor, snow), or `DM_LAB_KIND`/`THEME`/`SIZE`/`FEATURES`/`ZONES`/`SEED`; `DM_LAB_TIME`/`WEATHER`/`MOOD`; `DM_LAB_QUALITY`; `DM_LAB_CAM` (`tactical`, `cinematic` or `yaw,dist,pitch[,fov]`); `DM_LAB_FOCUS`; `DM_LAB_FOG=1`; `DM_LAB_OVERLAY=1`; `DM_LAB_PROPS=1` (sheet of every object kind); `DM_LAB_BENCH=1`; `DM_LAB_TONEMAP=agx`; `DM_LAB_ROOFS=off`; `DM_SCREENSHOT=<png>`. Keys: 1/2/3 quality, T time, R weather, F fog of war, G grid overlay, C camera, N next seed. The full list is in the header of `LevelLab.cs`. Gallery shots are `docs/gallery/level-<scene>-<tactical|cinematic>.png`.

### Performance

Frame time in ms at 1600×900 on the Mac mini M4 Pro, from `DM_LAB_BENCH=1` (average over the measured frames, tactical camera). The machine was running other work at the same time, so read these as ±1 ms; several Medium and Low values sit at a 150 fps cap.

| Shot | High | Medium | Low |
|---|---|---|---|
| dungeon | 10.9 | 6.7 | 6.7 |
| crypt | 8.6 | 5.7 | 4.6 |
| cave | 8.4 | 5.6 | 4.9 |
| forest | 14.3 | 7.5 | 6.0 |
| swamp | 11.4 | 7.6 | 9.5 |
| village (day) | 9.5 | 5.9 | 5.7 |
| village (night) | 16.8 | 8.3 | 6.6 |
| tavern | 8.0 | 5.4 | 5.5 |
| ruins (rain) | 13.3 | 7.0 | 6.1 |

Forest, swamp, village (day) and ruins were measured again on 2026-12-29; the other rows are older. Cinematic camera: dungeon 12.0 / 6.7 / 6.6 (older); forest 15.2 / 8.4 / 6.7; swamp 18.6 / 8.3 / 8.6. The 60 fps target on High is met everywhere measured except the swamp's close cinematic shot (54 fps).

Trees throw their shadows from solid stand-ins (`LevelBuilder.TreeShadow.cs`, `tree_shadow.gdshader`): drawing alpha-tested leaves into the sun's shadow maps, once for the view and again for the water mirror, took more than half of the close forest frame (35 ms before, 15 after). Only batched trees have them; trees placed as map objects still cast from their leaves. `DM_LAB_KNOBS="Ssil=false;PlanarReflection=false,Ssr=false"` with `DM_LAB_BENCH=1` measures High with each group of settings overridden.

### Known limits

- Wall cells are a full cell (2 m) thick, so interior walls look heavy from above; the tavern shows this most.
- Building roofs are one gable over the bounding rectangle of each roofed zone; L-shaped houses get one big roof. Large halls get a shallow pitch.
- Scatter trees are batched and do not fade individually when they hide the party; only trees placed as map objects fade near the camera.
- Ruin walls slope between broken heights instead of breaking in clean steps.
- The map generator sometimes places benches, crates or wall torches on water-channel cells; the renderer draws them where the map says.
- The planar water mirror refreshes every other frame and skips grass, flowers and pebbles.
- Contact shadows and multi-bounce AO are project settings and are not switched on; `project.godot` was left untouched. Debanding is turned on per viewport by `QualityPreset.Apply`.
- The prop sheet was checked at overview distance only; not every one of the 189 kinds was inspected close up.

## Game

`scripts/Game/` is the playable game: it wires the engine's `GameSession` to the level renderer, actors, UI and
audio. `scenes/Boot.tscn` creates `GameApp`; labs keep their own scenes.

### Launch

```sh
. tools/env.sh && dotnet build game/DmGame.csproj
tools/play.sh                         # the owner plays, with sound, on the real saves under var/
"$GODOT" --path game                  # silent run (agents): title screen
```

Title → New adventure → **The Frozen Canal** (ready-made bible `data/adventures/frozen-canal.json`, starts in a few
seconds) or **Forge a new adventure** (about ten minutes on the subscription; real progress lines and the oracle
hand on the forging screen) → hero → world.

Environment switches: `DM_SAVE_DB=<file>` (save database; default is the player's `var/` database — every dev or
automated run must set it), `DM_MODEL=scripted` (offline stand-in DM, `ScriptedDm.cs`: talk by default; "persuade…"
gives a high-stakes check, "climb/force…" a low-risk one, "ambush/rats…" starts a fight against `DM_SCRIPT_FOES`, stat block ids the adventure allows, default `giant_rat`), `DM_SCRIPT_DELAY`,
`DM_SETTINGS=<cfg>` (settings file instead of `user://settings.cfg`), `DM_LANG`, `DM_QUALITY`,
`DM_AUTOPLAY=<script>`, `DM_OUT=<folder>` (autoplay screenshots; default `docs/gallery`).

### Controls

Left click: walk there (path preview on hover), use an exit, open an object's verbs, address a creature in the
composer; in combat, attack a hostile or pick the target of the chosen action. Right click: verb wheel on a
creature or object; cancels targeting. Type anything in the composer and press Enter. Esc: close / pause. F5:
checkpoint. Home (or Space outside combat): recentre the camera. WASD/QE/wheel: camera. Dock: journal, character,
inventory, map, menu; the moon button beside it makes camp (short rest, long rest, export chronicle).

### Pieces

| File | Role |
| --- | --- |
| `GameApp.cs` | Root: packs, store, model router, settings, screens (title, shelf, new campaign, forging, settings), portraits, fades. |
| `SessionHost.cs` | All session calls off the main thread behind one gate; DM turn streams arrive through a channel read on the main thread. `ViewNow()` is the only ungated call. Never `await Host.Run` inside a stream loop. |
| `WorldScene.cs` | Level from the view, actors, fog, camera, HUD refresh, tree fade between lens and party. |
| `WorldScene.Turns.cs` | The session presenter: every `TurnUpdate` kind, stakes → dice → outcome, speech bubbles, DM beats, endings, death. |
| `WorldScene.Input.cs` | Picking, hover, click-to-move, verbs, exits. |
| `WorldScene.Combat.cs` | Initiative ribbon, action bar from `GetLegalActions`, reachable overlay, targeting, reactions. |
| `WorldScene.Panels.cs` | Journal, sheet, inventory, map, level-up, camp, pause, checkpoints, export. |
| `EventPlayer.cs` | Plays committed engine events in order (moves, blows at the hit moment, damage numbers, deaths, spells, doors, toasts, banners, sounds). Reads every number from the event. |
| `Adapters.*.cs` | Engine views → UI view models. |
| `ClientMap.cs` | The map the client builds from: session terrain, objects that are not hidden (public state only), no hidden exits; creatures only ever come from the view. |
| `ScriptedDm.cs`, `Autoplay.cs` | Offline DM and the scripted driver. |

### Autoplay

`tools/autoplay.sh <script> [scripted|live]` runs a script on a scratch database under `var/dev/` (silent, through
the `$GODOT` wrapper). Scripts live in `scripts/Game/autoplay/`; `gallery.txt` regenerates `docs/gallery/game-*.png`.

Rehearsal scripts beside `gallery.txt` (all with the stand-in DM, each writes `game-<group>-*.png`): `split.txt` (the
split turn protocol: two voices, stakes, low-risk check, a failed turn), `flows.txt` (XP → level-up, equip, short and
long rest, a companion joins, give, save browser, restore), `flows2.txt` (checkpoint delete, an interior: door, chest
and torch through the radial with the mouse), `flows3.txt` (death with a companion, succession by click),
`ending.txt` (death alone → End the tale → ending screen), `combat.txt` (a fight by mouse: slot, target tip, target
click, End Turn), `combat2.txt` (wizard: Shield reaction prompt, spell from the spellbook), `es.txt` (Spanish).
The stand-in understands a few story levers for them: "milestone" (100 XP), "join me" (the adventure's companion
joins), "thin ice" (2d10 cold damage), "into the hold" (travel indoors), "everyone" (two NPCs answer), "garble" (the
turn fails). It runs the split protocol by default (`DM_SCRIPT_SPLIT=0` for single full calls) and fills any
required schema field it does not know with its empty value.

Steps that send real input events (`Input.ParseInputEvent`, so they travel the same path as a device):
`mouse_cell dx dy [left|right|hover]`, `mouse_abs x y`, `mouse_actor <id|npc|hostile>`, `mouse_object <id|kind>`,
`mouse_at x y`, `click_ui <button text>`, `click_slot <action-bar slot|spellbook>`, `radial <verb>`, `key <name>`.
`ui_dump` lists the visible buttons. Tooltips follow the OS pointer, which these steps do not move, so a tooltip in
such a shot can sit in the wrong place. `DM_FRAMELOG=1` prints every frame over 70 ms with what was happening; frames
spent writing a screenshot (about 140 ms each) are left out of `fps`.
One step per line: `title`, `choice`, `newflow ready|forge [step]`, `new ready|forge name= class= species=
background= seed= [forging_shot= shot_after= hold=]`, `continue`, `load <campaign|branch>`, `wait <s>`, `idle`,
`until speech|stakes|dice|combat|myturn|turn|thinking|narration [timeout]`, `text <words>`, `say <npc id> <words>`,
`stakes yes|no`, `move <x> <y>`, `move_rel <dx> <dy>`, `exit <exit id>`, `verb <object id> <verb>`,
`panel journal [tab]|sheet|inventory|map|pause|camp|saves|levelup|none`, `settings [section]`, `close`, `save`,
`hover_actor <id|npc>`, `hover_cell <dx> <dy>`, `act <label> [target]`, `aim <label>`, `attack_shot <name> <label>`,
`end_turn`, `fight [label]`, `cam yaw= zoom=`, `dump`, `shot <name>`, `fps`, `gpu` (time per view, draws, triangles), `vsync on|off`, `off <effect>`, `quit`.

### Known limits

- The level is rebuilt (about a second) when a hidden object is revealed; `LevelBuilder` has no incremental add.
- Outdoors the ground beyond sight is dimmed rather than blacked out; indoors unexplored space is black.
- The scripted stand-in turns the split turn stages off (`LeanTalk`, `LazyOutcomes`), so it does not exercise them.
- Keys are read in code; there is no input map or export preset yet.
