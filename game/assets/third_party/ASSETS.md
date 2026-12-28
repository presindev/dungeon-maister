# Third-party assets: catalogue, licences and art direction

Downloaded 2026-12-28 for the Godot 4.8 (Forward+) build. Everything in this folder is raw third-party material; nothing here was authored for the game. Total on disk: **1.0 GB** (budget 1.5 GB).

- Every installed pack is **CC0 1.0** (fonts are **SIL OFL 1.1**, listed separately). The licence was checked per pack on the day of download, in the pack's own licence file where it ships one, otherwise on the source page.
- FBX/OBJ/Blender/Unity/Unreal duplicates were removed where a glTF/GLB export exists. Directory names were sanitised (spaces and brackets to `_`); file names are unchanged, so glTF relative URIs still resolve. `_tools/verify.py` reports 0 broken references across 1,172 `.gltf` files.
- `.gitignore` keeps this folder out of Git except this file and `.gdignore`. Copy what the game uses into `game/assets/kits` and carry the licence file along.
- Dimensions and clip names below were read from the glTF JSON with `_tools/glinfo.py` and `_tools/catalog.py`. **Nothing was opened in Godot or looked at in a viewer**, apart from five pack preview images. Texture choices were made by category and download count, not by eye.

## 1. Recommended look: one coherent set

**Standardise on the Quaternius "universal" family** for everything the camera sees in 3D:

| Role | Pack | Why |
|---|---|---|
| Bodies | `quaternius/universal-base-characters` | 1.8 m realistic-proportion humans, 13–15k tris, BaseColor + Normal + Roughness maps |
| Clothing | `quaternius/modular-character-outfits-fantasy` | Peasant and Ranger outfits (male/female), whole or in parts, skinned to the same 65-bone rig |
| Animation | `quaternius/universal-animation-library` + `-2` | 84 clips on that rig (2 extra are T-poses) |
| Village, tavern, ruins shell | `quaternius/medieval-village-megakit` | 2 m modular walls/floors/roofs/stairs, trim-sheet PBR |
| Forest | `quaternius/stylized-nature-megakit` | Trees, bushes, grass, rocks, paths in the same painted style |
| Props and loot | `quaternius/fantasy-props-megakit` | Furniture, barrels, chests, potions, torches, books, stalls |
| Ground and surfaces | `ambientcg`, `polyhaven/textures` | Terrain3D ground, cave/dungeon walls, tinted to match |
| Sky and ambient light | `polyhaven/hdris` | 2K HDRIs for sky + image-based lighting |

These packs share texel density, trim sheets, saturation and metre scale, and carry real normal/roughness/ORM maps, so they hold up under Forward+ lighting, SDFGI/SSAO and shadows. This is the "stylised PBR" target.

**Do not mix in the same scene:**

- **KayKit** (chibi, 2.2-unit characters with large heads, one gradient-atlas texture, no normal maps). It is a complete, coherent second set of its own (see §4) and is the fallback if the Quaternius set proves too thin on enemies. Mixing its characters with Quaternius buildings will look wrong: proportions and shading model both differ.
- **Kenney** 3D kits (flat-colour miniature style, 1-unit grid). Use for grey-boxing and as collision/layout reference. `kenney/modular-cave-kit` is the only cave kit found; see gaps.
- **Quaternius legacy packs** (`quaternius/legacy-*`): flat-shaded, untextured low-poly with plain material colours. The animals and small enemies are the only CC0 creatures found, so they will be needed, but they will read as a different style next to the megakits. Plan a shared material treatment (e.g. roughness 0.8, slight rim, same outline/no-outline decision) or keep them small on screen.

**Making photo-scanned textures sit with stylised models:** the ambientCG/Poly Haven sets are photographic. Use them at a large tile size on terrain and cave walls, desaturate or tint the albedo towards the megakit palette, reduce normal strength to about 0.5, and avoid them on props. The megakits' own trim sheets cover buildings.

### Scale conventions (measured from mesh bounds)

| Kit | Units | Reference sizes |
|---|---|---|
| Quaternius universal characters | **1 unit = 1 m** | Male 1.82 m, female 1.78 m; Y-up; feet at origin |
| Medieval Village MegaKit | 1 unit = 1 m | Wall 2.0 wide × 3.125 high × 0.4 thick; floor 2 × 2; door 1.12 × 2.1; stairs 2 × 1 × 2; roofs named by footprint in metres |
| Stylized Nature MegaKit | 1 unit = 1 m | Trees about 7.3 m; bush 1.9 × 1.6; medium rock 3.2 × 2.3 |
| Fantasy Props MegaKit | 1 unit = 1 m | Barrel 0.70 × 0.90; table 2.85 × 0.81 × 1.10; chair 1.12 high; chest 1.28 × 0.72 × 0.76; sword 1.13 long |
| KayKit characters | about 1 unit = 0.8 m | Mannequin 2.2 units in T-pose; characters 2.2–2.6 with headgear |
| KayKit Dungeon Remastered | same | Floor tile 4 × 4; wall 4 wide × 4 high × 1 thick; large barrel 1.8 × 2.0. Scale the whole family by 0.75–0.8 for metres |
| KayKit Medieval Hexagon | map miniature | Hex 2.0 × 2.31 (flat-to-flat 2), 1 high; tavern 1.2 wide. Suitable for a world map only |
| KayKit Forest | KayKit scale | Tree 3.2 × 4.2 |
| Kenney modular dungeon/cave | own | Corridor module 4 × 4.15 × 4; small room 12 × 12 |
| Kenney town/graveyard/mini | own | 1-unit grid, wall 1 × 1; characters 0.67–0.85 units |
| Quaternius legacy GLBs | see note | Vertex data is in 0.01 units under an armature node scaled ×100 and rotated −90° about X. Raw bounds are meaningless; measure after import |

Grid note: the building module is 2 m. A 5 ft (1.5 m) combat tile does not divide it evenly; 1 m tiles (two per module) or 2 m tiles do. Decide this before authoring level pieces.

## 2. Character rigs and animation

### Rig family A: Quaternius universal rig (standardise on this)

