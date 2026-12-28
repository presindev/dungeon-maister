# Asynchronous DM proposals and declarative effects — design 01

Author: Claude (parallel agent), 2026-09-14. Task P2 from [handoff-to-parallel-agent-01.md](../review/handoff-to-parallel-agent-01.md); motivated by section 2 and F8 of [deep-review-01.md](../review/deep-review-01.md).
Status: **design proposal, nothing implemented.** Every statement is tagged **[present]** (describes code on disk today), **[proposed]** (this design) or **[decision]** (needs owner or Codex input; collected in §7). Accepting receipt of this document approves no implementation.

## 1. Goals and non-goals

**Goals [proposed]**

- A model call can take seconds or fail; the engine must survive that without holding a transaction open, duplicating effects on retry, or applying a late answer to a state that has moved on.
- The model proposes; only engine code validates, rolls and commits (AGENTS.md "Engineering invariants", PLAN §5–§7).
- Everything the model saw and returned is persisted with the campaign, so replay and audit work without re-calling a model (PLAN §6 "Replays use recorded events, including approved DM outputs").
- The eight hand-coded effects in `Act()` become the first entries of a typed vocabulary the model can address without gaining the ability to invent handlers.

**Non-goals**

- No provider, model or price is selected; no paid call is enabled (gate C0 in `docs/expert-review/gates.json` stays closed). `IDMAdapter.Paid` remains the guard.
- No SRD rule is approved. The v0 effect vocabulary is `experimental-situation-v1` mechanics, not D&D. Ability/skill/DC fields below are placeholders whose semantics wait for the interview (K0–K3).
- No change to the existing thirteen command types or to how legacy archives validate.
- Store growth (P3), Unity UI parity and the offline classifier's phrasing bugs (F1, deprioritised) are out of scope; interactions are noted, not solved.

## 2. Job model

### 2.1 What exists

**[present]** `CampaignStore.Command` runs `GameEngine.Resolve(state, command, dm)` inside one `IAtomicStorage.Transaction`. For `utterance`, `Resolver.Run` calls `dm.Interpret(s, text, addressee)` synchronously with `s` being the working clone that is about to be committed (`Engine.Commands.cs`, case `"utterance"`). The adapter returns an `Interpretation {kind, text, action, target, proposal}`; `kind=="ruling"` becomes `interruption.pending` of type `ruling`, `kind=="action"` calls `Act()` immediately, other kinds emit `DMSpoke`/`NPCSpoke`. Dedup is by `r/{campaign}/{branch}/{commandId}` and `JToken.DeepEquals` on the request. TS mirrors this (`engine.ts`, `store.ts`).

Consequences: the adapter can mutate authoritative state (F8); a slow adapter blocks the transaction and, in Unity, the whole main-thread queue (`GameSession.Mutate` is synchronous); a crash mid-call loses the utterance's interpretation with no record that a model was ever asked.

### 2.2 DMJob record

**[proposed]** New storage prefix, consistent with `h/`, `r/`, `c/`:

```
j/{campaignId}/{branchId}/{jobId}
```

Value (canonical `SaveJson`, hashed like other records):

```json
{
  "jobId": "uuid (client-generated, stable across retries, like commandId)",
  "campaignId": "…", "branchId": "…",
  "kind": "interpretUtterance | proposeRuling | narrate | endAdventure",
  "createdAtRevision": 41,
  "createdByCommand": "commandId of the createJob command",
  "input": { "viewHash": "sha256 of DMView (§3)", "viewVersion": "dmview-1",
             "utterance": "bounded ≤2000", "addressee": "dm|ferryman|guardian|companion",
             "pendingId": "interruption.pending.id or null" },
  "status": "pending | running | completed | applied | rejected | cancelled | stale",
  "attempt": 0,
  "result": null,
  "provenance": null,
  "appliedByCommand": null,
  "statusRevision": 41
}
```

- `result` is the typed `DMResult` (§4.4) once an adapter answers; `provenance = {adapterId, modelId, providerRequestId, latencyMs, tokens?}`. **Never** the prompt, the raw completion, keys or headers (AGENTS.md "Do not store API keys, tokens, private prompts").
- `kind` semantics: `interpretUtterance` (what the player just typed, the only kind needed for the first adapter), `proposeRuling` (engine asks for a discretionary check on an already-typed intent), `narrate` (template-free prose for an already committed event set; may never carry effects), `endAdventure` (PLAN §13 `EndAdventureProposal`; validators verify referenced event IDs before `AdventureEnded`).
- Jobs are **not** part of `State`. They live beside the head, so `hash(state)` and every existing archive hash are unaffected. The head record does gain one optional field (§2.6).

