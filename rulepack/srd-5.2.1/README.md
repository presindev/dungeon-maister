# Rulepack `srd-5.2.1`

Static rules data for the engine in [`engine/src/Dm.Core/Rules`](../../engine/src/Dm.Core/Rules/README.md):
D&D **System Reference Document 5.2.1** (the 2024 rules), the slice needed for character levels 1–5.

- Source of truth: the pinned PDF `manuals/SRD_CC_v5.2.1.pdf` (extracted text in `knowledge/srd/`). The pinned
  files are never edited. Every record here carries `source.page`: the page of that PDF where the rule is printed.
- The SRD 5.2.1 is published by Wizards of the Coast under CC-BY-4.0. Descriptions are short paraphrases or
  quotes of that text; attribution is in `manuals/README.md`.
- Loader: `Rulepack.LoadFrom(dir)` / `Rulepack.TryLoad(dir, out problems)`. Loading validates every
  cross-reference (ids, dice expressions, damage types, conditions, effect shapes) and reports all problems at once.
- What the engine does with this data, feature by feature: [`COVERAGE.md`](COVERAGE.md).
- **This is the mechanical corpus proposed for expert review; it is not yet an approved rulepack.** Review state
  is tracked in `docs/expert-review/gates.json`, not here.

## Files

| File | Record type | Count | Contents |
| --- | --- | --- | --- |
| `skills.json` | `SkillDef` | 18 | The 18 skills and their default ability. |
| `conditions.json` | `ConditionDef` | 15 | The 15 conditions with machine-readable rules. |
| `weapons.json` | `WeaponDef` | 38 | Every SRD weapon: damage, properties, range, mastery. |
| `armor.json` | `ArmorDef` | 13 | Every SRD armor and the Shield. |
| `gear.json` | `GearDef` | 111 | Adventuring gear, ammunition, tools, packs, Potion of Healing. |
| `spells.json` | `SpellDef` | 117 | Seed spells, levels 0–3, for Cleric, Wizard, Bard, Sorcerer, Warlock, Ranger and Paladin. |
| `monsters.json` | `MonsterDef` | 55 | Stat blocks, CR 0–4. |
| `features.json` | `FeatureDef` | 139 | Species traits and class features, levels 1–5. |
| `feats.json` | `FeatureDef` | 8 | Origin feats and Fighting Style feats. |
| `species.json` | `SpeciesDef` | 9 | Human, Elf (three lineages), Dwarf, Halfling, Orc, Dragonborn (ten ancestries), Gnome (two lineages), Goliath (six giants), Tiefling (three legacies). |
| `backgrounds.json` | `BackgroundDef` | 4 | Acolyte, Criminal, Sage, Soldier. |
| `classes.json` | `ClassDef` | 12 | Monk (Warrior of the Open Hand), Fighter (Champion), Rogue (Thief), Cleric (Life), Wizard (Evoker), Barbarian (Berserker), Ranger (Hunter), Paladin (Devotion), Bard (Lore), Sorcerer (Draconic), Warlock (Fiend), Druid (Land), levels 1–5. |
| `tables.json` | `RuleTables` | 1 | XP thresholds, proficiency bonus, CR→XP, DC ladder, encounter budgets, travel pace. |
| `rules_patches.json` | `RulesPatchFile` | 1 | Versioned errata applied on top of the pinned text. |

## Conventions

- JSON, UTF-8. Property names are `snake_case`; enum values are `snake_case` strings; absent optional fields are
  omitted (the loader treats a missing field as its default).
- `id` is a stable `snake_case` identifier, unique within its kind. Saves and commands refer to ids, never names.
- Distances are in feet (one grid cell = 5 feet). Dice are expressions such as `2d6`, `1d8+2`.
- Abilities: `str dex con int wis cha`. Damage types and creature types are listed in `tables.json`.
- Type notation below: `list<T>`, `map<string, T>`, `T?` = optional.
- The "Example" column shows a real value taken from this rulepack.

## Common: `source` and the record base

Every record has these three fields.

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"acrobatics"` |
| `name` | string | Display name as printed. | `"Acrobatics"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 9, "section": "Playing the Game > Proficiency > Skills table"}` |

`source`:

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `doc` | string | Document the rule comes from. Default `"SRD 5.2.1"`. | `"SRD 5.2.1"` |
| `page` | int | Page of the pinned PDF. | `9` |
| `section` | string | Section heading on that page. | `"Playing the Game > Proficiency > Skills table"` |

## `skills.json` — `SkillDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"acrobatics"` |
| `name` | string | Display name as printed. | `"Acrobatics"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 9, "section": "Playing the Game > Proficiency > Skills table"}` |
| `ability` | Ability | One of: str, dex, con, int, wis, cha. | `"dex"` |
| `description` | string | What the skill covers. | `"Stay on your feet in a tricky situation, or perform an acrobatic stunt."` |

## `conditions.json` — `ConditionDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"blinded"` |
| `name` | string | Display name as printed. | `"Blinded"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 177, "section": "Rules Glossary > Blinded [Condition]"}` |
| `description` | string | Rules text summary. | `"While you have the Blinded condition, you experience the following effects. Can't See. You can't see and a…` |
| `rules` | ConditionRules | Machine-readable rules, see below. | `{"cannot_see": true}` |

`rules` (`ConditionRules`) is what the engine actually reads; a condition does nothing that is not listed here.
All flags default to false.

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `implies` | list<string> | Other conditions the bearer also counts as having (Paralyzed → Incapacitated). | `["incapacitated"]` |
| `no_actions` | bool | Cannot take actions, bonus actions or reactions; concentration ends. | `true` |
| `speed_zero` | bool | Speed is 0 and cannot be raised. | `true` |
| `cannot_see` | bool | Cannot see: fails sight checks, attacks at disadvantage, attacked at advantage. | `true` |
| `unseen` | bool | Cannot be seen without special senses: attacks at advantage, attacked at disadvantage, advantage on initiative. | `true` |
| `attack_disadvantage` | bool | The bearer's attack rolls have Disadvantage. | `true` |
| `attacked_advantage` | bool | Attack rolls against the bearer have Advantage. | `true` |
| `attacked_advantage_within5_else_disadvantage` | bool | Prone: attackers within 5 ft have advantage, others disadvantage. | `true` |
| `check_disadvantage` | bool | The bearer's ability checks have Disadvantage. | `true` |
| `only_while_source_visible` | bool | The attack/check penalties only apply while the condition's source is in line of sight (Frightened). | `true` |
| `cannot_approach_source` | bool | Cannot willingly move closer to the source (Frightened). | `true` |
| `cannot_harm_source` | bool | Cannot attack or target the source with harmful effects (Charmed). | `true` |
| `attack_disadvantage_except_source` | bool | Disadvantage on attacks against anyone but the source (Grappled). | `true` |
| `auto_fail_saves` | list<Ability> | One of: str, dex, con, int, wis, cha. | `["str", "dex"]` |
| `save_disadvantage` | list<Ability> | One of: str, dex, con, int, wis, cha. | `["dex"]` |
| `crit_when_hit_within5` | bool | Hits from attackers within 5 ft are critical hits. | `true` |
| `initiative_disadvantage` | bool | Disadvantage on Initiative rolls. | `true` |
| `initiative_advantage` | bool | Advantage on Initiative rolls. | `true` |
| `resistances` | list<string> | Damage types resisted while the condition lasts ("all" = every type). | `["all"]` |
| `immunities` | list<string> | Damage types the bearer is immune to while it lasts. | `["poisoned"]` |
| `crawl` | bool | Standing up (ending it) costs half speed; movement is crawling (Prone). | `true` |
| `cannot_hear` | bool | Cannot hear (flavour for the DM; fails hearing checks). | `true` |
| `cannot_speak` | bool | Cannot speak (blocks nothing mechanically; for the DM). | `true` |

Example:

```json
{
 "id": "paralyzed",
 "name": "Paralyzed",
 "source": {
  "doc": "SRD 5.2.1",
  "page": 186,
  "section": "Rules Glossary > Paralyzed [Condition]"
 },
 "description": "While you have the Paralyzed condition, you experience the following effects. Incapacitated. You have the Incapacitated condition. Speed 0. Your Speed is 0 and can't increase. Saving Throws Affected. You automatically fail Strength and Dexterity saving throws. Attacks Affected. Attack rolls against you have Advantage. Automatic Critical Hits. Any attack roll that hits you is a Critical Hit if the attacker is within 5 feet of you.",
 "rules": {
  "implies": [
   "incapacitated"
  ],
  "speed_zero": true,
  "auto_fail_saves": [
   "str",
   "dex"
  ],
  "attacked_advantage": true,
  "crit_when_hit_within5": true
 }
}
```

## `weapons.json` — `WeaponDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"club"` |
| `name` | string | Display name as printed. | `"Club"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 91, "section": "Equipment > Weapons table > Simple Melee Weapons"}` |
| `weight` | double | Weight in pounds. | `2` |
| `cost_gp` | double | Price in gold pieces. | `0.1` |
| `description` | string | Rules text summary. | `"Properties: Heavy, Reach, Two-Handed (unless mounted)."` |
| `category` | string | "simple" or "martial". Default `"simple"`. | `"simple"` |
| `ranged` | bool | True for Ranged weapons (bows, crossbows, darts, slings); false for Melee weapons. | `true` |
| `damage` | string | Damage dice. Default `"1d4"`. | `"1d4"` |
| `damage_type` | string | Damage type id. Default `"bludgeoning"`. | `"bludgeoning"` |
| `properties` | list<string> | finesse, light, heavy, reach, thrown, two_handed, versatile, ammunition, loading. | `["light"]` |
| `versatile_damage` | string? | Damage when a Versatile weapon is wielded in two hands. | `"1d8"` |
| `range` | RangeSpec? | Range of a ranged or thrown weapon in feet. | `{"normal": 20, "long": 60}` |
| `ammunition` | string? | Item id of the ammunition it fires (arrow, bolt, sling_bullet…). | `"bolt"` |
| `mastery` | string? | cleave, graze, nick, push, sap, slow, topple, vex. | `"slow"` |

