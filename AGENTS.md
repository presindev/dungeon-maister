# Dungeon mAIster — repository instructions

## Start each session

Read [MEMORY.md](MEMORY.md) first, then [README.md](README.md) and the documents relevant to the user's request. [PLAN.md](PLAN.md) is the product specification; [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) describes the implementation that actually exists. Do not mistake a planned feature for an implemented one.

For expert/interview work, also read [INTERVIEW.md](docs/expert-review/INTERVIEW.md), [gates.json](docs/expert-review/gates.json), [coverage.md](docs/expert-review/coverage.md), and the new answers supplied by the user. The latest user message supersedes historical “pending” notes. Use the interview intake steps in MEMORY.md; do not ask the user to repeat information already supplied.

## Product priorities and authorization

- Prioritize **creative freedom and adventure uniqueness**, with durable consequences and a visually playable world. The game should eventually understand unexpected intentions, not require memorized phrases.
- Free-form language is the primary social/creative interface. Keep the composer available through interruptions and panels; preserve drafts and speaker context. Do not introduce predefined dialogue-choice menus.
- The user has authorized continued implementation, fixes, original art and independent work while knowledge reviews are pending. Continue routine work without repeated permission requests.
- **Ask before incurring any paid API costs.** No paid model/image experiment or spending cap was approved at the initial handoff. Check the latest recorded authorization; prepare the concrete experiment and budget before asking. Never enable paid calls just because credentials exist. Free local tests need no spending approval.
- The user's choice of Astra for development is not selection or cost authorization for the game's DM provider.

## Knowledge review boundaries

Use [gates.json](docs/expert-review/gates.json) to track actual evidence and decisions. Interview receipt, code tests and quotes from a source do not themselves approve an ontology, rule fact or gameplay behavior.

- Proposed mechanical corpus: the pinned SRD 5.2.1 in `manuals/`; provenance/hashes are in [manuals/README.md](manuals/README.md). Keep original sources immutable. Separate core rules, optional authorized content, DM advice and inspiration.
- Read the full `graph_manual/00-knowledge-graphs-general-manual.md` and the relevant ontology appendix before knowledge-system coding. Complete the manual's design notes and required artifacts. Do not populate a graph before the vocabulary/authority review gate is met.
- Preserve real expert question wording and provenance. Split development and held-out questions before tuning. Builder-authored tests and owner playtest examples are separate; never attribute them to the expert. Expected held-out answers are evaluation references, not runtime answering context.
- Keep unapproved extracted facts out of enabled knowledge. Track reviewer identity, decision, exact artifact version/hash and unresolved questions. Apply each gate only to its affected scope; do not stop unrelated engine/art/save work.
- Current `experimental-situation-v1` mechanics are original fixtures, **not an approved D&D rulepack**. Do not silently relabel them or assert full SRD fidelity.

## Engineering invariants

- Keep rules deterministic and headless. Commands require campaign/branch/revision and stable request IDs; code validates legality, resolves randomness and commits outcomes. A model cannot write the database, invent executable handlers or override resolved rolls.
- Persist state, RNG, events, rulings, dialogue and interruption boundaries together. Exact request retries must not duplicate effects. Checkpoint restore must preserve later futures and reuse unchanged timelines instead of creating needless forks.
- Player speech is not world truth; an offer is not an inventory transfer; a question is not an action. Ground creative effects in scene facts and state meaningful stakes before committing uncertain consequences.
- Keep static rule knowledge separate from campaign memory and discretionary precedents. Art must not define collision, mechanics or random draws.
- The current client receives the full public scene state. Add a server-side visibility projection **before** introducing secrets; never send hidden facts and merely hide them in the UI.
- Keep the service local. Use temporary databases for tests, never the user's `var/` saves. Do not reset saves, delete forks or overwrite pinned source material without a current task authorizing it. A past one-time reset is not standing permission.

## Setup and verification

Node **26.8.1**, npm, native TypeScript execution, SQLite via `node:sqlite`, Canvas/DOM browser client. No runtime dependencies; pinned development tools are in `package-lock.json`.

```sh
npm ci                 # if development dependencies are missing
npm start              # http://127.0.0.1:3210
npm run dev            # server watch mode
npm run check          # strict TS, browser syntax, headless tests
npm run test:http      # port 3211, separate temporary SQLite store
```

After code changes, run relevant regressions and `npm run check`; run the HTTP smoke test for command/service/save-flow changes. Document visual testing separately from headless or mocked-canvas checks. Documentation-only edits need link/content checks, not a game test rerun. Respect the current sandbox; request its required escalation when local listening/network access is blocked. Do not assume server processes or tool-session IDs survive a session change.

Inspect `git status` before changing files. At the initial handoff this repository had **no commits and all project sources were untracked**; those files are valuable existing work, not disposable artifacts. Never use `git clean` or a destructive reset as setup.

## Keep the handoff current

Update MEMORY.md when a session establishes important decisions, fixes, validation results, user feedback, gate changes or next steps. Keep it a concise current summary with links to detailed evidence; distinguish user decisions from agent proposals. Do not store API keys, tokens, private prompts or transient tool IDs. Keep AGENTS.md focused on durable working instructions. Neither file replaces the campaign database.
