# Dm.Core.Story — story systems

Everything here is pure, deterministic, serialisable C#. There are no model calls and no I/O except loading the data
packs. The Director (in `Dm.Core/Llm` and the host) calls a model, hands the answer to this code, and commits what
this code accepts.

The rule the whole folder enforces: **the model proposes, the engine validates and commits.** A model never writes a
fact, a name, a clock, an attitude or a promise directly.

## What lives where

| Folder | What it does | Entry points |
|---|---|---|
| `Oracle/` | Random tables and the per-campaign hand | `OracleTables.LoadFromDirectory`, `OracleTables.Draw`, `OracleHand`, `OracleHistory` |
| `Names/` | Culture name generators, used-name registry, ban-list | `NamePack.LoadFromDirectory`, `NameGenerator.Mint`, `NameRegistry`, `BanList` |
| `Bible/` | Adventure bible types, schema, naming, validation, ending predicates | `BibleSchema.Json`, `BibleNaming.Apply`, `BibleValidator.Validate`, `EndingPredicate` |
| `Memory/` | Facts, entity register, trackers, relationships, cards, proposals, canon validator and writer | `FactStore`, `EntityRegister`, `Trackers`, `Relationships`, `CardRenderer`, `CanonValidator.Validate`, `CanonWriter.Apply`, `CanonWriter.SetState` |
| `Context/` | What goes into each prompt, with a manifest | `ContextAssembler.Assemble`, `NpcView.For`, `BibleBrief.Render`, `Transcript`, `SummaryStore` |
| `Drama/` | Tension phases, chaos, clocks and faction turns, interruptions, companions | `DramaManager`, `DirectorNote` |
| `Export/` | Read-only campaign folder and integrity pass | `CampaignExporter.Export`, `IntegrityCheck.Run` |
| `Text/` | Folding, tokens, proper-noun detection | `TextNorm`, `ProperNouns` |
| root | The save root and its creation | `StoryState`, `StoryBootstrap.Create` |

Data packs (repo root): `worldpack/oracle/*.json` (tables, cultures, `fact-predicates.json`) and
`worldpack/names/*.json` (one file per culture plus `banlist.json`).

`StoryState` is the single root. `state.Serialize()` / `StoryState.Deserialize(json)` round-trip it byte for byte
with `Dm.Core.Common.Json`. It carries its own predicate catalog, hand and bible, so an old save never depends on
newer data files. Store it in the campaign snapshot next to the rules state.

## Ids

Typed prefixes: `npc: pc: loc: item: fac: thr: prm: sec: clk: clue: end: tru: f: sum: utt: scn: ev:`. Special values:
`party`, `*` (everyone), `world`, `ev:genesis`. Event ids (`ev:…`) are yours: pass the id of the engine event that
commits the change. Every write in this folder requires one.

## Campaign creation — exact sequence

```csharp
// 0. Load packs once per process.
var tables     = OracleTables.LoadFromDirectory("worldpack/oracle", OracleTables.ReadCatalogLocationKinds("worldpack/catalog.json"));
var names      = NamePack.LoadFromDirectory("worldpack/names");          // names.BanList is the ban-list
var predicates = PredicateCatalog.Load("worldpack/oracle/fact-predicates.json");
var generator  = new NameGenerator(names);

// 1. Draw the hand. `history` is the profile-level record of earlier campaigns (persist it yourself).
var hand = tables.Draw(Rng.FromSeed(campaignSeed, RngStreams.Oracle), history);

// 2. Ask the model for a bible. Prompt = hand.RenderForPrompt() + BibleSchema.Json (response schema)
//    + the sample bible as the few-shot example. The model writes NO names: it uses {npc:x}, {npc:x.short},
//    {loc:x}, {fac:x}, {fac:x.short} tokens and leaves every `name` empty.
AdventureBible draft = Json.Deserialize<AdventureBible>(modelJson);

// 3. Validate the draft. On failure send report.RenderRepairInstructions() back and retry (2–3 times).
var options = new BibleValidationOptions { Stage = BibleStage.Draft, Hand = hand, BanList = names.BanList,
                                           Catalog = worldCatalog, StatBlockCr = crByStatBlockId };
var report = BibleValidator.Validate(draft, knownStatBlockIds, knownLocationKinds, options);
if (!report.Ok) { /* repair loop */ }

// 4. Mint names in code and substitute the tokens. Returns a NEW bible; the draft is untouched.
var registry = new NameRegistry();                                        // or the profile's, to avoid repeats across campaigns
var naming   = BibleNaming.Apply(draft, generator, Rng.FromSeed(campaignSeed, "names"), registry);
// naming.UnresolvedTokens must be empty.

// 5. Validate again at the Named stage (checks filled names, leftover tokens, ban-list on final text).
options.Stage = BibleStage.Named;
report = BibleValidator.Validate(naming.Bible, knownStatBlockIds, knownLocationKinds, options);
// report.Coverage says which hand elements were used and how.

// 6. Create the state. Bible locations carry `Spec` (a LocationSpec with id, name, exits and occupants filled in)
//    for the world generator.
var state = StoryBootstrap.Create(hand, naming.Bible, predicates, registry, party, tables.Cultures.Select(c => c.Name));
history.Record(hand);                                                     // persist the oracle history

// 7. Open the first scene.
state.BeginScene(naming.Bible.StartLocationId, naming.Bible.Opening.PresentNpcIds.Concat(party.Select(p => p.Id)),
                 worldMinutes, eventSeq, eventId);
var check = drama.StartScene(state, Rng.FromSeed(campaignSeed, RngStreams.Oracle));   // may queue a random event
```