65 joints, Unreal-mannequin naming: `root, pelvis, spine_01..03, neck_01, Head, clavicle_l/r, upperarm, lowerarm, hand, index/middle/ring/pinky_01..03 (+_04_leaf), thumb_01..03, thigh, calf, foot, ball (+ball_leaf)`. Identical joint set in: both base characters, every outfit and outfit part, the rigged hairstyles, `UAL1_Standard`, `UAL2_Standard`, `Mannequin_F`. Any clip plays on any of them. In Godot, import the two UAL GLBs as animation libraries and share one `Skeleton3D` profile; the names also auto-map to `SkeletonProfileHumanoid` if retargeting is ever needed.

Each library ships twice: `*_Standard.glb` (in place) and `*_Standard_RM.glb` (root motion on `root`). For turn-based grid movement use the in-place files.

**`universal-animation-library/Unreal-Godot/UAL1_Standard.glb` (43 clips):**
A_TPose, Crouch_Fwd_Loop, Crouch_Idle_Loop, Dance_Loop, Death01, Driving_Loop, Fixing_Kneeling, Hit_Chest, Hit_Head, Idle_Loop, Idle_Talking_Loop, Idle_Torch_Loop, Interact, Jog_Fwd_Loop, Jump_Land, Jump_Loop, Jump_Start, PickUp_Table, Pistol_Aim_Down, Pistol_Aim_Neutral, Pistol_Aim_Up, Pistol_Idle_Loop, Pistol_Reload, Pistol_Shoot, Punch_Cross, Punch_Jab, Push_Loop, Roll, Sitting_Enter, Sitting_Exit, Sitting_Idle_Loop, Sitting_Talking_Loop, Spell_Simple_Enter, Spell_Simple_Exit, Spell_Simple_Idle_Loop, Spell_Simple_Shoot, Sprint_Loop, Swim_Fwd_Loop, Swim_Idle_Loop, Sword_Attack, Sword_Idle, Walk_Formal_Loop, Walk_Loop

**`universal-animation-library-2/Unreal-Godot/UAL2_Standard.glb` (43 clips):**
A_TPose, Chest_Open, ClimbUp_1m, Consume, Farm_Harvest, Farm_PlantSeed, Farm_Watering, Hit_Knockback, Idle_FoldArms_Loop, Idle_Lantern_Loop, Idle_No_Loop, Idle_Rail_Call, Idle_Rail_Loop, Idle_Shield_Break, Idle_Shield_Loop, Idle_TalkingPhone_Loop, LayToIdle, Melee_Hook, Melee_Hook_Rec, NinjaJump_Idle_Loop, NinjaJump_Land, NinjaJump_Start, OverhandThrow, Shield_Dash, Shield_OneShot, Slide_Exit, Slide_Loop, Slide_Start, Sword_Block, Sword_Dash, Sword_Heavy_Combo, Sword_Regular_A, Sword_Regular_A_Rec, Sword_Regular_B, Sword_Regular_B_Rec, Sword_Regular_C, Sword_Regular_Combo, TreeChopping_Loop, Walk_Carry_Loop, Yes, Zombie_Idle_Loop, Zombie_Scratch, Zombie_Walk_Fwd_Loop

| Game need | Rig A clip | Rig B (KayKit) clip |
|---|---|---|
| Idle | Idle_Loop, Idle_FoldArms_Loop, Idle_Torch_Loop, Idle_Lantern_Loop | Idle_A, Idle_B |
| Walk / run | Walk_Loop, Jog_Fwd_Loop, Sprint_Loop, Crouch_Fwd_Loop | Walking_A/B/C, Running_A/B, Sneaking |
| Melee | Sword_Attack, Sword_Regular_A/B/C, Sword_Heavy_Combo, Sword_Dash, Punch_Jab, Punch_Cross, Melee_Hook | Melee_1H_Attack_* (5), Melee_2H_Attack_* (5), Melee_Dualwield_* (3), Melee_Unarmed_* |
| Block / shield | Sword_Block, Idle_Shield_Loop, Shield_OneShot, Shield_Dash, Idle_Shield_Break | Melee_Block, Melee_Blocking, Melee_Block_Hit, Melee_Block_Attack |
| **Bow / ranged** | **none in the free tier**; OverhandThrow is the only ranged clip (Pistol_* exist but do not suit) | Ranged_Bow_Idle, Ranged_Bow_Draw, Ranged_Bow_Aiming_Idle, Ranged_Bow_Release (+_Up), Ranged_1H/2H_* (crossbow) |
| Spellcast | Spell_Simple_Enter, Spell_Simple_Idle_Loop, Spell_Simple_Shoot, Spell_Simple_Exit | Ranged_Magic_Raise, _Shoot, _Spellcasting, _Spellcasting_Long, _Summon |
| Hit reaction | Hit_Chest, Hit_Head, Hit_Knockback | Hit_A, Hit_B |
| Death | Death01 (one clip only) | Death_A, Death_B (+ poses) |
| Interact | Interact, PickUp_Table, Chest_Open, Consume, Fixing_Kneeling, Push_Loop | Interact, PickUp, Use_Item, Throw, Lockpick, Lockpicking |
| Sit / talk | Sitting_Enter, Sitting_Idle_Loop, Sitting_Talking_Loop, Sitting_Exit, Idle_Talking_Loop, Yes, Idle_No_Loop | Sit_Chair_Down/Idle/StandUp, Sit_Floor_*, Waving, Cheering |
| Undead | Zombie_Idle_Loop, Zombie_Walk_Fwd_Loop, Zombie_Scratch | Skeletons_* (14 clips) |
| Villager work | Farm_Harvest, Farm_PlantSeed, Farm_Watering, TreeChopping_Loop, Walk_Carry_Loop | Chop, Dig, Hammer, Saw, Pickaxe, Fishing_*, Work_A/B/C |

