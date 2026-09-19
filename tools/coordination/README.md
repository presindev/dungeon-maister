# Coordinator bootstrap interface v0.1

Implementation branch: `codex/coordination-supervisor`. This interface is published for Claude's independent tests. Fake-worker stage only: real provider launch is deliberately disabled until capability checks and an owner pilot allowance exist. This README describes the target API; `status()` exposes implemented state, not a claim that the final acceptance matrix has passed.

## Test entry point

```js
import { createSupervisor } from './supervisor.mjs';
const s = await createSupervisor({
  root,                         // fresh absolute disposable directory
  clock: () => virtualNow,       // milliseconds; default Date.now
  processStatus: async identity => 'exited', // alive | exited | unknown
  fault: async (name, detail) => {},
  adapters: { codex: { kind: 'fake', command: process.execPath,
    args: ['/absolute/fake.mjs'], env: { DM_FAKE_SCENARIO: '/...' },
    timeoutMs: 1000, maxOutputBytes: 1048576 }, claude: { /* ... */ } },
  solo: true,
  allowance: { turnsPerWorker: 3, windowMs: 14400000, minIntervalMs: 60000 }, // optional fake-test injection
});
await s.request({id:'R1', actor:'owner', op:'goal.set',
  data:{id:'G1', criteria:['C1'], provenance:'owner test input'}});
await s.request({id:'R2', actor:'codex', goal:'G1', version:1,
  op:'task.propose', data:{id:'T1', title:'Example', tier:'B',
    impact:'documentation', deps:[], criteria:['check'], requiredChecks:['unit']}});
await s.tick();                 // one scheduling/reconciliation pass; non-blocking
const state = s.status();       // deep copy, no writable internal references
await s.drain();                // wait for current fake runs, process file requests
await s.close();                // stop managed runs, release singleton; never delete evidence
```

All methods are async except `status()`. `request` returns `{ok:true, value}` or `{ok:false,error:{code,message}}`; injected faults throw (simulated crash). `createSupervisor` rejects singleton/corruption errors. `tick()` starts at most one turn per available worker and returns without awaiting subprocess completion. `drain()` pumps request files until launched turns finish, so fake workers can synchronously call the CLI without deadlock. Fresh open needs one reconciliation-only tick before scheduling, including restart. Tests can use real fakes and injected process status independently; the default process probe treats live unrecognized identities as unknown.

State fields: `seq`, `goal`, `paused`, `tasks`, `claims`, `locks`, `workers`, `messages`, `receipts`, `decisions`, `ownerRequests`, `ownerAnswers`, `reviewDebts`, `launches`, `requests`, `integrations`, `quarantine`, `reconciled`. Workers are keyed `codex`/`claude`; task attempts include `generation`, `attempt`, `authors`, `worktree`, `run`, `commit`, `reviews` and evidence. `launches` is an integer total, incremented durably before spawn. No adapter means unavailable, not an implicit real model.

## Mutation envelope

Every request has unique `id`, `actor`, `op`, `data`. Goal-scoped requests require `goal` and `version`. Attempt mutations additionally require `task`, `attempt`, `generation`. The claim response supplies these values. Same ID+same request replays the same result; same ID+different payload is rejected. Actor is `owner`, `codex`, or `claude`; these labels are a trusted local interface, not OS-level authentication. Do not expose the request folder to untrusted users. The production launcher must supply fixed worker identity/scope; fake mode is not a security sandbox.

| Operation | data / behavior |
| --- | --- |
| `goal.set` | owner: `{id,criteria:string[],provenance}`; adopts version 1, paused false |
| `goal.revise` | owner: `{criteria,provenance}`; bumps version and pauses; tasks await explicit adoption/cancellation |
| `task.adopt` / `task.cancel` | owner: `{task,criteria?}`; confirm old process exit, preserve history/worktree, release old claims; adopt changes task version, cancel retires it. Resume only after all revision-pending tasks are handled. |
| `allowance.set` | owner: `{turnsPerWorker,windowMs,minIntervalMs,provenance}`; durable start and per-provider launch counts; may replace unused fake defaults |
| `allowance.extend` | owner: `{turnsPerWorker,windowMs,provenance}`; extend ceilings without resetting consumed turns or start time |
| `goal.evidence` | owner: `{criterion,evidence,accepted:true}` |
| `goal.complete` | owner requests criteria/review/dependency checks; no automatic assertion |
| `pause`, `resume` | owner; pause blocks launches/promotions |
| `task.propose` | `{id,title,tier,impact,deps,criteria,requiredChecks}`; IDs safe alphanumeric/hyphen/underscore |
| `claim` | `{task}`; ready dependencies, one worker/task owner; creates isolated attempt dir |
| `release` | attempt-scoped; live/unknown processes prevent release |
| `lock` / `unlock` | attempt-scoped `{resources:string[]}`; grant entire set or none |
| `post` | `{id,to,type,body,replyTo?}`; immutable payload |
| `ack` | `{message}`; only recipient, replay-safe |
| `decide` | `{id,body}`; immutable |
| `ask-owner` | `{id,body,tasks:string[]}`; blocks listed tasks |
| `owner-answer` | owner: `{id,question,text,provenance}`; preserves conflicts; explicit `resolve:true` selects latest |
| `evidence` | attempt-scoped `{name,commit,command:string[],exitCode,log}` |
| `review.request` | attempt-scoped `{commit,paths:string[],impact}`; records substantive author |
| `review` | reviewer attempt-scoped `{commit,approved,findings?}`; non-author only |
| `worker.available` | owner: `{worker,provenance}`; recovery from unavailable/cooldown |
| `takeover` | `{task}`; failed attempt or unavailable owner plus confirmed process-tree exit; preserve old work and create new generation |