`knownStatBlockIds` come from the rulepack (`rulepack/srd-5.2.1/monsters.json`); `knownLocationKinds` from
`WorldCatalog.LocationKinds.Keys`. Passing `Catalog` adds theme, zone and feature checks. Passing `StatBlockCr`
enables the level check (`STATBLOCK_OVER_LEVEL`, headroom `CrHeadroom`, default 2 above `content_bounds.level_max`).

## Each turn — exact sequence

`drama` is one `new DramaManager(config, tables)` for the process; it holds no state (state is `state.Drama`).

```csharp
// 1. Record what the player typed.
state.Transcript.Add("player", pcId, pcName, text, eventSeq, state.Scene.SceneId, state.Scene.WorldMinutes);

// 2. Interpret (small model). The packet contains only what the party knows.
var interp = ContextAssembler.Assemble(state, new ContextRequest { Task = ContextTask.InterpretInput, PlayerUtterance = text });

// 3. Resolve the action in the rules engine (not here). Then tell the drama manager what happened.
foreach (var signal in signals) drama.Observe(state, signal);             // returns clock ticks it caused, already applied
// Witnessed act with value tags? A companion may speak:
var interjection = drama.OnAct(state, new ActRecord { EventId, ActorId, Tags, Summary, Witnesses });
// Engine state changes become facts here (never via the model):
CanonWriter.SetState(state, "npc:x", Predicates.Status, null, "dead", eventId);
CanonWriter.SetState(state, "item:y", Predicates.HeldBy, "pc:juno", null, eventId);

// 4. Build the prompt for narration.
var note   = drama.BuildNote(state, interjection);
var packet = ContextAssembler.Assemble(state, new ContextRequest {
    Task = ContextTask.NarrateOutcome, PlayerUtterance = text, DirectorNote = note, ExtraSeedIds = targetIds });
string storyPrompt = packet.Render();            // append the rules result and the scene's spatial card yourself
// Log packet.Manifest with the turn: layers, ids, tokens, alias hits, misses, what was trimmed.

// 5. Call the model; parse a DmResponse { narration, lines[], cited_ids[], proposals[] }.

// 6. Validate. On rejection send validation.RenderRepairInstructions() back, at most twice.
var ctx = new ValidationContext { State = state, EventId = eventId, SuppliedIds = packet.Manifest.AllIds(), BanList = names.BanList };
var validation = CanonValidator.Validate(response, ctx);
// validation.UnknownNames: mint a name with NameGenerator and retry, or drop the sentence.

// 7. Commit what was accepted. Rejected proposals are skipped; accepted ones in the same response still apply.
var applied = CanonWriter.Apply(response, validation, ctx);   // applied.NewIds maps "new:x" placeholders to real ids
// If validation.NarrationRejected is still true after the retries, do not show the narration.

// 8. Record the output and close the turn.
state.Transcript.Add("dm", null, "DM", response.Narration, eventSeq, state.Scene.SceneId, state.Scene.WorldMinutes);
foreach (var line in response.Lines) state.Transcript.Add("npc", line.SpeakerId, state.Register.NameOf(line.SpeakerId), line.Text, …);
foreach (var p in note.PendingPortents) if (narrationShowedIt) drama.MarkPortentDelivered(state, p.ClockId, p.Segment);
drama.EndTurn(state);                            // phase machine; returns true when the phase changed
```

### An NPC's own line (`npc_reply`, may run on a local model)

```csharp
var packet = ContextAssembler.Assemble(state, new ContextRequest { Task = ContextTask.NpcReply, SpeakerNpcId = npcId, PlayerUtterance = text });
// or the standalone view: NpcView.For(state, npcId).Text
var ctx = new ValidationContext { State = state, EventId = eventId, SuppliedIds = packet.Manifest.AllIds(),
                                  SpeakerNpcId = npcId, AllowDmOnlyFacts = false, BanList = names.BanList };
```

