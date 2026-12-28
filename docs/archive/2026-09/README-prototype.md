# Dungeon mAIster

A local, playable first-room prototype: a visual shrine encounter, an always-available text composer, proactive DM interruptions, consequential choices, deterministic dice and SQLite saves.

**This is an engineering slice, not yet the planned D&D adventure.** The DM is a free, offline scripted adapter. Mechanics are explicitly experimental; no rules graph or SRD rulepack has been approved. The expert interview remains pending. No paid API calls are enabled.

## Migration in progress

The selected replacement is our independent C# engine with Unity 6.3 LTS, for desktop plus a browser demo. [Current migration evidence and remaining work](docs/design/migration-progress-01.md). The commands below still run the original prototype; a Mac Unity development build has passed its first isolated runtime smoke test, while browser verification and full parity remain in progress.

## Run

Use Node **26.8.1** (see `.node-version`). No runtime packages or API keys are needed.

```sh
npm start
```

Open **http://127.0.0.1:3210**. `npm run dev` restarts the service on source changes. Saves live in ignored `var/campaigns.sqlite`; set `DM_SAVE_DIR` to use another save directory. Keep the service local.

```sh
npm test
# Install pinned, free development tools for strict type checking:
npm ci
npm run check
# Live loopback test in a separate temporary save directory:
npm run test:http
```

## Play

Create a campaign from the shelf. Click a point to travel there along a clear route; hover to preview a path. Movement is animated and stops at DM interruptions or combat boundaries. Hover an object or NPC to highlight it, then click for Examine, Talk or its available actions. Your character automatically approaches before a physical interaction. After an interruption, choose the destination/action again when ready.

Press **I** for inventory, **J** for journal, **Esc** to close panels or stop travel, and **/** to focus the composer. **F** cycles visible objects and **E** opens their actions without precise mouse clicks. WASD/arrows also move when not typing. Enter sends your words; Shift+Enter adds a line. The composer stays available while panels are open. Click Talk on an NPC to open a bottom portrait conversation with a direct reply field. Iona also has a party Talk button. “Back to narration” returns to describing actions; NPC-initiated conversations select the speaker automatically. Drafts remain available through panels.

Vision accounts for stone walls, corners, distance, moonlight and local lights. Explored terrain remains dimly visible; unseen objects and people disappear. Collect the oil lantern and toggle it in inventory to change local illumination.

Collect supplies near the crate. Find Tamsin at the landing; help, talk, or continue toward the keeper. You can change the water, attempt a diversion, negotiate, steal the bell, fight, or leave. The keeper and the village remember different outcomes. Most actions require proximity. For uncertain stunts, the DM states the stakes and waits for a typed “yes” or “no”. Questions do not execute the action.

Some original utterances to explore, once the relevant objects are in reach:

- “I lever the beam off Tamsin.”
- “I start screaming like a crazy man.”
- “Could I swing past the keeper using the rope?”
- “I dig out the sluice.”
- To the keeper: “Let us protect the village together.”

These examples are not dialogue options. The offline interpreter is limited and may ask you to rephrase; unfamiliar creative ideas require the future model adapter. English is the primary UI language; Spanish support is partial. There are three authored scenario variants, not arbitrary generated adventures.

Inventory shows illustrated item slots and item details. Journal shows the committed story, observations and dice. Every accepted command is autosaved. Checkpoints create named bookmarks; restoring one reuses a timeline still at that bookmark, or forks a new timeline when play has moved on. Existing futures are preserved. Export a timeline as JSON; import into a fresh save directory. Existing timelines are never overwritten. Art switches palettes for preview without changing game state.

## Review and next work

- [Implementation and known limits](docs/ARCHITECTURE.md)
- [Explicit knowledge and cost gates](docs/expert-review/gates.json)
- [Experimental coverage and approval boundary](docs/expert-review/coverage.md)
- [Verification report](docs/expert-review/release-report.md)
- [Art replacement contract](assets/README.md)
- [Original product plan](PLAN.md)

See [the exploration/UI pass and validation limits](docs/design/exploration-01.md). Next: owner/browser playtest and UI fixes, expert-scoped SRD coverage and conformance cases, then a budget-approved model experiment for genuinely open-ended interpretation and situation generation. Do not equate the synthetic test suite with expert approval, a 20–30 minute playtest, or the complete 3–4 hour adventure.

Latest: [dialogue/art pass and deferred combat direction](docs/design/direction-02.md). Combat expansion awaits the interview and applicable rule decisions.

On the campaign shelf, **Delete party** permanently removes that party’s progress, all timelines and all checkpoints after confirmation. Other parties are preserved. Checkpoints are bookmarks within a campaign; deleting bookmarks alone does not remove shelf entries.