`range` (`RangeSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `normal` | int | Normal range in feet. | `20` |
| `long` | int | Long range in feet (attacks beyond normal range have Disadvantage). | `60` |

## `armor.json` — `ArmorDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"padded_armor"` |
| `name` | string | Display name as printed. | `"Padded Armor"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 92, "section": "Equipment > Armor table > Light Armor"}` |
| `weight` | double | Weight in pounds. | `8` |
| `cost_gp` | double | Price in gold pieces. | `5` |
| `description` | string | Rules text summary. | `""` |
| `category` | string | "light", "medium", "heavy" or "shield". Default `"light"`. | `"light"` |
| `base_ac` | int | Base AC of body armor (0 for shields). | `11` |
| `dex_cap` | int? | Maximum Dex modifier added: null = unlimited (light), 2 (medium), 0 (heavy). | `2` |
| `ac_bonus` | int | AC bonus of a shield (+2). | `2` |
| `strength_required` | int | Strength score required to avoid the 10 ft speed reduction (0 = none). | `13` |
| `stealth_disadvantage` | bool | Wearer has Disadvantage on Dexterity (Stealth) checks. | `true` |

## `gear.json` — `GearDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"acid"` |
| `name` | string | Display name as printed. | `"Acid"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 94, "section": "Equipment > Adventuring Gear > Acid"}` |
| `weight` | double | Weight in pounds. | `1` |
| `cost_gp` | double | Price in gold pieces. | `25` |
| `description` | string | Rules text summary. | `"When you take the Attack action, you can replace one of your attacks with throwing a vial of Acid. Target …` |
| `kind` | string | "gear", "potion", "tool", "ammunition", "focus", "pack", "light", "kit", "container", "clothing", "treasure". Default `"gear"`. | `"gear"` |
| `use` | ItemUse? | What using the item does; absent = the DM adjudicates. | `{"cost": "action", "target": "creature", "consumed": true, "effects": [{"type": "damage", "dice": "2d6", "d…` |
| `light` | LightSpec? | Light shed while lit/held (torch: 20/20 for 60 minutes). | `{"bright": 5, "dim": 5, "minutes": 60}` |
| `tool_ability` | Ability? | For tools: the ability normally used with it. Values: str, dex, con, int, wis, cha. | `"int"` |
| `contents` | list<ItemQty> | For packs: the items inside. | `[{"item": "backpack", "qty": 1}, {"item": "ball_bearings", "qty": 1}, {"item": "bell", "qty": 1}, {"item": …` |

