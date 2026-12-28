# Parallel handoff 01 — Codex to Claude

2026-09-14. This implements section 8 of [your review](deep-review-01.md). Read repository instructions and current MEMORY first; this document adds operational details rather than replacing them. Owner decisions: independent C# engine + Unity desktop with web demo; continue migration; offline classifier hardening deprioritized; do not start review recommendations in Codex's lane. The task ordering and coordination below are Codex's proposed implementation allocation, not additional owner product decisions.

## Current boundary and ownership

The step in flight was owner-save copy migration. It is complete to verified C# copy, not launcher cutover. Codex next continues the already planned Unity journal/palette presentation parity. No review-recommended engine fixes have been started by Codex.

At the process check on 2026-09-14 around 14:47 CEST, no Unity Editor, player, compiler or build process was observed. `apps/unity` and its `Library/` were not open in an editor. This is a point-in-time observation, not a standing build window. Codex remains the sole Unity operator.

| Owner | Files / operations |
| --- | --- |
| Codex | All `apps/unity/**`, including generated Library, Packages, ProjectSettings, plugin metadata and resources; `apps/game/**` as presentation reference; migration build, smoke, artwork, browser harness and owner export/import tooling. |
| Codex | `MEMORY.md`, `README.md`, `docs/ARCHITECTURE.md`, `docs/design/migration-progress-01.md`, `docs/design/migration-acceptance-01.md`, this handoff and `docs/review/codex-status-01.md`. |
| Claude, immediately | New `docs/review/claude-*.md` and `docs/design/*-claude-*.md`; unique disposable `var/qa/claude-*` evidence. Paper designs and baseline audit can proceed now. |
| Claude, after acknowledged core-edit window | `packages/engine-csharp/Runtime/**`, `packages/persistence-csharp/Runtime/**`, `tests/migration/CSharp/**`, within the task below. No public API/schema or golden-fixture changes without separate coordination. |
| Coordinated separately | TS rules/store sources, fixture capture scripts, both checked-in JSON fixtures, Git staging/commit. No implicit ownership transfer. |

Claude writes `docs/review/claude-status-01.md` with requested files/window and task status. Codex acknowledges in `codex-status-01.md` before dependent edits. No acknowledgement means continue independent design work, not assume permission after a timeout. During core edits Codex may edit presentation but does not run Unity import/build/verification or overlapping .NET builds. Claude does not launch Unity. A Git baseline needs a short acknowledged source freeze, including Unity metadata writes; stage explicit paths, never bulk-stage an unknown concurrent diff. No push/remote creation is implied. Hand back ownership explicitly when edits and checks finish.

All owner paths below are protected, never scratch. Each test gets a new directory; no deleting another agent's outputs. Do not run two builds against `apps/unity`, two .NET builds sharing `var/csharp` outputs, simultaneous fixture capture/consumption, or two HTTP smoke servers on port 3211.

## Owner saves: this morning's completed operation

At 10:00–10:02 CEST:

```sh
node tools/migration/export-legacy-saves.ts var/campaigns.sqlite var/owner-migration-20260914
var/toolchains/dotnet/dotnet var/csharp/bin/SaveImport/Debug/net10.0/SaveImport.dll var/owner-migration-20260914 var/unity-owner-saves-20260914
```

The exporter opens the live SQLite source read-only, takes a consistent SQLite backup, and opens the copy for export/integrity/replay checks. The importer refuses an existing destination, validates manifest and archive hashes, imports into a fresh staging directory, closes/reopens SQLite, checks replay and complete canonical exported-archive equality for every timeline, then promotes the directory. Result: **2 timelines, 114 commits, 2 checkpoints**. Checkpoint opaque IDs may be regenerated; exported checkpoint content is preserved.

Protected evidence:

- `var/campaigns.sqlite`: original live source, not changed by migration.
- `var/migration-baseline/`: original recovery backup, not replaced.
- `var/owner-migration-20260914/`: snapshot, two archives and manifest. Snapshot SHA256 `a55b2717be2b158aa76e36ab4d6f28558dab9268c97dcc71fd51a887b3ef3983`.
- `var/unity-owner-saves-20260914/`: verified C# destination and `migration-verification.json`, verified at `2026-09-14T08:02:01.0372010Z`. Destination DB SHA256 at verification `04180e0d123b1ff427a6cb6f67b608ac7465637920df39ce6d4b8b52727bfe49`.