The packet holds the speaker's own card, the facts they know and the public scene — nothing else. There is no
campaign brief, no secrets index and no clue list in it. A secret the speaker does not know is not in the prompt.
`NpcView.DoesNotKnow` lists nearby secrets for the validator's deny list; never put it in a prompt.

### Scene change

```csharp
var close = drama.EndScene(state, partyInControl, eventId);   // chaos ±1, stale threads, neglect ticks
state.Summaries.Put(SummaryLevel.Scene, fromSeq, toSeq, modelSummary, state.Scene.SceneId, entityIds: …);
state.BeginScene(locationId, presentIds, worldMinutes, eventSeq, eventId);
var check = drama.StartScene(state, rng);                     // "expected" | "altered" | "interrupt" (+ seed)
```

### Day boundary

```csharp
var results = drama.FactionTurn(state, rng, day, eventId);    // once per day; typed results, clocks already ticked
// The DM later writes one sentence of rumour per result (ContextTask.AdvanceWorld).
```

### Other triggers the host raises

- `drama.OnTrigger(state, ClockTriggers.PartyExposesFaction, "fac:x", eventId, why)` — any trigger in
  `ClockTriggers`; ticks or pushes back every clock that lists it.
- `drama.MayInterrupt(state, trigger)` / `ChooseInterrupt` / `RecordInterrupt` — whether the DM may speak first.
  Portents and due promises always pass; other hard interruptions are limited to one per scene.
- `drama.OnTopic(state, InterjectionTriggers.Expertise, topicText, presentCompanionIds)` — companion remarks on
  fears, expertise, bonds; combat barks; idle nudges.
- `state.Relationships.Companion(id).Tell(act, believedSummary, believedTags, toldBy)` and `.LearnTruth(eventId,
  actualTags)` — a companion who was not there judges what they were told, until they learn otherwise.
- `state.SatisfiedEndings()` — bible endings whose predicate now holds (also in `DirectorNote.EndingsSatisfied`).
- `state.Register.AddAlias(id, phrase, AliasKinds.PlayerPhrase, utteranceId)` — capture a player's own phrase for
  an entity ("that liar") once the interpreter has resolved it.

## Proposals the model may make

`DmResponse.Proposals` is a list of flat objects; `kind` selects which fields matter. Anything else is rejected
with `PROPOSAL_KIND_UNKNOWN`.

| kind | required fields | notes |
|---|---|---|
| `introduce_entity` | `name`, `entity_kind`, `one_line` | optional `entity_id` as `new:x` placeholder for use in the same response, `short_name`, `role`, `culture`, `voice`. A proper name must have been minted by the engine (`NAME_NOT_MINTED`); plain descriptors ("the ferryman") pass. |
| `establish_fact` | `subject`, `predicate`, `object` or `value` | `quote` (verbatim from this response) required when party-visible; `fact_kind` belief/rumor/claim/intent needs `holder`; `visibility: dm_only` needs `basis` (fact ids); `supersedes` to replace a functional value. |
| `reveal_secret` | `secret_id`, `quote` | the only way secret text may appear in narration |
| `plant_clue` | `clue_id`, `quote` | anchored clues only at their anchors; each clue once |
| `make_promise` | `by`, `to`, `terms`, `due_world_minutes` or `due_condition` | |
| `resolve_promise` | `promise_id`, `outcome` (kept/broken/released), `reason` | |
| `open_thread` | `title` | `thread_type`, `stakes`, `objectives`, `linked` |
| `advance_thread` | `thread_id`, `reason` | `objective_done` |
| `close_thread` | `thread_id`, `resolved`, `reason` | |
| `request_clock_tick` | `clock_id`, `delta` (±1), `why` | |
| `adjust_attitude` | `npc_id`, `delta` (±1), `why` | one step, once per scene per NPC |
| `adjust_relationship` | `npc_id`, `axis`, `delta` (±2), `why` | at most ±3 per axis per scene |
| `npc_learns` | `npc_id`, `fact_id`, `why` | adds a knower; nothing else spreads knowledge |
| `add_alias` | `entity_id`, `alias` | |
| `set_flag` | `flag`, `why` | flags feed ending predicates |

## What the canon validator rejects

Each rejection has `Code`, `Proposal` index (null for narration), `Message`, `Hint`, `Ids`. Main codes:

- Citations: `CITATION_UNKNOWN`, `CITATION_NOT_SUPPLIED` (real id, but not in this prompt).
- Names: `NAME_UNKNOWN` (capitalised name not in the register; nearest real name is given), warning `NAME_SUSPECT`,
  `NAME_NOT_MINTED`, `BANNED_TOKEN`.