**Rig A meshes:**
- `universal-base-characters/Base_Characters/Godot_-_UE/Superhero_Male_FullBody.gltf` (1.82 m, 14.3k tris) and `Superhero_Female_FullBody.gltf` (1.78 m, 15.1k tris). Only the dark skin tone is wired in the glTF; the archive's other tone textures were dropped with the duplicate `Textures` folder (re-download if wanted).
- `universal-base-characters/Hairstyles/Rigged_to_Head_Bone/glTF_Godot_-Unreal/`: Eyebrows_Female, Eyebrows_Regular, Hair_Beard, Hair_Buns, Hair_Buzzed, Hair_BuzzedFemale, Hair_Long, Hair_SimpleParted (skinned, attach to the shared skeleton). The `Origin_at_0` copies are unrigged and two of them (Hair_Buns, Hair_BuzzedFemale) carry a 0.01 root scale; prefer the rigged set.
- `modular-character-outfits-fantasy/Exports/glTF_Godot-Unreal/Outfits/`: Male_Peasant, Female_Peasant, Male_Ranger, Female_Ranger (8.5k–26k tris, BaseColor/Normal/ORM).
- `.../Modular_Parts/`: per outfit and sex: Arms, Body, Feet, Legs; Ranger adds Acc_Pauldron(s), Arms_Bracer, Body_Belts, Feet_Boots, Feet_Kneepads, Head_Hood (26 parts).
- Local fix in `Base_Characters/Godot_-_UE/`: the upstream glTFs reference `T_Eye_Normal_png.png` and `T_Hair_1_Normal_png.png`, which the archive lacks. Both were created as copies of the correctly named files; see `LOCAL_FIX.txt` there.

### Rig family B: KayKit Rig_Medium (complete alternative; do not mix with A)

23 joints: `root, hips, spine, chest, head, upperarm.l/r, lowerarm, wrist, hand, handslot, upperleg, lowerleg, foot, toes`. Shared by all Adventurers and Skeletons. `Mannequin_Medium` has 21 (no `handslot`). `Rig_Large` (23 joints, 4 units tall) is a separate proportion set for big creatures; only the mannequin ships for it in the free tier.

- `kaykit/adventurers/Characters/gltf/`: Barbarian, Knight, Mage, Ranger, Rogue, Rogue_Hooded (5.8k–8.9k tris, one 1024 atlas each). Hand items in `Assets/gltf` (31: swords, axes, bows, crossbows, shields, staff, wand, spellbook, quiver, mug).
- `kaykit/skeletons/characters/gltf/`: Skeleton_Mage, Skeleton_Minion, Skeleton_Rogue, Skeleton_Warrior, plus 13 weapons/shields.
- `kaykit/character-animations/Animations/gltf/Rig_Medium/` (131 clips excluding T-poses), one GLB per group:
  - `Rig_Medium_General`: Death_A, Death_A_Pose, Death_B, Death_B_Pose, Hit_A, Hit_B, Idle_A, Idle_B, Interact, PickUp, Spawn_Air, Spawn_Ground, Throw, Use_Item
  - `Rig_Medium_MovementBasic`: Jump_Full_Long, Jump_Full_Short, Jump_Idle, Jump_Land, Jump_Start, Running_A, Running_B, Walking_A, Walking_B, Walking_C
  - `Rig_Medium_MovementAdvanced`: Crawling, Crouching, Dodge_Backward, Dodge_Forward, Dodge_Left, Dodge_Right, Running_HoldingBow, Running_HoldingRifle, Running_Strafe_Left, Running_Strafe_Right, Sneaking, Walking_Backwards
  - `Rig_Medium_CombatMelee`: Melee_1H_Attack_Chop, _Jump_Chop, _Slice_Diagonal, _Slice_Horizontal, _Stab; Melee_2H_Attack_Chop, _Slice, _Spin, _Spinning, _Stab; Melee_2H_Idle; Melee_Block, Melee_Block_Attack, Melee_Block_Hit, Melee_Blocking; Melee_Dualwield_Attack_Chop, _Slice, _Stab; Melee_Unarmed_Attack_Kick, _Punch_A; Melee_Unarmed_Idle
  - `Rig_Medium_CombatRanged`: Ranged_1H_Aiming, _Reload, _Shoot, _Shooting; Ranged_2H_Aiming, _Reload, _Shoot, _Shooting; Ranged_Bow_Aiming_Idle, _Draw, _Draw_Up, _Idle, _Release, _Release_Up; Ranged_Magic_Raise, _Shoot, _Spellcasting, _Spellcasting_Long, _Summon
  - `Rig_Medium_Simulation`: Cheering, Lie_Down, Lie_Idle, Lie_StandUp, Push_Ups, Sit_Chair_Down, Sit_Chair_Idle, Sit_Chair_StandUp, Sit_Floor_Down, Sit_Floor_Idle, Sit_Floor_StandUp, Sit_Ups, Waving
  - `Rig_Medium_Special`: EXPERIMENTAL_Medium_Transform, Skeletons_Awaken_Floor, _Awaken_Floor_Long, _Awaken_Standing, _Death, _Death_Pose, _Death_Resurrect, _Idle, _Inactive_Floor_Pose, _Inactive_Standing_Pose, _Spawn_Ground, _Taunt, _Taunt_Longer, _Walking
  - `Rig_Medium_Tools`: Chop, Chopping, Dig, Digging, Fishing_Bite, _Cast, _Catch, _Idle, _Reeling, _Struggling, _Tug, Hammer, Hammering, Holding_A/B/C, Lockpick, Lockpicking, Pickaxe, Pickaxing, Saw, Sawing, Work_A/B/C, Working_A/B/C
- `Rig_Large` (28 clips): CombatMelee (Melee_1H_Slash, _1H_Stab, _2H_Attack, _2H_Idle, _2H_Slam, _Block, _Block_Attack, _Block_Hit, _Blocking, _Dualwield_Slash, _Dualwield_SlashCombo, _Unarmed_Idle, _Unarmed_Kick, _Unarmed_Punch, _Unarmed_Smash), General (Death_A, Death_A_Pose, Hit_A, Idle_A, Idle_B), MovementAdvanced (Dodge ×4), MovementBasic (Running_A, Walking_A), Simulation (Flexing), Special (EXPERIMENTAL_Large_Transform).
- The Adventurers and Skeletons packs each repeat `Rig_Medium_General` and `Rig_Medium_MovementBasic`; the animations pack is the superset.

### Other rigs (each self-contained; clips do not transfer)

