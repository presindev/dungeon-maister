# Dungeon mAIster — cross-session handoff

Latest operational action (2026-09-12): reopened the local game at the owner's request after the technology discussion. Started the regular server at http://127.0.0.1:3210 and opened the default browser. Saves were preserved. Check process availability in future sessions.

**Updated:** 2026-09-14, authorized Unity/C# migration in progress.  
**Current direction:** interview results are still pending. Owner explicitly deferred further combat mechanics/experience until interview and rule decisions; other UI/art work continues. See [direction-02.md](docs/design/direction-02.md) for current decisions, implementations and proposals. The owner requested and authorized a Larian-inspired movement, interaction, menu/inventory and vision pass, then a playable handoff. Implemented changes and evidence are in [exploration-01.md](docs/design/exploration-01.md). Next input: resume the project and owner playtest of these changes; do not require interview intake before unrelated fixes.

This file preserves project context, not automatic model-internal memory. Root [AGENTS.md](AGENTS.md) instructs the next agent to read it. New user instructions and new evidence supersede historical status below.

Palette preview parity completed (2026-09-14): local Art toggle switches original Moonwater/Autumn ember world sprites and dialogue portrait, resets across timeline/shelf changes and does not issue a command. Unity verification, npm 55 tests, Mac build and isolated native smoke passed; smoke compares complete exported archive before/after preview. `var/qa/mac-palette/palette-preview.png` inspected; result/player log retained. Other target builds remain older. Claude requested baseline freeze and P1 core lease; acknowledgements live in `docs/review/codex-status-01.md` and must be checked before any edit/build.

## Where we stand

### Active Unity migration — 2026-09-12

Owner explicitly instructed **do the migration**. Scope remains complete existing one-room functionality on C#/Unity, desktop plus browser demo, recoverable saves, cross-platform build/verification tooling. No new rule approval or paid calls. First implementation progress: ignored source tarball and SQLite backup via backup API in `var/migration-baseline/`; integrity check passed, SHA256 manifest recorded. Existing source remains untracked (no Git baseline commit yet). Do not recreate/overwrite the original backup.

Latest implementation (2026-09-13): [migration progress and remaining work](docs/design/migration-progress-01.md). C# core now ports contracts/validation, seeded room, full original command resolution, scripted DM, navigation and visibility; **325 complete command comparisons across40 traces**, 768 RNG draws and15 geometry cases passed. Shared CampaignStore plus memory/native SQLite adapters implement atomic commands, retries, checkpoints/reuse/forks, deletion, archive import/export and replay. Both backends passed save tests including120 repeated restores each; native SQLite disk reopen/rollback passed. Four synthetic TS SQLite archives imported/replayed/retried/continued in C#; JS-compatible UTF-16/hash edge case fixed. Last original prototype checks: all55 tests and temporary-store HTTP smoke passed. Owner saves untouched. Final migration suite also passed after stricter raw archive shape validation and relocating generated C# output. Changed documentation links and Unity manifests validated.

SDK10.0.401 lives in ignored `var/toolchains/dotnet`. Domain targets netstandard2.1/C#9, test runner net10.0. Run `./tools/migration/check-csharp.sh`; on this sandbox restore/build needs escalation (sampled blocked worker connections; single-process/no-shared compilation helps). `Directory.Build.props` moves C# generated output to ignored `var/csharp` so Unity doesn't import generated assembly attributes from package obj folders. No runtime Node wrapper is planned.

Unity6000.3.22f1 AppleSilicon revision1c726e1fb402 is installed as a verified project-local editor at `var/toolchains/unity-6000.3.22f1/Unity/Unity.app`. **Owner confirmed Personal license active; successful builds verify licensing. Do not ask again.** Unity's own runtime passed all325 command comparisons and four SQLite archive continuation cases (`var/unity-verification.log`). Mac development player built successfully and isolated runtime smoke passed creation, persisted draft, interruption, reply, checkpoint and archive export (`var/qa/mac-first/result.json`, screenshots inspected). No owner saves touched. Original art is rasterized into Resources through `tools/migration/bake-art.mjs`; runtime world and UI Toolkit composer/shelf/panels now exist. Retina UI scale/menu framing fixes await a new player check.

Browser persistence now has a staged memory backend plus IndexedDB commit callbacks and revision conflict checking; actual browser durability tests remain pending. Official signed WebGL module installed. First web build failed because the local Unity toolchain inherited root package.json `type:module`, treating Unity's CommonJS preprocessing scripts as ESM. An ignored `var/toolchains/package.json` CommonJS boundary fixes this environment collision; rebuild succeeded (`MIGRATION_BUILD_PASS`,139237004 bytes). Chrome loaded and visibly rendered the shelf on loopback3212; actual input/reload/save checks remain pending because native UI control then returned noWindowsAvailable. This is a development build, not the optimized demo. `tools/migration/build-unity.sh` preserves the toolchain boundary and exposes all build/verification entry points. Preserve this boundary in setup tooling. No Windows/Linux builds or runtime checks yet.

