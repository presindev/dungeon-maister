# Unity/C# migration implementation status

Updated 2026-09-14. The owner authorized the migration. The target remains the complete existing one-room game in Unity with our independent C# authority, desktop delivery and a shareable browser demo. This is an implementation record, not a completion claim.

## Implemented and verified in standalone C#

- `packages/engine-csharp`: Unity-independent .NET Standard 2.1 / C# 9 domain package. Contracts, input/state validation, seeded room generation, deterministic dice, pathfinding, visibility projection, scripted offline DM, command resolution, consequences, interruptions and navigation are ported.
- Full-state comparisons against the original TypeScript implementation cover **370 commands in 50 traces** (recaptured deliberately on 2026-09-14 after the journey and interruption-projection fixes; previously 325 in 40), including events, rejection messages/status, immutable inputs, generation and visible-scene projection. Separate comparisons cover **768 random draws** and **15 pathfinding/occlusion cases**. These are finite engineering fixtures, not proof of broad natural-language understanding or approved D&D rules; known uncovered divergence: A* tie-breaking under `Math.hypot` versus `Math.Sqrt` (see `docs/review/claude-parity-01.md`).
- `CampaignStore`: atomic commits through an explicit storage interface, stable request deduplication, named checkpoints, unchanged-timeline reuse, forks preserving futures, party deletion, archive import/export and snapshot replay.
- `packages/persistence-csharp`: native SQLite adapter using immediate transactions, WAL, FULL synchronization and a busy timeout. Tested on this Mac through .NET. Linux/Windows native-library packaging and actual runtime checks remain pending.
- Memory and SQLite suites cover exact retries, rejected ID reuse, 120 repeated checkpoint restores per backend, preserved futures, export/import/replay, checksum rejection, party isolation, disk reopen and failed-transaction rollback.
- Four synthetic archives from the **original TS SQLite store** import/replay/retry/continue in C#, including fractional positions, drafts and pending rulings. Imported record bytes/hashes remain intact. JS-compatible JSON hashing includes isolated UTF-16 surrogate handling that Json.NET normally replaces. The actual Unity runtime also passed all325 command comparisons and four native SQLite archive continuation cases. Browser IL2CPP verification remains required.
- `MemoryStorage` is a staging/test backend only. An IndexedDB adapter now stages mutations, acknowledges only completed transactions and rejects stale multi-tab revisions. Actual browser durability verification remains pending.

Run from the repository root:

```sh
node tools/migration/capture-reference.ts
node tools/migration/capture-archives.ts
./tools/migration/check-csharp.sh
npm run check
npm run test:http
```

The capture tools use synthetic states and temporary saves. Do not regenerate checked-in oracle fixtures merely to hide a C# discrepancy. Archive fixture generation includes random campaign identities; regenerate deliberately, not as a routine test step.

The .NET SDK is installed locally under ignored `var/toolchains/dotnet` (10.0.401). The script also supports `dotnet` on PATH. The domain's target is .NET Standard 2.1, not .NET 10. The standalone test runner uses .NET 10. NuGet supplies Newtonsoft.Json 13.0.3; Unity's corresponding supplied package is pinned to 3.2.2. Restore/build processes required sandbox escalation on this machine; single-process compilation avoids repeated blocked worker connection attempts.

## Unity build and runtime evidence

Official Apple Silicon Unity **6000.3.22f1**, revision **1c726e1fb402**, is installed under ignored `var/toolchains/unity-6000.3.22f1/Unity/Unity.app`. Apple installer trust and extracted app signatures were verified. The owner activated their Personal license; successful subsequent editor/build runs confirm the previous license blocker is resolved.

`apps/unity` now includes a URP 2D world, original baked art, UI Toolkit campaign shelf, free-form composer, interaction controls, inventory/journal/checkpoints and JSON archive controls. Rendering consumes the public scene projection. These implementations still require complete input/presentation parity checks.

