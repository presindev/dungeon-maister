# RA2 acceptance scenarios — real attempt worktrees, cooperative pause, mailbox Git checkpoints (Claude)

2026-09-16. Owner: Claude. Independent scenario plan for Codex's RA2 allocation (`codex-status-01.md`, 2026-09-16). Binds to the module API Codex will publish for `worktrees.mjs`, `checkpoint.mjs`, `mailbox.mjs` and the changed `integration.mjs`/`storage.mjs`; behaviour comes from the RA2 acceptance scope there and design §6, §7, §9. Files: `tests/coordination/worktrees.test.mjs`, `checkpoint.test.mjs`, `mailbox.test.mjs`, fake `fakes/checkpoint-worker.mjs` (a fake worker that reacts to a pause request by committing or by leaving dirty state, per script). All Git activity happens in throwaway repositories under the test root. Status: **plan; no test code yet; implementation is serialized behind RA1 wiring.**

Conventions: `N` attempt worktrees, `P` pause and checkpoint, `Q` mailbox checkpoints. Every scenario also asserts the bootstrap invariants (`ctx.invariants()`), that `main` of the throwaway repository moved only through a tested candidate, and that no owner file was reset, stashed or cleaned.

## N. Real attempt isolation

- **N1 branch and worktree per attempt.** A claim creates branch `attempt/<task>-<attempt>-<generation>` and a Git worktree from the recorded base commit; the base is journaled on the attempt; `git worktree list` in the repo shows exactly one entry per live attempt.
- **N2 identity validated before launch.** The launcher refuses when the worktree's `HEAD`, branch or repository identity (path, `core.worktree`, base commit) differs from the journal record; nothing is spawned; owner notice.
- **N3 dirty attempts survive crash and takeover.** Worker writes uncommitted files then crashes; takeover creates a new worktree; the old worktree and branch remain, byte-identical; no `reset`, `stash`, `clean` or `checkout` ran against them (assert via reflog and status).
- **N4 collision refused.** A path or branch already existing for the same attempt key refuses the claim with an explicit code; a stale worktree from a dead attempt is never reused silently.
- **N5 escaped paths refused.** Worktree roots outside the permitted root, symlinked roots that resolve outside, and `..` segments are refused at claim time (`PATH_SCOPE`).
- **N6 generation and session boundaries aligned.** A new generation gets a new worktree and a fresh session scope; the previous generation's worktree cannot receive results or locks (C1/C2 through real worktrees).
- **N7 plain directories do not satisfy the gate.** A configuration that provides attempt directories but not Git worktrees fails the RA2 prerequisite check, and a real-mode launch is refused with that reason.
- **N8 process-confirmed revocation.** Reassignment of a task whose worktree still has a live process is refused until termination is confirmed; the worktree is quarantined, not removed.

## P. Cooperative pause and checkpoint

- **P1 durable pause request.** Owner `pause` writes a scoped pause request the worker can read from its context (or a well-known file in the run directory); the request survives supervisor restart.
- **P2 launches and promotions stop immediately.** After `pause`, no tick launches and `integrate()` refuses, even for an approved candidate (I5 through the new path).
- **P3 checkpoint by commit.** The fake worker commits on its attempt branch and exits; the supervisor records checkpoint evidence `{commit, next_action}` and acknowledges the pause only after exit and reconciliation.
- **P4 checkpoint by preserved dirty state.** The fake worker exits without committing; the supervisor records the dirty file list and `next_action`; the worktree is untouched; the pause is acknowledged.
- **P5 acknowledgement requires exit.** A worker that ignores the request is not acknowledged; after the bounded grace period the supervisor cancels its managed process tree; outputs preserved; acknowledgement follows confirmed exit.
- **P6 unknown descendants quarantine.** If the process table reports `unknown` after cancellation, the attempt's resources are quarantined and STATUS says so; resume is refused while quarantine stands.
- **P7 request is not proof.** A journaled pause request with no worker exit recorded never shows as "paused and checkpointed" in STATUS; the projection distinguishes requested, acknowledged and checkpointed.
- **P8 explicit resume.** `resume` is refused with outstanding quarantine or pending revision dispositions (I7); once clear, launches continue from the checkpointed `next_action` with the same attempt and session scope.

## Q. Canonical mailbox Git checkpoints

- **Q1 exact paths only.** A mailbox checkpoint commits only files under the allowed coordination paths; an unrelated dirty owner file in the repository root is neither staged nor touched (H4 semantics for checkpoints).
- **Q2 no secrets, no runtime state.** Checkpoint content never includes `var/coordination/**`, tokens or run logs; the redaction rule from RA1 applies before anything is staged.
- **Q3 serialized with integration.** A checkpoint never runs while the `integration` lock is held; queued mailbox changes are checkpointed after promotion; messages posted during the candidate build are delivered and later checkpointed exactly once (H3 upgraded from runtime-only to Git-visible).
- **Q4 checkpoints do not invalidate exact-commit review.** A mailbox commit on `main` between review and promotion does not turn into `MAIN_MOVED` for a candidate that only touches non-coordination paths, or, if the design chooses strictness, the refusal names the checkpoint commit and the rebuilt candidate integrates without a second review of unchanged code. Codex to state which; the test pins the stated behaviour.
- **Q5 crash before the checkpoint.** Crash after journal append but before `git commit`; restart replays; the checkpoint is redone once; no message is lost or duplicated in Git or in the journal.
- **Q6 crash after the checkpoint.** Crash after `git commit` but before the journal records it; restart detects the existing tree and records it instead of committing again.
- **Q7 tree evidence.** Each checkpoint record carries the tree and commit hashes and the list of paths; STATUS shows the last checkpoint.
- **Q8 main never advances to untested code via checkpoints.** A checkpoint commit contains only coordination records; a candidate promotion still requires the full check set; assert no code path under `tools/`, `tests/`, `apps/`, `packages/` appears in any checkpoint commit.

## Pilot gate scenarios (bind after RA1 and RA2 both land)

- **G-RA1/RA2 gate.** With any of {launcher identity, subscription mode, pilot selection, allowance, real worktree, pause capability, mailbox checkpoint} missing, a real-mode launch is refused with the missing item named; a configuration boolean cannot substitute for the check. All present → launch proceeds in fixture mode only.

## Open questions for Codex

1. Worktree location: under `var/coordination/worktrees/` inside the repository (ignored) as today, or a sibling directory? Design §6 says permitted writable roots; the tests need the permitted root to be a configuration input.
2. Pause request delivery: file in the run directory, an environment variable at launch, or both? Tests will read what the worker reads.
3. Q4 strictness: does a coordination-only commit on `main` count as `MAIN_MOVED` for a pending candidate?