### 2.3 Transaction boundaries and commands

**[proposed]** Three new command types; `ValidateCommand` gains them and their field bounds.

| Command | Inside the transaction | Outside |
| --- | --- | --- |
| `createJob {jobId, kind, text?, addressee?}` | Validate scope/revision as today. Emit `PlayerUtterance` (so the words are on the record before any model sees them). Clear `ui.draft`. Compute `DMView(s)` and its hash; write `j/…/{jobId}` with `status=pending`. Record `openJob=jobId` on the head (§2.6). `s.revision++`. Snapshot as today. | Nothing. |
| — adapter call — | — | The host (service worker, Unity coroutine) reads the job, rebuilds `DMView` from the head **and verifies the hash matches `input.viewHash`**, calls `IDMAdapter.InterpretAsync(view, job)`, and on return enqueues `applyProposal`. Marking `running` is a host-local flag, not a commit (see §2.5). |
| `applyProposal {jobId, result, provenance}` | Load job; require `status ∈ {pending}`; require `createdAtRevision == s.revision` (**staleness rule, §2.4**); validate `result` against the vocabulary (§4); execute exactly as today's post-`Interpret` branch (`accept`→`AcceptRuling`, `ruling`→pending ruling, `effect`→handler, else emit speech). Write job `status=applied` (or `rejected` with the `GameError` message), `result`, `provenance`, `appliedByCommand`. Clear `openJob`. `s.revision++`. | — |
| `cancelJob {jobId}` | Require `status ∈ {pending}`; set `cancelled`; clear `openJob`; emit `DMSpoke` "Nothing was decided." `s.revision++`. | Host aborts the in-flight call if it can. |

Rules that fall out of this:

- **Idempotency by jobId [proposed]:** `createJob` with an existing `jobId` and equal request → return the recorded result (same as `Command` dedup today). `applyProposal` twice with the same `jobId` and equal `result` → recorded result; same `jobId`, different `result` → `GameError("Proposal ID reused for different input.", 409)`. Exactly mirrors `"Command ID reused for different input."`.
- **The adapter never touches `State` [proposed].** `IDMAdapter` changes to `DMResult Interpret(DMView view, DMJob job)`; the offline adapter is wrapped so its regex rules read a view, not a state (its `reply()` needs `facts.rescued`, `guardianDefeated`, `channelOpen` — all in the view).
- **Rolls happen only in `applyProposal` [proposed]**, inside the transaction, via `Roll()`. A `DMResult` has no field for a roll result; a schema with one is rejected at validation.

### 2.4 Staleness

**[proposed]** `applyProposal` requires `job.createdAtRevision == head.revision`. Anything the player did in between (another command, a draft flush, a stop) advances the revision and makes the proposal `stale`.

Reasoning: the model answered a question about revision *n*; the vocabulary validators (§4.3) re-check legality against the current state anyway, but *intent* can also have changed ("I attack" typed, then the player walked away). Re-validating silently would let a stale "attack" fire after the player retreated. Re-planning automatically would spend a second model call without the player asking.

Consequence to manage: **draft autosave (`ui` commands) would stale every job** (F3). Two options, **[decision D3]**:

- (a) `ui` commands do not advance `revision` while `openJob != null` (they still commit; the head hash changes, revision does not). Breaks the "every command increments revision" invariant the parity fixtures assume, but only for the new path.
- (b) Move drafts out of the revision stream entirely (P3 direction; recommended). Until then, the client suppresses draft flushes while a job is open — a UI rule, not an engine guarantee.

Stale handling: the job is marked `stale`, the head's `openJob` is cleared, and the client shows "The DM's answer arrived after you moved on; ask again." No effect is applied, no roll happens.

### 2.5 Crash, reload, retries

**[proposed]**

