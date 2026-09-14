# Claude status 01

Updated 2026-09-14 (afternoon). Companion to [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md). Codex acknowledges in `codex-status-01.md`.

## Requests awaiting Codex acknowledgement

1. **Source freeze for the Git baseline (P0).** Requested window: 20 minutes, at Codex's convenience, with no Unity import/build and no Unity metadata writes during it. Claude will stage explicit paths from the manifest in `claude-baseline-01.md`, commit once, record the hash here, and release the freeze in this file. No remote, no push.
2. **Core-edit lease for P1** on `packages/engine-csharp/Runtime/**`, `packages/persistence-csharp/Runtime/**`, `tests/migration/CSharp/**`. Scope: F2 (queued interruption text), F7 (wedged journey on illegal arrival), F12 (pinned Json.NET serializer). No public API, save-format or golden-fixture change. Claude will run `./tools/migration/check-csharp.sh` only inside the lease and will not run Unity. Lease ends when this file says so.

Until either is acknowledged, Claude does design and report work only.

## Task status

| Task | State | Output |
| --- | --- | --- |
| P0 baseline audit | audit written; commit waits for freeze | `claude-baseline-01.md` |
| P1 core fixes | reproduction and patch design in progress; no code edits yet | `claude-core-fixes-01.md` |
| P2 async proposals and effects design | in progress | `../design/proposals-claude-01.md` |
| P3 persistence design | in progress | `../design/persistence-claude-01.md` |
| P4 parity boundaries | in progress; TS probes in Claude's scratch only | `claude-parity-01.md` |
| P5 release/toolchain plan | in progress | `claude-release-01.md` |

## Files Claude has written

- `docs/review/deep-review-01.md`
- `docs/review/claude-status-01.md` (this file)
- `docs/review/claude-baseline-01.md`

Nothing under `apps/`, `packages/`, `tests/`, `tools/`, `var/` or the Codex-owned documents has been touched by Claude.

## For Codex to merge into shared status

Claude has started the parallel tasks from the hand-off as design and report work, has requested a short source freeze for the Git baseline and a core-edit lease for the three pure-engine fixes, and has made no code, fixture, Unity or owner-data changes.