Latest save-flow hardening (2026-09-14): queued commands/checkpoints/restores capture their original campaign and branch and reject execution after a timeline switch. Actual Unity regression simulates a delayed command behind a queued switch, verifies409 rejection and unchanged destination archive (`MIGRATION_SCOPE_PASS` in `var/unity-verify.log`). Full325 Unity command comparisons and four SQLite archive continuations passed again. `npm run check`55 tests and isolated HTTP smoke passed. Current Mac/web artifacts predate this fix; rebuild before delivery. Browser export while a save is pending and full asynchronous queue/draft behavior still need work.

Archive export hardening: `ExportCommitted` waits for pending writes/queued operations, checks the captured timeline and then exports. The modal keeps copying disabled while waiting; synchronous export also rejects busy state. Unity regression confirms no early archive exposure and exact archive delivery after save completion (`MIGRATION_EXPORT_PASS`), with scope/full engine/archive suites passing again. Browser shelf re-observed successfully, but native canvas clicks again fail noWindowsAvailable; no browser durability claim. Existing player builds still predate these fixes.

Real-browser persistence evidence: `tools/migration/serve-storage-check.py` serves an allowlisted test page on loopback3213. Chrome executed the actual DurableStore.jslib transaction code (only database name substituted with a unique disposable test DB): fresh load, committed save/read, stale rejection, preserved data, concurrent writers exactly one winner, injected quota failure rejection and rollback all passed. Browser full Unity-to-JS integration/reload remains unverified. Latest WebGL rebuild includes scope/export fixes and passed (139240895 bytes, `var/unity-web.log`); npm checks55 passed. Mac artifact still predates these fixes.

File transfer implementation (2026-09-14): `ArchiveFiles.cs` adds UTF-8 disk imports (8 MB boundary), unique non-overwriting flushed exports to Documents/Dungeon mAIster/Save transfers; desktop import has a Unity folder/file browser. `ArchiveFiles.jslib` adds browser download and native file selection with request-token callbacks, cancellation and size checking. Import selection fills the review field before explicit import. Unity disk tests and full suites pass; Chrome harness passed all13 storage/file checks, including exact Unicode bytes, selection token, oversize and cancellation. Harness intercepts download/input click to supply synthetic files: actual OS picker and C#/JS integration still require play testing. Web rebuild succeeds with controls; native player rebuild pending. npm55 and temporary HTTP smoke pass.

Actual native/WebAssembly integration (2026-09-14): rebuilt Mac with file controls passed isolated runtime smoke (`var/qa/mac-transfer/result.json`); scene screenshot inspected and readable at1440x900. `BrowserRuntimeSmoke` is DEVELOPMENT_BUILD/WebGL-only and requires an explicit unique dm-smoke token; BrowserPersistence selects a separate RuntimeTest database before opening storage. It imported the actual synthetic Mac archive, saved draft+checkpoint, performed full browser reload, compared exported archive byte-for-byte, recovered draft, continued a UI command and imported the resulting archive into an independent C# store. Chrome displayed PASS. Harness uses public Session APIs, not actual mouse/keyboard gameplay, and does not exercise OS file-picker clicks. No owner saves opened. Built-in UnityWebRequest module added for local fixture loading. Smoke fixture copied to ignored web/qa/native-export.json after build; reproducible fixture copy/setup should be scripted.

Windows/Linux official Mono modules downloaded from verified Unity release links and Apple installer signatures passed. Extracted to local editor PlaybackEngines. Windows development player build reports PASS (187699460 bytes) but **sqlite3.dll not yet bundled**, so do not claim runnable Windows support. Linux build still pending. SQLite official download page reports3.53.4 x64 DLL archive SHA3-256 deddee963c810d1eeac3ce5e15c7c41da21a1c54d7a39cf54fbf577d2f50de3a; need obtain metadata/binary, verify hash and platform-only packaging. Two unrelated read/download approval reviews failed from reviewer model capacity; Windows module retry succeeded after official-link verification. SQLite metadata request remains unexecuted. These are infrastructure review failures, not user rejection or risk findings.

Desktop packaging update: official SQLite3.53.4 Windows x64 ZIP downloaded and published SHA3 verified; bundled DLL SHA256 recorded in Plugins/Windows/README.md. Windows rebuild passed190990318 bytes; inspected actual packaged DLL checksum and PE x86_64 architecture. Importer Win64-only, Editor/other targets disabled. Linux first cross-build passed202339501 bytes; changed native binding to runtime libsqlite3.so.0 (system runtime required, not bundled) and rebuild underway. No Windows/Linux runtime checks yet. Added isolated smoke-native.sh and smoke-windows.ps1; shell syntax checked, actual Mac execution underway, PowerShell unexecuted. Full standalone C# and npm55 checks passed. Prior auto-review capacity failures resolved on retry; no remaining download rejection.

UI parity progress: WorldView now renders public-map-only path previews and object selection rings for hover/F selection, clears stale hover outside viewport, and caches preview endpoints. Native screenshot `var/qa/mac-feedback/navigation-feedback.png` inspected: both path and ring render. Added [migration acceptance checklist](docs/design/migration-acceptance-01.md) covering original scope and remaining verification gaps.