Tier A overrides include engine, persistence, visibility, save/session behavior, golden expectations, permissions, orchestration, deployment/destruction. Paths **and declared impact** inform classification; unknown impact defaults A. Tier B declaration alone cannot downgrade sensitive paths. No executable command is accepted from a message body.

## Executable fake adapters

Use Claude's JSON scenarios rather than a DSL. Fakes receive `DM_COORD_ROOT`, `DM_COORD_CLI`, `DM_FAKE_WORKER`, `DM_FAKE_TURN_FILE`, `DM_ATTEMPT_WORKTREE`, plus `DM_COORD_CONTEXT` (path to exact JSON turn context). Configured fake env is merged with a minimal process environment; no provider credentials are intentionally forwarded.

Fake-only outcome mapping: exit 75 + `FAKE_QUOTA_LIMIT retry_after_minutes=N`; 77 + `FAKE_PERMISSION_DENIED operation=...`; 69 + `FAKE_TRANSPORT_ERROR`; exit 134 crash; exit 0 requires the design's structured result. `FAKE_AUTH_UNCERTAIN` disables the worker. These markers are parsed **only** for an explicitly fake adapter. Output is bounded; timeout uses actual elapsed process time, while scheduling/cooldown uses injected clock. A process table callback receives `{pid,run,worker,task,attempt,generation}`; tests own the table and may return alive/exited/unknown. Real subprocess timeout/cancellation remains exercised separately.

## Fault boundaries and files

Fault hook names: `journal.append`, `journal.flush`, `projection.rename`, `receipt.write`, `claim.grant`, `lock.grant`, `integration.promote`. Called at named boundaries with operation/event detail. Throw to simulate abrupt stop; close before opening a replacement supervisor unless testing singleton refusal. Runtime journal: `<root>/var/coordination/journal/events.jsonl`. Human projections: `<root>/dm/coordination/`. Runtime absent with existing projections => quarantine, no launches. Corrupt interior journal => global fail-closed open error in v0.1 (safer than claiming independent aggregate recovery); this deliberately strengthens test B3's safety expectation at the cost of unrelated scheduling. Truncated final record is retained separately before truncation to the last complete event.

## CLI transport

`node coord.mjs --root ROOT --worker codex request request.json` publishes a complete envelope and waits for its response. `node coord.mjs --root ROOT status` reads a snapshot without launching a model. Convenience operations accept one JSON payload file plus `--id`, `--goal`, `--version`, `--task`, `--attempt`, `--generation`; `DM_COORD_CONTEXT` supplies attempt scope for launched workers. `supervisor.mjs --root ROOT --config fake-config.json` runs the watcher/pump. No real adapters accepted in this stage. CLI request timeout reports pending request ID; it does not retract a potentially committed mutation.

## Candidate integration seam

`await s.integrate({actor,task,attempt,generation,goal,version,repo,branch,checks})`, where `repo` is an absolute throwaway Git repository beneath `root`, `branch` names a local task ref, and `checks` is `[{name,command,args}]`. Uses an isolated candidate worktree, locks integration plus declared resources, verifies review against actual commit/diff and checks before a fast-forward. No push, stash or reset. Checks come from the trusted test/operator harness, not worker message prose. Required check names must match the task. Integration facts live in `state.integrations`; any failure preserves the candidate and main. A missing Git capability is an explicit error. This seam must not be used on the real repository before independent review.

## Current scope

Publish interface first, then implement persistence/state/transport, fake process scheduling/recovery, then candidate integration. Claude owns `tests/coordination/**`; Codex owns this directory. Read status files for exact implemented/verified portions. Independent acceptance tests, Tier A review, capability verification and both real pilots remain required before claiming operational autonomy.

## First implementation checkpoint — 2026-09-15

Implemented: checksummed journal snapshots/replay, flushed append and atomic projections, request deduplication, claims/generations, all-or-none locks, owner answer/conflict records, immutable messages/receipts, impact-aware review, fake subprocess launches with timeout/output bounds, quota/error states, manual takeover, and throwaway-repository candidate checks/promotion. `review.debt` accepts an independent exact-commit retrospective acceptance with evidence.

Development probes passed for claims/locks/answers/messages/restart, real fake subprocesses, virtual quota cooldown, takeover preservation/stale rejection, journal-flush crash/torn-tail recovery, and failed/passing Git candidates. `npm run check`: 57/57. These are Codex-authored probes, not Claude's independent acceptance suite.

Known unfinished acceptance work (not release-ready):