- `UnityVerification.Run`: passed all325 reference commands and four SQLite archive cases inside Unity (`var/unity-verification.log`).
- `BuildGame.Mac`: successful development build, approximately347 MB (`var/unity-build-mac.log`).
- Isolated Mac player smoke: creation, draft, interruption/reply, checkpoint and export passed (`var/qa/mac-first/result.json`). Menu and scene screenshots inspected. Subsequent Retina scale/menu framing fixes await repeat visual checks. This smoke exercises the session bridge; it does not establish complete mouse/keyboard UI parity.
- Official signed WebGL module installed. Initial browser build exposed a local installation issue: repository `type:module` affected Unity's CommonJS preprocessing scripts. An ignored `var/toolchains/package.json` declaring CommonJS now isolates the toolchain; rebuild succeeded (139237004 bytes,133 MB on disk). Chrome loaded the local demo and visibly rendered the shelf. Input/reload/durability checks remain pending; native UI control subsequently reported noWindowsAvailable. This is a development build; download optimization remains required.

Run `./tools/migration/build-unity.sh mac|web|windows|linux|verify` (select one argument); `DM_UNITY_EDITOR` can override the local editor path. The script isolates local CommonJS vendor tools from root ESM scope.

Build entry points are `BuildGame.Mac`, `.Web`, `.Windows`, `.Linux`, invoked with Unity `-batchmode -nographics -quit -projectPath "$PWD/apps/unity" -executeMethod ... -logFile ...`. Outputs are under ignored `var/builds`. Windows/Linux modules, SQLite distribution and target runtime checks remain pending.

## Remaining migration work

1. Complete edge/malformed archive and interrupted-save regressions; measure and address any cross-runtime serializer differences. Owner copy import is verified below; normal-launch reconciliation and playtest remain. No live database rewrite has occurred.
2. Finish Unity UI/presentation parity, verify actual input and draft/context preservation, harden queued scope changes and implement convenient archive file transfer.
3. Verify durable browser storage, reload, multi-tab conflicts, failed-save recovery and desktop/demo save transfer with the shared C# rules.
4. Finish browser build/runtime verification and Windows/Linux packaging. Test the relevant target environments; cross-compilation alone does not establish cross-OS runtime support.
5. Add repeatable build/smoke tools, runtime logs, content selection for demo, measured budgets, release/rollback guidance and owner playtest. Replace the default launcher only once the replacement is validated.
6. Establish a reviewed Git baseline; the repository's source is still untracked. A pre-migration source tarball and consistent SQLite backup exist under ignored `var/migration-baseline`. Never overwrite those original recovery copies or delete untracked work.

Original prototype remains runnable. Knowledge approval gates and paid model authorization remain unchanged. Snapshot-per-command storage retains the prototype's growing-history limitation; this migration does not claim the full long-campaign architecture is solved.

## Queued timeline safety

Commands, checkpoint creation and restore requests retain their original campaign/branch scope while waiting for browser persistence. A later active-timeline change rejects them instead of applying them to the new party. Unity regression simulates a queued switch followed by a delayed draft command, verifies409 rejection and byte-identical destination archive. Passed with the full Unity comparison/archive suite (`var/unity-verify.log`); original55 tests and temporary HTTP smoke also passed. Existing build artifacts predate this source fix. Full browser callback sequencing and export consistency remain pending.

Archive export now waits for pending writes and queued operations, validates its original timeline, and enables copying only after obtaining committed data. Unity regression verified that no archive is delivered while saving and that the subsequent archive matches the persisted store. The synchronous export path rejects busy state. This verifies session sequencing, not the actual IndexedDB transaction implementation.

## Actual browser persistence verification

Chrome ran `tools/migration/browser-storage-check.html` served by `python3 tools/migration/serve-storage-check.py` on loopback3213. It evaluates the actual `DurableStore.jslib`, substituting only a unique disposable database name. Nine checks passed: initial load; commit acknowledgement; reopened connection read; stale writer rejection; preserved prior data; exactly one concurrent writer wins; winner survives reopening; injected quota failure rejects; failed transaction leaves the prior committed contents unchanged. No campaign databases were used. The harness deletes only its own uniquely named fixture database.

This tests real browser IndexedDB transactions and plugin callbacks. It does not substitute for the still-pending full Unity C#/JavaScript bridge, gameplay input, page reload and desktop/demo transfer checks. Latest WebGL rebuild with scoped commands and committed exports passed (`var/unity-web.log`,139240895 bytes). Original55 tests passed again.

## File transfer implementation and checks