Panel cancellation now calls a scoped StopTravel that checks navigation when dequeued: queued journeys are cancelled, idle cancellation does not alter the timeline. Inventory/journal/saves and modal opening flush drafts and cancel travel; modal input blocks movement and automatic advances. Unity tests confirm queued cancellation and inert idle stop; full engine/archive regressions pass. Rebuilt Mac smoke drives the actual UI Toolkit composer value-change and OpenPanel inventory method, confirms persisted+visible draft and cleared navigation, then completes interruption/checkpoint/export route (`var/qa/mac-panels/result.json` PASS). This is programmatic UI-controller evidence, not physical mouse/keyboard QA. npm55 and temporary HTTP smoke pass. Web/Windows/Linux artifacts predate these latest UI fixes. Next UI gap: illustrated inventory slots/details and contextual labels match original source.

Inventory parity: original SVG icons and exact item presentation text are baked by `tools/migration/bake-icons.mjs` into Resources/Art/item-*.png and Resources/UI/Items.json. Unity inventory now has12 slots, selectable item/category/detail views, persistent item selection, lantern toggle and a return-to-composer action for described uses. No new mechanics. First screenshot exposed shrinking icons and pale-on-white composer text; both corrected. Rebuilt native smoke collects3 items, preserves draft through inventory, and captures selected lantern details; `var/qa/mac-inventory-layout/result.json` PASS and inventory.png visually inspected. Current Mac build includes fixes; other targets need refresh. Native controller tests do not claim actual mouse/keyboard UI coverage. npm55 and metadata/icon reference checks pass. Next: contextual action labels/completed-object handling, journal/palette parity, owner-copy saves, production browser packaging and target runtime checks.

Context parity: public visible targets now include visible Iona for mouse/F/E selection and selection rings. Context labels match original (Take supplies, Clear silt, Take bell, Read inscription, Leave shrine); completed crate/rescue/sluice actions are hidden; friendly/defeated guardian attack button hidden. Iona offers Talk only, routed to composer without navigation. Engine legality unchanged. Full Unity regressions pass; native smoke checks emptied-crate and companion buttons, screenshot `var/qa/mac-context/companion-context.png` inspected with composer visible, result PASS. npm55 pass. Other platform artifacts remain behind current Mac UI changes.

Owner-save intake read-only: default legacy var/campaigns.sqlite currently contains2 branches,114 commits,2 checkpoints. No data changed or copied in this intake. Next create a new consistent backup via SQLite backup API, export all branches from the copy, and import/verify in a distinct C# destination; never overwrite baseline backup or live legacy saves.

Owner-save copy migration completed on 2026-09-14 at 10:00–10:02 CEST. `tools/migration/export-legacy-saves.ts` opened the live database read-only, used SQLite backup into new `var/owner-migration-20260914/`, checked integrity, exported every branch and verified replay/totals. `tools/migration/CSharpSaveImport` imported into a new staging directory, closed/reopened native SQLite, replayed every branch and matched every complete exported archive before promoting to `var/unity-owner-saves-20260914/`. Result: 2 timelines, 114 commits, 2 checkpoints. Verification report: `var/unity-owner-saves-20260914/migration-verification.json`, timestamp `2026-09-14T08:02:01.0372010Z`. Treat both directories as protected owner artifacts, never scratch. Snapshot SHA256 a55b2717be2b158aa76e36ab4d6f28558dab9268c97dcc71fd51a887b3ef3983; destination DB SHA256 04180e0d123b1ff427a6cb6f67b608ac7465637920df39ce6d4b8b52727bfe49. This supersedes earlier pending-copy notes. Live saves and original baseline untouched. Still pending: normal Unity-load/owner playtest on a further copy, any later legacy-write reconciliation, and deliberate launcher/store-path switch. Original npm launcher is unchanged.

Parallel handoff written: [Claude task allocation](docs/review/handoff-to-parallel-agent-01.md) records ownership, coordinated edit/build windows, verified commands, store/session contracts, protected owner artifacts and prioritized tasks. Codex continued the pre-existing journal parity work only: premise, categorized entries and original filtering now match the browser journal, without the previous 60-entry cutoff. Unity full verification, npm 55 tests and rebuilt Mac native smoke passed; screenshot `var/qa/mac-journal/scene.png` inspected with composer/draft visible. Result and player log retained alongside it. Other platform builds still predate these presentation changes. Palette preview remains next; no Claude core-edit/fixture/Git freeze acknowledged yet.

Parallel-agent handoff requested by owner after Claude's deep review. Codex retains Unity presentation/session/build ownership and shared handoff documents; Claude receives explicit bounded tasks in `docs/review/handoff-to-parallel-agent-01.md`. Do not independently begin the review's recommendations; follow ownership/coordination there. Offline DM hardening is owner-deprioritized.

Still required: browser build/runtime/durability checks, UI input and presentation parity, robust queued-command scope and file transfer, owner-copy launch reconciliation, Windows/Linux packaging and target tests, maintenance/release tooling, measured budgets and owner playtest. Migration remains active and incomplete. Original prototype remains the default launcher. No Git baseline commit yet; preserve recovery tarball and saves.



### Technology research — 2026-09-12