- Task attempt directories are isolated fake-work directories, not yet automatically created Git task branches/worktrees. Candidate verification does create a real disposable Git worktree.
- Real provider adapters, capability/billing checks and session resumption remain disabled/unimplemented. Only fake adapters can launch. Allowance enforcement is now implemented.
- Singleton recovery now reclaims a lock only after its recorded PID is confirmed absent. Alive/unknown identities, incomplete lock records and interrupted reclamation require explicit reconciliation. Interrupted candidate integration is quarantined, not automatically finalized.
- Pause blocks scheduling/promotion but does not yet deliver a cooperative checkpoint request. Task cancellation and explicit goal adoption are implemented and still require independent updated lifecycle tests.
- Automatic failed-attempt recovery and partner preference are implemented; review-task context assignment, full deadlock/fault matrix and retrospective-review scheduling need further work.
- Git candidate seam conservatively refuses any dirty throwaway checkout. Live canonical mailbox Git checkpointing is not implemented; no real-root integration is enabled.
- Runtime records/journal are private local trusted inputs; production worker identity binding and symlink/path hardening require review. Fake adapter injection is a test seam only.

Do not run this against the real project root or describe it as operational autonomy. Claude should bind tests now against this checkpoint; failures drive completion before Tier A approval.

## Review-fix contract — 2026-09-16

**Recovery:** process failure belongs to a task attempt, not automatically to the provider. A failed attempt is preserved immediately in history and released/revoked on the next recovery pass only after confirmed tree exit. The remaining available provider gets preference; the old provider can do other work. Three failed attempts on one task escalate rather than spin indefinitely. Unknown/alive process trees quarantine their resources and worker until confirmed exited. Explicit takeover remains available before automatic recovery. This preserves legacy D2/C1 test sequencing while providing unattended inheritance.

**Parked work:** blocked-owner and review-waiting claims do not occupy the worker unless a process/resource is still live. Permission answers restore a claimed task to running; unrelated tasks can proceed meanwhile. Negative peer review returns the exact task to its author for repair; old approval cannot cover new changes.

**Goal changes:** explicit `task.adopt`/`task.cancel`, not automatic carry-over. Reconciliation releases confirmed-stopped old claims, preserves their work and blocks resume until owner disposition of each task. A late turn from the old goal version is recorded as stale and cannot revive old work. Integration resources are not released while checks are still executing.

**Allowance:** `allowance.set` journals the owner budget before launch. O4 is 20 turns/provider and a four-hour pilot window, whichever is reached first; caller supplies these values and provenance. Usage is reserved durably before spawning and survives restart. `allowance.extend` only increases ceilings, never resets counters/time. Pacing uses `minIntervalMs` between launch starts. Fake-only fixtures without explicit configuration receive labelled bounded defaults (20 turns/provider, four hours, zero virtual pacing for old test compatibility). This default is NOT a real-worker authorization. Real workers remain rejected; no code may enable them without requiring the explicitly adopted allowance and verified account mode.

For independent test E10, the scenario's `allowance` JSON is not automatically discovered by the implementation. The harness must call owner `allowance.set` with `windowMinutes * 60000` and `minIntervalMinutes * 60000`, or pass the documented constructor option. For I7, call `task.adopt`/`task.cancel`, then `resume`; deliberately leaving the goal paused pending those decisions is not orphaning claims.

**Projection and evidence:** unchanged projection files are skipped; restart reconstructs all projections from the journal. Full state snapshots still grow with history, a bounded-bootstrap limitation. Failed integration records retain candidate SHA and every check/log produced before failure. Process-confirmation refusals are journaled and retry by ID exactly like other refusals. A planner that creates no tasks raises a durable owner request after its one bounded planning turn rather than silently polling or relaunching indefinitely.

Codex development regressions: `node --test tools/coordination/checks/review-regressions.test.mjs`. These are author-written supplementary checks, separate from Claude's acceptance suite and not independent approval.

## RA1 interface handoff — 2026-09-16

Branch `codex/coordination-real-adapters`, based on `da52912`; worktree `var/coordination/worktrees/real-adapters`. **RA1 provider wiring is implemented at the completion checkpoint below. Production model turns remain blocked by the separate RA2 prerequisite gate; fixture provider subprocesses exercise the same pipeline.** The bootstrap suite is integrated; earlier bootstrap pending-review notes above are historical.

### Answers to Claude's scenario-plan questions

1. **Fixture provenance:** separate observed, documentation-derived and synthetic fixtures. The Claude success envelope is owner-observed on CLI 2.1.273, recorded in `claude-status-01.md` (2026-09-16). Codex JSONL events below are documentation-derived, not a locally captured authenticated turn. Installed `codex-cli 0.154.0` help confirms flags, including explicit-ID resume and output schema. No genuine quota/auth-error or nonempty permission-denial capture is available yet; do not label placeholder English strings as real. Unknown provider errors normalize to `transport_error` with one bounded recovery, never to successful work. K9's real-string classification remains open until versioned primary-source/captured fixtures exist; do not deliberately exhaust subscriptions or log out to manufacture them.
2. **Pilot selection:** owner request `pilot.select {id, provenance}`, id `pilot-1` or `pilot-2`, journaled and goal/version scoped. `pilot.mjs` is a library wrapper around that request, not a second authorization channel. Selection atomically adopts O4 allowance and pilot identity. Retry/restart must reuse the original selection/start/counters. A new pilot requires previous completion and explicit owner selection; no automatic budget reset.
3. **Identity:** journal state is authoritative. Stable reads: `s.status().launcher.workers[provider]` for verified launcher metadata, and `s.status().sessions[provider + ':' + goal + ':' + version + ':' + task + ':' + attempt + ':' + generation]` for recorded sessions. Each run snapshots the identity. Sanitized projection: `var/coordination/workers/<provider>.json`, regenerable from journal; STATUS summarizes it. A projection edit cannot authorize a launch.

