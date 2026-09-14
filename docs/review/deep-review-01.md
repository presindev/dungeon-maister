# Deep review 01 — engine, migration, tooling and documentation

Date: 2026-09-14, working tree as of 10:11 CEST (no project files changed by the review; suites ran against temporary databases only).
Reviewer: Claude (Claude Code session), read-only. Evidence quoted as `file:line`; lines in this repository are very long, so treat line numbers as approximate and rely on the quoted snippet.
Audience: the owner and the code agent currently doing the Unity/C# migration. Section 8 is addressed to the code agent directly.

The offline DM's language-classification defects are recorded (finding 1) but the owner has decided they are **not a priority**: the interview results and an LLM DM adapter are coming. Do not spend time hardening the scripted DM; spend it on the structural gaps in section 2.

## 1. Verdict

The engineering substrate is sound and the documentation is unusually honest about its limits. Deterministic RNG, immutable resolution, atomic SQLite commits with a hash chain, checkpoint reuse instead of blind forking, a real server-side visibility projection, and a C# port that matches the TypeScript oracle on every checked-in fixture. All 55 headless tests and the loopback HTTP smoke passed during this review.

The risks sit elsewhere:

- the engine is a scripted encounter on top of a good substrate, and the two pieces an LLM DM needs most (asynchronous persisted proposals, a declarative effect vocabulary) exist in neither runtime;
- snapshot-per-command growth, compounded by draft autosave, is being ported unchanged into the C# store and the Unity browser persistence;
- the whole project still has zero commits and every irreplaceable artifact lives only under ignored `var/` on one volume;
- handoff documents lag the owner-save migration that already ran this morning.

## 2. Engine assessment

### Is it good?

Yes, for what it is. The parts that are hard to retrofit are correct:

- `resolveAction` clones input state, asserts campaign/branch/revision (409), and leaves nothing behind on failure. Input state is byte-identical after resolution.
- The pinned 32-bit LCG matches bit-for-bit between TS and C# (768 draws). `roll` uses the high bits. `createCampaign` takes one draw and `seed % 3` for topology; generation and art never consume the mechanics stream.
- Adapter output is constrained to a fixed effect switch plus `validateRuling`; acceptance re-validates legality and records a precedent before rolling. Questions and inspections do not advance the clock. Offers are speech only.
- Store: `BEGIN IMMEDIATE` with rollback, WAL and `synchronous=FULL`, dedup checked before the head read so a retry succeeds after the head advanced, hash chain with `UNIQUE(campaign, branch, revision)`, checkpoint identity normalised so restore reuses an intact branch, import refuses existing timelines, deletion campaign-scoped and retry-safe.
- C# port: hand-rolled JS-compatible canonical JSON with correct lone-surrogate handling; TS archives re-hash byte-for-byte; `ReadState` shape-checks against a generated sample; import validation is stricter than TS; SQLite binding gets `SQLITE_TRANSIENT`, column order, mutex flags and busy timeout right; only C# 8/9 features are used.

### How mature?

| Area | State |
| --- | --- |
| Authority, persistence, replay, archives | Solid, tested in both runtimes. Snapshot-per-command is the one known debt. |
| Rules content | One hand-authored encounter: eight fixed effects, one ruling with DC 10 and two allowed actions, a three-variant 23×15 map, a combat exchange with no initiative, conditions, spells or death saves. |
| World and scenario model | Hard-coded in `worldgen` and `geometry.js` (torches are a scene fact living in a "geometry only" module). Entities, affordances and facts are code, not data. |
| DM interface | Synchronous `interpret` called inside the command transaction and handed the mutable working state. |
| PLAN §6 work packages | None implemented generically. Dice provenance is the only reusable piece. |

Version tags say it themselves: `slice-0.1.0`, `experimental-situation-v1`. This is roughly milestone 1 of PLAN §15, done well.

### Is it finished?

No, and the gap is structural, not a list of missing features. Two things stand between this engine and the LLM DM:

1. **Asynchronous, persisted proposals.** A model call takes seconds and can fail. Today the DM answers synchronously inside the command transaction in both runtimes. PLAN §12 already describes the right shape: a pending job carrying request ID and expected revision, committed as state, resolved later through the same revision check, never duplicated on retry. Neither runtime has it. It changes the command pipeline, the save schema and the Unity queue, so it must be designed before the adapter.
2. **A declarative effect vocabulary.** The model must propose from a bounded, typed, validated set of effects with engine-owned handlers (PLAN §6 "constrained declarative vocabulary with explicit handlers"). Today the effect set is a `switch` with hard-coded targets duplicated twice in `engine.ts`. Without the vocabulary the LLM either has no creative reach or gets to invent handlers, which AGENTS.md forbids.

## 3. Findings, ranked

Severity reflects impact on the project's own invariants (AGENTS.md) and on data safety. Nothing found corrupts saves or lets a model write state today. "Reproduced" means executed during the review; other items are from reading with the quoted evidence.

### High

**F1. Offline DM executes committed actions on look/negation/hypothetical phrasings.** `packages/dm/offline.ts`: the `take|steal|grab|lift|pick up|tom\w*|cog\w*` rule precedes `read|inspect|examine|look`; negation only knows `don't|do not|won't|not going|no quiero` with a straight apostrophe. Reproduced on a fresh campaign: "Let me take a look at the bell" → `takeBell`; "I don’t attack the keeper" (curly apostrophe), "I will not attack the keeper", "I could attack him" → `attack`; "I take a breath" → `supplies`; "I look at the crate" → `inspect` **bell** (wrong target); "howl at the moon" → question, so the documented howl diversion is unreachable because `^how` matches first. Contradicts AGENTS.md ("a question is not an action") and ARCHITECTURE.md ("negations and hypotheticals are conservative"). The C# port reproduces it by design and the fixtures contain none of these phrasings. **Owner decision: deprioritised; the LLM adapter replaces this code.** Keep the reproduction table as acceptance cases for the future adapter.

**F2. Undelivered interruption text is visible to the client before delivery.** `packages/rules/engine.ts` `pause()`: when an interruption is already pending the new one is pushed to `interruption.queue`, then `emit('DMInterrupted', text, {trigger, type})` runs unconditionally. `packages/scene/visibility.ts` drops `interruption.queue` but keeps every log event with text (`log: s.log.filter(e => e.text)`). After rescuing Tamsin the public log already contains the rising-water passage while the callback is pending. ARCHITECTURE.md claims the opposite. Fix: emit the text at delivery in `resume()`, or filter `DMInterrupted` events whose trigger is not yet in `delivered`. Add a projection regression test; none covers this. Confirmed from source and reproduced.

**F3. Draft autosave multiplies snapshot-per-command growth; the pattern is being ported to Unity.** `apps/game/game.js:107` sends a `ui` draft command 350 ms after each typing pause; `packages/rules/engine.ts:166` bumps revision on every command; `apps/service/store.ts:35` stores the full `JSON.stringify(state)` including the accumulated log. The owner's exported timeline-1 is 2.2 MB for about 110 commits; both runtimes cap imports at 8 MB. In Unity, `apps/unity/Assets/Scripts/BrowserPersistence.cs:27` serialises the whole store twice per commit; `GameInterface.Update` sends `advance` every 180 ms during travel and flushes the draft 400 ms after each keystroke pause. Event reducers plus periodic snapshots were already flagged as a precondition for longer sessions; the migration is porting the limitation instead.

**F4. Zero commits; irreplaceable artifacts only in ignored `var/`.** All sources untracked after two days of migration work. Live saves, `var/migration-baseline/` (tarball + SQLite), both owner-migration directories and all QA evidence exist only on this volume, no off-disk copy mentioned. A first commit can be made today. Include: all sources, `packages/*` with `.meta` files, `apps/unity/{Assets,Packages,ProjectSettings}`, `tests/`, `tools/`, `docs/`, `assets/`, `evals/`, `manuals/`, `Directory.Build.props`, root configs. Exclude `var/`, `node_modules/`, `apps/unity/Library` (4.9 GB), `.DS_Store`. Consider Git LFS for `sqlite3.dll` (3.3 MB), the two PDFs and the baked PNGs. Confirm redistribution terms for `converting-to-srd-5.2.1.pdf`. Empty `dm/policies/` will not survive a commit. `.gitignore` lacks `.vs/`, `.idea/`, `*.csproj.user`.

