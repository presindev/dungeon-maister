# Engine vocabulary

Everything below is validated against the live game before it is applied. An unknown id, an absent creature, an item
nobody holds or a number out of bounds sends the whole answer back for repair.

## Effects (`effects`, and `effects` inside a check branch)

Each effect is an object with `type` and only the fields that type uses.

Rules effects (the engine rolls every die):
- `damage` — `target_ids`, `dice`, `damage_type`; optional `save_ability` (+ `half_on_save`), `source_id`. Bounded by the
  improvised-damage line in the prompt.
- `heal`, `temp_hp` — `target_ids`, `dice`.
- `condition` — `target_ids`, `condition`, `duration_rounds` or `duration_minutes`; optional `save_ability`. Only `prone`
  may omit a duration.
- `remove_condition` — `target_ids`, `condition`.
- `buff` — `target_ids`, `stat` (ac | attack | save | check | speed), `value` (−5…+5; speed ±30), a duration. A penalty is a
  negative value.
- `cast_spell` — `spell_id`, `source_id` (a party member; default the protagonist), `target_ids` (the willing it is cast on),
  `ritual` true if cast slowly as a ritual. A hero's spell is real only through this effect: the engine checks it is
  prepared, spends the slot and rolls the healing. Leave `target_ids` empty when it is aimed at a thing or simply cast
  (Detect Magic, Mage Hand, a Fire Bolt at a rope): then you say what it shows or does, within what the spell can do and
  what the record holds, with other effects for real changes. On someone unwilling: call a check for what it does to
  them, or start the encounter if it wounds.
- `use_feature` — `feature_id`, `source_id`, `target_ids`: Lay On Hands, Second Wind, Divine Spark, Divine Sense, Bardic Inspiration (one other person
  here, in the party or not; the engine keeps the die and rolls it when a test of theirs would fail)…
- `forced_move` — `target_ids`, `feet` (5–30), `direction` (away | toward), `source_id`.

Things and money (nothing can be given that is not held):
- `give_item` — `to_id` (a creature here, or `"scene"` for a story object left lying in this place), and either `item_id` (a rulepack item or an `item:` story id) with `from_id` (the creature that
  carries it, a container object, or the location id for something lying there), or `item_name` + `one_line` for a **new
  story object** (a letter, a token, a key to a particular door). `qty` optional. Cheap mundane rulepack items may be found
  without `from_id`.
- `take_item` — `from_id`, `item_id`, optional `to_id` (a creature; omit it when the thing is dropped, thrown away, lost,
  used up or destroyed — places are not holders).
- `transfer_coins` — `coins_cp` (1 gp = 100, 1 sp = 10), `from_id` and/or `to_id`. The payer must have the coins.

People and creatures:
- `spawn_creature` — `new_id` (`new:something`), `stat_block` (from the allowed list), optional `role`, `culture`,
  `attitude`, `where`, `one_line`, `name`. With a `role` and no `name`, a person gets a minted name: write `{new:something}`
  in prose. Without a role they stay anonymous ("the wolf", "a guard").
  Somebody who visibly holds another weapon than their stat block's (a fleshing hook, a boat pole) gets `armed_with`: they then
  fight with that. Tell of no weapon in a hand that neither the stat block nor `armed_with` gives.
  Somebody who is wounded when they appear gets `state`: `hurt` or `badly_hurt` (the engine sets their hit points, so that
  healing them is real). Illness or grief is not a wound: leave it out.
  When the person is one of the "Nameless people really here", give `from_id: "folk:<n>"` and no `where`: that figure
  becomes this person where they lie, sit or stand. Keep to what they look like (an old man stays an old man). A crowd may
  murmur or answer in passing in the narration without it; anyone who has a conversation needs it. Never tell of people,
  patients or customers who are not listed: the player sees who is there.
- `move_creature` — `target_ids`, `where`. `where: "leave"` takes them out of the scene. Never moves the protagonist.
  Someone who exists but is elsewhere (their card says where) arrives here with `move_creature` and a `where` other
  than `leave`; until then they cannot speak, be touched or be affected.
  Someone listed under "Who is here" as NOT SEEN cannot speak or be described until they arrive: bring them with
  `where: "near:<party member id>"` in the same plan, and then they may speak in it.
- `set_attitude` — `target_ids`, `attitude` (hostile | indifferent | friendly). One step at a time unless it is the
  outcome of a check. `hostile` means an enemy: someone who will fight or actively hunt the party, and the engine treats
  them so (movement stops when they come into view, a fight can start). Someone who is merely offended, suspicious or
  unhelpful stays `indifferent`: show the chill with `adjust_relationship` (trust or respect −1) instead.
- `companion_join` / `companion_leave` — `companion_id` (+ `reason` when leaving). Only companion candidates of this
  adventure can join, and only when their own conditions are met.

