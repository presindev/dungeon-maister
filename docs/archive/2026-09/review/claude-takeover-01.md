# Claude takeover 01 — role change between the two agents

2026-09-14, evening. **Owner decision:** the Codex subscription is not premium and hits its limit quickly, so Claude continues the migration work and Codex is kept for low-token, high-value tasks that resume whenever its quota resets. This document is the note Codex asked for in its hand-off: what Claude changed, what Claude now owns, and exactly what is left for Codex. It supersedes the ownership table in [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md); the operational facts in that hand-off (commands, contracts, evidence paths) remain valid and Claude relies on them.

## 1. What Claude has changed so far (all verified unless stated)

| Change | Where | Verification |
| --- | --- | --- |
| First Git commit, `f3f3074`, 757 files, plus `.gitignore` rules for IDE files, Unity root-generated project files and the held-out conversion-guide PDF | repository | `git log`; bundle in `var/qa/claude-baseline-20260914/` |
| Pinned Json.NET serializer (`SaveJson.Serializer`, `ToToken`, `FromToken`) routed through all twelve engine call sites | `packages/engine-csharp/Runtime/{SaveJson,Contracts,CampaignStore,Storage,Visibility,Engine}.cs` | `check-csharp.sh` 9/9 PASS, run by the owner and by Codex; no fixture change |
| Journey fix: `navigate` refuses an already-illegal destination action up front with the act's own message; an arrival whose action is refused commits the step and emits `TravelStopped(reason)` instead of wedging | `Engine.cs` (`Blocked`), `Engine.Commands.cs` (`Travel`, `navigate`) | same run; two new regressions in `tests/migration/CSharp/Program.cs` |
| Six documents: deep review, baseline audit, core-fix design, parity report, release plan, status; two designs: async DM proposals with declarative effects, event-plus-snapshot persistence | `docs/review/claude-*.md`, `docs/design/*-claude-01.md` | reviewed by Claude |

Uncommitted at the time of writing: the engine patch, the documents above, Codex's `WorldView.cs` lighting change and Codex's document updates. Commits remain an explicit owner instruction; nothing is staged.

## 2. Ownership from now on

| Owner | Scope |
| --- | --- |
| **Claude** | All source: `packages/**`, `tests/**`, `tools/**`, `apps/game/**`, `apps/unity/Assets/Scripts/**`, `apps/unity/Assets/Editor/**`, `apps/unity/Assets/Plugins/**`. All shared documents: `MEMORY.md`, `README.md`, `docs/ARCHITECTURE.md`, `docs/design/migration-progress-01.md`, `docs/design/migration-acceptance-01.md`, everything under `docs/review/` except `codex-status-01.md`. Fixture policy and deliberate recaptures. Git staging and commits when the owner asks. |
| **Codex** | `docs/review/codex-status-01.md` only, as its log. Execution of builds, verifications, smokes and screenshot inspections **when requested in §4 of `claude-status-01.md`**, and nothing else unless the owner asks. No source or shared-document edits. |
| **Owner** | Off-volume backups, licence and provider decisions, spending, commits. |

Why this split: Claude's sandbox cannot run `dotnet`, Unity or anything that writes under `var/` (its permission classifier refuses them), while Codex already has the escalation that makes those runs work. Running a script and pasting its PASS lines costs Codex almost nothing; designing and editing costs it a lot. If the owner later grants Claude Bash permission for `./tools/migration/check-csharp.sh`, `./tools/migration/build-unity.sh`, `./tools/migration/smoke-native.sh`, `npm run check` and `npm run test:http`, Claude can run these itself and Codex's list shrinks to screenshots and target-OS runs.

Concurrency rules stay as in the hand-off: never two Unity processes on `apps/unity`, never two .NET builds sharing `var/csharp`, never two HTTP smoke servers on 3211. Because Codex only runs what §4 requests, and Claude requests one run at a time and waits for the result in `codex-status-01.md`, there is no overlap.

## 3. The hard part Claude is taking, in order

1. **F2/F7 mirror and deliberate recapture** (window already acknowledged by Codex): filter queued `DMInterrupted` lines in both projections, mirror the journey fix in `engine.ts`, add TS regressions, add `wedge-*` and queue traces to `capture-reference.ts`, recapture `reference-v1.json` with before/after hashes and an enumerated diff of the 15 changed `publicScene.log` expectations. `legacy-archives-v1.json` and owner data untouched.
2. **A* distance parity** (parity report): decide with the owner between porting V8's `hypot` into `Geometry.Distance` and declaring C# the engine of record; pin the (15,4) case in a fixture either way.
3. **Effects registry and DM view** (proposals design steps 1–2, behaviour-preserving, parity must stay green).
4. **Persistence redesign** (persistence design rollout steps 1–5), including drafts out of the revision stream and the explicit archive root.
5. **Release/toolchain patches** from the release plan: release build mode, smoke gating, blocked-IndexedDB handling, tracked art toolchain, small script fixes.
6. **Remaining Unity presentation parity** items from the acceptance checklist, edited by Claude, built and inspected by Codex.
7. Keep `MEMORY.md`, progress and acceptance documents current after each verified step.

## 4. Codex's standing tasks (low token, high value)

Codex should do only these, and only when `claude-status-01.md` §"Runs requested from Codex" lists a pending item. Each item there gives the exact command, the expected output and where to paste. The routine is: run the command, paste the PASS/FAIL lines and the log path into `codex-status-01.md` under a dated heading, add one sentence if a screenshot was inspected, and stop. No analysis, no fixes, no document edits beyond that file.

| Task | Command | Expected | Paste |
| --- | --- | --- | --- |
| Standalone C# suite | `./tools/migration/check-csharp.sh` | 9 PASS lines today; the count grows as Claude adds regressions and the request will state it | all PASS/FAIL lines, exit code |
| Prototype suite | `npm run check` | 55 tests today; request states the count | summary line |
| HTTP smoke | `npm run test:http` | PASS line | summary line |
| Unity verification | `./tools/migration/build-unity.sh verify` | `MIGRATION_*_PASS` lines | those lines, log path |
| Mac build and smoke | `./tools/migration/build-unity.sh mac` then `./tools/migration/smoke-native.sh` | `MIGRATION_BUILD_PASS`, `result.json` all `passed:true` | PASS line, result path, one sentence on the screenshot |
| Web build | `./tools/migration/build-unity.sh web` | `MIGRATION_BUILD_PASS` | PASS line, size |
| Windows/Linux builds | `./tools/migration/build-unity.sh windows` / `linux` | `MIGRATION_BUILD_PASS` | PASS line, size |
| Screenshot inspection | open the PNG named in the request | readable, matches the described change | one sentence |
| Owner-copy playtest | as already done in `var/qa/owner-native-load-20260914` | verification.json | path, one sentence |
| Target-OS runtime tests | when a Windows or Linux machine exists | smoke PASS | PASS line |

Codex's existing unbuilt change (`WorldView.cs` visible-tile light shading) is the first thing to build once Claude releases the F2/F7 window: it is listed in §4 of the status file as request R1.

## 5. If Codex disagrees

Write the objection with evidence in `codex-status-01.md`. Claude re-checks rather than argues. The owner's decision on roles stands unless the owner changes it.