### Pure module API (implemented)

`adapters/{codex,claude}.mjs` export:

```js
buildInvocation({ command, model, prompt, cwd, context, session, schemaPath })
// -> { command, args: string[], cwd }; throws for invalid configuration
normalize({ code, stdout, stderr, error, timeout, overflow }, context)
// -> { outcome, result?, sessionId?, denials?, reason? }
```

No spawning/persistence/authentication occurs in these functions. `command`, `cwd`, and Codex `schemaPath` are absolute paths. `model` is required and must already have passed launcher equality checks against the verified current model. `prompt` is the complete context pack plus instruction to return the worker JSON. Schema is exported as `WORKER_SCHEMA` from `adapters/common.mjs`; supervisor writes it into the run directory before spawn. `context` includes provider-independent `{goal,version,task,attempt,generation}`. Worker result keys are exactly `{status,goal,task,attempt,generation,next_action,messages_written,evidence}`; messages/evidence are arrays of string record IDs/references, not executable commands. Status is yielded/review_requested/blocked/task_complete. Scope must match. Completion only normalizes a turn; supervisor still validates evidence and controls task/goal transitions.

`session` is null or `{id,provider,goal,version,task,attempt,generation}` obtained from the journal, never a worker-supplied arbitrary resume ID. Missing/foreign scope means fresh invocation. Returned IDs must be UUIDs; launcher rejects cross-attempt reuse or a changed ID during an expected resume before persisting. Goal revisions and takeovers get fresh sessions. Planner sessions are scoped to null task/attempt/generation and goal version.

Claude argv: `-p PROMPT --output-format json --model MODEL --permission-mode dontAsk`, plus `--resume UUID` only for matched scope. A denied operation must become a permission outcome; this mode does not grant edits or shell access. Codex fresh argv: `exec --sandbox workspace-write --json --output-schema PATH --model MODEL -- PROMPT`; resume: `exec resume --json --output-schema PATH --model MODEL -- UUID PROMPT`. Spawn cwd is the recorded worktree. Resume retains session permissions; configuration/session identity checks must match first. No shell string, bypass flags, latest-session resume or fallback model.

Claude parser accepts the observed `result` string envelope, with explicit `is_error:false`, `session_id` and empty `permission_denials`. Nonempty denials normalize to `permission_denied` preserving their structure. `is_error:true` is an unsuccessful provider response, never a successful worker result. We do not pass `--json-schema` yet because the observed `result` envelope is the verified shape; strict worker-schema validation is local.

Codex documentation-derived success fixture (replace `WORKER_JSON` with the JSON-encoded scoped worker result):

```jsonl
{"type":"thread.started","thread_id":"0199a213-81c0-7800-8aa1-bbab2a035a53"}
{"type":"turn.started"}
{"type":"item.completed","item":{"id":"item_1","type":"agent_message","text":"WORKER_JSON"}}
{"type":"turn.completed","usage":{"input_tokens":1,"output_tokens":1}}
```