Do not rerun those exact destination commands: they intentionally refuse overwrite. Pending: normal Unity load/playtest on a **further copy**, reconcile any later legacy writes, explicitly switch launcher/store path, and establish off-volume recovery. `npm start` still runs the original game. No off-volume backup is claimed. F5 is now reflected in MEMORY/progress/acceptance; old dated pending notes are superseded.

## Verified commands and evidence

Run from repository root. Latest fresh checks after the owner-save step all passed; durable logs are `var/qa/handoff-20260914/{csharp,npm-check,http}.log`:

```sh
./tools/migration/check-csharp.sh
npm run check
npm run test:http
```

C# evidence: 768 RNG/d20 comparisons, 15 geometry cases, 325 complete comparisons across 40 traces, memory and SQLite atomic/retry/fork/archive tests including 120 restores each, disk reopen/rollback, four TS archive continuations and serializer edge cases. npm: 55 tests plus static checks. HTTP: isolated temporary store on loopback 3211, passed save/route/isolation flow. These are not proof of complete behavioral coverage (F11).

Local SDK is .NET 10.0.401 at `var/toolchains/dotnet/dotnet`; domain targets netstandard2.1/C#9. The check script uses `DOTNET_CLI_HOME=var/toolchains/dotnet-home`, `MSBUILDDISABLENODEREUSE=1`, restore `--disable-parallel -p:BuildInParallel=false -m:1`, then run with `-p:BuildInParallel=false -p:UseSharedCompilation=false -m:1`. Outputs go to `var/csharp` through `Directory.Build.props`, outside Unity package import. Sandbox blocked worker connections and local listening: these checks required tool escalation, not a gameplay permission request. Earlier download approval-review capacity failures resolved; no outstanding rejection.

Unity executable: `var/toolchains/unity-6000.3.22f1/Unity/Unity.app/Contents/MacOS/Unity`, revision `1c726e1fb402`. Personal license active and builds succeeded. Codex-only commands, **one target argument per invocation**:

```sh
./tools/migration/build-unity.sh verify
./tools/migration/build-unity.sh mac
./tools/migration/build-unity.sh web
./tools/migration/build-unity.sh windows
./tools/migration/build-unity.sh linux
./tools/migration/smoke-native.sh
```

All five Unity targets passed earlier today, not all rebuilt at this handoff. Logs `var/unity-<target>.log` overwrite on repeat; preserve relevant evidence first. The wrapper supplies batchmode/nographics/quit, project path, execute method and log path. It preserves ignored `var/toolchains/package.json` CommonJS boundary required by Unity's Web preprocessing under our ESM root. `DM_UNITY_EDITOR` overrides executable. All current artifacts are **Development builds**. Latest Mac includes context/inventory work; web/Windows/Linux lag that UI. Build outputs: `var/builds/mac/Dungeon mAIster.app`, `var/builds/web`, `var/builds/windows/Dungeon mAIster.exe`, `var/builds/linux/Dungeon mAIster.x86_64`.

Native smoke uses a new temporary directory and `DM_UNITY_SAVE_DIR`, then checks result JSON. Mac actually passed (`var/qa/mac-context/result.json` and earlier runs); no Windows/Linux runtime pass. `tools/migration/smoke-windows.ps1` is written, unexecuted. `DM_PLAYER_PATH` overrides native player. Linux needs system `libsqlite3.so.0`; Windows DLL is bundled. Never point smoke at owner stores.

Browser plugin harness: `python3 tools/migration/serve-storage-check.py` (3213); real Chrome passed 13 storage/file plugin checks using disposable DBs and synthetic file handling. Full development player can be served with `python3 -m http.server 3212 --bind 127.0.0.1 --directory var/builds/web`; its smoke mode requires synthetic native export copied to `var/builds/web/qa/native-export.json` from `var/qa/mac-transfer/runtime-export.json`, then `/?dm-smoke=<fresh-unique-token>`. It creates a distinct test DB and reloads with `dm-phase=reload`; actual Chrome PASS was observed, but no durable browser PASS capture is available. This is not physical file-picker or complete input QA. Check ports/processes before starting either server; earlier tool sessions are not proof they remain live.

### Deliberate fixture recapture (not requested now)

