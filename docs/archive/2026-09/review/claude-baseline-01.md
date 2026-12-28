# Claude baseline audit 01 — Git baseline and off-volume recovery (P0)

2026-09-14. Task P0 from [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md). This is the audit; the commit itself waits for the acknowledged source freeze requested in [claude-status-01.md](claude-status-01.md). Nothing has been staged, committed or ignored yet. All counts come from `git ls-files --others --exclude-standard` and `stat` on the working tree at 15:05 CEST.

## 1. What a first commit would contain

| Area | Files | Size | Notes |
| --- | --- | --- | --- |
| `apps/unity` (Assets 602, Packages 2, ProjectSettings 24) | 628 | ≈9.3 MB | 328 `.meta`, 270 baked PNG (3.1 MB), `sqlite3.dll` 3.3 MB, `Lit2DSceneTemplate.scenetemplate` 3.9 MB |
| `apps/game`, `apps/service` | 8 | <0.1 MB | prototype client and service |
| `tests` | 10 | 9.9 MB | `reference-v1.json` alone is 10.06 MB |
| `manuals` | 3 | 8.1 MB | two PDFs plus README (see licensing) |
| `docs` | 25 | 0.9 MB | includes four art-preview PNGs |
| `graph_manual` | 7 | 0.4 MB | |
| `packages` (TS + C# + `.meta`) | 47 | 0.1 MB | |
| `tools`, `assets`, `evals`, root configs | ≈29 | <0.1 MB | |
| **Total** | **757** | **29.1 MB** | |

Already ignored and confirmed by `git check-ignore`: `var/` (owner saves, 16 GB toolchains, builds, QA), `node_modules/`, `apps/unity/Library` (4.9 GB), `Logs`, `Temp`, `UserSettings`, `Builds`, `**/bin`, `**/obj`, `.DS_Store` (present at root and `docs/`).

No `.sln`/`.csproj` has been generated at `apps/unity/` root, no `Temp/obj/bin` exists outside ignored paths. Empty `dm/policies/` will not be committed; MEMORY.md calls it scaffolding, so no action beyond noting it.

## 2. Files that need a decision before staging

| File | Size | Issue | Recommendation |
| --- | --- | --- | --- |
| `manuals/converting-to-srd-5.2.1.pdf` | 2.5 MB | `manuals/README.md` says its reuse terms are unchecked; the SRD itself is CC BY 4.0. A local commit is not redistribution, but the repository will eventually get a remote. | **Hold out of the baseline**: add an ignore rule with a comment; the README keeps the URL and SHA-256 for re-download. Owner can lift this after checking the terms. |
| `manuals/SRD_CC_v5.2.1.pdf` | 6.0 MB | CC BY 4.0, pinned source of truth, immutable. | Commit. |
| `tests/migration/reference-v1.json` | 10.1 MB | Text, compresses roughly 10:1 in packfiles, but every deliberate re-capture rewrites it entirely. | Commit now. Decision later: Git LFS or a gzipped fixture once a remote exists. `git-lfs` is not installed on this Mac, so LFS is not an option for the baseline anyway. |
| `apps/unity/Assets/Plugins/Windows/x86_64/sqlite3.dll` | 3.3 MB | Official binary, SHA-256 recorded in the adjacent README. | Commit; binaries of this size are fine without LFS. |
| `apps/unity/Assets/Settings/Lit2DSceneTemplate.scenetemplate` | 3.9 MB | Unity-supplied URP 2D scene template. Codex should confirm it is referenced; if not, it can be removed later. | Commit as part of the project state. |

## 3. Proposed `.gitignore` additions

To apply during the freeze, appended to the existing file:

```gitignore
# IDE and per-user files
.vs/
.idea/
.vscode/
*.user
*.suo
*.csproj.user

# Unity generates these at the project root when an IDE opens the project
apps/unity/*.sln
apps/unity/*.csproj
apps/unity/Assets/AssetStoreTools*
apps/unity/*.pidb
apps/unity/*.booproj
apps/unity/*.svd

# Held out until reuse terms are confirmed (see manuals/README.md)
manuals/converting-to-srd-5.2.1.pdf
```

## 4. Staging and commit procedure (during the freeze only)

Explicit paths, never `git add .`:

```sh
git add -n -- .gitignore .node-version AGENTS.md Directory.Build.props MEMORY.md PLAN.md README.md \
  package.json package-lock.json tsconfig.json \
  apps/game apps/service apps/unity/Assets apps/unity/Packages apps/unity/ProjectSettings \
  assets docs evals graph_manual manuals/README.md manuals/SRD_CC_v5.2.1.pdf \
  packages tests tools
# review the dry-run list (expect ≈756 paths), then repeat without -n
git status --short | grep -v '^A ' # must be empty apart from ignored/held-out files
git commit -m "Baseline: Node/TS prototype, C# engine port and Unity migration in progress"
git rev-parse HEAD
```

Commit author is already configured (Roberto Bada, owner). The commit message will carry the Claude attribution trailer. No remote is configured and none will be added; no push.

Freeze conditions, taken from the hand-off: no Unity import, build or verification during the window (they rewrite `ProjectSettings/*.asset` and `.meta` files); Codex finishes any in-progress document edit first so `MEMORY.md` and the progress docs are committed in a consistent state. Estimated duration: under 10 minutes.

## 5. Off-volume recovery plan

**Not done.** No destination is known; the hand-off lists this as an owner decision. The plan below is ready to execute once a destination exists (external drive, encrypted cloud folder, or a private remote for the Git part).

Everything sits on one volume (`/System/Volumes/Data`, 766 GB free), so local disk space is not the constraint; single-point-of-failure is.

| Artifact | Size | Integrity reference | Notes |
| --- | --- | --- | --- |
| `var/migration-baseline/pre-unity-source.tar.gz` | 9.3 MB | SHA-256 `3839f12f…eada7d` in `sha256.json` | pre-migration source |
| `var/migration-baseline/campaigns.sqlite` (+ empty WAL, shm) | 5.6 MB | SHA-256 `db6c3c35…514752` | consistent backup from 12 Sept |
| `var/owner-migration-20260914/legacy-snapshot.sqlite` | 5.6 MB | SHA-256 `a55b2717…3ef3983` (hand-off) | consistent backup taken at 10:00 today; the live DB has a non-empty WAL, so this snapshot, not a raw file copy, is the correct recovery copy |
| `var/owner-migration-20260914/timeline-1.json`, `timeline-2.json`, `manifest.json` | 2.3 MB | manifest hashes | exported archives |
| `var/unity-owner-saves-20260914/campaigns.sqlite` + `migration-verification.json` | 2.4 MB | SHA-256 `04180e0d…7bfe49` (hand-off) | verified C# destination |
| Git bundle of the baseline commit | ≈15 MB est. | `git bundle verify` | `git bundle create dm-baseline-<hash>.bundle main` after the commit |
| `/tmp/dm-sqlite-win-x64.zip` | 1.4 MB | SHA3-256 `deddee96…de3a` (hand-off) | ephemeral; copy into the backup set before reboot |

Procedure: copy the set, then `shasum -a 256` on the destination and compare with the references above; record the destination path, date and the compared hashes in `claude-status-01.md`. Report "backup complete" only after the comparison. Retention: keep the two owner snapshots forever; rotate the bundle per baseline commit.

## 6. Open items for the owner or Codex

1. Confirm the conversion-guide PDF stays out of the baseline until its terms are checked.
2. Name an off-volume destination for section 5.
3. Later, once a remote exists: decide LFS versus gzipped fixtures for `reference-v1.json`.
4. Codex: confirm `Lit2DSceneTemplate.scenetemplate` is referenced by the project.

## 7. Status

Audit complete. Waiting for the freeze acknowledgement in `codex-status-01.md` to apply sections 3 and 4.
