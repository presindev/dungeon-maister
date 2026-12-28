# First playable engineering slice

C#/Unity migration is in progress alongside this prototype. See [implementation status](design/migration-progress-01.md) for the new headless domain and SQLite packages, passing comparisons and remaining Unity/browser work. The architecture below still describes the currently playable Node/Canvas application.

## Boundaries

`packages/contracts` defines commands, proposals, identities and runtime input checks. `packages/worldgen` builds three seeded shrine situations with different crossings and stakes. `packages/dm` supplies the explicitly scripted offline adapter. `packages/rules` resolves commands against immutable input state. `apps/service` owns SQLite; `apps/game` only receives committed game state.

`packages/scene/visibility.ts` now projects every normal scene response on the server. Unseen entities, internal RNG, generation seed, event payloads, precedents and undelivered interruption queues are omitted. Line of sight accounts for stone occlusion, corners, distance and ambient/local light; previously observed terrain persists as a dim map. Delivered narrative and this scene's committed consequence flags remain player knowledge. Any future secret-bearing fields still require an explicit projection review. Full save archives are intentionally authoritative backups, available through token-protected POST export, not ordinary GET scene responses.

The prototype uses native TypeScript execution on pinned Node 26.8.1 and an original Canvas 2D renderer, rather than introducing Phaser/React for one room. This keeps runtime dependencies and external API calls at zero. This is a deliberate spike-level deviation from the proposed stack, not a decision to replace the full game architecture. The renderer is disposable: grid coordinates, rules, saves, and semantic appearance IDs are independent of it. The exploration pass adds path preview, obstacle/prop-aware navigation, fog and travel interpolation to Canvas. Camera control and full animation sequencing remain future work; reassess Phaser before expanding scene complexity.

## Authority and recovery

Commands carry campaign, branch, expected revision and stable request ID. The service serializes writes with `BEGIN IMMEDIATE`, resolves against the stored head, inserts the command/typed events/result and updates the head in one transaction. SQLite uses WAL and `synchronous=FULL`. An exact retry returns the original result; reusing an ID for different input fails. Model proposals have no database, code or dice access.

The engine is pure; random draws use a pinned 32-bit LCG. Generation and art do not advance the mechanics stream. This RNG is reproducible, not cryptographic. Rolled values, state, rulings and delivered words are saved. A `navigate` command establishes a persisted journey; `advance` commits at most one map unit, with continuous endpoints. Targeted journeys approach and execute their physical action atomically on arrival. Interruptions and combat responses clear the journey; the browser requires a fresh destination after resuming. A UI stop also cancels the initial request if it is still in flight. Legacy integer `move` remains supported. See [exploration design](design/exploration-01.md).

Snapshots are stored for **every command**, alongside domain events and a hash chain. Replay verifies and restores committed snapshots rather than re-running an adapter. This intentionally simple implementation preserves resolved outcomes but has quadratic storage growth because snapshots include the accumulated log. It is suitable for this room, not a long-campaign memory implementation. Replace with event reducers plus periodic snapshots before extending session length; maintain replay/export compatibility or an explicit copy migration.

An immutable checkpoint reopens an intact branch still at the checkpoint state; otherwise it restores onto a new branch. Repeated clicks do not duplicate an unchanged timeline. The original future remains independently selectable. The fork copies only the checkpoint's state and history; pending ruling scope is rebound to the new branch. All client commands remain branch/revision checked.

Archives contain a versioned state, branch commit records, checkpoints and SHA-256 integrity checksum, with no API keys. Import validates checksums, versions, roots and the history chain, and refuses an existing destination timeline. Checksums detect accidental corruption, not malicious tampering. Unknown future versions fail closed; there is no migration implementation yet. An 8 MB HTTP import cap bounds this prototype. Save corruption fails explicitly and intact checkpoints can recover via the service; the shelf recovery UI is still pending.

The composer saves a draft before submitting its utterance. Draft-only writes do not advance simulation time. Failed requests preserve the draft; transport retries reuse the exact command ID. Only one utterance is submitted at once, while the composer remains editable. Cancelable multi-request DM queues, persisted asynchronous model jobs and recoverable provider retry UI are deferred until a real adapter exists.

## DM and uniqueness limits

The offline adapter classifies a limited set of English utterances and some Spanish phrases; it is **not an LLM and is not fully bilingual**. Unknown ideas are recorded with an honest limitation, never silently executed. Questions, negations and hypotheticals are conservative; compound declarations ask for the first step. Rulings declare their fictional basis and consequences before a typed acceptance. The current interruption types are announcement, conversation and ruling.

Different player decisions change the same room: rescue earns witnessed trust, drainage changes the village's future, diversion changes guard location, combat makes the keeper yield, and stealing the bell without opening a channel endangers the village. Five ending labels derive from those facts. These are hand-authored compositions, not evidence of unbounded adventure originality. The custom premise is a persisted personal hook; the offline generator does not interpret it into a new scenario.

A real DM adapter, authenticated server-side provider configuration, preflight budget reservations, bounded repairs and evaluated context assembly remain future work. `selectDM` rejects every provider except `offline`; no API key is read or outbound API request performed. Obtain spending approval before implementing an experiment that actually calls a paid service.

## Local service

The server binds only `127.0.0.1`. Writes require a process-local session token and same-origin checks; Host allowlisting limits DNS rebinding, static routes are allowlisted and responses carry a restrictive CSP. No authentication or public hosting is included. Do not expose this server publicly.

The headless suite covers authority, pause timing, mechanical consequences, map feasibility and persistence. It does not certify D&D fidelity or human enjoyment. The current tactical exchange has no initiative rolls, bonus actions, reactions, spell system, death saves or leveling. Incapacitation stops the slice and preserves its state.

Implementation references: Node native TypeScript execution and synchronous SQLite were checked against the official [TypeScript runtime documentation](https://nodejs.org/api/typescript.html) and [SQLite API documentation](https://nodejs.org/api/sqlite.html) on 2026-09-09. Development-only TypeScript and Node definitions are pinned by the lockfile.