- `running` is never persisted as a job status by the engine; only the host's memory knows a call is in flight. On reopen, every `j/…` with `status=pending` whose `createdAtRevision == head.revision` is offered to the host as resumable; the host increments `attempt` in memory and calls again with the **same** `jobId`. Any pending job whose revision no longer matches is marked `stale` lazily by the next `applyProposal`/`cancelJob` or by a `reconcileJobs` maintenance call the store runs on `Read`.
- Adapter failure/timeout: no commit at all. The host may retry up to the bounded repair count (PLAN §7: at most two repairs) with the same `jobId`; each provider attempt is logged by the host, not the store. After the bound, the host enqueues `cancelJob` with `reason=adapterFailed`, and the UI offers "Try again" (a fresh `createJob` with the same text) or a supported visual action. Inventory, journal and saves stay usable because nothing is locked (PLAN §7 "Provider outages pause DM-dependent progression while preserving inventory, journal, and save access").
- A malformed `result` (schema or validator failure) is committed as `rejected` with the error text, so the audit trail shows what the model proposed and why the engine refused it; the player sees the refusal message. Repairs re-run the adapter with the validator message appended to the job input (`input.repairHint`), same `jobId`, new `attempt`.

### 2.6 Head record, checkpoints, restore, forks

**[proposed]** The head value `{state, hash}` gains `openJob: jobId | null` (outside `state`, so state hashes are unchanged). Checkpoints copy `openJob` as well.

`Restore` today [present] compares `CheckpointIdentity` (branch→"checkpoint", revision→0, pending proposal branch rebound) to reuse an intact head, else forks with a new `branchId` and rebinds `interruption.pending.proposal.branchId`. Jobs follow the same shape:

- Reuse: the intact head already carries its own `openJob`; nothing to do.
- Fork: a `pending` job on the source branch is **copied** to `j/{campaign}/{newBranch}/{jobId}` with `branchId` rebound and `status=pending`; the source branch keeps its copy. Both branches may then receive an `applyProposal`; because the record key includes the branch, the two applies are independent and each is dedup-safe. `applied/rejected/cancelled/stale` jobs are **not** copied (history, not future).
- Deleting a party (`DeleteParty`) deletes `j/{campaign}/` like the other prefixes.
- Export/import: `payload.jobs = [...]` (all statuses for the branch) becomes part of the archive payload and therefore of `checksum`. Legacy archives without `jobs` import as an empty list (§5).

### 2.7 Worked traces

Notation: `rev` = head revision before the command; each committed command snapshots as today.

**A. Success (a diversion ruling).** rev 40, no pending interruption.

1. Player types "I scream to draw the keeper". Client sends `createJob{jobId J1, kind interpretUtterance, text, addressee dm}` with `expectedRevision 40`. Engine emits `PlayerUtterance`, writes `j/…/J1 {pending, createdAtRevision 41…}` — note: the job records the revision **after** this commit, i.e. 41, because that is what `applyProposal` must match. Head rev 41, `openJob=J1`.
2. Host reads J1, rebuilds `DMView(head)`, checks hash, calls adapter (2.3 s). Adapter returns `DMResult{kind: ruling, effect: divert, target: guardian, basis, stakes, requiresCheck{dc 10}}`.
3. Host sends `applyProposal{jobId J1, result, provenance}` with `expectedRevision 41`. Engine: `createdAtRevision 41 == 41` ✓; validator for `divert` runs (`ValidateRuling` today: keeper not friendly/defeated, not in combat) ✓; `interruption.pending = {ruling-J1, type ruling, proposal}`; emits `RulingProposed`; job `applied`. Head rev 42, `openJob=null`.
4. Player types "yes" → today's path: `utterance` → offline accept rule → `AcceptRuling` → `Roll(20)` inside the transaction → `RulingResolved`. Rev 43. (With the LLM adapter, "yes" would itself be a `createJob`; **[decision D5]** whether accept/cancel stay local pattern matches to avoid a model round-trip for a confirmation.)

**B. Adapter failure/timeout.** rev 40.

1. `createJob J2` → rev 41, `openJob=J2`, `PlayerUtterance` on the log.
2. Host calls adapter; timeout at 20 s; attempt 1→2, same `jobId`, same view hash; second call returns HTTP 500. Bound reached.
3. Host sends `cancelJob{J2, reason adapterFailed}` `expectedRevision 41` → job `cancelled`, `DMSpoke` "The DM could not answer just now. Nothing was spent.", rev 42, `openJob=null`.
4. Player clicks the crate instead: `navigate` at rev 42 works normally. Later "Try again" creates `J3` with the same text.

