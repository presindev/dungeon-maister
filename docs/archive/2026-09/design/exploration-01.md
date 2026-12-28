# Exploration and interface pass — 2026-09-10

## Owner direction

The owner asked for Larian-inspired movement, contextual interaction, menus and inventory icons, plus character-limited vision. Their five requests: click a destination and follow a route; hover-highlight objects and click for contextual actions; automatically approach before interacting; replace the object dropdown with map interaction and add I/J shortcuts; account for obstacles, distance and light in vision. Conversation, DM announcements and combat must interrupt travel. No dialogue-choice menus were requested or added.

The interview is still pending. This work changes the original experimental slice; it does not approve D&D mechanics or a rules corpus. No paid APIs were used.

## Reference findings

- [Larian: Community Update 29](https://baldursgate3.game/news/community-update-29-playing-with-mods_124) features Better Inventory UI by Caites. Its description emphasizes category/status icons for distinguishing usable objects, weapons, clothing and story items. ImpUI supports other UI modifications; it is not itself an entire inventory redesign. We use illustrated item slots, category labels, details on selection and contextual actions. We did not install mods or copy artwork.
- [Larian: Community Update 11](https://baldursgate3.game/news/community-update-11-inspiration-freedom-pacifism_17) explicitly includes stopping running characters when forced turn-based mode activates. We preserve interruption boundaries and cancel the remainder of the journey.
- Original dark metal/brass panels and SVG item drawings are our visual interpretation of the owner's references, not a reproduction of Larian assets. The available reference material was text; the official manual/image fetch failed. Comparative screenshot review is outstanding.

## Implemented

- Continuous destination coordinates, obstacle-aware A* routing over the existing collision map with diagonal edges, corner clearance, and path smoothing. Direct clear routes are straight lines. This is shortest graph routing plus smoothing, not an exact continuous navigation mesh solver.
- The service commits travel in segments up to one map unit. The browser animates each committed segment and requests the next. Fractional endpoints are preserved in saves and archives. One click initiates the journey; no per-tile clicking is needed.
- Targeted journeys approach a reachable side of an object, then run the interaction in the arrival transaction. Items cannot duplicate on retries. Lost sight, blocked routes, interruptions, combat responses, stop commands and new input terminate automatic travel. A paused conversation must be answered through the composer; the old approach never silently resumes afterward.
- Hover glow and label; click/right-click context menu with Examine, Talk and applicable physical actions. Examine describes visible objects at a distance; reading the inscription requires approaching. F cycles visible targets and E opens actions, replacing the dropdown's keyboard access.
- I opens inventory, J opens journal, Esc closes panels/stops travel, / focuses the composer. These shortcuts do not hijack typed text. Nonmodal panels leave the composer accessible. Opening a panel or submitting text cancels travel, including an in-flight first request.
- Original local SVG icons for items and actions, framed inventory slots, item descriptions and category labels. The lantern can be shuttered or lit from inventory.
- Server-side line of sight: stone blocks rays, including closed corners. Perception combines distance, ambient moonlight and occluded local lights. Light sources exist in scene geometry, independent of palette. This roofless-shrine model is not an approved SRD vision implementation and has no elevation, darkvision, stealth perception or arbitrary dynamic light emitters.
- Terrain discovery persists with the save. Previously seen terrain is dimmed; unseen entities are removed from the normal scene response, including on create, command, restore and import. RNG, generation seed, full event payloads, precedents and undelivered dialogue queues are not sent to the game UI. Previously delivered narration remains readable. Inventory and committed consequence flags are player knowledge in this scene.
- Full archives intentionally contain authoritative save state. Export is now an explicit session-token-protected POST rather than a normal scene GET. Archives are player-owned backups, not a visibility-filtered data source for the game renderer.

## Boundaries and tradeoffs

The collision map is still the authored tile map under the continuous controls. The browser previews routes only through known terrain; the server validates actual terrain and occupancy. Actors and physical props obstruct navigation. Companions follow the player's last position rather than running an independent group formation solver.

Exploration requests are automatically sequenced, not player-selected turns. Combat still uses the existing experimental one-action/response exchange. There is no new trap system or general model-driven decision about when to enter tactical mode. The current scripted DM still handles authored interruptions only.

Every movement segment adds a snapshot/commit. The existing accumulated-log snapshot storage remains appropriate only for the small room. Long-adventure storage migration remains necessary before expansion.

Old saves remain readable through optional new fields; their explored map starts with current sight and grows during play, rather than fabricating historic exploration. Existing legacy integer move commands remain supported, including after fractional travel. Restoring/reopening the browser stops a saved journey rather than moving unattended.

## Validation

- `npm run check`: 49 tests passed, strict TypeScript, game/renderer syntax.
- Nine new geometry/engine/store tests cover continuous endpoints, corner collision, approach retry safety, interruption cancellation, combat stopping, illumination/occlusion, projection leakage, explored terrain and fractional archive/replay.
- A mocked DOM/transport test covers opening inventory during the first unresolved navigation request, ensuring the queued stop prevents auto-advance and preserves the draft. This is not browser QA.
- HTTP smoke uses a temporary SQLite store, covers static assets and write protections, the peaceful route, reload, checkpoint reuse/fork, archive export and denied normal GET export.
- Browser/visual QA remains blocked: CUA discovered no browser surfaces, then `cua.getApp('com.apple.Safari')` returned **“Computer Use permissions are not granted.”** No screenshot or successful browser opening is claimed. The owner can play at the regular local URL after starting the service.

## Next owner playtest

Try one distant click, hover/click the supply crate and take supplies, I for inventory, lantern on/off, approach Tamsin, answer the interruption and try the approach again. Compare how movement, visibility boundaries, object selection and panel layout feel. The next pass should follow observed problems, with real screenshot QA when computer permissions become available.

## Owner playtest follow-up — 2026-09-11

The owner confirmed movement, objects, inventory and journal, visibility and interruptions are OK. They reported being unable to take the bell, with repeated “You stop.” messages in the screenshot. Rejected client navigation incorrectly sent a stop even without an active persisted journey, masking the refusal. The client now preserves the error and only stops a remaining journey. This does not change the experimental requirement for keeper agreement, defeat or diversion before taking the bell. The screenshot shows a greeting after drainage; the actual save was not inspected or modified.

Validation: strict types, browser syntax and 50 tests passed, including a mocked rejection regression; HTTP smoke passed with temporary saves. No new browser visual QA.