| Pack | Rig | Clips |
|---|---|---|
| `quaternius/legacy-ultimate-animated-animals` | `AnimalArmature`, 38–51 joints, differs per species | Wolf, Fox, Husky, ShibaInu (12): Attack, Death, Eating, Gallop, Gallop_Jump, Idle, Idle_2, Idle_2_HeadLow, Idle_HitReact_Left, Idle_HitReact_Right, Jump_ToIdle, Walk. Alpaca, Deer, Donkey, Horse, Horse_White, Stag (13) and Bull, Cow (12): Attack_Headbutt, Attack_Kick, Death, Eating, Gallop, Gallop_Jump, Idle, Idle_2, Idle_Headlow, Idle_HitReact_Left (+Right), Jump_toIdle, Walk. Clip names carry an `AnimalArmature\|` prefix |
| `quaternius/legacy-easy-enemy` | one armature per creature | Rat: Attack, Death, Idle, Jump, Run, Walk. Spider: Attack, Death, Idle, Jump, Walk. Snake, Snake_angry: Attack, Idle, Jump, Walk (no death). Frog: Attack, Death, Idle, Jump. Wasp: Attack, Death, Flying. Names prefixed `<Creature>Armature\|<Creature>_` |
| `quaternius/legacy-animated-knight` | `HumanArmature`, 31 joints | Death, Idle, Idle_swordLeft, Idle_swordRight, Jump, Roll, Roll_sword, Run, Run_swordAttack, Run_swordRight, swordAttackJump, Walking; plus 8 static helmet/weapon models |
| `kenney/mini-characters`, `kenney/mini-dungeon` (human, orc) | 7 joints (root, leg-left/right, torso, arm-left/right, head) | 32 each: static, idle, walk, sprint, jump, fall, crouch, sit, drive, die, pick-up, emote-yes, emote-no, holding-right/left/both (+ -shoot), attack-melee-right/left, attack-kick-right/left, interact-right/left, wheelchair-* (7) |
| `kenney/graveyard-kit` characters (ghost, keeper, skeleton, vampire, zombie) | node animation, no skin | same 32 names |

## 3. Catalogue

Licence statement = where CC0 was read. "In pack" means the licence file shipped in the folder.

### Quaternius (quaternius.com), author Quaternius

Source for the first seven rows: the free "Standard" upload on itch.io, via the anonymous free-download flow. Licence files in these packs say CC0 1.0; the pack pages on quaternius.com say the same.

| Pack | Licence statement | Source URL | Local path | Size | Contents |
|---|---|---|---|---|---|
| Universal Base Characters [Standard] | In pack `License_Standard.txt` | https://quaternius.itch.io/universal-base-characters | `quaternius/universal-base-characters` | 64 MB | 2 rigged bodies, 8 hair/brow/beard models (rigged and unrigged). Rig A |
| Universal Animation Library [Standard] | In pack `License.txt` | https://quaternius.itch.io/universal-animation-library | `quaternius/universal-animation-library` | 15 MB | 43 clips, with and without root motion. Rig A |
| Universal Animation Library 2 [Standard] | In pack `License.txt` | https://quaternius.itch.io/universal-animation-library-2 | `quaternius/universal-animation-library-2` | 18 MB | 43 clips ×2, `Mannequin_F.glb`. Rig A |
| Modular Character Outfits – Fantasy [Standard] | In pack `License_Standard.txt` | https://quaternius.itch.io/modular-character-outfits-fantasy | `quaternius/modular-character-outfits-fantasy` | 129 MB | 4 outfits, 26 parts. Rig A. `Outfits` and `Modular_Parts` each hold their own copy of the textures |
| Medieval Village MegaKit [Standard] | In pack `License_Standard.txt` | https://quaternius.itch.io/medieval-village-megakit | `quaternius/medieval-village-megakit` | 59 MB | 176 pieces: Wall_Plaster_ (12) and Wall_UnevenBrick_ (6) with Straight, Door and Window variants, Wall_Arch, Floor_ (Brick, RedBrick, UnevenBrick, WoodDark, WoodLight), Roof_RoundTiles_ 4x4 to 8x14, Roof_Tower, Roof_Wooden, Stairs_Exterior_ (15), Stair_Interior_ (4), Door_ (8), DoorFrame_, Window_ (6), WindowShutters_ (8), Balcony_, Overhang_, Corner_, HoleCover_, Prop_ (Chimney, Crate, Wagon, Vines, fences, bricks) |
| Stylized Nature MegaKit [Standard] | In pack `License_Standard.txt` | https://quaternius.itch.io/stylized-nature-megakit | `quaternius/stylized-nature-megakit` | 50 MB | 68: CommonTree_1–5, Pine_1–5, TwistedTree_1–5, DeadTree_1–5, Bush_Common (+Flowers), Fern, Grass_Common/Wispy Short/Tall, Clover, Flowers, Plants, Mushrooms, Rock_Medium_1–3, Pebbles (11), RockPath (10), Petals |
| Fantasy Props MegaKit [Standard] | In pack `License_Standard.txt` | https://quaternius.itch.io/fantasy-props-megakit | `quaternius/fantasy-props-megakit` | 44 MB | 94: Anvil, Barrel (+Apples, Holder), Bed_Twin1/2, Bench, Bookcase, books (12), Cabinet, Cage, candles (5), Cauldron, Chair, Chalice, Chandelier, Chest_Wood, Coin (+piles), crates, Dummy, Key_Gold/Metal, Lantern_Wall, Mug, Potion_1/2/4, Pouch, Scroll_1/2, shelves, Shield_Wooden, Sword_Bronze, Axe_Bronze, Pickaxe_Bronze, Stall_Empty, Stall_Cart, Stool, Table_Large (+cutlery, plate), Torch_Metal, vases, WeaponStand, Workbench, Banner_1/2 |
| Ultimate Animated Animal Pack | Pack page | https://quaternius.com/packs/ultimateanimatedanimals.html | `quaternius/legacy-ultimate-animated-animals` | 7.3 MB | 12 rigged animals incl. Wolf, Fox, Stag, Deer, Horse, Husky |
| Easy Enemy Pack | Pack page | https://quaternius.com/packs/easyenemy.html | `quaternius/legacy-easy-enemy` | 2.4 MB | Rat, Spider, Snake, Snake_angry, Frog, Wasp (rigged, animated) |
| Modular Dungeons Pack | Pack page | https://quaternius.com/packs/modulardungeon.html | `quaternius/legacy-modular-dungeon` | 3.9 MB | 48: Wall_Modular, WallCover, Floor_Modular, Arch (+Door, bars), Column, Stairs_Modular, Fence_, Trap_spikes, Trapdoor, Torch, Chest, Barrel, Crate, Pedestal, Statue_Horse, Skull, Cobweb, Table, Banner |
| Ultimate RPG Pack | Pack page | https://quaternius.com/packs/ultimaterpg.html | `quaternius/legacy-ultimate-rpg-items` | 4.2 MB | 106 loot items: Potion1–11 (Filled/Empty), Ring1–7, Necklace1–3, Key1–4, Crystal1–5, Armor_ (5), swords, axes, hammers, daggers, bows, Arrow, Book1–4 (Open/Closed), Chest_ (3), Coin_, Crown, Scroll, Parchment, Skull, Backpack, Pouch |
| Medieval Weapons Pack | Pack page | https://quaternius.com/packs/medievalweapons.html | `quaternius/legacy-medieval-weapons` | 1.4 MB | 24: swords (5 incl. Claymore), axes (3), bows (4), daggers (2), hammers (2), Scythe, Spear, shields (5), Arrow |
| Animated Knight Pack | Pack page | https://quaternius.com/packs/knightcharacter.html | `quaternius/legacy-animated-knight` | 0.7 MB | 1 animated knight, 3 helmets, shoulder pads, 4 weapons |

