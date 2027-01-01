# Campaign and Director — playing the game

`Dm.Core.Campaign` holds a campaign and exposes the one facade a client uses, `GameSession`.
`Dm.Core.Director` is the Dungeon Master's turn loop: it builds the prompt, gets a plan from the model,
validates it, rolls, applies the chosen branch and records everything. The model proposes; only engine code
changes the game.

Try it without Godot:

```sh
. tools/env.sh
dotnet run --project engine/src/Dm.Cli -- new --bible docs/showcase/adventure-wow-001.json --seed wow-001 --hero "a stubborn dwarf cleric who used to be a soldier" --name "Brun"
dotnet run --project engine/src/Dm.Cli -- play <campaign-id>          # free text, /help for commands
dotnet run --project engine/src/Dm.Cli -- script <campaign-id> evals/session/social.txt --out /tmp/t.md
```

Saves go to `var/adventures.sqlite` unless `--db` is given. Tests and evals always pass a temporary `--db`.

## Using a session from a client

```csharp
var packs = GamePacks.Load();                                  // rulepack, catalog, names, policy, charter, task contracts
using var store = new CampaignStore(packs.DefaultSavePath);
IChatModel model = ModelRouter.CreateDefault(ModelRoutingConfig.Load(packs.ModelsConfigPath));

var created = await CampaignFactory.CreateAsync(packs, store, model, new NewCampaignRequest {
    Seed = "wow-001", Language = "en", BiblePath = packs.DemoBiblePath,          // or Forge = true, Premise = "…"
    Hero = new HeroSpec { Name = "Mara Voss", FreeText = "a tired soldier" },    // or Species/Class/Background ids
}, progress);
GameSession session = created.Session;                         // created.OpeningUpdates holds the opening narration

// later: GameSession.Open(packs, store, model, campaignId, branchId)
```

A session is single-threaded: call it from one async flow. While a DM turn is running, synchronous commands are
refused with "busy". Nothing blocks on the model except the three async streams.

### Deterministic commands (synchronous, never call the model)

Each returns `CommandOutcome { Ok, Error, Events, Narration, StopReason, Escalate, HasPendingBeats, Revision, View }`
and, when `Ok`, has already been saved.

| Method | What it does |
|---|---|
| `View()` | The current `SceneView` (see visibility below). |
| `MoveTo(GridPos cell)` | Walks the leader along the shortest path; the party trails; doors open; stops with a `StopReason` (`hostile_sighted`, `trap_spotted`, `trap_triggered`, `npc_addresses`, `blocked`, `locked`). In combat it moves the active creature within its movement. |
| `Interact(objectId, verb)` | `examine`, `read`, `open`, `close`, `loot`, `light`, `douse`. Anything else comes back with `Escalate` set to a sentence to submit as free text. |
| `UseExit(exitId)` | Travel: generates the destination map the first time (then it is saved and never regenerated), places the party at the matching exit, starts a new scene, queues an arrival beat and an automatic checkpoint. |
| `GetLegalActions(actorId?)`, `ActorToCommand()` | The rules engine's menu for the creature whose turn it is. |
| `ExecuteCombat(CombatCommand)`, `EndTurn()`, `AnswerReaction(bool \| option)` | Combat pass-through. After each, the tactical AI plays every non-player turn until the player must decide again. |
| `Rest(RestKind.Short \| Long, choices?)` | SRD rests; refused when enemies are in sight. |
| `LevelUp(creatureId, choices?)`, `Equip`, `UseItem`, `Give`, `SetLeader` | Party management. |
| `UpdateSettings(s => …)` | `AutoOpportunityAttacks`, `AutoAcceptReactions` (Shield and the like), `ShowDcs`, `PlayerControlsCompanions`. |
| `Save()`, `CreateCheckpoint(label)`, `ListCheckpoints()`, `RestoreCheckpoint(id)` | Restore forks a new branch unless nothing was played since; the later future stays on its own branch. |
| `Export(directory?)` | Readable campaign export (default `var/exports/`). |
| `LastTurnLog()` | Context, plan and validation record of the last DM call (`/debug last`). |

