# Third-party assets shipped in `game/assets`

One section per owner; append, do not overwrite. Raw downloads live in the git-ignored `assets/third_party/`; only files that are used are copied here.

## Characters, creatures, weapons and VFX (`assets/kits/characters/`, used by `scripts/Actors`)

Everything here is CC0 1.0. Each folder keeps the pack's licence file. The Quaternius "Fantasy Races" and "Bestiary" packs are deliberately **not** used (their licence forbids redistribution).

| Folder | Pack and author | Source | Licence file | What is used | Changes made |
|---|---|---|---|---|---|
| `quaternius_universal/body` | Universal Base Characters (Standard), Quaternius | https://quaternius.com | `License_Standard.txt` | male and female base bodies, eye/skin/hair textures, 8 rigged hair, brow and beard meshes | texture URIs in the two body `.gltf` files fixed from `_png.png` to `.png` |
| `quaternius_universal/outfits` | Modular Character Outfits – Fantasy (Standard), Quaternius | https://quaternius.com | licence file in folder | 26 modular Peasant and Ranger outfit parts, 6 textures | textures downscaled 4096 → 2048 with `sips` |
| `quaternius_universal/anim` | Universal Animation Library 1 and 2 (Standard), Quaternius | https://quaternius.com | `License.txt` | `UAL1_Standard.glb`, `UAL2_Standard.glb` (all humanoid clips) | none |
| `quaternius_legacy/animals` | Ultimate Animated Animal Pack and Easy Enemy Pack, Quaternius | see `quaternius_legacy/SOURCE.txt` | `SOURCE.txt` | Wolf, Husky, Bull, Rat, Spider, Snake, Snake_angry, Wasp | GLB conversions taken from a third-party mirror because the upstream download was over quota; details and commit hash in `SOURCE.txt` |
| `quaternius_legacy/weapons` | Medieval Weapons Pack, Quaternius | `SOURCE.txt` | `SOURCE.txt` | 24 weapons | same mirror |
| `quaternius_legacy/knight` | Animated Knight Pack, Quaternius | `SOURCE.txt` | `SOURCE.txt` | Helmet1–3, ShoulderPads, Club | same mirror |
| `quaternius_props` | Fantasy Props MegaKit (free Standard version), Quaternius | https://quaternius.com | licence file in folder | Sword_Bronze, Axe_Bronze, Pickaxe_Bronze, Shield_Wooden, Torch_Metal, Mug, Lantern_Wall, Chalice, Potion_1 and three trim textures | trim textures downscaled to 1024 |
| `kaykit_skeletons` | KayKit Character Pack: Skeletons, Kay Lousberg | https://kaylousberg.com | `License.txt` | 4 skeleton characters, 13 items, 5 `Rig_Medium_*` animation GLBs | none |
| `kaykit_weapons` | KayKit Fantasy Weapons Bits 1.0, Kay Lousberg | https://kaylousberg.com | `License.txt` | staffs, wand, hammers, daggers, bow, arrow, spear, halberd | none |
| `vfx` | Kenney Particle Pack 1.1 | https://kenney.nl/assets/particle-pack | `License_Kenney_ParticlePack.txt` | `smoke_04`, `smoke_07`, `flame_01`, `fire_01` | none; all other effect sprites and shapes are procedural (see `kits/characters/vfx/README.md`) |

Procedural, made in this repository (no third-party source): ears, tusks, snouts, horns, tails, claws, hats, crown, mask, robes, tabards, aprons, capes, pauldron domes, holy symbols (`scripts/Actors/AddOns.cs`); bats (`CreatureFactory.BatFlock`); condition markers (`ActorConditions.cs`); all `shaders/character*.gdshader`.

## Audio (`assets/audio/`, used by `scripts/Audio`)