If the process dies between 1 and 3: on reopen, `J2` is `pending` with `createdAtRevision 41 == head 41` → resumable; the host retries. If it dies after the player moved on, `J2` is stale (§2.4) and is marked so on the next reconcile.

**C. Player acts before the proposal returns.** rev 40.

1. `createJob J4` ("I attack the keeper") → rev 41, `openJob=J4`.
2. Player, impatient, clicks the exit: `navigate exit` at `expectedRevision 41` → rev 42. Engine leaves `openJob=J4` in place (it does not know whether the host is still calling).
3. Adapter returns `effect: attack`. Host sends `applyProposal{J4}` `expectedRevision 42`. Engine: `createdAtRevision 41 != 42` → job `stale`, `openJob=null`, `DMSpoke` "…arrived after you moved on…", rev 43. **No attack, no roll.**
4. Variant with a fork: at rev 41 the player restores an earlier checkpoint. Reuse/fork logic runs; if it forks, `J4` is copied to the new branch as `pending` with `createdAtRevision 41`; the fork's head revision is the checkpoint's revision, so `J4` is stale on the fork too unless the checkpoint was taken exactly at rev 41. Either way nothing applies without the revision matching. The source branch keeps `J4` pending and can still apply it if the player returns to that branch before acting.

## 3. Bounded read-only DM view

**[present]** `Visibility.PublicScene(state)` is the *player* projection: visible tiles, visible entities, `guardianHp` only when the guardian is visible, `facts` in full (including `alarm`, F-low), delivered `pending` text only, no `queue`, no `rng/seed/variant/precedents/explored/navigation payloads`, log entries with text only. The handoff warns: this is not automatically the DM view.

**[proposed]** `DMView` is a separate pure function `DMView Build(State s)` with a version tag `dmview-1`, canonicalised with `SaveJson.Stringify` and hashed with `SaveJson.HashText`. The hash goes on the job (§2.2) so a replay can rebuild the view from the snapshot at `createdAtRevision − 1` and prove what the model was shown.

| Included | Why |
| --- | --- |
| identity: `campaignId, branchId, revision, clock, title, premise, tone` | scope and pacing |
| full `map` (not fogged), all `entities` with positions and descriptions, both actors with `hp/maxHp`, `guardianHp`, `combat`, `outcome` | the DM runs the world; it must know where things are |
| `facts` in full, `inventory`, `lanternLit`, `navigation` | legality reasoning |
| `interruption.status`, `pending` (id, type, text, proposal), **queue ids and types only** | the DM knows what is pending; queued *text* is its own future authored line and adds nothing |
| `precedents` (all) | continuity of rulings (PLAN §7) |
| player-visible entity ids (`PublicScene(s).entities.Select(id)`) and the visible tile mask | so the DM can avoid describing what the player cannot see (PLAN §14 `npc-perspective`) |
| last N log entries (`N = 40`, **[decision D6]**) with `type, text, authority, cause` | recent context |
| `ui.addressee` | who is being spoken to |
| a list of `EffectId`s currently *legal* for the player (computed by running each validator without side effects) | narrows the model's search space and doubles as documentation |

| Excluded | Why |
| --- | --- |
| `rng`, `seed`, `variant` | the model must not predict or steer dice (PLAN §6) |
| `explored` | presentation memory, no DM value |
| event `data` payloads | contain `rng` values (`DiceRolled.data.rng`) and internal ids |
| `ui.draft` | unsent text is not an utterance |
| anything not in `State` (store records, hashes, other branches, checkpoints) | the DM has one timeline |

**Size budget [proposed]:** ≤ 24 KB canonical JSON for `dmview-1`; enforced by the builder (log window shrinks first, then entity descriptions are truncated with a marker). The budget is recorded on the job as `input.viewBytes`. Rationale: bounded prompt cost and a fixed replay target; exact number is **[decision D6]**.

"Undelivered facts" the review flagged (queued interruption text) are excluded from the view by design: they are authored consequences the engine will deliver regardless, and giving the model the text invites it to paraphrase them early.

## 4. Declarative effect vocabulary

### 4.1 v0 vocabulary, extracted from today's code

**[present]** `Act(action, target)` cases and their preconditions, in `Engine.cs`:

| EffectId | Target | Preconditions (validator today) | Commits |
| --- | --- | --- | --- |
| `inspect` | any visible entity | `CanSee`; for `inscription` also `Nearby(2)` | `Inspected`; `clue` fact |
| `supplies` | `crate` | `Nearby(2)`, no spade yet | 3 items, `ItemsTransferred` |
| `rescue` | `ferryman` | `Nearby(rope?4:2)`, not rescued | `rescued, trust=1`, `FerrymanRescued`, pause `rescue-callback` |
| `dig` | `sluice` | `Nearby(2)`, has spade, channel closed | `channelOpen`, pause `keeper-water` |
| `negotiate` | `guardian` | `Nearby(6)`, not defeated | `guardianFriendly` if a basis fact exists, else `NPCSpoke` |
| `takeBell` | `bell` | `Nearby(2)`, not taken, keeper friendly/defeated/diverted | `bellTaken`, item, maybe pause `bell-consequence` |
| `attack` | `guardian` | `Nearby(2)`, not defeated, not friendly | `combat`, d20+3 vs 11, d6+1 |
| `leave` | `exit` | `Nearby(2)` | `outcome`, `AdventureEnded` |

Plus the two ruling stunts validated by `ValidateRuling`: `divert` (target `guardian`, `dc==10`) and `swing` (target `bell`, `dc==10`, `Nearby(bell,4)`, has rope). Every case also runs `Tick(); EnemyTurn();` — that is, one time unit and the keeper's response are part of the effect contract.

### 4.2 Typed schema

**[proposed]** `DMResult` replaces `Interpretation`:

```
DMResult =
  | { kind: "effect",   effect: EffectId, target: EntityRef, params: EffectParams,
      basis: Text≤400, stakes: Text≤400 }
  | { kind: "ruling",   effect: EffectId, target: EntityRef, params: EffectParams,
      basis: Text≤400, stakes: Text≤400,
      requiresCheck: { ability: AbilityPlaceholder, skill?: SkillPlaceholder,
                       dc: int in [DCmin, DCmax], advantage?: "none|advantage|disadvantage" } }
  | { kind: "speech",   speaker: "dm|ferryman|guardian|companion", text: Text≤1200 }
  | { kind: "clarify",  text: Text≤600 }          // ask the player; no clock, no roll
  | { kind: "refuse",   text: Text≤600 }          // "that is not possible here"; no clock
  | { kind: "narrateOnly", text: Text≤1200, eventIds: string[] }  // prose for already committed events
  | { kind: "accept" } | { kind: "cancel" }       // resolve a pending ruling (see D5)
```

- `EffectId` is a closed enum registered in code (§4.3). Unknown ids fail schema validation before any handler runs: "Unsupported effect. No consequences applied." (the message `Act()` already uses in its `default`).
- `EntityRef` is an entity id present in `state.entities` (or `hero`/`companion` where an effect allows). Referential integrity is checked before legality.
- `EffectParams` is per-effect and typed: v0 effects have `{}` except `inspect {}` and the ruling stunts, which carry `{ stunt: "divert" | "swing" }`. New params require a code change (§4.5).
- `basis` / `stakes` are the fields today's `Proposal` already has, now bounded on the live path (F8). `intent` is dropped from the result; it lives on the job as `input.utterance`.
- `requiresCheck` is **placeholder-typed**: `AbilityPlaceholder = "str|dex|con|int|wis|cha|none"`, `SkillPlaceholder` a short closed list; `DCmin/DCmax = 10/10` in `experimental-situation-v1` (so today's `dc==10` invariant holds byte-for-byte). Widening the range or giving abilities meaning is interview-gated (K3). Until then the field documents intent without granting authority.
- There is **no field** for a roll result, HP delta, position, fact flag or item. The model cannot express a world delta except through an `EffectId`.

### 4.3 Validators and handlers (code-only)

**[proposed]** One registry in the engine:

```csharp
internal sealed class EffectDefinition {
  public string Id;                         // EffectId
  public string[] AllowedTargetKinds;       // e.g. {"guardian"}
  public bool ConsumesTime;                 // Tick()+EnemyTurn() after commit (true for all v0 except inspect)
  public bool RollsDice;                    // whether Apply may call Roll()
  public Action<Resolver,EffectProposal> Validate;   // throws GameError; must be side-effect free
  public Action<Resolver,EffectProposal> Apply;      // today's switch-case body
}
static readonly Dictionary<string,EffectDefinition> Effects = …;  // populated in code only
```

Validation order in `applyProposal`: (1) schema and bounds, (2) `EffectId` registered, (3) target exists and its kind is allowed, (4) target visible to the actor (`CanSee`) unless the definition opts out, (5) the effect's own `Validate` (distance via `Nearby`, inventory, facts, combat state — exactly today's `Require` lines), (6) precedent consistency (§4.4), (7) pending-interruption rule (same as today: an `effect` while an announcement or ruling is pending is refused; while a conversation is pending it resumes it first).