**F5. Handoff docs lag the owner-save migration that already ran.** `MEMORY.md:46` and `docs/design/migration-progress-01.md:111` say a consistent copy, export and verified C# import "remain required". `var/owner-migration-20260914/` (10:00: `legacy-snapshot.sqlite`, `timeline-1.json`, `timeline-2.json`, `manifest.json` recording 2 branches / 114 commits / 2 checkpoints) and `var/unity-owner-saves-20260914/migration-verification.json` (`"verified": true`, 10:02) show it ran. Live `var/campaigns.sqlite` mtime is unchanged since 12 Sept, so this was a non-destructive copy. Risk: the next session repeats the export or treats the verified destination as scratch.

**F6. Every Unity artifact is a Development build.** `apps/unity/Assets/Editor/BuildGame.cs:23` `options=BuildOptions.Development` unconditionally. All "build PASS" sizes for Mac/Windows/Linux/WebGL describe debug players. The acceptance checklist notes optimisation only for the browser row. No release configuration exists.

### Medium

**F7. Targeted journey wedges when the arrival action is illegal.** `engine.ts` `travel()`: approach step and `act()` run in one command; if `act` throws (crate already emptied, Tamsin already rescued) the clone is discarded, the movement is lost and `s.navigation` stays set, so every `advance` fails identically until an explicit `stop`. Reproduced. Fix: pre-validate the arrival action at `navigate`, or on arrival failure commit the step, clear navigation and emit `TravelStopped` with the reason.

**F8. DM adapter receives the mutable working state.** `engine.ts` `dm.interpret(s, …)` is handed the `structuredClone` that will be committed; `proposal.basis/stakes/intent` are unbounded on the live path (capped at 3000/6000 only on import). Pass `publicScene(s)` or a frozen copy; bound strings in `validateRuling`. Cheap now, expensive once a real adapter exists.

**F9. C# parity pinned to V8 arithmetic that is not bit-identical.** `packages/engine-csharp/Runtime/Geometry.cs:15` `Math.Sqrt(...)` ports `geometry.js` `Math.hypot`; sample over game-domain coordinates: 3421 of 8920 pairs differ by ≥1 ulp. Distances feed strict comparisons (A* `f<best`, approach `OrderBy(cost)`, `fraction=1/d` before 6-decimal quantisation, illumination `>=.065`). `Engine.Commands.cs:31` `Math.Round(v,6,AwayFromZero)` vs `toFixed(6)` differs near .5 boundaries. Fixtures happen not to hit a flip. Decision needed: port V8's algorithm, or declare C# the oracle once TS is frozen (recommended).

**F10. .NET regex `$` accepts a trailing newline JS rejects.** `OfflineDM.cs:34-50` `^…$` with `RegexOptions.ECMAScript` on untrimmed input: `"yes\n"` with a pending ruling → `accept` in C#, clarification in TS. Use `\z` or trim. Also `string.Normalize` under IL2CPP WebGL and `ToLowerInvariant().Normalize(FormD)` vs `toLowerCase().normalize('NFD')` are untested cross-runtime (no accented/Spanish fixture input).

**F11. Parity fixtures have blind spots.** `tests/migration/reference-v1.json`: 13 utterance strings, one ending, no HP-0 step, no `bell-consequence`/`keeper-challenge` trigger, no `EnemyMoved`, no `talk`/`inspect`/`attack` navigate actions. Restore/fork/reuse tested C#-vs-C# only. The comparison itself is strong (full state, events, rejection message+status, public scene). `var/migration-check-latest.log` contains only npm output, not the C# runner's evidence.