Everything here is CC0 1.0 or made in this repository. Source files were read from the local `assets/third_party/` downloads, processed by `assets/audio/_tools/build_audio.py` (trim, level, and where the table says so pitch, filter, reverse, layer) and re-encoded as OGG Vorbis; no original file is shipped unchanged. Each pack's licence or `SOURCE.txt` is copied to `assets/audio/licenses/`. Per-file sources and processing are in `assets/audio/analysis.json` and `docs/gallery/audio-report.md`.

| Pack and author | Source | Licence file (`licenses/`) | Source files used | Used for (output files) |
|---|---|---|---|---|
| Kenney Casino Audio, Kenney Vleugels | https://kenney.nl/assets/casino-audio | `kenney-casino-audio.txt` | 7 | sfx (7) |
| Kenney Impact Sounds, Kenney Vleugels | https://kenney.nl/assets/impact-sounds | `kenney-impact-sounds.txt` | 62 | sfx (94) |
| Kenney RPG Audio, Kenney Vleugels | https://kenney.nl/assets/rpg-audio | `kenney-rpg-audio.txt` | 41 | sfx (72), ui (3) |
| Kenney Interface Sounds, Kenney Vleugels | https://kenney.nl/assets/interface-sounds | `kenney-interface-sounds.txt` | 15 | ui (15) |
| Kenney UI Audio, Kenney Vleugels | https://kenney.nl/assets/ui-audio | `kenney-ui-audio.txt` | 8 | ui (8) |
| 100 CC0 metal and wood SFX, rubberduck | https://opengameart.org/content/100-cc0-metal-and-wood-sfx | `oga-100-cc0-metal-and-wood-sfx.txt` | 32 | ambience (1), sfx (42) |
| 100 CC0 SFX #2, rubberduck | https://opengameart.org/content/100-cc0-sfx-2 | `oga-100-cc0-sfx-2.txt` | 21 | ambience (4), sfx (40) |
| Crickets Ambient Noise - loopable, Wolfgang_ | https://opengameart.org/content/crickets-ambient-noise-loopable | `oga-crickets-ambient-noise-loopable.txt` | 1 | ambience (1) |
| Crowded Pub, Bobjt | https://opengameart.org/content/crowded-pub | `oga-crowded-pub.txt` | 1 | ambience (3) |
| Dark Cavern Ambient, Paul Wortmann | https://opengameart.org/content/dark-cavern-ambient | `oga-dark-cavern-ambient.txt` | 2 | ambience (2) |
| Dripping water loop, Independent.nu | https://opengameart.org/content/dripping-water-loop | `oga-dripping-water-loop.txt` | 1 | ambience (2) |
| Dungeon Ambience, yd | https://opengameart.org/content/dungeon-ambience | `oga-dungeon-ambience.txt` | 1 | ambience (1) |
| Fire Crackling, AntumDeluge | https://opengameart.org/content/fire-crackling | `oga-fire-crackling.txt` | 2 | ambience (1), sfx (1) |
| Fireplace Sound loop, PagDev | https://opengameart.org/content/fireplace-sound-loop | `oga-fireplace-sound-loop.txt` | 1 | ambience (3) |
| Forest Ambience, TinyWorlds | https://opengameart.org/content/forest-ambience | `oga-forest-ambience.txt` | 1 | ambience (1) |
| Loopable Dungeon Ambience, JaggedStone | https://opengameart.org/content/loopable-dungeon-ambience | `oga-loopable-dungeon-ambience.txt` | 1 | ambience (1) |
| Rain (loopable), Ylmir | https://opengameart.org/content/rain-loopable | `oga-rain-loopable.txt` | 3 | ambience (3) |
| wind whoosh loop, SketchMan3 | https://opengameart.org/content/wind-whoosh-loop | `oga-wind-whoosh-loop.txt` | 1 | ambience (1) |
| Fantasy: Lament for a Warrior's Soul, RandomMind | https://opengameart.org/content/fantasy-lament-for-a-warriors-soul | `oga-fantasy-lament-for-a-warriors-soul.txt` | 1 | music (1) |
| Medieval: Battle, RandomMind | https://opengameart.org/content/medieval-battle | `oga-medieval-battle.txt` | 1 | music (1) |
| Medieval: Defeat Theme, RandomMind | https://opengameart.org/content/medieval-defeat-theme | `oga-medieval-defeat-theme.txt` | 1 | music (1) |
| Medieval: Exploration, RandomMind | https://opengameart.org/content/medieval-exploration | `oga-medieval-exploration.txt` | 1 | music (1) |
| Medieval: Harvest Season, RandomMind | https://opengameart.org/content/medieval-harvest-season | `oga-medieval-harvest-season.txt` | 1 | music (1) |
| Medieval: King's Feast, RandomMind | https://opengameart.org/content/medieval-kings-feast | `oga-medieval-kings-feast.txt` | 1 | music (1) |
| Medieval: Market Day, RandomMind | https://opengameart.org/content/medieval-market-day | `oga-medieval-market-day.txt` | 1 | music (1) |
| Medieval: Minstrel Dance, RandomMind | https://opengameart.org/content/medieval-minstrel-dance | `oga-medieval-minstrel-dance.txt` | 1 | music (1) |
| Medieval: Rejoicing, RandomMind | https://opengameart.org/content/medieval-rejoicing | `oga-medieval-rejoicing.txt` | 1 | music (1) |
| Medieval: The Bard's Tale, RandomMind | https://opengameart.org/content/medieval-the-bards-tale | `oga-medieval-the-bards-tale.txt` | 1 | music (1) |
| Medieval: The Old Tower Inn, RandomMind | https://opengameart.org/content/medieval-the-old-tower-inn | `oga-medieval-the-old-tower-inn.txt` | 1 | music (1) |
| Medieval: Victory Theme, RandomMind | https://opengameart.org/content/medieval-victory-theme | `oga-medieval-victory-theme.txt` | 1 | music (1) |
| Tavern, yd | https://opengameart.org/content/tavern-0 | `oga-tavern-0.txt` | 1 | music (1) |
| Town Theme RPG, cynicmusic | https://opengameart.org/content/town-theme-rpg | `oga-town-theme-rpg.txt` | 1 | music (1) |
| 10 Book Page Flips, StarNinjas | https://opengameart.org/content/10-book-page-flips | `oga-10-book-page-flips.txt` | 5 | sfx (5), ui (1) |
| 100 CC0 SFX, rubberduck | https://opengameart.org/content/100-cc0-sfx | `oga-100-cc0-sfx.txt` | 25 | sfx (41) |
| 16 Monster Growls, StarNinjas | https://opengameart.org/content/16-monster-growls | `oga-16-monster-growls.txt` | 10 | sfx (10) |
| 2 dice roll (29 throws), RPG | https://opengameart.org/content/2-dice-roll-29-throws | `oga-2-dice-roll-29-throws.txt` | 9 | sfx (9) |
| 20 Sword Sound Effects (Attacks and Clashes), StarNinjas | https://opengameart.org/content/20-sword-sound-effects-attacks-and-clashes | `oga-20-sword-sound-effects-attacks-and-clashes.txt` | 15 | sfx (16) |
| 30 CC0 SFX loops, rubberduck | https://opengameart.org/content/30-cc0-sfx-loops | `oga-30-cc0-sfx-loops.txt` | 1 | sfx (3) |
| 80 CC0 RPG SFX, rubberduck | https://opengameart.org/content/80-cc0-rpg-sfx | `oga-80-cc0-rpg-sfx.txt` | 47 | sfx (77) |
| Different steps on wood, stone, leaves, gravel and mud, TinyWorlds | https://opengameart.org/content/different-steps-on-wood-stone-leaves-gravel-and-mud | `oga-different-steps-on-wood-stone-leaves-gravel-and-mud.txt` | 5 | sfx (5) |
| Door Open, Door Close Set, qubodup | https://opengameart.org/content/door-open-door-close-set | `oga-door-open-door-close-set.txt` | 9 | sfx (9) |
| Fantozzi's Footsteps (Grass/Sand & Stone), Fantozzi | https://opengameart.org/content/fantozzis-footsteps-grasssand-stone | `oga-fantozzis-footsteps-grasssand-stone.txt` | 12 | sfx (12) |
| Liquid Bottle Drink Set, qubodup | https://opengameart.org/content/liquid-bottle-drink-set | `oga-liquid-bottle-drink-set.txt` | 6 | sfx (3) |
| Magic Spell SFX, JaggedStone | https://opengameart.org/content/magic-spell-sfx | `oga-magic-spell-sfx.txt` | 7 | sfx (8) |
| Monster Sound Pack, Volume 1, Ogrebane | https://opengameart.org/content/monster-sound-pack-volume-1 | `oga-monster-sound-pack-volume-1.txt` | 17 | sfx (15) |
| open chest SFX, Oiboo | https://opengameart.org/content/open-chest-sfx | `oga-open-chest-sfx.txt` | 1 | sfx (1) |
| RPG Sound Pack, artisticdude | https://opengameart.org/content/rpg-sound-pack | `oga-rpg-sound-pack.txt` | 67 | sfx (91) |
| Swishes Sound Pack, artisticdude | https://opengameart.org/content/swishes-sound-pack | `oga-swishes-sound-pack.txt` | 13 | sfx (34) |