The six `legacy-*` rows could not be fetched from Quaternius' Google Drive (it answered "Quota exceeded"). They are GLB conversions from a third-party mirror, https://github.com/trebeljahr/quaternius-showcase at commit `e47a86cdc6a7c57ea8c8e515602953da2e24c50e`, whose `LICENSES.md` lists each as CC0-1.0. Each folder has a `SOURCE.txt` saying so. The upstream `License.txt` is not in these folders. All six use flat per-material colours and reference no texture files.

### KayKit (kaylousberg.com), author Kay Lousberg

Licence statement for all: `License.txt` in the pack (CC0). Sources are the free uploads on itch.io unless marked GitHub.

| Pack | Source URL | Local path | Size | Contents |
|---|---|---|---|---|
| Adventurers 2.0 (free) | https://kaylousberg.itch.io/kaykit-adventurers | `kaykit/adventurers` | 6.1 MB | 6 characters, 31 hand items, 2 animation GLBs. Rig B |
| Skeletons 1.1 (free) | https://kaylousberg.itch.io/kaykit-skeletons | `kaykit/skeletons` | 4.6 MB | 4 skeletons, 13 items, 2 animation GLBs. Rig B |
| Character Animations 1.1 | https://kaylousberg.itch.io/kaykit-character-animations | `kaykit/character-animations` | 12 MB | 8 Rig_Medium + 6 Rig_Large animation GLBs, 2 mannequins |
| Dungeon Remastered 1.0 | https://github.com/KayKit-Game-Assets/KayKit-Dungeon-Remastered-1.0 (GitHub, `main`) | `kaykit/dungeon-remastered` | 9.0 MB | 203: wall_ (straight, corner, doorway, arched, gated, cracked, half, Tsplit, crossing, pillar, window variants), floor_tile_ (small, large, grates, spikes, broken), floor_dirt_, floor_wood_, floor_foundation_, stairs_, pillars, columns, barrier_, banners (42), barrels, boxes, crates, chests (+gold), coins, candles, torches, bed_, chair, table_, shelves, bottles, keys, plates, swords and shields on walls, rubble, trunks |
| Medieval Hexagon 1.0 (free) | https://kaylousberg.itch.io/kaykit-medieval-hexagon | `kaykit/medieval-hexagon` | 23 MB | 221: hex tiles (grass, water, coast, rivers, roads; with slopes), 18 buildings × 4 colours (tavern, church, blacksmith, market, castle, towers, mills, homes, barracks, mine), walls, fences, bridges, hills, mountains, trees, rocks, 26 props. PDF user guide |
| Forest Nature 1.0 (free) | https://kaylousberg.itch.io/kaykit-forest | `kaykit/forest` | 2.7 MB | 105 (Color1 only in free tier): Tree_1–4, Tree_Bare_1–2, Bush_1–4, Grass_1–2, Rock_1–3, each in several shapes |
| Fantasy Weapons Bits (free) | https://kaylousberg.itch.io/fantasy-weapons-bits | `kaykit/fantasy-weapons-bits` | 1.7 MB | 31: sword_A–E, axe_A–C, hammer_A–C, dagger_A–B, bow_A–B (±string), arrow_A–B, spear_A, halberd, staff_A–B, wand_A, shield_A–C, fistweapon_A–B |
| RPG Tools Bits (free) | https://kaylousberg.itch.io/rpg-tools-bits | `kaykit/rpg-tools-bits` | 2.0 MB | 49: anvil, lantern, torch, map (3), journal, compass, pickaxe, shovel, hammer, saw, rope, magnifying glass, blueprint, and workshop tools |
| Resource Bits (free) | https://kaylousberg.itch.io/resource-bits | `kaykit/resource-bits` | 4.0 MB | 76: gold/silver/copper/iron bars and nuggets, stone, wood logs and planks, textiles, fuel barrels |
| Furniture Bits 1.0 (free) | https://kaylousberg.itch.io/furniture-bits | `kaykit/furniture-bits` | 2.6 MB | 53: beds, chairs, stools, tables, cabinets, shelves, rugs, lamps, picture frames, pillows, couch, armchair (modern leaning) |
| Halloween Bits 1.0 (free) | https://kaylousberg.itch.io/halloween-bits | `kaykit/halloween-bits` | 3.7 MB | 63: crypt, coffin, graves, gravestones, fences, shrine, lanterns, bones, ribcage, skull post, pumpkins, paths, arch |
| Restaurant Bits 1.0 | https://github.com/KayKit-Game-Assets/KayKit-Restaurant-Bits-1.0 (GitHub, `main`) | `kaykit/restaurant-bits` | 3.9 MB | 144: plates, bowls, mugs, food, crates of produce, pots, pans, kitchen counters, stools, doors (modern kitchen leaning; tavern tableware is the useful part) |

Every KayKit model in a pack samples one shared atlas PNG next to the glTF.

### Kenney (kenney.nl), author Kenney Vleugels

Licence statement for all: `License.txt` in the pack (CC0), also shown on each asset page. Source URL pattern: `https://kenney.nl/assets/<folder name>`. Downloaded through the page's own "Continue without donating" link.

