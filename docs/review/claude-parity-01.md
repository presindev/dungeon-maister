# Parity boundaries 01 — F9 / F10 / F11 / F13 evidence and authoritative-runtime proposal

Task P4 from [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md). Date 2026-09-14. Author: Claude.
Evidence: TypeScript probes executed with Node 26.8.1 against the checked-in packages (copied to Claude's scratch directory with one-line formula substitutions; the repository was not modified). C# rows marked **predicted** come from reading the C# sources; no `dotnet` or Unity was run. Nothing under `var/` was touched. No fixture was changed.

Probe scripts: `scratchpad/p4/probe-f9.ts`, `probe-f9b.ts`, `probe-f9c.ts`, `repro-f9.ts`, `probe-f10.ts`, `probe-f11.mjs`, `probe-f13.ts` (Claude's session scratch, disposable; reproduction commands are written out below so Codex can recreate them).

## Summary

| Question | Answer |
| --- | --- |
| Can `Math.hypot` (TS) vs `Math.Sqrt` (C#) flip a committed decision on this map? | **Yes, reachable from the default start.** `navigate` from (3,7) to (15,4) in variant 0 commits player (4,7) under TS and (3.707107,6.292893) under the C# formula. Two more integer-start cases found in a 1/9 sample. Also one lantern illumination flip at `d<7` that exceeds the runner's 1e-12 light tolerance. |
| Do the 40 checked-in traces or a 23,049-step navigation fuzz hit it? | No. Fixtures pass in both formulas; fuzz found 0 engine mismatches. The flips are rare but real. |
| `toFixed(6)` vs `Math.Round(…,6,AwayFromZero)` | No difference on 7,021,592 engine-domain step endpoints. Not a practical risk. |
| Regex `$` trailing newline | TS and C# **diverge** on `"yes\n"`, `"yes.\n"`, `"no\n"`, `"cancel\n"` while a ruling is pending: TS clarifies/asks, C# commits or cancels the ruling (predicted from .NET semantics). |
| Fixture coverage gaps | 4 of 5 endings, 2 of 7 interruption triggers, 3 of 30 event types, 7 of 8 voice-driven effects, incapacitation, enemy movement, 4 of 5 `TravelStopped` variants, 3 of 4 approach actions, voice cancel, negotiate refusal and 2 agreement bases are **not covered**. |
| Malformed archives | Of 21 shapes, TS answers 15 with a `GameError`, accepts 4 it should reject, and leaks 2 raw exceptions. C# is predicted to leak raw exceptions on 7 and to reject 1 that TS accepts. Wording differs on most rows. |

## 1. F9 — numeric boundaries, evaluated inside the engine

### Method

Three copies of `packages/` were made in scratch: unchanged (`hypot`), `scene/geometry.js` with `length` replaced by `Math.sqrt(dx*dx+dy*dy)` (`sqrt`, the C# `Geometry.Distance` formula), and `rules/engine.ts` with `Number(v.toFixed(6))` replaced by sign-aware `floor(|v·1e6|+0.5)/1e6` (`round`, the C# `Math.Round(v,6,AwayFromZero)` formula). Identical command streams were run through all three engines and full state, events and `publicScene` compared.

Fractional positions come only from `travel()`: `fraction = min(1, 1/d)` with `d = length(player, path[0])`, then `toFixed(6)`. Navigate destinations are arbitrary finite doubles from the client (`validateCommand` only checks `Number.isFinite`), so the reachable domain is not enumerable; the fuzz uses random destinations with 0–6 decimals plus integer and entity targets.

### Results

| Probe | Steps / pairs | Result |
| --- | --- | --- |
| 40 fixture traces, three engines | 325 steps | 0 mismatches |
| Navigation fuzz, 400 runs, 3 variants, lantern on/off | 23,049 steps, 10,268 distinct player positions (10,037 fractional) | 0 state/event mismatches |
| Same fuzz, `publicScene` compared | 22,315 scenes | 22,306 differ only in `light[]`, max Δ 1.1e-16 (inside the runner's 1e-12 tolerance); `visibility`, entities, everything else identical |
| Raw `hypot` vs `sqrt`, engine-produced positions × 345 cells | 3,542,460 pairs | 37.9 % differ, max 2 ulp. Integer-only deltas: 376 / 1,305 differ |
| `toFixed(6)` vs AwayFromZero on engine step endpoints | 7,021,592 values | 0 differ |
| `canSee` over 1,208,880 (player, cell) evaluations | | 0 flips; 0 ratios within 1e-9 of the 0.065 threshold |
| `illumination` over the same evaluations | | 3 differences > 1e-12 (all the same case, below); rest ≤ 4.4e-16 |
| Standalone `routePath`, 150 engine-produced starts × walkable ends × 3 variants | 114,300 routes | 584 paths differ; 201 differ in the first waypoint; replaying those 584 as full `navigate`+`advance` trajectories diverges the committed player position in **3** |
| Integer start → integer end, 1/9 deterministic sample of all walkable pairs, 3 variants, up to 30 advances | 20,042 trajectories | **3 diverge** |

### Concrete reproductions

```sh
# From the repository root. Both lines use the shipped TS; the second reports what the C# formula does.
node -e "import('./packages/scene/geometry.js').then(async G=>{const {createCampaign}=await import('./packages/worldgen/index.ts');const s=createCampaign('r',0);const occ=s.entities.map(e=>({x:e.x,y:e.y}));console.log(JSON.stringify(G.routePath(s.map,{x:3,y:7},{x:15,y:4},occ)));})"
# TS (hypot):  [{"x":6,"y":7},{"x":9,"y":4},{"x":15,"y":4}]  -> first step commits player (4,7)
# C# (sqrt):   [{"x":6,"y":4},{"x":15,"y":4}]                -> first step commits player (3.707107,6.292893)
```

| Case | Variant | Start | Destination | TS commits | C# formula commits | Divergence point |
| --- | --- | --- | --- | --- | --- | --- |
| A | 0 (seeds 0, 42, 4294967295) | (3,7) default spawn | navigate x=15,y=4 | (4,7) | (3.707107, 6.292893) | first `navigate` |
| B | 1 (seed 1) | (17,3) | navigate x=4,y=7 | (16,4) | (16.292893, 4.707107) | second command |
| C | 1 (seed 1) | (17,4) | navigate x=8,y=7 | (16,4) | (16.292893, 4.707107) | first `navigate` |
| D | 0, lantern lit | player (5.4, 11.2) (engine-produced) | cell (11,7) | `illumination` 0.29780219780219774 (hypot gives d = 7 exactly, `d<7` false) | 0.37589330409287036 (sqrt gives 6.999999999999999) | `publicScene.light[7][11]` differs by 0.078, far beyond 1e-12; `canSee` unchanged here |

Mechanism for A–C: A* `f<best` is a strict comparison. Heuristic `length(node,end)` differs by 1 ulp between formulas for nodes such as (4,6) → (15,4): `11.180339887498947` (hypot) vs `11.180339887498949` (sqrt). Ties in `f` are broken differently, producing a different but equal-cost grid path; string-pulling then yields different waypoints and a different first step. After a fractional first step, the trajectories never reconverge to identical committed coordinates or hashes.

Mechanism for D: the `d<7` cutoff in `illumination`. Over 2-decimal positions × 4 torches there are 5 (position, torch) pairs where `(hypot<7) != (sqrt<7)`.

### Consequences

- A legacy TS save continued in C# can commit different positions than TS would for the same click. The C# hash chain stays internally valid; only cross-runtime agreement breaks. This is not caught by the 40 traces or the 15 geometry cases because none of them route through a tie.
- `publicScene.light` can differ by ~0.08 on a reachable state, so the runner's 1e-12 tolerance is not a safe universal claim.
- The A* tie-break and `d<7` cutoff are the only two places where a 1–2 ulp difference is amplified into a decision. `fraction=1/d`, quantisation, approach ordering (`sort` by cost) and `canSee` did not flip in any probe.

## 2. F10 — string boundaries

### Regexes with `$` in `packages/dm/offline.ts` and `OfflineDM.cs`

| Pattern | Purpose | JS `$` | .NET `$` (ECMAScript option does **not** change this) |
| --- | --- | --- | --- |
| `^(yes\|accept\|do it\|go ahead\|si\|adelante)[.! ]*$` | accept pending ruling | end of input only | end of input **or before a final `\n`** |
| `^(no\|cancel\|never mind\|cancelar)[.! ]*$` | cancel pending ruling | same | same |
| `[.!]+$` (in `spoken` cleanup) | strip trailing punctuation | same | same |
| `^["“']\|["”']$` | strip quotes | same | same |
| `^(?:i hear you\|…\|entiendo)$` | acknowledgement | applied after `.trim()`, so no `\n` remains | same |

Inputs are not trimmed before the accept/cancel test in either runtime (`t` is the lowercased, NFD-stripped original).

### Observed (TS) and predicted (C#) results

Fresh campaign, addressee `dm`, no pending ruling:

| Input | TS observed | C# predicted | Note |
| --- | --- | --- | --- |
| `"yes\n"`, `"yes "`, `"  yes"`, `"YES"`, `"sí"`, `"si"`, `"SÍ"`, `"Sí."`, `"no\n"` | clarification | clarification | accept/cancel only apply with a pending ruling |
| `"cancel"` | **question** | question | `^can` matches "cancel" |
| `"tomo la campana"`, `"tomo la campana\n"` | action takeBell | action takeBell | `tom\w*` |
| `"toqué la campana"`, `"cójo la cuerda"`, `"cojo la cuerda"` | clarification | clarification | vocabulary gap (F1, deprioritised) |
| `"excavación"` NFC and NFD forms | clarification | clarification | `excavat\w*` needs "excavat"; both forms normalise identically |
| `"⛏️ dig the sluice"`, `"İ dig the silt"` | action dig | action dig | JS full lowercase gives `i̇`, .NET simple mapping gives `i`; both reduce to `i` after NFD strip |
| `"ich grüße dich, ﬁght the keeper"` | clarification | clarification | `ﬁ` (U+FB01) is not decomposed by NFD in either runtime |
| `"attack\r\n"`, `"I attack the keeper\n"` | action attack | action attack | `\b…\b` unaffected by line ends |
| `"I dig?\n"` | question | question | |
| `"I say hello\n"` | speech | speech | |

Pending `divert` ruling (after `"I start screaming"`):

| Input | TS observed | C# predicted | Divergence |
| --- | --- | --- | --- |
| `"yes\n"` | clarification, ruling stays pending | **accept → RulingAccepted, d20 rolled, RulingResolved** | **yes** |
| `"yes.\n"` | clarification | **accept** | **yes** |
| `"si\n"` | clarification | **accept** | **yes** |
| `"no\n"` | clarification | **cancel → RulingCancelled** | **yes** |
| `"cancel\n"` | question (`^can`) | **cancel** | **yes** |
| `"yes\r\n"` | clarification | clarification (`\r` is not in `[.! ]`, and `$` does not match before `\r\n`) | no |
| `"yes "`, `"YES"`, `"sí"`, `"Sí."` | accept | accept | no |
| `"  yes"` | clarification | clarification | no |
| `"yes "` (NBSP) | clarification | clarification | no |
| `"never mind"` | cancel | cancel | no |
| `"ok"`, `"okay\n"` | speech (acknowledgement) | speech | no; `.trim()`/`Trim()` remove the `\n` here |
| `"ok!\n"` (not run; from reading) | `[.!]+$` fails to strip `!`, `trim` → `ok!` → not an acknowledgement → clarification | `[.!]+$` strips `!` before the final `\n` → `ok` → speech | **yes** (predicted) |
| `"say hello"` (from reading) | `\s+` matches NBSP in JS → spoken=`hello` | .NET ECMAScript `\s` is `[ \f\n\r\t\v]` → prefix not stripped | minor (predicted) |

Other cross-runtime normalisation notes (by reading):

- `ToLowerInvariant()` uses simple case mapping; JS `toLowerCase()` uses full mapping. The only common divergent code point in this vocabulary is `İ`, which both reduce to `i` after the NFD strip. `ß` and ligatures are unchanged in both.
- `Normalize(FormD)` and `normalize('NFD')` are the same canonical decomposition; results match for Latin diacritics. Unicode-version skew between Node's ICU and .NET's ICU only matters for characters added after either version and is not a risk for this vocabulary.
- `RegexOptions.ECMAScript` makes `\w`, `\d` ASCII-only like JS. It does not change `$`, and `\s` becomes narrower than JS.

Fix candidates for the divergence (whoever owns the file): trim `t` before the accept/cancel test in both runtimes, or use `\z` in C#. Since the owner has deprioritised the offline classifier, the practical requirement is only that the **C# behaviour be recorded as the authoritative one** (see §5) and a fixture added so it stays pinned.

## 3. F11 — coverage matrix of `tests/migration/reference-v1.json`

Fixture contents verified: 40 cases, 325 steps (66 rejections), 6 × 128 RNG draws (d20 only; d4/d6 are exercised indirectly by combat traces), 15 geometry cases (all from start (3,7); 5 ends × 3 variants). Seeds 0, 1, 2, 42, 4294967295 → variants 0, 1, 2, 0, 0, so all three topologies are present. Min player HP reached: 6. Min guardian HP: 0.

| Enumeration (source) | Covered | Not covered |
| --- | --- | --- |
| Command types (14 valid + 1 invalid) | all 14 valid, `grantGold` invalid | — |
| `navigate` forms | `x,y`; `target:ferryman action:interact` | `action:inspect`, `action:talk` (→ `ConversationReady`), `action:attack`; unseen-destination refusal; "lose sight", "no clear approach", "route is blocked", "Movement ends your turn" stops |
| Effects via `interact`/`inspect` (`act`) | supplies, dig, takeBell (with channel), leave, inspect bell/crate | inspect inscription (→ `ClueDiscovered`), rescue via `interact` (covered via navigate only), takeBell **without** channel |
| Effects via voice (`IntentInterpreted` action) | negotiate | dig, rescue, attack, takeBell, supplies, leave, inspect |
| DM result kinds | question, speech, clarification, action, ruling, accept | **cancel by voice** (`no`) |
| Ruling actions | divert (accepted), swing (accepted and command-cancelled) | divert failure branch depends on seed; swing failure (−2 HP) not verified as present |
| Endings (5) | "A bell won, a village spared" | "A bell won, a village endangered", "The river has a road", "A life brought home", "The shrine left behind" |
| Interruption triggers (7 + rulings) | ferryman-call, keeper-challenge, rising-water, rescue-callback, keeper-water, ruling-* | **bell-consequence**, **incapacitated** |
| Event types (30 incl. `SceneOpened`) | 26 | **EnemyMoved**, **ClueDiscovered**, **ConversationReady** (`SceneOpened` only in inputs) |
| Negotiate branches | AgreementReached basis `channel` | refusal `NPCSpoke` ("Show me that the village matters…"), basis `rescue`, basis `inscription` |
| Attack refusals | "already yielded" (21×) | "accepted peace" (friendly keeper) |
| Combat | player hit and missed, keeper yields | **player incapacitated (hp 0)**, keeper advancing from > 2 tiles |
| Rejection messages | 10 distinct | ≈ 30 other `assert` messages in `engine.ts`/`contracts` |
| Interruption statuses | running, announcing, awaitingPlayer | pauseRequested/resuming are transient and never persisted (fine) |
| Utterances | 13 strings, ASCII only, 1 with `?`, 0 Spanish, 0 accents, 0 trailing whitespace | see §2 |
| Store behaviour | not in this fixture; `legacy-archives-v1.json` covers import/replay/retry/continue only | restore/fork/unchanged-timeline reuse never compared against TS traces |

### Proposed additional traces (not generated; for a future deliberate recapture)

All start from `createCampaign(id, seed)` with `interruption.delivered = ['ferryman-call','keeper-challenge','rising-water']` unless stated. Seeds 0, 1, 2 give the three variants.

| Id | Setup | Commands | Covers |
| --- | --- | --- | --- |
| `incapacitated-{s}` | player (16,7), `hp:3` | `attack` × 6 | incapacitated trigger, "You are incapacitated" refusal, navigation refusal at hp 0, keeper d4 damage path |
| `enemy-moves-{s}` | player (15,7) | `attack`, `navigate x:12,y:7`, `advance` × 2 | `EnemyMoved`, "Movement ends your turn", TravelStopped in combat |
| `endings-left-{s}` | player (2,11) | `interact exit` | "The shrine left behind" |
| `endings-life-{s}` | player (6,9), inventory rope | `interact ferryman`, `utterance "I hear you"`, `move 2,11`, `interact exit` | "A life brought home", rescue via interact |
| `endings-road-{s}` | player (8,5), spade | `interact sluice`, `utterance "I hear you"`, `move 2,11`, `interact exit` | "The river has a road" |
| `endings-endangered-{s}` | player (18,7), `facts.diverted:true`, guardian at (13,10) | `interact bell`, `continue`, `move 2,11`, `interact exit` | takeBell without channel, `bell-consequence`, "A bell won, a village endangered" |
| `voice-effects-{s}` | player (5,6) → later positions | `utterance "I take the supplies"`, `move 8,5`, `utterance "I dig the sluice"`, `utterance "I hear you"`, `move 7,8`, `utterance "I lift the beam off Tamsin"`, `utterance "I hear you"`, `move 14,5`, `utterance "I read the inscription"`, `move 16,7`, `utterance "I attack the keeper"` | dig/rescue/attack/supplies/inspect by voice, `ClueDiscovered` |
| `voice-spanish-{s}` | player (5,6) | `utterance "tomo las provisiones"`, `utterance "excavo el canal"`, `utterance "Sí."` after a ruling | Spanish branches, accent normalisation |
| `voice-cancel-{s}` | default | `utterance "I start screaming"`, `utterance "no"` | cancel by voice |
| `newline-{s}` | default | `utterance "I start screaming"`, `utterance "yes\n"`, `utterance "cancel\n"`, `utterance "ok!\n"`, `utterance "say hello"` | §2 divergences pinned to whichever runtime is authoritative |
| `approach-{s}` | default, explored map | `navigate target:guardian action:talk` + advances, `navigate target:inscription action:inspect` + advances, `navigate target:guardian action:attack` + advances, `navigate x:20,y:2` before exploring | `ConversationReady`, inscription clue by approach, attack by approach, "Explore closer" |
| `negotiate-{s}` | player (15,7) | `utterance "help the village" addressee:guardian` (refusal), then set rescued → same utterance (basis rescue); separate trace with clue (basis inscription) | negotiate refusal and both other agreement bases |
| `numeric-{s}` | variant 0 default; variant 1 player (17,3); variant 1 player (17,4) | the three §1 cases | pins A* tie-breaking to the authoritative formula |
| `light-flip` | variant 0, inventory lantern, player (5.4,11.2) | `ui` (no-op) | pins `publicScene.light[7][11]` at the `d<7` boundary |

## 4. F13 — malformed archive shapes

TS observed by exporting a valid 3-command archive from `Store(':memory:')`, mutating, recomputing `checksum`, and importing into a fresh `Store(':memory:')`. C# predicted from `CampaignStore.Import`, `SaveJson.ReadState`, `Contracts.ValidateState` and `Visibility.PublicScene` (files as of this session, including the pinned-serializer edit in progress).

| Mutation | TS observed | C# predicted | Same class? |
| --- | --- | --- | --- |
| `records[0].state = 42` | GameError 400 "Unsupported state version." (misleading) | GameError 400 "Invalid archived commit." (`(string)JValue(42)` → "42", hash mismatch) | both GameError, different wording |
| `records[0].state = {}` | **SyntaxError** → HTTP 500 generic | **ArgumentException** ("Can not convert Object to String") → raw message in UI | both leak |
| `state.rng = -1` | GameError "Invalid rng." | **JsonSerializationException** (−1 → `uint`) | C# leaks |
| `state.seed = 4294967296` | GameError "Invalid mechanics counters." | **JsonSerializationException** (overflow → `uint`) | C# leaks |
| pending ruling `dc = 10.5` | GameError "Invalid pending ruling." | **JsonReaderException/JsonSerializationException** (10.5 → `int?`) | C# leaks |
| `state.map = [{}]` | GameError "Invalid map." | GameError "Invalid save array state.map"… then `ToObject<List<string>>` on `{}` → **JsonSerializationException** if the Shape check passes (it only checks `actual is JArray`) | C# leaks |
| `log[0].data.speaker = {}` (chain kept consistent) | accepted by validation; `publicScene` renders `String({})` = "[object Object]" and drops it | accepted; **`(string?)e.data["speaker"]` throws ArgumentException at render time** in `PublicScene` | C# fails on read |
| `records[0].request.expectedRevision = "0"` | **accepted** | accepted (Json.NET coerces "0" → long; `ValidateCommand` passes) | both too lenient |
| `records[0].request.x = "7.25"` | **accepted** | accepted (string → double coercion) | both too lenient |
| `records[0].hash = 123` | GameError "Invalid archived commit." | GameError "Invalid archived commit." | same |
| `records = {}` | GameError "Archive records missing." | GameError "Archive records missing." | same |
| `checkpoints[0].name` 5000 chars | **accepted** | GameError "Invalid checkpoint name." | C# stricter |
| `checkpoints[0].name = null` | **SQLite Error "NOT NULL constraint failed"** → 500 | GameError "Invalid checkpoint name." | TS leaks |
| `state.player.hp = 16.5` | GameError "Invalid actor resources." | `Integer("hp")` → GameError "Invalid hp." | both GameError, different wording |
| `state.player.x = "3"` | GameError "Invalid actor position." | GameError "Invalid save number state.player.x" | both GameError, different wording |
| `state.facts.alarm = -1` | GameError "Invalid relationship/alarm." | GameError "Invalid relationship/alarm." | same |
| `state.outcome = 5` | GameError "Invalid campaign facts." | GameError "Invalid outcome." | wording |
| `state.log[0].text = 7` | GameError "Invalid event text." | GameError "Invalid save value state.log[].text" | wording |
| `records[0].events = "not json"` | **accepted** | **JsonReaderException** from `SaveJson.Parse` | TS lenient, C# leaks |
| `payload.version = "slice-9.0.0"` | GameError "Unsupported archive version." | same | same |
| wrong `checksum` | GameError "Archive checksum failed." | same | same |

Additional TS-only observation: `Store.import` validates `payload.state` and every record's `state`, but never validates `records[i].request` or `records[i].events` beyond being present. The C# import is stricter (parses the request, runs `ValidateCommand`, checks `expectedRevision+1 == revision`, unique command IDs, events is an array) but converts type mismatches into Json.NET exceptions rather than `GameError`.

### Proposed error contract

1. Every rejection of an archive, checkpoint, record or state field is a `GameError` with status 400 and message `Invalid archive: <json-path> <reason>.` For example `Invalid archive: payload.records[0].state must be a JSON string.` and `Invalid archive: payload.state.rng must be an integer in [0, 4294967295].`
2. No Json.NET, SQLite, `SyntaxError` or `ArgumentException` may escape import, read, list, restore or `PublicScene`. Wrap the deserialisation step and rethrow as `GameError` with the path.
3. Identical wording in both runtimes for the frozen `slice-0.1.0` shapes; the C# wording becomes canonical once C# is the engine of record (§5), and TS is updated only if it is still shipped.
4. Records are validated to the same depth as state: `request` must parse to a command that passes `ValidateCommand` with **strict** types (no string→number coercion; Json.NET needs a converter or a token-type check), `events` must be an array of event objects, checkpoint `name` must be a 1–80 character string.
5. Rendering never throws on committed data: `PublicScene` treats a non-string `speaker` as absent.
6. Tests: one table-driven test per runtime iterating the 21 shapes above plus "missing field" for each top-level key, asserting `GameError`, status and exact message.

## 5. Authoritative-runtime policy proposal

Decision requested from the owner; Codex and Claude both recommended it independently.

1. **C# (`packages/engine-csharp`) is the engine of record** from the date of the decision. New behaviour is specified, implemented and tested in C# first. TS is no longer edited for rules or geometry.
2. **TS is frozen as the oracle for `slice-0.1.0` only.** `reference-v1.json`, `legacy-archives-v1.json` and the 768 draws remain as-is and must keep passing forever; they define what legacy archives mean. They are never regenerated from TS after the freeze.
3. **New fixtures are C#-authored** (`reference-v2-csharp.json`, generated by the C# test runner from C# execution) and cover the gaps in §3. The C# runner compares C# against C# across versions; the TS oracle is not consulted for new traces.
4. **Tolerance:** none for integers, strings, booleans, hashes, event lists, entity positions and committed player coordinates. `light[]` values keep the existing 1e-12 tolerance only for the frozen v1 traces; v2 traces compare `light[]` exactly because both sides are C#.
5. **Intentional divergences are recorded**, one entry each, in `docs/review/intentional-divergences.md`: id, date, decision owner, rationale, affected fixtures/traces, legacy archive impact, and the reproduction. Entries already due:
   - ID-001 `Geometry.Distance` uses `Math.Sqrt`; TS used `Math.hypot`. Consequence: cases A–D in §1. Legacy archives import and replay byte-for-byte (recorded snapshots), but a new `navigate` on a legacy save may take a different equal-cost route than TS would have.
   - ID-002 Trailing-newline accept/cancel (§2). C# accepts `yes\n`; TS did not.
   - ID-003 F7 arrival handling (Codex/Claude P1 edit in progress in `Engine.Commands.cs`): C# refuses an illegal destination action at `navigate` time and commits the arrival step with a `TravelStopped` on refusal; TS wedged. Fixture impact: none of the 40 traces exercise it; record it anyway.
   - ID-004 F12 pinned serializer (`SaveJson.Serializer`): no behavioural change expected; record as "hash-neutral" with the check that all v1 archives still re-hash identically.
6. **Legacy owner archives:** must import, replay and re-export byte-for-byte under every future C# version (that is the frozen v1 contract). New commands appended to them are C#-defined; nobody claims they match what TS would have produced. Compatibility breaks require a versioned copy migration, never in-place rewrite.
7. **Bug fixes versus frozen fixtures:** a fix that changes a v1 expectation is allowed only with an intentional-divergence entry, a before/after diff of the affected fixture steps in the entry, and a new C#-authored trace pinning the fixed behaviour. The v1 file itself is edited by hand for exactly those steps, never regenerated wholesale.

## 6. Headless versus IL2CPP evidence split

Everything in §1–§4 was established headlessly (Node for TS, reading for C#). The following need Codex to run inside Unity because Mono/.NET behaviour does not prove IL2CPP behaviour:

| Item | Why it needs Unity/IL2CPP | Suggested check |
| --- | --- | --- |
| `string.Normalize(NormalizationForm.FormD)` on WebGL | IL2CPP WebGL builds have historically thrown for normalisation when ICU data is unavailable; every utterance calls it | `BrowserRuntimeSmoke`: send one accented utterance (`"Sí."` during a ruling, `"excavación"`) and assert the same `IntentInterpreted.kind` as the Mac player |
| `ToLowerInvariant`, `CultureInfo.InvariantCulture` under IL2CPP stripping | Culture data can be stripped or reduced | same utterances; also `SaveJson.Number` formatting of `1e21`, `1e-7`, `0.000001`, `-0` in the web player (the hash cases already cover this on Mono; rerun them in WebGL) |
| `Regex` with `RegexOptions.ECMAScript` under IL2CPP | Regex is interpreted (no compiled option) but option validation is runtime | run the 13 fixture utterances plus the §2 pending-ruling table in the web smoke |
| `double` formatting/parsing in WebAssembly | Wasm doubles are IEEE-754 and `Math.Sqrt` is exact, so §1 results should hold; `ToString("R")` round-tripping is the risk | rerun the 6 hash cases and one `navigate` trajectory (case A) in the web smoke and compare to the Mac player |
| `Math.Round(v,6,AwayFromZero)` | No known IL2CPP issue; included for completeness | covered by any web trajectory comparison |

Everything above is verifiable through the existing Unity smoke runners without owner data.

## 7. Recommendations, in order

1. Owner records the authoritative-runtime decision (§5.1). Until then, do not port V8's `hypot`; the three known cases show that bit-parity is unattainable without also reproducing V8's tie-breaking history.
2. Create `docs/review/intentional-divergences.md` with ID-001…004 as the first entries, so the P1 edits already in progress are documented rather than silent.
3. Add the `numeric-*`, `light-flip`, `newline-*` and `incapacitated-*` traces first when the C#-authored fixture file is created; they pin the only known cross-runtime differences and the biggest gameplay gap.
4. Implement the error contract in §4 in C#, with the table-driven test; treat TS as out of scope unless it remains the shipped launcher.
5. Codex runs the §6 checks in the web smoke; results decide whether `Normalize` needs a fallback for WebGL.
