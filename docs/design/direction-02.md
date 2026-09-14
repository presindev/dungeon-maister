# Player direction — conversations, art and future combat

2026-09-11. Source: owner's playtest feedback in this session. Interview is still pending. This document records product intent; it grants no SRD knowledge gate or paid API approval.

## Owner decisions

- Target turn-based combat similar in feel to Baldur's Gate, implemented against the final selected D&D rules. **Defer advancing combat mechanics and experience until the interview results and the affected rules decisions are available.** Interview receipt alone does not approve a rulepack.
- Every NPC should eventually be attackable, including Tamsin and Iona. A “kill-everyone-run” is a supported creative intention, not a forbidden path or an invitation to silently protect plot characters.
- Lasting social consequences should respond to conduct and context: Iona might leave after repeated killings; a villain might join. These are owner examples of discretionary DM judgement, not approved automatic thresholds or guaranteed rewards.
- Prefer direct conversations: comic speech above the NPC or a bottom panel with face, words and an immediate free-text reply. The addressee dropdown was unintuitive.
- Prefer more curated, expressive art. Owner references: Castle Crashers, Owlboy, Spiritea and Stardew Valley. These are references for taste, not assets to copy or one settled style. A human artist will help later.
- Explore isometric views and useful elevation: jumping and rope climbing. These are ideas, not a decision to replace the current projection immediately.

## Implemented in this pass

- Bottom portrait conversation panel around the existing composer. Clicking an NPC and Talk selects the speaker; Iona can be selected on the map or through her party Talk button. Scene conversations surface the initiating speaker automatically. No predefined dialogue replies.
- The addressee dropdown is hidden; existing saved context remains compatible. “Back to narration” returns to the DM outside a pending scene conversation. During that interruption, the player can reply or describe an intention in the same field. Draft text survives switching contexts and opening inventory/journal.
- The panel shows the current interruption or latest delivered speech by that NPC. Announcements and rulings retain their existing presentation. Public scene projection exposes only allowlisted speaker IDs from delivered speech, never arbitrary event payloads.
- Yielded keeper greeting acknowledges defeat. No death, new combat actions or relationship mechanics were added.
- A modest procedural art pass adds clothing trim, hair highlights, a keeper crown, chipped paving, moss and stone highlights. These are decorative; no collision, light sources, RNG or rules change.
- [Original Moonwater character concept sheet](../../assets/concepts/moonwater-01.svg): rounded silhouettes, expressive portraits, muted blue/moss/heather with warm brass. This is an **agent-proposed direction for review**, not a finished sprite set or the owner's selected final style. No paid generation or copied game assets.

## Deferred design and suggested work

After the interview and relevant decisions, specify initiative, action economy, movement, reactions, targeting and turn controls as one coherent combat flow. Replace keeper-specific targeting with actors whose legality and state the engine validates. Separate death, unconsciousness, surrender and flight in both state and presentation. Resolve damage and lethal/nonlethal outcomes under the approved rules; do not infer death from a visual pose.

For social consequences, an agent proposal is to track witnessed deeds, who learned of them, existing loyalties and individual motives. Departure and recruitment should have understandable causes and recorded consequences, not one universal “evil points” threshold. The DM proposes contextual reactions; validated engine commands commit changes. Preserve branches and save compatibility. Avoid revealing offscreen witnesses through public scene data.

Before committing to isometric rendering, compare the same small scene in overhead and isometric layouts. Test selecting overlapping actors, roofs/walls obscuring targets, level indicators and movement previews. **Isometric art does not itself create elevation mechanics.** Usable height needs authored elevation/connectivity, validated jump/climb routes, movement/resource costs, interruption behavior and height-aware sight. Rope attachment and load-bearing surfaces need explicit scene facts. Keep decorative steps from promising nonexistent actions.

For the artist: begin with four distinguishable silhouettes, a small expression sheet (neutral, speaking, worried, angry, yielded), readable walk cycles, a shrine tile/prop kit and portrait/sprite consistency. Separate dialogue portraits from small map sprites. Compare a bolder outlined treatment with softer pixel work before expanding the asset library. Retain semantic appearance IDs and pivots. The next reference-comparison study should inspect actual reference images with provenance; this pass did not claim a visual analysis of the named games.

## Verification and next playtest

Strict types, browser syntax and 53 headless/mocked tests passed. New coverage exercises direct Iona conversation, delivered replies and draft preservation through panels; safe speaker projection; and yielded keeper speech. HTTP smoke passed with temporary saves. Existing art-state immutability tests passed.

Browser visual verification could not run: no browser surfaces were listed and Safari returned “Computer Use was not approved to use Safari.” No screenshot approval is claimed. Concept SVG has been XML-checked, not browser-rendered here.

Refresh the local game. Try Talk on Tamsin/the keeper/Iona; send a reply; open a panel with an unfinished draft; return to narration. Check portrait size, text height and available map area at the owner's viewport. Review the concept sheet before treating its art direction as settled.