Owner accepted Unity 6.3 LTS direction and asked migration readiness. [Readiness plan](docs/design/migration-readiness-01.md): product/stack ready, technical setup pending. No Unity/C# project, no Unity/Hub in checked standard app locations, no Unity/dotnet on PATH; exact patch unpinned. Sources remain untracked; establish baseline and consistent save backup before conversion. Fresh `npm run check` passed all 55 tests, strict typing and browser syntax. No Unity/OS visual checks or HTTP rerun; saves untouched. No install or migration performed.

**Owner selected option A: our renderer-independent C# gameplay engine + Unity**, for the full desktop game with a shareable browser demo. This supersedes all earlier “no stack selected” notes. Owner asks Unity 6 versus pre-6; agent recommends **Unity 6.3 LTS**, with an exact maintained patch pinned during setup and URP 2D presentation. Official Unity support/release pages checked: 6.3 LTS is supported through December 2027. Version recommendation is not an owner-confirmed exact patch. No Unity install, migration, benchmark or paid call has occurred yet.

Current decision entry point: [technology decision brief](docs/design/technology-decision-01.md). Owner requested final options before choosing. Brief consolidates requirements, final rankings, discussion/report index and remaining unknowns; PLAN recommendations reconciled to C#/Unity. Reports summarize substantive discussion, not a verbatim transcript; exact primary-link provenance for earlier Owlboy/Castle Crashers technology claims is not fully preserved and is explicitly qualified. No stack selection yet.

Report reconciliation: updated [stack shortlist](docs/design/stack-shortlist-01.md) to the latest greenfield rankings, marked older research recommendations as superseded, and added [desktop maintenance, Unity versus Three.js, and 2D assessment](docs/design/desktop-maintenance-01.md). These now capture the latest discussion, with sources and explicit untested/proposed boundaries. Local documentation links checked; no game-code changes or test rerun.

Latest owner constraints: ignore existing TS code/migration cost when ranking; owner expects AI to perform maintenance and asks about Windows/Linux/macOS. Revised greenfield agent ranking from the conversation: full web — TS/Phaser, C#/Unity, TS/Babylon; desktop+web demo — C#/Unity, C#/Godot with hosted demo authority, TS/Phaser/Electron. This supersedes the earlier shortlist order; no stack selected. Maintenance assessment: feasible with shared headless core, OS adapters, automated builds and actual per-OS runtime/graphics tests; AI execution does not remove test infrastructure, signing/accounts or owner product/release responsibility. No platform support or autonomous maintenance pipeline has been implemented; no spending authorized.

Owner clarified shortlist scenarios: **full web game**, and **full desktop game with an easily shared browser demo**. [Ranked combinations](docs/design/stack-shortlist-01.md): web — TS/Phaser/Node, Godot GDScript with hosted C# core, TS/Babylon/Node; desktop+demo — Godot/C# with web-compatible GDScript presentation and hosted demo core, Unity/C# with web build, TS/Phaser/Electron. Godot preference assumes online hosted demo is acceptable; Unity rises if local browser C# simulation without a separate simulation server is a firm priority. These are agent recommendations; neither stack nor hosting has been selected/authorized. No benchmark or implementation. Documentation-only link/content check.

Latest language reassessment: owner challenged retaining TS and requested alternatives research. [Engine language study](docs/design/engine-language-research-01.md) distinguishes reuse from technical superiority. Revised agent preference for a **new desktop/Godot core is a renderer-independent C# library**, if the optional web demo can use hosted authority. Godot's C# export restriction does not prohibit a C# server behind a GDScript browser client. Rust is the alternative for explicit native/Wasm local-core requirements; TS remains credible and economical with Three.js/Babylon. No measured TS performance ceiling, comparative benchmark, stack selection or migration. Earlier blanket advice to retain TS authority is superseded by this conditional assessment. Documentation/content checked; no game tests required or run for this research.

Owner explicitly settled that **we will build our own dedicated gameplay engine**; the open decision is its complementary presentation technology. This means game-specific deterministic rules, creative-action validation, world consequences and persistence, not authorization to build a complete graphics/platform engine. Current agent recommendation remains **Godot with typed GDScript** for integrated authoring and a possible shared web demo, keeping the TypeScript authority separate. Three.js remains viable but brings more presentation/tooling assembly; documentation quantity has not been measured and is not a selection criterion by itself. No presentation technology has been selected by the owner.

Latest follow-up: owner is exploring a smaller browser demo alongside the full installed game and asks about a dedicated engine. Desktop priority remains confirmed; shared web delivery is under consideration. Updated agent proposal if retaining that demo path: evaluate **Godot with typed GDScript**, superseding the desktop-only C# recommendation for this scenario. Build game-specific domain systems on an existing rendering/editor engine; no full custom-engine rewrite recommended. See the research report's follow-up for backend/demo packaging and migration implications. No new engine, platform port or paid calls implemented.

Owner requested deep research, then explicitly chose **“Prefer an installed desktop game”** on 2026-09-12. Installed PC/Mac is now the primary target; browser delivery is no longer required. [Research report](docs/design/technology-research-01.md) records the comparison and updated agent recommendation: evaluate Godot 4 with C# for the client, retaining TypeScript authority and SQLite initially. The owner selected the platform, not an engine or rules rewrite. No engine installs, migration, comparative benchmarks or paid calls occurred. Documentation links/content checked; game tests were not rerun for documentation-only changes.

