# First owner playtest

The owner reports the game loads; click, WASD and arrow movement work; the rope, spade and lantern can be collected; and the checkpoint survives. The supplied transcript reaches **A bell won, a village spared** through rescue, drainage and negotiation. The alternate branch successfully resolves a screaming diversion with a recorded d20 result of 18.

This is owner-reported functional play evidence, not an expert rules approval or a scored creativity/visual evaluation.

## Issues and fixes

1. Repeated **Follow this timeline** clicks created unlimited unused forks. Restore now reuses any intact timeline still at the exact checkpoint state (including its draft and pending decision), ignoring branch identity and revision-only writes. If later play or a different draft exists, it forks to preserve that future. Existing forks are preserved. The control is now **Resume from bookmark** and prevents overlapping clicks.
2. “I hear you” failed when the composer addressed the DM despite Tamsin initiating the conversation. The default target now follows the active conversation’s speaker, including old saved interruptions. Explicit NPC targets remain respected; the composer labels the contextual reply target. Ordinary acknowledgements receive in-character replies. Generic bookkeeping prose for “I say…” was removed; quoted speech remains speech, not an executed action.
3. After the sluice opened, the keeper repeated “The bell stays until the river has another road.” The challenge trigger now checks the channel fact; replies acknowledge the current river state.
4. The unexpected dancing/attraction/alliance proposal hit the offline interpreter’s limit. The original wording and expected stakes are recorded in `evals/player-creative-cases.json`. This is a genuine user development example, not an invented expert question. Broader social adjudication remains pending; the patch does not pretend a new keyword implements creative freedom.

## Verification

`npm run check`: strict type checking, browser-module syntax and **39 passing tests**. New cases cover plain/quoted acknowledgement, explicit addressees, preserved questions, post-drainage continuity, 100 repeated restores, persisted restore reuse, pending rulings and preservation of changed drafts/futures.

`node apps/service/server.ts --smoke`: complete peaceful-route HTTP test passes, including unchanged-timeline reuse and a fork after later changes. The test uses a separate temporary database.

No paid calls were made. K0–K4 and C0 remain pending. No existing player records were deleted or rewritten by the implementation patch; fixes apply to future commands.