- Speakers: `SPEAKER_UNKNOWN`, `DEAD_SPEAKER`, `SPEAKER_NOT_PRESENT`, `SPEAKER_NOT_ALLOWED`; warning `DEAD_ACTING`.
- Facts: `PREDICATE_UNKNOWN`, `FACT_INCOMPLETE`, `FACT_OBJECT_TYPE`, `FACT_HOLDER_REQUIRED`,
  `FACT_TRUTH_WITH_HOLDER`, `QUOTE_MISSING`, `QUOTE_NOT_VERBATIM`, `FACT_NO_BASIS`, `DM_ONLY_NOT_ALLOWED`,
  `FUNCTIONAL_CONFLICT` (both sides named in `Ids`).
- Secrets: `SECRET_LEAK` (narration restates an unrevealed secret without `reveal_secret`),
  `KNOWLEDGE_BOUNDARY` (an NPC speaks from a secret they do not know), `SECRET_UNKNOWN`, `SECRET_ALREADY_REVEALED`.
- Clues: `CLUE_UNKNOWN`, `CLUE_ALREADY_USED`, `CLUE_NOT_HERE`.
- Promises: `PROMISE_INCOMPLETE`, `PROMISE_NO_DUE`, `PROMISE_DUE_PAST`, `PROMISE_UNKNOWN`, `PROMISE_NOT_OPEN`,
  `PROMISE_OUTCOME`, `PROMISE_NO_REASON`.
- Threads: `THREAD_INCOMPLETE`, `THREAD_DUPLICATE`, `THREAD_TYPE`, `THREAD_UNKNOWN`, `THREAD_NOT_OPEN`,
  `THREAD_CLOSE_NO_REASON`, `THREAD_CLOSE_NO_OUTCOME`, `THREAD_NO_NOTE`.
- Bounded changes: `CLOCK_TICK_OUT_OF_BOUNDS`, `CLOCK_NO_REASON`, `ATTITUDE_DELTA_OUT_OF_RANGE`,
  `ATTITUDE_FARM_LIMIT`, `ATTITUDE_AT_LIMIT`, `REL_DELTA_OUT_OF_RANGE`, `REL_FARM_LIMIT`, `REL_NO_REASON`,
  `REL_INCOMPLETE`.

Bible validation codes are listed in `Bible/BibleValidator.cs`; every one has a failing mutation in
`BibleValidatorTests.Mutations`.

## Facts in one paragraph

A fact is `(subject, predicate, object | value)` with a kind (`truth`, `belief`, `rumor`, `claim`, `intent`), a
visibility (`dm_only`, `party`, `known_by`), knowers, a committing event, and world-time validity. Predicates are a
closed list (`fact-predicates.json`). A *functional* predicate (`located_at`, `status`, `held_by`) has one live
value per subject; a new value must supersede the old one, which is end-dated and kept. A belief is stored per
holder and never changes the truth: "the bailiff believes the king is dead" does not kill the king. Knowledge
spreads only by `AddKnower` (via `npc_learns` or by being present when a party-visible fact is established).

## Context layers and the manifest

`ContextAssembler.Assemble` returns sections in loading order and a `ContextManifest`:

- `L1` campaign brief (premise, party, factions, clocks, open threads, canon truths, DM-only secrets index).
- `L3` entity cards: everyone present (brief, never trimmed) → entities the player mentioned (full) → one hop
  along link predicates (brief) → due promises and pending portents (never trimmed) → threads and secrets tied to
  this place. Kept promises, closed threads and superseded facts are not loaded.
- `L4` history: recap, previous scene summaries, this scene's summary, recent exchanges verbatim.
- `L2S` the story half of the scene card (time, present, facts established here, what is due, clues available).
- `H` the director note.

Budgets are in `ContextBudgets` (tokens estimated as characters / 4). When cards exceed the budget, full cards are
degraded to brief and then the lowest-priority cards are dropped; `manifest.Trimmed` records each one. A reference
that matches nothing produces `manifest.Misses` and a line in the prompt telling the model not to invent a history.
A first name shared by two entities resolves to the one present and alive, and the prompt says it was ambiguous.

## Export

`CampaignExporter.Export(state, options)` returns path/text pairs for
`campaign-<slug>/<branch>/{AGENTS.md, CONTEXT.md, 01_bible/, 02_scene/, 03_entities/, 04_history/, facts.jsonl, check.md}`.
The host writes them under `var/exports/`. `check.md` starts with `pass` or `fail: …`; `IntegrityCheck.Run(state)`
returns the same problems as a list. The export contains DM secrets and the player's text and is never read back.

## Tests

`engine/tests/Dm.Core.Tests/Story/**`. The sample adventure (`Fixtures/sample-bible.json`, with
`Fixtures/sample-hand.json`) is the draft a model would write: name tokens, no names. `Sample.cs` names it and
builds a `StoryState` the same way the sequence above does.