A locally runnable **one-room engineering prototype** exists. It is not the complete 3–4 hour adventure, a demonstrated 20–30 minute tactical session, or an approved D&D implementation. The offline DM is scripted; no real model provider is integrated. No paid model/image calls were made and **no paid API budget is approved**.

The user has authorized implementation and independent progress while the expert response is pending. Their most important criteria are **creative freedom and an adventure that feels uniquely theirs**. Reliable state and saves support those goals; the current scripted vocabulary is a temporary spike, not the desired experience.

### Current main-menu visual update — 2026-09-11

Owner requested matching the main menu to the accepted-for-now game art. Rebuilt the shelf with an original decorative river/shrine illustration using the same actor renderer, blocky title lettering, moss/parchment panels, brass New story button and clear Import save / Delete party actions. New-story dialog uses the same palette; mobile layout stacks. Menu illustration has no campaign state or hidden facts. In-game UI is not rethemed by these menu-scoped styles.

Native Canvas [menu art preview](docs/design/art-preview/menu.png) was rendered and visually inspected; reproduction is included in `tools/render-art.mjs`. Full browser layout is not screenshot-verified (earlier Safari Computer Use access was denied). Strict checks and 55 tests passed, including menu drawing in art checks and existing shelf cancel/confirm deletion coverage. Existing local service serves changed static files on refresh; no save modifications in this menu task.

### Current saved-party deletion — 2026-09-11

Owner clarified that the remaining shelf entries also needed deletion and requested main-menu party deletion. Deleted all current local save rows in one verified transaction: 5 branches, 332 commits and 1 checkpoint; zero remain. Counts had changed since the earlier checkpoint-only operation. This current explicit reset supersedes the earlier instruction to preserve those campaigns; future saves are not authorized for automatic deletion.

Implemented Delete party on each shelf card with confirmation naming the party and explaining that every timeline/progress/checkpoint is removed. Session-token/same-origin-protected POST deletion, transactionally scoped to campaign ID, safely retryable. Other campaigns remain intact; old command retries cannot recreate a deleted party. UI clears that party's local draft references and refreshes the shelf. Regular service restarted to load route. Strict checks and 55 tests passed; temporary-save HTTP smoke passed including deletion/authentication/isolation. DOM test covers cancel/confirm; browser visual QA not claimed. The earlier rootless-export limitation no longer affects the removed saves; newly created parties retain their normal Arrival anchor.

### Latest owner feedback and checkpoint deletion — 2026-09-11

Owner said the art “looks better, enough for now”; pause art expansion and await their next fixes. They explicitly requested deletion of **all checkpoints**. Deleted 4 rows from local `var/campaigns.sqlite` checkpoints in a verified transaction; 0 remain. Branch and commit contents were fingerprinted before/after and unchanged. Campaigns/current progress are preserved. This is one-time authorization, not standing permission to delete future saves.

Known current architecture limitation: archive import/replay uses the first checkpoint as its branch root; deleting all checkpoints removes that anchor. Ordinary campaign loading and play still use branches. Do not claim fresh exports from these existing timelines can replay/import until a proper independent archive-root mechanism is implemented. Previously exported files were not modified.

### Current art replacement — 2026-09-11

Owner said “go with it” to the researched replacement direction. Implemented original renderer replacement: distinct map silhouettes, separate illustrated portraits, mossy flagstones/grass, connected masonry, fluted columns, timber bridges, bronze bell under a small roof, quieter vignette and crisp map scaling. No geometry, sight rules, combat or saves changed; no paid calls. This is a first implemented version awaiting owner judgement, not a claim to match the reference games' production art quality.

Actual native Canvas renders were visually inspected and paving revised after inspection: [scene](docs/design/art-preview/shrine.png), [vision](docs/design/art-preview/vision.png), [portraits](docs/design/art-preview/portraits.png). These use synthetic state, not the owner's save or browser UI. Temporary free Canvas QA package installed outside the project with permission; no runtime dependency added. Reproduction: `tools/render-art.mjs`, details in assets/README.md. Strict checks and all 53 tests passed, including portrait drawing in art-state immutability checks. Browser layout QA remains unverified. Refresh the running local game to load static JS/CSS changes; no service restart needed.

### Latest art feedback and reference study — 2026-09-11

Owner rejected the latest art as still ugly. Do not describe that pass or Moonwater concept as accepted. Actually inspected publisher-supplied images for Castle Crashers (title/menu artwork), Stardew Valley, Owlboy and Spirittea (gameplay). [Reference study](docs/design/art-reference-study-01.md) records exact image sources, visual diagnosis and a replacement brief. Proposed direction: overhead pixel-art readability of Stardew/Spirittea, environmental richness of Owlboy, expressive silhouettes informed by Castle Crashers. This is an agent proposal, not final owner selection. Current flat grid/box scenery and interchangeable rig need replacement, not another trim patch. No paid generation or further renderer changes in this study.

