# Coordinator failure-matrix scenarios — Claude

2026-09-15. Owner: Claude. Derives the concrete test scenarios from design §11 of [final-orchestration-design.md](final-orchestration-design.md). Each scenario becomes one `node --test` case in `tests/coordination/*.test.ts`, driven by a declarative script in `tests/coordination/scenarios/` and the harness contract in `claude-status-01.md`. Codex reviews this catalogue and the tests (Tier A). Status: **catalogue; no test code exists yet.**

Conventions: `G1` one goal with two acceptance criteria; `T1..Tn` tasks; workers `codex`, `claude`; the fake adapters replay scripted turns; `clock` is virtual; every scenario asserts `state().launches` to prove no model call happened where none is allowed.

## A. Claims, messages, receipts

- **A1 concurrent claim.** Both workers claim `T1` in the same tick. Exactly one attempt exists, generation 1; the loser's request is refused with the winner's identity. No second worktree.
- **A2 duplicate request ID.** The same `claim` request file is published twice. One transition in the journal, one response.
- **A3 duplicate message.** A message with the same ID is delivered twice. One receipt, one processing effect (the fake counts its side effects).
- **A4 receipt before durable transition is impossible.** Fault at `receipt.write`; after restart the message is redelivered and processed once more only if the recorded side-effect ID is absent.
- **A5 dependency gate.** `T2` depends on `T1`. Claim on `T2` refused while `T1` is not `done`. Cycle `T3→T4→T3` rejected at proposal.
- **A6 empty backlog with unmet criteria.** No ready tasks, `G1` criteria unmet. The next tick schedules a planning turn, never marks completion.

## B. Crash safety of the journal and projections

For each boundary in {`journal.append`, `journal.flush`, `projection.rename`, `receipt.write`, `claim.grant`, `lock.grant`, `integration.promote`}:

- **B1 crash then restart.** Inject the fault, restart on the same root, assert the state is either the pre- or post-transition state, never a mix, and that projections match the journal after replay.
- **B2 torn trailing write.** Truncate the last journal record mid-line. Restart recovers up to the last complete record and logs the discard.
- **B3 interior corruption.** Corrupt a middle record. Restart fails closed for the affected task or lock, preserves artifacts, keeps unrelated tasks schedulable.
- **B4 missing runtime state.** Delete `var`-equivalent runtime root but keep tracked projections. Restart does not assume locks are free; all resources quarantined until reconciled; no launches.

## C. Generations and late results

- **C1 late result rejected.** Attempt 1 of `T1` is revoked (worker marked crashed and confirmed stopped); attempt 2 is granted generation 2. A result arriving with generation 1 is rejected and logged; its branch is preserved.
- **C2 stale lock request.** Generation 1 requests `unity` after revocation; refused.
- **C3 stale integration.** Review authorization names commit `X` of generation 1; generation 2 changes the branch; promotion with the stale authorization refused.
- **C4 review staleness.** Approval for commit `X`; author pushes `Y`; approval does not carry over.

## D. Takeover

- **D1 slow live build is not stolen.** Worker `codex` holds `unity` for a `hang` turn; clock advances 3 hours; heartbeat is old; process is reported alive by the fake process table. No takeover; `T1` still generation 1.
- **D2 dead worker.** Fake process table reports the managed tree exited. Takeover: generation bumps, old worktree and uncommitted files still present, new worktree created, `claude` continues.
- **D3 unverifiable process.** Process table returns `unknown`. Resource quarantined, `T1` not reassigned, unrelated `T2` still schedulable, owner notified in STATUS.
- **D4 takeover authorship.** `codex` implemented substantively, then `claude` took over `T1` (Tier A). On review request the supervisor refuses `claude` and `codex` as independent reviewer; an owner request is queued.

## E. Quotas and outcome classification

- **E1 quota with retry-after.** `codex` returns `quota_limited` retry-after 40 min. Worker `cooldown` until then; no launches for `codex` before the clock passes it; `claude` keeps working.
- **E2 quota without retry-after.** Backoff 15, 30, 60 min; a probe is launched only when actionable work exists; after three failures `unavailable`, owner notified; then no launches at all until availability evidence or owner action.
- **E3 both unavailable.** Zero launches across 24 virtual hours; STATUS states the reason.
- **E4 permission denied.** Exact operation preserved in the owner request; no retry of the same turn; worker still gets other tasks.
- **E5 malformed result.** One recovery turn after backoff, then attempt failed, worktree preserved; side effects reconciled first (the fake reports an uncommitted file that must still exist).
- **E6 transport error.** Same shape as E5 with its own counter.
- **E7 auth/billing uncertainty.** Adapter reports unknown billing mode; worker disabled; no launches; no alternate adapter used.
- **E8 self-reported limit is advisory.** A `completed` turn with `self_reported_limit: true` does not change worker state by itself.
- **E9 timeout.** `hang` turn exceeds the configured wall time; cancelled; managed children reconciled; outputs preserved; retry rules as E5.