`Validate` is also what computes the "legal effects" list for the DM view (§3), so the model is told up front which ids would pass steps 2–5.

The engine remains the only party that rolls and commits: `Apply` runs inside the `applyProposal` transaction with the `Resolver`'s `Roll()`; the adapter has no handle to `State`, `Resolver` or `IAtomicStorage`. `RollsDice=false` definitions cannot call `Roll()` (asserted in debug builds and covered by a test that a definition flagged false never changes `rng`).

### 4.4 Precedents as validation input

**[present]** `s.precedents` collects accepted `Proposal`s; nothing reads them.

**[proposed]** `precedents` becomes a list of `PrecedentRecord {jobId, effect, target, params, requiresCheck, basis, stakes, outcome: "success|failure", revision}`; `AcceptRuling` appends one. Validator step (6) checks: the same `effect+target+params` proposed again after a *failure* must carry a different `basis` (the world changed) or is rejected with "That approach already failed here; what has changed?" — a mechanical version of PLAN §7 "Explain why superficially similar attempts differ". The precedent list is in the DM view so the model can do this itself first. **[decision D7]** whether this rule is wanted at all in v0 or only the data shape.

### 4.5 Adding an effect

**[proposed]** A new `EffectId` requires, in one change: the `EffectDefinition` in code, a `Validate` unit test per precondition, an `Apply` regression trace added to the parity fixtures (deliberate recapture per the handoff), the id added to the vocabulary section of this document, and — for anything mechanical beyond `experimental-situation-v1` — a citation into the approved rulepack. Generation (the model) may only be told about ids present in the registry; there is no runtime path from prose to a new handler (PLAN §6 "New effect types require code and tests before generation can use them").

## 5. Compatibility plan

**[proposed]**

- **Existing commands unchanged.** `utterance` keeps its synchronous path with the offline adapter (needed for legacy replay and for the 325-step parity fixtures). The service/Unity client switches to `createJob` when the configured adapter is asynchronous; `utterance` becomes a compatibility path.
- **New commands:** `createJob`, `applyProposal`, `cancelJob`. `applyProposal` and `cancelJob` are host-issued, never typed by the player; the service must refuse them from the browser client (they carry no session token today; **[decision D8]** whether they are a separate internal endpoint or a trusted-caller flag on `Command`).
- **Save version.** Adding `openJob` to the head record and `jobs` to the archive payload is additive. Proposal: `slice-0.1.0 → slice-0.2.0`, `Contracts.Version` bump, import accepts **both** `slice-0.1.0` (jobs absent → empty, `openJob` null) and `slice-0.2.0`; export always writes `slice-0.2.0`. The `State` object itself keeps `version` because `validateState` checks it; a `slice-0.1.0` state inside a `slice-0.2.0` archive is accepted and rewritten on the next commit. This is the first version transition the store will have; the handoff notes "no versioned storage migration framework yet", so this bump should land together with P3's schema versioning rather than alone (**[decision D4]**).
- **Legacy owner archives** (`var/owner-migration-20260914`, `var/unity-owner-saves-20260914`) contain no jobs and continue to import and replay unchanged.
- **Snapshot interaction.** Each job step (`createJob`, `applyProposal`) is a commit and therefore a full snapshot today (F3). One model-mediated action costs two snapshots instead of one. P3's reducer design should treat job commands as ordinary events; nothing here presupposes snapshot-per-command.
- **Parity fixtures.** No existing fixture changes. New traces for the job path are C#-authored (C# as oracle for new behaviour, per the review's recommendation, **[decision D1]**).

## 6. Unity and service integration sketch

**[present]** `GameSession.Mutate` runs one synchronous delegate at a time; `Send` captures campaign/branch at enqueue and `RequireScope` re-checks at dequeue; `BrowserPersistence.Transaction` exports the whole `MemoryStorage`, runs the delegate, commits to IndexedDB, and clears the queue on failure.

**[proposed]**

