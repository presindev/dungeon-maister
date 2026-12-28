# ICM and knowledge organisation for Dungeon mAIster

Research note, 2026-12-28. Status: **agent proposal, not an owner decision.** Nothing here approves a vocabulary, a rule fact or a rulepack; the gates in [gates.json](../expert-review/gates.json) are unchanged.

The owner's three pillars: every campaign feels different, so the story is improvised by an LLM DM, and it must stay coherent. This note answers the organisational half of the third pillar with three proposals:

1. how the **repository** is laid out so development agents load the right context (§3);
2. how **one campaign's information** is laid out so the DM gets the right context each turn and cannot silently contradict itself (§4);
3. how the **SRD 5.2.1 rules** are organised so the DM follows them (§5).

The common idea in all three: a small routing layer that holds no content, a contract that names exactly what one step may read, stable reference kept apart from per-run material, and a check at the end of every step. Code selects context; the model never decides what it needs to know.

## Sources and how far each was verified

| Source | How it was read | Confidence |
|---|---|---|
| `RinDig/icm-architect` at commit `8bc2f56` (MIT) | Cloned and read in full: `README.md`, `SKILL.md`, `references/{core,forms,system-map,bundle-from-sources}.md`, all 13 templates. The four Python scripts were not executed and not read line by line. | High; quoted directly |
| ICM paper, Van Clief and McDermott, *Interpretable Context Methodology: Folder Structure as Agent Architecture*, [arXiv:2603.16021](https://arxiv.org/abs/2603.16021) | Through a summarising fetch of the HTML version, not the full text | Medium; the folder tree is a reconstruction of a flattened figure |
| [`RinDig/Interpretable-Context-Methodology`](https://github.com/RinDig/Interpretable-Context-Methodology) (the protocol repository) | Through a summarising fetch of the repository page | Medium; the "80 lines / 200 lines" limits and the list of conventions come from this summary and were not checked against `_core/CONVENTIONS.md` |
| `graph_manual/00`, `05`, `06` | Read in full | High |
| `graph_manual/01`–`04` | Headings, plus the retrieval model, refusal, routing and review-card sections of `03` and `04` | Partial, as instructed |

An earlier version of the paper calls the method **Model Workspace Protocol (MWP)**; ICM is the current name. The paper's own evidence is thin by its own account: an informal, self-selected community of 52 practitioners, one model family, mostly content production, no controlled comparison against a monolithic prompt. Treat its token figures as demonstrations (the graph manual's Rule 67 says the same about anyone else's numbers).

---

## 1. What ICM is

### 1.1 The claim

Folder structure replaces orchestration code. Numbered folders carry sequence, hierarchy carries context scoping, plain markdown files carry state. One agent reading the right files at the right moment does the work of a multi-agent framework, and a person can open any folder and see what state the system is in.

### 1.2 The five layers

| Layer | File | Question | Role | Size | Loaded |
|---|---|---|---|---|---|
| L0 | `AGENTS.md` at the root (`CLAUDE.md` in the paper) | Where am I? | Identity and folder map | 300–800 tokens, under about 60 lines | Always |
| L1 | Root `CONTEXT.md` | Where do I go? | Task routing | 200–500 tokens | On entry |
| L2 | Stage `CONTEXT.md` | What do I do? | The stage contract; **the control point** | 200–500 tokens | Per task |
| L3 | `references/`, `_shared/` (`_config/`, `shared/` in the paper) | What rules apply? | The factory: stable across runs | 500–2,000 tokens per stage | Selectively, as named by L2 |
| L4 | `output/` and run artifacts | What am I working with? | The product: new every run | Varies, usually a few thousand tokens | Selectively, as named by L2 |

- L0–L2 are the **catalog**: small, stable, no content payload.
- L2's Inputs section is what makes context selection explicit, editable and auditable instead of left to agent judgment.
- L3 is internalised as constraints; L4 is processed as input. They live in different folders because they ask different things of the model.
- A large L3 collection gets its own internal `CONTEXT.md` router (the L1 pattern applied recursively).
- Budget: one step's entire context (entry file, contract, references, inputs) stays under about **8,000 tokens**. The paper contrasts that with 30,000–50,000 for a monolithic prompt. "Prevent, don't compress."

### 1.3 Canonical tree

From the skill (the paper's tree is the same shape with `CLAUDE.md`, `_config/` and `shared/`):

```
workspace/
├─ AGENTS.md               identity + routing table
├─ CONTEXT.md              the pipeline in one screen
├─ stages/
│  ├─ 01_research/   {CONTEXT.md, references/, output/}
│  ├─ 02_script/     {CONTEXT.md, references/, output/}
│  └─ 03_production/ {CONTEXT.md, references/, output/}
├─ _shared/                factory: voice.md, design-system.md
├─ _templates/             blank starters; new work is a copy
├─ _tools/                 scripts the stages call
└─ setup/questionnaire.md  configures the factory once
```

### 1.4 The stage contract

Every working folder carries a `CONTEXT.md` with four sections:

```markdown
# 02_script - turn research into a script

One job: write the script from the research output.

## Inputs
- Working (this run): `../01_research/output/research.md`
- Reference (every run): `../../_shared/voice.md`
- Reference (every run): `references/structure.md`

Do NOT load: other stages' references, earlier runs, the whole `_shared/` folder.

## Process
1. If an input is missing or empty, stop and say which.
2. Draft to the structure in structure.md, in the tone of voice.md.
3. Keep it under 90 seconds spoken.

## Outputs
- `script_draft.md` -> `output/`

## Check
A person reads the draft aloud and confirms the argument order survived from research.
```

Rules for contracts:

- Inputs are exact backticked relative paths, split into working and reference. The protocol repository goes further and names the section of each file to load.
- An explicit "Do NOT load" line names what an eager agent would wrongly pull in.
- Process is numbered and short. Constraints live in L3 files and are pointed at, not restated. A step that is code names its command.
- Exactly one check, stated as a concrete act by a person, a script or a small model; never a vague "review". A check that is not a person writes `check.md` beside the output with first line `pass` or `fail: <why>`. A fail stops the run.

### 1.5 The ten invariants (the skill's list)

1. One folder, one job; each folder states its purpose in a file inside itself.
2. A small, stable entry file that routes and never holds content.
3. Numbering encodes order, only where order matters.
4. Every working folder has a contract.
5. Factory versus product: reference material lives apart from working artifacts.
6. Every step ends at a check.
7. Load only what the step needs.
8. Plain text, linkable, queryable: markdown plus YAML frontmatter; **one home per fact, a link beats a copy**; links must resolve.
9. Status lives on disk; generated indexes (`_index.md`) are rebuilt by script and never hand-edited.
10. Instantiate by copying a template.

The invariants are defaults. Break one on purpose and write why in the nearest `CONTEXT.md` or `AGENTS.md`.

### 1.6 Primitives and forms

Three primitives: a **sequence** (numbered steps), a **shelf** (a folder of same-shaped files copied from one template) and a **catalog** (a small file that points down and stores nothing). Five forms are recipes over them:

| Form | Use when | Relevance here |
|---|---|---|
| Pipeline | The same steps repeat with a deliverable each run | Low for the repo; the turn loop at runtime is one |
| Record library | The unit is a record that accumulates | **The campaign entity cards (§4)** |
| Knowledge bundle | The product is knowledge, loaded in layers: always-load, load-by-task, evidence last | **The rules cards (§5)** |
| Context map | The subject is an organisation | None |
| System map | The subject is a tree later agents will edit: object cards, process cards, an `effects/` change-impact index | **The repository (§3)**, lightly |

Two ideas from the forms are worth more than the forms themselves:

- **Universes** (System map): every mapped thing is `live` (in force), `leftover` (present, no longer the main path) or `ghost` (named, not wired). Agents implement only against `live`. This repository's documents have all three right now.
- **Quotes checked by script** (Knowledge bundle from sources): a quote the script cannot find in its source does not ship. This is the same gate as the graph manual's "no quote, no fact".

### 1.7 Naming

- Entry file `AGENTS.md`. A tool that reads another name gets a one-line pointer, never a copy: `CLAUDE.md` contains `@AGENTS.md`.
- Stage folders `NN_kebab-name`. Underscore folders are about the workspace, not of the work: `_shared/`, `_templates/`, `_tools/`, `_meta/`, `_archive/`.
- Kebab-case slugs. A naming convention can double as an id scheme (type + counter + slug).
- The first heading of every file names the file and its job, so `grep -rm1 '^# ' .` lists any tree.

### 1.8 What it warns against

- A routing file that carries content ("the catalog holds no books"). When a routing file grows, it is absorbing payload.
- A fact stored in two places; contracts that restate reference material.
- Stages that do two jobs; empty folders for stages that do not exist; "misc" buckets; speculative depth.
- Hand-edited indexes.
- Learning from previous outputs instead of reference docs (weak early outputs propagate).
- Patching an output instead of fixing the factory that produced it.
- Slurping a whole shelf: the catalog exists so nobody does.
- Marking a card `verified` without a date, a commit and citations.
- Over-structuring: the ladder is chat, then a saved prompt, then folders. A workspace for a thing done twice is scaffolding.
- Circular references between stages.

### 1.9 The walk test

A cold agent with no memory must be able to: answer "where am I" and "where do I go for this task" from the entry file plus at most two more reads; find exact inputs, job, output and check in any working folder; state status purely from what is on disk; find no routing file carrying content and no fact in two places; resolve every link; and stay under about 8,000 tokens for one contract plus its inputs.

### 1.10 Where ICM says it loses

Real-time multi-agent collaboration, high-concurrency multi-user serving, and automated branching on model decisions mid-pipeline. A game turn loop is the third. This shapes §6.

---

## 2. What the graph manual requires

`graph_manual/00` is the general manual (78 rules), `05` is field evidence from one retrieval redesign, `06` is the ontology appendix. Only what bears on a rules knowledge base and a campaign memory is summarised.

### 2.1 The core position

- **Rule 2: spend intelligence at build time, answer from structure at query time.** The read path contains no model call. Deterministic classifiers in the read path are allowed.
- **Rule 46: retrieval is push, not pull.** Code finds the facts before the model is invoked. Retrieval is not a tool the model may call, because then the model decides when it has enough, and that judgment degrades on small models and long contexts.
- **Do you need a graph at all (Part 1).** A four-step ladder: files and keyword search; a semantic layer; a graph; an ontology with named owners. Climb only when the previous step has been measured to fail. A graph earns its place when the answer needs a source the question gives no reason to open, marked by a threshold, a date or window, an override or substitution, or an indirection through a role or type. Classify 30 real failures into three buckets; only "failed to retrieve a source that shares no vocabulary with the question" justifies traversal.
- **The cost is governance.** "An LLM can do the extraction; it cannot own what is true." Every type needs a written definition someone owns.

D&D rules have all four graph markers: thresholds (DCs, ranges, levels), windows (durations, "until the end of your next turn"), overrides (specific beats general, exceptions) and indirection (a spell names a condition, which names effects). That is an argument that rule dependencies matter. It is not evidence that a traversal graph beats ID lookup in this game, and the manual forbids assuming so.

### 2.2 Required design notes and artifacts

Appendix A is an 18-question worksheet answered in `design-notes.md` before any code; a "not yet" is the next task. Appendix E lists every deliverable. The ones that carry weight here:

| Artifact | Content |
|---|---|
| `design-notes.md` | Appendix A answered; the retrieval pattern on line one; open gates and owners; locale |
| `baseline.md` | Without-graph measurement on the same questions, taken before any graph exists |
| `questions/tune.yaml`, `questions/held_out.yaml` | Competency questions verbatim with provenance; about a third held out |
| `vocabulary.md` | Closed types and directed predicates, each with a one-sentence definition and its source, aliases, uncertainties, evidence sentences, reviewer and date |
| `authority.yaml`, `precedence.md` | A closed 3–5 level rank per source; the written precedence policy in one place |
| `register/identities.yaml`, `register/review-queue.yaml` | Golden records and aliases; parked candidates, never auto-merged |
| `extraction/<source_id>.json` | One committed file per source with `source_hash`, model, `prompt_version`, nodes, edges with `evidence`, rejects |
| `build/` | Gitignored and rebuildable; the build fails on unresolved endpoints and flags quotes no longer in the source |
| `evals/cases.yaml` | Each case names ids that must be present and ids that must be absent (never empty) |
| `logs/reject.log`, `logs/miss.log` | The write path's and the read path's backlogs |
| `reports/{health,contradictions,staleness}.md`, `results.md` | Structural health; your own numbers only |

### 2.3 Competency questions

15–30 real questions in the users' own wording, including sloppy ones. Answer five by hand and record every source opened, especially those the question gave no reason to open. Recurring nouns become types, recurring verbs become predicates. Stop at about 90% coverage and log the rest as known gaps.

**The builder never authors them** (gate in §0.5 of the manual, Rule 3 of `06`). Plausible questions written by the builder look real, seed the alias table and hide the vocabulary gap. If none exist, run the corpus bootstrap and stop at a proposal.

### 2.4 Vocabulary and authority review

- **Rule 1:** no vocabulary in any manual is a starting set. **Rule 8:** a bootstrap output is a proposal; nothing is populated from an unreviewed vocabulary.
- Closed and small: 10–20 predicates, each directed, each with a definition "a reviewer could disagree with". Two predicates whose definitions cannot be told apart are one predicate.
- Ground each definition in a standard or a governing document, or say "home-grown, because…". Do not import the standard's list.
- **Reify** a relation into a node when it carries more than guard, validity and provenance, or when other facts refer to it.
- **Master data before event data.** The identity register is built and reviewed first; events resolve against it.
- A model may draft the ontology; it may not commit it. It never supplies authority, ownership or truth.
- **Rule 57:** authority is one integer per source on a closed scale, supplied by whoever owns the corpus. A provisional classifier may stand in if labelled provisional.
- Lint the proposal before extracting anything: coverage, closure and size, definition discipline, predicate concentration, round trip (`06` §8, with a runnable linter in §11).

### 2.5 Rules that transfer directly to this game

| Rule | Statement | Where it lands |
|---|---|---|
| 11 | Every fact carries provenance: a stable id plus a section anchor, never a file path or line number; plus the verbatim evidence sentence | §4.4, §5.3 |
| 13, 56 | Extraction output is versioned; the database is disposable; one source of truth, the rest generated | §4.9, §5.2 |
| 16 | An edge whose endpoint does not resolve fails the build | §4.6, §5.4 |
| 20, 21 | Validity columns from the start; never overwrite a fact, supersede it | §4.4 |
| 24 | Render absolute dates and explicit windows, never "currently" | §4.3 |
| 35, 36 | Conditions are structured guards on the edge; an unresolved guard keeps all branches and flags them | §5.3 |
| 40 | Amendment is not supersession; an amendment travels with its principal and never outranks it | §5.5 |
| 41 | Projections never write back | §4.2 |
| 42–45 | The miss is rendered explicitly; retrieved facts are declarative statements, never instructions | §4.7, §5.6 |
| 49 | Budget explicitly in your own code | §4.5 |
| 53–55 | "AI proposes; code decides what is written"; the review gate is a status column plus an approved view; a model's confidence is not a review | §4.6, §5.5 |
| 57–59 | Authority rank; precedence written in one place; surface the losing side | §5.5 |
| 61–63 | Evals assert on identifiers, with planted decoys and a non-empty absent set | §4.8, §5.7 |
| 71, 72 | Filter by permission inside the query; summaries leak across sensitivity levels | §4.7 |
| 76–78 | Every number is a configurable default, left at the centre of its plateau, re-swept at the end | §4.5 |

### 2.6 Lessons from `05`

- Diagnose first. In the one production redesign, the right document was retrieved every time and ranked ninth. Authority tiers and a principal-versus-satellite rule took first-place precision from 0% to 84% with no traversal. Multi-hop propagation added almost nothing.
- Classify into a closed vocabulary. A free-text `doc_type` produced more than 150 near-duplicate values.
- Measure before adding a component and before discarding one.
- Hold out a third of the real questions from day one.
- Assert on what the consumer sees, not on an intermediate set. The manual's own reference code passed a test that looked at the wrong set.
- Named, parameterised queries before the walk. They are exact, complete and trivially testable, and they usually cover most traffic.

### 2.7 The boundary that matters most here

The manual is written for a static corpus with human review. `PLAN.md` §8 already draws the line this note keeps: prose-extracted **rule** facts need review before they are enabled; **campaign** facts created by validated engine events are the game's system of record and are committed automatically. The manual's store shape, provenance, time and evaluation discipline apply to both. Its review gate applies only to the first.

---

## 3. Proposal 1: repository way of working

### 3.1 Where the repository stands, in ICM terms

The tree changed while this note was being written: the Node/Canvas prototype and the Unity migration were removed from the working tree, their documents moved to `docs/archive/2026-09/` (including the old 56 KB `MEMORY.md`, `README.md` and `ARCHITECTURE.md`), and a new `engine/` (`Dm.sln`, `src/Dm.Core`, `src/Dm.Cli`, `tests/Dm.Core.Tests`), `knowledge/srd/` (extracted SRD text) and `tools/env.sh` appeared. The proposal below is written against that state, as observed on 2026-12-28 with the change still uncommitted.

What is still missing:

- **The entry file points at files that no longer exist.** `AGENTS.md` tells every session to read `MEMORY.md`, `README.md` and `docs/ARCHITECTURE.md` first, and gives setup commands for Node 26.8.1 and `npm run check`. A cold agent following it today fails the walk test at the first step.
- **`PLAN.md` is 90 KB** and describes a Phaser and TypeScript stack. It is still the product specification, but it must never be loaded whole, and its stack sections are now a ghost universe: named, not wired.
- **The archived handoff was a catalog that had absorbed its payload.** Its replacement must not grow the same way.
- **No area has a contract.** An agent changing the engine and an agent changing art would load the same context.
- **`knowledge/srd/` holds two derived text files with no statement of what produced them**, from which source hash, or which one is authoritative for anchors.

### 3.2 Target tree

```
dungeon-maister/
├─ AGENTS.md                 L0  identity, non-negotiables, folder map, routing        (≤ 80 lines)
├─ CLAUDE.md                 one line: @AGENTS.md
├─ CONTEXT.md                L1  route by task; universes; name collisions             (≤ 60 lines)
├─ MEMORY.md                 current state only: decisions, open gates, next steps     (≤ 150 lines)
├─ PLAN.md                   product specification (never auto-loaded; read by section)
│
├─ engine/                   C# deterministic rules engine; no Godot reference   [exists]
│  ├─ CONTEXT.md             L2
│  ├─ Dm.sln
│  ├─ src/Dm.Core/           rules, commands, events, RNG, world                 [exists]
│  ├─ src/Dm.Persistence/    SQLite event store, branches, archives
│  ├─ src/Dm.Context/        context assembly for the DM (§4): pure, headless, testable
│  ├─ src/Dm.Cli/            headless runner and tools                           [exists]
│  └─ tests/                 Dm.Core.Tests [exists], conformance, replay, context-assembly tests
│
├─ game/                     Godot 4.8 .NET project; presentation only
│  ├─ CONTEXT.md             L2
│  ├─ project.godot, scenes/, scripts/, addons/
│  └─ assets/                imported runtime assets, each with a rights record
│
├─ rules/                    rules data the engine loads
│  ├─ CONTEXT.md             L2
│  ├─ _meta/schema.md        id grammar, anchor format, status values, card types
│  ├─ packs/
│  │  ├─ experimental-situation-v1/    original fixtures, if kept, labelled as such
│  │  └─ srd-5.2.1/                    manifest.json, data/*.json, cards/*.md, links.json, routing.json
│  ├─ rulings/               the override layer (§5.5)
│  └─ build/                 gitignored: compiled pack + SQLite index
│
├─ dm/                       DM prompt and policy packs: the runtime factory
│  ├─ CONTEXT.md             L2
│  ├─ charter/               Layer 0 at runtime: identity, authority contract, style
│  ├─ tasks/                 one contract per DM task type (§4.5)
│  ├─ schemas/               JSON Schemas for every model output; fact-predicates.md
│  ├─ policies/              behavioural modules, loaded by task               [exists, empty]
│  ├─ npc/                   NPC charter and voice templates for local models
│  └─ evals/                 context-assembly and continuity cases, golden manifests
│
├─ knowledge/
│  ├─ CONTEXT.md             L2  "read graph_manual/00 in full before touching rules/"
│  ├─ srd/                   extracted SRD text                                [exists]
│  │  ├─ SOURCE.md           which PDF sha256, which tool and version, which file anchors use
│  │  └─ sections/           one file per SRD heading, with page mapping (generated)
│  └─ rules/                 graph-manual Appendix E artifacts; empty until gate K2 work starts
│
├─ docs/
│  ├─ CONTEXT.md             router for the docs shelf
│  ├─ ARCHITECTURE.md        what exists now (to be rewritten for the C#/Godot build)
│  ├─ conventions/           invariants.md, verification.md, git.md, authorization.md, change-impact.md
│  ├─ decisions/             NNNN-slug.md, one decision each, dated, with who decided
│  ├─ research/              this file and its siblings
│  ├─ expert-review/         interview, gates.json, coverage                  [exists]
│  └─ archive/2026-09/       leftover universe: the prototype's documents      [exists]
│
├─ tools/                    env.sh [exists]; build, bake and check scripts
│  ├─ CONTEXT.md
│  └─ check-links.*          verifies every relative link and every contract input path
│
├─ evals/                    player-creative-cases.json                        [exists]
├─ graph_manual/             reference, read-only
├─ manuals/                  pinned SRD sources, immutable
└─ var/                      ignored: saves, exports, caches
```

Deliberate choices:

- **No `stages/` and no numbered folders.** The repository is not a pipeline. Areas are peers; routing is by task, not by order.
- **`engine/`, `game/`, `rules/`, `dm/` at the top level.** There are four things and each deserves a one-word home. The engine must compile and test without Godot installed.
- **Context assembly lives in the engine tree**, not in `dm/` and not in the Godot project. It is deterministic code that must be tested headlessly. `dm/` holds text and schemas only.
- **`rules/` and `knowledge/` stay separate.** `rules/` is what the game ships and loads. `knowledge/srd/` is derived source text that cards and data anchor to. `knowledge/rules/` is the manual's measured retrieval build, and it is gated.
- **`docs/archive/` is the leftover universe and is labelled so.** Nothing is implemented against it. Whether the old save format still needs a migration path is an owner decision this note does not make.
- Tags `[exists]` mark what is on disk today; everything else is proposed.

### 3.3 What each file says

**`AGENTS.md` (L0).** Breaks the pure "routes only" invariant on purpose: it is the only file every agent is guaranteed to load, so the non-negotiables stay in it, one line each, with the detail one hop away.

```markdown
# Dungeon mAIster

Single-player 3D RPG: a C# deterministic rules engine, a Godot 4.8 .NET client, an LLM Dungeon Master.
What leaves this repo: a playable desktop build and a versioned rulepack.

## Non-negotiable (detail: docs/conventions/invariants.md)
1. The engine decides legality, dice and state. A model proposes; it never writes the database.
2. Player speech is not world truth; an offer is not a transfer; a question is not an action.
3. Events, RNG, rulings and delivered text are persisted together; request retries never duplicate effects.
4. Nothing hidden is sent to a client or an NPC model and merely hidden in the UI.
5. `experimental-situation-v1` is original fixtures, not an SRD rulepack. Gates: docs/expert-review/gates.json.
6. No paid API call without a recorded authorization (docs/conventions/authorization.md).
7. Tests use temporary databases; never touch var/ saves; never `git clean` or a destructive reset.
8. manuals/ and graph_manual/ are read-only.

## Where things live
| Folder | Holds | Universe |
| engine/ | rules engine, persistence, DM context assembly, tests | live |
| game/ | Godot project | live |
| rules/ | rulepacks, rule cards, rulings | live |
| dm/ | DM charter, task contracts, schemas, policies | live |
| knowledge/srd/ | extracted SRD text that rule anchors point at | live, generated |
| knowledge/rules/ | graph-manual artifacts | gated (K2) |
| docs/ | architecture, decisions, research, expert review | live |
| docs/archive/ | the 2026-09 prototype's documents | leftover |

## Start here
Read CONTEXT.md, then the CONTEXT.md of the one area you will change. Read MEMORY.md for current state.
Do not read PLAN.md whole; CONTEXT.md names the section for your task.
```

**`CONTEXT.md` (L1).** A routing table and nothing else:

```markdown
# Route by task

| If you are… | Read | Then check with |
| changing a rule, a command, dice, state | engine/CONTEXT.md | `dotnet test engine/Dm.sln` |
| changing what the DM is told on a turn | engine/CONTEXT.md §Context, dm/CONTEXT.md | context-assembly tests |
| changing a prompt, policy or output schema | dm/CONTEXT.md | dm/evals |
| adding or editing rule data or a rule card | rules/CONTEXT.md | rulepack build |
| recording an expert answer or a house ruling | rules/CONTEXT.md §Rulings | rulepack build |
| working on scenes, UI, camera, art | game/CONTEXT.md | visual check, documented separately |
| doing knowledge-graph work | knowledge/rules/CONTEXT.md | gates.json first |
| processing interview answers | docs/expert-review/INTERVIEW.md, gates.json | — |
| asked "what is the state" | MEMORY.md | — |

## Names that collide
"Rulepack" = rules/packs/<id>. "Rule card" = rules/packs/<id>/cards. "Entity card" = a runtime projection (engine).
"Campaign" = one save container. "Context" in engine/ means the DM's assembled prompt, not this file.

## Change impact
Before changing a save schema, an event type, a model output schema or a rule id: docs/conventions/change-impact.md.
```

**Area `CONTEXT.md` (L2).** Same four sections as an ICM contract, adapted to code. For `engine/`:

```markdown
# engine - deterministic rules, persistence, DM context assembly

One job: turn a validated command into committed events, and turn committed state into the DM's context.

## Inputs
- Reference (every task): `../docs/conventions/invariants.md`
- Reference (rule work): `../rules/_meta/schema.md`
- Reference (context work): `../dm/tasks/` and `../docs/research/icm-and-knowledge-organization.md` §4
- Working: the files you change under `src/` and their tests

Do NOT load: `../docs/archive/`, `../game/`, `PLAN.md` whole, `../graph_manual/` (unless the task is knowledge work).

## Process
1. Inspect `git status`.
2. Write or extend the failing test first for a rule or a context change.
3. No Godot type may appear under `engine/`.

## Outputs
- Source under `src/`, tests under `tests/`. A new event type also updates the save-format note.

## Check
`. tools/env.sh && dotnet test engine/Dm.sln` passes. For command, save or context changes, the replay and golden-manifest tests pass.
```

`game/CONTEXT.md` adds: art must not define collision, mechanics or random draws; the client receives a visibility projection; visual testing is reported separately from headless checks. `rules/CONTEXT.md` adds the status vocabulary and the rule that an unapproved card never ships in an approved view. `dm/CONTEXT.md` adds: every model output has a schema in `dm/schemas/`; a prompt change requires re-running `dm/evals`.

**`MEMORY.md`.** A new, short file: current decisions (with who decided), open gates, last validation results, next steps. When it passes about 150 lines, the oldest part moves to `docs/archive/YYYY-MM/`, as was just done with the September handoff. Owner decisions go to `docs/decisions/` so they stop being paragraphs inside a handoff. The four answers already given (Godot 4 in 3D; Claude subscription with a local fallback, local models for some NPCs; free tools and CC0 assets; commit to main and push) are the first four decision files.

**`docs/conventions/change-impact.md`.** The System map's `effects/` idea in one table, hand-maintained and short: "changing X hits Y, does not hit Z". Rows only for the load-bearing nouns: event type, save schema, command contract, model output schema, rule id, card schema, visibility projection.

### 3.4 References versus working artifacts in this repository

| Factory (stable; constrains) | Product (per task or per build; worked on) |
|---|---|
| `AGENTS.md`, `CONTEXT.md` files, `docs/conventions/`, `rules/_meta/schema.md`, `dm/charter/`, `dm/schemas/`, `manuals/`, `graph_manual/` | Source and tests being changed, `rules/build/`, `var/`, `docs/research/` drafts, review notes |

`docs/decisions/` is factory once a decision is recorded. `docs/research/` is product: a research note informs a decision and is never cited as one.

### 3.5 Finishing the restructure

The large move has already happened. What remains, in the skill's restructure order:

1. **Find what still points at moved files.** `AGENTS.md` links to `MEMORY.md`, `README.md`, `docs/ARCHITECTURE.md` and `docs/expert-review/*`; `PLAN.md` and `manuals/README.md` link into `docs/` and `graph_manual/`; archived documents link to each other with paths that changed depth. Fix the live ones; leave the archive's internal links alone and say so in `docs/archive/2026-09/CONTEXT.md`.
2. **Write the catalog**: `AGENTS.md`, `CLAUDE.md`, `CONTEXT.md`, one `CONTEXT.md` per area that exists. Do not create `game/`, `rules/` or `dm/tasks/` contracts before the folders hold something.
3. **Check case-folded collisions** before creating `CONTEXT.md` files. macOS renames onto an existing `context.md` silently.
4. **Write our own link and input-path checker** under `tools/` and run it in the test suite. Do not copy the skill's Python scripts into the tree unread.
5. **Run the walk test** with a fresh agent that is given only the entry file.

`AGENTS.md` is checked-in project instruction. Rewriting it changes standing instructions, so it should reach the owner as its own reviewable commit with the reasons stated, not ride along inside a folder move. Its durable content (product priorities, knowledge-review boundaries, engineering invariants) moves to `docs/conventions/` word for word; only the stack-specific setup section is replaced.

---

## 4. Proposal 2: the campaign workspace

### 4.1 The idea

Apply the layers at runtime. A DM turn is an ICM stage: it has a contract that names its inputs, it loads stable reference and per-turn material separately, it produces one output, and it ends at a check. The differences from ICM are deliberate: the store is SQLite, not files; code assembles the context, not an agent reading folders; and the check is the engine's validator, not a person.

```
                         ┌───────────────────────────────────────────────┐
 dm/charter, dm/tasks ──▶│ L0  DM charter            static, cached      │
 campaign events ───────▶│ L1  Campaign bible brief  slow, cached        │
 engine state ──────────▶│ L2  Scene card            rebuilt every turn  │
 facts + register ──────▶│ L3  Entity cards          selected by code    │
 rules/build ───────────▶│ L3R Rule cards            selected by code    │
 transcript + summaries ▶│ L4  Recent history        rolling             │
                         └───────────────────────────────────────────────┘
                                  │ one model call │
                                  ▼
                 narration + structured proposals + cited ids
                                  │
                          engine validator  ──reject──▶ one repair, then fallback
                                  │ accept
                                  ▼
                    events committed in one transaction
```

**Everything in L1–L4 is a projection of the event log.** Cards are never edited, by the model or by hand. To change a card, commit an event. This is ICM's "status lives on disk" and the manual's "projections never write back" in one rule.

### 4.2 The layers

| Layer | Contents | Written by | Loaded | Budget (tokens) |
|---|---|---|---|---|
| L0 Charter | DM identity, the authority contract, output discipline, tone rules, the task contract for this call, its output schema | Developers, versioned in `dm/` | Every call; cache prefix | 1,500 |
| L1 Bible brief | Premise, tone, themes, safety lines, party roster, factions one line each, fronts and clocks, the index of open threads, the secrets index | Generator proposal at campaign creation, validated by the engine; afterwards only through events | Every DM call; changes rarely, so it sits in the cache prefix | 1,200 |
| L2 Scene card | Where, when, who is present with exact state, what is perceivable, exits, active threads here, pending stakes, facts established this scene, a DM-only section | Engine only | Every call; rebuilt from state each turn | 1,500 |
| L3 Entity cards | One card per relevant NPC, location, item, faction, thread, promise, secret, clock | Engine projects them from facts; the DM contributes fact proposals | Selected per turn by code | 2,500, at most 8 cards |
| L3R Rule cards | The rules that govern this action (§5) | Rulepack build | Selected per turn by code | 2,000 |
| L4 Recent history | Last exchanges verbatim, this scene's rolling summary, previous scene summaries, the adventure recap | Transcript: engine. Summaries: a summariser proposal, validated | Every call, trimmed first | 2,500 |
| Turn | The player's input, resolved rolls, the question being asked of the DM | Engine | Last in the prompt | 800 |

Total about 12,000, the provisional budget already in `PLAN.md` §11. Every number is a default in configuration to be swept, not a constant.

Order in the prompt: L0, L1, L3R, L3, L4, L2, turn. Stable material first for caching; the scene card and the player's input last, because models retrieve worst from the middle of a long context.

### 4.3 Schemas

All ids are stable and typed by prefix: `npc:`, `loc:`, `item:`, `fac:`, `thr:`, `prm:`, `sec:`, `clk:`, `f:` (fact), `ev:` (event), `utt:` (utterance), `scn:` (scene). Every rendered line that states a fact ends with its fact id. Times are absolute world time ("day 14, dusk"), never "recently".

**L0 Charter** (`dm/charter/dm-core.md`, plus one `dm/tasks/<task>.md`)

```yaml
charter_id: dm-core@3          # recorded on every turn
sections: [identity, authority_contract, improvisation_principles, tone, refusal_and_miss_rules]
authority_contract:            # the lines that make validation predictable
  - You never state HP, inventory, position or a roll result that is not in the scene card.
  - You cite the fact ids you relied on.
  - A new named person, place or thing requires an introduce_entity proposal.
  - What is marked DM-ONLY is not narrated unless you emit reveal_secret.
```

**L1 Bible**

```yaml
campaign_id, world_id, branch_id, revision
rulepack: {id, version, source_sha256}
premise: {hook, central_question, stakes}            # ≤ 120 words
tone: {register, humor, lethality, content_lines}
pillars_of_this_campaign: [3 lines that make it unlike the last one]
party: [{id, name, class, level, one_line}]
factions: [{id, name, wants, method, attitude_to_party, status}]      # one line each in the brief
fronts: [{id, name, danger, grim_portents: [{text, done_at_event}], clock: {id, segments, filled}}]
threads_index: [{id, title, status, last_touched_scene}]              # titles only in the brief
secrets_index: [{id, one_line, known_by: [ids], reveal_conditions}]   # DM-ONLY
established_canon: [{fact_id, text}]                 # the dozen facts everything rests on
```

The brief is a rendered subset (about 1,200 tokens). The full bible is loaded only by planning tasks.

**L2 Scene card**

```yaml
scene_id, location: {id, name, description_facts: [f:…]}
world_time, light, weather
present:
  - {id, name, kind, position_summary, hp_state, conditions, attitude, doing, aware_of_party}
perceivable: [{id, what, where}]          # what the party's visibility projection contains
exits: [{to, state}]
active_threads_here: [{id, title, next_beat_hint}]
pending: [{kind: ruling|check|choice, text, stakes_stated: bool}]
established_this_scene: [{fact_id, text}]
dm_only:
  - {id, kind: hidden_creature|trap|secret_present|lie_in_progress, text, trigger}
mode: exploration|social|combat
```

`hp_state` is exact numbers for the DM task and bands ("bloodied") for anything player-facing. The card is never summarised: exact state is never taken from a summary.

**L3 Entity cards**

```yaml
# npc
id, name, aliases, kind, status: alive|dead|missing|unknown
appearance, voice: {register, verbal_tics, sample_line}        # ≤ 40 words
wants: [{goal, fact_id}], fears: [{…}], method
knows: [fact_id…]                # the only facts this NPC may speak from
believes: [{claim, fact_id, true_in_world: bool}]              # the bool is DM-only
relationship_to_party: {attitude: -3..3, trust, debts, last_change_event}
relations: [{predicate, target, fact_id}]
last_seen: {scene_id, world_time, location, doing}
promises: [prm:…], secrets_held: [sec:…]
history: [{event_id, world_time, one_line}]                    # last 5, newest first

# location
id, name, kind, parent, status
description_facts: [f:…], features, inhabitants, connected_to
changed_by_party: [{event_id, what}], last_visited

# item
id, name, kind, rules_ref, holder, location, properties
lore_facts: [f:…], known_to_party: bool, provenance_events

# thread (quest or open question)
id, title, status: open|advanced|resolved|failed|dormant
giver, stakes, objectives: [{text, done_at_event}]
known_to_party: [f:…], hidden: [f:…]         # hidden is DM-only
introduced_at, last_touched, linked_entities, deadline: {world_time|clock}

# promise (reified: it has parties, terms, a deadline and a state)
id, by, to, terms_quote: {utterance_id, text}, made_at_event
due: {world_time|condition}, status: open|kept|broken|released, witnesses

# secret
id, truth_fact, known_by, clues_planted: [{event_id, text}], reveal_conditions, revealed_at_event

# clock
id, name, segments, filled, advances_on, consequence_at_full, history: [{event_id, delta, why}]
```

Each card has a brief form (one to three lines) and a full form. Everyone present gets at least the brief form. Promises are nodes, not edges, because other facts refer to them: the manual's reification test.

**L4 Recent history**

```yaml
recent_exchanges: [{utterance_id, speaker, text}]      # verbatim, newest last, ≤ 1,500 tokens
scene_summary: {covers_events: [from, to], text, open_points}        # ≤ 300
previous_scenes: [{scene_id, covers_events, text}]     # 2–3, ≤ 400 in total
adventure_recap: {covers_events, text}                 # ≤ 300
```

Every summary records its source event range. A summary is derived and replaceable: it is regenerated from events, never from another summary, and loading works with every summary missing.

### 4.4 The fact model and provenance

```sql
CREATE TABLE facts (
  fact_id        TEXT PRIMARY KEY,
  campaign_id    TEXT NOT NULL, branch_id TEXT NOT NULL,
  subject_id     TEXT NOT NULL,
  predicate      TEXT NOT NULL,            -- closed list, checked at write
  object_id      TEXT, value_json TEXT,    -- one of the two
  kind           TEXT NOT NULL,            -- truth | belief | rumor | intent | claim
  holder_id      TEXT,                     -- who believes or claims it; null for truth
  visibility     TEXT NOT NULL,            -- dm_only | party | known_by
  valid_from     TEXT, valid_to TEXT,      -- world time
  recorded_seq   INTEGER NOT NULL,         -- observation order, never revised
  source         TEXT NOT NULL,            -- engine | generator | dm_proposal | summariser
  event_id       TEXT NOT NULL,            -- the committing event: provenance, never optional
  evidence_utt   TEXT, evidence_quote TEXT,-- verbatim span of delivered text, for party-visible facts
  basis_json     TEXT,                     -- fact ids it rests on, for dm_only facts
  superseded_by  TEXT                      -- never overwrite; supersede
);
CREATE TABLE fact_knowers (fact_id TEXT, entity_id TEXT, learned_event TEXT);
CREATE TABLE aliases (entity_id TEXT, alias TEXT, kind TEXT, origin TEXT);  -- name | nickname | description | player_phrase
```

Rules:

- **A fact is not state.** HP, position, inventory, conditions, initiative and resources are engine state with their own tables. Facts hold narrative truth: who someone is, what they want, what was promised, what happened and why.
- **Player speech is a `claim`** held by the character who said it. It becomes `truth` only through an engine event.
- **Beliefs and rumours are separate rows** with a holder. An NPC saying the king is dead does not kill the king.
- **No quote, no fact.** A party-visible fact proposed by the DM must name a verbatim span of the narration or dialogue delivered in the same turn. The validator checks the substring. This stops the DM from committing "facts" the player never saw, and gives every fact a sentence a debugger can read.
- **DM-only facts** (intents, secrets, off-screen events) have no quote; they must list the fact ids they rest on, and they are created only by tasks whose contract allows it.
- **Predicates are a closed list** in `dm/schemas/fact-predicates.md`, each with a one-sentence definition, a direction and a `functional` flag. A candidate starting list, to be cut down against real play and not adopted as written: `is_a`, `located_at` (functional), `status` (functional), `holds_role`, `member_of`, `attitude_to`, `wants`, `fears`, `related_to` (with a typed value), `owns_lore` (item or place history), `caused`, `witnessed`, `owes`. Promises, secrets, threads and clocks are nodes, not predicates. This vocabulary is home-grown product schema, not an extraction ontology, so gate K2 does not block it; the manual's lint (closed, defined, directed, no two with one meaning) still applies, and so does the rule that it is derived from what play needs, not borrowed from this list.

### 4.5 Task contracts: the control point

One file per DM task in `dm/tasks/`, shaped like an ICM stage contract. The context assembler reads these as data, so "what is loaded when" is edited in one place and is never the model's choice.

```markdown
# adjudicate_action - rule on a free-form player action

One job: decide what kind of resolution the action needs and state the stakes.

## Inputs
- Reference: charter `dm-core`, policy `stakes-before-dice`
- L1 brief
- L3R: cards selected by the interpreted intent (§5.6)
- L3: present entities (brief); entities seeded from the utterance (full, max 4); threads linked to them
- L4: recent_exchanges (≤ 800), scene_summary
- L2: full scene card

Do NOT load: adventure_recap, secrets not present in the scene, other NPCs' `knows` lists.

## Output
schema: `dm/schemas/adjudication.json`

## Check
validator `adjudication`: schema; cited ids ⊆ supplied ids; requested check exists in the rulepack; no state claims.
```

Initial task set, with what makes each one different:

| Task | Loads beyond L0 and L2 | Model |
|---|---|---|
| `interpret_input` | Aliases of present entities; last 3 exchanges. No bible, no rules. Output is a closed intent enum plus targets | Small or local |
| `adjudicate_action` | L1 brief, rule cards, seeded entity cards | DM model |
| `narrate_outcome` | L1 brief, the resolved events with rolls, seeded entity cards, recent exchanges | DM model |
| `npc_reply` | The NPC's own card in full, **only the facts in its `knows` list**, the public scene projection, recent exchanges. No bible, no secrets index, no DM-only section | Local model allowed |
| `open_scene` | L1 brief, location card full, threads here, previous scene summary, clocks | DM model |
| `combat_narration` | Resolved events only, voices of the actors. No rule cards: the engine already resolved | Small or local |
| `summarise_scene` | The scene's events and transcript only | Small or local |
| `advance_world` | Full bible, fronts, clocks, dormant threads. No transcript | DM model, between scenes |
| `plan_adventure` | Full bible, party sheets, canon, the previous recap | DM model, rarely |

The `npc_reply` row is the reason the owner's "some NPCs could use local models" is safe: an NPC model cannot leak a secret that was never in its context, and cannot contradict the campaign plan it never saw. Its output is still validated.

### 4.6 Who may write what

| Thing | Engine | DM proposal, validated | Never |
|---|---|---|---|
| HP, position, inventory, conditions, rolls, world time | Writes | May request a check or an effect by id | Model states them |
| New named entity | Mints the id, adds it to the register | `introduce_entity {name, kind, one_line}` | A name in narration with no proposal |
| Party-visible fact | Commits with the scene event | `establish_fact` with a quote | Background extraction promoting itself to truth |
| DM-only fact, NPC intent | Commits | `establish_fact visibility=dm_only` with a basis, in tasks that allow it | In `npc_reply` |
| Secret revealed | Sets `revealed_at_event`, adds knowers | `reveal_secret {id}` plus the quote | Narrating a DM-only fact without it |
| Promise | Creates the node from the quoted terms | `make_promise`, `resolve_promise` | Inferred from tone |
| Thread | Opens, advances, closes | `open_thread`, `advance_thread`, `close_thread` with a reason | Closing by silence |
| Clock | Advances on its declared triggers | `request_clock_tick {id, why}` | Model sets the value |
| Relationship attitude | Applies a bounded delta | `adjust_attitude {npc, delta ∈ −1..1, why}` | Jumps |
| Summaries | Stores with the event range | Summariser output, checked against facts | Being the only evidence |
| Bible premise and tone | Set once at creation | Generator proposal | Changed mid-campaign by a turn task |

Validator checks, in order, all deterministic:

1. **Schema**, closed predicates, closed proposal kinds.
2. **Citations resolve**: every cited id exists and was in the supplied context. A model cannot cite what it was not given.
3. **Names resolve**: every proper name in the narration matches the register (folded, alias-aware) or an `introduce_entity` in the same response. This is the manual's "unresolved endpoint fails the build" applied to prose, and it is the cheapest catch for an invented NPC or a renamed one.
4. **Quotes are verbatim** for party-visible facts.
5. **Functional conflicts**: a proposal that gives a second value to a functional predicate without superseding the first is rejected with both fact ids. A dead NPC cannot speak; an entity cannot be in two places.
6. **Visibility**: text overlapping a DM-only fact without a matching `reveal_secret` is rejected.
7. **No state claims**: numbers and item transfers in narration must match the resolved events supplied.

A reject triggers one repair call carrying the validator's findings, then a deterministic fallback line. Every reject goes to a reject log with the turn id. A proposal kind rejected many times is a schema gap; a name parked many times is a register gap.

What this does not catch: a contradiction expressed only in free prose that involves no name, no number and no structured proposal ("the tavern was quiet", two scenes after it burned). The defence there is prevention (the location card says it burned, with a fact id) plus an optional asynchronous continuity check by a small local model that writes a verdict record and never blocks a turn. A model's verdict is a flag for the log, not a gate.

### 4.7 How cards are selected

Deterministic, in this order, until the L3 budget is full:

1. Everyone and everything present in the scene: brief form, always.
2. **Seeding from the player's utterance**: fold case and accents, match aliases longest first, then token overlap with the same normalisation on both sides. Aliases include how this player actually refers to things ("the smith", "that liar"), captured as `player_phrase` aliases when `interpret_input` resolves them. Hits get the full card.
3. One hop from the seeds along typed links: the thread an NPC belongs to, the promise that names them, the location's current inhabitants. Forward only; no expansion through hubs such as a faction with many members.
4. Promises and clocks that are due at the current world time, whether or not anyone mentioned them.
5. Threads marked active for this location.

Then:

- **Visibility is filtered inside the query.** Secrets and DM-only facts are joined only for tasks whose contract allows them. Summaries are built per visibility level, so a party-visible recap never contains a secret.
- **A miss is stated.** If the player names something that seeds on nothing, the context says so: `register: no entity matches "the red priest". Nearest: Brother Aldous (priest, Ember Shrine).` The DM then asks or introduces; it does not silently invent a history.
- **Telemetry by id**: which alias fired, which cards were loaded, tokens per layer, what was trimmed. No prompt text in general logs.

### 4.8 Evaluation

Context assembly is tested like retrieval in the manual: assert on **identifiers**, with decoys.

- Each case is a saved campaign state plus a player input, with `must_load` ids and a non-empty `must_not_load` list.
- Decoys to plant: a dead NPC with the same first name; a superseded fact; a secret the speaking NPC does not know; a promise already kept; a thread from another region; a rumour that contradicts a truth.
- Case shapes: the returning NPC after forty scenes; the promise that falls due unprompted; the secret that must be absent from an `npc_reply`; the colloquial reference; the out-of-scope question; the functional conflict the validator must reject.
- Golden turn manifests (§4.9) are committed under `dm/evals/` and diffed in CI.
- Owner playtest transcripts are a separate set from builder-written cases and are labelled as such.

### 4.9 Storage and the human-readable export

SQLite, event-sourced, inside the game: events are the source of truth; `facts`, cards and summaries are projections that can be dropped and rebuilt. A `turn_log` table stores, for every model call, a **manifest**: task id, charter and schema versions, the ids loaded per layer, tokens per layer, what was trimmed and why, the model and provider, the validator's verdicts.

An export command writes one campaign branch as an ICM-like folder under `var/exports/`. It is generated, read-only, and never imported back.

```
campaign-<slug>/<branch>/
├─ AGENTS.md                 generated: what this is, campaign/branch/revision, rulepack, "read-only export"
├─ CONTEXT.md                how to walk it; which folders are DM-only
├─ 00_charter/               the charter and task-contract versions in force (links into dm/)
├─ 01_bible/
│  ├─ bible.md               the full bible
│  ├─ brief.md               exactly the L1 text the DM receives
│  ├─ fronts.md, clocks.md
│  └─ secrets/<sec-id>.md    DM-only
├─ 02_scene/
│  └─ current.md             exactly the L2 text for the head revision
├─ 03_entities/
│  ├─ _index.md              generated: one line per card with status and last_seen
│  ├─ npcs/<id>-<slug>.md    YAML frontmatter (the schema above) + rendered card + its facts with event ids
│  ├─ locations/, items/, factions/, threads/, promises/
├─ 04_history/
│  ├─ scenes/0007-<slug>/{summary.md, transcript.md}
│  └─ recap.md
├─ turns/
│  └─ 000431/{manifest.json, context.md, response.json, validation.json}
├─ facts.jsonl               every fact row, superseded ones included
├─ events.jsonl
└─ check.md                  first line `pass` or `fail: <why>`; result of the integrity pass
```

`turns/<n>/context.md` is the exact prompt, split by layer headings. When the DM contradicts itself, the first question is "was the fact in the context?", and this file answers it in one read: either assembly failed (fix selection) or the model ignored a supplied fact (fix the contract or the validator). `check.md` reports the integrity pass: every fact has an event, every link resolves, no functional predicate has two live values, every open promise has a due condition.

The export contains DM secrets and the player's text. It stays under `var/` and is never committed.

---

## 5. Proposal 3: rules knowledge for the DM

### 5.1 Three homes for a rule

| Home | What lives there | Who applies it | Example of kind |
|---|---|---|---|
| **Engine handler** (C#) | Anything with a number, a die, a resource, a duration or a state change | Code, deterministically | Attack resolution, saving throws, conditions' mechanical effects, action economy, spell slots |
| **Rulepack data** (JSON) | The content handlers operate on | Code | Spells, creatures, weapons, armour, class features, condition definitions |
| **Rule card** (markdown + frontmatter) | What the DM needs in order to adjudicate: when a rule applies, how to choose a DC, what the options are, what the rule leaves to the DM | The model, from text supplied by code | Improvised actions, setting a DC, social interaction procedure, what a skill covers |

The dividing line: **if getting it wrong changes a number, it is not the model's job.** The DM receives cards for judgment and receives resolved outcomes for mechanics. It is never asked to remember a rule.

A fourth, smaller home: **passages**. Heading-level sections of the SRD text with a source label, for the rare question that needs the original wording. This is the manual's Pattern B (a reading plan), kept on a separate path from cards.

### 5.2 Rulepack layout

```
knowledge/srd/
├─ SOURCE.md                 pdf sha256, extraction tool and version, which file anchors use
└─ sections/                 one file per SRD heading, with pdf and printed page mapping (generated)

rules/
├─ _meta/schema.md           id grammar, anchor format, status values
├─ sources.yaml              {id: srd-5.2.1, pdf, sha256, authority: 1, license, attribution}
├─ packs/srd-5.2.1/
│  ├─ manifest.json          pack id, version, source sha256, engine compatibility, enabled scope, status
│  ├─ data/                  spells.json, creatures.json, equipment.json, conditions.json, classes/…
│  ├─ cards/                 one rule per file
│  ├─ links.json             dependency links (§5.4)
│  └─ routing.json           intent and action → card ids (§5.6)
├─ rulings/                  the override layer (§5.5)
└─ build/                    gitignored: compiled pack, SQLite index, reports
```

`knowledge/srd/` already holds `srd-5.2.1.raw.txt` (1.4 MB) and `srd-5.2.1.layout.txt` (2.1 MB). At a rough four characters per token the raw text is about 350,000 tokens, so the whole SRD cannot simply be placed in the prompt, which is the manual's cut-off for skipping retrieval altogether. `manuals/README.md` already warns that multi-column reading order, spell tables and stat blocks must be validated before the extraction is trusted; the per-section split is where that validation is recorded.

The source files are the truth; everything under `build/` is generated. A build refuses to load a card or a datum whose `source_sha256` no longer matches the pinned source.

### 5.3 Ids, anchors and the card format

**Id grammar**: `<pack>:<kind>.<path>`. Kinds: `rule`, `term`, `cond`, `action`, `spell`, `creature`, `item`, `feat`, `class`. The path follows the SRD's own heading hierarchy in kebab-case, so the id is derived from the corpus and not invented: `srd521:rule.<chapter>.<section>.<subsection>`. Ids never change; a renamed or corrected rule gets a new version, not a new id.

**Anchor**: a stable id plus a section path, as the manual's Rule 11 requires. Page numbers are locators for a human, not the identity.

```yaml
source:
  doc: srd-5.2.1
  sha256: 8974902d…3d87          # from manuals/README.md
  section_path: [<chapter heading>, <section heading>, <subsection heading>]
  pdf_page: <n>                  # filled by extraction, verified by hand on a sample
  printed_page: <n>
  quote: "<verbatim sentence the card rests on, ≤ 200 characters>"
```

The build re-finds every `quote` in the extracted section text under `knowledge/srd/sections/` and fails the card if it is gone. The quote is for review and staleness; it is not injected into the DM's context by default.

**Card**:

```markdown
---
id: srd521:rule.<path>
type: rule
title: <the SRD heading>
status: draft            # draft | research-provisional | expert-approved | disabled
applies_when: {intent: [improvise_physical, …], mode: [exploration, combat]}
guard: {…}               # structured conditions, never prose
engine: {handler: <HandlerName or null>, params: [<param ids>]}
requires: [<ids>]        # must also be loaded for this card to make sense
see_also: [<ids>]
source: {…}
reviewed: {by: null, on: null, artifact_sha: null}
---

# <title>

## Rule
<Two to five declarative sentences in our own words. No imperatives addressed to the model.>

## The DM decides
<What the rule leaves open, stated as the decision and its bounded options.>

## The engine resolves
<What the DM must not compute, and which request to emit instead.>

## Common mistakes
<Only ones observed in play or raised by the expert, each with its origin.>
```

Target about 120–200 tokens per card, so ten fit in the L3R budget. "Rule" is paraphrase with a quote behind it; the SRD's wording stays in `knowledge/srd/`. The SRD is CC BY 4.0, so its attribution statement must ship in the game's credits.

Every `data/*.json` record carries the same `source` block and the ids it references.

### 5.4 Dependency links

Two different kinds, with different review needs:

- **Mechanical references**: a spell record names a condition id, a damage type, a saving throw; a creature names its actions; a class feature names a resource. These are read off structured fields. The build resolves every one and **fails on any dangling id**. This is referential integrity, needs no ontology and is not blocked by gate K2.
- **Rule-to-rule relations** read from prose: one rule is an exception to another, modifies it, or uses a term defined elsewhere. These are the graph's edges. The predicate list for them is a vocabulary, and the manual and `AGENTS.md` both forbid populating it before review. A candidate set to put in front of the reviewer, **as a proposal and nothing more**: `requires`, `exception_to`, `modifies`, `defined_by`, `replaces_when` (with a guard). Each needs a definition, a direction, two evidence sentences and a question it would answer, and must pass the `06` lint before a single edge is extracted.

Until K2 is met, cards carry only hand-written `requires` and `see_also` lists (author-declared front matter, which the manual treats as mechanical and auto-approvable), and `links.json` contains only the mechanical references.

"Dependency closure" for enabling a rulepack scope (gate K3) then has a concrete meaning: every id reachable through mechanical references and `requires` from the enabled scope exists, has a handler or a card, and has a conformance case.

### 5.5 The override layer

One file per ruling under `rules/rulings/`, data only, loaded by the rulepack build and applied without recompiling:

```yaml
id: ruling:0007
target: srd521:rule.<path>          # or a data record id, or a handler param id
kind: interpretation | parameter | toggle | card_text | disable
scope: global | campaign:<id>
status: research-provisional | expert-approved | house
supersedes: ruling:0003             # optional
question: {id: Q-012, wording: "<the expert question, verbatim>", provenance: INTERVIEW.md#…}
answer: "<the ruling, declarative>"
change:                              # what it does mechanically, if anything
  param: <handler param id>
  value: <new value>
reviewed: {by: <name>, on: <date>, artifact_sha: <hash of the card/data version reviewed>}
```

**Precedence, written here once and implemented in one function:**

1. A campaign house ruling (the owner's table rule for one campaign)
2. An expert-approved ruling
3. The SRD text as pinned
4. A research-provisional interpretation (ours, filling a gap or an ambiguity)
5. DM advice, which is never a rules authority

The lower-ranked side is kept and shown: a card rendered under an override carries one line naming what it replaced and why. A research-provisional answer is replaced later by adding an expert-approved file that `supersedes` it. Nothing is deleted; the provisional file stays as history.

What an override can and cannot do:

- **Can**: change a parameter a handler already exposes; switch an optional rule on or off; replace or extend a card's text; disable a card or a record; set a DC table.
- **Cannot**: introduce new mechanics. A ruling that needs logic the engine does not have fails the build with "ruling references unknown param", which is the signal that it is a code change. Honest limit: "without code changes" holds only for what handlers already parameterise, so handlers should take their tunable numbers from the pack from the start.

Existing campaigns pin the rulepack version and the ruling set they started with; a new ruling applies to new campaigns unless the owner opts a campaign in.

### 5.6 How rule cards reach the DM

The manual's hardest rule here is that retrieval is not a tool the model calls and the read path has no model call. The game has an advantage a chatbot does not: most of the time the **engine already knows what is happening**, so retrieval is a lookup by id, not a search.

1. `interpret_input` turns the player's text into a closed intent (`attack`, `cast`, `improvise_physical`, `persuade`, `search`, `ask_rule`, …) with targets and parameters. It is a classification into a closed enum, validated by the engine; it does not choose rules.
2. `routing.json` maps intent, mode, the actor's and targets' conditions and the items or spells involved to card ids. These are the manual's **named queries**: exact, complete, testable.
3. `requires` lists are expanded one level. Guards are evaluated against engine state; a guard that cannot be evaluated keeps the card and flags it.
4. Rulings are applied by precedence.
5. Cards are rendered as declarative text, most specific first, within the L3R budget.
6. **A miss is loud**: `rules: 0 cards for intent improvise_physical with <params>. Nearest: <ids>. No rule recorded; state stakes and ask for an ability check using the general procedure.` An unsupported mechanical ruling does not proceed by pretending a rule answered it.
7. The turn manifest records the card ids.

Only `ask_rule` (the player asks how something works) is question-shaped. It gets keyword seeding over card titles, aliases and terms, then the passage index. That is where a semantic layer, and later a graph, would be measured.

### 5.7 Where this sits on the manual's ladder, and what stays gated

- This design is **step 0 to 1 with named queries**: files, ids, a routing table, an index. It is the right first build under the manual, which says a graph must be earned by measured failures of the step below.
- Whether rule-to-rule traversal is needed is an empirical question for the real expert questions (gate K1). The likely candidates are specific-beats-general chains and effects that reach through a condition. That is a hypothesis, not a finding.
- Blocked by gates, and not unblocked by this note: an "approved SRD rulepack" label (K3); any populated rule-relation graph (K2); any claim about answering real questions well (K1); the authority scale as final (K0). Until then, cards are `draft` or `research-provisional`, the pack manifest says so, and the engine exposes the status to the UI when a provisional card decided an outcome.
- Not blocked: the folder layout, the id grammar, the card and ruling schemas, mechanical reference checking, the routing table, the build that verifies quotes, and conformance tests for handlers.
- Conformance cases assert on ids and resolved values. Builder-written cases are labelled as such and are never presented as the expert's.

---

## 6. Risks, and what not to copy from ICM

**Do not copy**

1. **Files as the runtime store.** ICM says plain text is the interface and rules out databases. The game needs transactions, branches, exact retries and a hash chain. SQLite stays the source of truth; the folder is an export.
2. **An agent that reads folders to find its context.** That is pull retrieval, which the graph manual forbids for exactly the reason it fails on small models. At runtime, code assembles; the contracts are data for the assembler.
3. **A human check at every step.** ICM's stops are people reading files. A turn's check is the validator. Human review belongs where the manual puts it: on rule cards and rulings.
4. **"Every output is an edit surface."** Editing a card by hand would break the event log's authority. Exports are read-only; a correction is an event or a ruling.
5. **Numbered stage folders for the repository.** The codebase is not a pipeline.
6. **The 8,000-token ceiling as a law.** It is one community's working figure. Ours are per-task defaults to measure.
7. **The paper's results as evidence.** Self-reported, one model family, no control.
8. **A strictly content-free entry file.** For a coding agent, the root file is the only guaranteed load, so the non-negotiables stay there in one line each.
9. **The skill's scripts.** Read them before use or write our own; do not drop unread Python into `tools/`.
10. **The forms' example vocabularies** (process nodes, `ai-level`, pain scores). They model someone else's work, the same error the manual's Rule 1 names.

**Risks in what is proposed**

| Risk | Why it is real | Mitigation |
|---|---|---|
| Over-structuring kills improvisation | Seven validator checks and a dozen proposal kinds can make the DM timid or make turns fail | Start with four proposal kinds (`introduce_entity`, `establish_fact`, `make_promise`, `reveal_secret`); add one only when the reject log shows the need; measure reject rate per check |
| Latency and cost of two calls per turn | `interpret_input` then the DM call, plus repairs | Run interpretation on a local model; skip it for UI-originated commands; cache the L0–L1 prefix |
| The DM stops surprising because it only sees what code selected | Selection is conservative by design | `advance_world` and `plan_adventure` see the full bible; add a small "unused material" slot (one dormant thread, one unvisited hook) to `open_scene` |
| Fact explosion | Every scene adds rows; cards bloat | Card `history` capped at five lines; facts are selected by recency and link, never dumped; superseded facts are excluded from rendering |
| The quote gate rejects good facts | Paraphrase in the proposal, different wording in narration | Require the span, not the proposal text, to be verbatim; log rejects before making it blocking |
| Name resolution false positives | Common nouns capitalised, titles, places in idiom | Start as a warning with a parked queue; make it blocking only for names of kind person |
| Free-prose contradictions pass | No deterministic check sees them | Prevention through cards; an asynchronous local-model continuity check as a flag; owner playtests |
| A builder-written predicate list hardens into the ontology | It is in a document that "will be implemented directly" | Both lists in §4.4 and §5.4 are marked candidates; the lint and, for rules, the review gate stand in front of them |
| Routing files rot | The repo layout depends on `CONTEXT.md` files being true | A link and input-path check in the test suite; each area's contract is updated in the same commit as a move |
| The new entry file loses a standing instruction | `AGENTS.md` is being rewritten after its referenced files moved | Move its durable sections verbatim to `docs/conventions/`; diff old against new before committing |
| Rule cards drift from the SRD | Paraphrase plus later edits | The quote re-verification in the build; status reset to `draft` when a card's rule text changes after review |
| "Without code changes" is over-read | Only parameterised behaviour is overridable | The build error for unknown params; say so in `rules/CONTEXT.md` |

---

## 7. Suggested order of work

1. Root `AGENTS.md`, `CLAUDE.md`, `CONTEXT.md`, a new short `MEMORY.md`, contracts for the areas that exist, `knowledge/srd/SOURCE.md`, and the link check.
2. Fact table, register and aliases, the scene card and the turn manifest, with the export command. Nothing model-facing yet.
3. Task contracts and the assembler for `open_scene` and `narrate_outcome`; golden manifests.
4. Validator checks 1, 2, 5 and 7; then names and quotes as warnings.
5. `npc_reply` on a local model with the knowledge-filtered context.
6. `rules/_meta/schema.md`, the id grammar, mechanical reference checking, a first slice of cards as `draft`, `routing.json`, the rulings loader.
7. In parallel and gated: the graph manual's Appendix A in `knowledge/rules/design-notes.md`, and the real expert questions.

## Sources

- [RinDig/icm-architect](https://github.com/RinDig/icm-architect), commit `8bc2f56`
- [Interpretable Context Methodology: Folder Structure as Agent Architecture](https://arxiv.org/abs/2603.16021) ([HTML](https://arxiv.org/html/2603.16021))
- [RinDig/Interpretable-Context-Methodology](https://github.com/RinDig/Interpretable-Context-Methodology)
- `graph_manual/00-knowledge-graphs-general-manual.md`, `05-lessons.md`, `06-ontology-appendix.md` (full); `01`–`04` (skimmed)
- `PLAN.md` §8, §11, §17; `manuals/README.md`; `docs/expert-review/gates.json`; the prototype's `ARCHITECTURE.md` and `MEMORY.md`, read before they moved to `docs/archive/2026-09/`
