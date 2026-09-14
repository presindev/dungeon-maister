# Engineering slice verification — 2026-09-09

**Status: first-room prototype available for local play; not an approved D&D release.**

## Verified

- Strict TypeScript checking passes for service, contracts, generator, engine and tests. Browser modules pass syntax checks. Development dependencies are pinned in `package-lock.json`; there are no runtime package dependencies.
- **33 automated tests pass** (`npm run check`): pure deterministic resolution, command validation and staleness, pause boundaries, queued triggers, drafts, questions versus declarations, item ownership, grounded digging, witnessed rescue/trust, creative diversion stakes/cancellation, failed adapter isolation, peaceful and divergent endings, combat retaliation and save recovery.
- **1,000 seeds** were checked for reachable scene entities and exits. These deliberately produce **three** distinct map topologies. This is structural feasibility, not a claim of 1,000 unique adventures.
- Both art palettes exercise all declared directions and animation states with a recording canvas stub; swapping palettes leaves the state hash unchanged. **This is not visual QA.**
- Disk close/reopen restores the complete pending conversation, draft, RNG, clock and event evidence. Exact retries are deduplicated; invalid commands roll back. Three campaigns with matching protagonist names remain isolated. Checkpoint forks omit the abandoned future. Exports restore in a fresh store, including request deduplication records and checkpoints. Damaged checksums, unsupported versions and broken chains fail closed.
- The live HTTP smoke test (`npm run test:http`) passed with a separate temporary SQLite store: static assets and CSP, unauthorized and cross-origin write rejection, no service-source access, then actual movement → supplies → rescue → drainage → negotiation → bell → village-safe ending → saved draft → reload → checkpoint fork → export. The path uses only public commands, without directly editing state or teleporting.
- Paid adapter selection is fail-closed. No paid model/image calls were made and no credentials were configured.

## Not verified / not implemented

- Browser visual and interactive QA is **pending**. The computer-use connection had no available browser surface; native Chrome control reported intervening window changes, then ScreenCaptureKit error `-3811`. No screenshot-based quality claim is made.
- No expert has reviewed knowledge, mechanics or behavior. No expert questions or held-out evaluations have been invented. All automated cases are builder-authored engineering fixtures.
- No SRD feature is certified. Combat, checks and contextual effects use the explicitly original experimental rulepack. Ontology approval and graph population remain blocked by [the review gates](gates.json).
- The offline DM is bounded and scripted; it cannot reliably interpret arbitrary creative ideas. Full bilingual support, genuine model-generated adventures and model-quality/cost experiments remain pending.
- This is one room, not a demonstrated 20–30 minute tactical session or a 3–4 hour adventure. No full human session or long-campaign stress test has been completed.
- Snapshots include full logs on every command, so storage grows quadratically. Long-campaign event reducers, compaction, migrations, automatic damaged-head recovery UI, secrets/fog projections, async DM jobs, cancelable request queues and reaction/initiative/death procedures are not implemented.
- Art is an original procedural layering spike. Production atlas frames, asset content digests, a complete artist replacement, animation sequencing and visual QA remain future work.

## Review gates

K0–K4 and C0 remain pending. Gate ownership and exact blockers are recorded in [gates.json](gates.json). There is no approved static knowledge release. Engineering tests do not change those statuses.

## Owner-playtest follow-up

The owner subsequently confirmed movement, supply collection, checkpoint persistence, the peaceful ending and a successful diversion. Three transcript-driven fixes and **39 passing automated tests** are recorded in [playtest-01.md](playtest-01.md). This adds functional user-playtest evidence; expert approval and scored visual/creative evaluation remain pending.