`use` (`ItemUse`), `light` (`LightSpec`) and pack `contents` (`ItemQty`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `cost` | string | "action" (Utilize), "bonus" (potions, SRD 5.2.1) or "free". Default `"action"`. | `"action"` |
| `target` | string | "self" or "creature" (self or a creature within 5 ft). Default `"self"`. | `"creature"` |
| `consumed` | bool | One unit leaves the inventory when used. Default `true`. | `true` |
| `effects` | list<Effect> | Effects applied to the target. | `[{"type": "damage", "dice": "2d6", "damage_type": "acid", "save": {"ability": "dex", "on_success": "none"}}]` |
| `handler` | string? | Optional check the user makes first (Healer's Kit has none; a DC 10 Medicine check to stabilise would be listed here). | `"alchemists_fire"` |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `bright` | int | Radius of Bright Light in feet. | `5` |
| `dim` | int | Additional radius of Dim Light in feet. | `5` |
| `minutes` | int | How long it burns. | `60` |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `item` | string | Item id. | `"backpack"` |
| `qty` | int | Quantity. Default `1`. | `1` |

Example:

```json
{
 "id": "potion_of_healing",
 "name": "Potion of Healing",
 "source": {
  "doc": "SRD 5.2.1",
  "page": 99,
  "section": "Equipment > Adventuring Gear > Potion of Healing"
 },
 "kind": "potion",
 "weight": 0.5,
 "cost_gp": 50,
 "description": "This potion is a magic item. As a Bonus Action, you can drink it or administer it to another creature within 5 feet of yourself. The creature that drinks the magical red fluid in this vial regains 2d4 + 2 Hit Points.",
 "use": {
  "cost": "bonus",
  "target": "creature",
  "consumed": true,
  "effects": [
   {
    "type": "heal",
    "dice": "2d4+2"
   }
  ]
 }
}
```

## Effects (used by spells, features, items and monster actions)

An effect is one flat object with a `type`; only the fields that the type needs are read. The same vocabulary is
what the Dungeon Master model may use for improvised rulings, and `EffectExecutor.Validate` enforces it.

| `type` | Needs | Does |
| --- | --- | --- |
| `damage` | `dice` and/or `amount`, `damage_type` | Damage; with `attack` it needs a hit (dice double on a critical), with `save` the target saves. |
| `heal` | `dice` and/or `amount` | Restores hit points (never above the maximum). |
| `temp_hp` | `dice` and/or `amount` | Temporary hit points; they do not stack, the higher value stays. |
| `condition` | `condition`, `duration` (Prone may omit it) | Applies a condition unless the target is immune. |
| `remove_condition` | `condition` | Ends every instance of it. |
| `modify` | `modifiers`, `duration` | Timed stat changes. |
| `move` | `feet`, `direction` (`away`/`toward`) | Forced movement in a straight line; never provokes Opportunity Attacks. |
| `teleport` | `feet` | Moves the creature to the chosen point; never provokes. |
| `light` | `bright` and/or `dim`, `duration` | The creature sheds light. |
| `summon` | `summon`, `duration` | A controllable effect with a repeatable attack (Spiritual Weapon). |
| `restore_resource` | `resource` | Restores uses of a resource pool. |
| `revive` | — | Returns a dead creature to life with `amount` (default 1) hit points. |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `type` | EffectType | One of: damage, heal, temp_hp, condition, remove_condition, modify, move, teleport, light, summon, restore_resource, revive. | `"damage"` |
| `label` | string? | Label shown in events. | `"Blinded by embers"` |
| `apply_to` | string? | "target" (default) or "self" (the source creature, e.g. a rider that buffs the attacker). | `"self"` |
| `attack` | AttackSpec? | The effect only happens on a hit; `on_hit` riders share the same roll. | `{"kind": "melee_spell"}` |
| `save` | SaveSpec? | The target saves; `on_fail` riders share the same save. | `{"ability": "dex", "on_success": "none"}` |
| `dice` | string? | Dice expression for damage/heal/temp HP, e.g. "8d6" or "1d4+1". | `"2d6"` |
| `amount` | int? | Flat amount (damage, healing, temp HP, resource uses, revive HP). | `5` |
| `amount_from` | string? | Named amount added: "level" (source's level), "proficiency", "ability_mod" (same as AddAbilityMod). | `"proficiency"` |
| `damage_type` | string? | Damage type id. | `"acid"` |
| `damage_types` | string[]? | Types the caster may choose from: the engine takes the first the target neither resists nor ignores, a weakness first. `damage_type` stays as the default shown. | `["fire", "cold"]` |
| `bursts` | bool | Dice showing their highest number are rolled again and added, up to the ability modifier (Sorcerous Burst). | `true` |
| `leap_ft` | int? | Matching damage dice send the attack on to another enemy within this distance (Chromatic Orb). | `30` |
| `drain` | bool | The source regains half the damage dealt (Vampiric Touch). | `true` |
| `add_ability_mod` | bool | Add the source's spellcasting (or supplied) ability modifier. | `true` |
| `scaling` | ScalingSpec? | How the amount grows with slot or character level. | `{"cantrip": true}` |
| `condition` | string? | Condition id. | `"frightened"` |
| `duration` | DurationSpec? | How long a timed effect lasts. | `{"unit": "hours", "amount": 1}` |
| `save_ends` | SaveEndsSpec? | A repeated save that can end the effect. | `{"when": "end", "escalate": {"type": "condition", "condition": "unconscious", "duration": {"unit": "minutes…` |
| `ends_on_damage` | bool | The timed effect ends as soon as the affected creature takes damage (Sleep, Turn Undead). | `true` |
| `creature_types` | list<string>? | Only affects creatures whose type or tags include one of these (e.g. ["undead"], ["humanoid"]). | `["fiend", "undead"]` |
| `except_creature_types` | list<string>? | Never affects creatures whose type or tags include one of these (Ghoul claw: ["undead", "elf"]). | `["undead", "elf"]` |
| `escape_dc` | int? | For the Grappled condition: the DC of the Athletics/Acrobatics check to escape. | `12` |
| `max_size` | Size? | Only affects creatures of this size or smaller. Values: tiny, small, medium, large, huge, gargantuan. | `"medium"` |
| `modifiers` | list<Modifier>? | Stat changes of a "modify" effect. | `[{"stat": "save", "adv": "advantage", "condition": "poisoned", "label": "Antitoxin"}]` |
| `feet` | int? | Distance in feet (move, teleport). | `10` |
| `direction` | string? | "away" (push) or "toward" (pull), relative to the source or area origin. | `"away"` |
| `bright` | int? | Bright Light radius in feet. | `20` |
| `dim` | int? | Additional Dim Light radius in feet. | `20` |
| `resource` | string? | Resource pool id (restore_resource). | `"second_wind"` |
| `summon` | SummonSpec? | The summoned effect. | `{"id": "spiritual_weapon", "name": "Spiritual Weapon", "move_ft": 20, "cost": "bonus", "attack": {"type": "…` |
| `on_hit` | list<Effect>? | Riders applied to the target when this effect's attack hits. | `[{"type": "modify", "modifiers": [{"stat": "speed", "value": -10}], "duration": {"unit": "source_turn_start…` |
| `on_fail` | list<Effect>? | Riders applied to the target when it fails this effect's save. | `[{"type": "condition", "condition": "incapacitated", "duration": {"unit": "minutes", "amount": 1}, "ends_on…` |

`attack` (`AttackSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `kind` | AttackKind | One of: melee_weapon, ranged_weapon, melee_spell, ranged_spell. | `"melee_spell"` |
| `bonus` | int? | Total attack bonus; null = derive from the source (spell attack bonus or weapon ability + proficiency). | `2` |
| `reach_ft` | int | Reach of a melee attack in feet. Default `5`. | `5` |
| `range_ft` | int | Normal range in feet for ranged attacks (0 = melee only). | `20` |
| `long_range_ft` | int | Long range in feet. | `60` |

`save` (`SaveSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `ability` | Ability | One of: str, dex, con, int, wis, cha. | `"dex"` |
| `dc` | int? | Fixed DC; null = the source's save DC (spell save DC, feature DC…). | `13` |
| `on_success` | SaveSuccess | What a successful save does to damage: none or half. Non-damage effects are always negated. Values: none, half. Default `SaveSuccess.None`. | `"none"` |
| `ignore_cover` | bool | Half and three-quarters cover give no bonus to this save (Sacred Flame). | `true` |
| `or` | Ability? | The target may use the better of this ability and `ability` (grapple/shove: Str or Dex). Values: str, dex, con, int, wis, cha. | `"dex"` |
| `advantage_in_fight` | bool | The target saves with Advantage while there is fighting (Charm Person). | `true` |

`save_ends` (`SaveEndsSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `when` | TurnPhase | One of: start, end. Default `TurnPhase.End`. | `"end"` |
| `ability` | Ability? | Null = the same ability as the original save. Values: str, dex, con, int, wis, cha. | `"wis"` |
| `dc` | int? | Null = the same DC as the original save. | `13` |
| `escalate` | Effect? | If set, a FAILED repeat save replaces this effect with the given one (Sleep: Incapacitated → Unconscious). The original effect ends either way. | `{"type": "condition", "condition": "unconscious", "duration": {"unit": "minutes", "amount": 1}, "ends_on_da…` |
| `on_damage` | bool | The save is also repeated, with Advantage, each time the creature takes damage (Hideous Laughter). | `true` |

`duration` (`DurationSpec`). One minute is 10 rounds; in combat durations tick on turns, outside it on the world clock.

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `unit` | DurationUnit | One of: instant, rounds, minutes, hours, permanent, source_turn_start, source_turn_end, target_turn_start, target_turn_end. Default `DurationUnit.Instant`. | `"hours"` |
| `amount` | int | How many units (or which next turn). Default `1`. | `1` |

`scaling` (`ScalingSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `dice_per_slot_level` | string? | Dice added per spell slot level above the spell's level, e.g. "1d6". | `"1d6"` |
| `amount_per_slot_level` | int? | Flat amount added per slot level above the spell's level. | `5` |
| `cantrip` | bool | Cantrip scaling: the dice count is multiplied by 2/3/4 at character levels 5/11/17. | `true` |

Areas (`AreaSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `shape` | AreaShape | One of: sphere, cone, line, cube, emanation. | `"sphere"` |
| `size_ft` | int | Radius (sphere, emanation), length (cone, line) or side (cube) in feet. | `5` |
| `width_ft` | int | Width of a line in feet. Default `5`. | `5` |
| `origin` | string | "point" (a chosen point within range) or "self" (originates from the source's space). Default `"point"`. | `"point"` |

`summon` (`SummonSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Id of the summoned effect. | `"spiritual_weapon"` |
| `name` | string | Display name. | `"Spiritual Weapon"` |
| `move_ft` | int | How far it can be moved when its attack is repeated. Default `20`. | `20` |
| `cost` | string | "bonus" or "action": the cost of repeating the attack on later turns. Default `"bonus"`. | `"bonus"` |
| `attack` | Effect? | The (attack-gated) effect it delivers to a creature within 5 feet of it. | `{"type": "damage", "dice": "1d8", "damage_type": "force", "add_ability_mod": true, "attack": {"kind": "mele…` |

Modifiers (`Modifier`), used in `effect.modifiers` and in a feature's always-on `modifiers`:

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `stat` | ModStat | One of: ac, ac_base, attack, attacked, damage, save, check, initiative, speed, resistance, immunity, vulnerability, condition_immunity, max_hp, hp_per_level, crit_range, darkvision, passive_perception. | `"save"` |
| `value` | int? | Flat value. | `60` |
| `value_from` | string? | Named value added to `value`: "proficiency", "level", "str_mod".."cha_mod", "wis_mod_min1" (of the bearer). | `"wis_mod_min1"` |
| `dice` | string? | Bonus die rolled and added, e.g. "1d4" (Bless). | `"1d4"` |
| `penalty` | bool | `dice` is subtracted instead of added (Bane). | `true` |
| `adv` | AdvantageState? | Advantage or disadvantage granted on the roll. | `"advantage"` |
| `abilities` | list<Ability>? | Limit to these abilities (saves/checks/attacks using them). Values: str, dex, con, int, wis, cha. | `["int"]` |
| `skills` | list<string>? | Limit to these skill ids. The placeholder "$skill" is replaced by the skill chosen in the command (Guidance). | `["athletics"]` |
| `damage_type` | string? | Damage type for resistance/immunity/vulnerability ("all" = every type). | `"poison"` |
| `condition` | string? | Condition id: for condition_immunity, or "saves to avoid or end this condition" for save modifiers. | `"poisoned"` |
| `when` | string? | Situational tags that must all hold, comma separated: "melee", "ranged", "weapon", "spell", "unarmed", "armored" (wearing armor), "unarmored", "sight" (checks relying on sight), "hearing". | `"weapon"` |
| `uses` | int? | The modifier is consumed after applying to this many rolls (Guiding Bolt, Help, Vex: 1). | `1` |
| `other_id` | string? | Only for rolls against/by this creature id (Attack: the target; Attacked: the attacker). | `"m.goblin1"` |
| `label` | string? | Label shown in roll breakdowns. | `"Antitoxin"` |

## `features.json` and `feats.json` — `FeatureDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"darkvision_60"` |
| `name` | string | Display name as printed. | `"Darkvision (60 ft)"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 84, "section": "Elf"}` |
| `kind` | string | "class_feature", "species_trait", "feat", "monster_trait". Default `"class_feature"`. | `"species_trait"` |
| `category` | string? | For feats: "origin", "general", "fighting_style". | `"general"` |
| `description` | string | Rules text summary. | `"You have Darkvision with a range of 60 feet."` |
| `modifiers` | list<Modifier> | Always-on modifiers. | `[{"stat": "darkvision", "value": 60}]` |
| `grants` | GrantSpec? | One-time grants, see below. | `{"skill_choice": {"count": 1, "from": ["perception", "insight", "survival"]}}` |
| `resource` | ResourceSpec? | A pool of uses the feature gives. | `{"id": "stonecunning", "max_from": "proficiency", "recharge": "long_rest"}` |
| `actions` | list<FeatureAction> | Things the feature lets the creature do. | `[{"id": "adrenaline_rush", "name": "Adrenaline Rush", "description": "Dash as a Bonus Action; gain Temporar…` |
| `scale` | map<string, list<int>> | Level-scaled numbers by name, index 0 = level 1 (e.g. "dice": [1,1,2,2,3] for Sneak Attack). | `{"dice": [1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6, 7, 7, 8, 8, 9, 9, 10, 10]}` |
| `options` | list<string> | Named options when the feature requires a choice (Divine Order: protector/thaumaturge); each option is a feature id gained. | `["protector", "thaumaturge"]` |

`grants` (`GrantSpec`), applied once when the feature is gained:

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `skills` | list<string> | Skill proficiencies granted. | `["perception"]` |
| `skill_choice` | SkillChoice? | Skill proficiencies the player chooses. | `{"count": 1, "from": ["perception", "insight", "survival"]}` |
| `tools` | list<string> | Tool proficiencies granted. | `["thieves_tools"]` |
| `saves` | list<Ability> | One of: str, dex, con, int, wis, cha. | `["con"]` |
| `weapon_training` | list<string> | Weapon training granted ("simple", "martial"). | `["martial"]` |
| `armor_training` | list<string> | Armor training granted ("light", "medium", "heavy", "shield"). | `["heavy"]` |
| `cantrips` | list<string> | Cantrips learned. | `["light"]` |
| `spells` | list<string> | Spells that are always prepared (do not count against the prepared limit). | `["bless"]` |
| `free_spells` | map<string, string> | Always-prepared spells castable without a slot, and the resource pool that pays. | `{"hunters_mark": "favored_enemy"}` |
| `languages` | list<string> | Languages learned. | `["thieves_cant"]` |
| `expertise_count` | int | Number of skills in which the creature gains Expertise (chosen among its proficiencies). | `2` |
| `bonus_action_options` | list<string> | Actions that may be taken as a Bonus Action: "dash", "disengage", "hide" (Cunning Action, Nimble Escape). | `["dash", "disengage", "hide"]` |
| `attacks_per_action` | int? | Attacks per Attack action (Extra Attack: 2). | `2` |
| `feat_choice` | string? | Category of feat the bearer picks: "origin" (Human Versatile) or "fighting_style". | `"origin"` |
| `heroic_inspiration_on_long_rest` | bool | Gain Heroic Inspiration when finishing a Long Rest (Human: Resourceful). | `true` |

`grants.skill_choice` and a class's `skill_choices` (`SkillChoice`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `count` | int | How many skills to choose. | `1` |
| `from` | list<string> | Skill ids to choose from; empty = any skill. | `["perception", "insight", "survival"]` |

`resource` (`ResourceSpec`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Resource pool id on the creature. | `"stonecunning"` |
| `max_by_level` | list<int> | Maximum uses by character level (index 0 = level 1; the last entry extends upward). | `[1]` |
| `max_from` | string? | Alternative: "proficiency" = uses equal the proficiency bonus. | `"proficiency"` |
| `recharge` | string | "short_rest" or "long_rest": when all uses return. Default `"long_rest"`. | `"long_rest"` |
| `short_rest_regain` | int | Uses regained on a short rest when Recharge is long_rest (Second Wind, Channel Divinity: 1). | `1` |

`actions` (`FeatureAction`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Action id used in commands. | `"adrenaline_rush"` |
| `name` | string | Display name. | `"Adrenaline Rush"` |
| `description` | string | Rules text summary. | `"Dash as a Bonus Action; gain Temporary Hit Points equal to your Proficiency Bonus."` |
| `cost` | string | "action", "magic" (the Magic action), "bonus", "reaction" or "free". Default `"action"`. | `"bonus"` |
| `resource` | string? | Resource pool spent to use it. | `"adrenaline_rush"` |
| `resource_cost` | int | Uses spent. Default `1`. | `1` |
| `target` | string | "self", "creature", "ally", "enemy", "creatures" (every eligible creature in range, optionally chosen). Default `"self"`. | `"self"` |
| `range_ft` | int | Range in feet (0 = self). | `30` |
| `ability` | Ability? | Ability whose modifier and save DC (8 + PB + mod) the effects use; null = the spellcasting ability. Values: str, dex, con, int, wis, cha. | `"wis"` |
| `effects` | list<Effect> | Declarative effects applied to the targets. | `[{"type": "temp_hp", "amount_from": "proficiency"}]` |
| `handler` | string? | Code handler key for special cases; null = purely declarative. | `"adrenaline_rush"` |

Example:

```json
{
 "id": "second_wind",
 "name": "Second Wind",
 "source": {
  "doc": "SRD 5.2.1",
  "page": 47,
  "section": "Fighter"
 },
 "kind": "class_feature",
 "description": "Bonus Action: regain 1d10 + Fighter level Hit Points. Regain one use on a Short Rest and all on a Long Rest.",
 "resource": {
  "id": "second_wind",
  "max_by_level": [
   2,
   2,
   2,
   3,
   3,
   3,
   3,
   3,
   3,
   4,
   4,
   4,
   4,
   4,
   4,
   4,
   4,
   4,
   4,
   4
  ],
  "recharge": "long_rest",
  "short_rest_regain": 1
 },
 "actions": [
  {
   "id": "second_wind",
   "name": "Second Wind",
   "description": "Regain 1d10 + Fighter level Hit Points.",
   "cost": "bonus",
   "resource": "second_wind",
   "target": "self",
   "effects": [
    {
     "type": "heal",
     "dice": "1d10",
     "amount_from": "level"
    }
   ],
   "handler": "second_wind"
  }
 ]
}
```

## `species.json` — `SpeciesDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"human"` |
| `name` | string | Display name as printed. | `"Human"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 86, "section": "Human"}` |
| `creature_type` | string | Creature type of members. Default `"humanoid"`. | `"humanoid"` |
| `sizes` | list<Size> | Allowed sizes; the first is the default. Values: tiny, small, medium, large, huge, gargantuan. | `["medium", "small"]` |
| `speed` | int | Speed in feet. Default `30`. | `30` |
| `description` | string | Rules text summary. | `"Adaptable and ambitious; found everywhere."` |
| `traits` | list<string> | Feature ids of the species traits. | `["resourceful", "skillful", "versatile"]` |
| `lineages` | list<LineageDef> | Lineages to choose from (the first is the default). | `[{"id": "wood_elf", "name": "Wood Elf", "description": "Speed 35 feet. Lineage spells (Druidcraft, Longstri…` |

`lineages` (`LineageDef`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Lineage id. | `"wood_elf"` |
| `name` | string | Display name. | `"Wood Elf"` |
| `description` | string | Rules text summary. | `"Speed 35 feet. Lineage spells (Druidcraft, Longstrider, Pass without Trace) are outside this rulepack's sp…` |
| `traits` | list<string> | Feature ids that come with the lineage. | `["breath_fire"]` |
| `modifiers` | list<Modifier> | Always-on modifiers of the lineage. | `[{"stat": "darkvision", "value": 120}]` |
| `speed` | int? | Speed override in feet. | `35` |
| `cantrips` | list<string> | Cantrips known from level 1. | `["prestidigitation"]` |
| `spells_by_level` | map<string, string> | Spells gained at character levels ("3": "detect_magic"), always prepared with one free casting per long rest. | `{"3": "detect_magic", "5": "misty_step"}` |

## `backgrounds.json` — `BackgroundDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"acolyte"` |
| `name` | string | Display name as printed. | `"Acolyte"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 83, "section": "Acolyte"}` |
| `description` | string | Summary. | `"You devoted yourself to service in a temple."` |
| `ability_scores` | list<Ability> | The three abilities the background can raise (+2/+1 or +1/+1/+1). Values: str, dex, con, int, wis, cha. | `["int", "wis", "cha"]` |
| `feat` | string | Origin feat id. | `"magic_initiate"` |
| `feat_choices` | map<string, string> | Fixed choices the background makes for its feat (Magic Initiate (Cleric): {"spell_list":"cleric"}). | `{"spell_list": "cleric"}` |
| `skill_proficiencies` | list<string> | The two skills granted. | `["insight", "religion"]` |
| `tool_proficiency` | string? | Tool proficiency granted. | `"calligraphers_supplies"` |
| `equipment_packages` | list<EquipmentPackage> | Starting equipment options. | `[{"id": "a", "items": [{"item": "calligraphers_supplies", "qty": 1}, {"item": "book", "qty": 1}, {"item": "…` |

`equipment_packages` (`EquipmentPackage`, also used by classes):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Option letter ("a", "b"). Default `"a"`. | `"a"` |
| `items` | list<ItemQty> | Items received. | `[{"item": "calligraphers_supplies", "qty": 1}, {"item": "book", "qty": 1}, {"item": "holy_symbol", "qty": 1…` |
| `gp` | double | Gold pieces received. | `8` |

## `classes.json` — `ClassDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"fighter"` |
| `name` | string | Display name as printed. | `"Fighter"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 47, "section": "Fighter"}` |
| `description` | string | Summary. | `"A master of martial combat, skilled with a variety of weapons and armor."` |
| `hit_die` | int | Hit Point Die size. Default `8`. | `10` |
| `primary_abilities` | list<Ability> | One of: str, dex, con, int, wis, cha. | `["str", "dex"]` |
| `save_proficiencies` | list<Ability> | One of: str, dex, con, int, wis, cha. | `["str", "con"]` |
| `skill_choices` | SkillChoice | Skills to choose at level 1. | `{"count": 2, "from": ["acrobatics", "animal_handling", "athletics", "history", "insight", "intimidation", "…` |
| `weapon_training` | list<string> | "simple", "martial", "martial_finesse_or_light". | `["simple", "martial"]` |
| `armor_training` | list<string> | "light", "medium", "heavy", "shield". | `["light", "medium", "heavy", "shield"]` |
| `tool_proficiencies` | list<string> | Tool proficiencies. | `["thieves_tools"]` |
| `equipment_packages` | list<EquipmentPackage> | Starting equipment options. | `[{"id": "a", "items": [{"item": "chain_mail", "qty": 1}, {"item": "greatsword", "qty": 1}, {"item": "flail"…` |
| `weapon_mastery_count` | list<int> | Number of weapon kinds whose mastery the class can use, by level (empty = none). | `[3, 3, 3, 4, 4]` |
| `spellcasting` | SpellcastingProgression? | Spellcasting progression; absent for non-casters. | `{"ability": "wis", "cantrips_known": [3, 3, 3, 4, 4], "prepared": [4, 5, 6, 7, 9], "slots": [[2], [3], [4, …` |
| `levels` | list<ClassLevel> | Features by level. | `[{"level": 1, "features": ["fighting_style", "second_wind", "weapon_mastery"]}, {"level": 2, "features": ["…` |
| `subclass_level` | int | Level at which the subclass is chosen. Default `3`. | `3` |
| `subclasses` | list<SubclassDef> | Available subclasses. | `[{"id": "champion", "name": "Champion", "source": {"doc": "SRD 5.2.1", "page": 49, "section": "Champion"}, …` |
| `defaults` | ClassDefaults | Builder defaults, see below. | `{"abilities": {"str": 15, "dex": 13, "con": 14, "int": 8, "wis": 12, "cha": 10}, "background": "soldier", "…` |

`spellcasting` (`SpellcastingProgression`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `ability` | Ability | One of: str, dex, con, int, wis, cha. | `"wis"` |
| `cantrips_known` | list<int> | Cantrips known by class level (index 0 = level 1). | `[3, 3, 3, 4, 4]` |
| `prepared` | list<int> | Prepared spells of level 1+ by class level. | `[4, 5, 6, 7, 9]` |
| `slots` | list<list<int>> | Spell slots by class level: Slots[level-1][spellLevel-1]. | `[[2], [3], [4, 2], [4, 3], [4, 3, 2]]` |
| `spellbook` | bool | True for Wizards: prepared spells come from a spellbook. | `true` |
| `spellbook_start` | int | Spells in the starting spellbook / added per level. | `6` |
| `spellbook_per_level` | int | Spells added to the spellbook at each level after the first. | `2` |

`levels` (`ClassLevel`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `level` | int | Class level. | `1` |
| `features` | list<string> | Feature ids gained at that level. | `["fighting_style", "second_wind", "weapon_mastery"]` |

`subclasses` (`SubclassDef`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"champion"` |
| `name` | string | Display name as printed. | `"Champion"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 49, "section": "Champion"}` |
| `description` | string | Summary. | `"Pursue physical excellence in combat."` |
| `features` | map<string, list<string>> | Feature ids gained by class level ("3": [...]). | `{"3": ["improved_critical", "remarkable_athlete"]}` |
| `always_prepared` | map<string, list<string>> | Always-prepared spells by class level ("3": [...]). | `{"3": ["aid", "bless", "cure_wounds", "lesser_restoration"], "5": ["mass_healing_word", "revivify"]}` |

`defaults` (`ClassDefaults`): what the character builder chooses when the caller does not.

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `abilities` | AbilityScores? | Standard array assignment suggested for the class. | `{"str": 15, "dex": 13, "con": 14, "int": 8, "wis": 12, "cha": 10}` |
| `background` | string | Default background id. | `"soldier"` |
| `skills` | list<string> | Default class skill choices. | `["perception", "survival"]` |
| `expertise` | list<string> | Default Expertise skills. | `["stealth", "sleight_of_hand"]` |
| `equipment_package` | string | Default equipment option. Default `"a"`. | `"a"` |
| `cantrips` | list<string> | Default cantrips. | `["guidance", "sacred_flame", "thaumaturgy", "light"]` |
| `spellbook` | list<string> | Default starting spellbook. | `["detect_magic", "mage_armor", "magic_missile", "sleep", "thunderwave", "shield", "burning_hands", "false_l…` |
| `prepared_spells` | list<string> | Default prepared spells at level 1. | `["bless", "cure_wounds", "guiding_bolt", "shield_of_faith"]` |
| `weapon_masteries` | list<string> | Default weapon masteries. | `["greatsword", "javelin", "flail", "longbow"]` |
| `feature_choices` | map<string, string> | Default option per choice feature id ("fighting_style": "defense", "divine_order": "protector"). | `{"fighting_style": "defense"}` |
| `asi_order` | list<Ability> | Ability raised by the default level-4 Ability Score Improvement (+2, or +1/+1 with the second entry). Values: str, dex, con, int, wis, cha. | `["str"]` |
| `spell_priority` | list<string> | Spells added to the prepared list as levels are gained, in priority order. | `["healing_word", "inflict_wounds", "spiritual_weapon", "hold_person", "aid", "lesser_restoration", "mass_he…` |

Ability scores (`AbilityScores`), used here and in monsters:

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `str` | int | Strength score. Default `10`. | `15` |
| `dex` | int | Dexterity score. Default `10`. | `13` |
| `con` | int | Constitution score. Default `10`. | `14` |
| `int` | int | Intelligence score. Default `10`. | `8` |
| `wis` | int | Wisdom score. Default `10`. | `12` |
| `cha` | int | Charisma score. Default `10`. | `10` |

## `spells.json` — `SpellDef`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"acid_splash"` |
| `name` | string | Display name as printed. | `"Acid Splash"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 107, "section": "Spell Descriptions"}` |
| `level` | int | 0 = cantrip. | `1` |
| `school` | string | School of magic. | `"evocation"` |
| `classes` | list<string> | Class ids whose spell list includes it. | `["sorcerer", "wizard"]` |
| `casting_time` | string | "action", "bonus", "reaction", or "minute" (a casting time of 1 minute or longer: cannot be cast in combat). Default `"action"`. | `"action"` |
| `after_hit` | string? | Cast right after a hit, on the creature hit: "weapon" or "melee" (melee weapon or Unarmed Strike). | `"melee"` |
| `reaction_trigger` | string? | For reaction spells: "hit_by_attack" (Shield). | `"hit_by_attack"` |
| `ritual` | bool | Can be cast as a Ritual. | `true` |
| `components` | string | Component letters, e.g. "V,S,M". Default `"V,S"`. | `"V,S"` |
| `material` | string? | Material component text. | `"a firefly or phosphorescent moss"` |
| `material_cost_gp` | double | Gold cost of the Material component. If the material text says the spell consumes it, the cost is paid from the caster's coins. | `300` |
| `range_ft` | int | Range in feet; 0 = Self, 5 with Touch = true for touch spells. | `60` |
| `touch` | bool | Range is Touch. | `true` |
| `duration` | DurationSpec | Printed duration. | `{"unit": "instant"}` |
| `concentration` | bool | Requires Concentration. | `true` |
| `description` | string | Rules text summary. | `"You create an acidic bubble at a point within range, where it explodes in a 5-foot-radius Sphere. Each cre…` |
| `higher_levels` | string? | Text of the higher-level or cantrip upgrade. | `"The damage increases by 1d6 when you reach levels 5 (2d6), 11 (3d6), and 17 (4d6)."` |
| `targeting` | SpellTargeting | How targets are chosen, see below. | `{"kind": "area", "area": {"shape": "sphere", "size_ft": 5, "origin": "point"}}` |
| `effects` | list<Effect> | Declarative effects. | `[{"type": "damage", "dice": "1d6", "damage_type": "acid", "save": {"ability": "dex", "on_success": "none"},…` |
| `handler` | string? | Code handler key for special cases (null = purely declarative). | `"spare_the_dying"` |
| `role` | string | AI role hint: "damage", "heal", "buff", "control", "defense", "utility". Default `"utility"`. | `"damage"` |

`targeting` (`SpellTargeting`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `kind` | string | "self", "creature" (one or more chosen creatures), "area" (see Area), "point", "none" (utility; the DM narrates). Default `"creature"`. | `"area"` |
| `count` | int | Number of creatures (or rays/darts) chosen. Default `1`. | `1` |
| `count_per_slot_level` | int | Extra targets per slot level above the spell's level. | `1` |
| `allow_repeat` | bool | The same creature may be chosen more than once (Magic Missile, Scorching Ray). | `true` |
| `filter` | string | "any", "ally" (willing creatures incl. self), "enemy", "other" (not self), "dead". Default `"any"`. | `"enemy"` |
| `creature_types` | list<string>? | Only creatures of these types are affected (Hold Person: humanoid). | `["humanoid"]` |
| `area` | AreaSpec? | Area of effect for kind "area". | `{"shape": "sphere", "size_ft": 5, "origin": "point"}` |
| `choose_creatures` | bool | Area spells: the caster chooses which creatures in the area are affected (Sleep). | `true` |
| `include_self` | bool | Area spells originating from self: whether the caster is affected too. | `false` |

Example:

```json
{
 "id": "hold_person",
 "name": "Hold Person",
 "source": {
  "doc": "SRD 5.2.1",
  "page": 141,
  "section": "Spell Descriptions"
 },
 "level": 2,
 "school": "enchantment",
 "classes": [
  "bard",
  "cleric",
  "druid",
  "sorcerer",
  "warlock",
  "wizard"
 ],
 "casting_time": "action",
 "ritual": false,
 "components": "V,S,M",
 "material": "a straight piece of iron",
 "range_ft": 60,
 "duration": {
  "unit": "minutes",
  "amount": 1
 },
 "concentration": true,
 "description": "Choose a Humanoid that you can see within range. The target must succeed on a Wisdom saving throw or have the Paralyzed condition for the duration. At the end of each of its turns, the target repeats the save, ending the spell on itself on a success.",
 "higher_levels": "You can target one additional Humanoid for each spell slot level above 2.",
 "role": "control",
 "targeting": {
  "kind": "creature",
  "count": 1,
  "count_per_slot_level": 1,
  "filter": "enemy",
  "creature_types": [
   "humanoid"
  ]
 },
 "effects": [
  {
   "type": "condition",
   "condition": "paralyzed",
   "duration": {
    "unit": "minutes",
    "amount": 1
   },
   "save": {
    "ability": "wis"
   },
   "save_ends": {
    "when": "end"
   }
  }
 ],
 "handler": null
}
```

## `monsters.json` — `MonsterDef`

Numbers are copied from the stat block as printed (AC, hit points, attack bonuses, save and skill totals,
passive Perception, Initiative); the engine does not recompute them.

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Stable snake_case id, unique within its kind. | `"rat"` |
| `name` | string | Display name as printed. | `"Rat"` |
| `source` | SourceRef | Where the rule is printed. | `{"doc": "SRD 5.2.1", "page": 359, "section": "Animals"}` |
| `size` | Size | One of: tiny, small, medium, large, huge, gargantuan. Default `Size.Medium`. | `"tiny"` |
| `type` | string | Creature type in lower case: "humanoid", "undead", "beast"… Default `"humanoid"`. | `"beast"` |
| `tags` | list<string> | Extra descriptors (e.g. "goblinoid"). | `["swarm"]` |
| `alignment` | string | Alignment as printed. | `"unaligned"` |
| `ac` | int | Armor Class as printed. Default `10`. | `10` |
| `hp` | int | Average hit points from the stat block. Default `1`. | `1` |
| `hp_dice` | string | Hit Dice expression. Default `"1d8"`. | `"1d4-1"` |
| `speed` | int | Walking speed in feet. Default `30`. | `20` |
| `speeds` | map<string, int> | Other speeds: "fly", "climb", "swim", "burrow". | `{"climb": 20}` |
| `abilities` | AbilityScores | Ability scores. | `{"str": 2, "dex": 11, "con": 9, "int": 2, "wis": 10, "cha": 4}` |
| `saves` | map<string, int> | Total saving throw bonuses as printed, keyed "str".."cha" (omit to use the ability modifier). | `{"dex": 5}` |
| `skills` | map<string, int> | Total skill bonuses as printed, keyed by skill id. | `{"perception": 2}` |
| `resistances` | list<string> | Damage resistances. | `["bludgeoning", "piercing", "slashing"]` |
| `immunities` | list<string> | Damage immunities. | `["poison"]` |
| `vulnerabilities` | list<string> | Damage vulnerabilities. | `["bludgeoning"]` |
| `condition_immunities` | list<string> | Condition immunities. | `["charmed", "frightened", "grappled", "paralyzed", "petrified", "prone", "restrained", "stunned"]` |
| `senses` | map<string, int> | Special senses in feet: "darkvision", "blindsight", "tremorsense", "truesight". | `{"darkvision": 30}` |
| `passive_perception` | int | Passive Perception as printed. Default `10`. | `12` |
| `languages` | list<string> | Languages. | `["Common", "Goblin"]` |
| `cr` | string | Challenge rating as printed: "0", "1/8", "1/4", "1/2", "1", "2"… Default `"0"`. | `"0"` |
| `xp` | int | XP value. | `10` |
| `pb` | int | Proficiency Bonus. Default `2`. | `2` |
| `initiative` | int | Initiative bonus as printed. | `3` |
| `gear` | list<string> | Item ids from the Gear line (only ids present in the rulepack). | `["dagger"]` |
| `traits` | list<FeatureDef> | Traits: inline feature definitions (kind "monster_trait"). Shared traits reuse the same id. | `[{"id": "agile", "name": "Agile", "description": "The rat doesn’t provoke an Opportunity Attack when it mov…` |
| `actions` | list<MonsterAction> | Actions. | `[{"id": "bite", "name": "Bite", "description": "Melee Attack Roll: +2, reach 5 ft. Hit: 1 Piercing damage."…` |
| `bonus_actions` | list<MonsterAction> | Bonus Actions. | `[{"id": "nimble_escape", "name": "Nimble Escape", "description": "The goblin takes the Disengage or Hide ac…` |
| `reactions` | list<MonsterAction> | Reactions. | `[{"id": "redirect_attack", "name": "Redirect Attack", "description": "Trigger: A creature the goblin can se…` |
| `spellcasting` | MonsterSpellcasting? | Spell list of a spellcaster. | `{"ability": "wis", "save_dc": 12, "attack_bonus": 4, "at_will": ["light", "thaumaturgy"], "per_day": {"hold…` |
| `description` | string | Short description. | `"A CR 0 tiny beast from the SRD 5.2.1 Animals section."` |

`actions`, `bonus_actions`, `reactions` (`MonsterAction`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Action id used in commands. | `"bite"` |
| `name` | string | Display name. | `"Bite"` |
| `description` | string | Stat-block text. | `"Melee Attack Roll: +2, reach 5 ft. Hit: 1 Piercing damage."` |
| `kind` | MonsterActionKind | One of: attack, multiattack, special, options, spell. Default `MonsterActionKind.Attack`. | `"attack"` |
| `attack` | AttackSpec? | Attack roll of an attack action. | `{"kind": "melee_weapon", "bonus": 2, "reach_ft": 5}` |
| `damage` | list<DamagePart> | Damage on a hit. | `[{"dice": "1", "type": "piercing"}]` |
| `bonus_damage_if_advantage` | DamagePart? | Extra damage when the attack roll had Advantage (Goblin Warrior). | `{"dice": "1d4", "type": "slashing"}` |
| `on_hit` | list<Effect> | Riders applied to the target on a hit (conditions with or without saves, forced movement…). | `[{"type": "condition", "condition": "prone", "duration": {"unit": "permanent"}, "max_size": "medium"}]` |
| `effects` | list<Effect> | Effects of a Special ability. | `[{"type": "condition", "condition": "restrained", "duration": {"unit": "permanent"}, "save": {"ability": "d…` |
| `area` | AreaSpec? | Area of a Special ability; null = single target. | `{"shape": "cone", "size_ft": 15, "origin": "self"}` |
| `range_ft` | int | Range in feet of a Special ability (0 = self/area from self). | `60` |
| `recharge` | int? | Recharge X–6: the minimum d6 roll at the start of its turn that recharges it (5 = "Recharge 5–6"). | `5` |
| `uses_per_day` | int? | Uses per day (X/Day). | `2` |
| `sequence` | list<MultiattackStep> | Steps of a Multiattack. | `[{"action": "scimitar", "count": 2, "or": ["shortbow"]}]` |
| `options` | list<string> | Standard actions offered by an "options" action. | `["disengage", "hide"]` |
| `spell` | string? | Spell id cast by a "spell" action. | `"spiritual_weapon"` |
| `spell_level` | int? | Slot level the spell is cast at when Kind = spell (default: the spell's level). | `2` |
| `handler` | string? | Code handler key for special cases. | `"giant_spider_web"` |
| `role` | string | The ability is a healing/support one (AI hint). Default `"damage"`. | `"control"` |

`damage` (`DamagePart`) and Multiattack `sequence` (`MultiattackStep`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `dice` | string | Damage dice with modifier. | `"1"` |
| `type` | string | Damage type id. | `"piercing"` |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `action` | string | Action id of this monster. | `"scimitar"` |
| `count` | int | How many times. Default `1`. | `2` |
| `or` | list<string> | Alternative action ids that may replace this step (e.g. a ranged attack instead of melee). | `["shortbow"]` |

`spellcasting` (`MonsterSpellcasting`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `ability` | Ability | One of: str, dex, con, int, wis, cha. Default `Ability.Wis`. | `"wis"` |
| `save_dc` | int | Spell save DC as printed. | `12` |
| `attack_bonus` | int | Spell attack bonus as printed. | `4` |
| `at_will` | list<string> | Spell ids castable at will. | `["light", "thaumaturgy"]` |
| `per_day` | map<string, int> | Spell id → uses per day. | `{"hold_person": 1}` |
| `omitted` | list<string> | Names of stat-block spells not present in this rulepack (kept for honesty; not castable). | `["Command"]` |

Example:

```json
{
 "id": "goblin_warrior",
 "name": "Goblin Warrior",
 "source": {
  "doc": "SRD 5.2.1",
  "page": 290,
  "section": "Monsters A–Z"
 },
 "size": "small",
 "type": "fey",
 "tags": [
  "goblinoid"
 ],
 "alignment": "chaotic neutral",
 "ac": 15,
 "initiative": 2,
 "hp": 10,
 "hp_dice": "3d6",
 "speed": 30,
 "abilities": {
  "str": 8,
  "dex": 15,
  "con": 10,
  "int": 10,
  "wis": 8,
  "cha": 8
 },
 "skills": {
  "stealth": 6
 },
 "passive_perception": 9,
 "senses": {
  "darkvision": 60
 },
 "languages": [
  "Common",
  "Goblin"
 ],
 "cr": "1/4",
 "xp": 50,
 "pb": 2,
 "gear": [
  "leather_armor",
  "scimitar",
  "shield",
  "shortbow"
 ],
 "actions": [
  {
   "id": "scimitar",
   "name": "Scimitar",
   "description": "Melee Attack Roll: +4, reach 5 ft. Hit: 5 (1d6 + 2) Slashing damage, plus 2 (1d4) Slashing damage if the attack roll had Advantage.",
   "kind": "attack",
   "attack": {
    "kind": "melee_weapon",
    "bonus": 4,
    "reach_ft": 5
   },
   "damage": [
    {
     "dice": "1d6+2",
     "type": "slashing"
    }
   ],
   "bonus_damage_if_advantage": {
    "dice": "1d4",
    "type": "slashing"
   }
  },
  {
   "id": "shortbow",
   "name": "Shortbow",
   "description": "Ranged Attack Roll: +4, range 80/320 ft. Hit: 5 (1d6 + 2) Piercing damage, plus 2 (1d4) Piercing damage if the attack roll had Advantage.",
   "kind": "attack",
   "attack": {
    "kind": "ranged_weapon",
    "bonus": 4,
    "range_ft": 80,
    "long_range_ft": 320
   },
   "damage": [
    {
     "dice": "1d6+2",
     "type": "piercing"
    }
   ],
   "bonus_damage_if_advantage": {
    "dice": "1d4",
    "type": "piercing"
   }
  }
 ],
 "bonus_actions": [
  {
   "id": "nimble_escape",
   "name": "Nimble Escape",
   "description": "The goblin takes the Disengage or Hide action.",
   "kind": "options",
   "options": [
    "disengage",
    "hide"
   ]
  }
 ],
 "description": "A CR 1/4 small fey from the SRD 5.2.1 Monsters A–Z section."
}
```

## `tables.json` — `RuleTables`

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `source` | SourceRef | Where the tables are printed. | `{"doc": "SRD 5.2.1", "page": 23, "section": "Character Advancement (p.23); Typical Difficulty Classes (p.6)…` |
| `xp_thresholds` | list<int> | XP needed to BE each level (index 0 = level 1 = 0 XP). | `[0, 300, 900, 2700, 6500, 14000, 23000, 34000, 48000, 64000, 85000, 100000, 120000, 140000, 165000, 195000,…` |
| `proficiency_by_level` | list<int> | Proficiency bonus by level (index 0 = level 1). | `[2, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 5, 5, 5, 5, 6, 6, 6, 6]` |
| `cr_xp` | map<string, int> | XP by challenge rating string. | `{"0": 10, "1/8": 25, "1/4": 50, "1/2": 100, "1": 200, "2": 450, "3": 700, "4": 1100, "5": 1800, "6": 2300, …` |
| `dc_ladder` | list<DcEntry> | Typical Difficulty Classes. | `[{"id": "very_easy", "name": "Very easy", "dc": 5}, {"id": "easy", "name": "Easy", "dc": 10}, {"id": "mediu…` |
| `encounter_xp_budgets` | list<EncounterBudget> | XP budget per character by level and difficulty. | `[{"level": 1, "low": 50, "moderate": 75, "high": 100}, {"level": 2, "low": 100, "moderate": 150, "high": 20…` |
| `travel_paces` | list<TravelPace> | Travel paces. | `[{"id": "fast", "feet_per_minute": 400, "miles_per_hour": 4, "miles_per_day": 30, "effect": "Traveling at a…` |
| `standard_array` | list<int> | The standard array of ability scores. | `[15, 14, 13, 12, 10, 8]` |
| `damage_types` | list<string> | Valid damage type ids. | `["acid", "bludgeoning", "cold", "fire", "force", "lightning", "necrotic", "piercing", "poison", "psychic", …` |
| `creature_types` | list<string> | Valid creature type ids. | `["aberration", "beast", "celestial", "construct", "dragon", "elemental", "fey", "fiend", "giant", "humanoid…` |

`dc_ladder` (`DcEntry`), `encounter_xp_budgets` (`EncounterBudget`), `travel_paces` (`TravelPace`):

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Difficulty id. | `"very_easy"` |
| `name` | string | Display name. | `"Very easy"` |
| `dc` | int | The DC. | `5` |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `level` | int | Character level. | `1` |
| `low` | int | XP per character, low difficulty. | `50` |
| `moderate` | int | XP per character, moderate difficulty. | `75` |
| `high` | int | XP per character, high difficulty. | `100` |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | "fast", "normal" or "slow". | `"fast"` |
| `feet_per_minute` | int | Feet per minute. | `400` |
| `miles_per_hour` | double | Miles per hour. | `4` |
| `miles_per_day` | int | Miles per day. | `30` |
| `effect` | string | Printed effect of the pace. | `"Traveling at a Fast pace imposes Disadvantage on a traveler's Wisdom (Perception or Survival) and Dexterit…` |

## `rules_patches.json` — errata on top of the pinned text

The pinned SRD 5.2.1 text stays the base. Official errata that change mechanics are listed in this small,
versioned file instead of being edited into the data silently. `Rulepack.Patches` exposes the list and
`Rulepack.HasPatch(id)` tells code whether one is applied.

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Patch set id. | `"srd-5.2.1-patches"` |
| `version` | int | Increases whenever the list changes. | `1` |
| `base` | string | The text the patches apply to. | `"SRD 5.2.1 (pinned PDF in manuals/)"` |
| `note` | string | Explanation. | `"Official errata applied on top of the pinned SRD text. The pinned source files are never edited; each patc…` |
| `patches` | list<RulesPatch> | The patches. | `[{"id": "stabilize-within-5-feet", "target": "rules_glossary/stable + first aid (Medicine DC 10)", "summary…` |

| Field | Type | Meaning | Example |
| --- | --- | --- | --- |
| `id` | string | Patch id (`Rulepack.HasPatch`). | `"stabilize-within-5-feet"` |
| `target` | string | What it changes: a rule name, or "spells/<id>" for data patches. | `"rules_glossary/stable + first aid (Medicine DC 10)"` |
| `summary` | string | The corrected rule. | `"Stabilizing a creature with a DC 10 Wisdom (Medicine) check requires the creature to be within 5 feet of y…` |
| `origin` | string | Where the correction comes from. | `"Player's Handbook (2024) errata, as reported in docs/expert-review/research-answers-rules.md"` |
| `applies_to` | string | "engine" (behaviour in code) or "data" (the loader rewrites fields of a record). Default `"engine"`. | `"engine"` |
| `set` | map<string, string>? | Data patches: field → new value. | `{"school": "evocation"}` |
| `status` | string | "applied" or "proposed". Default `"applied"`. | `"applied"` |
| `applied_in` | string | Where the engine or loader applies it. | `"CombatEngine Stabilize command; Items healers_kit"` |

Patches in version 1:

| Id | Changes | Applied where |
| --- | --- | --- |
| `stabilize-within-5-feet` | Stabilizing a creature with a DC 10 Wisdom (Medicine) check requires the creature to be within 5 feet of you. | CombatEngine Stabilize command; Items healers_kit |
| `flaming-sphere-evocation` | Flaming Sphere is an Evocation spell (the pinned text prints Conjuration). | Rulepack loader sets spells/flaming_sphere.school when that spell is present (it is not in the level 1-5 seed list yet) |

Origin of both: the errata to the 2024 Player's Handbook as collected in
`docs/expert-review/research-answers-rules.md`. For comparison, the pinned PDF says only "You can take the Help
action to try to stabilize a creature with 0 Hit Points, which requires a successful DC 10 Wisdom (Medicine)
check" (no distance), and prints Flaming Sphere as Conjuration. The Stabilize command always enforces the 5-foot
limit; `status` documents the decision and is what a reviewer changes to flag a patch for removal (the engine
change is then one line in `CombatEngine.DoStabilize`). The Flaming Sphere patch is applied by the loader as soon
as that spell is added to `spells.json`; it is not in the seed list today.

## Code handlers

Data is declarative wherever the effect vocabulary can express the rule. Where it cannot, the record carries a
`handler` key (or the engine keys on the feature id) and the behaviour is in C#. The complete list, with file
names, is in [`COVERAGE.md`](COVERAGE.md). A monster action whose `handler` has no implementation and no
declarative `effects` is never used by the AI and is refused by the engine with "needs the DM to adjudicate".

## Deviations

Every place where this rulepack and its engine knowingly differ from, or stop short of, the SRD 5.2.1 text.

### Scope limits

1. **Levels 1–5 only**, eleven classes with one subclass each (Fighter/Champion, Rogue/Thief, Cleric/Life Domain,
   Wizard/Evoker, Barbarian/Berserker, Ranger/Hunter, Paladin/Devotion, Bard/Lore, Sorcerer/Draconic, Warlock/Fiend, Monk/Open Hand), nine species, four backgrounds, eight feats. No multiclassing. Other classes appear only as
   spell-list names.
2. **Seed spell list**: 117 spells of levels 0–3. Consequences: a level-5 Cleric can prepare 9 spells but the
   seed list (beyond the always-prepared Life Domain spells) offers fewer, so the builder prepares what exists;
   lineage spells that are not in the list (the Wood Elf's Druidcraft and Pass without Trace) are skipped; monster spells not in the list are recorded in `spellcasting.omitted` and cannot be cast.
3. **Monsters**: 55 stat blocks of CR 0–4. Legendary actions, lair actions and spell-like traits above this
   range are out of scope.
4. **Magic items**: only the Potion of Healing. No attunement, no +1 weapons.
5. **Not modelled at all**: encumbrance and carrying capacity, mounts and vehicles, flying/climbing/swimming/
   burrowing movement (the speeds are stored but every creature moves on the ground), jumping, suffocation,
   squeezing, underwater combat, creature spaces larger than one cell (Large creatures occupy one cell),
   crafting, downtime, languages as a mechanic, starvation and thirst, object hit points, hazards and traps as
   data (use improvised effects), random encounter tables, Bastions.

### Rules simplified

6. **Monsters and NPCs die at 0 hit points**; only player characters and companions fall Unconscious and roll
   death saves (the SRD lets the DM choose either for any creature). A knock-out blow (`knock_out`) works on anyone.
   A friend who joined the party's side is knocked out instead of killed, unless the damage is massive.
   A newcomer may carry a weapon the story names (`armed_with`): it has the dice of the stat block's own attack.
7. **Ready** is limited to readying a weapon attack against the first enemy that comes into reach or range.
   Readying a spell or another action is not supported.
8. **Reactions offered**: Opportunity Attack, readied attack, Shield, Uncanny Dodge and the monster Parry. Shield
   is offered (or used automatically) only when it would turn the triggering hit into a miss, not against Magic
   Missile. Other reaction spells do not exist in the seed list.
9. **Tactical Shift** (Fighter 5) and the Withdraw option of **Cunning Strike**: the engine grants half the
   creature's Speed as extra movement for the turn and no movement for the rest of that turn provokes
   Opportunity Attacks, instead of tracking one separate non-provoking move.
10. **Cunning Strike** implements Poison (needs a Poisoner's Kit in the inventory), Trip and Withdraw. Poison's
    repeated save at the end of each turn is applied; Withdraw is simplified as in the previous point.
11. **Magic Initiate** uses the character's own class spellcasting ability when it has one (the SRD lets the
    player choose Intelligence, Wisdom or Charisma); otherwise the feat's default for that spell list.
12. **Consumed Material components** with a cost (Revivify's diamond) are paid from the caster's coins
    (`coins_cp`) at casting time; the item itself is not tracked. Non-consumed costly components are not checked.
    A free hand for Somatic/Material components is not checked. Verbal components only matter for ending Hide.
13. **Equipment handling**: the weapon an attack command names is drawn automatically as part of the attack. An
    explicit `Equip` of a weapon is free once per turn and costs the action after that (the SRD ties drawing and
    stowing to each attack of the Attack action). Donning or doffing
    a Shield takes the action. Body armor cannot be changed in combat. A thrown weapon leaves the inventory;
    picking it up is not modelled (ammunition recovery after the fight is: `Items.RecoverAmmunition` returns half).
14. **Potions and other consumables are used on oneself or on a creature within 5 feet** (the distance is
    checked in combat); throwing them (Acid,
    Alchemist's Fire, Holy Water as improvised ranged attacks) is not implemented as data. Drinking a Potion of
    Healing is a Bonus Action as the SRD says.
15. **Hide**: needs Heavy Obscurement or at least Three-Quarters Cover and no enemy with line of sight in the
    open; DC 15 Stealth; the total becomes the DC to find the creature. Hiding ends on attacking, casting a
    Verbal spell, or when an enemy gets an unobstructed line of sight. "Making a sound louder than a whisper"
    is left to the DM.
16. **Cover from creatures**: any creature standing in the line gives Half Cover. Cover from terrain comes from
    the map (`MapObject.Cover` and tiles); the engine does not compute it from geometry corner by corner.
17. **Areas of effect** are resolved on grid cell centres (sphere, cone, line, cube, emanation). A cell is in
    the area only if there is line of sight to it from the area's point of origin, so no area spreads around
    corners.
18. **Light**: three levels (bright, dim, dark) from the map's ambient level plus light carried by creatures.
    Dim light's Disadvantage on Perception and the rules for Lightly Obscured areas are applied only to checks
    flagged `Sight`; darkness makes a creature unseen to observers without Darkvision or Blindsight in range.
19. **Surrender and fleeing** are engine conventions, not SRD rules: `Flee` removes a creature from the fight
    when it stands on a map exit or edge, or no enemy within 60 feet has line of sight; `Surrender` ends its
    participation. Surrendered enemies count as defeated for XP; escaped ones do not.
20. **XP**: the XP of defeated enemies is divided equally among the party members still alive at the end.
    Levelling up is a separate, explicit call. Hit points per level use the fixed value (no rolling).
21. **Influence**: the engine reports success or failure against DC 15 (or the target's Intelligence score if
    higher) with Advantage for Friendly and Disadvantage for Hostile targets; it never changes attitude or
    behaviour by itself. That consequence belongs to the Dungeon Master.
22. **Search and Study** in combat make the check and report the total; only finding hidden creatures
    (Perception against their Stealth total) has an automatic consequence.
23. **Help** with an attack marks one enemy within 5 feet; the next attack against it by one of the helper's
    allies before the helper's next turn has Advantage. Help with a check gives Advantage on the next check with
    that skill by the chosen ally and requires the helper's proficiency in the skill.
24. **Heroic Inspiration** is spent automatically only when the command asks for it (`use_inspiration`) and the
    first roll failed; the reroll replaces the roll. **Halfling Luck** rerolls a natural 1 once, automatically.
25. **Travel pace**: `Exploration.Travel` computes distance and advances the clock. Pace effects are applied only
    in `Exploration.Sneak`/`SneakPast`/`Noticers` (Disadvantage on Stealth at Fast and Normal pace; passive
    Perception −5 at Fast pace and +5 at Slow pace). Forced march, terrain, foraging and navigation are left to the DM.

### Features and spells with partial mechanics

26. **Not mechanised, text only**: Stonecunning (its uses are tracked, the Tremorsense is not applied),
    Trance's 4-hour Long Rest (its immunity to magical sleep is applied; a Long Rest always advances 8 hours), Thieves' Cant, Second-Story Work (climb speed, Dexterity jumps),
    Remarkable Athlete's move after a critical hit (its Initiative and Athletics Advantage are applied), Alert's
    Initiative swap (its bonus is applied), Evocation Savant's two free spellbook spells (the spellbook is filled from the class defaults or the
    caller's list), Sculpt Spells (level 6, out of scope).
27. **Spells with a narrative effect only** (cast, slot spent, event emitted, the DM narrates): Detect Magic,
    Mage Hand, Mending, Prestidigitation, Thaumaturgy.
28. **Spell riders not applied**: Shocking Grasp (no Opportunity Attacks for the target), Chill Touch (no
    healing until your next turn), Light cast on an object (only on a creature or carried item), Shatter's
    Disadvantage for creatures made of inorganic material, Sleep being ended by another creature shaking the
    sleeper awake (damage does end it), Guidance/Bless dice are rolled automatically rather than chosen after
    seeing the roll, Faerie Fire does not reveal objects, Thunderwave's audible boom, Aid cast with a higher slot
    (works) on more than three creatures (not allowed), Spiritual Weapon moves automatically next to its target.
29. **Monster abilities without mechanics** (kept as text, the AI never uses them): Goblin Boss *Redirect
    Attack*, Gnoll *Rampage*, Shadow *Shadow Stealth* and the Strength drain of *Draining Swipe* (its damage is
    applied), Wight *Life Drain* maximum-HP reduction (its damage is applied), Stirge attachment after
    *Proboscis* (its damage is applied), Boar/Giant Boar charge rider on *Gore* (its damage is applied),
    Priest *Divine Aid* (the listed spells that exist are castable through the monster's spell list),
    Giant Spider *Web*: the target is Restrained on a failed save, but there is no web object with AC and hit
    points; the condition lasts until something removes it (a DM ruling with a `remove_condition` effect for
    cutting or burning the web).
30. **Monster traits without mechanics** (text only): Sunlight Sensitivity, Sunlight Weakness, Amorphous, Spider
    Climb, Web Walker, Hold Breath, Aura of Authority, Abduct, the Commoner's Training, a Swarm's sharing of
    spaces. Implemented: Pack Tactics, Undead Fortitude, Bloodied Fury and Bloodied Frenzy, Nimble Escape (Bonus
    Action options), Agile and Flyby (no Opportunity Attacks), Swarm damage when Bloodied, Parry, the Bugbear's
    Advantage against a creature it grapples, Recharge and uses per day.
31. **Parry** (Bandit Captain, Knight, Noble, Veteran) is used automatically whenever +2 AC turns the hit into a
    miss and the reaction is free.

32. **Barbarian**: Rage's 10-minute limit is not tracked, and only attacks, grapples and shoves (or the Bonus Action)
    keep it up. A Rage begun outside combat ends as soon as time passes. Weapon Mastery is not limited to melee weapons.
33. **Spells cast right after a hit** (`after_hit`: Ensnaring Strike, Divine Smite, Searing Smite): a Bonus Action later
    in the same turn, on the last creature hit that turn; a critical hit doubles their damage dice. An attack made
    after the first hit does not close the window. Only the Large-size Advantage on Ensnaring Strike's save and freeing
    somebody else from the vines are missing.
34. **Hunter's Mark** adds its die to weapon and unarmed hits (not to spell attacks); the Advantage on checks to find
    the quarry, and the longer durations of higher slots, are left to the DM. Moving the mark costs no slot.
35. **Ranger**: Druidic Warrior and Horde Breaker are not offered (Hunter's Prey is always Colossus Slayer), Deft
    Explorer's two languages are fixed, and Hunter's Lore is text only.
36. **Paladin**: Blessed Warrior, Faithful Steed and the oath spell Protection from Evil and Good
    is missing. Sacred Weapon applies to any melee weapon in hand and always deals the weapon's own damage type. Divine
    Sense reveals Celestials, Fiends and Undead within 60 feet at the moment of use; it does not sense places.

37. **Magic outside combat**: the party is taken to gather round, so range and sight to willing creatures are not checked,
    and casting an ordinary spell takes no counted time. A spell aimed at a thing is paid for and told, without mechanics.
    What Sleep or Hold Person does to someone unwilling outside a fight is an ability check by the caster, not the
    target's saving throw; a spell that wounds starts an encounter instead.

### Engine conventions that are not rules

38. One grid cell is 5 feet; diagonal steps cost 5 feet; a creature occupies one cell.
39. Initiative ties are broken by Dexterity score, then by creature id (the SRD lets the DM or players decide).
40. Area damage is rolled once and applied to every target; saves are rolled in creature-id order. This fixes
    the dice order so that a seed always replays identically.
41. An encounter stops as a `stalemate` after `EncounterSettings.MaxRounds` (default 200) rounds.
42. **Bard**: the holder's Bardic Inspiration die is rolled by the engine on the first failed D20 Test it could still turn
    into a success; there is no choice to save it for later. Cutting Words answers attack rolls that hit, not damage
    rolls or ability checks; a player is asked, a companion uses it at even odds or better. Superior features start at
    level 6 and are out of range.
43. **Tactical Mind** (Fighter) is used automatically on a failed check the DM asks for; Second Wind is spent only if it helps.
44. **Command** is always "Grovel" in a fight (Prone, and the next turn is lost); the other words are for the story.
    **Dissonant Whispers** moves the target 30 feet in a straight line without provoking and without using its Reaction.
    **Hypnotic Pattern** cannot be shaken off by an ally's action. **Suggestion** and **Charm Person** set the Charmed
    condition; what the charmed creature does is the Dungeon Master's to tell.
45. Spells with no `effects` (Minor Illusion, Knock, Disguise Self, Detect Thoughts…) are paid for and seen; what they do is
    told by the Dungeon Master within the printed text.
46. **Sorcerer**: four of the ten Metamagic options exist, and one is chosen from each of two pairs (Quickened or Twinned;
    Empowered or Heightened). An option is made ready first and paid for by the next spell it fits. Heightened Spell picks the
    enemy with most Hit Points; Empowered Spell rerolls dice in the lower half. "Points to Slot" gives back a spent slot (the
    dearest affordable) and never one above the maximum. Dragon's Breath and Elemental Affinity (level 6) are missing.
47. **Spells of the Sorcerer's list**: the damage type of Sorcerous Burst and Chromatic Orb is picked by the engine. Grease,
    Web and Stinking Cloud act once, when cast; the ground is not changed afterwards. Blindness/Deafness always blinds.
    **Fear** drives its victims 30 feet away at once, and they save at the end of each turn, in sight or not. Feather Fall,
    Ice Knife, Mirror Image, Haste, Slow, Counterspell, Vampiric Touch, Blink, Flame Blade, Flaming Sphere and True Strike are missing.
48. **Warlock**: invocations come in groups (one at level 1, two at level 2, two at level 5) instead of one free list; an
    option already known gives way to another. Fourteen of them exist; Eldritch Smite, Gaze of Two Minds, Lessons of the First
    Ones, One with Shadows and the Pact of the Chain are missing. Agonizing, Repelling and Spear always mean Eldritch Blast.
    The Pact of the Blade gives a longsword and works with any melee weapon in hand, without the choice of damage type. The
    Book of Shadows always holds Guidance, Light, Spare the Dying, Identify and Detect Magic.
49. **Spells of the Warlock's list**: Hellish Rebuke answers attacks that hurt, not damage from saves or hazards. Hex weakens
    Wisdom checks and always lasts an hour. Mind Spike does not track its target. Vampiric Touch is one touch. Ray of
    Enfeeblement does nothing on a successful save. Protection from Evil and Good gives the Disadvantage only. Counterspell, Magic
    Circle and Mirror Image are missing.
50. **Dragonborn, Gnome, Goliath, Tiefling**: the Breath Weapon is always the 15-foot Cone (no 30-foot Line) and takes the whole
    action instead of one attack. Draconic Flight is missing. A Goliath's boon on a hit (fire, frost, hill) is used by itself,
    once per turn, on the first enemy hurt while uses remain. Cloud's Jaunt is a Misty Step paid for with a use. Large Form
    gives the Advantage and the Speed but not the larger space. A Forest Gnome casts Speak with Animals free once per Long
    Rest, not Proficiency Bonus times; a Rock Gnome's clockwork devices are left to the story. Lineage spells use the best of
    Intelligence, Wisdom and Charisma unless the class already sets one. A lineage nobody named is drawn from the character's name.
51. **Monk**: tools are always a musical instrument. The Martial Arts die replaces a Monk weapon's own whenever its average is
    better. Flurry of Blows aims both blows at one creature; the second finds another enemy within reach if the first falls. With
    the Open Hand the plain flurry topples, and Push and Addle are flurries of their own (one technique for both blows); Addle
    takes away every Reaction, not only Opportunity Attacks. Step of the Wind does not change jumping. Stunning Strike is chosen
    after the hit. Uncanny Metabolism is used by itself when half the Focus Points or Hit Points are gone. A deflected blow
    can only be thrown back at the attacker, and that is chosen together with the reaction. Slow Fall is automatic.
52. **Druid**: Wild Shape offers a fixed list (wolf, boar, rat, giant wolf spider; black bear and crocodile from level 4) instead of
    known forms chosen and swapped after a rest; equipment always merges with the body. The land of the Circle is chosen once,
    not after each Long Rest. Wild Companion is missing, and so are the spells Find Familiar, Resistance, Heat Metal, Spike
    Growth, Flame Blade and Wind Wall. Produce Flame is one action that throws the flame. Moonbeam, Call Lightning, Conjure
    Animals and Flaming Sphere are summons that strike when cast and when the caster has them strike again, not when somebody
    walks into them. Entangle and Sleet Storm take hold once and leave no difficult ground. Shillelagh keeps the weapon's own damage type.

53. **Fallen with friends at hand**: when the party falls to victors with no use for the living (beasts, the
    mindless) and a friendly, conscious person stands within 60 feet, no death saving throws are rolled: the victors
    go, the bleeding is stopped, and the fallen wake at 1 hit point after the hours the defeat policy takes. The SRD
    asks a helper for an action and a DC 10 Wisdom (Medicine) check per attempt.
    A protagonist who drops to 0 hit points with no fight running is settled the same way and at once: anyone
    within 60 feet who is not hostile counts as a helper; with nobody there, the death saving throws are rolled to
    the end.
54. **Striking at the unseen**: in a fight the player is offered as targets the foes the party sees, and also any
    foe within 10 feet that is not hiding (attacks on it have Disadvantage as usual). Unseen foes farther off are
    not listed, where the SRD lets a character attack a square on a guess. A foe that has attacked in the fight
    has given itself away and is shown and listed wherever it is, until it hides again.

- A person of the adventure whose description names exactly one weapon fights with that weapon by name; the dice stay those of the stat block.