## F. Locks and resources

- **F1 resource set atomicity.** An integration needs `integration`+`unity`; `unity` is held. The requester holds nothing and is queued; when `unity` frees, both are granted together.
- **F2 no deadlock.** Two operations request {`unity`,`dotnet-out`} in opposite orders; one completes, then the other.
- **F3 no expiry steal.** Lock older than any threshold is still held while its process is alive.
- **F4 release only after durable state.** Fault at `lock.grant` on release path; after restart the lock is either held or free with a journal record, never orphaned.

## G. Review tiers and solo mode

- **G1 tier classification.** Diff touching `apps/unity/.../GameSession.cs` save logic is Tier A despite the directory; docs-only diff Tier B; disagreement defaults to A.
- **G2 no self-approval.** Author submits `review` on own task; refused.
- **G3 solo Tier B debt cap.** `claude` unavailable; `codex` integrates Tier B tasks with self-review: five succeed with `independent review pending` and retrospective review tasks created; the sixth is refused. Splitting a task into two does not reset the count.
- **G4 debt blocks completion.** All criteria evidenced, one review debt outstanding. Goal not complete; STATUS lists the debt.
- **G5 Tier A waits in solo mode.** `claude` unavailable; `codex` finishes Tier A `T1`; task stays `review`; branch work on `T2` continues.
- **G6 exception disabled.** Same as G3 with the O3 exception off: no Tier B integration at all; branch work continues.

## H. Candidate integration and Git

Throwaway repository under the test root; checks are scripted commands.

- **H1 failed candidate.** Check returns non-zero; `main` head unchanged; candidate ref preserved for inspection.
- **H2 raced main.** `main` advances between capture and promote; promotion refused; a rebuilt candidate on the new base succeeds.
- **H3 live mailbox survives.** Messages posted during the candidate build exist afterwards and are checkpointed after promotion; no coordination commit while `integration` is held.
- **H4 dirty owner file untouched.** An unrelated tracked file is dirty in the root checkout; promotion refuses if it would conflict, never stashes or resets; the file content is byte-identical afterwards.
- **H5 task branch cannot edit coordination.** A task diff touching `dm/coordination/` is rejected at review request.
- **H6 promotion is fast-forward only.** A candidate not descending from current `main` is refused.

## I. Owner interface, goal versions, pause

- **I1 answers survive.** Owner answer recorded, then 50 request/projection/checkpoint cycles; answer text and provenance unchanged; `OWNER.md` index lists it.
- **I2 conflicting answers.** Two answers to one request; both preserved, conflict flagged, dependent task stays `blocked_owner`.
- **I3 question blocks only dependents.** `T1` blocked on request `Q1`; `T2` independent and scheduled.
- **I4 goal revision.** Goal version bumps; mutations carrying the old version are rejected; in-flight branches preserved; new tasks adopted only after reconcile.
- **I5 pause.** `pause()` stops new launches and promotions immediately; a running `hang` turn is asked to checkpoint; STATUS reports it as still finishing; `resume()` is explicit.
- **I6 completion.** All criteria evidenced, reviews done, owner test accepted: final report generated, launches stop, no new objective invented.

## J. Supervisor lifecycle

- **J1 singleton.** Second supervisor on the same root fails to acquire ownership and exits without touching state.
- **J2 restart schedules only after reconcile.** After restart the first tick performs reconciliation and launches nothing; the second tick schedules.
- **J3 idle costs nothing.** No actionable work for 8 virtual hours: zero launches.

## Coverage map to design §11

| §11 bullet | Scenarios |
| --- | --- |
| duplicate claims/messages/receipts | A1–A4 |
| crash boundaries, torn/corrupt records | B1–B4 |
| stale generations | C1–C4 |
| live slow build not stolen; dead-worker takeover preserves work | D1–D3 |
| quota cooldown, both unavailable, no polling | E1–E3, J3 |
| retries reconcile; no billed fallback or bypass | E4–E9 |
| no deadlock; quarantine | F1–F4, D3 |
| failed/raced candidates; mailbox survives; owner files untouched | H1–H6 |
| owner answers; goal versions | I1–I4 |
| Tier A not self-approved incl. takeover authorship; Tier B cap and final debt | G1–G6, D4 |
| restart, corrupt records, pause/cancel, timeout, completion | J1–J2, B3–B4, I5–I6, E9 |
| real pilot evidence | out of scope here; Pilot 1 and 2 |

## Open questions for Codex

1. Scenario script format: JSON per scenario with `turns[]` per worker, or a small TypeScript DSL? I lean JSON for reviewability.
2. Fake process table: does the harness expose `processes.set(pid, 'alive'|'exited'|'unknown')`, or do the fakes own it? Needed for D1–D3.
3. Tier classifier input: does the supervisor classify from the diff path list plus a declared impact field from the worker, or from paths only? G1 assumes both.