Made in this repository, no third-party source (38 files, synthesised by the build script): `ambience/room_tone.ogg`, `ambience/wind_low.ogg`, `music/dread_drone.ogg`, `music/mystery_pad.ogg`, `music/sacred_pad.ogg`, `music/stingers/crit.ogg`, `music/stingers/danger.ogg`, `music/stingers/death.ogg`, `music/stingers/discovery.ogg`, `music/stingers/level_up.ogg`, `music/stingers/quest.ogg`, `music/stingers/roll_failure.ogg`, `music/stingers/roll_success.ogg`, `music/tension_pulse.ogg`, `music/war_drums.ogg`, `sfx/amb/drip_1.ogg`, `sfx/amb/drip_2.ogg`, `sfx/amb/drip_3.ogg`, `sfx/amb/frog_1.ogg`, `sfx/amb/frog_2.ogg`, `sfx/amb/frog_3.ogg`, `sfx/amb/owl_1.ogg`, `sfx/amb/owl_2.ogg`, `sfx/creature/bat_attack_1.ogg`, `sfx/creature/bat_hurt_1.ogg`, `sfx/creature/insect_attack_1.ogg`, `sfx/creature/insect_attack_2.ogg`, `sfx/creature/insect_death_1.ogg`, `sfx/creature/insect_hurt_1.ogg`, `sfx/creature/insect_idle_1.ogg`, `sfx/creature/insect_idle_2.ogg`, `sfx/creature/snake_death_1.ogg`, `sfx/creature/snake_hurt_1.ogg`, `sfx/creature/snake_idle_1.ogg`, `sfx/creature/snake_idle_2.ogg`, `sfx/heartbeat/heartbeat_1.ogg`, `sfx/spell/thunder_cast_1.ogg`, `sfx/spell/thunder_cast_2.ogg`.