**F12. C# serializer inherits global Json.NET defaults.** `SaveJson.cs` `Stringify`, `Contracts.Clone`, `JObject.FromObject`, `ToObject<State>` all use `JsonSerializer.CreateDefault()`, which honours `JsonConvert.DefaultSettings`. Any Unity code setting camelCase/null/date handling globally changes every hash → "Save checksum failed" on every save. Pin an explicit `JsonSerializer` instance.

**F13. Malformed archives surface as generic 500s / raw exceptions.** `store.ts:76-86` parses `r.state` without checking it is a string (→ `SyntaxError`, generic message). `SaveJson.cs:78-84` checks integrality/finiteness but not sign/range: `"rng":-1`, `"seed":4294967296`, `"dc":10.5`, `"map":[{}]` throw `OverflowException`/`JsonSerializationException`; `GameSession` shows the raw message. `Visibility.cs:31` `(string?)e.data["speaker"]` throws if speaker is an object. Rollback is correct everywhere; messaging and rejection parity are not. `tests/store.test.ts:15` covers hash/version/root tampering, not shape.

**F14. Archive root is "first checkpoint by rowid"; C# copies it.** `store.ts:79-91`; `CampaignStore.cs` import/replay. MEMORY.md records that deleting all checkpoints made owner timelines unexportable. No schema-level root record. Fix once, in C#.

**F15. Browser persistence can wedge the session busy forever.** `DurableStore.jslib` handles `onerror/onsuccess/onabort` but not `request.onblocked`/`db.onversionchange`; `BrowserPersistence.Transaction` sets `Busy=true` and waits indefinitely. Everything is gated on `!Busy`, no message shown.

**F16. Native smoke mode not gated to development builds.** `RuntimeSmoke.cs:13` boots on `--dm-smoke` in any build (`BrowserRuntimeSmoke` is correctly `DEVELOPMENT_BUILD`-only). `GameSession.cs:30` protects saves (throws unless `DM_UNITY_SAVE_DIR`), but a release binary still writes screenshots/result files to an arbitrary path, reads `args[index+1]` unchecked, and quits.

**F17. Art bake toolchain only in ignored `var/`.** `tools/migration/bake-art.mjs:7`, `bake-icons.mjs:6` `require('../../var/art-toolchain/node_modules/@napi-rs/canvas')`. A fresh clone cannot regenerate `Resources/Art` or `Items.json`.

**F18. Store-path performance traps.** `store.ts:54-59` restore reuse scan parses and hashes every branch head (each with the full log) inside `BEGIN IMMEDIATE`. `SqliteStorage.cs:44` `Scan` uses `substr(key,1,length(?))=?`, which cannot use the unique index → full scan on every list/restore/export. Both compound with F3.

### Low