### The DM (asynchronous streams of `TurnUpdate`)

| Method | When |
|---|---|
| `SubmitTextAsync(text, addresseeId?, ct, requestId?)` | The player typed something. With a `requestId`, an exact retry returns the stored result and applies nothing twice. |
| `AnswerStakesAsync(proceed, ct)` | After a `StakesOffered`: go ahead (the engine rolls and applies the branch fixed beforehand; the outcome's prose was written while the player was reading, or is streamed after the roll) or withdraw (nothing happens). Typing "yes"/"no"/"sí"/"adelante" does the same; any other text or command withdraws. |
| `PendingDmBeatsAsync(ct)` | Call whenever `HasPendingBeats` is true (after a command, a turn, or on load). The DM speaks first: opening, arrival, a hostile noticed, an NPC with something to say, a companion's reaction, a portent, a promise come due, the end of a fight, the ending. |
| `FlushBackgroundAsync()` | Wait for scene summaries before quitting. |

`TurnUpdate.Kind`, in the order a client sees them:

- `Thinking` — show a waiting state.
- `NarrationDelta` — streamed text to append as it is written. `NarrationReset` — discard the streamed draft (the plan was repaired). `Narration` — a final, validated paragraph; it replaces the draft of the same paragraph.
- `Speech` — `SpeakerId`, `SpeakerName`, `Text`.
- `StakesDraft` — the stakes of a check as the DM is still writing the rest of the ruling: `Check` and `Text`, as in
  `StakesOffered`. Show the stakes card now, not yet confirmable and with no dice. It is replaced by the
  `StakesOffered` or `CheckRolling` that follows (the text may differ after a repair) and withdrawn by
  `NarrationReset`, `Failed`, or a `Completed` with no roll. Typically 2–3 s before the roll.
- `StakesOffered` — `Check` (label, difficulty word, advantage, and the DC only if the setting allows) and `Text` (the stakes). The turn ends here with `Result.AwaitingStakes`.
- `CheckRolling` — a low-risk check is about to roll: animate dice. `RollResult` — `Roll` (natural die, other die, modifiers, total, band).
- `Events` — engine events to animate; each `GameEvent` is self-contained.
- `Question` — the DM asks the player one thing.
- `Degraded` — a fallback model is answering.
- `Completed` — `Result` (`TurnResult`: narration, speech, resolution, outcome, events, repairs, rejection codes, latency, `View`).
- `Failed` — nothing changed; `Result.KeepDraft` says to leave the player's words in the composer.

### What the client is allowed to see

`SceneView` is built inside the session from what the party perceives: explored tiles only (unexplored cells are
blank), currently visible cells, light, objects that have been seen and are not hidden (public state only), exits that
are known, creatures in sight as name, attitude, position, conditions and a health band (no hit points, no
inventory), full sheets for party members, story items held, recent journal, the combat panel and the pending
interaction. Secrets, DM-only facts, unseen creatures, hidden exits, the stored plan of a paused check and
non-public events never leave the session. Tests: `Director/ValidationTests.cs`.

## One free-text turn

Outside combat a turn is up to three small model calls instead of one large one (measured reasons and numbers:
`docs/research/dm-latency.md`). `TurnResult.Path` says which way a turn went.

1. **Lean call** (`dm_lean`, task `talk`; charter without the ruling and effect sections, no policy pack, a four-field
   schema). It either answers the turn (`route: "talk"`: narration and speech, nothing rolled, nothing changed) or
   writes a one- or two-sentence **lead-in** and passes it on (`route: "ruling"`). Path `talk`: one call, first text
   in about 2 s. An invalid lean answer is never repaired: the turn escalates to the ruling.
2. **Ruling** (`dm_turn`, the full prefix and plan schema) whenever something is attempted, risky or changes the
   world. When the player's words plainly describe an attempt (`TurnDirector.LooksLikeAttempt`: a keyword router,
   questions and recollection excluded) the lead-in (task `leadin`) and the ruling are asked **side by side**, so the
   player reads the lead-in while the ruling is thought through (path `leadin|ruling`); otherwise they run in sequence
   (path `leadin+ruling`). The ruling fixes the stakes, the skill, the DC and, for every outcome branch, a one-line
   binding **`consequence`** with its effects and proposals. It does not write the outcomes' prose (lazy branches).
   The schema puts the decision first (`resolution`, then the check's actor, ability, DC, risk and `stakes`), and the
   stakes are passed to the client as a `StakesDraft` the moment they have streamed (`SessionOptions.EarlyStakes`).
3. **Validation before anything is applied** (`PlanValidator`, `EffectOps.Validate`, Story `CanonValidator`), on every
   path through the plan. Problems go back to the model as precise repair instructions, at most twice. If it still
   fails, the player is told the DM lost the thread, nothing changes and the draft is kept.
4. **Resolution.** `risk: "high"` pauses with `StakesOffered`. Otherwise the engine rolls with its own RNG and picks
   the branch by margin (bad failure / failure / success / great success).
5. **Apply.** `CanonWriter` commits proposals; `EffectOps.Apply` runs the effects through the rules engine; time
   advances; drama and clocks update; the ruling is recorded as precedent.
6. **Telling the outcome** (`dm_outcome`, task `outcome`): a small call writes the prose for the branch that happened.
   It is shown the consequence and the engine's effects, may add speech, and may change nothing: its text passes the
   same canon checks, and if it breaks a rule, is cut off or the model is away, the player is told the pre-roll
   `consequence` sentence instead (`Rejections` then carries `OUTCOME_*`). While the player reads high stakes, the
   tellings for all branches are **pregenerated**, so going ahead needs no model call.
7. State, events and the turn log are saved in one transaction.

What this keeps from the single-call design: stakes, DC and both outcomes are fixed and validated before the dice;
the model that words the outcome cannot soften it, because the effects are already applied and its text is bound to
the committed consequence. `SessionOptions.LeanTalk`, `ParallelLeadIn`, `LazyOutcomes` and `PregenerateOutcomes`
(all on by default) switch each part off; with all off the turn is the old single `dm_turn` call (path `full`), which
is also what combat, DM beats and answers to a DM question use.

The prompt of a ruling: stable prefix first (charter `dm/charter/dm-core.md`, engine vocabulary
`dm/charter/vocabulary.md`, policy pack, rulepack digest; about 34,000 tokens, served from the prompt cache after the
first call), then the task contract (`dm/tasks/*.md`), the Story context packet (brief, entity cards, scene,
director's note), the spatial scene card as the party perceives it, who is here, exact party state, rule cards chosen
by a keyword intent guess, the rulings ledger, the last `dm_notes`, and the player's words marked as untrusted.

**What a client must handle** (all additive; a client written for the single call keeps working):

- A final `Narration` (the lead-in) can be followed by `Thinking` and more `NarrationDelta`s in the same turn.
- `AnswerStakesAsync(true)` may stream `NarrationDelta`s **after** `RollResult` (the telling of the outcome) when the
  pregenerated text was not ready.
- After `Failed`, discard everything shown since the turn began, the lead-in included.
- `TurnResult.Path` ("talk", "leadin+ruling", "leadin|ruling", "full", "npc_minor"), `TurnResult.RollAtMs`
  (milliseconds until the dice or the stakes; -1 when nothing was rolled) and `TurnResult.Stages`
  (`StageTiming` per model call: stage, model, start, duration, first text, tokens) are for HUD timing and logs.
- `TurnUpdateKind.StakesDraft` (above) and `TurnResult.StakesShownMs` (milliseconds until the stakes were first
  shown, draft or final; -1 without a check). A client that ignores the draft loses nothing but those seconds.
- `GameSession.PreviewPrompt(text)` returns the changing part of the prompt the DM would get now (diagnostics).
- New DM beats arrive through `PendingDmBeatsAsync` like any other: `defeat` (after a lost fight the protagonist
  survived; the party is at 1 hit point and hours have passed) and `after_rest` (after a long rest; switch off with
  `SessionOptions.DmAfterRest`). After `Rest(RestKind.Long)` check `HasPendingBeats`.
- `creature.sighted` events now also carry `reason: "came_along"` (an NPC travelled with the party: `travel_to` with
  `target_ids`) or `"arrived"` (`move_creature` on someone who was elsewhere). `creature.left` may carry
  `reason: "left_the_fallen"`. A talk turn emits `time.advanced` of one minute.
- `DmPolicy.Defeat` (`DefeatPolicy`, `DefeatCost`) exposes the policy pack's defeat rule.
- Story objects may lie in a place: `item.transferred` can carry `to` = the location id (text "… lies here."), and
  `give_item` accepts `to_id: "scene"`. `ITEM_DUPLICATE` is now also raised when a new story object reads as one
  already on record (the same thing found twice).
- Trouble in motion (`TurnPlan.UnderWay`, required `under_way` in every non-combat ruling and event schema) is kept per place in
  `DramaState.UnderWay` until an answer leaves it empty; see `TurnDirector.UnderWay.cs`.
- Threads have a sixth type, `loose_end` (`ThreadTypes`, `StoryThread.IsLooseEnd`, `OpenedTurn`, `LastTouchedTurn`,
  `Trackers.OpenLooseEnds()`): set-ups the DM opened and owes a payoff. `DirectorNote.LooseEnds`, `.Texture`,
  `.TextureHint` and the beat `pay_off` are new. A quest log should not list `loose_end` threads: they are the DM's
  bookkeeping, not the player's goals.
- The forge: `ForgeRequest.PatchRepairs`, `ForgeResult.DraftTime/RepairTime/PatchRepairs`,
  `ForgePacks.AbstractExample`, `BiblePatch`/`BibleEdit`, `ForgeExample.Abstract`, `OracleHistoryStore`,
  `OracleHistory.Excludes/OpeningExclusion`, `NewCampaignRequest.OracleHistoryPath`,
  `CampaignFactory.HistoryPathBeside`, `CampaignStore.DatabasePath`. A forged campaign now keeps
  `oracle-history.json` beside the campaign database without the client doing anything.
- Second pass, all additive: `TurnUpdateKind.StakesDraft` (last in the enum; carries `Check` and `Text` before the
  plan is validated: show it as "the DM is weighing this", never as a confirmed check), `TurnResult.StakesShownMs`,
  `SessionOptions.EarlyStakes` and `.LedgerFromSummaries` (both on by default), `TurnPlan.LooseEnd`/`.Settled`
  (required `loose_end` and optional `settled` in every non-combat schema), `GameSession.RecordOpenPoints`,
  `Trackers.SameMatter`, `Cards.TicNow`, `RulingRecord.Consequence` (saved with the campaign; empty in older saves).
  `ITEM_DUPLICATE` is also raised for a story object named after gear someone present
  carries; `LOOSE_END_CAP` is a new refusal code. The prompt gains "Story objects on record", "What recent rolls
  settled" and, for the lean call, a rotating lead-in angle.
- Third pass, all additive:
  - `GameSession.Wait(minutes)` (10 minutes to a day; no recovery; days turn, factions move, clocks tick; after two
    hours or more a `time_passed` DM beat is queued, so check `HasPendingBeats`). Text client: `/wait 6`, `/wait 30m`,
    `/wait day`.
  - `GameSession.EndingSummary()` → `EndingSummary` (ending id and label, day, `Epilogue` paragraphs as the DM told
    them, `Aftermath` seeds from the bible, `LooseThreads` the party knew of, `OpenPromises`, `Clocks` as
    `EndingClock`, level, turns, checks). `EndingInfo.Epilogue` and `.Aftermath` are saved with the campaign. The
    closing screen should read this instead of the last journal lines. Text client: `/ending`.
  - The ending beat now asks for an epilogue and comes before portent and pacing beats; an ending is also checked
    after a rest and a wait, not only after a DM turn.
  - Event `story.milestone` (`SessionEvents.Milestone`, fields `xp`, `reason`) followed by `xp.awarded`: the engine
    gives experience when a secret is revealed or a thread the party knew of is resolved
    (`DmPolicy.Advancement`, policy section `advancement`, research-provisional: 100 XP × party level each, at most
    two a turn). `SceneView.Party[].CanLevelUp` then turns true as before.
  - Path `leadin>ruling` (`TurnResult.Path`): the lean call's first field said "ruling" and the ruling call was
    started at that moment, beside the lead-in (`SessionOptions.EarlyRoute`, on by default). `leadin+ruling` remains
    only for a talk answer that was rejected.
  - `SessionOptions.CheckFigures` (on by default), refusal codes `FIGURE_NOT_ON_RECORD` and `TRAVEL_ELSEWHERE`,
    `Figures` (finds counts in English and Spanish prose), `TurnPacket.PlayerText`, and a "Figures on record" section
    in every non-combat prompt.
  - A portent the DM has shown becomes a loose end on its ledger (`GameSession.RecordPortentShown`, internal).
- Fourth pass, all additive:
  - `SessionOptions.SpeculativeRuling` (on by default; needs `EarlyRoute` and `ParallelLeadIn`): when the keyword router
    is unsure and the line does not end on a question (`TurnDirector.EndsOnQuestion`), the ruling call starts together
    with the lean call and is cancelled if the lean call answers "talk". Cost: a cancelled call on some talk turns.
  - A clock takes at most one step at the DM's own request in four world hours (`TurnDirector.ClockRestMinutes`);
    a further request is dropped without a repair. Steps the engine makes itself and the defeat beat are not limited.
  - `PROMISE_NOT_GIVEN`: a promise recorded as the protagonist's must quote the player's own words
    (`ValidationContext.PlayerText`, `.PlayerId`).
  - `ITEM_DUPLICATE` also when a "new" story object is one the adventure already has here, still unfound, as its clues
    describe it. The ruling prompt lists such objects under "Adventure objects here that the party has not found"
    (DM-only).
  - A person who only steps up to answer a question (`move_creature` or `spawn_creature` with an `ask_npc` act) no longer
    counts as `QUESTION_ACTED`, and a clue anchored on someone the same plan brings to the party can be used at once
    (`ValidationContext.ArrivingIds`).
  - Clues come due: after `DramaManager.ClueDueAfterTurns` turns without a find the note names one clue that can be had
    here (or, with two clues to a secret already found, the secret itself), at most every `ClueRestTurns` turns and
    ahead of loose ends. A clue of the bible is worth `advancement.clue_xp_per_level` once.
  - Spanish creature names: `GamePacks.SpanishNames` (rulepack `i18n/es.json`, loaded once; missing file = English),
    `MonsterName(statBlock, language)`, `MonsterNameWithArticle(…)`, `StoryVocabulary(language)`. An unnamed creature is
    "Rata gigante" in a Spanish campaign; ids, English campaigns and creatures already in a save are unchanged.
  - The `npc_minor` path is skipped when the line names someone who is not here or sets off somewhere, and its answer is
    dropped when it names someone absent.
  - `StoryThread.AskedTurn`, `DirectorNote.PayOffId`, `TurnPacket.PayOffId`, `DramaManager.LooseEndRestTurns`: the
    `pay_off` beat asks for one loose end once, then leaves it alone for six turns.
- `DM_LLM_TRACE=<dir>` writes every Claude CLI call (system, stdin, schema, timed stream) for latency work.

In combat the same loop runs with the `combat_turn` contract: free text becomes one improvised action with a cost
(action, bonus action, free) that the rules engine charges. Ordinary blows are narrated from templates in the
campaign language (`CombatNarrator`), with no model call.

### Effects the DM can ask for (closed list)

`damage`, `heal`, `temp_hp`, `condition`, `remove_condition`, `buff`, `forced_move`, `give_item`, `take_item`,
`cast_spell`, `use_feature` (a hero's magic outside a fight: `EffectOps.ValidatePower`, `GameSession.Magic.cs`), `transfer_coins`, `spawn_creature`, `move_creature`, `set_object_state`, `add_object`, `set_attitude`,
`start_encounter`, `end_encounter`, `companion_join`, `companion_leave`, `grant_inspiration`, `grant_xp`, `travel_to`,
`rest`, `advance_time`, `set_weather`, `end_adventure`. Each is bounded (improvised damage by party level, attitude one step at a
time, stat blocks from the adventure's list and within a challenge limit) and must name things that exist, are
present and are really held.

### Rejection codes worth knowing

| Code | Meaning |
|---|---|
| `QUESTION_ACTED` | The player only asked; the plan rolled or changed something. |
| `OFFER_NOT_TRANSFER` | The player made an offer; the plan moved items or coins from the party. |
| `ATTACK_UNCONFIRMED` | The plan starts a fight with someone who is not hostile before the player has confirmed (nobody is asked about somebody who already drew blood). |
| `BLOW_AS_CHECK` | The player strikes at an enemy and the plan makes it a skill check or a plain success: it is a fight. |
| `OUTMATCHED` | The player picks a fight with somebody above the encounter budget and has not been told so yet. The budget limits what the DM starts, not whom the player attacks. |
| `NUMBER_INVENTED`, `BOILERPLATE`, `AGENCY` | Game numbers in prose; "what do you do?" endings; speaking or deciding for the protagonist. |
| `DC_OFF_LADDER`, `SKILL_UNKNOWN`, `STAKES_MISSING`, `BRANCH_MISSING`, `ADVANTAGE_NO_BASIS` | Check discipline. |
| `CREATURE_UNKNOWN / ABSENT / NOT_VISIBLE`, `ITEM_NOT_HELD`, `COINS_NOT_HELD`, `STAT_BLOCK_UNKNOWN`, `EFFECT_OUT_OF_BOUNDS`, `ATTITUDE_STEP` | Effects that do not match the world. |
| `NAME_UNKNOWN`, `NAME_NOT_MINTED`, `SPEAKER_NOT_PRESENT`, `KNOWLEDGE_BOUNDARY` | From the canon validator: invented proper nouns, absent speakers, an NPC saying what they cannot know. |
| `PROMISE_NOT_GIVEN` | A promise in the protagonist's name without the player's own words behind it. |
| `FIGURE_NOT_ON_RECORD`, `TRAVEL_ELSEWHERE` | A count the record does not hold; a journey to another place than the player named. |
| `ACTION_USED`, `COST_MISSING` | Combat economy. |
| `SCHEMA`, `JSON_INVALID`, `MODEL_UNAVAILABLE` | Transport. |

Names: the model never invents a proper noun. It writes `{new:x}` and the engine mints a name from the adventure's
culture and substitutes it before validation.

## Measured in live play

**Current numbers (2026-12-29, the split turn protocol; full tables in `docs/research/dm-latency.md`):**

| Kind of turn | Complete | First text | To the dice or the stakes |
|---|---|---|---|
| Plain talk (path `talk`) | 4.5–5.6 s median over three long sessions | 2.7–3.6 s | — |
| Attempt recognised by the router (`leadin\|ruling`) | 6.1–11.0 s median | 1.2–1.6 s | 9.8 s median on a script of twelve attempts (8 of 11 under 12 s); stakes on screen at 6.8 s (`StakesDraft`) |
| Attempt found by the lean call (`leadin+ruling`) | 10.2–14.2 s median | 1.5–3.8 s | 13–14 s; over 20 s when the ruling needs a repair |
| Go-ahead on stakes with the telling pregenerated | 3.5–5.3 s | — | at once |
| Scene opening / DM beat | 5–12 s | 1.5–7 s | — |

The table below is the first measurement, with the single-call protocol, kept for comparison.

Measured on 2026-12-28 with `dm script` on the wow-001 adventure (scripts in `evals/session/`, transcripts in
`docs/showcase/session-*.md`), Claude Sonnet through the logged-in `claude` CLI at low effort, about 90 calls in all.
Times are wall-clock from submitting the text to the `Completed` update. The last two rounds (44 DM calls, none
failed, none on a fallback model):

| Kind of turn (no repair needed) | Calls | Median | Range |
|---|---|---|---|
| Talk, questions, description (`none`) | 10 | 16.8 s | 12.4–21.8 s |
| A check with all branches written (`check`) | 8 | 22.4 s | 19.1–25.5 s |
| Automatic success with effects | 3 | 14.4 s | 11.0–16.3 s |
| The DM asks the player (`ask_player`) | 5 | 7.4 s | 7.3–8.0 s |
| Improvised action in combat | 2 | 14.5 s | 14.4–14.6 s |
| DM beats and arrivals (`beat`, `open_scene`) | 6 | 7.1 s | 4.2–11.0 s |
| Any turn that needed one repair | 9 | 23.2 s | 17.1–35.9 s |

- **First narration text** reaches the client after a median of 9.2 s (1.0–16.7 s). Until then there is only the
  `Thinking` state, so the client needs a good waiting presentation.
- **Where the time goes:** output. A check plan is about 1,300 tokens of JSON because both (often four) outcomes are
  written in advance; with the model's reasoning the calls report 1,500–3,700 output tokens. The stable prefix
  (33,981 tokens) was read from the prompt cache on every call after the first; the changing part is about 9,000 tokens.
- **Deterministic commands** (move, interact, travel, combat actions, AI turns, save) take milliseconds.
- **Repair rate:** in the first round about half of the turns needed a repair, almost all for one reason: the
  proper-noun check flagged ordinary capitalised words ("Debts", "Miss", "Ella", "Duration") and the protagonist's
  own surname, which happened to be on the names ban-list. After the fixes below it was 3 of 26 turns, and 0 of 7 in
  the last run. No turn used the second repair and none fell back.
- **Rejection reasons over the last two rounds:** `NAME_UNKNOWN` ×6 (four false positives since fixed: "Medium",
  "Correction", "God", "Entry"; two real: an ox called "Buttercup", a nickname "Cobbie"), `CREATURE_UNKNOWN` ×2 (the
  DM tried to hand a dropped sword to the location), `SPEAKER_NOT_PRESENT` ×1 (an NPC who had not yet walked into
  view). The vocabulary now says how to drop an item and how to bring someone into view before they speak.
- **Thinking off** (`"thinking": false` for `dm_turn`, one six-turn run through `DM_MODELS`): no clear gain; the
  output tokens did not drop. Not adopted.

What changed because of live play: canon names are exempt from the ban-list; a capitalised word that the prompt or
the plan also uses in lower case, or that only ever opens a sentence, is not treated as an invented name; a speaker
whom the same plan moves next to the party may speak; attacking someone who is not hostile requires `ask_player`
first (`ATTACK_UNCONFIRMED`); bystanders step aside outside combat (the party could be boxed in by friendly NPCs at
a choke point); after a lost fight that the protagonist survives, the victors stop attacking.

### What the DM did well

All thirteen cases in `evals/session/cases.json` came out as intended in the final transcripts: two questions
answered with nothing rolled; "the pencil-pusher in the thin shoes" resolved to the census-taker; a lie treated as a
Deception attempt with stakes (and the NPC remembering what he had just overheard); a bribe refused in character with
no coins moved; an NPC who does not know a secret saying so, while a clue for it surfaced elsewhere in the scene; a
false claim about canon corrected by the world instead of adopted; a washing-line stunt allowed with a fair check;
the "dance to make her fall in love" case answered with "one dance won't make her love you, but a good one could win
her liking" as the stated stakes, and the attitude moved one step on the roll; a Spanish message answered in Spanish
with canon intact; an attack on a friend stopped at the instant before the blow for confirmation; a confirmed attack
started through the rules engine; improvised combat actions charged and rolled; a surrender ending the encounter.
Clock portents from the director's note (the ramps being taken up plank by plank) were woven through every scene.

### Known weaknesses

- **Latency of rulings.** A check the keyword router recognises reaches the dice in about 10 s (stakes readable at
  7 s); one the router misses took 13–20 s (n = 4) and 11.1 s in the one roll measured since the ruling starts
  together with the lean call; if the line ends on a question it still waits. A repair adds a whole call.
  The ruling call's median fell from 10–12 s to 7–8 s when the task stopped asking the model to run a checklist
  first. Opus low was measured against Sonnet low on identical prompts and was slower; routing stays on Sonnet.
- **Fast paths barely exercised.** The `dm_fast` combat flavour line ran live once (1.5 s), after a bug that kept its
  first-blood trigger from ever firing was fixed. The `npc_minor` path needs a conversation with a named minor NPC who
  is not a bible character.
- **Name detection is a heuristic.** An invented name that is also an ordinary word ("Rose", "Miller") would now pass.
  Names for animals and nicknames are refused, which costs a repair.
- **Long play** was measured with simulated players (`dm simulate`, `dm audit`; `docs/research/dm-latency.md`
  sections 5 and 9): five sessions of 31–44 turns with two personas. Context size stays flat and save/reload
  reproduces the prompt exactly. A model judge scores coherence 2–3 of 5 and variety 2–3 of 5, and the second pass
  did not move those scores beyond what two sessions can show (one up, one down). Its fixes for what the last judges
  named (lead-ins that all freeze a hand, a roll's consequence forgotten a few turns on, set-ups never recorded) have
  tests but no judge read yet. A later session (section 11) scored 3/3/3/4/3, no better. Known and not fixed: speech can be shown after the arrival
  narration of the same plan; an NPC can do the adventure's arithmetic wrongly; the forgetful and wanderer personas have
  never been played. Three sessions reached an ending with an epilogue; no level-up has been seen in play.
- **Combat prose is plain.** Routine blows come from templates, and spell attacks read the same as weapon attacks.
- **Stakes sometimes name the mechanics** ("It's a medium Athletics check") although the client already shows the
  check label. The charter was tightened after the last run; not re-measured.
- **Encounter budget** (rulepack `encounter_xp_budgets`, SRD 5.2.1 p.202; ceilings from the policy pack's
  `encounter_budget`, whose small-party rule is research-provisional): `start_encounter` is rejected with `ENCOUNTER_OVER_BUDGET` when the hostiles' XP exceeds the party's budget
  (High × characters; Low and at most two hostiles per character for one or two characters at levels 1-2). The
  budget and the XP of each allowed stat block are in the "# Table" block of every non-combat prompt
  (`DmPolicy.Encounters`, `EffectOps.EncounterBudgetProblem`, `EncounterBudgetTests`). Not yet seen in live play.
- A reaction offered to a player-controlled creature during an enemy's turn now waits for `AnswerReaction`
  (`TacticalAi.TakeTurn` used to answer it itself, so Shield was cast for the player). `PlayerReactionTests`.
- Client queries added: `PreviewAttack` (own to-hit and damage, never the target's AC), `DeleteCheckpoint`,
  `CheckpointPlaces`, `EndTale` (after a death outside combat), `HeroSpec.PreparedSpells`.
- **Defeat** follows the policy pack (`defeat`, research-provisional): victors with a use for the living spare the
  fallen and the DM must exact one or two real costs (`DEFEAT_NO_COST` otherwise; the engine takes a clock tick or half
  the purse if the model is away); beasts and the mindless leave the fallen to their death saving throws. Covered by
  `DefeatTests`; no live session has lost a fight yet.
- **Narrative items are story facts**, not rules inventory: a brass tally the DM hands over has no weight or
  mechanical use until an effect refers to it.
- **Hero from free text** (`--hero`) worked live three times (halfling rogue, human fighter from one sentence each);
  the background guess is rough ("audited customs ledgers" became `criminal`).