Not used although present in `third_party/`: Kenney Music Jingles, 30 CC0 SFX loops except `water_boiling`, `crowded_pub_2025_2.mp3`, `Loop_Market_Day_0.mp3`, and the rest of each pack listed above.

## UI fonts (`assets/fonts/`, used by `scripts/UI`)

All four families are under the SIL Open Font License 1.1; each licence text is beside the files. Copied unchanged from `assets/third_party/fonts`; the variable fonts were renamed because Godot resource paths should not contain brackets.

| Files | Family and source | Licence file | Used for |
|---|---|---|---|
| `Cinzel-Variable.ttf` (was `Cinzel[wght].ttf`) | Cinzel, Natanael Gama — Google Fonts | `OFL-Cinzel.txt` | titles, small-caps labels, buttons, numerals |
| `CinzelDecorative-Bold.ttf`, `CinzelDecorative-Regular.ttf` | Cinzel Decorative, Natanael Gama — Google Fonts | `OFL-CinzelDecorative.txt` | the logo and rare flourishes |
| `EBGaramond-Variable.ttf`, `EBGaramond-Italic-Variable.ttf` | EB Garamond, Georg Duffner and Octavio Pardo — Google Fonts | `OFL-EBGaramond.txt` | the DM's narration, stakes and epilogue prose |
| `Alegreya-Variable.ttf`, `Alegreya-Italic-Variable.ttf` | Alegreya, Juan Pablo del Peral (Huerta Tipográfica) — Google Fonts | `OFL-Alegreya.txt` | UI body text |