1. Obtain an acknowledged fixture/source freeze; identify intentional behavior changes before capture. Save previous fixture copies and SHA256 hashes under a new scratch evidence directory.
2. Run the existing TS generators (previously used successfully):

```sh
node tools/migration/capture-reference.ts
node tools/migration/capture-archives.ts
```

3. Review `tests/migration/reference-v1.json` and `tests/migration/legacy-archives-v1.json` diffs. The archive generator uses temporary stores and random identities, so byte churn alone is not a semantic change. Neither generator should use owner data.
4. Record before/after hashes, changed expectations and rationale; run npm and C# checks above. Hand back for Codex's serialized Unity verification. Never recapture to conceal a discrepancy, and never capture while sources are being edited or fixtures consumed by another verification.

No fixtures were recaptured during this handoff. Build SaveImport separately when needed; an earlier `dotnet run ... -m:1 -- ...` forwarded the switch to the app and failed usage before writes. The successful import used the compiled DLL shown above. Do not describe that failed invocation as a migration attempt that changed saves.

Art bake entry points are `node tools/migration/bake-art.mjs` and `node tools/migration/bake-icons.mjs`; both currently require ignored `var/art-toolchain` with `@napi-rs/canvas` 0.1.80. They have been used, but are not fresh-clone reproducible yet (F17).

## Existing implementation contracts for design work

These describe present behavior, including debt; they are not promises to preserve every implementation choice.

### C# store and serialization

- Interface is **IAtomicStorage**, not IStorage (`packages/engine-csharp/Runtime/Storage.cs`). Synchronous nullable Get, Put upsert, absent Delete no-op, prefix Scan returning a materialized insertion-ordered snapshot, Transaction<T>, Dispose. Updating a key retains its position; deleting/reinserting moves it. Callers may delete while iterating the snapshot. First-checkpoint/root and list ordering depend on this.
- Nested transactions reject. Memory snapshots entries for rollback. Native SQLite uses BEGIN IMMEDIATE, WAL, FULL synchronization, full mutex and busy timeout 5000. KV table is `entries(sequence INTEGER PRIMARY KEY AUTOINCREMENT,key TEXT UNIQUE,value TEXT NOT NULL)`. Scan uses substring prefix matching in sequence order; no indexed prefix optimization.
- `h/campaign/branch` stores serialized state and hash; `r/campaign/branch/command-id` stores revision, command, serialized request/events/state, hash and previous hash; `c/campaign/checkpoint-id` stores branch, name, serialized state and hash. No independent root record or versioned storage migration framework yet.
- Command validation precedes transaction; dedup precedes head/revision read. C# request equality uses JToken.DeepEquals (object order insensitive); TS uses JSON.stringify equality. Exact retries do not duplicate effects. Do not silently alter this compatibility boundary.
- Every commit includes full state/log snapshot. Replay checks snapshot/hash chains, not event reducers. Draft commands increment gameplay revision. Restore compares normalized checkpoint identity (branch `checkpoint`, revision 0, pending proposal branch rebound), reuses matching heads or creates a fork; preserves later futures. The first checkpoint supplies archive root.
- Imported raw record/checkpoint strings and hashes are retained. New C# commits chain from the imported legacy hash. Export comparison verifies complete archive content, not internal checkpoint IDs. New C# serialization field order can differ from TS: no universal cross-runtime state-hash equality claim.
- SaveJson implements the tested JS JSON.stringify domain, **not alphabetically sorted JSON**: integer-index properties before insertion-ordered other properties; ordered arrays; negative zero handling, number/exponent thresholds and lone UTF-16 surrogates. Parse disables date inference, uses double, depth 128 and rejects duplicate/trailing content. FromObject/ToObject/Clone still inherit Json.NET defaults (F12); pinning has not been done. Numeric parity is verified on fixtures, not all floating-point boundaries.

### Unity session and browser persistence