| Local path (`kenney/…`) | Size | Contents |
|---|---|---|
| `rpg-audio` | 1.1 MB | 52 OGG: footstep00–09, doorOpen, doorClose, creak, bookOpen/Close/Flip/Place, handleCoins, cloth, clothBelt, beltHandle, drawKnife, knifeSlice, chop, metalClick, metalLatch, metalPot, dropLeather, handleSmallLeather |
| `impact-sounds` | 1.2 MB | 130 OGG: footstep_ carpet/concrete/grass/snow/wood (5 each); impact Metal, Wood, Plank, Plate, Glass, Punch, Soft, Tin, Bell, Mining, Generic (light/medium/heavy) |
| `interface-sounds` | 1.1 MB | 100 OGG: click, select, confirmation, back, close, open, error, drop, scroll, switch, toggle, tick, question, maximize, minimize, pluck, bong, glass, glitch, scratch |
| `ui-audio` | 0.6 MB | 52 OGG: click, mouseclick, mouserelease, rollover, switch |
| `casino-audio` | 1.0 MB | 55 OGG: **dice-shake, dice-throw, die-throw, dice-grab**, card-*, chip-* |
| `music-jingles` | 1.5 MB | 86 short jingles (8-bit, hit, pizzicato, sax, steel styles) for stingers |
| `fantasy-ui-borders` | 1.3 MB | 9-slice fantasy panel borders, PNG |
| `ui-pack-adventure`, `ui-pack-rpg-expansion` | 1.8 MB | Buttons, panels, bars, banners, PNG + sprite sheets |
| `board-game-icons`, `game-icons` | 6.6 MB | Dice faces, cards, tokens, pawns, swords, shields; generic UI glyphs |
| `cursor-pack` | 2.9 MB | Mouse cursors |
| `rune-pack` | 3.1 MB | Rune glyph tiles in 3 colours |
| `particle-pack`, `smoke-particles` | 11 MB | Transparent-background particle sprites: flame, spark, magic, smoke, slash, star, trace |
| `light-masks` | 10 MB | Light cookie / mask textures |
| `modular-dungeon-kit` | 9.1 MB | 39: corridor, corridor-wide, room-small/wide/large (+corner, junction, intersection, end, transition), gates, stairs, template-* construction pieces |
| `modular-cave-kit` | 7.9 MB | 40: same module vocabulary as the dungeon kit in cave form, plus gate-rock, gate-overhang, ladder |
| `graveyard-kit` | 4.0 MB | 91: crypts, coffins, gravestones, crosses, fences, altars, brick walls, 5 animated characters |
| `fantasy-town-kit` | 4.2 MB | 167: walls, roofs, stairs, fountain, fences, hedges, carts, market pieces |
| `nature-kit` | 3.8 MB | 329 (glTF): trees, rocks, cliffs, plants, bridges, tents, campfire, paths |
| `castle-kit` | 2.8 MB | 76: walls, towers, gates, bridges, siege engines, flags |
| `survival-kit` | 2.1 MB | 80: campfire, bedroll, tents, tools, crates, barrels, fences |
| `mini-dungeon` | 1.9 MB | 30 tiles and props, animated chest/gate/trap, human and orc characters |
| `mini-characters` | 5.7 MB | 20 animated mini characters (knight, zombie, raider, soldier, civilians), 24 accessory models |

### PBR textures

**ambientCG**, author Lennart Demes. Licence: CC0, https://docs.ambientcg.com/license/ . Source: `https://ambientcg.com/view?id=<ID>`. Local: `ambientcg/<ID>/`, 225 MB. Maps: Color, NormalGL, Roughness, Displacement, and AmbientOcclusion/Metalness where the asset has them. 1K JPG except the four marked 2K.

| Use | Asset IDs |
|---|---|
| Stone floor / cobble | **PavingStones138 (2K)**, PavingStones128, PavingStones046, PavingStones150, Tiles143 (no AO) |
| Rock / cliff / cave | **Rock030 (2K)**, Rock051, Rock035, Rock058 |
| Grass | **Grass004 (2K)**, Grass001 |
| Forest floor, dirt, mud | **Ground037 (2K)**, Ground068, Ground078, Ground106, Ground109, Ground054, ScatteredLeaves008, Gravel023 |
| Moss | Moss002 |
| Wood planks / floor | WoodFloor043, WoodFloor051, Planks037A, Planks023A |
| Bark | Bark014, Bark012, Bark001 (no AO) |
| Plaster wall | Plaster001, Plaster002, PaintedPlaster017 (none has AO) |
| Brick / stone wall | Bricks097, Bricks085 |
| Roof tiles | RoofingTiles013A, RoofingTiles006 |
| Sand, snow | Ground080; Snow010A, Snow006 |
| Misc | Metal063 (rusted metal, no AO), Fabric061 |

**Poly Haven**. Licence: CC0, https://polyhaven.com/license . Source: `https://polyhaven.com/a/<id>`. Local: `polyhaven/textures/<id>/`, 76 MB. Maps per texture: `diff`, `nor_gl`, `rough`, `ao`, `disp` (JPG, 1K; brown_mud_leaves_01 is 2K).

| Use | IDs (author) |
|---|---|
| Dungeon / castle walls | medieval_blocks_03, castle_wall_slates, rough_block_wall, plastered_stone_wall (Rob Tuytel); stone_brick_wall_001 (Dimitrios Savva, Rico Cilliers); rustic_stone_wall_02 (Amal Kumar) |
| Floors | cobblestone_floor_04 (Rob Tuytel); mossy_cobblestone (Sơn Nguyễn); slab_tiles (Dario Barresi, Dimitrios Savva) |
| Rock | rock_face_03 (Dario Barresi, Rico Cilliers); aerial_rocks_02 (Rob Tuytel) |
| Forest ground, mud, grass | **brown_mud_leaves_01 (2K)**, forrest_ground_01, brown_mud_03 (Rob Tuytel); leafy_grass (Charlotte Baglioni) |
| Wood, bark | weathered_brown_planks (Dimitrios Savva, Rico Cilliers); medieval_wood, wood_planks_dirt, bark_brown_02 (Rob Tuytel) |
| Roofs | thatch_roof_angled (Rob Tuytel, Dimitrios Savva); roof_slates_03 (Rob Tuytel) |
| Sand, snow | sand_01, snow_02 (Rob Tuytel) |

### HDRI skies

Poly Haven, CC0 (same licence page). Local: `polyhaven/hdris/<id>_2k.hdr`, 52 MB, 2K Radiance HDR.