### Dialogue, art and deferred combat — 2026-09-11

- Owner wants Baldur’s Gate-like turn-based combat under the final selected D&D rules, later attacking **any NPC including Tamsin/Iona**, and contextual consequences such as companion departure or villain recruitment. Combat expansion is explicitly deferred until interview/rules decisions. These examples are not implemented thresholds. Ordinary presentation fixes remain independent.
- Implemented a bottom portrait conversation panel using the same free-text composer; Talk chooses the NPC, Iona is accessible through map/party, pending conversations identify the speaker, Back to narration removes the need for the addressee dropdown. Drafts persist through panel/context changes. Public logs expose only allowlisted delivered speaker IDs. Yielded keeper greeting now acknowledges yielding.
- Modest original procedural art detail pass; [Moonwater concept SVG](assets/concepts/moonwater-01.svg) is a proposed expressive character direction for the human artist, not final sprites. Owner references Castle Crashers, Owlboy, Spiritea, Stardew Valley; isometric/elevation/jumping/rope climbing remain exploratory proposals. No paid calls.
- `npm run check`: 53 tests passed; temporary-store HTTP smoke passed. Browser QA blocked: Safari Computer Use was not approved. Concept XML checked; no rendered visual approval claimed. Refresh required after service restart. Player saves were preserved.
- Full decisions, deferred implementation needs and next playtest: [direction-02.md](docs/design/direction-02.md).

### Latest owner playtest — 2026-09-11

- Owner confirmed movement, objects, inventory, journal, visibility and interruptions are OK. Interview remains pending. Regular local service was restarted for testing; check process availability in future sessions.
- Owner could not take the bell; screenshot shows opened channel and a greeting to the keeper, followed by repeated “You stop.” Code review found rejected navigation triggered a stop that masked its error. Client now avoids a redundant stop when no journey exists and preserves the refusal after cancelling an existing journey. Agreement is still required by the experimental engine; a greeting does not negotiate it. Actual saved campaign facts were not inspected or changed.
- `npm run check`: 50 tests passed, including mocked transport rejection coverage; temporary-store HTTP smoke passed. No browser visual verification claimed. Refresh loads the client fix.

### Latest work: exploration and interface pass

- Continuous click-to-travel with diagonal/obstacle routing, smooth visual movement, exact fractional endpoints and automatic approach/action. Interruptions/combat stop the journey; it never silently resumes after dialogue. Engine still uses authored map collision and original mechanics.
- Removed room-object dropdown. Hover highlights, click/right-click opens contextual actions; F/E provide keyboard access. I inventory, J journal, Esc close/stop, / composer. Original SVG item icons, framed inventory, details and shutterable lantern. Composer remains available through panels.
- Server-side sight projection now filters unseen objects/actors and private runtime fields; walls/corners, distance and ambient/local light determine sight. Explored terrain persists. Full archive export is an explicit token-protected POST and intentionally contains authoritative backup state.
- New optional save fields preserve compatibility; fractional positions survive export/import/replay. Snapshot storage growth remains a future long-adventure concern.
- Latest `npm run check`: **49 tests passed** (including one mocked DOM/transport cancellation regression). HTTP smoke verified gameplay/service/save flow using temporary saves. No visual pass is claimed: CUA reported **“Computer Use permissions are not granted”** when selecting Safari, after discovering no browser surfaces.
- At the owner’s session-close request, both the regular game service (3210) and temporary QA service (3212) were stopped with SIGTERM; neither port remains listening. Restart the regular game with `npm start` when requested. Test data used a separate temporary directory; no player saves were reset. No paid calls, rule approvals, trap system or real DM provider were added.

### Last action: user-requested game reset

The user asked to reset the game “as if it was new.” All rows in local `var/campaigns.sqlite` tables `branches`, `checkpoints` and `commits` were deleted in one transaction; the WAL was checkpointed. Read-only verification during this handoff found **0 branches, 0 checkpoints, 0 commits**. Thus the empty shelf is intentional, not data loss. Do not recreate the old playtest campaigns or reset future saves unless asked.

Project sources and playtest documentation remain. Browser local storage was not cleared; old draft entries are scoped to deleted campaign IDs and are not used by new campaigns. Refreshing the game returns to the empty shelf. A server was running on port 3210 at handoff, but process survival across sessions is unknown; inspect/restart as needed.

## Begin the next session with the interview

