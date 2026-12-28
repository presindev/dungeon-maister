# Persistence design 01 — store growth, drafts, archive root, indexed scans

Task P3 from [handoff-to-parallel-agent-01.md](../review/handoff-to-parallel-agent-01.md); answers findings F3, F14, F18 of [deep-review-01.md](../review/deep-review-01.md). 2026-09-14. Design only: no schema, API, fixture or owner-store change was made. Each item is marked **present** (how it works today), **proposed** (this design) or **decision needed**.

Evidence was produced with pure-function probes (`createCampaign` + `resolveAction`, no SQLite) kept outside the repository, plus size metadata of the owner export manifest and archive records (no state content was read). Probe scripts: reviewer scratch `p3/growth.ts`, `p3/growth2.ts`; rerunnable by any agent from the numbers below.

## 1. Problem statement

**Present.** Every committed command stores the complete serialized `State`, which contains the complete event `log`. The record row (`r/…` in C#, `commits` in TS) holds `request`, `events`, `state`, `hash`, `previous_hash`; the head (`h/…`, `branches`) holds the same state again; each checkpoint holds it a third time. Draft-only `ui` commands go through the same path and increment `revision`.

Measured with a realistic synthetic session (walk between two tiles, talk every seventh command, answer interruptions; "drafts" = four `ui` commands per gameplay command, mimicking typing pauses):

| Gameplay commands | Drafts | Records | Final state bytes | Log bytes in state | Cumulative bytes written | Avg record |
| --- | --- | --- | --- | --- | --- | --- |
| 100 | 0 | 100 | 24,032 | 20,829 | 1,362,598 | 13,626 |
| 500 | 0 | 500 | 109,076 | 105,863 | 28,016,445 | 56,033 |
| 1,000 | 0 | 1,000 | 215,374 | 212,169 | 109,226,324 | 109,226 |
| 100 | 4 per cmd | 496 | 24,353 | 21,130 | 6,783,660 | 13,677 |
| 500 | 4 per cmd | 2,496 | 110,427 | 107,192 | 141,126,416 | 56,541 |
| 1,000 | 4 per cmd | 4,996 | 218,436 | 215,210 | 552,268,329 | 110,542 |

Fitted growth exponent of cumulative bytes (500 → 1,000 commands): **1.96** without drafts, **1.97** with drafts. Storage is quadratic in gameplay commands because each snapshot carries the whole log (about 1.7 events and 125 bytes of log per gameplay command). Drafts multiply the constant: a `ui` command adds no log entry, so its snapshot is "only" the current state size, but it is written on every typing pause.

Everything that is not `log` is stable at about **3.5 KB** (fresh state 3,036 bytes; map 391 bytes; explored map 391 bytes when populated).

Owner data (metadata only): timeline-1 archive is 2,247,881 bytes for 110 records. Per-record `state` grows from 3,806 bytes (first) to 28,613 bytes (last); the 110 states sum to 1,859,697 bytes, that is **83% of the archive**. All `events` sum to 24,961 bytes and all `request`s to 19,584 bytes: the authoritative content of the whole timeline is about 45 KB, **2% of the archive**. The remaining bytes are head and checkpoint copies of the same states.

Projection: a 20-hour session at the current `advance` cadence (180 ms per map unit while travelling) plus talk, at even 20% travel time, is on the order of 50,000 to 80,000 commands. Under the present model the final state alone would be roughly 10 MB and cumulative writes tens of gigabytes. The 8 MB import cap (TS `server.ts`, C# `ArchiveFiles`) would be exceeded by the head state itself.

Two independent causes must both be addressed: (1) the log lives inside the state, so the state is unbounded; (2) the state is stored per command.

## 2. Target model

### 2.1 Take the log out of the state

**Proposed.** `State.log` becomes derived data, not authority. The authoritative history is the ordered sequence of event records. The state keeps only what rules read from the log today (nothing, after checking: `engine.ts` writes to `s.log` and never reads it; the client and Unity journal read `publicScene.log`). The public scene keeps a `log` field for compatibility, served from the event records (last N narrative events plus paging) rather than from the state.

Consequences:

- State size becomes constant (~3.5 KB in this room; grows only with real world content).
- `validateState`'s `log.length<=100000` bound moves to the event store.
- `publicScene`/`Visibility.PublicScene` need a second input (recent events). This is a public-scene contract change for `apps/game` and `apps/unity` (Codex-owned consumers): coordinate before implementation.
- Checkpoint identity (`CheckpointIdentity` hash with branch/revision normalised) becomes cheaper and no longer depends on narrative text.
- The "delivered narrative is player knowledge" rule (ARCHITECTURE.md) is preserved: events are still recorded at commit; only the storage location changes. F2 (undelivered interruption text) is fixed independently by emitting on delivery.

### 2.2 Per-command records without full state

**Proposed record** (`e/campaign/branch/<zero-padded revision>` in the KV layout, see §5):

```json
{"revision":57,"command":"k57","request":"<canonical command JSON>","events":"<canonical events JSON>",
 "patch":"<canonical RFC 7396 merge-patch from state[56] to state[57], log excluded>",
 "stateHash":"<sha256 of canonical state[57] without log>","previousHash":"<stateHash of 56>",
 "engine":"csharp-0.2.0","rulepack":"experimental-situation-v1","adapter":{"kind":"offline","recorded":true}}
```

Record size in this room is a few hundred bytes (command ~150, events ~250, patch ~200–400 for position/clock/rng/revision/facts changes; a full `entities` array replacement is ~600 when an entity changes).

**Proposed snapshot** (`s/campaign/branch/<revision>`): full canonical state (without log) plus hash. Written: at revision 0 (root, §4), at every checkpoint, at head (always current, `h/…` unchanged), and every **K = 50** commands. K is a storage/latency trade: recovery of an arbitrary revision applies at most K patches (~K × 0.3 KB read, microseconds). Tune by measuring restore latency once the C# implementation exists; K only affects speed, never correctness, because every record carries `stateHash`.

**Head** (`h/campaign/branch`): unchanged shape (`state`, `hash`) so `Read`/`List` are untouched; add `snapshot` (revision of the last full snapshot) and `high` (event high-water mark = revision).

### 2.3 Reducers, re-execution or patches

Three ways to rebuild `state[n]` from `state[n-1]`:

**(a) True event reducers** `applyEvent(state, event)`. Requires every state change to be expressed as an event. Today the engine mutates state directly and emits events as narration; of the 29 event types, many are purely informational (`Moved` and `TravelArrived` carry positions in `data`, but `Inspected`, `NPCSpoke`, `DMSpoke`, `Resumed`, `TravelStopped`, `ConversationReady`, `TurnStarted` carry text only) and several state changes have no event at all (`clock` ticks, `rng` advance, `explored` updates, `ui.draft`, `navigation`, interruption queue transitions, `facts.alarm`). Making reducers authoritative means rewriting the engine's mutation model and doubling every rule (do it, then describe it as an event). Highest cost, highest risk of divergence, and it would have to be redone when the interview changes the rules. **Not recommended now.**

**(b) Command re-execution from the nearest snapshot** through the deterministic engine. Works today because RNG state is in the state and the offline adapter is a pure function of (state, text). Zero new code in the engine. Two hazards: (i) any rules fix changes re-execution of old records, so old segments can only be verified up to the last snapshot before the fix; (ii) an LLM adapter is not re-executable. Hazard (ii) is solved by the P2 design: the adapter's output becomes a **recorded proposal that is itself a command input** (a `resolveProposal`-style command whose payload is the accepted proposal), so re-execution feeds the recorded proposal and never calls a model. Until P2 lands, records must carry `adapter.recorded` so a replayer refuses to re-execute records that would need a live adapter.

**(c) State patches** (RFC 7396 merge-patch of the canonical state, arrays replaced whole). Rebuild = apply patches, verify `stateHash`. Independent of engine version and of the adapter; trivially portable between C# and TS (a merge-patch applier is ~30 lines); patches are computed from the two states the store already has in hand at commit time. Cost: a few hundred bytes per record; no semantic meaning (a patch is not an event).

**Recommendation: (c) as the storage format, (b) as an audit tool, (a) deferred.** Patches make restore, retry and import independent of the engine version, which matters because the rules are about to change after the interview. Re-execution stays available as `Verify(campaign, branch)`: from each snapshot re-run the recorded commands with recorded adapter outputs and compare `stateHash`; a mismatch after an intentional rules change is expected and is reported against the `engine` tag on the record, not hidden. Reducers become worthwhile only when the state grows large enough that patches are no longer small; revisit then.

Exact-retry dedup (`Command ID reused…`) is preserved: a retry of the latest command returns the head; a retry of an older command rebuilds `state[n]` from the nearest snapshot plus patches and returns it, byte-identical to the original because canonical JSON is deterministic.

## 3. Drafts

**Present.** The composer sends a `ui` command with `draft`/`addressee` after every typing pause; the engine bumps `revision`, the store writes a full record and head; Unity's `BrowserPersistence` exports the whole `MemoryStorage` twice and rewrites the single IndexedDB record. `ui.draft` and `ui.addressee` are part of `State`, included in checkpoints, archives and checkpoint identity (`Restore` deliberately reuses a head that differs only by draft and revision).

**Proposed.**

- New key `d/campaign/branch` → `{"seq":<monotonic int>,"draft":"…","addressee":"…","updatedRevision":<game revision when written>}`. Written in its own storage transaction with compare-and-set on `seq` (a stale tab or a delayed queue entry cannot overwrite a newer draft). Never bumps `revision`, never writes a record or head.
- `State.ui` stays in the schema for compatibility but is **no longer written by the store**; the session merges `d/…` into the scene it shows. Checkpoints: **do not** include the draft (a checkpoint is a game position; the composer text belongs to the session). Archives: include the current draft as an optional top-level `draft` field so a transfer between desktop and demo carries the unsent text. Restore: if the reused head has a draft, keep it; a fork starts with the checkpoint's empty draft.
- The `ui` command type is kept accepted for one version so old clients and old archives keep working, but the store routes it to the draft key instead of the record path. **Decision needed:** deprecate `ui` in the next save version, or keep it as the wire format for draft writes.
- Browser envelope: today one IndexedDB value `{revision, json}` holds the whole store, so a draft costs a full-store rewrite. Move to **one IndexedDB object per KV key** in the same object store (key = KV key, value = string), with a small `meta` object `{revision}` that carries the CAS counter. A transaction writes only the touched keys plus `meta`; the revision check stays exactly where it is (inside the readwrite transaction, abort on mismatch), so the multi-tab guarantee is unchanged and the 13 plugin checks keep their meaning. `MemoryStorage` gains a "dirty keys" list so `BrowserPersistence` sends a delta, not `Export()`. Full-store `Export()` remains for archive export and the smoke runner.
- Draft writes in the browser can be coalesced: at most one pending draft transaction, newer text replaces the queued one. Gameplay transactions are never coalesced.

Growth effect: draft persistence drops from one full snapshot per pause to ~100 bytes per pause and zero records.

## 4. Archive root

**Present.** Import and replay use `checkpoints[0]` as the branch root (`store.ts`, `CampaignStore.Import/Replay`), relying on insertion order of the checkpoint scan. Deleting all checkpoints makes a timeline unexportable/unreplayable ("Archive lacks a branch root checkpoint"). MEMORY.md records this already happened to the owner's saves.

**Proposed.** Explicit root record `root/campaign/branch` → `{"seed":…, "create":{"id":…,"options":{…}} , "state":"<canonical initial state>", "hash":…, "parent":{"campaign":…,"branch":…,"revision":…,"checkpoint":…}|null}` written by `Create` and by `Restore` when it forks (with `parent` naming the source). Root is a snapshot at revision 0 and is immutable; checkpoint deletion never touches it. Export puts `root` in the payload; import validates `records[0].previousHash == root.hash` and `records[0].revision == root.revision + 1` against it, exactly the check done against `checkpoints[0]` today.

Migration of existing archives (`slice-0.1.0`): derive the root from `checkpoints[0]` when its hash matches `records[0].previous_hash`; when there are no records, from the head; when there are records but no matching checkpoint, **refuse with** "This archive has no branch root; it was exported after its checkpoints were deleted and cannot be verified." The owner's two migrated timelines each carry one checkpoint (manifest: `checkpoints: 1` for both), so both derive a root.

## 5. Indexed scans and key layout

**Present.** `SqliteStorage.Scan` runs `substr(key,1,length(?))=? ORDER BY sequence`, a full table scan; `MemoryStorage.Scan` is a linear filter. Callers rely on **insertion order** for: `List()` (`Scan("h/").Reverse()`, newest campaign first), `Checkpoints()` (newest first), `Restore` candidate order (newest head first; only affects which identical head is reused, and identical heads are interchangeable), `Import/Replay` root = `checkpoints[0]` (removed by §4), `ExportSnapshot` records (already re-sorted by `revision`, so order-independent), `DeleteParty` (order-independent).

**Proposed.**

- Keep the KV shape (one table, `IAtomicStorage` unchanged) but make prefix scans indexable: `WHERE key >= ? AND key < ?` with the upper bound = prefix with its last character incremented (all keys are ASCII `[a-z]/[A-Za-z0-9_-]`, so `prefix + '0'` where `'0'` is `'/' + 1` is exact for the `x/campaign/branch/` prefixes). SQLite uses the `key` UNIQUE index for the range and sorts by `sequence`; add `CREATE INDEX IF NOT EXISTS entries_key_seq ON entries(key, sequence)` if the sort shows up in profiles. `MemoryStorage` can switch to a `SortedList` keyed by key with a secondary insertion counter, or stay linear (it holds one browser store).
- Record keys embed a zero-padded revision (`e/c/b/000000057`) so a range scan already yields revision order and `ExportSnapshot` needs no re-sort. Dedup lookup by command id needs a second key: `x/campaign/branch/<commandId>` → revision (tiny). This is one extra `Put` per commit.
- Where insertion order is semantic (`List`, `Checkpoints`), sort explicitly by a stored `createdSeq`/`sequence` field in the value rather than by scan order, so the contract no longer depends on storage-engine behaviour. `IAtomicStorage.Scan` may then document order as unspecified.

## 6. Versioning and compatibility

- **Save version** bumps to a new tag (proposal: `slice-0.2.0`, same `rulepack`). Stores and archives at `slice-0.1.0` are readable by the new C# code through a copy migration; the old code fails closed on the new version, as today.
- **Import of `slice-0.1.0` archives** (including the two owner timelines): validate exactly as today (hash chain over full states), then convert: root from `checkpoints[0]` (§4), one patch record per legacy record computed from consecutive legacy states with `log` removed, `stateHash` recomputed over the log-less canonical state, snapshots every K plus at checkpoints, event records taken verbatim from `events`. Legacy `hash`/`previous_hash` values are kept on the record as `legacyHash` so the imported bytes remain auditable against the original archive. The journal is rebuilt from the union of event records (`events` of each record already contain every log entry with its id).
- **Export back to the TS prototype:** **decision needed.** Not recommended: once C# is the engine of record (deep-review §7 step 3) the prototype only needs to read its own `slice-0.1.0` archives, which are preserved untouched. If required, a down-converter would have to re-inflate full states (possible from snapshots + patches) but cannot reproduce byte-identical legacy hashes because C# field order differs (handoff §"C# store and serialization").
- **Rollback:** identical to the tooling pattern already used this morning: never rewrite the source store; migrate into a fresh destination directory; verify by re-exporting and comparing canonical content; promote by directory move. The `slice-0.1.0` destination `var/unity-owner-saves-20260914` stays untouched; a `-v2` destination is created next to it.
- **Owner archives acceptance test:** import both migrated owner timelines into the new layout; `Verify` (re-execution) must match every `stateHash` because the engine has not changed for these records; re-export and confirm the head state (log-less) equals the legacy head state with `log` removed; confirm the rebuilt journal equals the legacy `log` entry-for-entry; confirm a checkpoint restore at each legacy checkpoint reproduces the legacy checkpoint state.

## 7. Growth targets

Derived from the probe (per gameplay command: ~1.7 events, ~125 bytes of narrative per event, ~150 bytes of request) and the proposed record layout (~0.9 KB per gameplay record including patch and hashes; ~0 for drafts):

| Session | Commands | Present model (cumulative) | Proposed (records + snapshots) |
| --- | --- | --- | --- |
| Owner timeline-1 | 110 | 2.25 MB archive | ≈ 0.12 MB |
| 1,000 gameplay + 4,000 drafts | 5,000 | 552 MB | ≈ 1.0 MB |
| 20 h, 20% travel | ~60,000 | tens of GB | ≈ 55 MB uncompressed, ≈ 8–10 MB gzip |

Targets to adopt: store growth **linear in commands at ≤ 1 KB per gameplay command**; head state **≤ 16 KB** regardless of history; restore or retry of any revision **< 50 ms** on desktop; export of a 20-hour session **< 100 MB** uncompressed.

Two follow-ups outside this design are needed to reach the 20-hour figure: (1) `advance` commits one map unit per record; a journey command that commits a whole uninterrupted path as one record (positions in `events.data`) cuts travel records by 10–30× without changing authority (interruption checks still run per step inside the engine); this is an engine change for the P1/P2 lane. (2) The 8 MB import cap must become a streaming or chunked import, or archives must be gzip (`.json.gz`) with the cap applied to the decompressed size. **Decision needed** on cap and compression.

## 8. Test matrix, rollout, tradeoffs, decisions

Test matrix (C# first, headless):

| Area | Cases |
| --- | --- |
| Patch round-trip | For every fixture trace step, `apply(patch(a,b), a) == b` canonical; hash equality; arrays replaced whole; `null` deletion semantics. |
| Snapshot cadence | K = 1, 2, 50; restore at every revision equals re-execution result; K change on an existing store is safe (new snapshots only). |
| Dedup | Retry latest, retry older-than-K, retry with different payload → 409; both backends. |
| Drafts | CAS conflict, coalescing, no revision change, archive carries draft, checkpoint does not, restore keeps head draft. |
| Root | Create, fork, delete-all-checkpoints then export/replay/import succeed; legacy archive without checkpoint refused with the specified message. |
| Legacy import | Both owner archives (copies) and the four synthetic `legacy-archives-v1.json` archives: import, `Verify`, re-export, journal equality, checkpoint restores. |
| Scan | Range scan equals substr scan on a store with adversarial keys (prefix-sharing campaign ids); `List`/`Checkpoints` order by stored sequence. |
| Browser | Per-key delta envelope: partial write aborted on CAS mismatch leaves all keys unchanged; reload reads the same store; 13 existing plugin checks still pass; one blocked/`onversionchange` case (F15) once that fix lands. |
| Growth | Re-run the probe against the new store: cumulative bytes exponent ≈ 1.0; head size constant. |

Rollout order:

1. Log out of state + public-scene `log` from events (coordinate scene contract with Codex; TS prototype untouched or given a thin compatibility shim).
2. Patch records + snapshots + `stateHash`; `Verify` tool; dedup rebuild. New save version.
3. Explicit root; legacy import converter; owner-archive acceptance run into a fresh destination.
4. Draft key + CAS; `ui` routed to it; archive `draft` field.
5. Indexed scans and stored ordering.
6. Browser per-key envelope and delta writes (Codex-owned files; hand over a patch description).
7. Journey command and archive compression/cap (separate decisions).

Unresolved tradeoffs:

- Patches carry no meaning; anything that later wants semantic history (memory/retrieval, PLAN §11) must read events, which is the intended source anyway.
- Per-key IndexedDB writes increase transaction count per commit (touched keys + meta) but shrink bytes by two orders of magnitude; IndexedDB handles multi-put transactions atomically, so no correctness change.
- Removing `log` from `State` breaks byte-level parity with the TS oracle for state hashes; parity checks must compare log-less states plus separate event sequences. The TS reference generator needs a small change or a post-processing step in the C# comparison. Coordinate with the fixture policy.

Decisions needed (owner or Codex):

1. Adopt patches (c) as storage format with re-execution as audit, per §2.3.
2. Save version tag and whether the TS prototype gets a compatibility shim or is frozen at `slice-0.1.0`.
3. Deprecate the `ui` command or keep it as the draft wire format.
4. Archive compression and the import cap for long sessions.
5. Whether a journey command (one record per uninterrupted path) is acceptable to the P1/P2 lane.
6. K = 50 as the initial snapshot interval.