| Mood | ID (author) |
|---|---|
| Overcast day | overcast_soil_puresky (Jarod Guest, Sergej Majboroda) |
| Clear day with clouds | kloofendal_48d_partly_cloudy_puresky (Greg Zaal, Jarod Guest) |
| Golden hour | kloppenheim_06_puresky (Greg Zaal, Jarod Guest); belfast_sunset_puresky (Greg Zaal, Dimitrios Savva, Jarod Guest) |
| Moonlit night | moonlit_golf (Greg Zaal) |
| Starry night | rogland_clear_night, kloppenheim_02 (Greg Zaal) |
| Misty forest, overcast | misty_pines (Greg Zaal) |
| Forest at sunset | autumn_forest_04 (Alexander Scholten) |

The `_puresky` files have no ground or horizon objects and suit a game sky. The other five include real landscape in the lower half; use them for ambient lighting and reflections, or with fog hiding the horizon.

### Audio from OpenGameArt

Each folder has a `SOURCE.txt` with title, author, URL and licence. Only pages whose licence field lists **CC0 alone** were taken; pages offering CC0 alongside other licences were skipped. Source URL pattern: `https://opengameart.org/content/<folder name>`. FLAC files were converted to 16-bit WAV with ffmpeg because Godot does not import FLAC (59 files, in liquid-bottle-drink-set, door-open-door-close-set, fantozzis-footsteps-grasssand-stone and dripping-water-loop); MP3/OGG/WAV are untouched.

| Local path (`opengameart/…`) | Author | Size | Contents |
|---|---|---|---|
| `sfx/rpg-sound-pack` | artisticdude | 16 MB | 96 WAV in folders battle, inventory, interface, misc, world, NPC (beetle, giant, ogre, shade, slime, gutteral beast) |
| `sfx/80-cc0-rpg-sfx` | rubberduck | 2.1 MB | 80 OGG: spell, spell_fire, blade, chain, lock, book, creature_die/hurt/roar/monster/slime, item_coins/gem/stone/wood, metal, stones, wood |
| `sfx/100-cc0-sfx`, `sfx/100-cc0-sfx-2` | rubberduck | 5.9 MB | 200 OGG mixed impacts, clicks, creaks, hits |
| `sfx/100-cc0-metal-and-wood-sfx` | rubberduck | 2.3 MB | 100 OGG metal and wood hits, scrapes |
| `sfx/30-cc0-sfx-loops` | rubberduck | 3.6 MB | 30 OGG loops (machine, pump, saw, alarm, noise, rolling); mostly industrial, limited use |
| `sfx/20-sword-sound-effects-attacks-and-clashes` | StarNinjas | 0.4 MB | 10 swings, 10 clashes |
| `sfx/swishes-sound-pack` | artisticdude | 0.5 MB | 13 whooshes (weapon swings, usable for arrows and spell casts) |
| `sfx/magic-spell-sfx` | JaggedStone | 0.4 MB | 7 OGG spell sounds |
| `sfx/monster-sound-pack-volume-1` | Ogrebane | 2.3 MB | 18 monster growls, roars, screeches |
| `sfx/16-monster-growls` | StarNinjas | 0.3 MB | 16 growls |
| `sfx/fantozzis-footsteps-grasssand-stone` | Fantozzi | 0.9 MB | 24 footsteps on grass/sand and stone |
| `sfx/different-steps-on-wood-stone-leaves-gravel-and-mud` | TinyWorlds | 0.1 MB | 8 footstep sequences by surface |
| `sfx/door-open-door-close-set` | qubodup | 5.2 MB | 36 door opens/closes |
| `sfx/2-dice-roll-29-throws` | RPG | 2.9 MB | 29 dice throws |
| `sfx/open-chest-sfx` | Oiboo | 0.4 MB | 1 chest open |
| `sfx/10-book-page-flips` | StarNinjas | 0.2 MB | 10 page flips |
| `sfx/liquid-bottle-drink-set` | qubodup | 4.0 MB | 28 bottle open, pour, shake, swallow |
| `ambience/forest-ambience` | TinyWorlds | 0.7 MB | Forest birdsong bed (MP3) |
| `ambience/crickets-ambient-noise-loopable` | Wolfgang_ | 0.2 MB | Night crickets loop |
| `ambience/loopable-dungeon-ambience` | JaggedStone | 2.2 MB | Dungeon bed loop |
| `ambience/dungeon-ambience` | yd | 1.2 MB | Dungeon bed |
| `ambience/dark-cavern-ambient` | Paul Wortmann | 4.6 MB | 2 cavern beds |
| `ambience/dripping-water-loop` | Independent.nu | 3.4 MB | Cave/basement drip loop |
| `ambience/crowded-pub` | Bobjt | 1.9 MB | Tavern crowd walla (2 versions) |
| `ambience/fireplace-sound-loop` | PagDev | 10 MB | Fire loop (WAV) |
| `ambience/fire-crackling` | AntumDeluge | 0.3 MB | Short fire crackle |
| `ambience/wind-whoosh-loop` | SketchMan3 | 0.3 MB | Wind loop |
| `ambience/rain-loopable` | Ylmir | 2.6 MB | Rain loops |
| `music/medieval-*` (11 tracks), `music/fantasy-lament-for-a-warriors-soul` | RandomMind | 62 MB | MP3: The Old Tower Inn (tavern), The Bard's Tale, Minstrel Dance, King's Feast, Market Day (+loop), Exploration, Harvest Season, Rejoicing, Battle, Victory Theme, Defeat Theme, Lament for a Warrior's Soul |
| `music/town-theme-rpg` | cynicmusic | 1.3 MB | Town theme (MP3) |
| `music/tavern-0` | yd | 1.0 MB | Tavern tune (OGG) |

Loop points, loudness and quality vary between authors and have not been auditioned.

### Fonts (SIL Open Font License 1.1, not CC0)

Source: https://github.com/google/fonts at commit `d50d12f162efc7bde4ce60f64b03949c56c9f317`, folder `ofl/<name>`. Each local folder holds `OFL.txt` (licence with copyright line) and `METADATA.pb`. The OFL allows bundling in a game; it forbids selling the font by itself, and a modified font may not reuse a reserved name.

| Font | Copyright | Local path | Use |
|---|---|---|---|
| Cinzel (variable weight) | 2020 The Cinzel Project Authors | `fonts/cinzel` | Titles, headings |
| Cinzel Decorative (Regular, Bold, Black) | 2012 Natanael Gama, Reserved Font Name "Cinzel" | `fonts/cinzeldecorative` | Logo, chapter capitals |
| EB Garamond (variable, roman + italic) | 2017 The EB Garamond Project Authors | `fonts/ebgaramond` | Body text, DM narration |
| Alegreya (variable, roman + italic) | 2011 The Alegreya Project Authors | `fonts/alegreya` | Alternative body face, more legible at small sizes |