Place:
- `set_object_state` — `object_id` (an object or exit id from the scene card), `state` (open | closed | locked | unlocked |
  lit | unlit | broken | hidden | revealed), optional new `description`. The player sees the place drawn: when somebody
  in your telling opens, shuts, lights, puts out, knocks over, smashes or takes down a thing on the scene card (a tent
  pulled down is `broken`), say so with this effect in the same plan, or it will go on standing there.
- `add_object` — `object_kind` (catalog kinds only), optional `where`, `name` (plain), `description`.
- `walk_to` — `where` (near: | zone: | exit:). The party walks to another spot of **this same place**, because the player
  said they go there: the well, the far end of the street, a locked gate they can only look at. Anyone who comes along
  is moved with `move_creature`; whoever stays behind more than a few steps away takes no part in what is said there.
- `travel_to` — `location_id` or `exit_id` (must be a way out of the current map), optional `minutes`.
  `target_ids`: people present who go with the party (led, escorting, dragged). Anyone not listed and not of the
  party stays behind and is not in the next scene.
- `advance_time` — `minutes` (use the plan's `time_minutes` for the time the action itself takes).
- `set_weather` — `state` (clear | overcast | rain | storm | fog | snow), optional `duration_minutes` (six hours if left
  out; snow only in winter). The player sees the sky: the weather is what the Ambience line says and nothing else. Never tell of rain, snow or
  fog that is not there; when it should turn, turn it with this effect and tell it as it happens.
- `rest` — `rest_kind` (short | long).

`where` is one of: `near:<creature or object id>`, `zone:<zone id>`, `exit:<exit id>`, `out_of_sight`, `leave`.

Combat and rewards:
- `start_encounter` — `hostile_ids`, optional `surprised_ids`, `tactics` (aggressive | defensive | capture |
  flee_when_bloodied | protect:<id>). When the party closes in to strike first, `walk_to` them before it. The engine rolls initiative and runs every attack. Never narrate blows of a fight
  that has not been rolled.
- `end_encounter` — `outcome` (surrender | flee | parley): the enemy side stops fighting. Use it when a fight ends by
  words, fear or flight rather than the last hit point.
- `grant_inspiration` — `target_ids` (party), `reason`: for a moment that made the table grin.
- `grant_xp` — `xp`, `reason`: rarely. The engine awards experience itself for fights won, for each secret revealed
  and for each thread resolved; use `grant_xp` only for an achievement none of those covers.
- `end_adventure` — `ending_id` of an ending whose condition holds, or `reason` + `fact_ids` for an ending the bible did
  not foresee.

## Proposals (`proposals`): story memory

- `introduce_entity` — `entity_id` (`new:x`), `entity_kind` (npc | location | item | faction), `one_line`, optional `role`,
  `culture`. Leave `name` empty for people, places and factions (minted); give a plain lower-case `name` for an item.
  For a person, `presence`: `here` puts them in the scene; `elsewhere` or `dead` for anyone who is only spoken of.
- `establish_fact` — `subject`, `predicate`, `object` (an id) or `value`; `fact_kind` (truth | belief | rumor | intent |
  claim, with `holder` for anything but truth); `visibility` (party | dm_only | known_by + `knowers`). Party-visible facts
  need `quote`. DM-only facts need `basis` (fact ids). To change a functional fact set `supersedes`.
- `reveal_secret` — `secret_id`, `quote`. `plant_clue` — `clue_id` (or `secret_id` for an improvised clue), `quote`.
- `make_promise` — `by`, `to`, `terms`, `due_world_minutes` or `due_condition`. By the protagonist only when the player
  commits in this turn's input: `quote` those words. What others demand of the protagonist is not a promise. `resolve_promise` — `promise_id`,
  `outcome` (kept | broken | released), `reason`.
- `open_thread` — `title`, `thread_type`, `stakes`. `advance_thread` / `close_thread` — `thread_id`, `reason` (+
  `resolved` true/false to close).
- `request_clock_tick` — `clock_id`, `delta` (+1 or −1), `why`: for something in play that really hurried or hindered that
  front. Showing a portent is not a reason; days move clocks by themselves, at most one request in four hours counts.
- `adjust_attitude` — `npc_id`, `delta` (+1 or −1 step), `why`. `adjust_relationship` — `npc_id`, `axis` (trust |
  affection | respect | fear), `delta`, `why`.
- `npc_learns` — `npc_id`, `fact_id`, `why` (how they learned it).
- `add_alias` — `entity_id`, `alias`: when the player keeps calling someone by their own phrase ("the tall one").
- `set_flag` — `flag`, `why`: only flags named in an ending condition.

Use proposals sparingly and exactly. A turn of plain talk usually needs none.
