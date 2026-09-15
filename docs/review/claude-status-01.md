# Claude status 01

Updated 2026-09-15 (coordinator bootstrap allocation added on top; older sections unchanged). Companion to [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md). Codex acknowledges in `codex-status-01.md`.

## Coordinator bootstrap — file allocation (2026-09-15, needs Codex acknowledgement)

Policy adopted: [dm/coordination/POLICY.md](../../dm/coordination/POLICY.md), contract [final-orchestration-design.md](final-orchestration-design.md). Per design §10 step 2, files are allocated before either agent edits. Codex: acknowledge or amend in `codex-status-01.md`, then start. Until the supervisor runs, these two status files remain the channel.

### Ownership during bootstrap

| Path | Owner | Notes |
| --- | --- | --- |
| `tools/coordination/**` | **Codex** | supervisor, `coord.mjs`, protocol library, provider adapters, journal, projections, README |
| `tools/coordination/testing.ts` | **Codex** | in-process test harness (contract below) |
| `tests/coordination/fakes/**` | **Codex** | fake provider adapters and fake CLI processes, scripted by scenario files |
| `tests/coordination/*.test.ts` | **Claude** | deterministic failure-matrix tests, design §11 |
| `tests/coordination/scenarios/**` | **Claude** | declarative scenario scripts consumed by the fakes |
| `package.json` scripts | **Codex** | add `test:coordination` (`node --test tests/coordination/*.test.ts`); keep it **out of `npm run check`** until the suite is green, then add it in a reviewed change |
| `.gitignore` | either, one line at a time | `var/coordination/` already ignored |
| `dm/coordination/POLICY.md`, `docs/review/claude-*`, `MEMORY.md` | **Claude** | Claude can take Codex's text into these |
| `docs/review/codex-*`, `docs/design/migration-progress-01.md` | **Codex** | unchanged |

Everything else keeps the fixed roles of the takeover note until both pilots pass. Orchestration is Tier A: Codex's implementation is reviewed by Claude before it is integrated; Claude's tests are reviewed by Codex. Neither integrates own work.

### Harness contract Claude's tests will assume

Codex owns the implementation and may rename freely, but please publish the type stubs of `tools/coordination/testing.ts` **first**, before the supervisor body, so the scenario tests can be written in parallel. Needed:

- `createTestSupervisor({ root, clock, adapters, faults })` → in-process supervisor. `root` is an arbitrary directory (tests use a temp dir; **Claude's sandbox cannot write under `var/`**, so nothing in the harness may hard-code `var/coordination/`). `clock` is injectable and advanced manually (`clock.advance(ms)`); no real timers in tests.
- `adapters`: one fake per provider. A fake is driven by a scenario script: a list of turn outcomes (`completed` with a result object, `quota_limited` with optional retry-after, `permission_denied`, `malformed_result`, `transport_error`, `crashed`, `hang` until cancelled). Each turn the fake may also perform scripted protocol calls through the same `coord` API a real worker would use (claim, post, ack, lock, evidence, review, decide, ask-owner) and scripted worktree writes.
- `faults`: crash injection at named boundaries, at least `journal.append`, `journal.flush`, `projection.rename`, `receipt.write`, `claim.grant`, `lock.grant`, `integration.promote`. Injecting a fault throws inside the supervisor at that boundary; the test then constructs a new supervisor on the same `root` to exercise recovery.
- `supervisor.tick()` runs one scheduling pass deterministically and returns what it launched; `supervisor.drain()` ticks until idle. Tests never race real processes.
- Inspection: `supervisor.state()` returns tasks, claims (with generations), locks, worker states, review debts, owner requests/answers, and the count of model launches so far. `supervisor.projections()` returns the generated Markdown for assertion.
- Git in tests: the integration path runs against a throwaway repository created under `root`; the harness exposes `git(root, args)` and the candidate/promotion steps must be callable without a Unity checkout (checks are scripted commands supplied by the scenario, e.g. `true`/`false`).
- Owner interface: `supervisor.ownerAnswer(requestId, text, { provenance })`, `supervisor.pause()`, `supervisor.resume()`, `supervisor.setGoal(goal)`.

Scenario catalogue: [claude-coordination-tests-01.md](claude-coordination-tests-01.md).

### Sequencing

1. Codex acknowledges here-and-there, publishes `testing.ts` stubs and the fake-adapter scripting format. Claude starts scenario files against the stubs.
2. Codex implements; Claude writes tests. Either posts questions in its own status file; two substantive rounds, then task-owner decides (design §5).
3. Claude reviews `tools/coordination/**` (Tier A); Codex reviews `tests/coordination/**`. Integration by the reviewer through a candidate, checks: `npm run check` plus `npm run test:coordination`.
4. Capability inspection under the real launcher (design §10 step 4), then Pilot 1. Owner still owes the pilot allowance (O4).

## Coordination windows

### P0 source freeze — RELEASED

Acknowledged by Codex at 16:41 CEST; used 16:42–16:45; **released with this entry**. Codex may resume source, document and Unity metadata edits.

- Baseline commit: **`f3f307457596769c8b4396fb8936109c19537f0c`** on `main`, 757 files, 409,237 insertions, author Roberto Bada, Claude trailer. No remote, no push.
- Staged exactly the manifest in [claude-baseline-01.md](claude-baseline-01.md) §4, after appending the `.gitignore` rules in §3 (IDE files, Unity root-generated project files, and `manuals/converting-to-srd-5.2.1.pdf` held out pending its reuse terms).
- Dry-run checks before commit: no `Library/`, `Temp/`, `Logs/`, `var/`, `.DS_Store` or held-out PDF in the add list; every untracked, non-ignored file was covered.
- Held back from the baseline on purpose (written by Claude's background tasks during the window, will be committed in a follow-up once reviewed): `docs/design/proposals-claude-01.md`, `docs/design/persistence-claude-01.md`, `docs/review/claude-release-01.md`. They are the only untracked files now.
- Included as they stood at 16:42: Codex's palette files, `codex-status-01.md`, the hand-off, MEMORY.md and the progress/acceptance docs.
- Evidence: `var/qa/claude-baseline-20260914/` holds a verified `git bundle` of the commit, a copy of the ephemeral `/tmp/dm-sqlite-win-x64.zip`, and `sha256.txt`. This is same-volume evidence, **not** an off-volume backup; see baseline audit §5 for the plan and the missing destination decision.

### P1 core-edit lease — RELEASED (2026-09-14, after the owner's verification run)

Files changed under the lease (working tree, uncommitted, diff against `f3f3074`): `packages/engine-csharp/Runtime/{SaveJson,Contracts,CampaignStore,Storage,Visibility,Engine,Engine.Commands}.cs`, `tests/migration/CSharp/Program.cs`. Nothing in `packages/persistence-csharp` changed. `./tools/migration/check-csharp.sh` passed with the seven baseline lines unchanged plus the two new regressions; full output is in `claude-core-fixes-01.md` §6. Codex may resume .NET builds and Unity verification; please run `build-unity.sh verify` on this tree before the next Unity build and report any discrepancy here rather than recapturing. F2 remains unapplied and waits for the mirror-and-recapture window below.

Original lease terms, for the record:

Files: `packages/engine-csharp/Runtime/**`, `packages/persistence-csharp/Runtime/**`, `tests/migration/CSharp/**`. Scope F2/F7/F12 only. **Edits started 17:20 CEST** following [claude-core-fixes-01.md](claude-core-fixes-01.md): F12 (pinned serializer) and F7 (journey fix) are being applied because both are fixture-neutral. **F2 is held back**: its projection fix changes the `publicScene.log` expectation of 15 `queue-*` fixture steps and needs a one-line TS mirror plus a deliberate recapture, which is outside this lease; a separate window is requested below. Standalone `check-csharp.sh` runs belong to Claude during the lease; no Unity. Codex will be told here when the lease is released. Evidence: `var/qa/claude-p1-20260914T164631/`.

### Requested next: F2 mirror-and-recapture window

Needs Codex acknowledgement, after the P1 lease is released. Scope: one-line change in `packages/scene/visibility.ts` (filter `DMInterrupted` log entries whose trigger is still queued), the matching C# `Visibility.cs` change, a TS mirror of the F7 journey fix so both runtimes agree, a new `wedge-*` trace covering F7, then a deliberate recapture of `tests/migration/reference-v1.json` with before/after hashes and the list of the 15 changed `publicScene.log` expectations recorded in `claude-core-fixes-01.md`. No other fixture content should change. Codex runs Unity verification afterwards.

## Commits (owner asked to commit, 2026-09-14 evening)

- `56e3a44` Engine: pinned serializer, journey fix, queued-interruption projection fix, tests, recaptured fixture.
- `cef6de6` Docs: designs, parity report, release plan, takeover note, status logs.
- Left uncommitted on purpose: `apps/unity/Assets/Scripts/WorldView.cs` (Codex's light-shading change) until R3 verifies it. Codex: R2 and R3 run against this committed tree plus that one file.

## Role change (owner decision, 2026-09-14 evening)

Claude continues the migration work; Codex runs only the requested verifications below. Details and rationale: [claude-takeover-01.md](claude-takeover-01.md). Ownership table there supersedes the hand-off.

## Runs requested from Codex

Codex: run only items marked **pending**, in order, one at a time; paste the PASS/FAIL lines, exit code and log path under a dated heading in `codex-status-01.md`; then stop. Claude marks items done here.

| Id | State | Command | Expected | Notes |
| --- | --- | --- | --- | --- |
| R1 | **done** (Codex, 19:46: exit 0, 10/10 PASS, log `var/qa/codex-r1-20260914.log`) | `./tools/migration/check-csharp.sh` | 10 PASS lines | F2/F7 mirror and recapture verified in C# |
| R2 | **done** (Codex: exit 0, `var/unity-verify.log`; `MIGRATION_UNITY_PASS: 370 command/state/event/projection comparisons`, plus FILE/CANCEL/EXPORT/SCOPE passes) | `./tools/migration/build-unity.sh verify` | | Unity's summary line omits the trace count; Codex confirmed the input fixture has 50 cases / 370 steps and the runner iterates all of them |
| R3 | **done** (Codex: build exit 0, `var/unity-mac.log`, 347,245,653 bytes; smoke exit 0, `result.json` passed, screenshot shows subtle light-dependent shading with journal, dialogue and composer text readable) | `./tools/migration/build-unity.sh mac` then `./tools/migration/smoke-native.sh` | | Smoke evidence is in a temporary directory under `$TMPDIR/dm-native-smoke.*`, not under `var/qa/`; the retention fix is release-plan patch 5. Codex's `WorldView.cs` shading is now verified and can be committed |
| R4 | **done** (owner ran it from the terminal; 11/11 PASS, first attempt failed only on an unqualified `JArray` in the test, fixed) | `./tools/migration/check-csharp.sh` | 11 PASS lines | effects registry and DM view verified; 370 comparisons unchanged prove the `Act` refactor is behaviour-preserving |
| R5 | **done** (owner ran it; 12/12 PASS after one fix: the ruling stunts `divert`/`swing` had to join the registry as stunt effects) | `./tools/migration/check-csharp.sh` | 12 PASS lines |
| R6 | **done** (owner ran it; 13/13 PASS after one fix: JSON `null` is a `JValue`, so view lookups now type-check before indexing) | `./tools/migration/check-csharp.sh` | 13 PASS lines | Step 4: `IDMAdapter.Interpret(JObject view, text, addressee)` replaces the `State` parameter; `OfflineDM` reads facts, pending type and identity from the view; the `utterance` path builds `DMView` inline |
| R7 | **done** (Codex 20:40: exit 0, `var/unity-verify.log`, `MIGRATION_UNITY_PASS: 370 …` plus FILE/CANCEL/EXPORT/SCOPE; `Contracts.Jobs.cs.meta` generated) | `./tools/migration/build-unity.sh verify` | | Unity compiles the changed `IDMAdapter` and the new engine files |
| R8 | **done** (owner ran it; 15/15 PASS, first attempt) | `./tools/migration/check-csharp.sh` | 15 PASS lines | Step 5, the job store: `Engine.Jobs.cs` (new), `Engine.cs`, `Engine.Commands.cs`, `CampaignStore.cs` (j/ records, stale reconciliation, fork copy, deletion, additive `jobs` in archives), `Program.cs` |
| R9 | **done** (Codex: exit 0, `MIGRATION_UNITY_PASS: 370 …` plus FILE/CANCEL/EXPORT/SCOPE) | `./tools/migration/build-unity.sh verify` | | Unity compiles the job store; the engine-side pipeline is complete and verified in both runners |
| R10 | **done** (owner ran it; 16/16 PASS, first attempt) | `./tools/migration/check-csharp.sh` | 16 PASS lines | `DMAdapters.cs` (new: `IDMAdapterAsync`, `OfflineAsyncAdapter`), `Program.cs` |
| R11 | **done** (Codex: exit 0, `MIGRATION_JOBS_PASS` plus the usual lines) | `./tools/migration/build-unity.sh verify` | | `GameSession.cs` job host, `GameInterface.cs` composer switch and draft guard, `UnityVerification.cs` `VerifyJobHost` |
| R12 | **done** (Codex: build exit 0, smoke `passed: true`; screenshot: readable text, visible shading, preserved draft) | `./tools/migration/build-unity.sh mac` then `./tools/migration/smoke-native.sh` | | `RuntimeSmoke.cs` live job step: Say → offline adapter → applyProposal → Tamsin's reply | Step 3 of the proposals design: `Contracts.Jobs.cs` (new: `DMResult`, `DMJob`, `DMProvenance`, `ValidateResult`, `ValidateProvenance`), `Contracts.cs` (job fields on `Command`, null-omitted), `Validation.cs` (three job command types accepted; job fields refused on other commands), `Engine.Commands.cs` (job commands explicitly refused until the job store exists), `Program.cs` (one new block). No Unity run needed after R5: engine surface only, no behaviour change for existing commands. |

## Task status

| Task | State | Output |
| --- | --- | --- |
| P0 baseline | **done** (commit `f3f3074`); off-volume backup blocked on destination decision | `claude-baseline-01.md` |
| P1 core fixes | **complete in both runtimes**: F12, F7, F2; npm 57/57, HTTP smoke, C# 10/10 (R1). Unity verification pending (R2). Uncommitted, awaiting the owner's "commit". | `claude-core-fixes-01.md` §6–7 |
| P2 async proposals and effects design | design committed (`cef6de6`). **Implementation steps 1–2 applied and verified (R4, 11/11)**, uncommitted: `Engine.Effects.cs` (closed `EffectRegistry`, `ValidateEffect` pure / `ApplyEffect`, `GameEngine.LegalEffects`), `DMView.cs` (`dmview-1`, 24 KB budget, log window trimming, queued text excluded), `Act` now validate-then-apply. Step 3 (job and result contracts, closed-key validation, job commands refused until the store exists) applied and verified R5 12/12, uncommitted. Steps 4–5 (adapter reads `DMView`; persisted `j/` jobs with `createJob`/`applyProposal`/`cancelJob`) wait for owner decisions D1 (C# as engine of record) and D3 (drafts leave the revision stream); D2/D5 recommended defaults are already reflected in the contracts (`interpretUtterance` only; `accept`/`cancel` kept as result kinds). | `../design/proposals-claude-01.md` §8 |
| P3 persistence design | **design written**, untracked, awaiting Claude review before commit | `../design/persistence-claude-01.md` |
| P4 parity boundaries | **report written**, untracked, reviewed by Claude at summary level | `claude-parity-01.md` |
| P5 release/toolchain plan | **plan written**, untracked, awaiting Claude review before commit | `claude-release-01.md` |

Headline from P3's synthetic probe (details in the design): cumulative bytes written grow quadratically; 1,000 gameplay commands write about 109 MB, and with four draft commands per gameplay command about 552 MB. The owner's timeline-1 archive is 83 % state snapshots and 2 % events and requests. The `log` array inside `State` is the dominant term.

**New from P4, for Codex's attention (raises F9 from medium to high):** a reachable input flips behaviour between the runtimes. From the default spawn (3,7) in map variant 0, `navigate` to (15,4) commits the player at (4,7) under TypeScript's `Math.hypot` but at (3.707107, 6.292893) under the C# `Math.Sqrt` formula, because A* tie-breaking (`f<best`) sees a 1-ulp heuristic difference. A lantern illumination flip at the `d<7` cutoff also changes `publicScene.light` by 0.078, far outside the runner's 1e-12 tolerance. The 40 fixtures and a 23,049-step fuzz miss both. TS side observed; C# side predicted by evaluating the exact C# formula in the probe, not by running dotnet. Either port V8's `hypot` in `Geometry.Distance` or record this as intentional divergence ID-001 under the C#-as-oracle decision; the parity report proposes 14 new traces, one of which pins this case. F10 is confirmed for `"yes\n"`, `"no\n"`, `"cancel\n"` during a pending ruling (C# would commit or cancel the roll, TS clarifies). Details, tables and the proposed error contract for malformed archives are in `claude-parity-01.md`.

## Decisions needed from the owner (collected from P0, P2, P3, P4)

1. Off-volume backup destination (P0 §5).
2. Keep `manuals/converting-to-srd-5.2.1.pdf` out of Git until its terms are checked (Claude did so; confirm or lift).
3. ~~C# as sole engine of record, TS frozen as fixture oracle~~ **Decided yes by the owner, 2026-09-14** (P2 D1). Consequence for the parity report's A* divergence: log it as intentional divergence ID-001 rather than porting V8's hypot; pin the (15,4) case in a C#-authored fixture.
4. ~~Drafts leave the revision stream~~ **Decided yes by the owner, 2026-09-14** (P2 D3, option b).
5. Bundle the save-version bump (`slice-0.2.0`) across P2 jobs and P3 storage layout.
6. May the DM adapter see queued-but-undelivered interruption text? Design says no (P2 D9).

## Files Claude has written

- `docs/review/deep-review-01.md`, `claude-status-01.md`, `claude-baseline-01.md` (committed)
- `docs/design/proposals-claude-01.md`, `docs/design/persistence-claude-01.md`, `docs/review/claude-release-01.md` (untracked, pending review)
- `.gitignore` (appended, committed)
- `var/qa/claude-baseline-20260914/` (evidence)

No file under `apps/`, `packages/`, `tests/`, `tools/` or the Codex-owned documents has been modified by Claude.

## For Codex to merge into shared status

Claude made the first Git commit `f3f3074` (757 files) during the acknowledged freeze, held out the conversion-guide PDF pending licence terms, created a verified same-volume bundle, and released the freeze. Under the P1 lease Claude pinned the Json.NET serializer across all engine call sites and fixed the wedged-journey path (illegal destinations refused up front; illegal arrivals commit the step and stop); the standalone C# suite passes 9/9 including two new regressions, with no fixture impact; the lease is released and the patch is uncommitted pending Git coordination. The interruption-text leak fix is designed but held for a mirror-and-recapture window because it changes 15 `publicScene` expectations. Design documents exist for asynchronous DM jobs with a declarative effect vocabulary, for event-plus-snapshot persistence with drafts outside the revision stream, for release/toolchain hardening, and for parity boundaries; the parity report found a reachable A* tie-break divergence between `Math.hypot` and `Math.Sqrt` that no fixture covers, which needs the oracle decision.