Desktop export now writes unique, non-overwriting UTF-8 JSON files under Documents/Dungeon mAIster/Save transfers; data is flushed before reporting the path. A Unity folder/file browser loads JSON into the import review field. Browser export creates a JSON download; browser import uses a file input, request-token callback, size check and cancellation handling. Selection alone does not import or overwrite a timeline.

Unity tests passed Unicode disk roundtrip, unique exports and the8 MB import boundary, alongside the existing scope/export/engine/archive suite. Chrome's actual-plugin harness passed all13 storage and file checks. File tests intercept input/download clicks and supply synthetic browser Files; they verify bytes, callback token, cancellation and size rejection without opening an OS chooser. Actual in-game picker/download interactions and a complete desktop-to-demo roundtrip remain unverified. Web build with the bridges passed; Mac binary still needs rebuilding. Original55 tests and temporary HTTP smoke passed.

## Native/WebAssembly integration evidence

Rebuilt Mac player passed the isolated smoke with current file controls (`var/qa/mac-transfer/result.json`); updated scene screenshot inspected at1440x900. A development-only WebGL smoke runner imported that native archive through `GameSession`, saved draft and checkpoint through IndexedDB, reloaded the complete page, compared the reopened export byte-for-byte, verified the recovered draft, continued a command, and imported the resulting archive into an independent C# store. Chrome displayed PASS. This establishes an actual Mono archive → IL2CPP/Wasm → IndexedDB → full page reload path. It does not prove user-driven file picker or gameplay input parity.

The runner only compiles for development WebGL players and requires a unique explicit dm-smoke query token. It opens a distinct test database before normal initialization; normal campaign storage is untouched. Its fixture is the synthetic Mac smoke archive copied to ignored `var/builds/web/qa/native-export.json`. The standalone13 plugin tests passed after the namespace hook was added.