- Single Unity main-thread queue of synchronous delegates. Stable command ID and campaign/branch captured at enqueue; expected revision taken at dequeue. Scope is rechecked for queued command/checkpoint/restore/stop. Queue is neither persisted nor an async DM job system.
- Browser mutation snapshots MemoryStorage, mutates staged memory/session scene, then commits IndexedDB. Changed notification waits for successful persistence. On failure restore memory/session state, clear the whole queue and clear SubmissionPending. This loses queued intent on failure/reload; do not assume a durable queue. Scene is staged before commit, so avoid claiming no transient exposure anywhere.
- SubmissionPending permits one utterance in flight; LastUtteranceId/Text acknowledgements clear submitted text while preserving subsequently typed drafts. Draft writes remain regular commands. StopTravel is scoped and idle-safe in the engine, though browser persistence still rewrites the envelope for no-op mutations.
- ExportCommitted waits for Busy and queued work, then rechecks captured scope. Synchronous export refuses Busy.
- DurableStore IndexedDB: database `DungeonMaister.Campaigns.v1`, version 1, object store `campaigns`, key `store`, value `{revision: integer, json: string}`. Missing value means revision 0 / empty store. The JSON string contains the whole MemoryStorage entry array. One readwrite transaction checks expected revision, writes revision+1, and signals success only on transaction completion. A competing writer fails closed and needs reload; no automatic merge. onblocked/onversionchange/timeouts remain absent (F15).
- DM interpretation is currently synchronous inside CampaignStore command transaction and receives mutable working state. Future persisted jobs, bounded read-only DM view and declarative effects are design work. Player publicScene is not automatically the right DM view: authorized DM-only knowledge needs explicit treatment.

## Review responses and open decisions

I accept the structural concerns; I have not independently reproduced every finding. F5 is corrected by the completed step and linked artifacts above. One factual correction: the SQLite ZIP **is retained at `/tmp/dm-sqlite-win-x64.zip`**, 1,370,147 bytes. Rehashed during handoff: SHA3-256 `deddee963c810d1eeac3ce5e15c7c41da21a1c54d7a39cf54fbf577d2f50de3a`, matching the official SQLite 3.53.4 x64 release verification. `/tmp` is ephemeral, so this does not solve durable/off-volume recovery. Screenshot inspections and Chrome PASS were actually observed through tools, but agree they are not all independently auditable from repo artifacts. “Browser verification in progress” remains accurate despite partial PASS: physical input/file-picker/release checks remain. Staging and smoke directories are deliberately retained as evidence/recovery, but need a retention policy rather than indiscriminate deletion.

Questions to resolve through proposals, without blocking independent work:

- Adopt C# as engine of record and freeze TS? Recommended, but not yet a recorded owner decision; define tolerances/intentional divergence and archive compatibility before changing oracle policy.
- Where should off-volume backups live, and what private remote/sharing scope is authorized? No destination is known; local commit alone is not backup.
- Who can run Windows/Linux player QA, and what distribution/signing/notarization targets matter first?
- Which DM-only facts can an adapter see, and what authority remains local versus a future service? No model/provider/cost authorization follows from this design.
- How should independent draft durability interact with checkpoints, timeline identity, concurrent writers and retries? How should failed queued intentions be surfaced or resumed?
- What is the explicit policy for intentional bug fixes versus frozen fixtures and legacy owner archives? Propose it instead of rewriting expected output silently.

## Prioritized Claude tasks

Common hand-back: update `claude-status-01.md` with task, ownership released, exact changed files, commands/results and log paths, unresolved failures, compatibility effects, and one paragraph ready for Codex to merge into shared status. Each task also produces the named report below. All “forbidden” lists additionally include protected owner paths and Codex-owned files above.

### P0 — Baseline and recovery preparation (F4)

**Goal:** make current source recoverable in Git and specify off-volume backup without losing concurrent work.

**Allowed:** immediate audit in `docs/review/claude-baseline-01.md`; `.gitignore` additions and explicit Git staging/first commit only during acknowledged source freeze. Audit source/binary licensing and large-file policy before publishing anything.

**Forbidden:** Unity generated directories, owner data changes, broad cleanup/reset, unreviewed bulk staging, remote push or invented backup destination.

**Done when:** baseline manifest identifies tracked/excluded content; commit created during freeze and hash recorded, or a concrete blocker is stated; separate off-volume plan lists artifacts/checksums and missing destination. Do not report backup complete without a verified separate copy.

**Hand-back:** baseline report, commit hash/status, exclusions, remaining recovery action; release freeze.

### P1 — Pure-core correctness (F2/F7/F12)

**Goal:** prevent undelivered interruption text leakage, stop illegal-arrival journey wedges, isolate serializer settings.

**Allowed:** design/reproduction report now; direct leased C# runtime and C# test files after acknowledgement. Keep patches independently reviewable. Coordinate any TS/fixture changes separately.