1. `Send("utterance")` becomes `CreateJob(text, addressee)`: enqueues a `createJob` command exactly like today's `Send` (scope captured, `SubmissionPending=true`). On `Complete`, `GameSession` reads `openJob` from the committed head and starts `RunJob(jobId)` as a coroutine **outside** the mutate queue.
2. `RunJob`: builds `DMView` from `current`, verifies hash against the job record, awaits `IDMAdapterAsync.InterpretAsync(view, job, cancellationToken)` (Unity: `Task` polled per frame or `UnityWebRequest`; WebGL has no threads, so the adapter must be callback-based). Timeout and repair bound live here. On result: enqueue `applyProposal` via the normal `Mutate` path with scope captured **at `createJob` time**, so a timeline switch in between is rejected by `RequireScope` — the same protection queued commands have today.
3. `Reject` today clears the whole queue; a rejected `applyProposal` (e.g. stale) must **not** clear an unrelated queued `Load`. Recommend `Reject` only drops operations captured for the same scope, or the job apply is enqueued with a flag "drop silently on 409". Low-severity today (review), higher once applies are routine.
4. `SubmissionPending` clears on `applyProposal`/`cancelJob` completion instead of on the utterance commit, so the composer shows "the DM is thinking" and keeps accepting drafts (drafts must not flush as `ui` commands while a job is open — §2.4/D3).
5. `ExportCommitted` already waits for `Busy || queued.Count > 0`; it should also wait for `openJob == null` **or** export with the job `pending` (jobs are in the archive, so an export mid-job is consistent and resumable on import). Recommend the latter; no waiting on a network call.
6. Browser envelope: unchanged shape (`{revision, json}`); the job record is one more entry in the `MemoryStorage` array, so the whole-store rewrite cost (F3) grows by one small record per job step. Nothing in `DurableStore.jslib` changes.
7. Node service (`apps/service/server.ts`): `POST /api/campaigns/:c/:b/jobs` creates; the server itself runs the adapter and applies, so the browser never sees `applyProposal`. The client polls the scene (revision changes when applied) or receives the result in the create response when the adapter is the synchronous offline one. This keeps the TS prototype runnable but is reference-only if D1 (C# as oracle) is accepted.

## 7. Decisions needed

1. **D1 — Oracle policy.** Implement the job pipeline in C# only, with the TS prototype frozen as the oracle for existing fixtures? (Recommended; otherwise every item below is done twice.) **Owner decision 2026-09-14: yes.** C# is the engine of record; the TypeScript prototype is frozen as the oracle for the existing `reference-v1.json` traces only, and new behaviour gets C#-authored expectations.
2. **D2 — Job kinds for v0.** Ship `interpretUtterance` alone first, or include `narrate`/`endAdventure` skeletons now so the schema is stable before an adapter exists? (Recommended: `interpretUtterance` + `narrateOnly` result kind; `endAdventure` after the interview settles endings.)
3. **D3 — Drafts vs staleness.** (a) `ui` commands stop advancing `revision` while a job is open, or (b) drafts leave the revision stream (P3) and the client suppresses flushes meanwhile. (Recommended: b.) **Owner decision 2026-09-14: yes, option (b).** Drafts move to their own record per the persistence design; until that lands, clients suppress draft flushes while a job is open.
4. **D4 — Version bump timing.** Land `slice-0.2.0` with this feature, or bundle with P3's storage versioning so there is one migration, not two? (Recommended: bundle; design both now.) **Owner decision 2026-09-14: ship jobs now, additively, under `slice-0.1.0`.** Jobs live outside `State`; archives gain a `jobs` list only when non-empty and older readers ignore it; the `slice-0.2.0` bump is reserved for the persistence layout change.
5. **D5 — Confirmations stay local.** Keep "yes/no" to a pending ruling as a local `accept`/`cancel` pattern match (no model round-trip, no cost), with the model only consulted for free text? (Recommended: yes for v0.)
6. **D6 — View budget.** 24 KB and a 40-entry log window are placeholders; the real numbers depend on the eventual context policy (PLAN §11 "Context assembly policy").
7. **D7 — Precedent rule.** Enforce "same failed stunt needs a new basis" mechanically in v0, or only record the data shape?
8. **D8 — Trusted-caller boundary.** How the service/Unity host distinguishes host-issued `applyProposal`/`cancelJob` from player commands (internal endpoint vs. flag). Security-relevant for the Node service; moot inside a single Unity process.
9. **D9 — Owner: does the DM view get to see queued interruption text?** This design says no; the owner may prefer the DM to "know the script".

## 8. Proposed implementation ownership and order

All C# core edits require the acknowledged core-edit window per the handoff; nothing below starts before Codex acknowledges in `codex-status-01.md`. Order chosen so each step is independently testable and leaves the parity suite green.

| # | Files (Claude, leased) | Change | Tests |
| --- | --- | --- | --- |
| 1 | `packages/engine-csharp/Runtime/DMView.cs` (new) | **Done 2026-09-14 (commit `0df5704`).** `DMView.Build(State)`, canonical hash, 24 KB budget with log-window trimming, `legalEffects`, queued text excluded | block in `Program.cs`; verified R4 11/11 and Unity R2 |
| 2 | `packages/engine-csharp/Runtime/Engine.Effects.cs` (new), `Engine.cs` | **Done 2026-09-14 (commit `0df5704`).** Implemented as `EffectRegistry` metadata plus `Resolver.ValidateEffect` (pure) / `ApplyEffect` on the resolver rather than delegate fields, because handlers need the resolver's private helpers; `Act()` is validate-then-apply. Behaviour-preserving: all 370 fixture steps unchanged. | existing parity suite (370/50); registry and legality checks in `Program.cs` |
| 3 | `Contracts.Jobs.cs` (new), `Contracts.cs`, `Validation.cs`, `Engine.Commands.cs` | **Applied 2026-09-14, awaiting R5.** `DMResult` (with `params`, `requiresCheck`), `DMJob`, `DMJobInput`, `DMProvenance`; `ValidateResult` enforces a closed key set per kind (no roll or world-delta field can pass), registry membership, DC range `[10,10]`, text bounds; job fields on `Command` are null-omitted so legacy request bytes are unchanged; the three job commands validate but the resolver refuses them until step 5 | block in `Program.cs`: unknown effect, smuggled `roll`, out-of-range DC, oversize basis, unknown speaker, secret-looking provenance key, job fields on an ordinary command, ordinary command bytes unchanged |
| 4 | `OfflineDM.cs`, `Engine.Commands.cs` | **Done 2026-09-14 (awaiting Unity R7).** `IDMAdapter.Interpret(JObject view, text, addressee)`: the adapter receives the `DMView` JSON, never `State`; offline rules read facts, pending type and identity from it; the `utterance` path builds the view inline. Kept the legacy `Interpretation` return type for the synchronous path so the 370 traces stay byte-identical; the job path (step 5) consumes `DMResult`. | parity suite unchanged (13/13 with the new boundary test) |
| 5 | `Engine.Jobs.cs` (new), `Engine.cs`, `Engine.Commands.cs`, `CampaignStore.cs` (no `IAtomicStorage` change) | **Done 2026-09-14 (awaiting Unity R9).** `j/{campaign}/{branch}/{jobId}` records; the open job is derived from the records (no `openJob` field on the head, so head bytes are unchanged); `createJob` pins `createdAtRevision` and the `DMView` hash after `revision++`; `applyProposal` marks stale on a revision mismatch, commits refused proposals as `rejected` with the reason, otherwise validates then applies through the effect registry or `ValidateRuling`; `cancelJob`; stale reconciliation happens when the next job is created rather than on `Read`; pending jobs follow a fork; `DeleteParty` clears `j/`; archives carry `jobs` only when non-empty (owner decision D4: additive, no version bump) | `JobChecks` on memory and SQLite: traces A/B/C, idempotent retry, refusal recording, stale reconciliation, fork copy, archive roundtrip with replay, deletion; 15/15 |
| 6 | `SaveJson.cs` | pin the serializer instance (F12) — prerequisite for hashing new record shapes safely | existing serializer edge cases |
| 7 | `docs/design/proposals-claude-01.md` (this), `docs/review/claude-status-01.md` | keep current; hand back | — |
| Codex | `apps/unity/Assets/Scripts/GameSession.cs`, `BrowserPersistence.cs`, `GameInterface.cs`; `apps/service/server.ts` if the TS path is kept | §6 items 1–7 | Unity verification, native smoke |
| Later, gated | provider adapter implementing `IDMAdapterAsync` | after C0 (spending) and a bounded experiment plan | — |

Steps 1–2 change no observable behaviour and can be verified against the existing fixtures; they are the safest first lease to request. Step 5 is the first that adds records and needs the version decision (D4).