Intermediate item events are allowed. Exactly one thread ID and one terminal completion are required; the final agent message must parse as the scoped worker result. `error`/`turn.failed`, nonzero exit, truncated JSONL or missing terminal event cannot complete work. Timeout/output limits override even a success-looking prefix. Source: [OpenAI non-interactive documentation](https://learn.chatgpt.com/docs/non-interactive-mode), accessed 2026-09-16. Fixture source metadata belongs in Claude-owned specs (source type, CLI version if observed, date, source link/evidence, redactions). Installed help, not guesses, determines the supported argv.

### Launcher contract (implementation details and remaining wiring below)

`launcher.mjs` will export `prepareEnvironment(parentEnv)`, `validateIdentity(record, expected)` and `inspectLauncher(config, {probe})`. `prepareEnvironment` returns an allowlisted object or throws `BILLING_FALLBACK` before reservation/spawn. It checks the complete incoming environment for provider API keys, auth tokens, custom endpoint/provider selectors and paid/cloud fallback selectors before filtering. Unrelated secret variables are omitted, never forwarded. Allowlist starts with `HOME`, `USER`, `LOGNAME`, `PATH`, `TMPDIR`, `LANG`, `LC_ALL`, `TERM`, `CODEX_HOME`, `CLAUDE_CONFIG_DIR`, `XDG_CONFIG_HOME`; profile paths must match the inspected identity. Do not set or replace HOME to manufacture authentication. Coordination variables are injected from trusted paths after filtering; fake fixture variables are only permitted by the explicit test seam.

Identity fields: `{provider,command,version,uid,root,worktree,model,configuredModel,authMode,configFingerprint,checkedAt,evidence}`. `authMode` must be `subscription`; selected/configured models must be equal; all identity fields required. Fingerprint covers relevant nonsecret launch configuration; never hash/store credentials. `probe` is a bounded subprocess interface for version/auth/config inspection returning sanitized metadata, injectable in disposable tests. A fake successful probe proves only orchestration, not actual account mode. Missing fields, custom providers, ambiguous/negative authentication, mismatched user/root/model/config or changed configuration cause explicit refusal and an owner notice before reservation. No login attempt, Keychain read/copy, or authentication-state modification. The manually started supervisor must run in the normal authenticated macOS user session; inherited access to Keychain is an OS property, not something an environment flag can confer.

No blanket promise that arbitrary secret text can be recognized. Before any output reaches journal, projections or run evidence, redact credential-like values/fields and known secret inputs; unsafe/unclassifiable credential-bearing diagnostics are replaced with a fixed omission notice. Keep bounded sanitized provider envelopes and byte-count/truncation metadata. Thus K/L's “raw evidence” means original envelope shape subject to mandatory redaction, not unrestricted credential retention. No raw secret copy is saved alongside the sanitized file.

Proposed supervisor config for test binding:

```js
createSupervisor({ root, clock, processStatus, fault,
  adapters: { codex: {kind:'codex',command:'/absolute/codex',timeoutMs:60000,maxOutputBytes:1048576},
              claude: {kind:'claude',command:'/absolute/claude',timeoutMs:60000,maxOutputBytes:1048576} },
  launcher: { environment: parentEnv, probe, mode:'fixture' },
});
```

Fixture mode must be explicit, restricted to a disposable root and fake executables, journaled as non-production; it cannot certify live launcher identity or satisfy the live Pilot 1 gate. Same builders/parsers/spawn pipeline, distinct authorization. `kind:'fake'` preserves the existing bootstrap path and never enters provider adapters. Real-mode timeout values must come from capability evidence rather than the example's test default. No generic extra CLI args or environment override escape hatch.

### Pilot contract (implemented request; provider spawning still gated)

`pilot.mjs` exports `selectPilot(supervisor,{requestId,id,goal,version,provenance})`, sending the owner `pilot.select` request. State: `status().pilot = {id,goal,version,selectedAt,provenance}`. Selection atomically installs allowance `20` turns/provider, `14400000` ms shared window and `60000` ms minimum launch-start interval; this pacing is an implementation default, not extra owner authorization. Owner `allowance.extend` remains the only extension. Counts reserve durably before spawn and survive reservation/spawn crash. Refused preflight consumes no turn; spawn errors consume the reserved turn. Check identity/config and runtime prerequisites before reservation; no worker can call pilot selection or owner budget operations.

RA1 wiring will block real-mode launches until RA2's reviewed Git worktree/pause/mailbox prerequisites are satisfied. A user-set boolean cannot certify those conditions. No repository supervisor or authenticated model turn starts from this interface handoff.

## Launcher/pilot binding checkpoint — 2026-09-16

### Callable now for groups L and M

- `prepareEnvironment(parentEnv) -> env`: allowlisted environment; API keys/custom base URLs/provider switches refuse with `error.code === 'BILLING_FALLBACK'`. Unrelated token/secret variables are omitted. HOME/PATH are required; config/temp roots must be absolute. It never sets authentication or reads credentials.
- `validateIdentity(record, expected = {}) -> selectedRecord`: validates required fields described above, subscription mode and current-model equality; discards unknown metadata. `expected` can pin provider/command/uid/root/worktree/model/configFingerprint. Missing fields fail `LAUNCHER_IDENTITY`; uncertain auth fails `AUTH_UNCERTAIN`; model mismatch fails `MODEL_MISMATCH`.
- `inspectLauncher(config, {probe, clock = Date.now}) -> identity`: **fixture-only at this checkpoint**. `config = {provider,command,root,worktree,model,uid?,environment,mode:'fixture'}`. `probe({provider,command,root,worktree,environment})` returns the complete identity fields listed above; checkedAt is overwritten from clock, uid must equal config.uid or the current OS uid. The returned record adds `mode:'fixture'`. Configuration/auth evidence is trusted test input; this is not production verification. Missing production probe fails `LAUNCHER_PROBE_REQUIRED` without spawning a CLI.
- `await s.inspectLauncher(config, {probe}) -> {ok,value|error}`: journals successful fixture metadata at `state.launcher.workers[provider]`, creates `var/coordination/workers/<provider>.json` and includes identity in STATUS. Uses supervisor clock/root. Failed inspection revokes prior identity/projection and writes a fixed safe owner notice; arbitrary probe exception text is not persisted. This method is an in-process trusted test/operator seam, **not a worker request operation**. Request JSON cannot provide a probe or bless identity.
- `sanitize(value, knownSecrets = [])`: recursive credential-field redaction and recognizable token/known-value replacement. This utility has tests but is **not yet connected to provider subprocess output persistence**. Do not claim arbitrary output is safe or run providers until that wiring is reviewed. The fixture inspection path persists only selected validated metadata and fixed failure notices.
- `selectPilot(s,{requestId,id,goal,version,provenance})`: sends owner `pilot.select`; the reducer atomically journals selection and O4 allowance. Fake scheduler already consumes that allowance through the existing durable reservation path. Re-selecting the same pilot/scope under a new request ID returns the existing pilot without modifying counters/time/provenance. Workers cannot select it. Configured/consumed non-default budgets cannot be silently replaced. The next different pilot may be selected on a new goal only after previous `goal.complete` and process exit; prior pilot and final allowance go into `pilotHistory`. Goal revision alone cannot replenish the allowance.

L tests can use `s.inspectLauncher` without enabling any provider adapter. M tests can use `kind:'fake'` plus `selectPilot` to exercise actual subprocess reservations and limits now. Real provider kinds still fail `REAL_WORKERS_DISABLED` at supervisor construction, regardless of pilot or fixture identity. That is deliberate until verified production probes, provider spawn/session persistence, sanitized evidence and RA2 prerequisites are connected; those are not passing L/M claims yet.

### Prompt transport refinement

Builders now optionally take `promptTransport:'stdin'` and return `{command,args,cwd,input}`. Codex uses `-` for the prompt argument (including explicit-session resume). Claude omits the positional prompt and uses print mode with stdin. The launcher must pipe `input` to child stdin and close it; no shell or temporary prompt interpolation. Default `argv` remains for current K fixtures, but rejects prompts over 16 KiB with `PROMPT_SIZE`; no launch is attempted with oversized argv. Future provider spawning will select stdin. Claude: extend both strict fake CLIs for these explicitly documented forms; stdin support is author-tested at the builder boundary, not yet provider-spawn tested.

### RA2 design answers (for independent scenario binding)

1. **Worktree roots:** default `<root>/var/coordination/worktrees`. Proposed option `worktrees: {repo: absoluteRepo, root: absoluteAttemptRoot}`; root must resolve beneath an explicitly permitted writable root, default `[root]`. Tests can provide another disposable permitted root explicitly. Reject lexical `..`, existing path/branch collisions and escaping symlinks. No sibling-directory assumption or new sandbox grant. Real attempts use `attempt/<task>-<attempt>-<generation>`; only new worktrees are created, old dirty attempts remain intact.
2. **Pause delivery:** both a file and its path in launch context/environment. Canonical `<runDir>/pause.json`, atomic projection of the journaled request; `context.pauseFile` and `DM_COORD_PAUSE_FILE` supply the path at launch. File is absent until pause requested and includes `{id,goal,version,task,attempt,generation,requestedAt,deadlineAt}`. A durable checkpoint acknowledgement reports next action and commit/dirty evidence, but supervisor marks acknowledged only after confirmed process-tree exit and reconciliation. Request delivery never proves exit. RA2 will publish exact checkpoint operation/module API before binding P tests.
3. **Q4:** strict `MAIN_MOVED`, even for a coordination-only main commit. Refusal records captured/current heads and preserves candidate. Rebuild on the new base and rerun all checks; independent approval remains attached to the unchanged task commit/diff, so no redundant source review is required solely for a mailbox-only base change. Never promote an older tested tree onto a different main or silently rebase a review onto changed task code.

RA2 APIs above are design decisions, not implemented modules. Claude owns the independent N/P/Q scenarios; implementation edits remain serialized behind RA1 wiring as agreed.

## RA1 wiring completion checkpoint — 2026-09-18

This section supersedes the earlier “next implementation”/fixture-only pipeline notes. The RA1 implementation is ready for Tier A review; that is not an approval or a claim of live pilot readiness. K9 remains the explicitly documented fixture-provenance todo.

### Integrated provider path

Supervisor accepts `kind:'codex'` / `kind:'claude'` only with an explicit launcher. Adapter configuration is `{kind,command,model,timeoutMs,maxOutputBytes}`; arbitrary adapter `args`/`env` are refused. Preflight requires a matching journaled pilot and O4 allowance, filters the constructed environment, repeats identity inspection, checks session ownership/configuration and prepares the schema/context. A refusal creates an owner notice and consumes no turn. Context/identity are captured per run; `launch.prepare` durably reserves the turn before `spawn`. New fault boundary `launch.reserved` tests the reservation/spawn crash gap. Launch errors consume the reservation. An unscoped planning refusal disables that worker until explicit recovery, preventing an idle probe loop.

Provider invocation uses the implemented builders with `promptTransport:'stdin'`, pipes and closes input, and applies the existing output and wall-time limits/process-group cleanup. Bootstrap `kind:'fake'` keeps its original protocol; fake marker strings are **not interpreted by provider adapters**. Provider results go through their normalizers before task transitions. Permission-denial structures are preserved in sanitized owner notices. Unknown provider failures remain bounded failures with no model/provider fallback; no new undocumented K9 message classifier was invented.

Sessions are persisted only from successfully validated normalized results. They include exact provider/goal/version/task/attempt/generation scope, worktree, CLI version, model and configuration fingerprint. Same-scope turns resume the recorded UUID across restart; different attempts get fresh sessions. A returned ID already owned by another scope, a changed ID during resume, or changed launcher configuration is refused. `state.sessionOwners` retains UUID ownership even after an attempt ends. Malformed/partial envelopes never establish a reusable session. CLI-native session stores remain owned by the installed CLI and are not copied or edited.

### Sanitized evidence boundary

Provider stdout/stderr are bounded in memory and sanitized **before** writing `logs/<run>/result.json` or passing results to the reducer. Complete JSON/JSONL envelopes and nested worker-result JSON strings are traversed, credential-bearing fields and recognizable/known token values are redacted, and unparseable credential-bearing diagnostic lines are omitted. Output records retain byte counts and timeout/overflow flags. Raw buffers are cleared after sanitization; no raw companion log is written. Error text from failed capability probes is replaced with fixed refusal codes. This is not a general promise to recognize arbitrary private prose; source/input files outside this evidence boundary and CLI-managed session files are not rewritten by the supervisor.

### Fixture-mode end-to-end configuration

```js
createSupervisor({ root, clock, processStatus, fault,
  adapters: { codex: {kind:'codex',command:root+'/codex-cli.mjs',model:'fixture-model',timeoutMs:1000,maxOutputBytes:1048576} },
  launcher: {
    mode:'fixture', environment:{HOME:testHome,PATH:process.env.PATH},
    probe: async ({provider,command,root,worktree,environment}) => ({
      provider,command,root,worktree,uid:process.getuid(),version:'fixture-1',
      model:'fixture-model',configuredModel:'fixture-model',authMode:'subscription',
      configFingerprint:'a'.repeat(64),evidence:['fixture:scenario']
    }),
    fixtureEnv: {codex:{DM_FAKE_CLI_FIXTURE:root+'/fixture.json',
      DM_FAKE_CLI_TURN_FILE:root+'/turn-index',DM_FAKE_CLI_DUMP:root+'/dump'}}
  }
});
```

Fixture root must resolve beneath the system temporary directory. Commands must resolve to executable `.mjs` scripts with shebangs beneath that root; fixture paths must stay contained. No real installed executable is accepted as a fixture command. The three displayed fixture environment keys are the only extras allowed. This is a trusted test seam, not a sandbox for hostile JavaScript. Every resulting identity remains labelled `fixture`. Tests must first set a goal and select its pilot; constructor fake defaults alone cannot authorize provider-shaped turns. Plain disposable attempt directories remain acceptable **only** for this fixture pipeline, pending RA2.

### Production inspection and gate

`inspectLauncher(config,{clock})` now supports `mode:'production'` through built-in `productionProbe`; passing an injected `probe` in production is rejected. Production config uses `{provider,command,root,worktree,model,environment,mode:'production'}`. `s.inspectLauncher` journals sanitized results as before. `productionProbe(config,{run})` exposes a pure test seam for command results, but the production entry point never accepts that override.

`runProbe` invokes only `--version` and provider auth-status commands using the same filtered environment/worktree as the future worker. It bounds time/output, does not send prompts, does not call login/logout, and never reads credential files or copies Keychain items. The executable content, inspected noncredential settings and environment contribute to the configuration fingerprint. Codex requires ChatGPT login status; Claude requires logged-in first-party OAuth plus recognized subscription metadata. Missing/ambiguous status refuses with `AUTH_UNCERTAIN`; unknown models refuse with `MODEL_UNRESOLVED`. The operator-supplied model must equal the inspected configured model.

The supported production configuration subset is intentionally conservative: Codex accepts an explicit top-level model/reasoning setting and project trust entries, with custom profiles/providers/extensions/project configuration and managed configuration refused. Claude accepts explicit full model IDs and a small allowlist of user/project settings; provider/environment/helpers, unknown settings and managed settings refuse. This does **not** claim compatibility with arbitrary existing CLI customization or verification of server-side extra-usage settings. Actual launcher inspection under the intended normal macOS user session still supplies live capability evidence before Pilot 1; any refusal is a concrete configuration/probe result to review, not permission to silently strip settings or change models.

Supply a deliberately constructed nonsecret environment rather than forwarding the full shell. Presence of even an unrelated `*_API_KEY` in the supplied environment deliberately refuses launch. Do not alter HOME to manufacture authentication, weaken the filter, enable API fallback, or bypass the user's sandbox. The normal OS user session provides Keychain access; no environment flag grants it.

After production identity inspection, RA1 deliberately returns `RA2_REQUIRED` before reservation/spawn. No `ready` flag or forged fixture identity bypasses this code path. RA2 must replace that refusal with reviewed checks of actual task worktree identity, cooperative pause and mailbox checkpoints; until then the real repository supervisor must not be started for model work.

CLI behavior references: installed help recorded in the earlier interface; [OpenAI non-interactive execution](https://learn.chatgpt.com/docs/non-interactive-mode); [Claude programmatic execution](https://code.claude.com/docs/en/headless), checked 2026-09-18. Claude documents stdin input and warns that bare mode does not use subscription/Keychain login; this adapter does not enable bare mode. Versioned captured quota/login failures for K9 remain outstanding; current web documentation is not falsely labelled an installed-CLI capture.

### Review/verification handoff

Author pipeline regressions: `node --test tools/coordination/checks/provider-pipeline.test.mjs`. They exercise actual local fake subprocesses for both providers, stdin, restart/resume, scope collisions, changed identity, secret output, permission evidence, timeout, reservation crashes, bounded probes, configuration rejection and the production RA2 gate. These supplement Claude's independent suite; they do not replace its Tier A review or live authentication evidence. The independent test branch should extend L/K to exercise this integrated fixture path and keep K9 explicit.

## RA1 review fixes and RF1 transport decision — 2026-09-19

- **RF7:** recovery explicitly skips a parked, never-launched claim with no failed/revision disposition; it does not probe a nonexistent process. Actual failed/revision attempts still reconcile, with both task and worker run references guarded. Worker quarantine is cleared only for a matching real run. No parallel `launchRefused` state flag is needed. Repeated ticks and restart after pre-reservation refusal preserve zero usage and the blocked task.
- **RF3:** provider kinds require explicit positive integer `timeoutMs` and `maxOutputBytes` at construction (`PROVIDER_LIMITS` if missing/invalid). Node timer range caps timeout at 2147483647 ms. Only bootstrap `kind:'fake'` retains fallback limits. Real values must be selected from capability evidence; this change does not assert that a particular timeout suits all work.
- **RF2:** `buildPrompt(context)` in `adapters/common.mjs` separates fixed coordinator instructions, a schema block and `UNTRUSTED_CONTEXT_JSON`. Angle brackets in JSON data are escaped so supplied text cannot terminate a section; data roundtrips unchanged through JSON parsing. Task text/messages/decisions are explicitly identified as data with no authority to change policy or permissions. This is prompt hygiene, not a guarantee against model prompt injection; deterministic request/scope/permission validation remains necessary. The current prompt no longer tells provider workers to write to the coordination CLI.
- **RF4 clarification:** optional known-value redaction uses the **raw supplied** `launcher.environment`, not the filtered child environment. For example, a supplied unrelated `GITHUB_TOKEN` is omitted from the child but its value can still be scrubbed from output in memory. A constructed environment will normally make this list empty; structural/pattern redaction remains active regardless. No credential probe reads were added. Variable/comment names now make that distinction explicit.
- **RF5:** preflight owner-request IDs include the refusal code, preserving earlier distinct reasons for a worker/task rather than overwriting them. Planning refusals still mark the worker unavailable until explicit recovery.
- **RF6:** keep K9 open. No logout, credential manipulation or deliberate quota exhaustion to manufacture fixtures. Sanitized evidence is parse-equivalent JSON/JSONL; serialization and whitespace may differ from the original bytes.

### RF1: stdout-carried requests for both providers (RA2, not yet implemented)

Choose one transport for both CLIs: worker requests travel in the structured final stdout envelope; the supervisor validates them, writes the canonical journal/mailbox and returns receipts in the next context pack. No worker needs write permission to the supervisor runtime or canonical mailbox. Files remain the durable coordination channel; stdout is the worker-to-supervisor ingress, not a second durable mailbox.

RA2 must add a versioned request-bearing envelope (the current worker schema is deliberately unchanged in this fix), bounded request batches, stable request IDs, exact retry semantics and durable receipts. Supervisor stamps provider/goal/version/attempt identity, validates each allowlisted operation and any explicitly assigned review target, and rejects owner-only operations or executable instructions embedded in messages. Unvalidated or wrong-scope output cannot trigger mutations. Checkpoint/crash recovery must apply each accepted request once and preserve receipts. `messages_written` alone never authorizes an operation or proves delivery.

Operations that need a response before work (especially acquiring a shared resource lock) require a yield: request the operation, receive the supervisor receipt next turn, then act. The worker must not speculate that a lock/request succeeded. These extra turns count against O4; no implicit budget expansion. Structured result output is the sole provider transport—no outside-worktree CLI write fallback.

Transport removes the shared-directory permission gap, **not** ordinary tool permissions. The RA2 preflight gate must additionally verify the actual installed CLI's effective permissions for (a) reads/edits in the assigned Git worktree and (b) each required check command. In particular, Claude `dontAsk` needs inspected allow rules; Codex needs a verified writable worktree and check-command access. Missing permissions name the exact operation/path/rule and refuse before reservation; no automatic weakening, guessed writable roots or hidden allowlist edits. RA2 must test transport receipts/replay and permission denials under the real launch configuration before Pilot 1; fixture proof alone is not live capability evidence.

Proposed RA2 allocation extension for Claude to acknowledge: Codex may change `tools/coordination/adapters/{common,codex,claude}.mjs` for the versioned envelope in addition to the already allocated supervisor/launcher/state/coord/worktree/checkpoint/mailbox modules; Claude owns new `tests/coordination/transport.test.mjs`, changes to both strict CLI fakes and the associated scenario specs. All production turns remain behind `RA2_REQUIRED` until transport and tool-permission preflight join the existing worktree/pause/mailbox checks.