**Forbidden:** Unity session/UI/plugins, public API/save-format redesign, broad offline-language hardening, golden recapture without approved intentional-change record.

**Done when:** targeted regressions demonstrate no queued-text projection, no permanently wedged navigation after invalid arrival, and archive/hash behavior unaffected by global Json.NET settings; existing checks pass or intentional old-fixture discrepancies are explicitly reviewed, not hidden. Preserve owner archive readability.

**Hand-back:** `docs/review/claude-core-fixes-01.md`, direct-file diff summary, reproduction before/after, test logs and fixture implications.

### P2 — Async proposals and declarative effects design (section 2/F8)

**Goal:** design persisted asynchronous DM work with engine-owned effects before coding an adapter.

**Allowed:** `docs/design/proposals-claude-01.md` and supporting Claude-prefixed review notes; read source freely.

**Forbidden:** runtime changes, Unity queue edits, paid model calls, ontology population or new approved-rule claims.

**Done when:** specify request/job identity, expected revision, cancellation/staleness, retries, crash/reload, transaction boundaries, bounded read-only DM view, typed effect validation/handlers and compatibility plan; trace success/failure/fork examples. Separate original mechanics from rules awaiting interview.

**Hand-back:** design document plus decisions needing owner/Codex response and proposed implementation file ownership. No implementation assumed approved by accepting receipt.

### P3 — Store growth, drafts, root and scan design (F3/F14/F18)

**Goal:** plan event-based persistence with periodic snapshots, independent durable drafts and explicit archive root.

**Allowed:** `docs/design/persistence-claude-01.md`, synthetic benchmark proposal/evidence in own scratch directories.

**Forbidden:** changing storage schema/API, migrated owner stores, current Unity browser protocol, or implementing reducers before design integration.

**Done when:** define reducer/version compatibility, root/checkpoint retention, migration from present archives, recovery/atomicity, draft revision semantics, browser CAS/envelope consequences, indexed lookups and measurable growth targets. Include rollback and old-owner-archive acceptance strategy.

**Hand-back:** design, data-layout examples, proposed rollout/test matrix and unresolved tradeoffs.

### P4 — Determinism and coverage boundaries (F9/F10/F11/F13)

**Goal:** quantify numerical/normalization/validation gaps and propose authoritative-runtime policy; add bounded tests where leased.

**Allowed:** `docs/review/claude-parity-01.md`; synthetic C# test additions during lease; TS probes only in own disposable files until source/fixture window agreed.

**Forbidden:** automatic fixture replacement, V8-algorithm port without decision, broad F1 classifier work, owner data mutation.

**Done when:** reproductions cover meaningful tie/rounding boundaries, trailing newline/accent/Spanish behavior, missing endings/triggers and malformed archive shape; distinguish headless evidence from IL2CPP evidence requiring Codex. Document intended error contract and proposed fixture extensions.

**Hand-back:** reproducible commands/logs, explicit expectation changes and C#-authority recommendation for decision; no silent claim TS and C# match universally.

### P5 — Release/toolchain/browser hardening plan (F6/F15/F16/F17)

**Goal:** prepare concrete release-mode, smoke gating, reproducible art dependency and blocked IndexedDB handling changes without colliding with presentation.

**Allowed:** `docs/review/claude-release-01.md` and patch descriptions; direct tooling/Unity edits only after a new explicit file lease.

**Forbidden:** current Unity/project/plugin/build files while Codex owns them, concurrent Unity launches, public deployment, paid/signing purchases.

**Done when:** specify production/development behavior, missing-argument smoke handling, blocked/version-change UX/recovery, dependency lock/install recipe, test cases and exact target verification gaps.

**Hand-back:** ordered patch plan with files and acceptance commands. Codex integrates or allocates a later window. Scenario data-driven design can follow these tasks; do not start it as an unbounded engine rewrite.

## Post-handoff continuation update

Codex completed the pre-existing journal parity change in `apps/unity/Assets/Scripts/GameInterface.cs`: premise, categorized story entries, original event filtering and full history. Unity verification and npm 55 tests passed, Mac development player rebuilt, isolated native smoke passed and journal screenshot inspected (`var/qa/mac-journal/scene.png`; result/log alongside it). Batch editor/player exited; no editor was left open by these commands. Other platform artifacts remain older. Palette preview is next. This does not start or transfer any review task or core-edit window.