- `WorldView.cs:47` infers the map variant from `map[7][11]`, which is `'?'` under fog; wrong terrain until revealed, then an abrupt swap. Presentation only.
- `GameInterface.cs`: Esc and the Stop button call `Send("stop")` directly instead of the idle-safe `StopTravel()`; `if(typing)return;` runs before the Esc branch so Esc cannot close a modal from the composer.
- WebGL `ImportDialog` closes before the async result is known; a failing import loses the pasted text. `GUIUtility.systemCopyBuffer` is unreliable on WebGL.
- `GameSession.Mutate` `Reject` does `queued.Clear()`; a queued Load/utterance behind a failed draft flush vanishes with only the first error shown. `SubmissionPending` can stick `true` if `Send("utterance")` runs while `!Ready`.
- Legacy `move` ignores entity occupancy; `enemyTurn` can step the keeper onto the bell/inscription tile.
- `facts.alarm` is exposed by the projection; documented as intentional but it is a DM-side counter. Flag for the secrets review.
- Prototype-key targets (`target:'constructor'`) reach `act()` via `mapping[c.target]`; harmless, and TS/C# return different 400 messages.
- State hashes are not portable across runtimes (C# field order differs from TS). Chains stay valid because each runtime hashes its own bytes; nothing documents it.
- Idempotency is byte-equality of `JSON.stringify` in TS (`store.ts:33`) and order-insensitive `DeepEquals` in C#.
- Client retry only on `TypeError` and skips the state refresh when the retry fails; corrupt shelf rows render `undefined`; `list()` skips the version check `read()` enforces.
- Tooling: `check-csharp.sh` dies silently without `dotnet`; `smoke-windows.ps1` does not check the result file exists; `SaveImport` leaves `.staging-*` on failure; `BuildGame.cs:14` rewrites a tracked `.meta` on every build; smoke temp dirs never removed.

## 4. Documentation claims audit

Verified against files: 40 traces / 325 steps, 768 draws (6 seeds × 128), 15 geometry cases, 4 archives + 2 hash cases, 55 tests, 13 browser checks (9 storage + 4 file), 7 Mac smoke results all `passed:true`, `sqlite3.dll` present (3,285,504 bytes, SHA-256 matches its README), Win64-only importer, Linux soname `libsqlite3.so.0` in `SqliteStorage.cs:15`.

Not verifiable from the repository: SQLite ZIP SHA3-256 (zip not retained); "Chrome displayed PASS" (no persisted artifact); every "screenshot inspected".

Inconsistencies:

| Where | Issue |
| --- | --- |
| `README.md:9` vs progress doc | "browser verification remains in progress" vs "Chrome displayed PASS". |
| `docs/ARCHITECTURE.md` | "no migration implementation yet" while a verified owner-copy migration exists under `var/`. |
| `MEMORY.md:36` vs progress doc | Linux build size 202339501 vs 202339502. |
| MEMORY, progress, acceptance | 71 run-together tokens ("all325", "across40", "loopback3213", "SDK10.0.401", "npm55"). Looks like a generator stripping the space before digits. |

`docs/design/migration-acceptance-01.md`: 24 rows, none marked complete (honest). Hard evidence: C# parity, no Node dependency in players, atomic saves, Windows DLL, macOS smoke. Narrative only: browser reload PASS, screenshot inspections. Entirely open: Windows/Linux runtime, user-driven file picker, CI/release tooling, Git baseline, default-launcher switch.

## 5. Done well

- Server: loopback bind, Host allowlist before URL parsing, static allowlist with no traversal surface, token + same-origin on every POST, no CORS, strict CSP with `frame-ancestors 'none'`, 8 MB streamed body cap, generic messages for non-game errors, export as token-protected POST only.
- Projection: seed, RNG, variant, precedents, queue, delivered, explored, proposal, event payloads (except speaker allowlist) and unseen entities omitted; LOS conservative and symmetric; light combines torches and lantern with falloff.
- Unity session: scope captured at enqueue and re-checked at dequeue (`RequireScope`), sound under the single-threaded model; `ExportCommitted` waits and re-checks; IndexedDB revision check inside the readwrite transaction, loser fails closed; jslibs use `textContent` only, no `eval`/`innerHTML`; `ArchiveFiles` strict UTF-8, `FileMode.CreateNew`, `Flush(true)`, token-matched callbacks; `link.xml` preserves Engine + Newtonsoft for IL2CPP.
- Migration tooling: export/import refuse to overwrite (`mkdirSync` + `wx`, existing-destination refusal), verify after a real close/reopen, use temporary directories, never touch the live database except as an explicit read-only source. Smoke scripts use `mktemp -d`; the Python server is a strict loopback path allowlist.
- Test runner (`tests/migration/CSharp/Program.cs`) throws on every discrepancy and exits non-zero.

## 6. Strategic observations

1. The migration is porting a spike including its known limits (snapshot-per-command, first-checkpoint root, scripted DM). Parity was the right first goal; the moment to replace the snapshot model is before more content and saves accumulate on the new engine.
2. Two engines in lockstep double the cost of every rules change (edit TS, re-capture fixtures, re-verify C#). Declare C# the engine of record and freeze TS as a reference oracle for the existing fixtures.
3. The product's first priority (creative freedom, a real DM) has had no engine-side movement. The two structural gaps in section 2 do not depend on which rules the interview approves, so they are the right pre-interview engine work.
4. Platform claims are ahead of evidence for Windows/Linux and behind it for the owner-save migration. Both are documentation lag, cheap to fix.

## 7. Recommended order of work

1. First Git commit today (F4). Copy `var/migration-baseline` and both owner-migration directories off this volume.
2. Update `MEMORY.md` and `migration-progress-01.md` to record the owner-save export and verified C# import (F5). Fix the README/ARCHITECTURE inconsistencies and the run-together numbers (section 4).
3. Declare C# the engine of record; freeze TS as fixture oracle. Record the decision in `docs/ARCHITECTURE.md`.
4. Design, on paper first, the asynchronous persisted proposal pipeline and the declarative effect vocabulary (section 2). Read-only scene view for the adapter, bounded strings, typed proposal schema (F8).
5. Replace snapshot-per-command with events plus periodic snapshots in the C# store; move draft persistence out of the revision stream (F3, F18).
6. Fix F2 (interruption leak) and F7 (wedged journey) with regression tests; pin the Json.NET serializer (F12); fix regex anchoring (F10); add a real archive root record (F14).
7. Release build configuration (F6); gate `RuntimeSmoke` (F16); track the art toolchain dependency (F17).
8. Broaden parity fixtures (F11): incapacitation, every ending, every effect and rejection path, at least one Spanish and one accented input. Capture the C# runner output in a log.
9. Make the scenario data-driven (entities, affordances, facts, light sources as content) before generating adventures.

Constraints that still apply: do not regenerate checked-in oracle fixtures to hide a C# discrepancy; re-capture them deliberately after an intentional rules change and say so. No paid API calls. No touching `var/campaigns.sqlite`, the baseline backup or the owner-migration directories except as read-only sources.

## 8. To the code agent: a parallel-work hand-off is requested

The owner wants a second agent (Claude, this reviewer) to start working in parallel with you. Before that can happen safely, please write **`docs/review/handoff-to-parallel-agent-01.md`** containing everything the second agent needs, and nothing that is already in AGENTS.md, README.md or ARCHITECTURE.md. Keep it factual and current; distinguish owner decisions from your proposals. Specifically:

1. **What you are working on right now and next.** Exact files and directories you consider yours for the coming sessions, so the second agent does not touch them. State whether the Unity project (`apps/unity`, its `Library/`) is open in an editor; two processes must not import the same Unity project concurrently.
2. **Ownership of shared documents.** Who edits `MEMORY.md`, `docs/design/migration-progress-01.md` and `docs/design/migration-acceptance-01.md`. Proposal: you keep them; the second agent writes to `docs/review/` and `docs/design/*-claude-*.md` and hands you one-paragraph summaries to merge.
3. **How to run everything, verified today.** `npm run check`, `npm run test:http`, `./tools/migration/check-csharp.sh` (including the sandbox escalation you needed and the single-process compilation trick), `./tools/migration/build-unity.sh <target>`, `tools/migration/smoke-native.sh`, and the exact steps to re-capture `reference-v1.json` / `legacy-archives-v1.json` deliberately. Note which of these must never run concurrently with your work.
4. **Design decisions already taken that are not written down**, especially anything about the C# store schema, `IStorage`, the `Transaction`/`Scan` contract, `SaveJson` canonical form, the Unity `GameSession` queue, and the browser `DurableStore` record layout. The second agent will design the event-sourced store and the async proposal pipeline against these.
5. **The owner-save migration status**: what ran at 10:00–10:02 today, where the verified C# destination is, and what is still pending (reconciliation, switching the default launcher, anything else).
6. **Open questions you want answered** or decisions you want the owner to make.
7. **A task list for the second agent**, in priority order, chosen from section 7 above plus anything you would rather delegate. For each task: goal, files it may touch, files it must not touch, done-when, and how you want the result handed back (new file under `docs/review/`, a patch description, or direct edits to code you are not editing). Good candidates that do not collide with Unity presentation work: the Git baseline (F4), the async proposal pipeline and effect vocabulary design (section 2), the event-sourced C# store design (F3/F14/F18), and the pure-engine fixes F2/F7/F12/F10 with their tests.

Do not stop your current task to do this; finish the step you are on, then write the hand-off. If you disagree with any finding above, say so in the hand-off with the evidence; the reviewer will re-check rather than argue.
