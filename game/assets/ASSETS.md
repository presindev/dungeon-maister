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