Made in this repository, no third-party source: the 152-glyph icon set (`scripts/UI/Kit/Icons.cs`, SVG path data), all panel frames, parchment grain, bars, clocks and ornaments (drawn in code), the d20 mesh, numeral atlas and materials (`scripts/UI/Dice`, `shaders/ui_dice*.gdshader`), map and place silhouettes. No Kenney UI textures are used.

## Environments (`assets/kits/pbr`, `quaternius/{props,village,nature}`, `sky`, `fx`; used by `scripts/World` and `scripts/Render`)

Everything here is CC0 1.0. Each folder keeps the pack's licence file. About 185 MB in total. The copy/convert step is `assets/kits/_tools/build_kits.py` (reads the git-ignored `assets/third_party/` downloads).

| Folder | Pack and author | Source | Licence file | What is used | Changes made |
|---|---|---|---|---|---|
| `kits/pbr/<key>/` | 42 PBR surface sets from ambientCG and Poly Haven | https://ambientcg.com and https://polyhaven.com (the exact asset page for each set is in its `SOURCE.txt`) | `LICENSE-ambientcg.txt`, `LICENSE-polyhaven.txt` | albedo, normal and packed occlusion/roughness/metal maps for floors, walls, rock, ground, wood, roofs, fabric | resized to 1K or 2K JPEG; AO, roughness and metalness packed into one `orm.jpg` |
| `kits/quaternius/village` | Medieval Village MegaKit (Standard), Quaternius | https://quaternius.com | `License.txt` | wall, window, door, corner, roof, chimney, stair and fence modules with their textures | none |
| `kits/quaternius/props` | Fantasy Props MegaKit (Standard), Quaternius | https://quaternius.com | `License.txt` | furniture, containers, lights, tools, food and decoration props | none |
| `kits/quaternius/nature` | Stylized Nature MegaKit (Standard), Quaternius | https://quaternius.com | `License.txt` | trees, bushes, grass, ferns, flowers, mushrooms, rocks, pebbles | none |
| `kits/sky` | Five HDRI skies, Poly Haven | https://polyhaven.com/hdris | `LICENSE-polyhaven.txt` | `kloofendal_48d_partly_cloudy_puresky`, `kloppenheim_06_puresky`, `belfast_sunset_puresky`, `overcast_soil_puresky`, `rogland_clear_night` | 2K `.hdr` |
| `kits/fx` | Kenney Particle Pack, Kenney Vleugels | https://kenney.nl/assets/particle-pack | `License-kenney-particle-pack.txt` | flame, fire, smoke, spark, magic and light sprites | none |

Procedural, made in this repository (no third-party source): all level geometry (floors, masonry, cave and outdoor terrain, building shells and roofs, bridges), about 90 prop builders in `scripts/World/ProcProps.cs`, noise and caustic textures (`scripts/Render/ProcTextures.cs`), and the shaders `surface`, `terrain`, `water`, `foliage`, `magic`, `overlay`, `rim`, `fog_of_war`, `particle_add`, `particle_mix`.