## 4. KayKit as a second coherent set

If the game should go fully stylised-chibi instead, this set is self-consistent and has more animation coverage, including bow: `kaykit/adventurers` + `skeletons` + `character-animations` + `dungeon-remastered` + `forest` + `halloween-bits` + `fantasy-weapons-bits` + `rpg-tools-bits` + `furniture-bits` + `restaurant-bits` + `resource-bits`, with `medieval-hexagon` for an overworld map. It has no normal maps and no exterior village kit at character scale; the hexagon buildings are map miniatures.

## 5. Not installed

### Not CC0: owner decision needed

Both are free downloads from Quaternius and fit Rig A exactly, but their licence file is the **Quaternius Asset License (QAL) v1.0** (https://quaternius.com/license.html, dated 2026-08-28), not CC0. QAL allows free use in commercial games without credit and forbids redistributing the assets as assets. They were downloaded for inspection and left out of this folder. Under QAL they must not be committed to a public repository as loose files.

| Pack | URL | What it would add |
|---|---|---|
| Characters – Fantasy Races Kit [Standard] | https://quaternius.itch.io/characters-fantasy-races | Elf_Male, Elf_Female, Orc_Male, Orc_Female on the 65-joint rig (12.7k–13.4k tris) |
| Bestiary – Dungeon Monsters Kit [Standard] | https://quaternius.itch.io/bestiary-dungeon-monsters-kit | Imp (1.68 m) and Puglin (0.93 m goblin-like) on a 55-joint subset of the same rig (no pinky or leaf bones); 5 more monsters in the paid tier |

### Manual download

| Pack | URL | Reason |
|---|---|---|
| Quaternius Ultimate Monsters (51 animated monsters incl. Orc, Demon, Dragon, Ghost, Yeti; glTF) | https://quaternius.com/packs/ultimatemonsters.html → Drive folder `18m4KpzpEzhC9wl7jzr6dUc0N8Jozr79C` | Google Drive "Quota exceeded" on 2026-12-28; retry another day. CC0 per pack page |
| Quaternius RPG Characters (Cleric, Monk, Ranger, Rogue, Warrior, Wizard; glTF) | https://quaternius.com/packs/rpgcharacters.html → `1MIRQXLfTd21HMI5rwOb6Xy0rv0xv1m8b` | Same |
| Quaternius Animated Monster Pack (Bat, Dragon, Skeleton, Slime; FBX) | https://quaternius.com/packs/animatedmonster.html → `102H-oyUM8SGYi1mW0GOgkjEu7xSdaORA` | Same; the only CC0 bat found |
| Quaternius Ultimate Modular Ruins (92 pieces; FBX) | https://quaternius.com/packs/ultimatemodularruins.html → `1ETp2ldaHaP0BkS4FBmkT-g9Yf88T_cIX` | Same |
| Quaternius Animated Zombie, Cute Monsters | https://quaternius.com/packs/animatedzombie.html , https://quaternius.com/packs/cutemonsters.html | Same; neither Drive folder contains a licence file |
| Official copies of the six `legacy-*` packs | pack pages in §3 | To replace the mirror GLBs with upstream files and `License.txt` |
| Medieval Sound Effects – Weapon Textures | https://opengameart.org/content/medieval-sound-effects-weapon-textures | CC0, about 200 MB of WAV; downloaded then removed for size |
| Quaternius 3D Card Kit – Fantasy [Standard] | https://quaternius.itch.io/3d-card-kit-fantasy | CC0, downloaded and not installed (card-game pieces, not needed) |
| KayKit packs not located as free uploads | https://kaylousberg.itch.io/ | Profile page returned a bot challenge, so only packs whose URL was known were fetched |

Paid tiers that would close gaps (prices not checked): Quaternius Universal Animation Library Pro (more clips), Modular Character Outfits – Fantasy Source (more outfits; the preview image shows plate armour, noble and wizard-like outfits), KayKit EXTRA/SOURCE tiers.

## 6. Gaps

- **Enemies on Rig A**: no CC0 skeleton, goblin, orc, bandit or cultist meshes for the Quaternius rig. Bandits and cultists can be built from Peasant/Ranger outfit parts with hood and recolour; zombies from the same with the Zombie_* clips. Skeletons exist only in KayKit style. Orcs and a goblin-like monster exist under QAL (above).
- **Class outfits on Rig A**: only Peasant and Ranger are free. No plate armour (fighter), robes (wizard) or vestments (cleric).
- **Bow animation on Rig A**: none. KayKit has a full bow set on a different rig.
- **Bats and larger monsters**: none installed. See the Drive packs above.
- **Cave kit in the megakit style**: none. Options are Kenney's flat-style cave modules, or building caves from Terrain3D/voxel geometry with the rock textures here plus Nature MegaKit rocks.
- **Dungeon/crypt kit in the megakit style**: none. Village MegaKit brick walls, arches and floors can build cellars and ruins; `legacy-modular-dungeon` and KayKit Dungeon are different styles.
- **Tavern interior**: no dedicated kit. Village MegaKit shell + Fantasy Props (tables, benches, barrels, mugs, chandelier, shelves) covers it. No bar counter or fireplace model.
- **Bow release / arrow impact SFX**: nothing specific found as CC0; swishes and wood impacts can stand in.
- **Long-form or adaptive music**: 14 tracks from three authors, uneven in production.
- **Second skin tones** for the base characters were dropped with the duplicate texture folder.

## 7. Helper scripts (`_tools/`)

Plain Python 3, standard library only, written for this download; they shell out to `curl`. Run with `python3 -I`.

- `glinfo.py DIR [--full]`: per glTF/GLB: triangles, bounds, joints, animation names, image URIs.
- `catalog.py DIR rigs|models [name,filters]`: compact listing used for this file.
- `verify.py DIR`: checks every `.gltf` buffer and image URI resolves.
- `itch_dl.py`, `tex_dl.py`, `oga.py`, `gdrive.py`, `install.py`: the fetchers and the pruning copier, for re-running or extending the set. `oga.py get` refuses pages whose licence list is not exactly CC0. `gdrive.py` currently hits the quota error noted above.