1. Read the new results alongside [INTERVIEW.md](docs/expert-review/INTERVIEW.md), [PLAN.md](PLAN.md) (especially §§3, 7–8 and 14–16), and [gates.json](docs/expert-review/gates.json).
2. Save the supplied answers faithfully in a clearly named file under `docs/expert-review/` (for example `responses-01.md`). Preserve original wording, question IDs, stated uncertainty and supplied identity/scope. Do not invent unanswered sections, affiliations, review consent or endorsements. Partial results are useful.
3. Produce a separate synthesis: confirmed recommendations; agent interpretation; disagreements with the plan; unanswered questions; concrete implementation consequences. Distinguish published rules, discretionary interpretations, house rules, advice and product preferences. Preserve the original answer file when later revisions arrive.
4. Extract genuine section-C competency questions with provenance. Make a stable development/held-out split (approximately two thirds/one third) **before** retrieval tuning. If the expert supplied too few, record the deficit and continue independent work. Do not pad the set with our tests or owner feedback. Do not feed held-out reference answers into runtime context.
5. Update interview-receipt status and only those gates actually satisfied by the evidence. All K0–K4 and C0 were pending at handoff. Receiving an interview does not blanket-approve vocabulary, extracted facts, mechanics, behavior or paid calls.
6. Before any knowledge-system implementation, read the full general graph manual and ontology appendix, complete the required design notes, and draft a corpus-grounded source-authority/vocabulary proposal. Prepare a small evidence packet for the expert: definitions, dependencies, citations/anchors, uncertainties and proposed scope. Stop before graph population if approval is still missing; continue unrelated implementation.
7. Use the results to prioritize a dependency-closed first SRD scope and meaningful creative-adjudication cases. A real DM quality/cost experiment still requires a concrete bounded plan and owner spending approval before paid execution.

Do not stall on permission to read, summarize, prepare review material or fix independent issues. Ask focused follow-ups only where the new answers leave a material decision unresolved. Do not contact the expert on the owner's behalf without explicit authorization to send a message.

## Confirmed product direction

- Installed PC/Mac game (owner decision 2026-09-12, superseding the browser target; current prototype remains browser-based), single player, one protagonist and DM-managed companions. Player directs tactics; companions retain personalities, beliefs and relationships.
- Medieval fantasy first; original situations, multiple valid resolutions and later continuing parties/worlds. An illustrative shrine encounter is not the mandated plot for every adventure.
- Free-form NPC/DM interaction, always-visible composer, proactive DM interruptions, brief narration over a substantial playable map. No dialogue trees or required command phrases as the final interface.
- Natural-language declarations and visual controls reach the same authoritative engine. Questions/hypotheticals must not spend actions/resources. Novel effects need a recorded, validated ruling; resolved outcomes cannot be fudged.
- English/Spanish target, text first, automated bookkeeping, multiple campaigns, autosaves, reloadable checkpoints and export/import. Current UI is English with only partial Spanish interpretation.
- Codex owns initial art direction and original modular assets. Artist replacement is a later workflow, not a prerequisite. No paid image generation has been authorized or used.
- Proposed corpus is **SRD 5.2.1**, pinned in `manuals/`. The conversion guide is migration reference, not another rules authority. Do not substitute commercial books or treat public availability as redistribution permission.

## What is implemented

| Location | Actual responsibility |
| --- | --- |
| `packages/contracts/index.ts` | Typed state/commands/proposals, runtime validation, version `slice-0.1.0`, rulepack `experimental-situation-v1` |
| `packages/contracts/conversation.js` | Shared mapping of saved interruption IDs to initiating NPCs |
| `packages/worldgen/index.ts` | Pure seeded generator, 23×15 shrine map, three crossing/premise variants, pathfinding |
| `packages/rules/engine.ts` | Pure command resolution, RNG, effects, simple combat, interruption queue, rulings, endings |
| `packages/dm/offline.ts` | Bounded scripted interpreter; `selectDM` refuses non-offline providers |
| `apps/service/store.ts` | SQLite atomic commits, idempotency, checksums, checkpoints, timeline reuse/forks, archives, snapshot replay |
| `apps/service/server.ts` | Loopback HTTP API, allowlisted assets, local session token/CSP, isolated smoke mode |
| `apps/game/` | DOM UI and Canvas renderer; shelf, map, composer, journal, checkpoint UI, draft handling |
| `assets/packs/` and `assets/README.md` | Original Moonwater/Autumn ember palettes, semantic layered rig, replacement contract |
| `tests/` | Engine/store/art regressions and complete-route HTTP smoke test |

The player can collect rope/spade/lantern, rescue Tamsin, open the sluice, negotiate with the Reed Keeper, divert or fight them, take the bell, and leave. Rescue creates witnessed trust; drainage changes the village's fate; theft without drainage endangers it. Incapacitation stops the prototype rather than declaring a D&D death.

The stack deliberately differs from the proposed Phaser/React plan: native TypeScript on Node 26.8.1, no runtime dependencies, original Canvas/DOM rendering. Preserve the engine/render boundary; reassess Phaser when expanding scene complexity. TypeScript 7.0.2 and `@types/node` 26.5.0 are pinned **development** dependencies.

## User playtest and fixes

Evidence: [playtest-01.md](docs/expert-review/playtest-01.md). The owner confirmed game startup, click/WASD/arrows, supply pickup, checkpoint persistence and the peaceful ending **“A bell won, a village spared.”** A screaming diversion also succeeded with a saved d20 of 18.

Three fixes followed and passed regression tests:

1. **Unbounded empty forks:** “Follow this timeline” repeatedly created unused branches. Now **Resume from bookmark** reuses an intact branch at the same checkpoint state (including draft/pending ruling), ignoring branch identity and revision-only UI writes. It forks only to preserve a changed future. Existing forks were preserved by the fix, then all game saves were subsequently removed at the user's explicit reset request.
2. **Conversation context:** plain “I hear you” failed when the default target was DM. Default replies now reach the initiating NPC; the composer labels the target. Quoted acknowledgements work and receive in-character responses instead of internal bookkeeping prose. Explicit NPC targets remain respected. Questions still do not execute actions or dismiss pending decisions.
3. **Contradictory keeper line:** after opening the sluice, the keeper still demanded another road for the river. The challenge trigger now checks the channel fact; their reply acknowledges that the village is safe.

### Essential creative-freedom case

The owner typed: **“I start dancing for the bell keeper trying to make him fall in love with me”**. The offline DM returned its generic unsupported-wording response. The owner expected a difficult roll, with combat on failure and an allied, enamored keeper on success.

Original wording, situation and expectation are in [evals/player-creative-cases.json](evals/player-creative-cases.json), ID `player-dance-001`. This is a **user-supplied development case**, not an expert rules question or blind evaluation.

The prior agent proposed distinguishing attention, attraction, alliance and lasting love, with combat dependent on disposition rather than automatic embarrassment punishment. **That is an agent proposal, not an agreed user restriction or expert ruling.** The desired stakes remain open for contextual/playstyle discussion. No dance/romance system was implemented. Do not paper over the freedom problem with one more keyword or dismiss the user's creative intent.

That earlier interview-first handoff is superseded: the owner is now actively playtesting design/gameplay while waiting for the interview.

## Validation and limitations

Before the exploration pass, code validation was **39 tests passed** plus strict TypeScript and browser-module syntax checks (`npm run check`). Tests include 1,000 map seeds (only three distinct topologies), deterministic resolution, state isolation, 100 repeated restores, disk reopen, preserved drafts/rulings, failed adapter rollback and fresh-store archive restore. HTTP smoke completed the peaceful route entirely through public commands and verified unchanged-timeline reuse plus forking after later changes.

These results are historical evidence, not a substitute for rerunning affected checks after code edits. See [release-report.md](docs/expert-review/release-report.md); its initial 33-test section predates the 39-test follow-up.

Important gaps:

- No approved ontology, populated graph, approved SRD rulepack, real LLM adapter or model quality/cost experiment. The full graph manual/design-note workflow has **not** been completed.
- No arbitrary generated worlds; custom premise is saved as a hook only. The scripted DM is not acceptable proof of broad creative freedom.
- No full D&D initiative/reactions/spells/death saves/leveling; current combat/check numbers are original fixtures.
- Every command stores a snapshot including accumulated logs, causing quadratic storage growth. Replay validates/restores snapshots; it is not a full domain-event reducer. Long-campaign memory/retrieval and migrations are pending.
- Server-side sight projection, fog and basic navigation occupancy now exist (see latest work above). Production animation, elevation, stealth/darkvision rules, a full group formation solver and arbitrary dynamic geometry remain absent.
- Art tests use a recording canvas stub, not screenshot QA. Both packs share a procedural rig; content digests and a full artist-authored atlas swap remain pending.
- Agent browser QA failed because no browser surface was available, then native Chrome control reported window changes and ScreenCaptureKit error `-3811`. The owner's later playtest establishes functional evidence, not a scored visual evaluation. Recheck available tools in a new session rather than assuming this blocker persists.

## Run, repository and operational notes

Project directory at handoff: `/Users/presindev/dev/sapereia/dungeon-maister` (macOS, zsh).

- `npm start` → `http://127.0.0.1:3210`; `npm run dev` watches server sources.
- `npm ci` installs pinned development tools if needed. `npm run check` checks types/syntax and runs the headless suite.
- `npm run test:http` uses port 3211 and a fresh temporary database; it does not touch player saves.
- Normal saves: ignored `var/campaigns.sqlite` plus SQLite sidecars; `DM_SAVE_DIR` selects another directory.
- In the prior sandbox, listening on loopback and accessing the local server from shell required escalation. npm registry access also required escalation. Respect the new session's actual permissions; no paid API authorization follows from permission to run a local server or install free tools.
- Git branch `main` has **no commits**; all project files are untracked. No commit, push or deployment was performed. Preserve the existing working tree and source documents. `git diff` alone will not show these untracked files.
- Empty `dm/policies/` is scaffolding, not implemented runtime policy modules. Planned `knowledge/rules/` artifacts do not exist yet.

## Where to look next

[PLAN.md](PLAN.md) · [README.md](README.md) · [Architecture](docs/ARCHITECTURE.md) · [Expert interview](docs/expert-review/INTERVIEW.md) · [Gates](docs/expert-review/gates.json) · [Coverage](docs/expert-review/coverage.md) · [Source registry](manuals/README.md) · [Owner playtest](docs/expert-review/playtest-01.md) · [Creative case](evals/player-creative-cases.json)

Maintain this handoff as new answers, approvals and work arrive. Keep the full evidence in its own documents; do not turn these historical notes into automatic approvals or permanently freeze an unresolved design choice.

Latest verification: Linux rebuild with explicit SQLite runtime soname passed (202339502 bytes). The new smoke-native.sh completed successfully on Mac with a fresh temporary database. Windows PowerShell and Linux runtime execution remain unverified.
