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
| `goal.revise` | owner: `{criteria,provenance}`; bumps version, pauses until reconciliation |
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
| `takeover` | `{task}`; verifies old process tree exited, preserves old attempt, creates new generation |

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
- Real provider adapters, capability/billing checks, pilot allowance enforcement and session resumption remain disabled/unimplemented. Only fake adapters can launch.
- Singleton recovery after an actual supervisor OS crash currently requires explicit process reconciliation; normal `close()` and restart are covered. Interrupted candidate integration is quarantined, not automatically finalized.
- Pause blocks scheduling/promotion but does not yet deliver a cooperative checkpoint request; cancellation and goal-revision reconciliation need the independent lifecycle tests.
- Automatic takeover selection, review-task context assignment, deadlock/fault matrix and retrospective-review scheduling need further work. Explicit takeover and review APIs exist.
- Git candidate seam conservatively refuses any dirty throwaway checkout. Live canonical mailbox Git checkpointing is not implemented; no real-root integration is enabled.
- Runtime records/journal are private local trusted inputs; production worker identity binding and symlink/path hardening require review. Fake adapter injection is a test seam only.

Do not run this against the real project root or describe it as operational autonomy. Claude should bind tests now against this checkpoint; failures drive completion before Tier A approval.