Official Windows/Linux modules from [Unity's pinned release page](https://unity.com/releases/editor/whats-new/6000.3.22f1) passed Apple installer signature verification and were extracted into the project-local editor. Windows cross-build passed (187699460 bytes), but native SQLite DLL packaging remains required; no Windows runtime claim. Linux build and target runtime checks remain pending. SQLite's [official download metadata](https://www.sqlite.org/download.html) identifies the Windows x64 library; download/hash verification and packaging remain pending.

## Desktop packaging update

Windows and Linux cross-builds succeeded. Windows was rebuilt with official SQLite3.53.4 x64; the downloaded ZIP matched SQLite's published SHA3-256, and the actual packaged DLL matched the recorded SHA256 and PE x86_64 machine type. Source/hash/update instructions are in `apps/unity/Assets/Plugins/Windows/README.md`. Unity importer metadata enables Windows64 only, excluding Editor and other targets.

Linux now references `libsqlite3.so.0`, avoiding reliance on a development-package symlink. The target OS must have that runtime installed; a Linux SQLite binary is not bundled. Rebuild after the soname change is in progress. Neither Windows nor Linux has been runtime-tested on this Mac.

Repeatable isolated player tests: `tools/migration/smoke-native.sh` for macOS/Linux (requires Python3 for checking the result), and `tools/migration/smoke-windows.ps1` for Windows PowerShell. Both allocate fresh temporary save directories, run the built player's smoke mode, retain screenshots/logs/archives, and fail on a failed result. PowerShell execution remains unverified until a Windows runner is available.

Standalone C# persistence/parity regressions and original55 tests passed after packaging changes. Temporary review-service capacity failures were resolved on retry; SQLite metadata and download completed with integrity verification.

Latest verification: Linux rebuild with explicit SQLite runtime soname passed (202339502 bytes). The new smoke-native.sh completed successfully on Mac with a fresh temporary database. Windows PowerShell and Linux runtime execution remain unverified.

## Navigation feedback and panel behavior

WorldView now renders a path preview from the allowlisted map and entities, plus hover/keyboard selection rings. Native feedback screenshot inspected (`var/qa/mac-feedback/navigation-feedback.png`). Pointer feedback clears when leaving the viewport. Preview calculations do not execute commands or access authoritative hidden state.

Panel/modal opening cancels travel and flushes the composer draft. Cancellation evaluates the journey when dequeued, catching a pending navigate request without appending redundant stops to idle timelines. Actual Unity regressions passed both cases. Native UI smoke sets the real UI Toolkit field, opens inventory through the interface controller, and verifies both visible/persisted draft and stopped travel before completing the normal interruption/save flow (`var/qa/mac-panels/result.json`). This does not yet prove physical keyboard/mouse interaction. Modal state blocks map movement/automatic advances.

Full scope checklist: [migration acceptance](migration-acceptance-01.md). Latest Mac build includes these changes; other target artifacts need refresh. Original55 tests and isolated HTTP smoke pass.

## Illustrated inventory parity

The original SVG icons and item names/categories/descriptions are rasterized/exported by `tools/migration/bake-icons.mjs`. Unity now shows12 slots, item selection and details, lantern controls, and a described-use action returning focus to the composer. Selection survives panel refresh. Item presentation remains separate from game rules.

Native screenshots exposed and corrected icon shrinkage and low-contrast composer text. The latest screenshot (`var/qa/mac-inventory-layout/inventory.png`) was inspected with three carried items, selected lantern details and a visible draft. Native smoke passed; original55 tests and asset reference checks passed. Actual user-driven clicking, focus behavior and responsive browser layout remain to verify. Other target binaries predate these UI changes.

## Context actions and owner-save intake

Context labels and completed-action visibility now match the original UI. Visible Iona participates in mouse/keyboard target selection and offers Talk through the composer. Native controller smoke verifies the emptied crate omits supply pickup and Iona has no unrelated interaction action; companion-context screenshot inspected with composer unobstructed. Unity regressions and original55 checks passed. This still does not establish physical mouse/keyboard QA.

Read-only inspection of the default legacy SQLite database found2 branches,114 commits and2 checkpoints. No owner data was modified. This intake was followed by the verified copy migration below; do not repeat it into the same destination.

## Owner-save migration completed — 2026-09-14, 10:00–10:02 CEST

The live database was opened read-only and backed up with SQLite's backup API into a new `var/owner-migration-20260914/legacy-snapshot.sqlite`. Integrity and replay checks passed. The manifest accounts for every source row: 2 branches, 114 commits, 2 checkpoints. All branch archives were imported into a new C# SQLite staging store, which was closed and reopened. Every complete re-export matched its legacy archive exactly and every history replayed. Only then was the directory promoted to `var/unity-owner-saves-20260914/`.

The destination's `migration-verification.json` records `verified: true` at `2026-09-14T08:02:01.0372010Z`. Source snapshot SHA256: `a55b2717be2b158aa76e36ab4d6f28558dab9268c97dcc71fd51a887b3ef3983`; destination database SHA256: `04180e0d123b1ff427a6cb6f67b608ac7465637920df39ce6d4b8b52727bfe49`. Protect both directories as owner artifacts. Do not rerun capture/import into either existing path. No owner commands were executed against the verified destination; no legacy save or original baseline was overwritten.

This completes copy/import/reopen/archive reconciliation for the captured snapshot. It does not switch the default launcher or cover subsequent legacy writes. Remaining steps are a normal Unity-load/playtest on a further copy, checking for later source changes before cutover, and selecting the normal Unity save path. The existing npm launcher still runs the prototype.


### Parallel handoff and journal parity — 2026-09-14

[Claude handoff](../review/handoff-to-parallel-agent-01.md) now defines ownership and coordinated windows. Continued the already planned Unity journal migration: premise, story/observation/dice labels, original event filtering and full history. Unity verification passed all 325 comparisons and archive/session/file regressions; npm 55 tests passed. Mac development rebuild and isolated native smoke passed; `var/qa/mac-journal/{result.json,player.log,scene.png}` retained, screenshot inspected with composer and draft visible. This is programmatic controller/screenshot evidence, not physical input QA. Palette preview and other target rebuilds remain. No review-recommended engine fixes started by Codex.

### Palette preview — 2026-09-14

Palette preview parity completed (2026-09-14): local Art toggle switches original Moonwater/Autumn ember world sprites and dialogue portrait, resets across timeline/shelf changes and does not issue a command. Unity verification, npm 55 tests, Mac build and isolated native smoke passed; smoke compares complete exported archive before/after preview. `var/qa/mac-palette/palette-preview.png` inspected; result/player log retained. Other target builds remain older. Claude requested baseline freeze and P1 core lease; acknowledgements live in `docs/review/codex-status-01.md` and must be checked before any edit/build.

### Owner-copy normal player load — 2026-09-14

Owner-copy native UI verification (2026-09-14): made another SQLite backup into `var/qa/owner-native-load-20260914/saves`, launched existing Mac player normally with DM_UNITY_SAVE_DIR, loaded both migrated timelines through actual mouse clicks (turn 86 completed and turn 4 conversation). Palette/inventory/journal clicks and real typing passed; preview reset on timeline switch. After player exit, SQLite integrity is ok and typed draft persisted. Protected migrated source SHA256 remains 04180e0d123b1ff427a6cb6f67b608ac7465637920df39ce6d4b8b52727bfe49. Durable report `var/qa/owner-native-load-20260914/verification.json`; UI screenshots observed through CUA, not retained on disk. This proves agent-operated normal load, not owner acceptance or full gameplay parity. No launcher cutover. Claude completed Git baseline f3f307457596769c8b4396fb8936109c19537f0c and released source freeze; P1 core lease active, so do not build/import Unity until release.

Native restart check: reopened the same disposable owner-copy store, loaded the turn 4 campaign and visually confirmed the previously typed draft in the composer. An extra empty player auto-opened by CUA inspection was identified and closed before testing. Later checkpoint-panel clicks failed with intermittent CUA noWindowsAvailable/ScreenCaptureKit errors; do not claim checkpoint UI verified. Updated `var/qa/owner-native-load-20260914/verification.json`; isolated player exited. Claude core/fixture lease still active; no Unity builds run.

Visible-light shading parity prepared in WorldView (2026-09-14): render the original browser formula max(0, .12 - public light × .25) over visible tiles, consuming only scene.light; no mechanics/projection changes. npm 55 tests and git diff whitespace checks pass. **Not yet compiled or visually verified in Unity**: Claude's core/fixture edit lease is still active. First integration action after explicit release is Unity verification and Mac rebuild/screenshot of lantern-lit versus dim visible tiles. Do not describe this draft as shipped or accepted.

Claude P1 verification unblocked: at Claude's explicit hand-back request, Codex ran check-csharp.sh with escalation against F12/F7 patch. All previous 325 comparisons/store/archive checks and both new regressions passed; log `var/qa/handoff-20260914/csharp-claude-p1.log`. No core edits by Codex. Claude still needs to release P1 and complete/release acknowledged mirror/recapture window before Unity integration.

## Engine fixes in both runtimes and deliberate recapture — 2026-09-14 evening (Claude)

Roles changed by owner decision: Claude owns source and shared documents, Codex runs requested verifications only ([takeover note](../review/claude-takeover-01.md)). Changes, all uncommitted on top of baseline `f3f3074` until the owner asks for a commit:

- Pinned Json.NET serializer for every engine object/token conversion, so host-level `JsonConvert.DefaultSettings` cannot alter save bytes or hashes.
- Journey fix in TS and C#: `navigate` refuses an already-illegal destination action with the act's own message; an arrival whose action is refused commits the step and emits `TravelStopped(reason)` instead of leaving a wedged journey.
- Queued, undelivered interruption text is no longer part of the public projection in either runtime; the committed log is unchanged.
- Regressions: `tests/core-fixes.test.ts` (TS), three new blocks in `tests/migration/CSharp/Program.cs`; fixture generator gained `wedge-*` and `arrival-*` traces.
- `reference-v1.json` recaptured deliberately: 40 → 50 traces, 325 → 370 steps; all 325 prior results identical; exactly 15 projection-only changes in the `queue-*` traces; before/after hashes and the enumeration are in [claude-core-fixes-01.md §7](../review/claude-core-fixes-01.md). `legacy-archives-v1.json` and owner data untouched.

Evidence: `npm run check` 57 tests, temporary-store HTTP smoke, and Codex run R1 `check-csharp.sh` 10/10 (`var/qa/codex-r1-20260914.log`). The original prototype server that was already running predates these fixes until restarted.

## Effects registry and DM view — 2026-09-14 night (Claude)

First two implementation steps of [proposals-claude-01.md](proposals-claude-01.md) §8, both behaviour-preserving:

- `packages/engine-csharp/Runtime/Engine.Effects.cs`: closed `EffectRegistry` of the eight `experimental-situation-v1` effects (canonical target, consumes-time and rolls-dice flags); `Resolver.ValidateEffect` holds every legality check of the former `Act` switch in the original order with the original messages and performs no mutation; `Resolver.ApplyEffect` commits and reports whether time passes; `Act` is now validate-then-apply; `GameEngine.LegalEffects(state)` lists the ids a proposal may legally name.
- `packages/engine-csharp/Runtime/DMView.cs`: `dmview-1`, the read-only projection a DM adapter will see (full map, all entities, both actors, facts, pending decision with its proposal, precedents, player visibility mask, legal effects, windowed narrated log), excluding RNG, seed, variant, explored terrain, draft, event payloads and the text of queued interruptions; 24 KB budget with deterministic log-window trimming and a canonical hash for future job records.
- No TS change, no fixture change, no save-format change.

Evidence: owner-run `check-csharp.sh` 11/11 (the unchanged 370-step comparison proves the `Act` refactor changed no behaviour); Codex R2 `build-unity.sh verify` exit 0 (`var/unity-verify.log`, `MIGRATION_UNITY_PASS: 370 …` plus FILE/CANCEL/EXPORT/SCOPE); Codex R3 Mac development build exit 0 (`var/unity-mac.log`, 347,245,653 bytes) and isolated native smoke `passed: true` with the scene screenshot showing Codex's visible-tile light shading and readable text. Smoke artifacts were left in the temporary smoke directory, not copied to `var/qa/`. Next: typed `DMResult`/job contracts (step 3), then adapter interface and persisted jobs after owner decisions D1–D9.

## Asynchronous DM job pipeline — 2026-09-14 night (Claude)

Owner decisions: C# is the engine of record (D1), drafts leave the revision stream (D3), jobs ship additively under `slice-0.1.0` (D4). Implemented on the C# engine, all fixture-neutral (the 370-step comparison is unchanged at every step):

- Step 3: `Contracts.Jobs.cs` — `DMResult`, `DMJob`, `DMProvenance` with closed-key validation (no roll or world delta can be smuggled; effect ids must be registered; DC pinned to 10; text bounds). Job fields on `Command` are null-omitted so legacy request bytes are unchanged.
- Step 4: `IDMAdapter.Interpret(JObject view, …)` — the adapter receives only the `DMView`, never `State`; the offline classifier reads facts and identity from the view.
- Step 5: `Engine.Jobs.cs` and `CampaignStore` — `createJob` pins the committed revision and view hash; `applyProposal` is stale on a revision mismatch, records refused proposals as `rejected`, otherwise validates then applies through the effect registry or the ruling validator, rolling inside the engine; `cancelJob`; pending jobs follow forks; deletion clears them; archives carry `jobs` only when non-empty.

Evidence: owner-run `check-csharp.sh` 12/12 (step 3), 13/13 (step 4), 15/15 (step 5); Unity R7 and R9 verified them (`var/unity-verify.log`).

- Host and bridge (same night): `DMAdapters.cs` adds `IDMAdapterAsync` (callback-based, never sees `State`, `Paid` flag refused by hosts until C0) and `OfflineAsyncAdapter`, which translates the scripted classifier into the typed result vocabulary. Unity `GameSession` gains `Say`/`Step`: createJob, adapter call outside any transaction against the view rebuilt from the head with its recorded hash checked, 20 s timeout, then `applyProposal` or `cancelJob`; moved-past jobs are dropped and reconciled as stale; pending jobs resume after a load; draft flushes are held while a job is open (D3). The composer stays on the legacy synchronous path unless `UseJobs` is on (`--dm-jobs` or `DM_UNITY_JOBS=1`).
- Evidence: `check-csharp.sh` 16/16 including the bridge-equivalence test (same facts, inventory, clock, dice and pending decisions as the legacy path); Unity R11 `MIGRATION_JOBS_PASS`; Mac build and native smoke R12 passed with a live job step (Say → offline adapter → Tamsin's reply), screenshot inspected.

Not yet done: a real model adapter (gated on C0 spending approval), switching the composer default to jobs (owner playtest first), the Node service equivalent (reference only under D1), and the draft record outside the revision stream (persistence design).

